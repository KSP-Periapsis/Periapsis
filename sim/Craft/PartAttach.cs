// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 1460: attaching a part to a built craft and taking one off, as pure rules over a part list (no session, no engine). A list is replaced, never edited (AGENTS.md): every
/// call here returns a new <see cref="PartBlockList"/> and leaves its input alone. The mate rules are the editor's (<see cref="EditorPlacement"/>, <see cref="EditorSurfaceAttach"/>), so a
/// part that snaps in the building snaps in the field. The root part is the first of the list (the order every craft loader and the decoupler split use).
/// </summary>
public static class PartAttach
{
    /// <summary>True when <paramref name="id"/> is the root part (the first of the list). The root cannot be moved or removed (the original's rule, wiki "EVA Construction Mode").</summary>
    public static bool IsRoot(IReadOnlyList<CraftAssemblyPart> parts, string id) =>
        parts.Count > 0 && string.Equals(parts[0].PartInstanceId, id, StringComparison.Ordinal);

    /// <summary>How many parts name <paramref name="id"/> as their parent.</summary>
    public static int ChildCount(IReadOnlyList<CraftAssemblyPart> parts, string id)
    {
        var n = 0;
        foreach (var p in parts)
            if (string.Equals(p.ParentInstanceId, id, StringComparison.Ordinal))
                n++;
        return n;
    }

    /// <summary>The index of the part <paramref name="id"/>, or -1.</summary>
    public static int IndexOf(IReadOnlyList<CraftAssemblyPart> parts, string id)
    {
        for (var i = 0; i < parts.Count; i++)
            if (string.Equals(parts[i].PartInstanceId, id, StringComparison.Ordinal))
                return i;
        return -1;
    }

    /// <summary>
    /// Null when part <paramref name="id"/> may be taken off, else why not: it is there, it is not the root, it holds no other part (single parts only, no subassembly of several by hand
    /// <c>[P]</c> wiki), and no strut or fuel line ends on it.
    /// </summary>
    public static string? DetachRefusal(IReadOnlyList<CraftAssemblyPart> parts, string id)
    {
        var index = IndexOf(parts, id);
        if (index < 0)
            return "no such part";
        if (index == 0)
            return "the root part cannot be moved";
        if (ChildCount(parts, id) > 0)
            return "it holds other parts";
        foreach (var p in parts)
        {
            if (string.Equals(p.FuelLineTargetInstanceId, id, StringComparison.Ordinal) || string.Equals(p.StrutTargetInstanceId, id, StringComparison.Ordinal))
                return "a strut or fuel line is connected to it";
        }
        return null;
    }

    /// <summary>The list without part <paramref name="id"/> (which is returned in <paramref name="removed"/>), the parent's link to it dropped. Null when <see cref="DetachRefusal"/> refuses.</summary>
    public static PartBlockList? Detach(IReadOnlyList<CraftAssemblyPart> parts, string id, out CraftAssemblyPart removed)
    {
        removed = default;
        if (DetachRefusal(parts, id) is not null)
            return null;
        var index = IndexOf(parts, id);
        removed = parts[index];
        var count = parts.Count - 1;
        return PartBlockList.Create(count, i =>
        {
            var p = parts[i < index ? i : i + 1];
            if (p.AttachLinks is not { Count: > 0 } links)
                return p;
            List<CraftAttachLink>? kept = null;
            for (var k = 0; k < links.Count; k++)
            {
                if (string.Equals(links[k].OtherInstanceId, id, StringComparison.Ordinal))
                {
                    kept ??= new List<CraftAttachLink>(links.Take(k));
                    continue;
                }
                kept?.Add(links[k]);
            }
            return kept is null ? p : p with { AttachLinks = kept.Count > 0 ? kept : null };
        });
    }

    /// <summary>A node as a flipped part (plan 638) has it: its position and direction negated along the part's mirror axis. The identity for a part that is not flipped.</summary>
    private static AttachmentNode InFlippedFrame(CraftAssemblyPart part, AttachmentNode n)
    {
        var p = part.Flipped(new Vec3(n.PosX, n.PosY, n.PosZ));
        var d = part.Flipped(new Vec3(n.DirX, n.DirY, n.DirZ));
        return n with { PosX = p.X, PosY = p.Y, PosZ = p.Z, DirX = d.X, DirY = d.Y, DirZ = d.Z };
    }

    private static bool NodeOccupied(CraftAssemblyPart parent, string nodeKey)
    {
        if (parent.AttachLinks is not { } links)
            return false;
        foreach (var l in links)
            if (!l.IsSurface && string.Equals(l.NodeKey, nodeKey, StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary>The free stack nodes of part <paramref name="parentId"/> a part of <paramref name="held"/> could mate with, as the editor judges them (the ones a head draws as snap points).</summary>
    public static IReadOnlyList<string> FreeStackNodes(IReadOnlyList<CraftAssemblyPart> parts, string parentId, PartDefinition parentDef, PartDefinition held, Quat heldRotation)
    {
        var index = IndexOf(parts, parentId);
        if (index < 0)
            return Array.Empty<string>();
        var parent = parts[index];
        var keys = new List<string>();
        foreach (var node in parentDef.GetAttachmentNodes())
        {
            if (AttachmentNode.IsSurfaceKey(node.Key))
                continue;
            if (EditorPlacement.EvaluateStackMate(held, parentDef, InFlippedFrame(parent, node), NodeOccupied(parent, node.Key), heldRotation, parent.LocalPose.Rotation).IsLegal)
                keys.Add(node.Key);
        }
        return keys;
    }

    /// <summary>
    /// Where a part of <paramref name="held"/> sits when its mating node meets <paramref name="parentNodeKey"/> of part <paramref name="parentId"/>, or why it cannot (null on success). The held node
    /// is turned onto the opposite of the parent node's direction by the smallest turn from <paramref name="rotation"/> (<see cref="EditorPlacement.StackGhostPose"/>).
    /// </summary>
    public static string? PlanStack(IReadOnlyList<CraftAssemblyPart> parts, string parentId, PartDefinition parentDef, string parentNodeKey, PartDefinition held, Quat rotation, out Pose pose, out string childNodeKey)
    {
        pose = default;
        childNodeKey = "";
        var index = IndexOf(parts, parentId);
        if (index < 0)
            return "no such part";
        var parent = parts[index];
        AttachmentNode? found = null;
        foreach (var n in parentDef.GetAttachmentNodes())
        {
            if (string.Equals(n.Key, parentNodeKey, StringComparison.Ordinal))
            {
                found = InFlippedFrame(parent, n);
                break;
            }
        }
        if (found is not { } node)
            return "no such node";
        var verdict = EditorPlacement.EvaluateStackMate(held, parentDef, node, NodeOccupied(parent, parentNodeKey), rotation, parent.LocalPose.Rotation);
        if (!verdict.IsLegal)
            return verdict.Reason;
        pose = EditorPlacement.StackGhostPose(parent.LocalPose, node, verdict.ChildNode, rotation);
        childNodeKey = verdict.ChildNode.Key;
        return null;
    }

    /// <summary>Where a part of <paramref name="held"/> sits when mounted on the surface of part <paramref name="parentId"/> at <paramref name="hit"/>, or why it cannot (null on success).</summary>
    public static string? PlanSurface(IReadOnlyList<CraftAssemblyPart> parts, string parentId, PartDefinition parentDef, PartDefinition held, EditorSurfaceHit hit, double rollDegrees, out Pose pose, out string childNodeKey)
    {
        pose = default;
        childNodeKey = "";
        var index = IndexOf(parts, parentId);
        if (index < 0)
            return "no such part";
        if (!EditorSurfaceAttach.EvaluateMount(held, parentDef, out var childNode, out _, out var reason))
            return reason;
        pose = EditorSurfaceAttach.GhostPose(parts[index].LocalPose, hit, childNode, null, rollDegrees, Quat.Identity);
        childNodeKey = childNode.Key;
        return null;
    }

    /// <summary>
    /// The list with <paramref name="child"/> added at the end, parented on <paramref name="parentId"/>: the child's own link to the parent, and for a stack mate the parent's link to the child (a surface
    /// mount leaves the parent's links alone, as a craft file does). The child's pose is the one it is given (from <see cref="PlanStack"/> or <see cref="PlanSurface"/>). Null when the parent is missing
    /// or the id is already used.
    /// </summary>
    public static PartBlockList? Attach(IReadOnlyList<CraftAssemblyPart> parts, CraftAssemblyPart child, string parentId, string parentNodeKey, string childNodeKey, bool surface)
    {
        var parentIndex = IndexOf(parts, parentId);
        if (parentIndex < 0 || IndexOf(parts, child.PartInstanceId) >= 0)
            return null;
        var attached = child with
        {
            ParentInstanceId = parentId,
            AttachLinks = new[] { new CraftAttachLink(childNodeKey, parentId, surface) },
        };
        var n = parts.Count;
        return PartBlockList.Create(n + 1, i =>
        {
            if (i == n)
                return attached;
            var p = parts[i];
            if (i != parentIndex || surface)
                return p;
            var links = new List<CraftAttachLink>(p.AttachLinks ?? Array.Empty<CraftAttachLink>()) { new CraftAttachLink(parentNodeKey, child.PartInstanceId, false) };
            return p with { AttachLinks = links };
        });
    }
}
