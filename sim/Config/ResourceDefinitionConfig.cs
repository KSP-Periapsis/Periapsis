using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Config;

/// <summary>
/// Maps config <c>RESOURCE_DEFINITION</c> nodes → <see cref="ResourceDefinition"/>
/// (docs/09 §1.6 name + density minimum). Density is mass per resource unit (kg/unit SI in sim tests).
/// Unknown pairs are ignored. Not a claim of stock file fidelity beyond the key names used.
/// </summary>
public static class ResourceDefinitionConfig
{
    public const string NodeName = "RESOURCE_DEFINITION";

    /// <summary>Parse a single node. Requires <c>name</c>; <c>density</c> defaults to 0 if absent.</summary>
    public static ResourceDefinition FromNode(ConfigNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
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

        return ResourceDefinition.Create(nameVals[0], density);
    }

    /// <summary>All top-level (and nested) <c>RESOURCE_DEFINITION</c> nodes in document order.</summary>
    public static IReadOnlyList<ResourceDefinition> FromTree(ConfigFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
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
