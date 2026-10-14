// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Vessel against vessel by their parts' boxes (plan 114), replacing the bounding-sphere push of
/// <see cref="VesselActivationRanges.TryComputeSphereCollision"/> where both vessels have part boxes. Linear only.
/// </summary>
public static class VesselPartCollision
{
    /// <summary>
    /// Same contract as <see cref="VesselActivationRanges.TryComputeSphereCollision"/>: the position and velocity
    /// change each body would receive, touching neither state; <c>false</c> (all four zero) when nothing touches.
    /// </summary>
    /// <param name="a">State of vessel A (position is its centre of mass).</param>
    /// <param name="b">State of vessel B.</param>
    /// <param name="boxesA">A's part boxes, centre relative to A's CoM, in the world-aligned frame.</param>
    /// <param name="boxesB">B's part boxes, likewise.</param>
    /// <param name="radiusA">A's bounding-sphere radius (the broad phase).</param>
    /// <param name="radiusB">B's bounding-sphere radius.</param>
    /// <param name="skipA">Part instance ids of A whose boxes do not collide (docking ports and their parents).</param>
    /// <param name="skipB">Part instance ids of B whose boxes do not collide.</param>
    public static bool TryCompute(
        in PhysicsState a,
        in PhysicsState b,
        IReadOnlyList<PartBox> boxesA,
        IReadOnlyList<PartBox> boxesB,
        double radiusA,
        double radiusB,
        ISet<string>? skipA,
        ISet<string>? skipB,
        out Vec3 positionChangeA,
        out Vec3 velocityChangeA,
        out Vec3 positionChangeB,
        out Vec3 velocityChangeB)
    {
        positionChangeA = velocityChangeA = positionChangeB = velocityChangeB = Vec3.Zero;

        if (DeepestContact(a, b, boxesA, boxesB, radiusA, radiusB, skipA, skipB) is not { } contact)
            return false;
        var bestDepth = contact.Depth;
        var bestNormal = contact.Normal;

        var massA = a.Mass > 0 ? a.Mass : 1.0;
        var massB = b.Mass > 0 ? b.Mass : 1.0;
        var invMassSum = 1.0 / massA + 1.0 / massB;

        positionChangeA = -bestNormal * (bestDepth * (1.0 / massA) / invMassSum);
        positionChangeB = bestNormal * (bestDepth * (1.0 / massB) / invMassSum);

        var closing = Vec3.Dot(b.Velocity - a.Velocity, bestNormal);
        if (closing >= 0)
            return true;

        var impulse = -(1.0 + VesselActivationRanges.Restitution) * closing / invMassSum;
        velocityChangeA = -bestNormal * (impulse / massA);
        velocityChangeB = bestNormal * (impulse / massB);
        return true;
    }

    /// <summary>
    /// The deepest overlapping box pair between the two vessels, or null. The broad phase is the larger of the given
    /// radius and the boxes' own reach (centre distance plus half-diagonal), because the bounding-sphere radius is
    /// measured from part origins and does not cover a wide part.
    /// </summary>
    public static VesselPartContact? DeepestContact(
        in PhysicsState a,
        in PhysicsState b,
        IReadOnlyList<PartBox> boxesA,
        IReadOnlyList<PartBox> boxesB,
        double radiusA,
        double radiusB,
        ISet<string>? skipA,
        ISet<string>? skipB)
    {
        var delta = b.Position - a.Position;
        if (delta.Magnitude >= System.Math.Max(radiusA, Reach(boxesA)) + System.Math.Max(radiusB, Reach(boxesB)))
            return null;

        VesselPartContact? best = null;
        foreach (var pa in boxesA)
        {
            if (skipA is not null && skipA.Contains(pa.PartInstanceId))
                continue;
            var boxA = pa.Box.Translated(a.Position);
            var reachA = boxA.HalfDiagonal;
            foreach (var pb in boxesB)
            {
                if (skipB is not null && skipB.Contains(pb.PartInstanceId))
                    continue;
                var boxB = pb.Box.Translated(b.Position);
                if ((boxB.Centre - boxA.Centre).Magnitude >= reachA + boxB.HalfDiagonal)
                    continue;
                if (!OrientedBoxCollision.TryIntersect(boxA, boxB, out var depth, out var normal))
                    continue;
                if (best is null || depth > best.Value.Depth)
                    best = new VesselPartContact(pa.PartInstanceId, pb.PartInstanceId, depth, normal);
            }
        }
        return best;
    }

    /// <summary>How far any box reaches from the centre of mass: <c>max(|centre| + half-diagonal)</c>.</summary>
    public static double Reach(IReadOnlyList<PartBox> boxes)
    {
        var reach = 0.0;
        foreach (var p in boxes)
        {
            var r = p.Box.Centre.Magnitude + p.Box.HalfDiagonal;
            if (r > reach)
                reach = r;
        }
        return reach;
    }
}

/// <summary>The deepest touching part pair of a vessel-vessel contact (plan 114); normal points from A to B.</summary>
public readonly record struct VesselPartContact(string PartA, string PartB, double Depth, Vec3 Normal);
