// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>One extra image of an in-hand part: its pose in the assembly frame and the entry it attaches to. A node-based copy (plan 1001) also names the parent node and the held part's node it mates on.</summary>
public readonly record struct EditorSymmetryCopy(Pose Pose, string DestParentId, int FlipAxis = -1, AttachmentNode? ParentNode = null, AttachmentNode? ChildNode = null); // plan 638: FlipAxis is the part's own axis the copy's geometry is drawn negated along (a Radial twin is a true reflection); -1: not flipped

/// <summary>
/// The extra copies a symmetric placement makes (plan 274), in the assembly frame. Plan 017b's rules: with a count above one, a part mounted on a parent that
/// is one of a symmetric set is copied onto each sibling of that set (the set's own count must match); a surface mount on a single parent fans out around the
/// parent's axis (Mirror: an even split; Radial: the opposite twin); a stack mount on a single parent has nowhere to fan to. Poses are computed from the
/// parent poses by the shared <see cref="EditorSymmetry"/> operators, replacing the Unity head's orbit in transform space.
/// </summary>
public static class EditorSymmetryCopies
{
    /// <summary>Radial twins closer than this to the primary (squared metres) are not a copy: the primary sits on the mirror plane.</summary>
    public const double MinTwinSeparationSquared = 1e-8;

    /// <summary>
    /// The copies for a hover or a commit with the in-hand part at <paramref name="primary"/> on <paramref name="candidateParentId"/>.
    /// </summary>
    /// <param name="draft">The draft (its tool method and count, its symmetry groups).</param>
    /// <param name="candidateParentId">The entry the primary attaches to, or null (no candidate: no copies).</param>
    /// <param name="surfaceAttach">True for a surface mount.</param>
    /// <param name="primary">The primary's pose in the assembly frame.</param>
    /// <param name="hangarUp">The assembly-frame direction that is up in the hangar.</param>
    /// <param name="keepForward">The twin keeps the part's fore/aft direction by reflecting its frame (<see cref="EditorSymmetry.MirrorTwin"/>); false for a part symmetric about its own lateral plane (wheels, gear, legs), whose twin keeps its orientation.</param>
    /// <param name="nodeDirLocal">The part's surface-node direction in its own numbers (<see cref="EditorPlacement.SurfaceNodeDirection"/>), or null.</param>
    /// <param name="renderedPoseOf">The pose a head draws an entry at (assembly frame), or null to use the stored poses. A head whose drawn frame is shifted from the stored one passes it so the copies sit where the ghost is.</param>
    /// <param name="keepCoincidentTwin">Plan 1594: keep a two-image twin that lands on the primary (a compound link whose start is on the mirror plane; its far end differs).</param>
    public static IReadOnlyList<EditorSymmetryCopy> Collect(
        EditorAssemblyDraft draft,
        string? candidateParentId,
        bool surfaceAttach,
        Pose primary,
        Vec3 hangarUp,
        Func<string, Pose?>? renderedPoseOf = null,
        bool keepForward = false,
        Vec3? nodeDirLocal = null,
        int? negatedAxis = null,
        bool keepCoincidentTwin = false)
    {
        var copies = new List<EditorSymmetryCopy>();
        if (string.IsNullOrEmpty(candidateParentId) || draft.RadialCount <= 1)
            return copies;

        Pose PoseOf(EditorAssemblyDraftEntry entry) => renderedPoseOf?.Invoke(entry.EntryId) ?? entry.AssemblyPose;

        var members = draft.GetGroupMembers(candidateParentId!);
        if (members.Count >= 2)
        {
            // On a grouped parent (plan 719): the held part takes the group's own count, so it goes onto every member whatever count the tool holds (1x is off).
            if (!draft.TryGetEntry(candidateParentId!, out var from))
                return copies;
            var fromPose = PoseOf(from);
            foreach (var member in members)
            {
                if (string.Equals(member.EntryId, candidateParentId, StringComparison.Ordinal))
                    continue;
                var (carried, carriedFlip) = CarryToSibling(draft, from, fromPose, member, PoseOf(member), primary, surfaceAttach, hangarUp, nodeDirLocal, negatedAxis);
                copies.Add(new EditorSymmetryCopy(carried, member.EntryId, carriedFlip));
            }
            return copies;
        }

        if (!surfaceAttach || !draft.TryGetEntry(candidateParentId!, out var parent))
            return copies;

        var parentPose = PoseOf(parent);
        // Plan 560: Mirror is the opposite side, Radial 2x the plane reflection (both 2-image cases drop a twin that lands on the primary); Radial 3+ rotates.
        var images = EditorSymmetry.ImagesAboutWithFlip(primary, parentPose, draft.ToolMethod, draft.RadialCount, hangarUp, keepForward, nodeDirLocal, draft.Facility == EditorFacility.VAB, negatedAxis);
        var twoImages = images.Count == 2 && (draft.ToolMethod == EditorSymmetryMethod.Mirror || draft.RadialCount == 2);
        for (var i = 1; i < images.Count; i++)
        {
            // Plan 1594: a fuel line or strut whose start is on the mirror plane still has a twin: the start is shared but the far end is not (EditorCompoundLink.LinkLanded drops it when it is too).
            if (twoImages && !keepCoincidentTwin && (images[i].Pose.Position - primary.Position).SqrMagnitude < MinTwinSeparationSquared)
                continue;
            copies.Add(new EditorSymmetryCopy(images[i].Pose, candidateParentId!, images[i].FlipAxis));
        }
        return copies;
    }

    /// <summary>
    /// Plan 1001 (the original's behaviour): a stack mount on a part with several matching nodes (an engine plate's bottoms) puts the copies on the other free nodes. For the k-th of
    /// <see cref="EditorAssemblyDraft.RadialCount"/> images the primary is turned 360 k / count degrees about the axis through the centre of the mating nodes along their direction, and the
    /// copy goes on the free mating node nearest the turned node. A turned node that has no free node near it (within a quarter of the node ring's radius) gives no copy. Empty when the parent
    /// is grouped (the sibling rule handles it), has fewer than two mating nodes, or the count is 1.
    /// </summary>
    public static IReadOnlyList<EditorSymmetryCopy> CollectStackNodes(
        EditorAssemblyDraft draft,
        Func<string, PartDefinition?> lookup,
        PartDefinition held,
        EditorCandidate candidate,
        Pose primary,
        Func<string, Pose?>? renderedPoseOf = null)
    {
        var copies = new List<EditorSymmetryCopy>();
        if (candidate.Surface || draft.RadialCount <= 1 || draft.GetGroupMembers(candidate.ParentEntryId).Count >= 2
            || !draft.TryGetEntry(candidate.ParentEntryId, out var parentEntry) || lookup(parentEntry.PartName) is not { } parentBase)
            return copies;
        var parent = EditorPlacement.BoundTo(parentBase, parentEntry);
        var parentPose = renderedPoseOf?.Invoke(parentEntry.EntryId) ?? parentEntry.AssemblyPose;
        var direction = EditorPlacement.Direction(candidate.ParentNode).Normalized;
        // The mating nodes: stack nodes of the parent that point the same way as the chosen one and take the same held node.
        var family = new List<AttachmentNode>();
        foreach (var node in parent.GetAttachmentNodes())
        {
            if (AttachmentNode.IsSurfaceKey(node.Key) || Vec3.Dot(EditorPlacement.Direction(node).Normalized, direction) < 0.99)
                continue;
            if (EditorPlacement.TryGetMatingNode(held.GetAttachmentNodes(), node, out var mate, primary.Rotation, parentPose.Rotation) && string.Equals(mate.Key, candidate.ChildNode.Key, StringComparison.Ordinal))
                family.Add(node);
        }
        if (family.Count < 2)
            return copies;
        var centre = Vec3.Zero;
        foreach (var node in family)
            centre += EditorPlacement.Position(node);
        centre /= family.Count;
        var radius = 0.0;
        foreach (var node in family)
            radius = System.Math.Max(radius, (EditorPlacement.Position(node) - centre).Magnitude);
        if (radius < 1e-6)
            return copies;
        var used = new HashSet<string>(StringComparer.Ordinal) { candidate.ParentNode.Key };
        for (var k = 1; k < draft.RadialCount; k++)
        {
            var angle = 2.0 * System.Math.PI * k / draft.RadialCount;
            var turn = Quat.FromAxisAngle(direction, angle); // in the parent's own frame
            var target = centre + turn.Rotate(EditorPlacement.Position(candidate.ParentNode) - centre);
            AttachmentNode? best = null;
            var bestDistance = radius * 0.25;
            foreach (var node in family)
            {
                if (used.Contains(node.Key) || draft.IsNodeOccupied(parentEntry.EntryId, node.Key) || EditorPlacement.IsStackNodeUsedBySurfaceMount(parentEntry, parent, node))
                    continue;
                var distance = (EditorPlacement.Position(node) - target).Magnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = node;
                }
            }
            if (best is not { } chosen)
                continue;
            used.Add(chosen.Key);
            // The held part turned the same way about the parent's axis (in the assembly frame), then seated on the node.
            var worldTurn = parentPose.Rotation * turn * parentPose.Rotation.Inverse;
            var rotation = (worldTurn * primary.Rotation).Normalized;
            copies.Add(new EditorSymmetryCopy(EditorPlacement.StackGhostPose(parentPose, chosen, candidate.ChildNode, rotation), parentEntry.EntryId, -1, chosen, candidate.ChildNode));
        }
        return copies;
    }

    /// <summary>
    /// A part mounted on <paramref name="from"/> carried onto its symmetric sibling <paramref name="to"/>. The rigid map (the turn that takes one parent onto the other) is right for a ring
    /// and for a stack mount, whose node geometry it keeps; a surface mount on one of a mirror pair is the reflection of it instead (<see cref="EditorSymmetry.ReflectAcrossPair"/>),
    /// or a part on the top of one wing would land under the other (plan 353).
    /// </summary>
    /// <summary>
    /// Plan 1510 (the original's behaviour, owner checked): a part placed on a member of a Mirror symmetry group is placed with Mirror symmetry; the tool's Radial setting is overridden for that
    /// placement. True when the entry is in a group of two or more made with Mirror.
    /// </summary>
    public static bool ForcesMirror(EditorAssemblyDraft draft, string parentEntryId) =>
        draft.TryGetEntry(parentEntryId, out var parent) && parent.SymmetryGroupId is { Length: > 0 } group
        && draft.GetGroupMembers(parentEntryId).Count >= 2
        && draft.TryGetGroupSymmetryMethod(group, out var method) && method == EditorSymmetryMethod.Mirror;

    private static (Pose Pose, int FlipAxis) CarryToSibling(
        EditorAssemblyDraft draft, EditorAssemblyDraftEntry from, Pose fromPose, EditorAssemblyDraftEntry to, Pose toPose, Pose subject, bool surfaceAttach, Vec3 hangarUp, Vec3? nodeDirLocal, int? negatedAxis)
    {
        // Plan 1510 (owner, VAB): Mirror 2x in the assembly building puts a copy on the OPPOSITE side of the vessel's vertical axis (plan 560), so a part placed with Mirror 2x on one of a mirror pair
        // of tanks goes to the other tank's opposite side (front of one, back of the other), the same rule the pair itself followed, taken about the pair's midpoint. Reflecting it across the plane
        // between the tanks (below) kept it on the same side of the view, which the owner saw as "both face me".
        // The mode of the placement picks the rule: Mirror (the tool's, or forced by a Mirror parent pair, as the original does) is the half turn; Radial 2x on a Radial pair keeps its plane reflection below.
        if (surfaceAttach && nodeDirLocal is not null && draft.Facility == EditorFacility.VAB && (draft.ToolMethod == EditorSymmetryMethod.Mirror || ForcesMirror(draft, from.EntryId))
            && draft.GetGroupMembers(from.EntryId).Count == 2
            && OppositeAboutPair(fromPose, toPose, subject, hangarUp) is { } opposite)
            return (opposite, -1);
        // Plan 638: a part on one of a Radial pair is carried to the other as the true reflection (a flipped copy), as the pair itself is; a Mirror pair's is the turned reflection of plan 353.
        if (surfaceAttach && nodeDirLocal is { } nodeDir && from.SymmetryGroupId is { Length: > 0 } group
            && draft.GetGroupMembers(from.EntryId).Count == 2
            && draft.TryGetGroupSymmetryMethod(group, out var method) && (method == EditorSymmetryMethod.Mirror || method == EditorSymmetryMethod.Radial)
            && EditorSymmetry.ReflectAcrossPair(fromPose, toPose, subject, hangarUp, nodeDir, out var flipped, negatedAxis, draft.Facility == EditorFacility.VAB) is { } reflected)
            return (reflected, method == EditorSymmetryMethod.Radial ? flipped : -1);
        return (EditorSymmetry.MapByParent(fromPose, toPose, subject), -1);
    }

    /// <summary>
    /// The half turn of <paramref name="subject"/> about the vertical axis through the midpoint of two parents at the same height (the VAB's Mirror 2x, the opposite side),
    /// or null when the parents are not a left/right pair about a vertical axis or the subject is on that axis.
    /// </summary>
    private static Pose? OppositeAboutPair(Pose fromParent, Pose toParent, Pose subject, Vec3 hangarUp)
    {
        var up = hangarUp.SqrMagnitude < 1e-16 ? Vec3.UnitY : hangarUp.Normalized;
        var apart = toParent.Position - fromParent.Position;
        if (System.Math.Abs(Vec3.Dot(apart, up)) > 1e-6 || (apart - up * Vec3.Dot(apart, up)).SqrMagnitude < 1e-8)
            return null;
        var axisPoint = (fromParent.Position + toParent.Position) * 0.5;
        var offset = subject.Position - axisPoint;
        if ((offset - up * Vec3.Dot(offset, up)).SqrMagnitude < MinTwinSeparationSquared)
            return null;
        // Plan 1510 (owner, tested in the game): the copy is the primary turned a HALF TURN about the vertical through the pair's midpoint, rotation and position together, one proper rotation. The first
        // version took OppositeTwin's pose, whose rotation is the mirror image of the mount axis across the aim plane: right place, but 180+45 degrees off in facing (yaw only).
        var half = Quat.FromAxisAngle(up, System.Math.PI);
        return new Pose(axisPoint + half.Rotate(offset), (half * subject.Rotation).Normalized);
    }

    /// <summary>
    /// The pose to store for the <paramref name="copyIndex"/>th copy (zero-based) once the primary is in the draft. Recomputed from the <i>stored</i> poses, so a
    /// head's drawn frame cannot shift it: an ungrouped parent gives the shared image of the primary about it; a grouped destination carries the primary's
    /// stored pose from its parent onto the sibling.
    /// </summary>
    public static Pose CommitPose(
        EditorAssemblyDraft draft,
        string primaryId,
        string candidateParentId,
        string destParentId,
        int copyIndex,
        Vec3 hangarUp,
        Pose fallback,
        bool keepForward = false,
        Vec3? nodeDirLocal = null,
        bool surfaceAttach = false,
        int? negatedAxis = null) =>
        CommitPoseWithFlip(draft, primaryId, candidateParentId, destParentId, copyIndex, hangarUp, fallback, keepForward, nodeDirLocal, surfaceAttach, negatedAxis).Pose;

    /// <summary><see cref="CommitPose"/> with the part's own axis the copy is drawn negated along (plan 638; -1: not flipped).</summary>
    public static (Pose Pose, int FlipAxis) CommitPoseWithFlip(
        EditorAssemblyDraft draft,
        string primaryId,
        string candidateParentId,
        string destParentId,
        int copyIndex,
        Vec3 hangarUp,
        Pose fallback,
        bool keepForward = false,
        Vec3? nodeDirLocal = null,
        bool surfaceAttach = false,
        int? negatedAxis = null)
    {
        if (draft.GetGroupMembers(destParentId).Count < 2
            && draft.TryGetEntry(destParentId, out var destParent)
            && draft.TryGetEntry(primaryId, out var primaryEntry))
        {
            var images = EditorSymmetry.ImagesAboutWithFlip(primaryEntry.AssemblyPose, destParent.AssemblyPose, draft.ToolMethod, draft.RadialCount, hangarUp, keepForward, nodeDirLocal, draft.Facility == EditorFacility.VAB, negatedAxis);
            return images.Count > copyIndex + 1 ? images[copyIndex + 1] : (primaryEntry.AssemblyPose, -1);
        }
        if (draft.TryGetEntry(candidateParentId, out var fromParent)
            && draft.TryGetEntry(destParentId, out var toParent)
            && draft.TryGetEntry(primaryId, out var primaryStored))
            return CarryToSibling(draft, fromParent, fromParent.AssemblyPose, toParent, toParent.AssemblyPose, primaryStored.AssemblyPose, surfaceAttach, hangarUp, nodeDirLocal, negatedAxis);
        return (fallback, -1);
    }
}
