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

        if (method == EditorSymmetryMethod.Mirror)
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

        if (method == EditorSymmetryMethod.Radial)
        {
            if (count != 2)
                throw new ArgumentOutOfRangeException(
                    nameof(count),
                    count,
                    "Radial only supports count 2 (plus 1 = off).");

            // Position flips to the opposite side; orientation stays identical
            // to the primary — see RadialOpposite's doc comment for why.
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
        bool keepForward = false)
    {
        if (method == EditorSymmetryMethod.Radial)
        {
            // Radial works directly in the frame it is handed — no body conversion.
            // RadialOpposite needs the hangar's own vertical to know which way is
            // "sideways" and which way must stay level, and that is a property of
            // the frame the caller is working in, not of the vessel-body basis.
            return new[] { primary, RadialOpposite(pivot, primary, hangarUp ?? Vec3.UnitY, keepForward) };
        }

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
        var localImages = Images(local, method, radialCount);
        var assembly = new Pose[localImages.Count];
        for (var i = 0; i < localImages.Count; i++)
            assembly[i] = frame.Compose(localImages[i]);

        return assembly;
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
    /// Plan 327: the copy keeps the fore/aft direction (the way a mirrored wing or fin on a lying fuselage is swept) and turns about the tube's own axis instead of the
    /// hangar's vertical: the outward normal still flips to the other side, the part's fore/aft stays, and only up and down swap (a wing or fin is the same upside down).
    /// Used for every part but wheels and legs, which must keep standing on the ground. It needs a tube that lies (its axis not vertical); a standing tank has no forward, and the
    /// turn about the vertical is kept there.
    /// </param>
    public static Pose RadialOpposite(Pose parent, Pose primary, Vec3 hangarUp, bool keepForward = false)
    {
        var up = hangarUp.SqrMagnitude < 1e-16 ? Vec3.UnitY : hangarUp.Normalized;

        var cyl = parent.Rotation.Rotate(Vec3.UnitY);
        if (cyl.SqrMagnitude < 1e-16)
            cyl = Vec3.UnitY;
        cyl = cyl.Normalized;

        // The axis that flips is the tube's own horizontal (left/right) direction —
        // perpendicular to both the cylinder axis and the hangar's vertical — so
        // vertical position is always preserved. Only when the cylinder itself is
        // vertical (a standing tank) does that cross product degenerate; there, every
        // horizontal direction is an equally arbitrary "left/right", so fall back to
        // any axis perpendicular to the cylinder.
        var spread = Vec3.Cross(cyl, up);
        if (spread.SqrMagnitude < 1e-16)
        {
            spread = Vec3.Cross(cyl, Vec3.UnitZ);
            if (spread.SqrMagnitude < 1e-16)
                spread = Vec3.Cross(cyl, Vec3.UnitX);
        }

        spread = spread.Normalized;

        var offset = primary.Position - parent.Position;
        var along = cyl * Vec3.Dot(offset, cyl);
        var girth = offset - along;
        var alongSpread = spread * Vec3.Dot(girth, spread);
        var flippedGirth = -alongSpread + (girth - alongSpread);
        var pos = parent.Position + along + flippedGirth;

        var turnAxis = up;
        if (keepForward && System.Math.Abs(Vec3.Dot(cyl, up)) < 0.5)
            turnAxis = cyl;
        var rot = (Quat.FromAxisAngle(turnAxis, System.Math.PI) * primary.Rotation).Normalized;
        return new Pose(pos, rot);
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
    internal static Quat FromBasis(Vec3 x, Vec3 y, Vec3 z)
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
