// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Attachment point from a PART pair <c>node_stack_*</c> or <c>node_attach</c> (docs/01 §7.1).
/// Six or seven comma-separated numbers: position (3) + direction (3) + optional size class.
/// Compatibility rules are out of scope.
/// </summary>
public readonly record struct AttachmentNode(
    string Key,
    double PosX,
    double PosY,
    double PosZ,
    double DirX,
    double DirY,
    double DirZ,
    int? SizeClass)
{
    public (double X, double Y, double Z) Position => (PosX, PosY, PosZ);
    public (double X, double Y, double Z) Direction => (DirX, DirY, DirZ);

    /// <summary>True for a stack node key (<c>node_stack_*</c>).</summary>
    public static bool IsStackKey(string key) =>
        !string.IsNullOrEmpty(key) && key.StartsWith("node_stack_", StringComparison.Ordinal);

    /// <summary>
    /// True for the surface-mount key (<c>node_attach</c>). This is not a discrete snap
    /// point — it marks that the part can be (and receive) side-mounts on the collider.
    /// </summary>
    public static bool IsSurfaceKey(string key) =>
        string.Equals(key, "node_attach", StringComparison.Ordinal);

    /// <summary>True for keys <c>node_attach</c> or starting with <c>node_stack_</c>.</summary>
    public static bool IsAttachmentKey(string key) => IsStackKey(key) || IsSurfaceKey(key);

    /// <summary>
    /// Parse a raw value into an attachment node. Returns false if fewer than 6 numbers or non-numeric fields.
    /// </summary>
    public static bool TryParse(string key, string rawValue, out AttachmentNode node)
    {
        node = default;
        if (!IsAttachmentKey(key))
            return false;

        var parts = rawValue.Split(',');
        if (parts.Length < 6)
            return false;

        if (!TryDouble(parts[0], out var px)
            || !TryDouble(parts[1], out var py)
            || !TryDouble(parts[2], out var pz)
            || !TryDouble(parts[3], out var dx)
            || !TryDouble(parts[4], out var dy)
            || !TryDouble(parts[5], out var dz))
            return false;

        int? size = null;
        if (parts.Length >= 7)
        {
            var s = parts[6].Trim();
            if (s.Length > 0)
            {
                if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var sd))
                    return false;
                size = (int)System.Math.Round(sd);
            }
        }

        node = new AttachmentNode(key, px, py, pz, dx, dy, dz, size);
        return true;
    }

    /// <summary>
    /// All attachment nodes from a PART definition's pairs (document order; invalid lines skipped), with positions
    /// in metres: config position × <see cref="PartDefinition.NodeScale"/> (plan 093). Directions are unscaled.
    /// </summary>
    public static IReadOnlyList<AttachmentNode> ParseAll(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var raw = ParseAll(part.SourceNode);
        // Plan 380: the bound variant (else the default one) moves nodes of its own (the single-bell Poodle's bottom node, the Terrier's shroud).
        if (part.Variants is { } variants)
            raw = PartVariantsData.ApplyNodes(raw, variants.Active(part.VariantName));
        if (part.B9State is { NodeEdits: { Count: > 0 } b9Edits }) // plan 679: the bound B9 subtypes' node edits
            raw = B9PartSwitch.ApplyNodeEdits(raw, b9Edits);
        if (part.B9State is { HiddenNodes: { Count: > 0 } hiddenNodes }) // plan 1390: the nodes the bound subtypes do not enable
            raw = raw.Where(n => !hiddenNodes.Contains(n.Key)).ToList();
        var k = part.NodeScale;
        var list = new List<AttachmentNode>(raw.Count);
        // Plan 754: a part with an initRotation (the LT-1 and LT-2 landing struts) lies on a surface with its plate flat: its surface node's direction is the plate's normal (PartInitRotation), not the config's.
        var hasPlate = PartInitRotation.TryPlateDirection(part.SourceNode, out var plate);
        foreach (var n0 in raw)
        {
            var n = hasPlate && IsSurfaceKey(n0.Key) ? n0 with { DirX = plate.X, DirY = plate.Y, DirZ = plate.Z } : n0;
            list.Add(Math.Abs(k - 1.0) < 1e-12 ? n : n with { PosX = n.PosX * k, PosY = n.PosY * k, PosZ = n.PosZ * k });
        }
        // Plan 753: the chosen ModuleDynamicNodes set's mounts (metres already, read from the model) beside the part's own nodes.
        foreach (var dynamicNode in DynamicNodesData.NodesFor(part))
            list.Add(dynamicNode);
        // Plan 1563: NODE blocks that name a model transform (metres, read from the model), beside the part's own lines.
        foreach (var placed in TransformPlacedNodes.NodesFor(part, list))
            list.Add(placed);
        return list;
    }

    /// <summary>
    /// Plan 2114: the part's own config stack and surface nodes before any part switcher acted (the bound variant's edits and the node scale apply, the B9
    /// subtypes' node edits and hidden nodes do not): what the original's prefab holds, since a switcher module itself enables and disables nodes on the
    /// instance. A native-host prefab built from <see cref="ParseAll(PartDefinition)"/> held only the bound subtype's node, and the switcher's own
    /// initialisation then failed to find the other subtypes' nodes.
    /// </summary>
    public static IReadOnlyList<AttachmentNode> ParseUnswitched(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var raw = ParseAll(part.SourceNode);
        if (part.Variants is { } variants)
            raw = PartVariantsData.ApplyNodes(raw, variants.Active(part.VariantName));
        var k = part.NodeScale;
        if (Math.Abs(k - 1.0) < 1e-12)
            return raw;
        return raw.Select(n => n with { PosX = n.PosX * k, PosY = n.PosY * k, PosZ = n.PosZ * k }).ToList();
    }

    /// <summary>All attachment nodes from a config node pairs (document order), positions raw as written in the config (not metres; see <see cref="ParseAll(PartDefinition)"/>).</summary>
    public static IReadOnlyList<AttachmentNode> ParseAll(ConfigNode partNode)
    {
        Guard.ThrowIfNull(partNode);
        var list = new List<AttachmentNode>();
        foreach (var pair in partNode.Pairs)
        {
            if (TryParse(pair.Key, pair.Value, out var n))
                list.Add(n);
        }

        return list;
    }

    private static bool TryDouble(string raw, out double value) =>
        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
