// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// The mass properties of the link below one servo about its joint pivot (plan 447, robotics step 5), in the assembly frame: the mass, the centre of mass and the second moment of the mass points about the pivot,
/// <c>S = sum m y y^T</c> with <c>y = r - pivot</c>. Every figure the joint equation needs follows from these in O(1): the inertia about the axis, the angular momentum of the link's motion, the load a force field puts on the
/// joint and the reaction the joint carries. The parts are point masses at their <see cref="CraftAssemblyPart.MassPoint"/>, the convention of the vessel's own inertia (<c>Physics/MomentOfInertia</c>, plan 020: no part's own
/// spin inertia), so a swinging link and the base it hangs from are judged by one rule.
/// </summary>
public readonly struct LinkMass
{
    /// <summary>The link's mass, kilograms.</summary>
    public double Mass { get; }

    /// <summary>The link's centre of mass in the assembly frame.</summary>
    public Vec3 Com { get; }

    /// <summary>The pivot the moments are about, in the assembly frame.</summary>
    public Vec3 Pivot { get; }

    // S = sum m y y^T (symmetric).
    private readonly double _xx, _yy, _zz, _xy, _xz, _yz;

    private LinkMass(double mass, Vec3 com, Vec3 pivot, double xx, double yy, double zz, double xy, double xz, double yz)
    {
        Mass = mass;
        Com = com;
        Pivot = pivot;
        _xx = xx;
        _yy = yy;
        _zz = zz;
        _xy = xy;
        _xz = xz;
        _yz = yz;
    }

    /// <summary>The link of the parts at <paramref name="moving"/> (indices into <paramref name="parts"/>) about <paramref name="pivot"/>. A part with no mass counts for nothing.</summary>
    public static LinkMass Of(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<int> moving, Vec3 pivot)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(moving);
        double mass = 0, xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
        var weighted = Vec3.Zero;
        foreach (var i in moving)
        {
            var p = parts[i];
            if (p.MassKg is not double m || m <= 0)
                continue;
            var point = p.MassPoint;
            var y = point - pivot;
            mass += m;
            weighted += point * m;
            xx += m * y.X * y.X;
            yy += m * y.Y * y.Y;
            zz += m * y.Z * y.Z;
            xy += m * y.X * y.Y;
            xz += m * y.X * y.Z;
            yz += m * y.Y * y.Z;
        }
        var com = mass > 0 ? weighted / mass : pivot;
        return new LinkMass(mass, com, pivot, xx, yy, zz, xy, xz, yz);
    }

    /// <summary>The link of a hand-given set of point masses (a test's independent construction).</summary>
    public static LinkMass Of(IEnumerable<(double Mass, Vec3 Point)> points, Vec3 pivot)
    {
        var list = points.Select(p => new CraftAssemblyPart("p", "p", new Pose(p.Point, Quat.Identity), p.Mass)).ToList();
        return Of(list, Enumerable.Range(0, list.Count).ToList(), pivot);
    }

    /// <summary>S a: the second moment applied to a vector.</summary>
    public Vec3 SecondMoment(Vec3 a) => new(
        _xx * a.X + _xy * a.Y + _xz * a.Z,
        _xy * a.X + _yy * a.Y + _yz * a.Z,
        _xz * a.X + _yz * a.Y + _zz * a.Z);

    /// <summary>The trace of S: the sum of mass times squared distance from the pivot.</summary>
    public double Trace => _xx + _yy + _zz;

    /// <summary>The inertia tensor about the pivot applied to a vector: <c>T a = tr(S) a - S a</c>.</summary>
    public Vec3 InertiaTimes(Vec3 a) => Trace * a - SecondMoment(a);

    /// <summary>The link's inertia about the unit <paramref name="axis"/> through the pivot (kg m^2): <c>sum m |a x y|^2</c>. For a sliding joint the link's mass is the inertia of the coordinate, see <see cref="CoordinateInertia"/>.</summary>
    public double AxisInertia(Vec3 axis) => Trace - Vec3.Dot(axis, SecondMoment(axis));

    /// <summary>The inertia of the joint coordinate: the inertia about the axis for a turning joint, the mass for a sliding one.</summary>
    public double CoordinateInertia(Vec3 axis, bool linear) => linear ? Mass : AxisInertia(axis);

    /// <summary>
    /// The angular momentum of the link's motion about the vessel's centre of mass <paramref name="vesselCom"/> per unit rate of the coordinate, in the assembly frame (an axial vector):
    /// <c>sum m (r - C) x (a x (r - p))</c> for a turn, <c>M (c - C) x a</c> for a slide. The link's motion relative to the base then carries <c>B * rate</c>.
    /// </summary>
    public Vec3 MomentumBasis(Vec3 axis, Vec3 vesselCom, bool linear)
    {
        if (Mass <= 0)
            return Vec3.Zero;
        var d = Com - Pivot;
        if (linear)
            return Vec3.Cross(Com - vesselCom, axis) * Mass;
        var pc = Pivot - vesselCom;
        // x x (a x y) = a (x.y) - y (x.a), x = y + (p - C).
        return axis * (Trace + Mass * Vec3.Dot(pc, d)) - SecondMoment(axis) - d * (Mass * Vec3.Dot(pc, axis));
    }

    /// <summary>
    /// The force the joint carries (newtons): the link's mass times the specific force <paramref name="specificForce"/> the vessel feels (thrust and drag over mass, the ground's push when it stands) plus the link's own
    /// acceleration about the joint: <c>M (f + q'' a x d + q'^2 a x (a x d))</c> for a turn, <c>M (f + q'' a)</c> for a slide (rate and acceleration in rad or metres).
    /// </summary>
    public Vec3 ReactionForce(Vec3 axis, bool linear, Vec3 specificForce, double rate, double acceleration)
    {
        if (Mass <= 0)
            return Vec3.Zero;
        if (linear)
            return (specificForce + axis * acceleration) * Mass;
        var d = Com - Pivot;
        var tangential = Vec3.Cross(axis, d) * acceleration;
        var centripetal = Vec3.Cross(axis, Vec3.Cross(axis, d)) * (rate * rate);
        return (specificForce + tangential + centripetal) * Mass;
    }

    /// <summary>
    /// The torque the joint carries about its pivot (newton metres, a vector in the assembly frame): <c>M d x f + q'' T a + q'^2 (S a) x a</c> for a turn (the load's moment, the link's angular acceleration and the
    /// centrifugal moment of its deviation from the axis), <c>M d x (f + q'' a)</c> for a slide.
    /// </summary>
    public Vec3 ReactionTorque(Vec3 axis, bool linear, Vec3 specificForce, double rate, double acceleration)
    {
        if (Mass <= 0)
            return Vec3.Zero;
        var d = Com - Pivot;
        if (linear)
            return Vec3.Cross(d, specificForce + axis * acceleration) * Mass;
        return Vec3.Cross(d, specificForce) * Mass + InertiaTimes(axis) * acceleration + Vec3.Cross(SecondMoment(axis), axis) * (rate * rate);
    }

    /// <summary>
    /// The load along the joint coordinate the vessel's acceleration field puts on the link (N m or N), signed with the coordinate: what the motor must hold. Seen from the vessel, the link feels the force
    /// <c>-M f</c> at its centre of mass, so the load is <c>-M a . (d x f)</c> for a turn and <c>-M a . f</c> for a slide.
    /// </summary>
    public double CoordinateLoad(Vec3 axis, bool linear, Vec3 specificForce)
    {
        if (Mass <= 0)
            return 0.0;
        if (linear)
            return -Mass * Vec3.Dot(axis, specificForce);
        return -Mass * Vec3.Dot(axis, Vec3.Cross(Com - Pivot, specificForce));
    }
}
