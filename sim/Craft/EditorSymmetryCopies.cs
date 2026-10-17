// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>One extra image of an in-hand part: its pose in the assembly frame and the entry it attaches to.</summary>
public readonly record struct EditorSymmetryCopy(Pose Pose, string DestParentId);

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
    /// <param name="keepForward">The twin keeps the part's fore/aft direction (<see cref="EditorSymmetry.RadialOpposite"/>); false for wheels and legs.</param>
    /// <param name="renderedPoseOf">The pose a head draws an entry at (assembly frame), or null to use the stored poses. A head whose drawn frame is shifted from the stored one passes it so the copies sit where the ghost is.</param>
    public static IReadOnlyList<EditorSymmetryCopy> Collect(
        EditorAssemblyDraft draft,
        string? candidateParentId,
        bool surfaceAttach,
        Pose primary,
        Vec3 hangarUp,
        Func<string, Pose?>? renderedPoseOf = null,
        bool keepForward = false)
    {
        var copies = new List<EditorSymmetryCopy>();
        if (string.IsNullOrEmpty(candidateParentId) || draft.RadialCount <= 1)
            return copies;

        Pose PoseOf(EditorAssemblyDraftEntry entry) => renderedPoseOf?.Invoke(entry.EntryId) ?? entry.AssemblyPose;

        var members = draft.GetGroupMembers(candidateParentId!);
        if (members.Count >= 2)
        {
            // On a grouped parent: only the same count as the group copies the tree onto each sibling.
            if (draft.RadialCount != members.Count || !draft.TryGetEntry(candidateParentId!, out var from))
                return copies;
            var fromPose = PoseOf(from);
            foreach (var member in members)
            {
                if (string.Equals(member.EntryId, candidateParentId, StringComparison.Ordinal))
                    continue;
                copies.Add(new EditorSymmetryCopy(EditorSymmetry.MapByParent(fromPose, PoseOf(member), primary), member.EntryId));
            }
            return copies;
        }

        if (!surfaceAttach || !draft.TryGetEntry(candidateParentId!, out var parent))
            return copies;

        var parentPose = PoseOf(parent);
        if (draft.ToolMethod == EditorSymmetryMethod.Radial)
        {
            var twin = EditorSymmetry.RadialOpposite(parentPose, primary, hangarUp, keepForward);
            if ((twin.Position - primary.Position).SqrMagnitude >= MinTwinSeparationSquared)
                copies.Add(new EditorSymmetryCopy(twin, candidateParentId!));
            return copies;
        }

        var images = EditorSymmetry.ImagesAbout(primary, parentPose, draft.ToolMethod, draft.RadialCount, hangarUp);
        for (var i = 1; i < images.Count; i++)
            copies.Add(new EditorSymmetryCopy(images[i], candidateParentId!));
        return copies;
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
        bool keepForward = false)
    {
        if (draft.GetGroupMembers(destParentId).Count < 2
            && draft.TryGetEntry(destParentId, out var destParent)
            && draft.TryGetEntry(primaryId, out var primaryEntry))
        {
            var images = EditorSymmetry.ImagesAbout(primaryEntry.AssemblyPose, destParent.AssemblyPose, draft.ToolMethod, draft.RadialCount, hangarUp, keepForward);
            return images.Count > copyIndex + 1 ? images[copyIndex + 1] : primaryEntry.AssemblyPose;
        }
        if (draft.TryGetEntry(candidateParentId, out var fromParent)
            && draft.TryGetEntry(destParentId, out var toParent)
            && draft.TryGetEntry(primaryId, out var primaryStored))
            return EditorSymmetry.MapByParent(fromParent.AssemblyPose, toParent.AssemblyPose, primaryStored.AssemblyPose);
        return fallback;
    }
}
