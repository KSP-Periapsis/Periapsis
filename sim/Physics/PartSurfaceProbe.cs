// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 1492: a craft near the person as a stand-on surface. <see cref="Boxes"/> are the craft's part boxes in its own frame (centre relative to its position, no attitude applied);
/// <see cref="Position"/> and <see cref="Attitude"/> place it in the body-fixed frame and <see cref="Velocity"/> is its velocity in that frame (zero for a craft held on the ground).
/// </summary>
public readonly record struct StandPlatform(int Index, IReadOnlyList<PartBox> Boxes, Vec3 Position, Quat Attitude, Vec3 Velocity);

/// <summary>
/// Plan 1492: a ground probe that adds the part boxes of nearby craft to what another probe (the terrain, the site's paving) finds, so a person stands and walks on a roof, a tank top or a wing
/// as on the ground, and a surface that is steeper than the slope limit gives a normal that makes <see cref="EvaMotion.StepGround"/> slide them off. Pure; body-fixed frame like every probe.
/// <para>
/// A box face counts only when it is no higher than <c>stepUp</c> above the person's feet (the centre less <c>radius</c>): the ray starts well above the person, and without the limit a person
/// walking under a wing or beside a tall part would be snapped on top of it. The nearest hit along the ray, box or inner probe, is the ground.
/// </para>
/// </summary>
public sealed class PartSurfaceProbe : IGroundProbe
{
    private readonly IGroundProbe _inner;
    private readonly IReadOnlyList<StandPlatform> _platforms;
    private readonly Vec3 _centre;
    private readonly double _radius;
    private readonly double _stepUp;

    /// <summary>Highest edge a person walks up onto from the ground or from another part, m. [H]</summary>
    public const double StepUpMetres = 0.4;

    /// <summary>A person's centre this close (beyond their radius) to a part box counts as touching it (the climb-out jump), m. [H]</summary>
    public const double TouchMarginMetres = 0.15;

    /// <summary>Index of the craft whose box the last successful cast landed on, or -1 when it landed on the inner probe's ground (or failed).</summary>
    public int PlatformIndex { get; private set; } = -1;

    /// <summary>Body-fixed velocity of that craft (zero when <see cref="PlatformIndex"/> is -1).</summary>
    public Vec3 PlatformVelocity { get; private set; }

    /// <param name="inner">The ground without craft.</param>
    /// <param name="platforms">The craft near the person.</param>
    /// <param name="centre">The person's centre, body-fixed.</param>
    /// <param name="radius">The person's radius.</param>
    /// <param name="stepUp">The highest face above their feet that counts as ground.</param>
    public PartSurfaceProbe(IGroundProbe inner, IReadOnlyList<StandPlatform> platforms, Vec3 centre, double radius, double stepUp = StepUpMetres)
    {
        _inner = inner;
        _platforms = platforms;
        _centre = centre;
        _radius = radius;
        _stepUp = stepUp;
    }

    /// <inheritdoc />
    public bool TryCast(Vec3 origin, Vec3 unitDirection, double maxLength, out GroundHit hit)
    {
        PlatformIndex = -1;
        PlatformVelocity = Vec3.Zero;
        var found = _inner.TryCast(origin, unitDirection, maxLength, out hit);
        var best = found ? hit.Distance : maxLength;
        var up = unitDirection * -1.0;
        var maxHeight = _stepUp - _radius; // of the face above the person's centre
        foreach (var platform in _platforms)
        {
            var back = platform.Attitude.Conjugate;
            var o = back.Rotate(origin - platform.Position);
            var d = back.Rotate(unitDirection);
            foreach (var pb in platform.Boxes)
            {
                if (!TryRay(pb.Box, o, d, best, out var t, out var normalLocal))
                    continue;
                var point = origin + unitDirection * t;
                if (Vec3.Dot(point - _centre, up) > maxHeight)
                    continue;
                best = t;
                found = true;
                hit = new GroundHit(point, platform.Attitude.Rotate(normalLocal), t);
                PlatformIndex = platform.Index;
                PlatformVelocity = platform.Velocity;
            }
        }
        // Not standing on a face: resting on an edge or a corner (a gap between two parts narrower than they are, the end of a roof) is standing too.
        if (_platforms.Count > 0 && !(found && Vec3.Dot(_centre - hit.Point, hit.Normal.Normalized) <= _radius + SupportMarginMetres)
            && TryEdgeSupport(up, origin, out var support, out var supportPlatform))
        {
            hit = support;
            PlatformIndex = supportPlatform.Index;
            PlatformVelocity = supportPlatform.Velocity;
            found = true;
        }
        return found;
    }

    /// <summary>How far off a part the person's surface may be and still rest on it, m. [H]</summary>
    public const double SupportMarginMetres = 0.03;

    /// <summary>The steepest contact, from up, an edge or corner holds a person up on (a face's own slope is the slope limit's). [H]</summary>
    public const double EdgeSupportMaxDegrees = 60.0;

    /// <summary>
    /// The part box the person's sphere touches (within <see cref="SupportMarginMetres"/>) whose contact direction leans furthest toward up, if within <see cref="EdgeSupportMaxDegrees"/> of up.
    /// The hit is flat (normal up) under the person: they stand level on the edge and a walk step carries them off it or along it, where the true edge normal would slide them into the gap.
    /// </summary>
    private bool TryEdgeSupport(Vec3 up, Vec3 origin, out GroundHit hit, out StandPlatform platform)
    {
        hit = default;
        platform = default;
        var reach = _radius + SupportMarginMetres;
        var bestUp = System.Math.Cos(EdgeSupportMaxDegrees * System.Math.PI / 180);
        var found = false;
        foreach (var candidate in _platforms)
        {
            var attitude = candidate.Attitude;
            var p = attitude.Conjugate.Rotate(_centre - candidate.Position);
            foreach (var pb in candidate.Boxes)
            {
                var box = pb.Box;
                var d = p - box.Centre;
                var cx = System.Math.Clamp(Vec3.Dot(d, box.AxisX), -box.HalfExtents.X, box.HalfExtents.X);
                var cy = System.Math.Clamp(Vec3.Dot(d, box.AxisY), -box.HalfExtents.Y, box.HalfExtents.Y);
                var cz = System.Math.Clamp(Vec3.Dot(d, box.AxisZ), -box.HalfExtents.Z, box.HalfExtents.Z);
                var closest = box.Centre + box.AxisX * cx + box.AxisY * cy + box.AxisZ * cz;
                var gap = p - closest;
                var distance = gap.Magnitude;
                if (distance < 1e-9 || distance > reach)
                    continue;
                var lean = Vec3.Dot(attitude.Rotate(gap / distance), up);
                if (lean < bestUp)
                    continue;
                bestUp = lean;
                platform = candidate;
                var point = _centre - up * _radius;
                hit = new GroundHit(point, up, Vec3.Dot(origin - point, up));
                found = true;
            }
        }
        return found;
    }

    /// <summary>True when the person's centre is within their radius plus <see cref="TouchMarginMetres"/> of a part box: pressed against a part, in a gap between two.</summary>
    public bool IsTouchingPart()
    {
        var reach = _radius + TouchMarginMetres;
        foreach (var platform in _platforms)
        {
            var p = platform.Attitude.Conjugate.Rotate(_centre - platform.Position);
            foreach (var pb in platform.Boxes)
            {
                var box = pb.Box;
                var d = p - box.Centre;
                var gx = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, box.AxisX)) - box.HalfExtents.X);
                var gy = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, box.AxisY)) - box.HalfExtents.Y);
                var gz = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, box.AxisZ)) - box.HalfExtents.Z);
                if (gx * gx + gy * gy + gz * gz < reach * reach)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Slab test of the ray (origin <paramref name="o"/>, unit direction <paramref name="d"/>) against one box, entering from outside, nearer than <paramref name="limit"/>.
    /// A ray that starts inside the box finds nothing (the collision pass pushes a person out of a box; this is not the way out).
    /// </summary>
    private static bool TryRay(in OrientedBox box, Vec3 o, Vec3 d, double limit, out double t, out Vec3 normal)
    {
        t = 0;
        normal = Vec3.Zero;
        var rel = o - box.Centre;
        var tEnter = double.NegativeInfinity;
        var tExit = double.PositiveInfinity;
        var enterAxis = -1;
        var enterSign = 1.0;
        for (var i = 0; i < 3; i++)
        {
            var axis = i == 0 ? box.AxisX : i == 1 ? box.AxisY : box.AxisZ;
            var half = i == 0 ? box.HalfExtents.X : i == 1 ? box.HalfExtents.Y : box.HalfExtents.Z;
            var po = Vec3.Dot(rel, axis);
            var pd = Vec3.Dot(d, axis);
            if (System.Math.Abs(pd) < 1e-12)
            {
                if (System.Math.Abs(po) > half)
                    return false;
                continue;
            }
            var t1 = (-half - po) / pd;
            var t2 = (half - po) / pd;
            var sign = -1.0; // the face met first is the one on the near side: -axis when entering the min side
            if (t1 > t2)
            {
                (t1, t2) = (t2, t1);
                sign = 1.0;
            }
            if (t1 > tEnter)
            {
                tEnter = t1;
                enterAxis = i;
                enterSign = sign;
            }
            if (t2 < tExit)
                tExit = t2;
            if (tEnter > tExit)
                return false;
        }
        if (enterAxis < 0 || tEnter < 0 || tEnter > limit)
            return false;
        t = tEnter;
        var n = enterAxis == 0 ? box.AxisX : enterAxis == 1 ? box.AxisY : box.AxisZ;
        normal = n * enterSign;
        return true;
    }
}
