// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Transfer;

/// <summary>A planned interplanetary transfer window: the departure from the origin body's orbit, the arrival, and the lead angle the destination has at departure.</summary>
public readonly record struct TransferWindow(double DepartureUt, double ArrivalUt, double LeadAngle);

/// <summary>
/// Plan 1566: the next Hohmann transfer window between two bodies that orbit the same primary (the alarm clock's transfer-window alarm: origin = the home body, destination = any other body of its primary).
/// Pure logic on the bodies' stored ephemerides, no session. The window is the next time the destination is ahead of the origin by <see cref="HohmannPhase.RequiredLeadAngle"/> (the textbook
/// phase angle for two circular coplanar orbits at the semi-major axes); each body's longitude is the longitude of its periapsis plus its true anomaly at that time, from its own elements,
/// so an eccentric orbit moves the window by what its anomaly says. Inclination is ignored (coplanar approximation, as the Hohmann planner's own aim for planets).
/// </summary>
public static class TransferWindows
{
    /// <summary>The destinations a transfer window can be set for from <paramref name="originId"/>: the other bodies orbiting the same primary, with an ephemeris, in catalogue order.</summary>
    public static IReadOnlyList<int> Destinations(IReadOnlyList<BodyRecord> bodies, int originId)
    {
        var result = new List<int>();
        BodyRecord? origin = null;
        foreach (var b in bodies)
        {
            if (b.Id == originId)
                origin = b;
        }
        if (origin is not { ParentId: int parent, Ephemeris: not null })
            return result;
        foreach (var b in bodies)
        {
            if (b.Id != originId && b.ParentId == parent && b.Ephemeris is { Elements.SemiMajorAxis: > 0 })
                result.Add(b.Id);
        }
        return result;
    }

    /// <summary>The first window after <paramref name="now"/> (looking two synodic periods ahead), or null with the reason (no such body, not siblings, circular and equal orbits, none in range).</summary>
    public static TransferWindow? Next(IReadOnlyList<BodyRecord> bodies, int originId, int destinationId, double now, out string? reason)
    {
        reason = null;
        BodyRecord? origin = null, dest = null;
        foreach (var b in bodies)
        {
            if (b.Id == originId)
                origin = b;
            if (b.Id == destinationId)
                dest = b;
        }
        if (origin is not { Ephemeris: { } oe, ParentId: int parentId } || dest is not { Ephemeris: { } de, ParentId: int destParent })
        {
            reason = "no such body, or it has no orbit";
            return null;
        }
        if (parentId != destParent || originId == destinationId)
        {
            reason = "the two bodies do not orbit the same primary";
            return null;
        }
        double mu = 0.0;
        foreach (var b in bodies)
        {
            if (b.Id == parentId)
                mu = b.Mu;
        }
        var o = oe.Elements;
        var d = de.Elements;
        if (mu <= 0.0 || o.SemiMajorAxis <= 0.0 || d.SemiMajorAxis <= 0.0 || o.Eccentricity >= 0.99 || d.Eccentricity >= 0.99
            || System.Math.Abs(o.SemiMajorAxis - d.SemiMajorAxis) < 1e-9 * o.SemiMajorAxis)
        {
            reason = "these orbits have no transfer window";
            return null;
        }
        var lead = HohmannPhase.RequiredLeadAngle(o.SemiMajorAxis, d.SemiMajorAxis);
        var n1 = TwoBody.MeanMotion(mu, o.SemiMajorAxis);
        var n2 = TwoBody.MeanMotion(mu, d.SemiMajorAxis);
        var synodic = OrbitalMath.TwoPi / System.Math.Abs(n2 - n1);
        double F(double t) => OrbitalMath.WrapPi(Longitude(d, mu, t) - Longitude(o, mu, t) - lead);

        var step = synodic / 360.0;
        var horizon = now + 2.0 * synodic;
        var t0 = now + 1.0;
        var f0 = F(t0);
        for (var t1 = t0 + step; t1 <= horizon + step; t1 += step)
        {
            var f1 = F(t1);
            // A true crossing, not the wrap from +pi to -pi: both ends are near zero.
            if (System.Math.Abs(f0) < System.Math.PI / 2.0 && System.Math.Abs(f1) < System.Math.PI / 2.0 && (f0 <= 0.0) != (f1 <= 0.0))
            {
                var lo = t0;
                var hi = t1;
                var flo = f0;
                for (var i = 0; i < 80; i++)
                {
                    var mid = 0.5 * (lo + hi);
                    var fm = F(mid);
                    if ((fm <= 0.0) == (flo <= 0.0))
                    {
                        lo = mid;
                        flo = fm;
                    }
                    else
                    {
                        hi = mid;
                    }
                }
                var departure = 0.5 * (lo + hi);
                var transfer = HohmannTransfer.Plan(mu, o.SemiMajorAxis, d.SemiMajorAxis);
                // Plan 1581: the phase angle is for circular, coplanar orbits. The window the transfer planner uses is the departure and flight time near it that need the least excess speed
                // from the home orbit to meet the destination where it will really be (eccentric, tilted), so the alarm and the planner name the same time.
                var (refinedDeparture, refinedFlight) = RefineMinimumExcessSpeed(mu, o, d, departure, synodic, transfer.TransferTime);
                // A window whose refined time has already gone (the clock is a little past it, the phase crossing still ahead) is not the next one.
                if (refinedDeparture > now + 1.0)
                    return new TransferWindow(refinedDeparture, refinedDeparture + refinedFlight, lead);
            }
            t0 = t1;
            f0 = f1;
        }
        reason = "no transfer window in range";
        return null;
    }

    /// <summary>
    /// Plan 1581: the phase angle at <paramref name="ut"/> between two bodies of one primary, as the alarm's window reads it: how far the destination is ahead of the origin as seen from the primary
    /// (radians, [0, 2 pi)), and the angle the textbook Hohmann transfer wants (the same measure). False when the two do not orbit the same primary or have no orbit.
    /// </summary>
    public static bool TryPhaseAngles(IReadOnlyList<BodyRecord> bodies, int originId, int destinationId, double ut, out double current, out double ideal)
    {
        current = 0.0;
        ideal = 0.0;
        BodyRecord? origin = null, dest = null, primary = null;
        foreach (var b in bodies)
        {
            if (b.Id == originId)
                origin = b;
            if (b.Id == destinationId)
                dest = b;
        }
        if (origin is not { Ephemeris: { } oe, ParentId: int parentId } || dest is not { Ephemeris: { } de, ParentId: int destParent } || parentId != destParent || originId == destinationId)
            return false;
        foreach (var b in bodies)
        {
            if (b.Id == parentId)
                primary = b;
        }
        var o = oe.Elements;
        var d = de.Elements;
        if (primary is not { Mu: > 0.0 } p || o.SemiMajorAxis <= 0.0 || d.SemiMajorAxis <= 0.0 || o.Eccentricity >= 1.0 || d.Eccentricity >= 1.0
            || System.Math.Abs(o.SemiMajorAxis - d.SemiMajorAxis) < 1e-9 * o.SemiMajorAxis)
            return false;
        current = OrbitalMath.WrapTwoPi(Longitude(d, p.Mu, ut) - Longitude(o, p.Mu, ut));
        ideal = OrbitalMath.WrapTwoPi(HohmannPhase.RequiredLeadAngle(o.SemiMajorAxis, d.SemiMajorAxis));
        return true;
    }

    /// <summary>The look for the least excess speed goes this share of a synodic period either side of the phase-angle time.</summary>
    public const double RefineSpanShare = 0.25;

    /// <summary>
    /// Plan 1581: the departure time and flight time near <paramref name="phaseDeparture"/> at which the conic (Lambert) from the origin's position to the destination's position at arrival needs the smallest
    /// speed relative to the origin: a grid over time and flight time, then the best cell polished. Falls back to the phase time and the Hohmann flight when no conic is found.
    /// </summary>
    public static (double Departure, double Flight) RefineMinimumExcessSpeed(double starMu, OrbitalElements origin, OrbitalElements destination, double phaseDeparture, double synodic, double hohmannSeconds)
    {
        double Cost(double td, double tof)
        {
            var o = TwoBody.StateFromElements(starMu, origin, td);
            var arrival = TwoBody.StateFromElements(starMu, destination, td + tof).Position;
            var normal = Vec3.Cross(o.Position, o.Velocity).Normalized;
            return Lambert.TrySolve(starMu, o.Position, arrival, tof, normal, out var v1, out _) ? (v1 - o.Velocity).Magnitude : double.PositiveInfinity;
        }

        const int steps = 60;
        const int flights = 48;
        var span = RefineSpanShare * synodic;
        var bestCost = double.PositiveInfinity;
        var bestTd = phaseDeparture;
        var bestTof = hohmannSeconds;
        for (var i = 0; i <= steps; i++)
        {
            var td = phaseDeparture - span + 2.0 * span * i / steps;
            for (var j = 0; j <= flights; j++)
            {
                var tof = hohmannSeconds * (0.5 + 1.2 * j / flights);
                var c = Cost(td, tof);
                if (c < bestCost)
                {
                    bestCost = c;
                    bestTd = td;
                    bestTof = tof;
                }
            }
        }
        if (!double.IsFinite(bestCost))
            return (phaseDeparture, hohmannSeconds);
        var stepT = 2.0 * span / steps;
        var stepF = hohmannSeconds * 1.2 / flights;
        for (var iteration = 0; iteration < 60 && (stepT > 1.0 || stepF > 1.0); iteration++)
        {
            var moved = false;
            foreach (var (dt, df) in new[] { (stepT, 0.0), (-stepT, 0.0), (0.0, stepF), (0.0, -stepF) })
            {
                var c = Cost(bestTd + dt, bestTof + df);
                if (c < bestCost)
                {
                    bestCost = c;
                    bestTd += dt;
                    bestTof += df;
                    moved = true;
                    break;
                }
            }
            if (!moved)
            {
                stepT *= 0.5;
                stepF *= 0.5;
            }
        }
        return (bestTd, bestTof);
    }

    /// <summary>The longitude of a body in its orbit's frame at <paramref name="ut"/>: the longitude of the node plus the argument of periapsis plus the true anomaly (radians, wrapped to [0, 2 pi)).</summary>
    public static double Longitude(OrbitalElements e, double mu, double ut)
    {
        var n = TwoBody.MeanMotion(mu, e.SemiMajorAxis);
        var m = OrbitalMath.WrapTwoPi(e.MeanAnomaly + n * (ut - e.Epoch));
        var ea = TwoBody.SolveKeplerElliptical(m, e.Eccentricity);
        var nu = TrueAnomalyTiming.TrueAnomalyFromEccentricAnomaly(ea, e.Eccentricity);
        return OrbitalMath.WrapTwoPi(e.LongitudeOfAscendingNode + e.ArgumentOfPeriapsis + nu);
    }
}
