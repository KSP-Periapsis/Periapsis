// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// Servos in the vessel editor (plan 432, robotics step 3). The draft always stands posed at each servo's effective target (what the saved craft's poses are, and so where a launch begins): changing a servo's target
/// poses the parts on its moving side in the draft itself, by the same <see cref="ServoRig"/> and <see cref="ServoPose"/> flight uses, for the servo and every member of its symmetry set. The preview is the same pose with a
/// coordinate of the player's choosing, returned for the head to draw and never written to the draft.
/// </summary>
public static class EditorServoRules
{
    /// <summary>The effective target of a draft entry that is a posable servo, or null for any other part.</summary>
    public static double? CoordinateOf(EditorAssemblyDraftEntry entry, ServoCatalogue servos) =>
        servos.TryGet(entry.PartName, out var part) ? ServoMotion.EffectiveTarget(part.Spec, entry.LaunchSettings?.Robotics ?? new RoboticSettings()) : null;

    private static Dictionary<string, double> Coordinates(EditorAssemblyDraft draft, ServoCatalogue servos)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var e in draft.Entries)
        {
            if (CoordinateOf(e, servos) is { } c)
                map[e.EntryId] = c;
        }
        return map;
    }

    /// <summary>The rig of the draft's servos at the coordinates the draft stands at.</summary>
    public static ServoRig RigOf(EditorAssemblyDraft draft, ServoCatalogue servos, out IReadOnlyList<CraftAssemblyPart> parts)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(servos);
        parts = draft.Snapshot(servos.Definitions).Parts;
        return servos.HasServos ? ServoRig.Build(parts, servos, Coordinates(draft, servos)) : ServoRig.Empty;
    }

    /// <summary>True when a loop locks the servo's joint (a strut or another path joins its two sides): the editor warns, and flight holds it.</summary>
    public static bool IsLoopLocked(EditorAssemblyDraft draft, string entryId, ServoCatalogue servos)
    {
        var rig = RigOf(draft, servos, out _);
        return rig.TryGet(entryId, out var link) && link.Locked;
    }

    /// <summary>
    /// Changes the servo settings of <paramref name="entryId"/> and its symmetry set (each member from its own settings). When that moves a member's effective target, the parts on its moving side are posed in the draft to
    /// the new coordinate. A rotor or a part that is not a servo only takes the settings. Returns null when it ran, else why not.
    /// </summary>
    public static string? Change(EditorAssemblyDraft draft, string entryId, PartDefinition part, ServoCatalogue? servos, Func<RoboticSettings, RoboticSettings> change)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(part);
        Guard.ThrowIfNull(change);
        if (part.Robotics?.Servo is not { } spec)
            return "the part is not a servo or rotor";
        if (!draft.TryGetEntry(entryId, out _))
            return "no such part in the draft";

        if (spec.IsPositionServo && servos is not null && servos.HasServos)
        {
            var rig = RigOf(draft, servos, out var parts);
            var from = new Dictionary<string, double>(StringComparer.Ordinal);
            var to = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var member in draft.GetGroupMembers(entryId))
            {
                if (!servos.TryGet(member.PartName, out var memberPart))
                    continue;
                var oldSettings = member.LaunchSettings?.Robotics ?? new RoboticSettings();
                var oldCoordinate = ServoMotion.EffectiveTarget(memberPart.Spec, oldSettings);
                var newCoordinate = ServoMotion.EffectiveTarget(memberPart.Spec, change(oldSettings));
                if (System.Math.Abs(newCoordinate - oldCoordinate) > 1e-12)
                {
                    from[member.EntryId] = oldCoordinate;
                    to[member.EntryId] = newCoordinate;
                }
            }
            if (from.Count > 0)
            {
                var posed = rig.Repose(parts, servos, from, to, ignoreTolerance: true);
                if (!ReferenceEquals(posed, parts))
                {
                    var changed = new Dictionary<string, Pose>(StringComparer.Ordinal);
                    for (var i = 0; i < posed.Count && i < parts.Count; i++)
                    {
                        if (!posed[i].LocalPose.Equals(parts[i].LocalPose))
                            changed[posed[i].PartInstanceId] = posed[i].LocalPose;
                    }
                    draft.SetEntryPoses(changed);
                }
            }
        }
        draft.UpdateLaunchSettings(entryId, s => s.WithRobotics(change(s.Robotics ?? new RoboticSettings()).NormalisedFor(spec)));
        return null;
    }

    /// <summary>
    /// The poses of every draft entry (in the draft's order) with the symmetry set of <paramref name="entryId"/> previewed at <paramref name="coordinate"/> (clamped to the soft limits): the view the preview slider
    /// draws. The draft is not touched.
    /// </summary>
    public static IReadOnlyList<Pose> PreviewPoses(EditorAssemblyDraft draft, string entryId, ServoCatalogue servos, double coordinate)
    {
        var rig = RigOf(draft, servos, out var parts);
        var from = new Dictionary<string, double>(StringComparer.Ordinal);
        var to = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var member in draft.GetGroupMembers(entryId))
        {
            if (!servos.TryGet(member.PartName, out var memberPart))
                continue;
            var settings = member.LaunchSettings?.Robotics ?? new RoboticSettings();
            var (min, max) = ServoMotion.SoftLimits(memberPart.Spec, settings);
            from[member.EntryId] = ServoMotion.EffectiveTarget(memberPart.Spec, settings);
            to[member.EntryId] = System.Math.Clamp(coordinate, min, max);
        }
        var posed = from.Count == 0 ? parts : rig.Repose(parts, servos, from, to, ignoreTolerance: true);
        var result = new Pose[parts.Count];
        for (var i = 0; i < parts.Count; i++)
            result[i] = posed[i].LocalPose;
        return result;
    }

    /// <summary>The coordinates the draft's servos are previewed at, for the head's own joint nodes: the one preview coordinate for the set of <paramref name="entryId"/>, by entry id.</summary>
    public static IReadOnlyDictionary<string, double> PreviewCoordinates(EditorAssemblyDraft draft, string entryId, ServoCatalogue servos, double coordinate)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var member in draft.GetGroupMembers(entryId))
        {
            if (!servos.TryGet(member.PartName, out var memberPart))
                continue;
            var (min, max) = ServoMotion.SoftLimits(memberPart.Spec, member.LaunchSettings?.Robotics ?? new RoboticSettings());
            map[member.EntryId] = System.Math.Clamp(coordinate, min, max);
        }
        return map;
    }
}
