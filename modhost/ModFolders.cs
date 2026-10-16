// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Api;

namespace Periapsis.ModHost;

/// <summary>
/// The mod folder convention of the spike: <c>&lt;mods root&gt;/&lt;mod&gt;/plugins/*.dll</c> hold the mod's plugin assemblies, <c>&lt;mod&gt;/assets/</c> its
/// models (glTF), shaders (<c>.gdshader</c> text) and resource packs. No manifest: the folder is the mod, the plugin attribute names the plugin.
/// </summary>
public static class ModFolders
{
    public const string PluginsFolder = "plugins";
    public const string AssetsFolder = "assets";

    /// <summary>Mod folders under a root, in ordinal name order (the load order).</summary>
    public static IReadOnlyList<string> ListMods(string modsRoot) =>
        Directory.Exists(modsRoot)
            ? Directory.GetDirectories(modsRoot).OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal).ToList()
            : Array.Empty<string>();

    /// <summary>Plugin assemblies of one mod folder, in ordinal name order.</summary>
    public static IReadOnlyList<string> ListPlugins(string modFolder)
    {
        var dir = Path.Combine(modFolder, PluginsFolder);
        return Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.dll").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToList()
            : Array.Empty<string>();
    }

    /// <summary>Loads every plugin of every mod folder into the catalogue, one result per plugin file. A failing plugin never stops the next.</summary>
    public static IReadOnlyList<(string Mod, string File, PluginLoadResult Result)> LoadAll(ModCatalogue catalogue, string modsRoot)
    {
        var results = new List<(string, string, PluginLoadResult)>();
        foreach (var mod in ListMods(modsRoot))
        {
            foreach (var dll in ListPlugins(mod))
                results.Add((Path.GetFileName(mod), Path.GetFileName(dll), catalogue.LoadPlugin(dll, mod)));
        }
        return results;
    }
}

/// <summary>A plain tank-set implementing <see cref="IPartModuleContext"/>: what a host that has no vessel (a test, the harness) hands a module.</summary>
public sealed class SimpleModuleContext : IPartModuleContext
{
    private readonly Dictionary<string, double> _amount = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _capacity = new(StringComparer.Ordinal);

    public SimpleModuleContext(string partName)
    {
        PartName = partName;
    }

    public double DeltaTime { get; set; }

    public double UniversalTime { get; set; }

    public string PartName { get; }

    public SimpleModuleContext WithTank(string resource, double amount, double capacity)
    {
        _amount[resource] = amount;
        _capacity[resource] = capacity;
        return this;
    }

    public double GetResource(string resourceName) => _amount.TryGetValue(resourceName, out var v) ? v : 0.0;

    public double AddResource(string resourceName, double amount)
    {
        if (!_amount.TryGetValue(resourceName, out var have))
            return 0.0;
        var next = Math.Clamp(have + amount, 0.0, _capacity[resourceName]);
        _amount[resourceName] = next;
        return next - have;
    }
}
