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

            var p = primary.Position;
            var q = primary.Rotation;
            var flipped = new Pose(
                new Vec3(-p.X, p.Y, p.Z),
                new Quat(q.X, -q.Y, -q.Z, q.W).Normalized);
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
        int radialCount = 2)
    {
        var pivotBody = CraftAssembly.AssemblyToBodyPose(pivot);
        var primaryBody = CraftAssembly.AssemblyToBodyPose(primary);
        if (method == EditorSymmetryMethod.Radial)
        {
            var copyBody = RadialOpposite(pivotBody, primaryBody);
            return new[] { primary, CraftAssembly.BodyToAssemblyPose(copyBody) };
        }

        var frame = CylinderFrame(pivotBody, primaryBody.Position);
        var local = frame.Inverse.Compose(primaryBody);
        var localImages = Images(local, method, radialCount);
        var assembly = new Pose[localImages.Count];
        for (var i = 0; i < localImages.Count; i++)
        {
            var body = frame.Compose(localImages[i]);
            assembly[i] = CraftAssembly.BodyToAssemblyPose(body);
        }

        return assembly;
    }

    /// <summary>
    /// Radial 2× twin in body space: same height along the stack, flipped
    /// toward world ±X when the tank stands along Y, toward world ±Y (up/down)
    /// when it is lying down.
    /// </summary>
    public static Pose RadialOpposite(Pose parentBody, Pose primaryBody)
    {
        var cyl = parentBody.Rotation.Rotate(Vec3.UnitY);
        if (cyl.SqrMagnitude < 1e-16)
            cyl = Vec3.UnitY;
        cyl = cyl.Normalized;

        var spread = System.Math.Abs(Vec3.Dot(cyl, Vec3.UnitY)) > 0.7
            ? Vec3.UnitX
            : Vec3.UnitY;
        spread = spread - cyl * Vec3.Dot(spread, cyl);
        if (spread.SqrMagnitude < 1e-16)
        {
            spread = Vec3.Cross(cyl, Vec3.UnitZ);
            if (spread.SqrMagnitude < 1e-16)
                spread = Vec3.Cross(cyl, Vec3.UnitX);
        }

        spread = spread.Normalized;

        var offset = primaryBody.Position - parentBody.Position;
        var along = cyl * Vec3.Dot(offset, cyl);
        var girth = offset - along;
        var alongSpread = spread * Vec3.Dot(girth, spread);
        var flippedGirth = -alongSpread + (girth - alongSpread);
        var pos = parentBody.Position + along + flippedGirth;

        var yaw = 0.0;
        if (girth.SqrMagnitude > 1e-16 && flippedGirth.SqrMagnitude > 1e-16)
            yaw = SignedAngle(girth, flippedGirth, cyl);
        var rot = (Quat.FromAxisAngle(cyl, yaw) * primaryBody.Rotation).Normalized;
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

    private static double SignedAngle(Vec3 from, Vec3 to, Vec3 axis)
    {
        var a = axis.Normalized;
        var f = from - a * Vec3.Dot(from, a);
        var t = to - a * Vec3.Dot(to, a);
        if (f.SqrMagnitude < 1e-16 || t.SqrMagnitude < 1e-16)
            return 0;
        f = f.Normalized;
        t = t.Normalized;
        var sin = Vec3.Dot(a, Vec3.Cross(f, t));
        var cos = Vec3.Dot(f, t);
        return System.Math.Atan2(sin, cos);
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
    private static Quat FromBasis(Vec3 x, Vec3 y, Vec3 z)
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
