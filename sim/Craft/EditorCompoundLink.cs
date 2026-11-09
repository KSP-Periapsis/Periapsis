// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Placing a fuel line or a strut in the editor (plan 336), the part of the rule both heads share. A compound part is placed in two clicks: the first mounts its
/// start on a part's surface (the ordinary surface mount, <see cref="EditorSurfaceAttach"/>), the second picks the other end on another part's surface. This class turns the
/// two ends into the saved link (<c>PARTDATA pos/rot/dir</c> in the part's own frame, docs/01 section 12.6.5.1), says whether the line may stand (two different parts, length,
/// no third part in between), and carries the link onto the symmetry copies of the line from their stored poses.
/// </summary>
public static class EditorCompoundLink
{
    /// <summary>The shortest line a click may make, in metres (a zero-length strut exists in stock craft, but not by clicking).</summary>
    public const double MinLengthMetres = 0.05;

    /// <summary>The part's own <c>maxLength</c> key is read; this is the stock value used when a part has none (metres).</summary>
    public const double DefaultMaxLengthMetres = 10.0;

    /// <summary>How far outside the end point (along its normal) the probe that finds the part under a carried end starts, in metres.</summary>
    public const double EndProbeMetres = 0.25;

    /// <summary>True for a fuel line or a strut: a part with a <c>CModuleLinkedMesh</c>.</summary>
    public static bool IsCompound(PartDefinition part) => LinkedMeshData.HasLinkedMesh(part);

    /// <summary>The longest line a part allows (its <c>maxLength</c> key), in metres.</summary>
    public static double MaxLengthMetres(PartDefinition part)
    {
        var values = part.SourceNode.GetValues("maxLength");
        return values.Count > 0 && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0
            ? v
            : DefaultMaxLengthMetres;
    }

    /// <summary>
    /// The link of a part posed at <paramref name="partPose"/> whose far end is the world point <paramref name="end"/> on a surface with outward normal
    /// <paramref name="endNormal"/>: <c>pos</c> the end in the part's frame, <c>dir</c> its direction, <c>rot</c> the rotation that turns the end anchor's +X
    /// (the way its cap faces) onto the outward normal (stock: the anchor faces back toward the mount, 47 of 47 decidable, docs/01 section 12.6.5.1).
    /// </summary>
    public static LinkedMeshAttachment BuildLink(Pose partPose, Vec3 end, Vec3 endNormal)
    {
        var inverse = partPose.Rotation.Inverse;
        var position = inverse.Rotate(end - partPose.Position);
        var direction = position.Magnitude > 1e-12 ? position / position.Magnitude : new Vec3(-1, 0, 0);
        var normalLocal = inverse.Rotate(endNormal.SqrMagnitude > 1e-12 ? endNormal.Normalized : Vec3.UnitX);
        var rotation = LinkedMeshPose.FromToRotation(Vec3.UnitX, normalLocal);
        return new LinkedMeshAttachment(position, rotation, direction);
    }

    /// <summary>The first hit of a ray: the entry it is on (null when it hit something that is not a part) and its distance along the ray.</summary>
    public readonly record struct SegmentHit(string? EntryId, double Distance);

    /// <summary>
    /// Casts a ray against the placed parts and returns the first hit within <paramref name="maxDistance"/>, or null. Fuel lines and struts are never hit (a line may cross
    /// another line) and neither are the parts named by <paramref name="ignoreA"/> and <paramref name="ignoreB"/> (null: none).
    /// </summary>
    public delegate SegmentHit? SegmentCast(Vec3 origin, Vec3 direction, double maxDistance, string? ignoreA, string? ignoreB);

    /// <summary>The verdict on one line: whether it may stand, why not, its length, and the part it passes through when that is why not.</summary>
    public readonly record struct Verdict(bool Ok, string Reason, double Length, string? BlockedByEntryId = null);

    /// <summary>
    /// Whether a line from <paramref name="start"/> (on <paramref name="startEntryId"/>) to <paramref name="end"/> (on <paramref name="endEntryId"/>) may stand: the ends are on two
    /// different parts, the length is between <see cref="MinLengthMetres"/> and <paramref name="maxLength"/>, and nothing but those two parts is in the way (the line may
    /// run through the part it starts on, as in the original game, but not through a third). A line that passes through a third part is refused.
    /// </summary>
    public static Verdict Evaluate(string startEntryId, string? endEntryId, Vec3 start, Vec3 end, double maxLength, SegmentCast cast)
    {
        var span = end - start;
        var length = span.Magnitude;
        if (endEntryId is null)
            return new Verdict(false, "the line does not reach a part", length);
        if (string.Equals(endEntryId, startEntryId, StringComparison.Ordinal))
            return new Verdict(false, "pick another part for the far end", length);
        if (length < MinLengthMetres)
            return new Verdict(false, "too short: click farther from the start", length);
        if (length > maxLength)
            return new Verdict(false, $"too long: {length:0.0} m, at most {maxLength:0.0} m", length);
        if (cast(start, span / length, length, startEntryId, endEntryId) is { } hit)
            return new Verdict(false, "the line passes through another part", length, hit.EntryId);
        return new Verdict(true, "", length);
    }

    /// <summary>The part whose surface is at <paramref name="end"/> (outward normal <paramref name="endNormal"/>): the first part a probe from just outside it meets, or null.</summary>
    public static string? EntryAt(Vec3 end, Vec3 endNormal, SegmentCast cast)
    {
        var n = endNormal.SqrMagnitude > 1e-12 ? endNormal.Normalized : Vec3.UnitY;
        var hit = cast(end + n * EndProbeMetres, -n, EndProbeMetres * 2, null, null);
        return hit is { } h && h.Distance < EndProbeMetres * 2 - 1e-9 ? h.EntryId : null;
    }

    /// <summary>
    /// A line's far end carried onto a symmetry copy of its start (plan 336). The copy's start is where the surface rule's symmetry put it, but that rule is not one motion of
    /// the whole craft (the radial twin reflects the position and turns the orientation, a grouped parent maps by its own pose), so the end cannot be carried by
    /// the start's own motion. The end is instead swept about the centre part's axis (its local +Y through its origin) by the angle the start swept about the same axis, and moved along
    /// the axis by the height the start moved: a ring of boosters round a core gets a ring of lines onto the core, whichever symmetry made the ring. The surface normal turns with it.
    /// </summary>
    /// <param name="target">The pose of the part the symmetry turns about (<see cref="SweepCentre"/>): the part the primary's line reaches, or the part it is mounted on.</param>
    /// <param name="primaryStart">The primary's start point.</param>
    /// <param name="copyStart">The copy's start point.</param>
    /// <param name="end">The primary's end point.</param>
    /// <param name="endNormal">The surface normal at the primary's end.</param>
    /// <param name="reflect">Plan 1589: the symmetry is a pair (Mirror or Radial 2x). When the copy's start is not on the opposite side of the axis from the primary's (the spaceplane hangar's plane reflection through the craft axis) the end is reflected across the plane through the axis that lies between the two starts: a turn by the starts' angle would put it on the wrong side of a part that is not symmetric about the starts. On the opposite side (the assembly building's pair) the half turn is right and used.</param>
    /// <param name="hangarUp">Plan 1594: the hangar's vertical. With <paramref name="reflect"/>, a copy whose start coincides with the primary's (the start is on the mirror plane) has no plane between the starts to read: the end is reflected across the plane <see cref="EditorSymmetry.MirrorTwin(Pose, Pose, Vec3, bool, Vec3?, bool, int?)"/> uses (<see cref="EditorSymmetry.MirrorPlaneNormal"/>). Null: the end is carried unchanged.</param>
    public static (Vec3 End, Vec3 Normal) SweepEnd(Pose target, Vec3 primaryStart, Vec3 copyStart, Vec3 end, Vec3 endNormal, bool reflect = false, Vec3? hangarUp = null)
    {
        var axis = target.Rotation.Rotate(Vec3.UnitY).Normalized;
        var reference = System.Math.Abs(Vec3.Dot(axis, Vec3.UnitX)) < 0.9 ? Vec3.UnitX : Vec3.UnitZ;
        var xRef = (reference - axis * Vec3.Dot(reference, axis)).Normalized;
        var yRef = Vec3.Cross(axis, xRef);

        (double Height, Vec3 Around, double Angle) Cylinder(Vec3 point)
        {
            var v = point - target.Position;
            var h = Vec3.Dot(v, axis);
            var around = v - axis * h;
            var angle = around.SqrMagnitude < 1e-12 ? 0.0 : System.Math.Atan2(Vec3.Dot(around, yRef), Vec3.Dot(around, xRef));
            return (h, around, angle);
        }

        var s0 = Cylinder(primaryStart);
        var si = Cylinder(copyStart);
        var e = Cylinder(end);
        if (reflect)
        {
            var across = si.Around - s0.Around;
            if (across.SqrMagnitude < 1e-12 && hangarUp is { } up)
            {
                var plane = EditorSymmetry.MirrorPlaneNormal(axis, up);
                plane = (plane - axis * Vec3.Dot(plane, axis)).Normalized;
                var mirroredEnd = e.Around - plane * (2 * Vec3.Dot(e.Around, plane));
                var mirroredNormal = endNormal - plane * (2 * Vec3.Dot(endNormal, plane));
                return (target.Position + axis * (e.Height + si.Height - s0.Height) + mirroredEnd, mirroredNormal);
            }
            var opposite = Vec3.Dot(si.Around, s0.Around) < -0.999 * si.Around.Magnitude * s0.Around.Magnitude;
            if (across.SqrMagnitude > 1e-12 && !opposite)
            {
                var n = across.Normalized;
                var mirrored = e.Around - n * (2 * Vec3.Dot(e.Around, n));
                var normalMirrored = endNormal - n * (2 * Vec3.Dot(endNormal, n));
                return (target.Position + axis * (e.Height + si.Height - s0.Height) + mirrored, normalMirrored);
            }
        }
        var turn = Quat.FromAxisAngle(axis, si.Angle - s0.Angle);
        var carried = target.Position + axis * (e.Height + si.Height - s0.Height) + turn.Rotate(e.Around);
        return (carried, turn.Rotate(endNormal));
    }

    /// <summary>
    /// The part a ring of lines turns about: when the line is mounted on one of a symmetric set (a booster of a ring) the ring is round the part it reaches (the core); when it is
    /// mounted on a part that is not in a set (the core) the ring is round that part and the ends land on the set (the boosters).
    /// </summary>
    public static string SweepCentre(EditorAssemblyDraft draft, string parentEntryId, string targetEntryId) =>
        draft.GetGroupMembers(parentEntryId).Count >= 2 ? targetEntryId : parentEntryId;

    /// <summary>
    /// Plan 1589: the part a copy's line turns about when the copy is mounted on another part than the primary (<paramref name="copyParentEntryId"/>, a member of the same ring). The ring is
    /// round the nearest part both mounts hang from (the core the outer tanks stand on), not round the target: with two rings of tanks round a core (a line from a tank of one ring to a
    /// tank of the other) the target is itself in a ring, and turning about it sent every copy back to the same target. Without a common ancestor (parts placed free) the older rule decides.
    /// </summary>
    public static string SweepCentre(EditorAssemblyDraft draft, string parentEntryId, string copyParentEntryId, string targetEntryId)
    {
        if (!string.Equals(parentEntryId, copyParentEntryId, StringComparison.Ordinal))
        {
            var chain = new HashSet<string>(StringComparer.Ordinal);
            for (var id = ParentOf(draft, parentEntryId); id is not null && chain.Add(id); id = ParentOf(draft, id))
            {
            }
            for (var id = ParentOf(draft, copyParentEntryId); id is not null; id = ParentOf(draft, id))
            {
                if (chain.Contains(id))
                    return id;
            }
        }
        return SweepCentre(draft, parentEntryId, targetEntryId);
    }

    /// <summary>Plan 1594: true when a copy's link has both ends where the primary's has (within <see cref="EditorSymmetryCopies.MinTwinSeparationSquared"/>): it is the same link, not a twin.</summary>
    public static bool IsSameLink(Vec3 primaryStart, Vec3 primaryEnd, Vec3 copyStart, Vec3 copyEnd) =>
        (copyStart - primaryStart).SqrMagnitude < EditorSymmetryCopies.MinTwinSeparationSquared
        && (copyEnd - primaryEnd).SqrMagnitude < EditorSymmetryCopies.MinTwinSeparationSquared;

    private static string? ParentOf(EditorAssemblyDraft draft, string entryId) =>
        draft.TryGetEntry(entryId, out var e) ? e.ParentEntryId : null;

    /// <summary>
    /// Gives each part just committed (<paramref name="landed"/>, the primary first) its link. The primary reaches <paramref name="end"/> on <paramref name="endEntryId"/>; each
    /// copy reaches the end swept about the target onto its own start (<see cref="SweepEnd"/>), on whichever part is there (<see cref="EntryAt"/>),
    /// and keeps its line only if that line may stand (<see cref="Evaluate"/>). A part whose line may not stand is taken off the draft again and said in
    /// <paramref name="warnings"/>. Returns the ids that kept their line.
    /// </summary>
    public static IReadOnlyList<string> LinkLanded(
        EditorAssemblyDraft draft,
        PartDefinition part,
        IReadOnlyList<string> landed,
        Vec3 end,
        Vec3 endNormal,
        string endEntryId,
        SegmentCast cast,
        List<string> warnings,
        Vec3? hangarUp = null)
    {
        var kept = new List<string>();
        if (landed.Count == 0 || !draft.TryGetEntry(landed[0], out var primary))
            return kept;
        var maxLength = MaxLengthMetres(part);
        var isFuelLine = CraftAssembly.IsFuelLine(part, part.Name);
        var reflect = landed.Count == 2; // a pair: where its twin is not on the opposite side of the axis, it is the plane reflection (the spaceplane hangar), see SweepEnd
        for (var i = 0; i < landed.Count; i++)
        {
            if (!draft.TryGetEntry(landed[i], out var entry))
                continue;
            var pose = entry.AssemblyPose;
            var (copyEnd, copyNormal) = i == 0
                ? (end, endNormal)
                : primary.ParentEntryId is { } primaryParent && draft.TryGetEntry(SweepCentre(draft, primaryParent, entry.ParentEntryId ?? primaryParent, endEntryId), out var centre)
                    ? SweepEnd(centre.AssemblyPose, primary.AssemblyPose.Position, pose.Position, end, endNormal, reflect, hangarUp)
                    : (end, endNormal);
            if (i > 0 && IsSameLink(primary.AssemblyPose.Position, end, pose.Position, copyEnd))
            {
                // Plan 1594: a twin whose start and end both coincide with the primary's is the primary itself (the link lies in the mirror plane): no copy.
                draft.Detach(entry.EntryId);
                continue;
            }
            var target = i == 0 ? endEntryId : EntryAt(copyEnd, copyNormal, cast);
            var verdict = Evaluate(entry.ParentEntryId ?? entry.EntryId, target, pose.Position, copyEnd, maxLength, cast);
            if (!verdict.Ok || target is null)
            {
                warnings.Add($"{(i == 0 ? "line" : "copy " + i)}: {verdict.Reason}{(verdict.BlockedByEntryId is { } blocker ? " (" + (draft.TryGetEntry(blocker, out var b) ? b.PartName : blocker) + ")" : "")}");
                draft.Detach(entry.EntryId);
                continue;
            }
            draft.SetLinkedMesh(entry.EntryId, BuildLink(pose, copyEnd, copyNormal));
            if (isFuelLine)
                draft.SetFuelLineTarget(entry.EntryId, target);
            else
                draft.SetStrutTarget(entry.EntryId, target);
            kept.Add(entry.EntryId);
        }
        return kept;
    }
}
