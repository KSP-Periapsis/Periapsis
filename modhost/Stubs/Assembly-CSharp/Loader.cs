// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Periapsis.ModHost.Native.Game;

// Plan 1620 (ADR-020): the stand-ins the load census (NativeLoadCensus) found most referenced and missing across the corpus: the plugin list a mod
// walks to find other mods (12 of 27 DLLs), the config list by type (8), the install root (9), the editor's handle (6). Member names and signatures
// are the corpus's member references (modsigs); behaviour is ours.

/// <summary>The loaded plugin assemblies.</summary>
public partial class AssemblyLoader
{
    /// <summary>One loaded plugin assembly.</summary>
    public class LoadedAssembly
    {
        public LoadedAssembly(Assembly assembly)
        {
            this.assembly = assembly;
            name = assembly.GetName().Name ?? "";
            try
            {
                path = GameHooks.AssemblyPaths.TryGetValue(assembly, out var known) ? known : assembly.Location; // plan 1631: rewritten bytes have no location
            }
            catch (Exception)
            {
                path = "";
            }
            dllName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (dllName.Length == 0)
                dllName = name;
            // The url is the folder under GameData with forward slashes [P] (mods compare it with their install folder).
            var root = ModWriteOverlay.ModsRootOr(GameHooks.InstallRoot); // plan 1912: the mods' root, where their DLLs load from
            var dir = System.IO.Path.GetDirectoryName(path) ?? "";
            var gameData = root is null ? null : System.IO.Path.Combine(root, "GameData");
            url = gameData is not null && dir.StartsWith(gameData, StringComparison.OrdinalIgnoreCase) ? dir.Substring(gameData.Length).TrimStart('/', '\\').Replace('\\', '/') : "";
            var v = assembly.GetName().Version;
            versionMajor = v?.Major ?? 0;
            versionMinor = v?.Minor ?? 0;
        }

        public Assembly assembly { get; }

        public string name { get; }

        public string dllName { get; }

        public string path { get; }

        public string url { get; }

        public int versionMajor { get; }

        public int versionMinor { get; }

        /// <summary>Plan 1865 (SerializationFix registers the assemblies it depends on): the loaded assemblies this one references, by the
        /// assembly's own reference list [H: KSP's list is built by its loader, the order here is the load order].</summary>
        public List<LoadedAssembly> deps
        {
            get
            {
                var result = new List<LoadedAssembly>();
                var references = assembly.GetReferencedAssemblies();
                foreach (var other in loadedAssemblies)
                {
                    if (other.assembly == assembly)
                        continue;
                    foreach (var reference in references)
                    {
                        if (reference.Name == other.name)
                        {
                            result.Add(other);
                            break;
                        }
                    }
                }
                return result;
            }
        }

        /// <summary>Calls the action for every type of the assembly that loads.</summary>
        public void TypeOperation(Action<Type> action)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = Array.FindAll(e.Types, t => t is not null);
            }
            foreach (var t in types)
                action(t);
        }
    }

    /// <summary>The list (the original's spelling, a loader literal).</summary>
    public partial class LoadedAssembyList : IEnumerable<LoadedAssembly>
    {
        private readonly List<LoadedAssembly> _list = new List<LoadedAssembly>();

        public int Count => _list.Count;

        public LoadedAssembly this[int index] => _list[index];

        public IEnumerator<LoadedAssembly> GetEnumerator() => _list.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public LoadedAssembly GetByAssembly(Assembly assembly) => _list.Find(a => a.assembly == assembly);

        public void TypeOperation(Action<Type> action)
        {
            foreach (var a in _list)
                a.TypeOperation(action);
        }

        /// <summary>The entry the host presents for ModuleManager (<see cref="PresentedModuleManager"/>), or null.</summary>
        private LoadedAssembly _presented;

        internal void Refresh(List<Assembly> assemblies)
        {
            var listed = _list.FindAll(a => !ReferenceEquals(a, _presented));
            if (listed.Count == assemblies.Count && listed.TrueForAll(a => assemblies.Contains(a.assembly)))
                return;
            _list.Clear();
            foreach (var a in assemblies)
                _list.Add(new LoadedAssembly(a));
            _presented = PresentedModuleManager(assemblies);
            if (_presented is not null)
                _list.Add(_presented);
        }

        /// <summary>
        /// Plan 1789: ModuleManager is listed as a loaded assembly, because the native layer replaces its patcher and mods (TweakScale's watch dog) check
        /// the list for it ("There's no Module Manager on this KSP installation!"). Its DLL in GameData is loaded for its metadata only (a load runs no code
        /// of it; a type is not used), so the entry's assembly, name and version are its own. Null when the game has no such DLL or a loaded assembly
        /// already is it.
        /// </summary>
        private static LoadedAssembly PresentedModuleManager(List<Assembly> assemblies)
        {
            if (assemblies.Exists(a => string.Equals(a.GetName().Name, "ModuleManager", StringComparison.Ordinal)))
                return null;
            // Plan 1912: the mods' root; without an install root, the stock GameData, read through the overlay when it is the protected corpus.
            // Plan 2018: a run over a protected install has an overlay holding only the mods the run enables, so the patcher's file is read from the install
            // (read only) when the overlay has none; the host presents ModuleManager either way, as the dependency check (NativeModLoader) assumes.
            var modsGameData = ModWriteOverlay.ModsRootOr(GameHooks.InstallRoot) is { } root ? System.IO.Path.Combine(root, "GameData") : null;
            var gameData = modsGameData is not null && System.IO.Directory.Exists(modsGameData) && System.IO.Directory.GetFiles(modsGameData, "ModuleManager*.dll").Length > 0
                ? modsGameData
                : GameHooks.StockGameData;
            if (gameData is null || !System.IO.Directory.Exists(gameData))
                return null;
            string best = null;
            Version bestVersion = null;
            foreach (var file in System.IO.Directory.GetFiles(gameData, "ModuleManager*.dll"))
            {
                try
                {
                    var name = AssemblyName.GetAssemblyName(file);
                    var version = name.Version ?? new Version(0, 0);
                    if (string.Equals(name.Name, "ModuleManager", StringComparison.Ordinal) && (best is null || version > bestVersion))
                    {
                        best = file;
                        bestVersion = version;
                    }
                }
                catch (Exception)
                {
                    // Not an assembly: not the patcher.
                }
            }
            if (best is null)
                return null;
            try
            {
                return new LoadedAssembly(Assembly.LoadFrom(best));
            }
            catch (Exception)
            {
                return null; // a DLL that does not load is not presented
            }
        }
    }

    /// <summary>
    /// The game assembly, then the mods' assemblies the host loaded (<see cref="PeriapsisSetAssemblies"/>). A static field (the corpus binds it with a
    /// field load; a property gave MissingFieldException). Plan 1635: the game assembly is listed first [P: Contract Configurator finds the type named
    /// <c>CelestialBody</c> in its contract configs only by searching this list, so the original lists the game's own assembly].
    /// </summary>
    public static LoadedAssembyList loadedAssemblies = new LoadedAssembyList();

    /// <summary>Plan 1620 (not a loader literal): the host sets the list.</summary>
    public static void PeriapsisSetAssemblies(List<Assembly> assemblies)
    {
        var all = new List<Assembly> { typeof(AssemblyLoader).Assembly };
        all.AddRange(assemblies.FindAll(a => a != typeof(AssemblyLoader).Assembly));
        loadedAssemblies.Refresh(all);
    }

    public static Type GetClassByName(Type baseType, string name)
    {
        Type found = null;
        loadedAssemblies.TypeOperation(t =>
        {
            if (found is null && t.Name == name && baseType.IsAssignableFrom(t))
                found = t;
        });
        return found;
    }

    public static List<Type> GetSubclassesOfParentClass(Type parent)
    {
        var list = new List<Type>();
        loadedAssemblies.TypeOperation(t =>
        {
            if (t != parent && parent.IsAssignableFrom(t))
                list.Add(t);
        });
        return list;
    }
}

/// <summary>The game database's folder tree; only the config entries are modelled.</summary>
public class UrlDir
{
    /// <summary>One top-level node of a config file.</summary>
    public class UrlConfig
    {
        public UrlConfig(string url, ConfigNode config)
        {
            this.url = url ?? "";
            this.config = config;
            type = config?.name ?? "";
            name = config?.GetValue("name") ?? type;
        }

        /// <summary>
        /// Plan 2024: a node of a file (the original's <c>UrlConfig(UrlFile, ConfigNode)</c>, which a mod's save calls: Kerbal Changelog's
        /// <c>ChangelogSettings.Save</c> threw MissingMethodException on it, so nothing reached the file).
        /// </summary>
        public UrlConfig(UrlFile parent, ConfigNode config)
            : this(parent is null ? "" : parent.url + "/" + (config?.name ?? ""), config)
        {
            this.parent = parent;
        }

        public string type { get; }

        /// <summary>The node's <c>name</c> value, else its type [P].</summary>
        public string name { get; }

        /// <summary>The file's path under GameData without extension, then the node's type [P].</summary>
        public string url { get; }

        public ConfigNode config { get; }

        /// <summary>Plan 1627: the file it came from (ModuleManager); null for a node the host gave by type [H: the host keeps no file objects per node].</summary>
        public UrlFile parent { get; internal set; }
    }

    /// <summary>
    /// Plan 1627: a folder's kind. Plan 1631: <c>GameData</c> is 3, measured: ModuleManager's mod-list step (compiled against the original's constant) found a
    /// child of the root typed 3 and none typed 0, 1, 2, 4, 5 or 6 [C]. The other values are [H].
    /// </summary>
    public enum DirectoryType
    {
        Unknown = 0,
        Parts = 1,
        GameData = 3,
    }

    /// <summary>Plan 1627: a file's kind by its extension (values [H]).</summary>
    public enum FileType
    {
        Unknown = 0,
        Config = 1,
        Model = 2,
        Texture = 3,
        Audio = 4,
        Assembly = 5,
        AssetBundle = 6,
    }

    /// <summary>Plan 1627: one file under GameData (ModuleManager and ReStock walk the tree; the configs inside are not parsed through it [H]).</summary>
    public class UrlFile
    {
        public UrlFile(UrlDir parent, System.IO.FileInfo info)
        {
            this.parent = parent;
            _diskPath = info.FullName;
            name = System.IO.Path.GetFileNameWithoutExtension(info.Name);
            fileExtension = info.Extension.TrimStart('.').ToLowerInvariant();
            fileType = fileExtension switch
            {
                "cfg" => FileType.Config,
                "mu" => FileType.Model,
                "dds" or "png" or "jpg" or "jpeg" or "tga" or "mbm" or "truecolor" => FileType.Texture,
                "wav" or "ogg" => FileType.Audio,
                "dll" => FileType.Assembly,
                _ => FileType.Unknown,
            };
        }

        /// <summary>
        /// Plan 2020: a config file known by its url alone (a node the database gave by type has no <see cref="UrlDir"/> here). Its url is the path it was
        /// given, so a config's <c>parent.url</c> is the file's path under GameData, as in the original (the visual enhancements mod reads it).
        /// </summary>
        internal UrlFile(string fileUrl)
        {
            fixedUrl = fileUrl ?? "";
            var cut = fixedUrl.LastIndexOf('/');
            name = cut < 0 ? fixedUrl : fixedUrl[(cut + 1)..];
            fileExtension = "cfg";
            fileType = FileType.Config;
        }

        private readonly string fixedUrl;
        private readonly string _diskPath;

        public UrlDir parent { get; }

        public string name { get; }

        public string fileExtension { get; }

        public FileType fileType { get; }

        /// <summary>
        /// The file's full path on disk. Plan 2163: a file known by its url alone has the path the original gives a database file: the mods' root, <c>GameData</c>,
        /// the url and <c>.cfg</c> (the mods' root is the run's overlay for a protected install, so a mod's save never reaches the install). It was empty, and
        /// Kerbal Changelog's save on quit threw "The value cannot be an empty string".
        /// </summary>
        public string fullPath => _diskPath ?? (fixedUrl is null || fixedUrl.Length == 0
            ? ""
            : System.IO.Path.Combine(Periapsis.ModHost.Native.Game.ModWriteOverlay.ModsRootOr(Periapsis.ModHost.Native.Game.GameHooks.InstallRoot) ?? "", "GameData", fixedUrl.Replace('/', System.IO.Path.DirectorySeparatorChar) + ".cfg"));

        /// <summary>The path under GameData without the extension, with forward slashes.</summary>
        public string url => fixedUrl ?? (parent is null || parent.url.Length == 0 ? name : parent.url + "/" + name);

        public List<UrlConfig> configs { get; } = new List<UrlConfig>();

        /// <summary>Plan 1628: adds a top-level node to the file (ModuleManager writes its patched nodes back this way).</summary>
        public void AddConfig(ConfigNode node)
        {
            if (node is null)
                return;
            configs.Add(new UrlConfig(url + "/" + node.name, node) { parent = this });
        }

        /// <summary>
        /// Plan 2024: writes the file's top-level nodes to its own path (the original's <c>UrlFile.SaveConfigs</c>; a mod keeps its settings in a file of its
        /// GameData folder, which GameDatabase reads back on the next start). The path is under the mods' root, so a protected install writes to the run's overlay.
        /// Without this stub the mod's save threw MissingMethodException and nothing was written (Kerbal Changelog's seen versions).
        /// </summary>
        public void SaveConfigs()
        {
            if (fullPath.Length == 0)
                return; // a file with no place on disk (a node the host gave with no file) has nothing to write to
            var root = new ConfigNode("root");
            foreach (var c in configs)
                if (c.config is not null)
                    root.nodes.Add(c.config);
            root.Save(fullPath);
        }
    }

    /// <summary>Plan 1633: a url split at its slashes (B9PartSwitch).</summary>
    public class UrlIdentifier
    {
        private readonly string[] _parts;

        public UrlIdentifier(string url)
        {
            this.url = url ?? "";
            _parts = this.url.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public string url { get; }

        public int urlDepth => _parts.Length - 1;

        public string this[int index] => _parts[index];
    }

    /// <summary>Plan 1633: the folder at a url under this one (ReStock), or null.</summary>
    public UrlDir GetDirectory(string url)
    {
        var dir = this;
        foreach (var part in (url ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
        {
            UrlDir next = null;
            foreach (var c in dir.children)
                if (string.Equals(c.name, part, StringComparison.OrdinalIgnoreCase) && c.name.Length > 0)
                {
                    next = c;
                    break;
                }
            if (next == null)
                return null;
            dir = next;
        }
        return dir;
    }

    /// <summary>Plan 1628: this folder and every folder below it (depth first).</summary>
    public IEnumerable<UrlDir> AllDirectories
    {
        get
        {
            yield return this;
            foreach (var c in children)
            {
                if (c._isPatchMarker && !_isPatchMarker)
                    yield return c; // the marker itself is a folder of the tree; the folders it lists are the root's own, already walked
                else
                    foreach (var d in c.AllDirectories)
                        yield return d;
            }
        }
    }

    /// <summary>Plan 1628: every config file below this folder.</summary>
    public IEnumerable<UrlFile> AllConfigFiles
    {
        get
        {
            foreach (var f in AllFiles)
                if (f.fileType == FileType.Config)
                    yield return f;
        }
    }

    /// <summary>Plan 1628: every top-level node held by the files below (only nodes added to a file: the tree parses no file itself [H]).</summary>
    public IEnumerable<UrlConfig> AllConfigs
    {
        get
        {
            foreach (var f in AllConfigFiles)
                foreach (var c in f.configs)
                    yield return c;
        }
    }

    /// <summary>Plan 1628: the nodes of a type below this folder (<paramref name="recursive"/> false: this folder's own files only).</summary>
    public IEnumerable<UrlConfig> GetConfigs(string typeName, bool recursive)
    {
        foreach (var f in recursive ? AllConfigFiles : files)
            if (f.fileType == FileType.Config)
                foreach (var c in f.configs)
                    if (c.type == typeName)
                        yield return c;
    }

    private List<UrlDir> _children;
    private List<UrlFile> _files;
    private bool _isPatchMarker;

    public UrlDir(UrlDir parent, string path, DirectoryType type)
    {
        this.parent = parent;
        this.path = path ?? "";
        this.type = type;
        name = parent is null ? "" : System.IO.Path.GetFileName(this.path);
    }

    public UrlDir parent { get; }

    /// <summary>The folder's name ("" for GameData itself and for the root's GameData child, plan 1631).</summary>
    public string name { get; private set; }

    /// <summary>The folder's full path on disk.</summary>
    public string path { get; }

    public DirectoryType type { get; }

    /// <summary>The path under GameData, with forward slashes.</summary>
    public string url => parent is null || _isPatchMarker ? "" : parent.url.Length == 0 ? name : parent.url + "/" + name;

    /// <summary>The sub-folders, read from disk on first ask.</summary>
    public List<UrlDir> children
    {
        get
        {
            // Plan 1653: ReStock's asset blacklist resolves its lines from the root's child of type GameData (the marker below; its published source,
            // ResourceBlacklist.cs) and found none of its 177 stock urls (184 error lines a run). The marker lists the folders of the root: they hold no
            // parsed configs, so ModuleManager still patches nothing through it. Plan 2018: every folder, not only the stock ones. ReStock's install check
            // walks the same first child for its own url "ReStock/Plugins" and logged "could not find assembly url directory" when that folder was not listed.
            if (_isPatchMarker && parent is not null)
                return _children ??= parent.children.FindAll(c => !c._isPatchMarker);
            if (_children is null)
            {
                _children = new List<UrlDir>();
                // Plan 1631: the database root is GameData itself, but ModuleManager's mod list takes the first child of type GameData (measured: the
                // exception "Sequence contains no matching element" in ModListGenerator.GenerateModList) and its patch extraction one of that type
                // named "" (measured the same way: the type alone got past the mod list, the empty name past the extraction). The root gets one empty
                // child of that type and name: ModuleManager walks nothing (no files, no folders), patches nothing (0 patches) and its thread ends,
                // because our sim applies the patches itself [C: ModuleManagerLoaderTests].
                if (parent is null && type == DirectoryType.GameData && !_isPatchMarker)
                    _children.Add(new UrlDir(this, path, DirectoryType.GameData) { _isPatchMarker = true, name = "", _files = new List<UrlFile>() });
                if (!_isPatchMarker && System.IO.Directory.Exists(path))
                    foreach (var d in System.IO.Directory.GetDirectories(path))
                        _children.Add(new UrlDir(this, d, string.Equals(System.IO.Path.GetFileName(d), "Parts", StringComparison.OrdinalIgnoreCase) ? DirectoryType.Parts : DirectoryType.Unknown));
                // Plan 1653: with the mods in a folder of their own, the stock folders (Squad, SquadExpansion) of the install's GameData join the root, read
                // only, as they sit beside the mods in the original's tree (ReStock's asset blacklist found none of its stock urls: 184 error lines a run).
                if (parent is null && type == DirectoryType.GameData && !_isPatchMarker
                    && Periapsis.ModHost.Native.Game.GameHooks.StockGameData is { } stock && System.IO.Directory.Exists(stock)
                    && !string.Equals(System.IO.Path.GetFullPath(stock).TrimEnd('/', '\\'), System.IO.Path.GetFullPath(path).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase))
                    foreach (var d in System.IO.Directory.GetDirectories(stock))
                    {
                        var dirName = System.IO.Path.GetFileName(d);
                        // The install's copy wins over a partial one under the mods' root (a test copy holds Squad/Resources only).
                        if (dirName.StartsWith("Squad", StringComparison.Ordinal))
                        {
                            _children.RemoveAll(c => string.Equals(c.name, dirName, StringComparison.OrdinalIgnoreCase));
                            _children.Add(new UrlDir(this, d, DirectoryType.Unknown));
                        }
                    }
            }
            return _children;
        }
    }

    /// <summary>The files, read from disk on first ask.</summary>
    public List<UrlFile> files
    {
        get
        {
            if (_files is null)
            {
                _files = new List<UrlFile>();
                if (System.IO.Directory.Exists(path))
                    foreach (var f in System.IO.Directory.GetFiles(path))
                        _files.Add(new UrlFile(this, new System.IO.FileInfo(f)));
            }
            return _files;
        }
    }

    /// <summary>Every file below this folder (depth first).</summary>
    public IEnumerable<UrlFile> AllFiles
    {
        get
        {
            foreach (var f in files)
                yield return f;
            foreach (var c in children)
            {
                // Plan 2163: the root's marker child lists the root's own folders (an alias), so a walk of the root took every file twice and ReStock
                // logged each of its lists twice. Walked from the marker itself, the folders are listed once.
                if (c._isPatchMarker && !_isPatchMarker)
                    continue;
                foreach (var f in c.AllFiles)
                    yield return f;
            }
        }
    }
}

/// <summary>Plan 1620: the editor's handle (no editor logic runs in the layer; a mod reading <c>fetch</c> outside the editor sees null, as in flight).</summary>
/// <summary>Plan 1634 (Firespitter): the editor's base, which holds the screen shown.</summary>
public class EditorLogicBase : UnityEngine.MonoBehaviour
{
    public EditorScreen editorScreen;
}

public partial class EditorLogic : EditorLogicBase
{
    public static EditorLogic fetch;

    /// <summary>The craft being built: plan 1626 fills it from the editor's craft (its parts with their modules and resources; the host rebuilds it on change).</summary>
    public ShipConstruct ship = new ShipConstruct();

    /// <summary>
    /// Plan 1626: the craft's root part, or null. Plan 1633: static, as B9PartSwitch.dll binds it (modsigs: <c>static Part get_RootPart()</c>) [C]; the
    /// instance form threw "method not found" there. The load census compares names and signatures, not the static flag, so it counted it present.
    /// </summary>
    public static Part RootPart => fetch != null && fetch.ship.parts.Count > 0 ? fetch.ship.parts[0] : CreatingCraftRoot();

    /// <summary>
    /// Plan 1917: the parts the host is making now (<c>NativeModuleProvider.WithEditorPart</c> sets it to the vessel's list). A part's Start runs while
    /// the host creates it, before the craft's list holds it, and with no craft in the editor the craft's root is the part being made, the last of this
    /// list. FAR's geometry setup read a null root in those throwaway editor parts (20 a launch).
    /// </summary>
    public static System.Collections.Generic.List<Part> CreatingParts;

    private static Part CreatingCraftRoot() => CreatingParts is { Count: > 0 } parts ? parts[parts.Count - 1] : null;

    /// <summary>Plan 1626: the parts of the craft in tree order (the host's order, root first).</summary>
    public static List<Part> SortedShipList => fetch != null ? new List<Part>(fetch.ship.parts) : new List<Part>();

    public UnityEngine.Camera editorCamera;

    public TMPro.TMP_InputField shipDescriptionField;

    public TMPro.TMP_InputField shipNameField;

    /// <summary>Plan 1626: the editor's input lock (kept as a lock id; our editor does not read it [H]).</summary>
    public void Lock(bool lockExit, bool lockSave, bool lockLaunch, string lockID) => InputLockManager.SetControlLock(lockID);

    public void Unlock(string lockID) => InputLockManager.RemoveControlLock(lockID);
}

/// <summary>Plan 1620: a craft in the editor (4 corpus DLLs name it).</summary>
public class ShipConstruct : IShipconstruct // plan 1683: the autopilot's fuel-flow simulation takes either through the interface
{
    public string shipName = "";

    /// <summary>Plan 1626: where the craft is built, and its size (metres; the host leaves it zero [H]).</summary>
    public EditorFacility shipFacility = EditorFacility.VAB;

    public UnityEngine.Vector3 shipSize;

    public string shipDescription = "";

    public List<Part> parts = new List<Part>();

    public List<Part> Parts => parts;

    /// <summary>Plan 1622: rebuilds the craft's resource sets (nothing to rebuild: totals are summed when asked).</summary>
    public void UpdateResourceSets()
    {
    }

    /// <summary>Plan 1622: a resource's amount and capacity over the craft's parts' own tanks (no flow rules) [H].</summary>
    public void GetConnectedResourceTotals(int id, bool simulate, out double amount, out double maxAmount, bool pulling = true)
    {
        amount = 0;
        maxAmount = 0;
        foreach (var p in parts)
            foreach (var r in p.Resources)
                if (r.resourceName.GetHashCode() == id)
                {
                    amount += r.amount;
                    maxAmount += r.maxAmount;
                }
    }
}

/// <summary>Plan 1620: an object told after its fields were loaded (SCANsat).</summary>
public interface IPersistenceLoad
{
    void PersistenceLoad();
}

/// <summary>Plan 1620: an object told before its fields are saved (SCANsat).</summary>
public interface IPersistenceSave
{
    void PersistenceSave();
}

namespace UnityEngine
{
    /// <summary>A double-precision 2-vector (the game's, under the engine's namespace).</summary>
    public struct Vector2d
    {
        public double x;
        public double y;

        public Vector2d(double x, double y)
        {
            this.x = x;
            this.y = y;
        }

        public static Vector2d zero => new Vector2d(0, 0);

        public double magnitude => Math.Sqrt(x * x + y * y);

        public static Vector2d operator +(Vector2d a, Vector2d b) => new Vector2d(a.x + b.x, a.y + b.y);

        public static Vector2d operator -(Vector2d a, Vector2d b) => new Vector2d(a.x - b.x, a.y - b.y);

        public static Vector2d operator *(Vector2d a, double d) => new Vector2d(a.x * d, a.y * d);

        // Plan 1628: the members ModuleManager binds.
        public static Vector2d operator *(double d, Vector2d a) => new Vector2d(a.x * d, a.y * d);

        public static Vector2d operator /(Vector2d a, double d) => new Vector2d(a.x / d, a.y / d);

        public double sqrMagnitude => x * x + y * y;

        public Vector2d normalized
        {
            get
            {
                var m = magnitude;
                return m > 1e-15 ? new Vector2d(x / m, y / m) : zero;
            }
        }

        /// <summary>Plan 1628: to a 3-vector with z 0.</summary>
        public static implicit operator Vector3d(Vector2d v) => new Vector3d(v.x, v.y, 0);
    }
}
