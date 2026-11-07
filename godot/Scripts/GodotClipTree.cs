// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// A built part model as the shared <see cref="IClipTree{TNode}"/> (plan 265): the nodes <see cref="ModelBuilder"/> made for the
/// model's objects, under the names the file gave them (<see cref="ModelBuilder.ModelNodeNameMeta"/>; Godot renames siblings that
/// share a name). Mesh and light children carry no such name and are not part of the tree, so it has the shape of the parsed
/// object tree, which is the tree the clip target rule is tested on.
/// </summary>
public readonly struct GodotClipTree : IClipTree<Node3D>
{
    public string NameOf(Node3D node) =>
        node.HasMeta(ModelBuilder.ModelNodeNameMeta) ? node.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() : node.Name.ToString();

    public int ChildCount(Node3D node) => Children(node).Count;

    public Node3D ChildAt(Node3D node, int index) => Children(node)[index];

    /// <summary>The model object nodes directly under <paramref name="node"/>.</summary>
    public static List<Node3D> Children(Node3D node)
    {
        var list = new List<Node3D>();
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta))
                list.Add(n);
        }
        return list;
    }

    /// <summary>The first model object under (or at) <paramref name="root"/> with this name, or null.</summary>
    public static Node3D? Find(Node3D root, string? name)
    {
        // Plan 456: the shared walk (ClipTargets.FindDeep) asks for a node's children once to count them and again for every index, each ask marshalling all of them across the engine boundary:
        // a search of a part with a dozen objects made hundreds of calls, and every part a staging kept paid it for its shrouds and variants (10 ms of a stage press on a 600-part craft).
        // The same walk (the node, then its model-object children in order, depth first) with one ask per node.
        if (string.IsNullOrEmpty(name))
            return null;
        return FindIn(root, name);
    }

    /// <summary>
    /// Plan 1472: the first model object <b>below</b> <paramref name="root"/> with this name (the root itself never matches). A config that names an object to show or hide (a variant's
    /// <c>GAMEOBJECTS</c>, a B9 switch's transforms, a jettison name) means a part of the model, not its whole: the ReStock probe cores call their root object like the mesh under it
    /// (<c>HECS2</c>), and hiding "HECS2" for the gold variant hid the whole part (7 of the 1,428 parts of the modded test copy: five probe cores and two I-beams).
    /// </summary>
    public static Node3D? FindBelow(Node3D root, string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        foreach (var child in root.GetChildren())
        {
            if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta) && FindIn(n, name) is { } hit)
                return hit;
        }
        return null;
    }

    /// <summary>Plan 1534: every model object <b>below</b> <paramref name="root"/> whose name is one of <paramref name="names"/> (a name may belong to several objects, the panels of a reactor), added to <paramref name="found"/>.</summary>
    public static void FindAllBelow(Node3D root, ICollection<string> names, List<Node3D> found)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is not Node3D n || !n.HasMeta(ModelBuilder.ModelNodeNameMeta))
                continue;
            if (names.Contains(new GodotClipTree().NameOf(n)))
                found.Add(n);
            else
                FindAllBelow(n, names, found);
        }
    }

    private static Node3D? FindIn(Node3D node, string name)
    {
        if (string.Equals(new GodotClipTree().NameOf(node), name, System.StringComparison.Ordinal))
            return node;
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta) && FindIn(n, name) is { } hit)
                return hit;
        }
        return null;
    }
}
