using System.Collections.Generic;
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
        double? mass,
        string? title,
        string? category,
        ConfigNode sourceNode)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Part name is required.", nameof(name));
        Name = name.Trim();
        Mass = mass;
        Title = title;
        Category = category;
        SourceNode = sourceNode ?? throw new ArgumentNullException(nameof(sourceNode));
    }

    /// <summary>Required stock key <c>name</c> (part type id, not craft instance id).</summary>
    public string Name { get; }

    /// <summary>Dry mass from key <c>mass</c> when present and numeric (stock units as written — often tonnes).</summary>
    public double? Mass { get; }

    /// <summary>Raw <c>title</c> string (may be <c>#autoLOC_…</c>; not expanded).</summary>
    public string? Title { get; }

    /// <summary>Optional <c>category</c> string.</summary>
    public string? Category { get; }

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

        // Load LOD models
        GenericMesh originalModel = null;
        GenericMesh planetModelWithExaggeratedMoons = null;
        GenericMesh exaggeratedEverythingNoMoons = null;

        if (node.TryGetValue("OriginalModel", out string originalModelPath))
            originalModel = LoadGenericMesh(originalModelPath);

        if (node.TryGetValue("PlanetModelWithExaggeratedMoons", out string planetModelPath))
            planetModelWithExaggeratedMoons = LoadGenericMesh(planetModelPath);

        if (node.TryGetValue("ExaggeratedEverythingNoMoons", out string exaggeratedModelPath))
            exaggeratedEverythingNoMoons = LoadGenericMesh(exaggeratedModelPath);

        // If LOD models are not available, use a default sphere or shader representation
        if (originalModel == null)
            originalModel = CreateDefaultSphere();

        if (planetModelWithExaggeratedMoons == null)
            planetModelWithExaggeratedMoons = CreateDefaultSphere();

        if (exaggeratedEverythingNoMoons == null)
            exaggeratedEverythingNoMoons = CreateDefaultSphere();

        definition = new PartDefinition(names[0], mass, title, category, node)
        {
            OriginalModel = originalModel,
            PlanetModelWithExaggeratedMoons = planetModelWithExaggeratedMoons,
            ExaggeratedEverythingNoMoons = exaggeratedEverythingNoMoons
        };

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

    private static GenericMesh LoadGenericMesh(string path)
    {
        // Implement mesh loading logic here
        return new GenericMesh();
    }

    private static GenericMesh CreateDefaultSphere()
    {
        // Implement default sphere creation logic here
        // This could involve creating a simple sphere mesh or using a shader to represent it
        return new GenericMesh();
    }
}
