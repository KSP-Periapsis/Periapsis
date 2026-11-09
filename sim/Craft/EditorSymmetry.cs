// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Last-used symmetry tool on an <see cref="EditorAssemblyDraft"/> (docs/01 §12.6.1
/// <c>symMethod</c> is this setting, not proof of group membership).
/// </summary>
public enum EditorSymmetryMethod
{
    Off = 0,
    Mirror = 1,
    Radial = 2,
}

/// <summary>
/// Mirror / Radial pose images (docs/plans/017b-editor-symmetry.md).
/// The hangar renders and mates parts in <b>body</b> space using each mesh's own
/// local +Y as the stack/cylinder (node_stack_top). Orbiting in assembly space
/// about local +Y therefore rings around the wrong visual axis. <see cref="ImagesAbout"/>
/// detects the parent's cylinder as body-local +Y, even-splits (Mirror) or
/// same-side-180s (Radial) in that frame, then converts back to assembly.
/// </summary>
public static class EditorSymmetry
{
    /// <summary>Legal Mirror copy counts: even split about the parent's cylinder.</summary>
    public static readonly int[] MirrorCounts = { 2, 3, 4, 6, 8 };

    /// <summary>X-key cycle for Mirror: 1 (no extras) then the legal copy counts.</summary>
    public static readonly int[] CopyCounts = { 1, 2, 3, 4, 6, 8 };

    /// <summary>
    /// Plan 633: a negated-axis code (<see cref="EditorPlacement.MirrorNegatedAxis"/>) carries the axis (0 to 2) and, with this flag, that the axis is pinned: the twin negates exactly that axis whatever the player's
    /// rotation puts along the fuselage (the swap <see cref="ReflectedRotation"/> otherwise makes to keep a part from turning end for end). A landing gear's axle is pinned: the wheel is the same wheel
    /// turned about its axle, so the twin's wheel rolls the mirror image of the primary's, forward as the primary's does.
    /// </summary>
    public const int PinnedFlag = 4;

    /// <summary>The code for an axis that is pinned (<see cref="PinnedFlag"/>).</summary>
    public static int Pin(int axis) => axis | PinnedFlag;

    /// <summary>The axis (0 to 2) of a negated-axis code.</summary>
    public static int AxisOf(int code) => code & 3;

    /// <summary>Whether a negated-axis code is pinned.</summary>
    public static bool IsPinned(int code) => (code & PinnedFlag) != 0;

    public static bool IsLegalMirrorCount(int n)
    {
        for (var i = 0; i < MirrorCounts.Length; i++)
        {
            if (MirrorCounts[i] == n)
                return true;
        }

        return false;
    }

    /// <summary>
    /// N poses in a <b>cylinder frame</b> whose +Y is the stack. Mirror even-splits
    /// about that axis. Radial-2 is a left/right flip across the parent's own
    /// midline (local X → −X, height and fore/aft kept) so spacing depends on
    /// the click, not a fixed 90° follow.
    /// </summary>
    public static IReadOnlyList<Pose> Images(Pose primary, EditorSymmetryMethod method, int count = 2)
    {
        if (method == EditorSymmetryMethod.Off || count <= 1)
            return new[] { primary };

        if (method == EditorSymmetryMethod.Radial)
        {
            if (!IsLegalMirrorCount(count))
                throw new ArgumentOutOfRangeException(
                    nameof(count),
                    count,
                    "Mirror copy count must be 2, 3, 4, 6, or 8 (docs/01 §12.6.1).");

            var result = new Pose[count];
            result[0] = primary;
            for (var k = 1; k < count; k++)
            {
                var angle = -2.0 * System.Math.PI * k / count;
                result[k] = OrbitPose(primary, Vec3.UnitY, angle);
            }

            return result;
        }

        if (method == EditorSymmetryMethod.Mirror)
        {
            if (count != 2)
                throw new ArgumentOutOfRangeException(
                    nameof(count),
                    count,
                    "Radial only supports count 2 (plus 1 = off).");

            // Position flips to the opposite side; orientation stays identical
            // to the primary — see MirrorTwin's doc comment for why.
            var p = primary.Position;
            var flipped = new Pose(new Vec3(-p.X, p.Y, p.Z), primary.Rotation);
            return new[] { primary, flipped };
        }

        throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown symmetry method.");
    }

    /// <summary>
    /// Images of <paramref name="primary"/> around <paramref name="pivot"/>'s
    /// <b>rendered cylinder</b> (body-local +Y, the stack the hangar actually
    /// shows). A standing tank and a lying-down tank therefore disagree on
    /// which assembly axis the ring uses.
    /// </summary>
    public static IReadOnlyList<Pose> ImagesAbout(
        Pose primary,
        Pose pivot,
        EditorSymmetryMethod method,
        int radialCount = 2,
        Vec3? hangarUp = null,
        bool keepForward = false,
        Vec3? nodeDirLocal = null,
        bool aimOpposite = false,
        int? negatedAxis = null)
    {
        var withFlip = ImagesAboutWithFlip(primary, pivot, method, radialCount, hangarUp, keepForward, nodeDirLocal, aimOpposite, negatedAxis);
        var poses = new Pose[withFlip.Count];
        for (var i = 0; i < poses.Length; i++)
            poses[i] = withFlip[i].Pose;
        return poses;
    }

    /// <summary>
    /// <see cref="ImagesAbout"/> with, for each image, the part's own axis (0 to 2) its geometry is drawn negated along (-1: not flipped). Plan 638 (owner): Radial is the two-copy left/right mode and its
    /// twin is a true reflection of the primary (a left-handed copy: the pose of <see cref="MirrorTwin"/> and the negated axis that makes it the exact mirror image, not a turned copy of the same part).
    /// Mirror, and the primary itself, are never flipped; neither is a Radial twin that is only a half turn (a part with no mount direction to reflect).
    /// </summary>
    public static IReadOnlyList<(Pose Pose, int FlipAxis)> ImagesAboutWithFlip(
        Pose primary,
        Pose pivot,
        EditorSymmetryMethod method,
        int radialCount = 2,
        Vec3? hangarUp = null,
        bool keepForward = false,
        Vec3? nodeDirLocal = null,
        bool aimOpposite = false,
        int? negatedAxis = null)
    {
        (Pose, int)[] Plain(IReadOnlyList<Pose> poses)
        {
            var r = new (Pose, int)[poses.Count];
            for (var i = 0; i < r.Length; i++)
                r[i] = (poses[i], -1);
            return r;
        }
        // Plan 560 (owner design choice, may differ from the original's naming): Mirror 2x puts the twin exactly on the opposite side of the vessel's axis (the half turn's position,
        // the orientation the original's mirror image); Radial 2x is the plane reflection (MirrorTwin). Radial 3 and more stay rotational below.
        // Plan 633b (owner): in the spaceplane hangar Mirror 2x is the mirror image across the vertical plane through the craft axis too, the same as Radial 2x (a belly gear's twin hangs from the belly,
        // wheels down, not on the upper side); the opposite-side rule stays in the assembly building, where the axis is vertical and every plane through it is vertical.
        if (method == EditorSymmetryMethod.Mirror && radialCount == 2 && aimOpposite)
            return Plain(new[] { primary, OppositeTwin(pivot, primary, hangarUp ?? Vec3.UnitY, keepForward, nodeDirLocal, aimOpposite, negatedAxis) });
        if (method == EditorSymmetryMethod.Radial && radialCount == 2)
        {
            var twin = MirrorTwin(pivot, primary, hangarUp ?? Vec3.UnitY, out var flipped, keepForward, nodeDirLocal, aimOpposite, negatedAxis);
            return new[] { (primary, -1), (twin, flipped) };
        }
        if (method == EditorSymmetryMethod.Mirror && radialCount == 2)
            return Plain(new[] { primary, MirrorTwin(pivot, primary, hangarUp ?? Vec3.UnitY, keepForward, nodeDirLocal, aimOpposite, negatedAxis) });

        // Mirror also works directly in the assembly frame, like Radial. The stack is the
        // pivot's own local +Y in ASSEMBLY space (a standing tank's parts run along assembly
        // Y). The old path first converted to vessel-body space with AssemblyToBodyPose,
        // but that conjugates the rotation: an identity pivot stays identity, so its
        // "local +Y" came out as body +Y, which is assembly Z. The ring then turned
        // about the wrong axis. A 2x copy of a surface part landed below the tank's
        // centre by twice the primary's height offset instead of level with it
        // (radial decouplers on a standing tank: +0.65 m and -0.65 m).
        var frame = CylinderFrame(pivot, primary.Position);
        var local = frame.Inverse.Compose(primary);
        // Plan 561: Mirror 3x and up are the rotational rings about the vessel's axis, as before.
        var localImages = Images(local, method == EditorSymmetryMethod.Mirror && radialCount > 2 ? EditorSymmetryMethod.Radial : method, radialCount);
        var assembly = new Pose[localImages.Count];
        for (var i = 0; i < localImages.Count; i++)
            assembly[i] = frame.Compose(localImages[i]);

        return Plain(assembly);
    }

    /// <summary>
    /// Plan 1594: the unit normal of the plane <see cref="MirrorTwin(Pose, Pose, Vec3, bool, Vec3?, bool, int?)"/> reflects across, for a cylinder axis <paramref name="cylinderAxis"/> and the hangar's vertical
    /// <paramref name="up"/>: the tube's left/right direction (any axis perpendicular to the cylinder when it stands vertical).
    /// </summary>
    public static Vec3 MirrorPlaneNormal(Vec3 cylinderAxis, Vec3 up)
    {
        var spread = Vec3.Cross(cylinderAxis, up);
        if (spread.SqrMagnitude < 1e-16)
        {
            spread = Vec3.Cross(cylinderAxis, Vec3.UnitZ);
            if (spread.SqrMagnitude < 1e-16)
                spread = Vec3.Cross(cylinderAxis, Vec3.UnitX);
        }

        return spread.Normalized;
    }

    /// <summary>
    /// Radial 2× twin, in whatever frame the caller is working in (the hangar's
    /// assembly frame), with <paramref name="hangarUp"/> giving that frame's own
    /// vertical.
    /// <para>
    /// <b>Position</b> reflects across the plane whose normal is the tube's
    /// horizontal (left/right) axis, so height and fore/aft are preserved and only
    /// the sideways offset flips. A rover's two wheels (or a plane's two wings)
    /// must land at the same height, mirrored left/right, never one above the
    /// other. This is a genuine reflection — negating exactly one of three axes —
    /// which no rotation can reproduce, so it cannot share a transform with the
    /// orientation below.
    /// </para>
    /// <para>
    /// <b>Orientation</b> turns 180° about <paramref name="hangarUp"/>. That axis
    /// is the one that must survive: a wheel that pointed down still points down,
    /// a leg that stood on the ground still stands on it. The other two axes flip,
    /// which is exactly what carries a surface mount's outward normal from the
    /// primary's side of the tube to the copy's — without it the copy sits with
    /// its body against the hull and its attach face outward. The fore/aft flip
    /// that comes with it is invisible on the parts this applies to.
    /// </para>
    /// <para>
    /// Turning about the <i>cylinder</i> axis instead — the obvious-looking choice,
    /// and what this did before — is right only when the tube happens to stand
    /// vertically, because then the cylinder axis <i>is</i> the vertical. On a
    /// rover or plane chassis lying along the floor it tips every copy over.
    /// </para>
    /// </summary>
    /// <param name="keepForward">
    /// Plan 353 (replaces plan 327's wheel and leg exception): the twin is the reflection of the primary's frame, which keeps the fore/aft direction, as the original's mirror does. True for
    /// a part that is not meant to stand on the ground (a wing, a fin, a pod): the axis that is neither the mount axis nor the fore/aft axis is negated to restore the handedness (up and
    /// down swap, which a plate does not show). False for a part that stands on the ground (wheels, gear, legs): its vertical is never negated; the horizontal axis that is neither the mount
    /// axis nor (when there is a choice) the fore/aft axis is, so a gear mounted under the fuselage mirrors across its axle and keeps forward, and a wheel mounted on the side, whose only
    /// other horizontal axis is the fore/aft one, turns about the vertical (it is the same wheel back to front).
    /// </param>
    /// <param name="nodeDirLocal">The part's own surface-node direction in its own numbers (its mount axis); with it the reflection above is exact for a part mounted at any angle (a fin on the upper hull). Without it, or on a standing tube (which has no fore/aft), the copy is the turn of 180 degrees about the tube's own axis (or the vertical).</param>
    public static Pose MirrorTwin(Pose parent, Pose primary, Vec3 hangarUp, bool keepForward = false, Vec3? nodeDirLocal = null, bool aimOpposite = false, int? negatedAxis = null) =>
        MirrorTwin(parent, primary, hangarUp, out _, keepForward, nodeDirLocal, aimOpposite, negatedAxis);

    /// <summary>
    /// <see cref="MirrorTwin(Pose, Pose, Vec3, bool, Vec3?, bool, int?)"/> that also says the part's own axis (0 to 2) the twin's geometry must be drawn negated along to be the exact reflection of the
    /// primary's (plan 638, <paramref name="flippedAxis"/>), or -1 when the twin is a half turn about an axis (no reflection of the geometry exists then: the part had no mount direction to reflect).
    /// </summary>
    public static Pose MirrorTwin(Pose parent, Pose primary, Vec3 hangarUp, out int flippedAxis, bool keepForward = false, Vec3? nodeDirLocal = null, bool aimOpposite = false, int? negatedAxis = null)
    {
        flippedAxis = -1;
        var up = hangarUp.SqrMagnitude < 1e-16 ? Vec3.UnitY : hangarUp.Normalized;

        // Plan 558: Mirror is a reflection across one fixed plane through the vessel's axis, never a half turn about it (that is Radial 2x). In the SPH the axis is the parent's own (the
        // nose-tail line) and the plane is the vertical one along it (left/right, like a plane's wings); in the VAB (aimOpposite true) the axis is the hangar's vertical and the plane is the
        // vertical one facing the default view (normal = vertical x Z). A twin's offset along the plane is the primary's, only the component across it flips.
        var cyl = aimOpposite ? up : parent.Rotation.Rotate(Vec3.UnitY);
        if (cyl.SqrMagnitude < 1e-16)
            cyl = Vec3.UnitY;
        cyl = cyl.Normalized;

        // The axis that flips is the tube's own horizontal (left/right) direction —
        // perpendicular to both the cylinder axis and the hangar's vertical — so
        // vertical position is always preserved. Only when the cylinder itself is
        // vertical (a standing tank) does that cross product degenerate; there, every
        // horizontal direction is an equally arbitrary "left/right", so fall back to
        // any axis perpendicular to the cylinder.
        var spread = MirrorPlaneNormal(cyl, up);

        var offset = primary.Position - parent.Position;
        var along = cyl * Vec3.Dot(offset, cyl);
        var girth = offset - along;
        var alongSpread = spread * Vec3.Dot(girth, spread);
        var flippedGirth = -alongSpread + (girth - alongSpread);
        var pos = parent.Position + along + flippedGirth;

        var lying = System.Math.Abs(Vec3.Dot(cyl, up)) < 0.5;
        // Plan 540: the original's twin is the reflection of the primary's frame with one of the part's own axes negated (the same one for every copy of a part, see NegatedAxis).
        if (negatedAxis is { } forced)
            return new Pose(pos, ReflectedRotation(primary.Rotation, spread, cyl, nodeDirLocal ?? default, out flippedAxis, null, forced));
        if ((lying || aimOpposite) && nodeDirLocal is { } nodeDir && nodeDir.SqrMagnitude > 1e-12)
            return new Pose(pos, ReflectedRotation(primary.Rotation, spread, cyl, nodeDir, out flippedAxis, keepForward ? null : up));

        var turnAxis = up;
        if (keepForward && lying)
            turnAxis = cyl;
        var rot = (Quat.FromAxisAngle(turnAxis, System.Math.PI) * primary.Rotation).Normalized;
        return new Pose(pos, rot);
    }

    /// <summary>
    /// The orientation of the mirror image (across the plane with normal <paramref name="planeNormal"/>) of a part posed by <paramref name="rotation"/>, as a pure rotation: each local
    /// axis goes to its reflection, except one that is negated to restore the handedness the reflection flips. The negated axis is the one that is neither the mount axis
    /// (<paramref name="nodeDirLocal"/>'s dominant axis, which must go to the reflected outward direction) nor the fore/aft axis (the other axis whose image lies most along
    /// <paramref name="forward"/>, which must stay); that leaves the up axis of a plate on a lying tube. With <paramref name="standingUp"/> (a part that stands on the ground) the vertical axis is never
    /// the negated one. Plan 353.
    /// </summary>
    public static Quat ReflectedRotation(Quat rotation, Vec3 planeNormal, Vec3 forward, Vec3 nodeDirLocal, Vec3? standingUp = null, int? negatedAxis = null) =>
        ReflectedRotation(rotation, planeNormal, forward, nodeDirLocal, out _, standingUp, negatedAxis);

    /// <summary>
    /// <see cref="ReflectedRotation(Quat, Vec3, Vec3, Vec3, Vec3?, int?)"/> that also says which of the part's own axes (0 to 2) it negated (<paramref name="negatedLocalAxis"/>). The twin's geometry is the
    /// primary's reflected across the plane exactly when it is drawn with that axis negated before the returned rotation turns it (plan 638): the rotation is <c>S·R·D</c>, with S the reflection across
    /// the plane, R the primary's rotation and D the negation of that one axis.
    /// </summary>
    public static Quat ReflectedRotation(Quat rotation, Vec3 planeNormal, Vec3 forward, Vec3 nodeDirLocal, out int negatedLocalAxis, Vec3? standingUp = null, int? negatedAxis = null)
    {
        if (negatedAxis is { } negatedCode)
        {
            var negatedForced = AxisOf(negatedCode);
            var pinned = IsPinned(negatedCode);
            var fixedAxis = negatedForced;
            var sn = planeNormal.Normalized;
            var cols = new[] { rotation.Rotate(Vec3.UnitX), rotation.Rotate(Vec3.UnitY), rotation.Rotate(Vec3.UnitZ) };
            // Plan 561: the part's own axis is only right while it is not the one lying along the fuselage: a part rolled a quarter turn has its X (or Z) along the fuselage, and negating that axis
            // turns the twin end for end (the owner's landing legs and arm part pointed opposite ways). Then the negated axis is the remaining one that is neither the fore/aft axis nor the mount axis.
            var fwd = forward.SqrMagnitude < 1e-16 ? Vec3.UnitY : forward.Normalized;
            var alongAxis = 0;
            for (var i = 1; i < 3; i++)
            {
                if (System.Math.Abs(Vec3.Dot(cols[i], fwd)) > System.Math.Abs(Vec3.Dot(cols[alongAxis], fwd)))
                    alongAxis = i;
            }
            var alongFuselage = System.Math.Abs(Vec3.Dot(cols[alongAxis], fwd)) > 0.5 ? alongAxis : -1;
            var mountAxis = nodeDirLocal.SqrMagnitude > 1e-12 ? DominantAxis(nodeDirLocal) : -1;
            // Plan 585: a mount direction that is tilted off its dominant axis (the landing leg's (0, 0.57, 0.82)) is reflected exactly only by negating the axis it has no component along
            // (the leg's X, which it is symmetric about). Swapping to another axis when a roll puts that one along the fuselage leaned the twin's strut and foot a different way from the primary's.
            var exactMount = false;
            if (nodeDirLocal.SqrMagnitude > 1e-12)
            {
                var nd = nodeDirLocal.Normalized;
                var comps = new[] { System.Math.Abs(nd.X), System.Math.Abs(nd.Y), System.Math.Abs(nd.Z) };
                var secondary = 0.0;
                for (var i = 0; i < 3; i++)
                {
                    if (i != mountAxis)
                        secondary = System.Math.Max(secondary, comps[i]);
                }
                exactMount = secondary > 0.005 && comps[fixedAxis] < secondary * 0.5;
            }
            if (!pinned && !exactMount && (fixedAxis == alongFuselage || fixedAxis == mountAxis))
            {
                foreach (var cand in new[] { 0, 2, 1 })
                {
                    if (cand != alongFuselage && cand != mountAxis)
                    {
                        fixedAxis = cand;
                        break;
                    }
                }
            }
            for (var i = 0; i < 3; i++)
            {
                var v = i == fixedAxis ? -cols[i] : cols[i];
                cols[i] = v - sn * (2.0 * Vec3.Dot(v, sn));
            }
            negatedLocalAxis = fixedAxis;
            return FromBasis(cols[0], cols[1], cols[2]);
        }
        var s = planeNormal.Normalized;
        var f = forward.Normalized;
        var mount = DominantAxis(nodeDirLocal);
        var images = new[] { rotation.Rotate(Vec3.UnitX), rotation.Rotate(Vec3.UnitY), rotation.Rotate(Vec3.UnitZ) };
        var fore = -1;
        var bestAlong = -1.0;
        for (var i = 0; i < 3; i++)
        {
            if (i == mount)
                continue;
            var along = System.Math.Abs(Vec3.Dot(images[i], f));
            if (along > bestAlong)
            {
                bestAlong = along;
                fore = i;
            }
        }
        var negate = 3 - mount - fore;
        if (standingUp is { } up)
        {
            // A part that stands on the ground keeps its vertical. Of the two axes besides the mount axis, negate the one across the mirror (the larger component along the plane's normal:
            // the axle of a gear under the belly, however its mount is tilted); when neither is (a wheel on the side: the vertical and the fore/aft one), the one that is not the vertical.
            var other = 3 - mount - fore;
            var acrossFore = System.Math.Abs(Vec3.Dot(images[fore], s));
            var acrossOther = System.Math.Abs(Vec3.Dot(images[other], s));
            if (System.Math.Abs(acrossFore - acrossOther) > 0.2 && System.Math.Max(acrossFore, acrossOther) > 0.3)
            {
                negate = acrossOther > acrossFore ? other : fore;
            }
            else
            {
                var verticalFore = System.Math.Abs(Vec3.Dot(images[fore], up.Normalized));
                var verticalOther = System.Math.Abs(Vec3.Dot(images[other], up.Normalized));
                negate = verticalOther > verticalFore ? fore : other;
            }
        }
        var columns = new Vec3[3];
        for (var i = 0; i < 3; i++)
        {
            var v = i == negate ? -images[i] : images[i];
            columns[i] = v - s * (2.0 * Vec3.Dot(v, s));
        }
        negatedLocalAxis = negate;
        return FromBasis(columns[0], columns[1], columns[2]);
    }

    /// <summary>
    /// Plan 560, Mirror 2x in both buildings: the twin sits exactly on the opposite side of the vessel's axis (the half turn's position: the offset along the axis kept, the girth offset negated).
    /// The axis is the hangar's vertical in the VAB (<paramref name="verticalAxis"/>) and the parent's own in the SPH. The orientation is the mirror image of the primary's frame across the plane
    /// through the axis perpendicular to the girth offset (with 540's per-part negated axis, so a gear on the fuselage side stays right side up). On the axis the twin is the primary itself.
    /// </summary>
    public static Pose OppositeTwin(Pose parent, Pose primary, Vec3 hangarUp, bool keepForward = false, Vec3? nodeDirLocal = null, bool verticalAxis = false, int? negatedAxis = null)
    {
        var up = hangarUp.SqrMagnitude < 1e-16 ? Vec3.UnitY : hangarUp.Normalized;
        var cyl = verticalAxis ? up : parent.Rotation.Rotate(Vec3.UnitY);
        if (cyl.SqrMagnitude < 1e-16)
            cyl = Vec3.UnitY;
        cyl = cyl.Normalized;
        var offset = primary.Position - parent.Position;
        var along = cyl * Vec3.Dot(offset, cyl);
        var girth = offset - along;
        if (girth.SqrMagnitude < 1e-12)
            return primary;
        var normal = girth.Normalized;
        var position = parent.Position + along - girth;
        if (negatedAxis is { } forced)
            return new Pose(position, ReflectedRotation(primary.Rotation, normal, cyl, nodeDirLocal ?? default, null, forced));
        if (nodeDirLocal is { } nodeDir && nodeDir.SqrMagnitude > 1e-12)
            return new Pose(position, ReflectedRotation(primary.Rotation, normal, cyl, nodeDir, keepForward ? null : up));
        return new Pose(position, (Quat.FromAxisAngle(cyl, System.Math.PI) * primary.Rotation).Normalized);
    }

    /// <summary>
    /// Plan 390, the VAB's Mirror: the reflection across the plane through the parent's axis perpendicular to the direction from the axis to the aim (the primary's own offset), so the twin sits exactly
    /// opposite the aim, at any angle around the parent: height along the axis kept, the girth offset negated. The orientation is the reflection of the primary's frame across that plane, keeping the
    /// direction along the parent's axis (forward) and the mount axis outward, as <see cref="ReflectedRotation"/>. Null when the aim is on the axis (no direction to mirror across), or
    /// the mount axis is unknown.
    /// </summary>
    public static Pose? AimOppositeTwin(Pose parent, Pose primary, Vec3? nodeDirLocal, int? negatedAxis = null)
    {
        var cyl = parent.Rotation.Rotate(Vec3.UnitY);
        if (cyl.SqrMagnitude < 1e-16)
            return null;
        cyl = cyl.Normalized;
        var offset = primary.Position - parent.Position;
        var girth = offset - cyl * Vec3.Dot(offset, cyl);
        if (girth.SqrMagnitude < 1e-12)
            return null;
        var normal = girth.Normalized;
        var position = parent.Position + cyl * Vec3.Dot(offset, cyl) - girth;
        if (negatedAxis is { } forced)
            return new Pose(position, ReflectedRotation(primary.Rotation, normal, cyl, nodeDirLocal ?? default, null, forced));
        if (nodeDirLocal is { } nodeDir && nodeDir.SqrMagnitude > 1e-12)
            return new Pose(position, ReflectedRotation(primary.Rotation, normal, cyl, nodeDir));
        return new Pose(position, (Quat.FromAxisAngle(cyl, System.Math.PI) * primary.Rotation).Normalized);
    }

    private static int DominantAxis(Vec3 v)
    {
        var x = System.Math.Abs(v.X);
        var y = System.Math.Abs(v.Y);
        var z = System.Math.Abs(v.Z);
        return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
    }

    /// <summary>
    /// The copy of <paramref name="subject"/>, a part mounted on one of a mirror pair, on the other of the pair (plan 353): its reflection across the pair's mid plane (the plane halfway
    /// between <paramref name="fromParent"/> and <paramref name="toParent"/>, across the line joining them), with the orientation of <see cref="ReflectedRotation"/>. The rigid map of
    /// <see cref="MapByParent"/> carries a part by the turn that took one wing to the other, which puts a sensor from the top of one wing under the other. Null when the pair is on top of
    /// each other, or the plane is horizontal (the pair stands one above the other: no fore/aft to keep), where the rigid map is right.
    /// </summary>
    public static Pose? ReflectAcrossPair(Pose fromParent, Pose toParent, Pose subject, Vec3 hangarUp, Vec3 nodeDirLocal, int? negatedAxis = null, bool vesselStandsUp = false) =>
        ReflectAcrossPair(fromParent, toParent, subject, hangarUp, nodeDirLocal, out _, negatedAxis, vesselStandsUp);

    /// <summary><see cref="ReflectAcrossPair(Pose, Pose, Pose, Vec3, Vec3, int?, bool)"/> that also says the part's own axis its geometry is drawn negated along to be the exact reflection (plan 638; see <see cref="ReflectedRotation(Quat, Vec3, Vec3, Vec3, out int, Vec3?, int?)"/>).</summary>
    public static Pose? ReflectAcrossPair(Pose fromParent, Pose toParent, Pose subject, Vec3 hangarUp, Vec3 nodeDirLocal, out int flippedAxis, int? negatedAxis = null, bool vesselStandsUp = false)
    {
        flippedAxis = -1;
        var across = toParent.Position - fromParent.Position;
        if (across.SqrMagnitude < 1e-10 || nodeDirLocal.SqrMagnitude < 1e-12)
            return null;
        var normal = across.Normalized;
        var up = hangarUp.SqrMagnitude < 1e-16 ? Vec3.UnitY : hangarUp.Normalized;
        var forward = Vec3.Cross(normal, up);
        if (forward.SqrMagnitude < 1e-6)
            return null;
        // Plan 595: in the VAB the vessel stands up, so "along the vessel" is the vertical, not the horizontal line across the pair; with the horizontal one a booster on a radial
        // decoupler had its own vertical swapped for its fore/aft axis (the twin nozzle-up).
        if (vesselStandsUp && System.Math.Abs(Vec3.Dot(normal, up)) < 0.5)
            forward = up;
        var mid = (fromParent.Position + toParent.Position) * 0.5;
        var position = subject.Position - normal * (2.0 * Vec3.Dot(subject.Position - mid, normal));
        return new Pose(position, ReflectedRotation(subject.Rotation, normal, forward.Normalized, nodeDirLocal, out flippedAxis, null, negatedAxis));
    }

    /// <summary>
    /// Body-space frame at the parent: +Y along the mesh stack (cylinder),
    /// +X toward the primary in the girth plane.
    /// </summary>
    public static Pose CylinderFrame(Pose parentBody, Vec3 primaryBodyPosition)
    {
        var y = parentBody.Rotation.Rotate(Vec3.UnitY);
        if (y.SqrMagnitude < 1e-16)
            y = Vec3.UnitY;
        y = y.Normalized;

        var offset = primaryBodyPosition - parentBody.Position;
        var x = offset - y * Vec3.Dot(offset, y);
        if (x.SqrMagnitude < 1e-16)
        {
            x = Vec3.Cross(y, Vec3.UnitZ);
            if (x.SqrMagnitude < 1e-16)
                x = Vec3.Cross(y, Vec3.UnitX);
        }

        x = x.Normalized;
        var z = Vec3.Cross(x, y).Normalized;
        y = Vec3.Cross(z, x).Normalized;
        return new Pose(parentBody.Position, FromBasis(x, y, z));
    }

    /// <summary>
    /// Quantize <paramref name="hit"/>'s azimuth around <paramref name="cylinder"/>
    /// through <paramref name="origin"/> onto <paramref name="divisions"/> even
    /// meridians (8 → 45°). Height along the cylinder and radial distance are
    /// unchanged. Zero meridian is <paramref name="reference"/> projected into
    /// the girth plane (the parent's right axis in the hangar). On-axis hits
    /// (no girth) are returned unchanged.
    /// </summary>
    public static (Vec3 Position, Vec3 Radial) SnapAroundCylinder(
        Vec3 hit,
        Vec3 origin,
        Vec3 cylinder,
        Vec3 reference,
        int divisions = 8)
    {
        if (divisions < 1)
            divisions = 1;

        var axis = cylinder.SqrMagnitude < 1e-16 ? Vec3.UnitY : cylinder.Normalized;
        var offset = hit - origin;
        var along = axis * Vec3.Dot(offset, axis);
        var girth = offset - along;
        if (girth.SqrMagnitude < 1e-16)
            return (hit, girth);

        var xref = reference - axis * Vec3.Dot(reference, axis);
        if (xref.SqrMagnitude < 1e-16)
        {
            xref = Vec3.Cross(axis, Vec3.UnitZ);
            if (xref.SqrMagnitude < 1e-16)
                xref = Vec3.Cross(axis, Vec3.UnitX);
        }

        xref = xref.Normalized;
        var yref = Vec3.Cross(axis, xref).Normalized;
        var radial0 = girth.Normalized;
        var angle = System.Math.Atan2(Vec3.Dot(radial0, yref), Vec3.Dot(radial0, xref));
        var step = 2.0 * System.Math.PI / divisions;
        var snappedAngle = System.Math.Round(angle / step, System.MidpointRounding.AwayFromZero) * step;
        var radius = girth.Magnitude;
        var newGirth = (xref * System.Math.Cos(snappedAngle) + yref * System.Math.Sin(snappedAngle)) * radius;
        return (origin + along + newGirth, newGirth.Normalized);
    }

    public static Pose RotateAboutAssemblyY(Pose pose, double angleRadians)
    {
        var r = Quat.FromAxisAngle(Vec3.UnitY, angleRadians);
        return new Pose(r.Rotate(pose.Position), (r * pose.Rotation).Normalized);
    }

    private static Pose OrbitPose(Pose pose, Vec3 axis, double angleRadians)
    {
        var r = Quat.FromAxisAngle(axis, angleRadians);
        return new Pose(r.Rotate(pose.Position), (r * pose.Rotation).Normalized);
    }

    /// <summary>
    /// Rigid map sending <paramref name="from"/> onto <paramref name="to"/>, applied to
    /// <paramref name="subject"/> — used to copy a child from one grouped parent onto a sibling.
    /// </summary>
    public static Pose MapByParent(Pose fromParent, Pose toParent, Pose subject) =>
        toParent.Compose(fromParent.Inverse).Compose(subject);

    /// <summary>Quaternion whose columns are the images of +X, +Y, +Z.</summary>
    public static Quat FromBasis(Vec3 x, Vec3 y, Vec3 z)
    {
        var trace = x.X + y.Y + z.Z;
        if (trace > 0)
        {
            var s = System.Math.Sqrt(trace + 1.0) * 2.0;
            return new Quat((y.Z - z.Y) / s, (z.X - x.Z) / s, (x.Y - y.X) / s, 0.25 * s).Normalized;
        }

        if (x.X > y.Y && x.X > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + x.X - y.Y - z.Z) * 2.0;
            return new Quat(0.25 * s, (x.Y + y.X) / s, (z.X + x.Z) / s, (y.Z - z.Y) / s).Normalized;
        }

        if (y.Y > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + y.Y - x.X - z.Z) * 2.0;
            return new Quat((x.Y + y.X) / s, 0.25 * s, (y.Z + z.Y) / s, (z.X - x.Z) / s).Normalized;
        }

        var sZ = System.Math.Sqrt(1.0 + z.Z - x.X - y.Y) * 2.0;
        return new Quat((z.X + x.Z) / sZ, (y.Z + z.Y) / sZ, 0.25 * sZ, (x.Y - y.X) / sZ).Normalized;
    }
}
