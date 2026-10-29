// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 416: where the vessel's current orbit comes closest to a target, and when. Both are walked along their own conics about a common reference body (the vessel's dominant body) and the
/// distance between them is scanned over one revolution of the vessel (the next pass, not the closest the two orbits will ever be). A local minimum is refined by golden section.
/// <para>
/// A vessel target must be about the same body. A body target may be the vessel's own body, a moon of it, its parent or a sibling (the positions of two bodies about a shared ancestor are
/// walked from the ephemerides). Whatever is not one of these has no approach (an empty list).
/// </para>
/// </summary>
public static class TargetApproach
{
    /// <summary>One closest approach: when, how far apart, and where the two are then, in metres from the dominant body's centre (inertial).</summary>
    public readonly record struct Approach(double UniversalTime, double DistanceMetres, Vec3 VesselPosition, Vec3 TargetPosition, double RelativeSpeedMetresPerSecond);

    /// <summary>Scan samples over the horizon (one per degree of a circular orbit).</summary>
    public const int Samples = 360;

    /// <summary>The most approaches returned (the smallest distances, in time order).</summary>
    public const int MaxResults = 2;

    /// <summary>The longest horizon, seconds (a very long orbit is scanned over this, not its whole period).</summary>
    public const double MaxHorizonSeconds = 40.0 * 86400.0;

    /// <summary>Closest approaches of <paramref name="vessel"/> to a vessel about the same body.</summary>
    public static IReadOnlyList<Approach> Find(IReadOnlyList<BodyRecord> bodies, RailsVessel vessel, double ut, RailsVessel target)
    {
        if (vessel.DominantBodyId != target.DominantBodyId || FindBody(bodies, vessel.DominantBodyId) is not { } body || body.Mu <= 0)
            return Array.Empty<Approach>();
        return Scan(body.Mu, vessel.Elements, ut, t =>
        {
            var s = TwoBody.StateFromElements(body.Mu, target.Elements, t);
            return (s.Position, s.Velocity);
        });
    }

    /// <summary>Closest approaches of <paramref name="vessel"/> to a body (its centre).</summary>
    public static IReadOnlyList<Approach> Find(IReadOnlyList<BodyRecord> bodies, RailsVessel vessel, double ut, int targetBodyId)
    {
        if (FindBody(bodies, vessel.DominantBodyId) is not { } body || body.Mu <= 0)
            return Array.Empty<Approach>();
        var dominantId = vessel.DominantBodyId;
        // Is the target reachable by walking the ephemerides?
        if (!TryBodyRelative(bodies, dominantId, targetBodyId, ut, out _, out _))
            return Array.Empty<Approach>();
        return Scan(body.Mu, vessel.Elements, ut, t =>
            TryBodyRelative(bodies, dominantId, targetBodyId, t, out var p, out var v) ? (p, v) : (Vec3.Zero, Vec3.Zero));
    }

    /// <summary>
    /// The position and velocity of body <paramref name="toId"/> relative to body <paramref name="fromId"/> at <paramref name="ut"/>, inertial: the difference of their positions about the nearest common
    /// ancestor, each walked up its chain of ephemerides. False when the two share no ancestor.
    /// </summary>
    public static bool TryBodyRelative(IReadOnlyList<BodyRecord> bodies, int fromId, int toId, double ut, out Vec3 position, out Vec3 velocity)
    {
        position = Vec3.Zero;
        velocity = Vec3.Zero;
        if (fromId == toId)
            return true;
        var fromChain = Chain(bodies, fromId);
        var toChain = Chain(bodies, toId);
        if (fromChain is null || toChain is null)
            return false;
        // The nearest common ancestor: the first body in the target's chain (itself, then its parent...) that is in the origin's chain.
        var toPos = Vec3.Zero;
        var toVel = Vec3.Zero;
        for (var i = 0; i < toChain.Count; i++)
        {
            var ancestor = toChain[i].Id;
            var index = fromChain.FindIndex(b => b.Id == ancestor);
            if (index >= 0)
            {
                var fromPos = Vec3.Zero;
                var fromVel = Vec3.Zero;
                for (var k = 0; k < index; k++)
                {
                    var s = Local(bodies, fromChain[k], ut);
                    fromPos += s.Position;
                    fromVel += s.Velocity;
                }
                position = toPos - fromPos;
                velocity = toVel - fromVel;
                return true;
            }
            var local = Local(bodies, toChain[i], ut);
            toPos += local.Position;
            toVel += local.Velocity;
        }
        return false;
    }

    private static StateVector Local(IReadOnlyList<BodyRecord> bodies, BodyRecord body, double ut)
    {
        if (body.ParentId is not int parentId || body.Ephemeris is not BodyEphemeris eph || FindBody(bodies, parentId) is not { } parent)
            return new StateVector(Vec3.Zero, Vec3.Zero);
        return TwoBody.StateFromElements(parent.Mu, eph.Elements, ut);
    }

    /// <summary>The body, its parent, ... up to the root (null on a missing body).</summary>
    private static List<BodyRecord>? Chain(IReadOnlyList<BodyRecord> bodies, int id)
    {
        var chain = new List<BodyRecord>();
        var current = FindBody(bodies, id);
        var guard = 0;
        while (current is { } body && guard++ < 16)
        {
            chain.Add(body);
            current = body.ParentId is int parent ? FindBody(bodies, parent) : null;
        }
        return chain.Count > 0 ? chain : null;
    }

    private static BodyRecord? FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }
        return null;
    }

    private static IReadOnlyList<Approach> Scan(double mu, OrbitalElements vesselElements, double ut, Func<double, (Vec3 Position, Vec3 Velocity)> target)
    {
        var horizon = Horizon(mu, vesselElements);
        if (horizon <= 0.0)
            return Array.Empty<Approach>();

        (double Distance, StateVector Self, (Vec3 Position, Vec3 Velocity) Other) At(double t)
        {
            var self = TwoBody.StateFromElements(mu, vesselElements, t);
            var other = target(t);
            return ((self.Position - other.Position).Magnitude, self, other);
        }

        // The scan runs one sample either side of the revolution, so a closest point that falls just behind the vessel (it comes round again a revolution on) or just past the end of the
        // revolution is a minimum of the samples too, not a value at the end of the array.
        var step = horizon / Samples;
        var distance = new double[Samples + 3];
        for (var i = -1; i <= Samples + 1; i++)
            distance[i + 1] = At(ut + i * step).Distance;

        var found = new List<Approach>();
        void Refine(int i)
        {
            // Golden-section refinement between the neighbours.
            var lo = System.Math.Max(ut, ut + (i - 1) * step);
            var hi = ut + (i + 1) * step;
            const double invPhi = 0.6180339887498949;
            var c = hi - invPhi * (hi - lo);
            var d = lo + invPhi * (hi - lo);
            var fc = At(c).Distance;
            var fd = At(d).Distance;
            for (var iteration = 0; iteration < 48; iteration++)
            {
                if (fc < fd)
                {
                    hi = d;
                    d = c;
                    fd = fc;
                    c = hi - invPhi * (hi - lo);
                    fc = At(c).Distance;
                }
                else
                {
                    lo = c;
                    c = d;
                    fc = fd;
                    d = lo + invPhi * (hi - lo);
                    fd = At(d).Distance;
                }
            }
            var t = 0.5 * (lo + hi);
            var (dist, self, other) = At(t);
            found.Add(new Approach(t, dist, self.Position, other.Position, (self.Velocity - other.Velocity).Magnitude));
        }

        for (var i = 0; i <= Samples; i++)
        {
            if (distance[i + 1] < distance[i] && distance[i + 1] <= distance[i + 2])
                Refine(i);
        }
        // Plan 739: two orbits of the same shape and period (a burn that matched the target's) keep a near constant distance, so the samples hold no strict minimum and no approach was
        // found: the marker and its distance vanished exactly when the player got close. The smallest sample of the revolution is then the approach.
        if (!found.Exists(a => a.UniversalTime >= ut))
        {
            var best = 0;
            for (var i = 1; i <= Samples; i++)
            {
                if (distance[i + 1] < distance[best + 1])
                    best = i;
            }
            Refine(best);
        }
        // Only the ahead; and the same geometry met again a revolution on at the end of the scan is the same approach, not a second one.
        found.RemoveAll(a => a.UniversalTime < ut);
        found.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));
        for (var i = found.Count - 1; i > 0; i--)
        {
            for (var k = 0; k < i; k++)
            {
                if (System.Math.Abs(found[i].UniversalTime - found[k].UniversalTime - horizon) < 2.0 * step)
                {
                    found.RemoveAt(i);
                    break;
                }
            }
        }
        if (found.Count > MaxResults)
        {
            found.Sort((a, b) => a.DistanceMetres.CompareTo(b.DistanceMetres));
            found.RemoveRange(MaxResults, found.Count - MaxResults);
            found.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));
        }
        return found;
    }

    /// <summary>One revolution of a closed orbit, capped; an open orbit has none.</summary>
    private static double Horizon(double mu, OrbitalElements elements)
    {
        if (elements.Eccentricity >= 1.0 || elements.SemiMajorAxis <= 0.0)
            return 0.0;
        var period = TwoBody.Period(mu, elements.SemiMajorAxis);
        return double.IsFinite(period) && period > 0.0 ? System.Math.Min(period, MaxHorizonSeconds) : 0.0;
    }
}
