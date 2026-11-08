// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 1585: where two closed orbits about one body come nearest each other as curves (independent of where either craft is on its path): the orbit crossing, or near crossing. The map puts
/// the closest-approach markers there, so the player sees how far the target is from the crossing when the vessel reaches it and can phase until the two markers meet.
/// <para>
/// A coarse grid over (position on the vessel path, position on the target path) finds the local minima of the distance; each is refined by nested golden-section searches (the nearest point of
/// the target path to a point of the vessel path, minimised over the vessel points). At most <see cref="MaxResults"/> minima come back, in the order the vessel reaches them.
/// </para>
/// </summary>
public static class OrbitCrossing
{
    /// <summary>One nearest pair of points: the seconds from the reference time the vessel reaches its point, the target's own phase offset to its point, and the curve distance.</summary>
    public readonly record struct Crossing(double VesselOffsetSeconds, double TargetOffsetSeconds, double CurveDistanceMetres, Vec3 VesselPoint, Vec3 TargetPoint);

    /// <summary>Grid samples round each orbit (uniform in time, so a very eccentric orbit is sparse at its far end and dense at its near end).</summary>
    public const int Samples = 360;

    /// <summary>The most crossings returned.</summary>
    public const int MaxResults = 2;

    /// <summary>
    /// The local minima of the distance between the two orbits as curves, the nearest <see cref="MaxResults"/>, in the order the vessel reaches them. Empty when either orbit is open. Points of the
    /// vessel path beyond <paramref name="maxVesselRadius"/> (the sphere of influence) are not on its path. <paramref name="ut"/> is the time the offsets count from.
    /// </summary>
    public static IReadOnlyList<Crossing> Find(double mu, OrbitalElements vessel, OrbitalElements target, double ut, double maxVesselRadius = double.PositiveInfinity)
    {
        if (!Closed(vessel) || !Closed(target) || mu <= 0.0)
            return Array.Empty<Crossing>();
        var p1 = TwoBody.Period(mu, vessel.SemiMajorAxis);
        var p2 = TwoBody.Period(mu, target.SemiMajorAxis);
        if (!double.IsFinite(p1) || !double.IsFinite(p2) || p1 <= 0.0 || p2 <= 0.0)
            return Array.Empty<Crossing>();

        var n = Samples;
        var a = new Vec3[n];
        var b = new Vec3[n];
        var aValid = new bool[n];
        for (var i = 0; i < n; i++)
        {
            a[i] = TwoBody.StateFromElements(mu, vessel, ut + p1 * i / n).Position;
            aValid[i] = a[i].Magnitude <= maxVesselRadius;
            b[i] = TwoBody.StateFromElements(mu, target, ut + p2 * i / n).Position;
        }

        var d2 = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var d = a[i] - b[j];
                d2[i * n + j] = aValid[i] ? d.X * d.X + d.Y * d.Y + d.Z * d.Z : double.PositiveInfinity;
            }
        }

        var candidates = new List<(double D2, int I)>();
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var here = d2[i * n + j];
                if (double.IsPositiveInfinity(here))
                    continue;
                var minimum = true;
                for (var di = -1; di <= 1 && minimum; di++)
                {
                    for (var dj = -1; dj <= 1; dj++)
                    {
                        if ((di != 0 || dj != 0) && d2[((i + di + n) % n) * n + (j + dj + n) % n] < here)
                        {
                            minimum = false;
                            break;
                        }
                    }
                }
                if (minimum)
                    candidates.Add((here, i));
            }
        }
        candidates.Sort((x, y) => x.D2.CompareTo(y.D2));

        var scale = System.Math.Min(vessel.SemiMajorAxis, target.SemiMajorAxis);
        var found = new List<Crossing>();
        var refined = 0;
        foreach (var (_, i) in candidates)
        {
            if (refined >= 8)
                break;
            // A candidate beside one already refined (a plateau of equal cells, or the same valley) adds nothing.
            var skip = false;
            foreach (var f in found)
            {
                if ((f.VesselPoint - a[i]).Magnitude < 0.03 * scale)
                {
                    skip = true;
                    break;
                }
            }
            if (skip)
                continue;
            refined++;
            var crossing = Refine(mu, vessel, target, ut, p1, p2, i, b, maxVesselRadius);
            var duplicate = false;
            foreach (var f in found)
            {
                if ((f.VesselPoint - crossing.VesselPoint).Magnitude < 0.01 * scale)
                {
                    duplicate = true;
                    break;
                }
            }
            if (!duplicate)
                found.Add(crossing);
        }
        found.Sort((x, y) => x.CurveDistanceMetres.CompareTo(y.CurveDistanceMetres));
        if (found.Count > MaxResults)
            found.RemoveRange(MaxResults, found.Count - MaxResults);
        found.Sort((x, y) => x.VesselOffsetSeconds.CompareTo(y.VesselOffsetSeconds));
        return found;
    }

    private static bool Closed(OrbitalElements e) => e.Eccentricity >= 0.0 && e.Eccentricity < 1.0 && e.SemiMajorAxis > 0.0;

    private static Crossing Refine(double mu, OrbitalElements vessel, OrbitalElements target, double ut, double p1, double p2, int i, Vec3[] targetPoints, double maxVesselRadius)
    {
        const double invPhi = 0.6180339887498949;
        var n = Samples;
        var s2Best = 0.0;

        double Inner(double s1)
        {
            var p = TwoBody.StateFromElements(mu, vessel, ut + s1).Position;
            if (p.Magnitude > maxVesselRadius)
                return double.PositiveInfinity;
            var best = 0;
            var bestD = double.PositiveInfinity;
            for (var j = 0; j < n; j++)
            {
                var d = (p - targetPoints[j]).Magnitude;
                if (d < bestD)
                {
                    bestD = d;
                    best = j;
                }
            }
            var lo = (best - 1) * p2 / n;
            var hi = (best + 1) * p2 / n;
            var c = hi - invPhi * (hi - lo);
            var e = lo + invPhi * (hi - lo);
            var fc = (p - TwoBody.StateFromElements(mu, target, ut + c).Position).Magnitude;
            var fe = (p - TwoBody.StateFromElements(mu, target, ut + e).Position).Magnitude;
            for (var k = 0; k < 36; k++)
            {
                if (fc < fe)
                {
                    hi = e;
                    e = c;
                    fe = fc;
                    c = hi - invPhi * (hi - lo);
                    fc = (p - TwoBody.StateFromElements(mu, target, ut + c).Position).Magnitude;
                }
                else
                {
                    lo = c;
                    c = e;
                    fc = fe;
                    e = lo + invPhi * (hi - lo);
                    fe = (p - TwoBody.StateFromElements(mu, target, ut + e).Position).Magnitude;
                }
            }
            s2Best = 0.5 * (lo + hi);
            return System.Math.Min(System.Math.Min(fc, fe), bestD);
        }

        var outerLo = (i - 1) * p1 / n;
        var outerHi = (i + 1) * p1 / n;
        var x1 = outerHi - invPhi * (outerHi - outerLo);
        var x2 = outerLo + invPhi * (outerHi - outerLo);
        var f1 = Inner(x1);
        var f2 = Inner(x2);
        for (var k = 0; k < 36; k++)
        {
            if (f1 < f2)
            {
                outerHi = x2;
                x2 = x1;
                f2 = f1;
                x1 = outerHi - invPhi * (outerHi - outerLo);
                f1 = Inner(x1);
            }
            else
            {
                outerLo = x1;
                x1 = x2;
                f1 = f2;
                x2 = outerLo + invPhi * (outerHi - outerLo);
                f2 = Inner(x2);
            }
        }
        var s1Final = 0.5 * (outerLo + outerHi);
        var distance = Inner(s1Final);
        var s2Final = s2Best;
        var offset = ((s1Final % p1) + p1) % p1;
        var targetOffset = ((s2Final % p2) + p2) % p2;
        return new Crossing(offset, targetOffset, distance,
            TwoBody.StateFromElements(mu, vessel, ut + s1Final).Position, TwoBody.StateFromElements(mu, target, ut + s2Final).Position);
    }
}
