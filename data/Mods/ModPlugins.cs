// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using System.Runtime.Loader;

namespace Periapsis.Data.Mods;

/// <summary>
/// Plan 1522 (ADR-019): finds the mod support that is installed. A mod is a class implementing <see cref="IPeriapsisMod"/> (with a parameterless constructor) in an assembly named
/// <c>Periapsis.Mod.*</c>, either already loaded or a file of that name beside the running program (a project reference copies it there). Found once, sorted by assembly name. An assembly that cannot
/// be loaded or a mod that cannot be built throws: a broken mod is reported, not skipped.
/// </summary>
public static class ModPlugins
{
    /// <summary>The assembly name prefix of mod support.</summary>
    public const string AssemblyPrefix = "Periapsis.Mod.";

    private static readonly Lazy<IReadOnlyList<IPeriapsisMod>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly object EnabledLock = new();
    private static IReadOnlySet<string> _disabledBundled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static IReadOnlyList<IPeriapsisMod>? _enabled;

    /// <summary>
    /// Every mod found, switched on or off (in assembly-name order). A bundled mod the player switched off is in it too: it is found, but not enabled.
    /// </summary>
    public static IReadOnlyList<IPeriapsisMod> Discovered => Found.Value;

    /// <summary>
    /// Every enabled mod, in assembly-name order: <see cref="Discovered"/> without the bundled mods the player switched off (plan 2029). The registries, the sessions
    /// and the heads read this, so a switched-off mod contributes nothing.
    /// </summary>
    public static IReadOnlyList<IPeriapsisMod> Installed
    {
        get
        {
            lock (EnabledLock)
                return _enabled ??= EnabledOf(Found.Value, _disabledBundled);
        }
    }

    /// <summary>
    /// Plan 2029: the ids of the bundled mods the player switched off, as the start read them (<c>BundledModsSettings</c>, or the harness argument
    /// <c>-bundled-disable</c>). Empty means every bundled mod is on.
    /// </summary>
    public static IReadOnlyCollection<string> DisabledBundled => _disabledBundled;

    /// <summary>
    /// Plan 2029: sets the switched-off bundled mods (see <see cref="DisabledBundled"/>). Called once at start, before anything reads <see cref="Installed"/> or a registry
    /// that reads it (those keep the set they were first read with).
    /// </summary>
    public static void SetDisabledBundled(IEnumerable<string> ids)
    {
        lock (EnabledLock)
        {
            _disabledBundled = new HashSet<string>(ids.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()), StringComparer.OrdinalIgnoreCase);
            _enabled = null;
        }
    }

    /// <summary>
    /// Plan 2029: the mods of <paramref name="mods"/> that are on: every mod except a bundled one whose id is in <paramref name="disabledBundled"/>. A pure rule, so a test
    /// reads it without an install.
    /// </summary>
    public static IReadOnlyList<IPeriapsisMod> EnabledOf(IEnumerable<IPeriapsisMod> mods, IReadOnlySet<string> disabledBundled) =>
        mods.Where(mod => !(mod.Bundled && disabledBundled.Contains(mod.Id))).ToList();

    /// <summary>Plan 2029: the bundled mods (<see cref="IPeriapsisMod.Bundled"/>), on or off, in assembly-name order: the rows of the Mods page's bundled list.</summary>
    public static IReadOnlyList<IPeriapsisMod> Bundled => Found.Value.Where(mod => mod.Bundled).ToList();

    /// <summary>
    /// Plan 2029: whether a mod head assembly is on. A head assembly is <c>Periapsis.Mod.&lt;X&gt;.Head</c>; it is on unless the Sim mod <c>Periapsis.Mod.&lt;X&gt;</c> is found and
    /// switched off. Any other assembly is on.
    /// </summary>
    public static bool IsEnabledHeadAssembly(string assemblyName)
    {
        const string headSuffix = ".Head";
        if (!assemblyName.EndsWith(headSuffix, StringComparison.Ordinal))
            return true;
        var simName = assemblyName[..^headSuffix.Length];
        var sim = Found.Value.FirstOrDefault(mod => string.Equals(mod.GetType().Assembly.GetName().Name, simName, StringComparison.Ordinal));
        return sim is null || Installed.Contains(sim);
    }

    /// <summary>
    /// Plan 1808: every save file name the installed mods declare (<see cref="IPeriapsisMod.SaveFiles"/>), each once, in mod order. The core copies these beside each save point; a mod that is off
    /// keeps its files untouched (nothing reads or writes them, the copy is still made).
    /// </summary>
    public static IReadOnlyList<string> SaveFileNames
    {
        get
        {
            var names = new List<string>();
            // Plan 2029: every mod found, not only the enabled ones: a switched-off mod's files are still copied beside each save point (its own rule, 1808 Design 2).
            foreach (var mod in Discovered)
                foreach (var name in mod.SaveFiles)
                    if (!names.Contains(name, StringComparer.Ordinal))
                        names.Add(name);
            return names;
        }
    }

    /// <summary>Plan 1525: the model objects of <paramref name="part"/> that installed mods say are never drawn (see <see cref="IPeriapsisMod.HiddenObjects"/>); empty when none. Asked once per definition by the head.</summary>
    public static IReadOnlyList<string> HiddenObjectsOf(Periapsis.Data.Parts.PartDefinition part)
    {
        List<string>? names = null;
        foreach (var mod in Installed)
            foreach (var name in mod.HiddenObjects(part))
                (names ??= new List<string>()).Add(name);
        return names ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>Plan 1531: lets every installed mod read the models of <paramref name="parts"/> (see <see cref="IPeriapsisMod.ResolvePartModels"/>); returns the number of parts that got numbers, summed.</summary>
    public static int ResolvePartModels(IReadOnlyList<Periapsis.Data.Parts.PartDefinition> parts, string installRoot)
    {
        var resolved = 0;
        foreach (var mod in Installed)
            resolved += mod.ResolvePartModels(parts, installRoot);
        return resolved;
    }

    /// <summary>Plan 1649: every installed mod's <see cref="IPeriapsisMod.PatchGuards"/>.</summary>
    public static IReadOnlyList<PatchGuard> PatchGuards => FoundGuards.Value;

    private static readonly Lazy<IReadOnlyList<PatchGuard>> FoundGuards = new(() => Installed.SelectMany(m => m.PatchGuards).ToList(), LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<Assembly>> FoundAssemblies = new(LoadAssemblies, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Plan 1532: every mod assembly (<c>Periapsis.Mod.*</c>, loaded or beside the program), in name order: the Sim projects and the Head projects. A head-side registry (<c>ModHeads</c>) scans these for its own interface.</summary>
    public static IReadOnlyList<Assembly> Assemblies => FoundAssemblies.Value;

    private static IReadOnlyList<IPeriapsisMod> Discover()
    {
        var mods = new List<IPeriapsisMod>();
        foreach (var assembly in Assemblies)
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IPeriapsisMod).IsAssignableFrom(type))
                {
                    // Plan 2029: every mod found; a switched-off bundled mod is left out of Installed, not out of Discovered (its save files still travel).
                    mods.Add((IPeriapsisMod)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Mod " + type.FullName + " could not be created.")));
                }
        return mods;
    }

    private static IReadOnlyList<Assembly> LoadAssemblies()
    {
        var assemblies = new SortedDictionary<string, Assembly>(StringComparer.Ordinal);
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            if (loaded.GetName().Name is { } name && name.StartsWith(AssemblyPrefix, StringComparison.Ordinal))
                assemblies[name] = loaded;
        var directory = AppContext.BaseDirectory;
        // The context this assembly is in, not the default one: under the Godot editor (a harness run) the game's assemblies are in the engine's own context, where the default one cannot find Periapsis.Data for a mod.
        var context = AssemblyLoadContext.GetLoadContext(typeof(ModPlugins).Assembly) ?? AssemblyLoadContext.Default;
        if (Directory.Exists(directory))
            foreach (var path in Directory.EnumerateFiles(directory, AssemblyPrefix + "*.dll"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!assemblies.ContainsKey(name))
                    assemblies[name] = context.LoadFromAssemblyPath(path);
            }

        return assemblies.Values.ToList();
    }
}
