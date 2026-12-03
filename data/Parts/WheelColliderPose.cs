// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// <b>Plan 1484 correction: the premise below was a reader fault, and with it fixed this class does nothing.</b> The wheel collider chunk (tag 29) is 80 bytes, not 84: the four bytes after it are the object's own close
/// marker, which the readers took for the chunk's last word, so the objects that follow a wheel collider (its siblings) were read as its children. That is why "the whole visible model" of GearSmall, GearLarge, GearFree and
/// a rover wheel hung below the collider, and why the Firespitter biplane gear's wheel mesh was turned 90 degrees to its hub (a sibling of the collider was rotated by the collider's pose). The collider now has no children,
/// so giving it an identity pose changes nothing; the class stays only so the callers and the old tests keep their shape.
/// <para>
/// Plan 236 [H] (moved here by plan 264 so both heads share it): in every stock gear model with a separate wheel collider (GearSmall,
/// GearLarge, GearFree and one rover wheel) the whole visible model is a child of the object named by a module's
/// <c>wheelColliderTransformName</c>, and that object sits well off the part origin (GearSmall 0.93 m down, GearLarge 1.75 m). The reference
/// draws the gear flush in its bay, so the collider transform is read as a physics anchor whose pose must not carry the model: it gets an
/// identity local pose (position zero, rotation identity; scale is left alone). Wheel physics does not use this transform.
/// Engine-free: it works on the parsed object tree, before any head converts it.
/// </para>
/// </summary>
public static class WheelColliderPose
{
    /// <summary>
    /// A copy of <paramref name="root"/> in which the object each <c>wheelColliderTransformName</c> of the part names (the first match in
    /// depth-first order, the root included) has an identity local position and rotation. Objects off the path to such an object are shared
    /// with the original, which is never changed. Returns <paramref name="root"/> itself when the part names no such object.
    /// </summary>
    public static ObjectNode Neutralise(ObjectNode root, PartDefinition definition)
    {
        var result = root;
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var values = module.GetValues("wheelColliderTransformName");
            if (values.Count == 0 || string.IsNullOrWhiteSpace(values[0]))
                continue;
            result = Replace(result, values[0].Trim(), out _);
        }
        return result;
    }

    private static ObjectNode Replace(ObjectNode node, string name, out bool found)
    {
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
        {
            found = true;
            return Copy(node, new float[] { 0f, 0f, 0f }, new float[] { 0f, 0f, 0f, 1f }, node.Children);
        }
        List<ObjectNode>? children = null;
        for (var i = 0; i < node.Children.Count; i++)
        {
            var replaced = Replace(node.Children[i], name, out var childFound);
            if (childFound)
            {
                children = new List<ObjectNode>(node.Children);
                children[i] = replaced;
                found = true;
                return Copy(node, node.Position, node.Rotation, children);
            }
        }
        found = false;
        return node;
    }

    private static ObjectNode Copy(ObjectNode n, float[] position, float[] rotation, IReadOnlyList<ObjectNode> children) =>
        new(n.Name, position, rotation, n.Scale, n.Meshes, children, n.IsActive, n.StaticBatchWindow, n.Light, n.HasMeshCollider,
            n.BoxCollider, n.SphereCollider, n.CapsuleCollider, n.MaterialIndices, n.GameObjectTag, n.GameObjectLayer, n.RawChunks)
        { WheelCollider = n.WheelCollider };
}
