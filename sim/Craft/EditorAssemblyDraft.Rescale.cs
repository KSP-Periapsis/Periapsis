// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

public sealed partial class EditorAssemblyDraft
{
    /// <summary>
    /// Plan 1804: a part whose attach nodes moved in place (a mod's rescale, <paramref name="before"/> to <paramref name="after"/>, both the part as its kept nodes
    /// bind it) stays on its parent by the node it is attached by. The entry turns about nothing: its own attach node keeps the world point it had, so the part
    /// grows away from its parent's node. Each child attached to a node that moved is carried by that node's move (its subtree translates with it), so each
    /// child keeps touching the node. A root keeps its pose; its children still follow their nodes. Generic: it reads node positions, no mod name.
    /// </summary>
    public void FollowNodeChange(string entryId, PartDefinition before, PartDefinition after)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        Guard.ThrowIfNull(before);
        Guard.ThrowIfNull(after);
        if (!TryGetEntry(entryId, out var entry))
            return;
        var oldPose = entry.AssemblyPose;
        var newPose = oldPose;
        if (entry.ParentEntryId is not null && entry.ChildNodeKey is { } childKey
            && NodeLocal(before, childKey) is { } oldChild && NodeLocal(after, childKey) is { } newChild)
        {
            // The attach node keeps its world point; the rotation stays as it was.
            var anchor = oldPose.TransformPoint(oldChild);
            newPose = new Pose(anchor - oldPose.Rotation.Rotate(newChild), oldPose.Rotation);
            SetEntryPoses(new Dictionary<string, Pose> { [entryId] = newPose });
        }
        // Each child on a node of this part moves by that node's move in the world.
        foreach (var child in _entries.Where(e => e.ParentEntryId == entryId).ToList())
        {
            if (child.ParentNodeKey is not { } nodeKey || NodeLocal(before, nodeKey) is not { } oldNode || NodeLocal(after, nodeKey) is not { } newNode)
                continue;
            var delta = newPose.TransformPoint(newNode) - oldPose.TransformPoint(oldNode);
            if (delta.Magnitude > 1e-12)
                TranslateSubtree(child.EntryId, delta);
        }
    }

    private static Vec3? NodeLocal(PartDefinition definition, string key)
    {
        foreach (var node in definition.GetAttachmentNodes())
        {
            if (node.Key == key)
                return new Vec3(node.PosX, node.PosY, node.PosZ);
        }
        return null;
    }
}
