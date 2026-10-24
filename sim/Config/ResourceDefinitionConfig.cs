// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Config;

/// <summary>
/// Maps config <c>RESOURCE_DEFINITION</c> nodes → <see cref="ResourceDefinition"/>
/// (docs/09 §1.6 name + density minimum). The config's <c>density</c> is tonnes per unit; it is
/// converted once here, so every <see cref="ResourceDefinition"/> holds kg per unit (plan 053).
/// Unknown pairs are ignored. Not a claim of stock file fidelity beyond the key names used.
/// </summary>
public static class ResourceDefinitionConfig
{
    public const string NodeName = "RESOURCE_DEFINITION";

    /// <summary>Parse a single node. Requires <c>name</c>; <c>density</c> defaults to 0 if absent.</summary>
    public static ResourceDefinition FromNode(ConfigNode node)
    {
        Guard.ThrowIfNull(node);
        if (!string.Equals(node.Name, NodeName, StringComparison.Ordinal))
            throw new ArgumentException($"Expected node name '{NodeName}', got '{node.Name}'.", nameof(node));

        var nameVals = node.GetValues("name");
        if (nameVals.Count == 0 || string.IsNullOrWhiteSpace(nameVals[0]))
            throw new InvalidOperationException($"{NodeName} missing required key 'name'.");

        var density = 0.0;
        var densVals = node.GetValues("density");
        if (densVals.Count > 0)
        {
            if (!double.TryParse(densVals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out density))
                throw new InvalidOperationException($"{NodeName} key 'density' is not a number: '{densVals[0]}'.");
            if (density < 0)
                throw new InvalidOperationException($"{NodeName} density must be ≥ 0.");
        }

        // Config density is tonnes/unit; ResourceDefinition is sim-facing kg/unit.
        return ResourceDefinition.Create(nameVals[0], Units.MassUnits.TonnesToKg(density));
    }

    /// <summary>All top-level (and nested) <c>RESOURCE_DEFINITION</c> nodes in document order.</summary>
    public static IReadOnlyList<ResourceDefinition> FromTree(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<ResourceDefinition>();
        Collect(file.Nodes, list);
        return list;
    }

    /// <summary>Parse text; return every definition found.</summary>
    public static IReadOnlyList<ResourceDefinition> ParseAll(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FromTree(result.File);
    }

    /// <summary>Parse text; return the first definition (throws if none).</summary>
    public static ResourceDefinition Parse(string configText)
    {
        var all = ParseAll(configText);
        if (all.Count == 0)
            throw new InvalidOperationException($"No {NodeName} node found.");
        return all[0];
    }

    /// <summary>
    /// Walk <c>*.cfg</c> files under a directory, collect all <c>RESOURCE_DEFINITION</c>
    /// nodes, and return a name→density map (first definition per name wins).
    /// Densities are kg/unit (converted from the config's tonnes/unit in <see cref="FromNode"/>).
    /// Isolates per-file errors: a bad cfg does not abort the walk.
    /// </summary>
    public static IReadOnlyDictionary<string, double> DensitiesKgPerUnitFromDirectory(
        string directory)
    {
        Guard.ThrowIfNull(directory);
        if (!Directory.Exists(directory))
            return new Dictionary<string, double>(StringComparer.Ordinal);
        return DensitiesKgPerUnit(Periapsis.Data.Content.ConfigDatabase.Build(directory));
    }

    /// <summary>Plan 625: the name→density map (kg/unit) of every <c>RESOURCE_DEFINITION</c> in an already-parsed database (first definition per name wins, a mod's resources included).</summary>
    public static IReadOnlyDictionary<string, double> DensitiesKgPerUnit(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var file in database.ParsedFiles)
        {
            try
            {
                foreach (var def in FromTree(file.File!))
                {
                    if (!map.ContainsKey(def.Name))
                        map[def.Name] = def.DensityKgPerUnit;
                }
            }
            catch
            {
                // Isolate per-file errors
            }
        }

        return map;
    }

    /// <summary>
    /// Plan 415: the <c>unitCost</c> (funds per unit) of every <c>RESOURCE_DEFINITION</c> under a directory, by resource name (first definition per name wins; a definition with no
    /// <c>unitCost</c> costs 0). Per-file errors are isolated like <see cref="DensitiesKgPerUnitFromDirectory"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, double> UnitCostsFromDirectory(string directory)
    {
        Guard.ThrowIfNull(directory);
        if (!Directory.Exists(directory))
            return new Dictionary<string, double>(StringComparer.Ordinal);
        return UnitCosts(Periapsis.Data.Content.ConfigDatabase.Build(directory));
    }

    /// <summary>Plan 625: the unit costs of every <c>RESOURCE_DEFINITION</c> in an already-parsed database (see <see cref="UnitCostsFromDirectory"/>).</summary>
    public static IReadOnlyDictionary<string, double> UnitCosts(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var file in database.ParsedFiles)
        {
            try
            {
                CollectUnitCosts(file.File!.Nodes, map);
            }
            catch
            {
                // Isolate per-file errors
            }
        }
        return map;
    }

    private static void CollectUnitCosts(IEnumerable<ConfigNode> nodes, Dictionary<string, double> map)
    {
        foreach (var n in nodes)
        {
            if (string.Equals(n.Name, NodeName, StringComparison.Ordinal))
            {
                var names = n.GetValues("name");
                if (names.Count > 0 && !string.IsNullOrWhiteSpace(names[0]) && !map.ContainsKey(names[0].Trim()))
                {
                    var costs = n.GetValues("unitCost");
                    map[names[0].Trim()] = costs.Count > 0 && double.TryParse(costs[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var c) && c >= 0 ? c : 0.0;
                }
            }
            CollectUnitCosts(n.Nodes, map);
        }
    }

    private static void Collect(IEnumerable<ConfigNode> nodes, List<ResourceDefinition> list)
    {
        foreach (var n in nodes)
        {
            if (string.Equals(n.Name, NodeName, StringComparison.Ordinal))
                list.Add(FromNode(n));
            Collect(n.Nodes, list);
        }
    }
}
