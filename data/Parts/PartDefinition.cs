using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Minimal part definition from a GameData-style <c>PART</c> node (docs/01 §5 / §7).
/// Retains the full node for later; does not expand localization.
/// </summary>
public sealed class PartDefinition
{
    public const string NodeName = "PART";

    public PartDefinition(
        string name,
        double? massTonnes,
        string? title,
        string? category,
        bool[]? attachRules,
        ConfigNode sourceNode)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Part name is required.", nameof(name));
        Name = name.Trim();
        MassTonnes = massTonnes;
        Title = title;
        Category = category;
        AttachRules = attachRules ?? new bool[5];
        SourceNode = sourceNode ?? throw new ArgumentNullException(nameof(sourceNode));
    }

    /// <summary>Required stock key <c>name</c> (part type id, not craft instance id).</summary>
    public string Name { get; }

    /// <summary>Dry mass from config key <c>mass</c> in tonnes (stock config units). Never converted in place — use <see cref="Periapsis.Sim.Units.MassUnits"/> at sim boundaries.</summary>
    public double? MassTonnes { get; }

    /// <summary>Raw <c>title</c> string (may be <c>#autoLOC_…</c>; not expanded).</summary>
    public string? Title { get; }

    /// <summary>Optional <c>category</c> string.</summary>
    public string? Category { get; }

    /// <summary>Attachment rules: 5-element bool array parsed from <c>attachRules</c> config key (docs/01 §9 item 2).
    /// Positions 0–2 correlate with node-kind gating; positions 3–4 have no clear correlation yet.
    /// Missing or malformed <c>attachRules</c> values are treated as <c>false</c> at that position.
    /// </summary>
    public bool[] AttachRules { get; }

    /// <summary>Full PART config node (opaque retention).</summary>
    public ConfigNode SourceNode { get; }

    /// <summary>
    /// Attachment points from <c>node_stack_*</c> / <c>node_attach</c> pairs (docs/01 §7.1).
    /// Invalid or non-node keys are ignored.
    /// </summary>
    public IReadOnlyList<AttachmentNode> GetAttachmentNodes() => AttachmentNode.ParseAll(this);

    /// <summary>
    /// Try map a <c>PART</c> node. Missing or empty <c>name</c> → <c>false</c> (skip policy for catalogue walks).
    /// </summary>
    public static bool TryParse(ConfigNode node, out PartDefinition? definition)
    {
        definition = null;
        Guard.ThrowIfNull(node);
        if (!string.Equals(node.Name, NodeName, StringComparison.Ordinal))
            return false;

        var names = node.GetValues("name");
        if (names.Count == 0 || string.IsNullOrWhiteSpace(names[0]))
            return false;

        double? mass = null;
        var massVals = node.GetValues("mass");
        if (massVals.Count > 0
            && double.TryParse(massVals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var m))
            mass = m;

        var title = FirstOrNull(node, "title");
        var category = FirstOrNull(node, "category");
        var attachRules = ParseAttachRules(FirstOrNull(node, "attachRules"));

        definition = new PartDefinition(names[0], mass, title, category, attachRules, node);

        return true;
    }

    /// <summary>Parse a text snippet containing one or more <c>PART</c> nodes; throws if config parse fails.</summary>
    public static PartDefinition Parse(string partText)
    {
        var all = PartCatalogue.FromText(partText);
        if (all.Parts.Count == 0)
            throw new InvalidOperationException("No PART node with a name key found.");
        return all.Parts[0];
    }

    private static string? FirstOrNull(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }

    /// <summary>
    /// This part's name normalised for joining against <c>CraftAssemblyPart.PartName</c>: dots become
    /// underscores, matching <see cref="PartCatalogue"/>'s key convention and
    /// <c>CraftDocument.GetPartName</c>'s. Any per-part lookup table keyed for runtime use must use
    /// this, not <see cref="Name"/> — a table keyed by the raw name silently matches nothing for
    /// every part whose name contains a dot.
    /// </summary>
    public string JoinKey => Name.Replace('.', '_');

    /// <summary>
    /// Extract drag-cube data from this part's own PART config node (same DRAG_CUBE/cube = ...
    /// nodes that DragCubeSet parses). Returns null when no drag cubes found.
    /// </summary>
    public IReadOnlyList<Data.Parts.DragCube>? TryGetDragCubes()
    {
        const string CubeKey = "cube";
        const string DragCubeNode = "DRAG_CUBE";
        var cubes = new List<Data.Parts.DragCube>();
        foreach (var child in SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, DragCubeNode, StringComparison.Ordinal))
                continue;
            foreach (var pair in child.Pairs)
            {
                if (!string.Equals(pair.Key, CubeKey, StringComparison.Ordinal))
                    continue;
                if (Data.Parts.DragCube.TryParseLine(pair.Value, out var cube, out _))
                    cubes.Add(cube!);
            }
        }
        return cubes.Count > 0 ? cubes : null;
    }

    private static bool[]? ParseAttachRules(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            return null;

        var parts = rawValue.Split(',');
        var result = new bool[5];

        for (int i = 0; i < Math.Min(parts.Length, 5); i++)
        {
            var part = parts[i].Trim();
            if (part == "1" || string.Equals(part, "True", StringComparison.OrdinalIgnoreCase))
                result[i] = true;
            else if (part == "0" || string.Equals(part, "False", StringComparison.OrdinalIgnoreCase))
                result[i] = false;
            // else: leave as default false
        }

        return result;
    }
}
