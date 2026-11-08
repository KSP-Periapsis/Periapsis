// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>One <c>NODE_SET</c> of a <c>ModuleDynamicNodes</c> (plan 753): a configuration of mounts (the engine plate's Single, Double, ... layouts, a rotor's rings).</summary>
/// <param name="DisplayText">The set's label as written (often <c>#autoLOC_...</c>, or plain like <c>4x1</c>).</param>
/// <param name="MeshTransform">The model object that draws this set's mounts; shown only while the set is the chosen one.</param>
/// <param name="NodePrefix">The prefix of the config <c>NODE</c> names the set offers (<c>N2_</c> for <c>N2_1</c>, <c>N2_2</c>).</param>
/// <param name="SetCount">How many nodes the set offers.</param>
/// <param name="Symmetry">The placement symmetry the set implies (count - 1 in the install's data); parsed, not applied.</param>
public sealed record DynamicNodeSet(string DisplayText, string MeshTransform, string NodePrefix, int SetCount, int Symmetry);

/// <summary>One config <c>NODE</c> block of a part with a <c>ModuleDynamicNodes</c>: a node named for the model object that stands where it is.</summary>
/// <param name="Name">The node's name, the key a craft saves it under in <c>attN</c> (<c>N2_1</c>); the attach key is <c>node_stack_</c> plus it.</param>
/// <param name="Transform">The model object whose position and forward axis are the node's.</param>
/// <param name="Size">The node's <c>size</c>, or null.</param>
public sealed record DynamicNodeBlock(string Name, string Transform, int? Size);

/// <summary>Where a dynamic node stands in the part's own frame (metres, the model's axes) and which way it points.</summary>
public readonly record struct DynamicNodePoint(double X, double Y, double Z, double DirX, double DirY, double DirZ);

/// <summary>
/// A part's <c>ModuleDynamicNodes</c> (plan 753, docs/26 section 9): the configurations of mounts a part offers. Of the sets only the chosen one is drawn (its <see cref="DynamicNodeSet.MeshTransform"/>
/// object) and only its nodes (<see cref="DynamicNodeSet.NodePrefix"/>) are attach points, beside the part's own <c>node_stack_*</c> nodes. The choice is the module's saved <c>NodeSetIdx</c>
/// and travels as the part's saved choices (<see cref="B9PartSwitch.SavedChoices"/>) under <see cref="ChoiceKey"/>.
/// </summary>
public sealed class DynamicNodesEntry
{
    public DynamicNodesEntry(IReadOnlyList<DynamicNodeSet> sets, IReadOnlyList<DynamicNodeBlock> blocks)
    {
        Sets = sets;
        Blocks = blocks;
    }

    public IReadOnlyList<DynamicNodeSet> Sets { get; }

    public IReadOnlyList<DynamicNodeBlock> Blocks { get; }

    /// <summary>The blocks the set at <paramref name="setIndex"/> offers (those whose name starts with its prefix), in config order. Empty for an index out of range.</summary>
    public IReadOnlyList<DynamicNodeBlock> NodesOf(int setIndex)
    {
        var result = new List<DynamicNodeBlock>();
        if (setIndex < 0 || setIndex >= Sets.Count)
            return result;
        var prefix = Sets[setIndex].NodePrefix;
        foreach (var block in Blocks)
            if (prefix.Length > 0 && block.Name.StartsWith(prefix, StringComparison.Ordinal))
                result.Add(block);
        return result;
    }

    /// <summary>The index a saved or wanted choice is in range as: the default (0, the first set) for one out of range.</summary>
    public int Clamp(int index) => index >= 0 && index < Sets.Count ? index : 0;
}

public static class DynamicNodesData
{
    public const string ModuleName = "ModuleDynamicNodes";

    /// <summary>The saved-choices key (see <see cref="B9PartSwitch.SavedChoices"/>) of the chosen set's index. It cannot be a B9 module id (they never start with a hash).</summary>
    public const string ChoiceKey = "#ModuleDynamicNodes";

    /// <summary>The craft's key for the chosen set (written with <c>setIndex</c> beside it, both as the install's own files do).</summary>
    public const string SavedIndexKey = "NodeSetIdx";

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConfigNode, DynamicNodesEntry?> Cache = new();

    /// <summary>The part's node sets and node blocks, or null when it has no <c>ModuleDynamicNodes</c> with a set. Read once per part config.</summary>
    public static DynamicNodesEntry? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        return Cache.GetValue(part.SourceNode, Read);
    }

    private static DynamicNodesEntry? Read(ConfigNode part)
    {
        ConfigNode? module = null;
        foreach (var child in part.Nodes)
            if (string.Equals(child.Name, "MODULE", StringComparison.Ordinal) && child.GetValues("name") is { Count: > 0 } names && string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
            {
                module = child;
                break;
            }
        if (module is null)
            return null;
        var sets = new List<DynamicNodeSet>();
        foreach (var set in module.Nodes)
        {
            if (!string.Equals(set.Name, "NODE_SET", StringComparison.Ordinal))
                continue;
            sets.Add(new DynamicNodeSet(Text(set, "DisplayText") ?? string.Empty, Text(set, "MeshTransform") ?? string.Empty, Text(set, "NodePrefix") ?? string.Empty,
                (int)Math.Round(Number(set, "SetCount") ?? 0), (int)Math.Round(Number(set, "Symmetry") ?? 0)));
        }
        if (sets.Count == 0)
            return null;
        var blocks = new List<DynamicNodeBlock>();
        foreach (var node in part.Nodes)
        {
            if (!string.Equals(node.Name, "NODE", StringComparison.Ordinal) || Text(node, "name") is not { Length: > 0 } name)
                continue;
            blocks.Add(new DynamicNodeBlock(name, Text(node, "transform") ?? name, Number(node, "size") is { } size ? (int)Math.Round(size) : null));
        }
        return new DynamicNodesEntry(sets, blocks);
    }

    /// <summary>The saved set index in a craft or saved part's child nodes (<c>NodeSetIdx</c> of its <c>ModuleDynamicNodes</c>), or null when it keeps none.</summary>
    public static int? SavedIndex(IEnumerable<ConfigNode> partChildNodes)
    {
        foreach (var m in partChildNodes)
            if (string.Equals(m.Name, "MODULE", StringComparison.Ordinal) && Text(m, "name") == ModuleName
                && Number(m, SavedIndexKey) is { } idx)
                return (int)Math.Round(idx);
        return null;
    }

    /// <summary>
    /// The kept module nodes of a part with the chosen set <paramref name="index"/> written (<c>NodeSetIdx</c> and <c>setIndex</c> of its <c>ModuleDynamicNodes</c>, as the install's own craft files hold them);
    /// a part that kept no node for the module gets the one a craft saves. Returns new nodes; the input is not edited.
    /// </summary>
    public static IReadOnlyList<ConfigNode> WithSavedIndex(IReadOnlyList<ConfigNode>? keptModules, int index)
    {
        var text = index.ToString(CultureInfo.InvariantCulture);
        var result = new List<ConfigNode>(keptModules?.Count ?? 0);
        var done = false;
        foreach (var node in keptModules ?? Array.Empty<ConfigNode>())
        {
            if (!done && string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && Text(node, "name") == ModuleName)
            {
                var children = new List<ConfigElement>(node.Children.Count + 2);
                var wroteIdx = false;
                var wroteSet = false;
                foreach (var child in node.Children)
                {
                    if (child is ConfigPair p && p.Key == SavedIndexKey)
                    {
                        if (!wroteIdx)
                            children.Add(new ConfigPair(SavedIndexKey, text));
                        wroteIdx = true;
                        continue;
                    }
                    if (child is ConfigPair q && q.Key == "setIndex")
                    {
                        if (!wroteSet)
                            children.Add(new ConfigPair("setIndex", text));
                        wroteSet = true;
                        continue;
                    }
                    children.Add(child);
                }
                if (!wroteSet)
                    children.Add(new ConfigPair("setIndex", text));
                if (!wroteIdx)
                    children.Add(new ConfigPair(SavedIndexKey, text));
                result.Add(new ConfigNode(node.Name, children) { SourceFile = node.SourceFile, Line = node.Line });
                done = true;
                continue;
            }
            result.Add(node);
        }
        if (!done)
            result.Add(new ConfigNode("MODULE", new ConfigElement[]
            {
                new ConfigPair("name", ModuleName), new ConfigPair("isEnabled", "True"), new ConfigPair("setIndex", text), new ConfigPair(SavedIndexKey, text),
                new ConfigPair("stagingEnabled", "True"), new ConfigNode("EVENTS"), new ConfigNode("ACTIONS"), new ConfigNode("UPGRADESAPPLIED"),
            }));
        return result;
    }

    /// <summary>
    /// The model objects the chosen set hides: the mesh objects of every other set. An object is also a name the chosen set's own mesh uses only if two sets share it (then it stays shown).
    /// Empty for a part without sets.
    /// </summary>
    public static IReadOnlyList<string> HiddenObjects(PartDefinition part)
    {
        var entry = ReadPart(part);
        if (entry is null)
            return Array.Empty<string>();
        var chosen = entry.Clamp(part.NodeSetIndex);
        var shown = entry.Sets[chosen].MeshTransform;
        var hidden = new List<string>();
        for (var i = 0; i < entry.Sets.Count; i++)
        {
            var name = entry.Sets[i].MeshTransform;
            if (i != chosen && name.Length > 0 && !string.Equals(name, shown, StringComparison.Ordinal) && !hidden.Contains(name))
                hidden.Add(name);
        }
        return hidden;
    }

    /// <summary>The chosen set's own mesh object name, or null.</summary>
    public static string? ShownObject(PartDefinition part)
    {
        var entry = ReadPart(part);
        return entry is null ? null : entry.Sets[entry.Clamp(part.NodeSetIndex)].MeshTransform is { Length: > 0 } s ? s : null;
    }

    /// <summary>
    /// The attach nodes the chosen set offers for the definition, as <see cref="AttachmentNode"/>s keyed <c>node_stack_</c> plus the node's name, in config units (the caller scales them like the part's own).
    /// Empty without sets or when the positions were never resolved from the model (<see cref="ResolvePoints"/>).
    /// </summary>
    public static IReadOnlyList<AttachmentNode> NodesFor(PartDefinition part)
    {
        var entry = ReadPart(part);
        if (entry is null || part.DynamicNodePoints is not { } points)
            return Array.Empty<AttachmentNode>();
        var result = new List<AttachmentNode>();
        foreach (var block in entry.NodesOf(entry.Clamp(part.NodeSetIndex)))
            if (points.TryGetValue(block.Name, out var p))
                result.Add(new AttachmentNode("node_stack_" + block.Name, p.X, p.Y, p.Z, p.DirX, p.DirY, p.DirZ, block.Size));
        return result;
    }

    /// <summary>
    /// Reads, for every part of <paramref name="parts"/> that has node sets, where each of its <c>NODE</c> blocks stands (the position and forward axis of the model object named by its <c>transform</c>, in the
    /// part's frame, times the model's scale) and hands them to the definition (<see cref="PartDefinition.SetDynamicNodePoints"/>). A part whose model cannot be read keeps no points and offers none of the set's nodes.
    /// Returns how many parts got points.
    /// </summary>
    public static int ResolvePoints(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        if (string.IsNullOrEmpty(installRoot))
            return 0;
        var resolved = 0;
        foreach (var part in parts)
        {
            // Plan 1563: a part without node sets whose own NODE blocks name a model transform is placed the same way.
            var wanted = ReadPart(part) is { } entry ? entry.Blocks.Select(b => (b.Name, b.Transform)).ToList() : TransformPlacedNodes.BlocksOf(part).Select(b => (b.Name, b.Transform)).ToList();
            if (wanted.Count == 0 || LadderData.ModelPathOf(part, installRoot) is not { } path || !System.IO.File.Exists(path))
                continue;
            ModelExtract extract;
            try { extract = ModelExtractCache.ExtractFile(path); }
            catch (Exception) { continue; }
            if (extract.RootObject is not { } root)
                continue;
            var points = PointsFromModel(root, wanted, part);
            if (points.Count == 0)
                continue;
            part.SetDynamicNodePoints(points);
            resolved++;
        }
        return resolved;
    }

    /// <summary>The points of the node blocks in a model: the object named by each block's transform, composed from the root's children down (the root's own transform is not part of the part's frame).</summary>
    public static IReadOnlyDictionary<string, DynamicNodePoint> PointsFromModel(ObjectNode root, DynamicNodesEntry entry, PartDefinition part) =>
        PointsFromModel(root, entry.Blocks.Select(b => (b.Name, b.Transform)).ToList(), part);

    /// <summary>The points of named node blocks (name, model transform) in a model; see the overload for a node set.</summary>
    public static IReadOnlyDictionary<string, DynamicNodePoint> PointsFromModel(ObjectNode root, IReadOnlyList<(string Name, string Transform)> blocks, PartDefinition part)
    {
        var scale = PartModelBlockScale.Read(part);
        var k = part.ModelScale;
        var byTransform = new Dictionary<string, DynamicNodePoint>(StringComparer.Ordinal);
        foreach (var child in root.Children)
            Walk(child, (0, 0, 0, 1), (0, 0, 0), (1, 1, 1), scale, k, byTransform);
        var result = new Dictionary<string, DynamicNodePoint>(StringComparer.Ordinal);
        foreach (var block in blocks)
            if (byTransform.TryGetValue(block.Transform, out var p))
                result[block.Name] = p;
        return result;
    }

    private static void Walk(ObjectNode node, (double x, double y, double z, double w) parentRot, (double x, double y, double z) parentPos, (double x, double y, double z) parentScale,
        (double X, double Y, double Z) blockScale, double k, Dictionary<string, DynamicNodePoint> into)
    {
        var lp = (x: (double)node.Position[0] * parentScale.x, y: (double)node.Position[1] * parentScale.y, z: (double)node.Position[2] * parentScale.z);
        var rotated = Rotate(parentRot, lp);
        var pos = (x: parentPos.x + rotated.x, y: parentPos.y + rotated.y, z: parentPos.z + rotated.z);
        var rot = Multiply(parentRot, ((double)node.Rotation[0], (double)node.Rotation[1], (double)node.Rotation[2], (double)node.Rotation[3]));
        var scale = (x: parentScale.x * node.Scale[0], y: parentScale.y * node.Scale[1], z: parentScale.z * node.Scale[2]);
        if (!into.ContainsKey(node.Name))
        {
            var forward = Rotate(rot, (0, 0, 1));
            into[node.Name] = new DynamicNodePoint(pos.x * blockScale.X * k, pos.y * blockScale.Y * k, pos.z * blockScale.Z * k, forward.x, forward.y, forward.z);
        }
        foreach (var child in node.Children)
            Walk(child, rot, pos, scale, blockScale, k, into);
    }

    private static (double x, double y, double z, double w) Multiply((double x, double y, double z, double w) a, (double x, double y, double z, double w) b) => (
        a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
        a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    private static (double x, double y, double z) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        // v' = v + 2w(q x v) + 2 q x (q x v)
        var tx = 2 * (q.y * v.z - q.z * v.y);
        var ty = 2 * (q.z * v.x - q.x * v.z);
        var tz = 2 * (q.x * v.y - q.y * v.x);
        return (v.x + q.w * tx + (q.y * tz - q.z * ty), v.y + q.w * ty + (q.z * tx - q.x * tz), v.z + q.w * tz + (q.x * ty - q.y * tx));
    }

    private static string? Text(ConfigNode n, string key) => n.GetValues(key) is { Count: > 0 } v && v[0].Trim() is { Length: > 0 } s ? s : null;

    private static double? Number(ConfigNode n, string key) =>
        Text(n, key) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d) ? d : null;
}
