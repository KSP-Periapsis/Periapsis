// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Alarms;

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
                return new TransferWindow(departure, departure + transfer.TransferTime, lead);
            }
            t0 = t1;
            f0 = f1;
        }
        reason = "no transfer window in range";
        return null;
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
