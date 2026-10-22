// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Stock <c>VesselRanges</c> orbit-row distances (docs/09 §1.4.7) and a bounding-sphere
/// collision used while more than one vessel is unpacked. Not part colliders.
/// </summary>
public static class VesselActivationRanges
{
    /// <summary>Orbit <c>unpack</c>: load a nearby vessel off rails.</summary>
    public const double OrbitUnpackMetres = 200.0;

    /// <summary>Orbit <c>pack</c>: return it to rails. Hysteresis above unpack.</summary>
    public const double OrbitPackMetres = 350.0;

    /// <summary>
    /// Flying row (docs/09 §1.4.7), a vessel inside the atmosphere: unpack at 2 km. Plan 522: with only the 200 m orbit rows a stage
    /// that drifted 350 m from the capsule was packed onto rails, where nothing slows it, and it flew on while the capsule braked.
    /// </summary>
    public const double FlyingUnpackMetres = 2000.0;

    /// <summary>Flying row pack distance: 25 km (docs/09 §1.4.7).</summary>
    public const double FlyingPackMetres = 25000.0;

    /// <summary>Soft bounce — docking should not look like billiards.</summary>
    public const double Restitution = 0.15;

    public static double CollisionRadius(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (parts is null || parts.Count == 0)
            return 1.5;

        var com = CraftAssembly.ComputeCom(parts);
        var max = 0.0;
        foreach (var p in parts)
        {
            var d = (p.LocalPose.Position - com).Magnitude + (p.AftExtentBelowOrigin ?? 0.0);
            if (d > max)
                max = d;
        }

        return max < 1.0 ? 1.0 : max;
    }

    /// <summary>
    /// Separate two overlapping bounding spheres and bounce the closing speed.
    /// </summary>
    public static void ResolveSphereCollision(
        ref PhysicsState a,
        ref PhysicsState b,
        double radiusA,
        double radiusB)
    {
        if (!TryComputeSphereCollision(a, b, radiusA, radiusB,
                out var positionA, out var velocityA, out var positionB, out var velocityB))
            return;

        a = a with { Position = a.Position + positionA, Velocity = a.Velocity + velocityA };
        b = b with { Position = b.Position + positionB, Velocity = b.Velocity + velocityB };
    }

    /// <summary>
    /// The non-mutating form of <see cref="ResolveSphereCollision"/>: returns the position and
    /// velocity change each body would receive, and touches neither state. A caller resolving one
    /// body against many (the primary against every nearby piece) computes every pair against the
    /// same snapshot and applies the summed changes once, so the result does not depend on the order
    /// of the pieces (plan 090).
    /// </summary>
    /// <returns><c>false</c> (all four changes zero) when the spheres do not overlap.</returns>
    public static bool TryComputeSphereCollision(
        in PhysicsState a,
        in PhysicsState b,
        double radiusA,
        double radiusB,
        out Vec3 positionChangeA,
        out Vec3 velocityChangeA,
        out Vec3 positionChangeB,
        out Vec3 velocityChangeB)
    {
        positionChangeA = velocityChangeA = positionChangeB = velocityChangeB = Vec3.Zero;

        var delta = b.Position - a.Position;
        var dist = delta.Magnitude;
        var minDist = radiusA + radiusB;
        if (dist >= minDist)
            return false;

        var n = dist > 1e-9 ? delta / dist : Vec3.UnitX;
        var overlap = minDist - dist;
        var massA = a.Mass > 0 ? a.Mass : 1.0;
        var massB = b.Mass > 0 ? b.Mass : 1.0;
        var invMassSum = 1.0 / massA + 1.0 / massB;

        positionChangeA = -n * (overlap * (1.0 / massA) / invMassSum);
        positionChangeB = n * (overlap * (1.0 / massB) / invMassSum);

        var closing = Vec3.Dot(b.Velocity - a.Velocity, n);
        if (closing >= 0)
            return true;

        var impulse = -(1.0 + Restitution) * closing / invMassSum;
        velocityChangeA = -n * (impulse / massA);
        velocityChangeB = n * (impulse / massB);
        return true;
    }
}
