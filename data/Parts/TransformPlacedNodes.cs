// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>One part-level <c>NODE { name; transform; size }</c> block: an attachment node that stands where a model object stands (plan 1563).</summary>
/// <param name="Name">The node's name (<c>top</c> is <c>node_stack_top</c>, <c>srfAttach</c> is <c>node_attach</c>).</param>
/// <param name="Transform">The model object whose position and forward axis are the node's.</param>
/// <param name="Size">The node's <c>size</c>, or null.</param>
public sealed record TransformNodeBlock(string Name, string Transform, int? Size);

/// <summary>
/// Attachment nodes written as <c>NODE</c> blocks at the part's top level instead of <c>node_stack_*</c> lines (plan 1563). The block names a model
/// transform; the node's position and direction are that object's, read from the model by <see cref="DynamicNodesData.ResolvePoints"/> (the same
/// composition and scaling as a node set's mounts, the <c>MODEL</c> block's scale applied) and handed to the definition. A part with a
/// <c>ModuleDynamicNodes</c> set is the node-set case (plan 753) and is not read here.
/// </summary>
public static class TransformPlacedNodes
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConfigNode, IReadOnlyList<TransformNodeBlock>> Cache = new();

    /// <summary>The part's transform-placed node blocks in config order (empty for none, and for a part with node sets). Read once per part config.</summary>
    public static IReadOnlyList<TransformNodeBlock> BlocksOf(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        return Cache.GetValue(part.SourceNode, node => DynamicNodesData.ReadPart(part) is not null ? Array.Empty<TransformNodeBlock>() : Read(node));
    }

    private static IReadOnlyList<TransformNodeBlock> Read(ConfigNode part)
    {
        var list = new List<TransformNodeBlock>();
        foreach (var node in part.Nodes)
        {
            if (!string.Equals(node.Name, "NODE", StringComparison.Ordinal) || Text(node, "name") is not { } name || Text(node, "transform") is not { } transform)
                continue;
            int? size = Text(node, "size") is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? (int)Math.Round(d) : null;
            list.Add(new TransformNodeBlock(name, transform, size));
        }
        return list;
    }

    /// <summary>
    /// The attachment nodes the part's blocks give, in metres (like a node set's), keyed as the config would write them. A block whose model object was not found, or
    /// whose key a <c>node_stack_*</c> line of the part already gives, offers none. Empty until the points were resolved from the model.
    /// </summary>
    public static IReadOnlyList<AttachmentNode> NodesFor(PartDefinition part, IReadOnlyCollection<AttachmentNode> existing)
    {
        var blocks = BlocksOf(part);
        if (blocks.Count == 0 || part.DynamicNodePoints is not { } points)
            return Array.Empty<AttachmentNode>();
        var result = new List<AttachmentNode>(blocks.Count);
        foreach (var block in blocks)
        {
            if (!points.TryGetValue(block.Name, out var p))
                continue;
            var key = B9PartSwitch.NodeKeyOf(block.Name);
            var taken = false;
            foreach (var n in existing)
                if (n.Key == key) { taken = true; break; }
            foreach (var n in result)
                if (n.Key == key) { taken = true; break; }
            if (!taken)
                result.Add(new AttachmentNode(key, p.X, p.Y, p.Z, p.DirX, p.DirY, p.DirZ, block.Size));
        }
        return result;
    }

    private static string? Text(ConfigNode n, string key) => n.GetValues(key) is { Count: > 0 } v && v[0].Trim() is { Length: > 0 } s ? s : null;
}
