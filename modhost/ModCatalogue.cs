// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Periapsis.Api;

namespace Periapsis.ModHost;

/// <summary>The outcome of loading one plugin.</summary>
public sealed record PluginLoadResult(bool Success, string PluginId, string? Error, double LoadMs, IReadOnlyList<string> Modules);

/// <summary>The outcome of unloading one plugin and waiting for its load context to be collected.</summary>
public sealed record PluginUnloadReport(string PluginId, bool Collected, int GcRounds, double Ms, string? OnUnloadError);

/// <summary>
/// The catalogue of plugins and the part modules they registered (plan 288). One failing plugin is rejected or faulted and unloaded on its own;
/// every other plugin and its modules keep running (<c>docs/12</c> section 3.2 "load isolation"). Not thread-safe: the simulation thread owns it.
/// </summary>
public sealed class ModCatalogue
{
    /// <summary>Most garbage-collection rounds an unload waits for the collection of a context.</summary>
    public const int MaxGcRounds = 20;

    internal sealed class Registration
    {
        public string ModuleName = "";
        public string PluginId = "";
        public Func<IPartModule>? Factory;
    }

    internal sealed class LoadedPlugin
    {
        public string Id = "";
        public PluginLoadContext? Context;
        public IPlugin? Plugin;
        public readonly List<Registration> Registrations = new();
        public readonly List<ModuleInstance> Instances = new();
        public bool Faulted;
    }

    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Registration> _modules = new(StringComparer.Ordinal);
    private readonly List<LoadedPlugin> _faulted = new();
    private readonly List<string> _faultMessages = new();
    private readonly Action<string> _log;
    private int _contextCounter;

    public ModCatalogue(Action<string>? log = null)
    {
        _log = log ?? (_ => { });
    }

    /// <summary>Ids of the plugins that are loaded and not faulted.</summary>
    public IReadOnlyList<string> PluginIds => _plugins.Values.Where(p => !p.Faulted).Select(p => p.Id).OrderBy(s => s, StringComparer.Ordinal).ToList();

    /// <summary>Names of the registered part modules.</summary>
    public IReadOnlyList<string> ModuleNames => _modules.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList();

    /// <summary>Run-time faults so far, as text (<c>plugin id: what threw</c>).</summary>
    public IReadOnlyList<string> Faults => _faultMessages;

    /// <summary>
    /// Loads one plugin assembly. Everything that can go wrong (an unreadable or non-managed file, no plugin attribute, a level above this build's,
    /// zero or several <see cref="IPlugin"/> types, a throwing constructor or <see cref="IPlugin.OnLoad"/>, a clashing module name) becomes a failed
    /// result; the half-loaded plugin is unloaded and nothing it registered stays.
    /// </summary>
    public PluginLoadResult LoadPlugin(string dllPath, string modFolder)
    {
        var sw = Stopwatch.StartNew();
        var plugin = new LoadedPlugin();
        var error = TryLoad(plugin, dllPath, modFolder);

        if (error is not null)
        {
            _log("plugin " + Path.GetFileName(dllPath) + " rejected: " + error);
            var id = plugin.Id.Length > 0 ? plugin.Id : Path.GetFileNameWithoutExtension(dllPath);
            DropRegistrations(plugin);
            var rejected = ReleaseAndCollect(plugin, id);
            _log("plugin " + id + " unloaded after rejection, context collected: " + rejected.Collected + " (" + rejected.GcRounds + " rounds)");
            return new PluginLoadResult(false, id, error, sw.Elapsed.TotalMilliseconds, Array.Empty<string>());
        }

        _plugins[plugin.Id] = plugin;
        return new PluginLoadResult(true, plugin.Id, null, sw.Elapsed.TotalMilliseconds, plugin.Registrations.Select(r => r.ModuleName).ToList());
    }

    // NoInlining: an exception thrown by plugin code (its stack trace names plugin methods) must be dead before the collection loop runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string? TryLoad(LoadedPlugin plugin, string dllPath, string modFolder)
    {
        try
        {
            return LoadInto(plugin, dllPath, modFolder);
        }
        catch (Exception ex)
        {
            return Describe(ex);
        }
    }

    // NoInlining: the Assembly and Type locals of the load must not live in a frame that outlasts the plugin.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string? LoadInto(LoadedPlugin plugin, string dllPath, string modFolder)
    {
        if (!File.Exists(dllPath))
            return "file not found";
        var context = new PluginLoadContext(dllPath, "plugin-" + (++_contextCounter) + "-" + Path.GetFileNameWithoutExtension(dllPath));
        plugin.Context = context;
        System.Reflection.Assembly assembly;
        using (var stream = new MemoryStream(File.ReadAllBytes(dllPath)))
            assembly = context.LoadFromStream(stream);

        var attribute = assembly.GetCustomAttributes(typeof(PeriapsisPluginAttribute), false).OfType<PeriapsisPluginAttribute>().FirstOrDefault();
        if (attribute is null)
            return "assembly has no PeriapsisPlugin attribute";
        plugin.Id = attribute.Id;
        if (attribute.MinApiLevel > ApiInfo.Level)
            return "needs API level " + attribute.MinApiLevel + ", this build is level " + ApiInfo.Level;
        if (_plugins.ContainsKey(attribute.Id))
            return "a plugin with this id is already loaded";

        var entry = assembly.GetExportedTypes().Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface).ToList();
        if (entry.Count != 1)
            return "expected one IPlugin class, found " + entry.Count;
        plugin.Plugin = (IPlugin)Activator.CreateInstance(entry[0])!;
        plugin.Plugin.OnLoad(new PluginContext(this, plugin, modFolder));
        return null;
    }

    /// <summary>Makes one instance of a registered module for one part, or null when no plugin registered that name (or its plugin faulted).</summary>
    public ModuleInstance? CreateModule(string moduleName, IReadOnlyDictionary<string, string> config)
    {
        if (!_modules.TryGetValue(moduleName, out var registration) || registration.Factory is null)
            return null;
        var plugin = _plugins[registration.PluginId];
        ModuleInstance instance;
        try
        {
            var module = registration.Factory();
            module.OnInit(config);
            instance = new ModuleInstance(this, plugin, moduleName, module);
        }
        catch (Exception ex)
        {
            Fault(plugin, "module " + moduleName + " failed to start: " + Describe(ex));
            return null;
        }
        plugin.Instances.Add(instance);
        return instance;
    }

    /// <summary>Unloads a plugin on request and waits for its load context to be collected.</summary>
    public PluginUnloadReport? UnloadPlugin(string pluginId)
    {
        if (!_plugins.Remove(pluginId, out var plugin))
            return null;
        DropRegistrations(plugin);
        return ReleaseAndCollect(plugin, pluginId);
    }

    /// <summary>Unloads every plugin that faulted at run time (a step threw) and returns one report per plugin. Call it once per frame or step.</summary>
    public IReadOnlyList<PluginUnloadReport> ReapFaulted()
    {
        if (_faulted.Count == 0)
            return Array.Empty<PluginUnloadReport>();
        var reports = new List<PluginUnloadReport>();
        foreach (var plugin in _faulted.ToArray())
            reports.Add(ReleaseAndCollect(plugin, plugin.Id));
        _faulted.Clear();
        return reports;
    }

    private void Fault(LoadedPlugin plugin, string message)
    {
        if (plugin.Faulted)
            return;
        plugin.Faulted = true;
        _faultMessages.Add(plugin.Id + ": " + message);
        _log("plugin " + plugin.Id + " faulted: " + message);
        _plugins.Remove(plugin.Id);
        DropRegistrations(plugin);
        foreach (var instance in plugin.Instances)
            instance.Disable();
        _faulted.Add(plugin);
    }

    private void Register(LoadedPlugin plugin, string moduleName, Func<IPartModule> factory)
    {
        if (string.IsNullOrWhiteSpace(moduleName) || factory is null)
            throw new ArgumentException("module name and factory are required");
        if (_modules.ContainsKey(moduleName))
            throw new InvalidOperationException("module name " + moduleName + " is already registered");
        var registration = new Registration { ModuleName = moduleName, PluginId = plugin.Id, Factory = factory };
        _modules[moduleName] = registration;
        plugin.Registrations.Add(registration);
    }

    private void DropRegistrations(LoadedPlugin plugin)
    {
        foreach (var registration in plugin.Registrations)
        {
            if (_modules.TryGetValue(registration.ModuleName, out var current) && ReferenceEquals(current, registration))
                _modules.Remove(registration.ModuleName);
            registration.Factory = null; // a delegate into the plugin would keep its context alive
        }
        plugin.Registrations.Clear();
    }

    private PluginUnloadReport ReleaseAndCollect(LoadedPlugin plugin, string id)
    {
        var sw = Stopwatch.StartNew();
        var onUnloadError = CallOnUnload(plugin);
        foreach (var instance in plugin.Instances)
            instance.Disable();
        plugin.Instances.Clear();
        var weak = Detach(plugin);
        var rounds = 0;
        var collected = weak is null;
        while (!collected && rounds < MaxGcRounds)
        {
            rounds++;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            collected = !weak!.IsAlive;
        }
        return new PluginUnloadReport(id, collected, rounds, sw.Elapsed.TotalMilliseconds, onUnloadError);
    }

    // NoInlining: the plugin object is read in a frame that is gone before the collection loop runs (a live temp in the caller kept the context alive).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? CallOnUnload(LoadedPlugin plugin)
    {
        try
        {
            plugin.Plugin?.OnUnload();
            return null;
        }
        catch (Exception ex)
        {
            return Describe(ex);
        }
    }

    // NoInlining: after this returns the only path to the context is the weak reference.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference? Detach(LoadedPlugin plugin)
    {
        var context = plugin.Context;
        plugin.Plugin = null;
        plugin.Context = null;
        if (context is null)
            return null;
        var weak = new WeakReference(context);
        context.Unload();
        return weak;
    }

    // Only the message: an exception keeps its stack trace, and a stack trace keeps the plugin's types alive.
    private static string Describe(Exception ex) => ex.GetType().Name + ": " + ex.Message;

    private sealed class PluginContext : IPluginContext
    {
        private readonly ModCatalogue _owner;
        private readonly LoadedPlugin _plugin;

        public PluginContext(ModCatalogue owner, LoadedPlugin plugin, string modFolder)
        {
            _owner = owner;
            _plugin = plugin;
            ModFolder = modFolder;
        }

        public int ApiLevel => ApiInfo.Level;

        public string ModFolder { get; }

        public void RegisterPartModule(string moduleName, Func<IPartModule> factory) => _owner.Register(_plugin, moduleName, factory);

        public void Log(string message) => _owner._log("[" + _plugin.Id + "] " + message);
    }

    /// <summary>One module on one part. Calls into the plugin go through here so a throw faults that plugin, not the caller.</summary>
    public sealed class ModuleInstance
    {
        private readonly ModCatalogue _owner;
        private LoadedPlugin? _plugin;
        private IPartModule? _module;

        internal ModuleInstance(ModCatalogue owner, LoadedPlugin plugin, string name, IPartModule module)
        {
            _owner = owner;
            _plugin = plugin;
            ModuleName = name;
            _module = module;
        }

        public string ModuleName { get; }

        /// <summary>False once the module was disabled (its plugin faulted or was unloaded).</summary>
        public bool Active => _module is not null;

        /// <summary>Runs one step. Returns false (and the plugin is faulted, to be reaped) when the module threw or was already disabled.</summary>
        public bool Step(IPartModuleContext context)
        {
            var module = _module;
            var plugin = _plugin;
            if (module is null || plugin is null)
                return false;
            try
            {
                module.OnFixedSimStep(context);
                return true;
            }
            catch (Exception ex)
            {
                _owner.Fault(plugin, "module " + ModuleName + " threw in OnFixedSimStep: " + Describe(ex));
                return false;
            }
        }

        internal void Disable()
        {
            _module = null;
            _plugin = null;
        }
    }
}
