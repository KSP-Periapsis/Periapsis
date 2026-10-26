// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
        ScaleKey = ReadFactor(sourceNode, "scale", 1.0);
        RescaleFactor = ReadFactor(sourceNode, "rescaleFactor", AbsentRescaleFactor);
        TechRequired = FirstOrNull(sourceNode, "TechRequired")?.Trim() is { Length: > 0 } tech ? tech : null;
        Cost = ReadNumber(sourceNode, "cost");
        EntryCost = ReadNumber(sourceNode, "entryCost");
        TechHidden = string.Equals(FirstOrNull(sourceNode, "TechHidden")?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The file's <c>TechHidden = true</c> (plan 410): a part the original keeps out of its part lists (a superseded copy of a part).</summary>
    public bool TechHidden { get; }

    /// <summary>
    /// True when the original never lists the part in the editor (plan 410): <c>TechHidden</c>, or a category of <c>none</c> or <c>-1</c>, or no category at all (the prebuilt flag and the crew figures).
    /// Such a part still resolves by name, so a craft file that names it loads.
    /// </summary>
    public bool HiddenFromCatalogue =>
        TechHidden
        || string.IsNullOrWhiteSpace(Category)
        || string.Equals(Category.Trim(), "none", StringComparison.OrdinalIgnoreCase)
        || Category.Trim() == "-1";

    /// <summary>
    /// The tech node that unlocks this part in a science or career game (<c>TechRequired</c>, plan 407): a node id of <c>TechTree.cfg</c>, <c>Unresearcheable</c> (a part the tree never unlocks) or null
    /// (the 5 prebuilt parts of the install: flag and the EVA figures, which carry none and are always available).
    /// </summary>
    public string? TechRequired { get; }

    /// <summary>The part's <c>cost</c> in funds, or null when the file states none.</summary>
    public double? Cost { get; }

    /// <summary>The funds a career game charges once to unlock the part inside its node (<c>entryCost</c>), or null when the file states none.</summary>
    public double? EntryCost { get; }

    private static double? ReadNumber(ConfigNode node, string key) =>
        FirstOrNull(node, key) is { } text && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;

    /// <summary>The value of an absent <c>rescaleFactor</c> key (docs/01 §7.1 "Units of a node position", docs/09 rule 1).</summary>
    public const double AbsentRescaleFactor = 1.25;

    /// <summary>
    /// Config key <c>scale</c> (absent or unparseable → 1). It multiplies attach-node positions but is not
    /// applied to the drawn model (the mesh is already authored in <c>scale</c> units). Plan 093; node rule
    /// <b>[C]</b>, 1,028 of 1,037 craft <c>attN</c> values (docs/01 §7.1 "Units of a node position").
    /// </summary>
    public double ScaleKey { get; }

    /// <summary>
    /// Config key <c>rescaleFactor</c> (absent or unparseable → <see cref="AbsentRescaleFactor"/>, 1.25).
    /// Plan 093; node rule <b>[C]</b> (census above), model rule <b>[P]</b> (see <see cref="ModelScale"/>).
    /// </summary>
    public double RescaleFactor { get; }

    /// <summary>
    /// Factor from a config attach-node position to metres: <see cref="ScaleKey"/> × <see cref="RescaleFactor"/>.
    /// Directions are never scaled. <b>[C]</b> — 1,028 of 1,037 resolved <c>attN</c> values in the install's
    /// craft; the 9 misses are variant-moved <c>bottom</c> nodes (docs/01 §7.1 "Units of a node position").
    /// </summary>
    public double NodeScale => ScaleKey * RescaleFactor;

    /// <summary>
    /// Factor applied to the drawn model: <see cref="RescaleFactor"/> only, not <see cref="ScaleKey"/>.
    /// <b>[P]</b> — one part measured live (the mesh top of a <c>scale = 0.1</c> engine sits at config node ×
    /// <c>scale</c>, and × 1.25 gives the saved node and the 1.25 m diameter) plus the drag-cube rule (docs/09 rule 1).
    /// </summary>
    public double ModelScale => RescaleFactor;

    private static double ReadFactor(ConfigNode node, string key, double absent)
    {
        var vals = node.GetValues(key);
        if (vals.Count > 0
            && double.TryParse(vals[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v))
            return v;
        return absent;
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

    /// <summary>
    /// Plan 148: directory of the <c>.cfg</c> file this PART node came from; null when parsed from text. Legacy
    /// <c>mesh = x.mu</c> keys are relative to it (docs/03 model-resolution rule). Set by
    /// <see cref="PartCatalogue.FromDirectory"/>.
    /// </summary>
    public string? ConfigDirectory { get; internal set; }

    /// <summary>
    /// Plan 663: the names of this part's <c>MODULE</c> nodes this build does not implement (a third-party plugin's modules), set by <see cref="PartCatalogue"/> when it is built;
    /// empty for a stock part. The part loads and works without them; <see cref="ModuleSupport"/> says what counts as implemented.
    /// </summary>
    public IReadOnlyList<string> UnsupportedModules { get; internal set; } = Array.Empty<string>();

    /// <summary>Full PART config node (opaque retention).</summary>
    public ConfigNode SourceNode { get; }

    private PartVariantsEntry? _variants;
    private bool _variantsRead;

    /// <summary>The part's <c>ModulePartVariants</c> (plan 209, 380), or null when it has none. Read once and kept.</summary>
    public PartVariantsEntry? Variants
    {
        get
        {
            if (!_variantsRead)
            {
                _variants = PartVariantsData.Parse(SourceNode);
                _variantsRead = true;
            }
            return _variants;
        }
    }

    private Periapsis.Data.Robotics.RoboticPartData? _robotics;
    private bool _roboticsRead;

    /// <summary>The part's robotic modules (plan 432: hinge, piston, rotation servo, rotor, controller), or null when it has none. Read once and kept.</summary>
    public Periapsis.Data.Robotics.RoboticPartData? Robotics
    {
        get
        {
            if (!_roboticsRead)
            {
                _robotics = Periapsis.Data.Robotics.RoboticReader.Read(this);
                _roboticsRead = true;
            }
            return _robotics;
        }
    }

    /// <summary>
    /// The variant this definition is bound to (plan 380): the <c>selectedVariant</c> a craft saved for one placed part, or null for the part's default. It decides
    /// which <c>NODES</c> <see cref="GetAttachmentNodes"/> returns. Bind with <see cref="WithVariant"/>.
    /// </summary>
    public string? VariantName { get; private set; }

    /// <summary>
    /// A copy of this definition bound to the variant a placed part has (plan 380: the one rule every node reader shares). A part with no variants, and a null or
    /// unchanged name, return this instance.
    /// </summary>
    public PartDefinition WithVariant(string? savedName)
    {
        if (Variants is null || string.Equals(savedName, VariantName, StringComparison.Ordinal))
            return this;
        var copy = (PartDefinition)MemberwiseClone();
        copy.VariantName = string.IsNullOrWhiteSpace(savedName) ? null : savedName.Trim();
        copy._attachmentNodes = null; // the bound variant moves nodes of its own
        return copy;
    }

    private IReadOnlyList<AttachmentNode>? _attachmentNodes;

    /// <summary>
    /// Attachment points from <c>node_stack_*</c> / <c>node_attach</c> pairs (docs/01 §7.1), with the bound variant's <c>NODES</c> (the default variant's when none is bound).
    /// Invalid or non-node keys are ignored. Positions are in <b>metres</b>: the config position × <see cref="NodeScale"/>
    /// (plan 093); directions and size class are unchanged.
    /// </summary>
    public IReadOnlyList<AttachmentNode> GetAttachmentNodes() => _attachmentNodes ??= AttachmentNode.ParseAll(this); // plan 468: read once per definition and variant binding (the drag occlusion of a 600-part craft parsed every part's nodes for every contact on every stage press); the list is shared, never edited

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
