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
    public static Node3D? Find(Node3D root, string? name) => ClipTargets.FindDeep(new GodotClipTree(), root, name);
}
