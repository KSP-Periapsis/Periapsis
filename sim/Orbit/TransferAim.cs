// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>What <see cref="TransferAim.TryAim"/> found: when to burn, how hard, and when the transfer reaches its far apsis.</summary>
/// <param name="DepartureUt">Universal time of the burn.</param>
/// <param name="DeltaVPrograde">Signed prograde burn (m/s); negative for an inward transfer.</param>
/// <param name="ArrivalUt">Universal time the transfer orbit reaches the target orbit radius (its far apsis).</param>
/// <param name="TransferSemiMajorAxis">Semi-major axis of the post-burn orbit.</param>
/// <param name="DepartureRadius">Distance from the centre at the burn.</param>
/// <param name="TargetRadius">The target orbit radius the far apsis was aimed at.</param>
/// <param name="RelativeInclinationRadians">Angle between the chaser orbit plane and the target orbit plane.</param>
/// <param name="AimErrorRadians">Remaining angle at arrival between the far apsis and the target direction (about zero, or the requested offset).</param>
/// <param name="OutOfPlaneMetres">How far the target is from the chaser orbit plane at arrival (the in-plane transfer cannot close that).</param>
public readonly record struct TransferAimResult(
    double DepartureUt,
    double DeltaVPrograde,
    double ArrivalUt,
    double TransferSemiMajorAxis,
    double DepartureRadius,
    double TargetRadius,
    double RelativeInclinationRadians,
    double AimErrorRadians,
    double OutOfPlaneMetres = 0.0);

/// <summary>
/// Plan 384: the burn that puts a transfer orbit's far apsis where the target body will be. The old planner assumed circular orbits at the
/// semi-major axes and measured both bodies' anomalies at the elements' epoch rather than at the time of the burn, so an elliptical parking orbit
/// (and any chaser whose elements are not at "now") came out aimed at the wrong place. This one works from the real states:
/// for each candidate burn time on the chaser's orbit it solves the prograde burn that makes the post-burn far apsis reach the target orbit
/// radius, takes the time that apsis is reached, and compares the apsis direction with the target's position at that time (projected into the chaser's
/// orbit plane); the burn time is the first zero of that angle.
/// </summary>
public static class TransferAim
{
    private const int ScanSteps = 120;
    private const int BisectIterations = 80;

    /// <summary>
    /// Finds the first burn time at or after <paramref name="startUt"/> plus <paramref name="minLeadSeconds"/> whose transfer arrives at the target.
    /// Both orbits are about the same centre (<paramref name="mu"/>). False with a reason when an orbit is not closed, the target radius lies
    /// inside the chaser's orbit radius range, or no aim is found.
    /// </summary>
    public static bool TryAim(
        double mu,
        OrbitalElements chaser,
        OrbitalElements target,
        double startUt,
        double minLeadSeconds,
        double targetSoiRadius,
        double aimOffsetRadians,
        out TransferAimResult result,
        out string? failure,
        double searchSeconds = 0.0,
        bool waitForInPlaneWindow = false)
    {
        result = default;
        failure = null;
        if (mu <= 0 || chaser.SemiMajorAxis <= 0 || chaser.Eccentricity >= 1.0 || target.SemiMajorAxis <= 0 || target.Eccentricity >= 1.0)
        {
            failure = "Transfer planning needs both orbits closed (an ellipse).";
            return false;
        }

        var r2 = target.SemiMajorAxis;
        var chaserApo = TwoBody.ApoapsisRadius(chaser.SemiMajorAxis, chaser.Eccentricity);
        var chaserPeri = TwoBody.PeriapsisRadius(chaser.SemiMajorAxis, chaser.Eccentricity);
        var outward = r2 > chaserApo;
        if (!outward && r2 >= chaserPeri)
        {
            failure = "The orbit reaches the target orbit radius; plan the transfer from a lower or higher circular orbit.";
            return false;
        }

        var period = TwoBody.Period(mu, chaser.SemiMajorAxis);
        var t0 = startUt + System.Math.Max(0.0, minLeadSeconds);
        var inclination = RelativeInclination(mu, chaser, target, t0);

        // The first window: scan one orbit for the zero of the aim angle.
        if (!FirstRoot(mu, chaser, target, outward, r2, aimOffsetRadians, t0, period, searchSeconds, out var tFirst))
        {
            failure = searchSeconds > 0 ? "No transfer window found." : "No transfer window found within one orbit.";
            return false;
        }
        Error(mu, chaser, target, outward, r2, aimOffsetRadians, tFirst, out var errFirst, out var solFirst, out var arrFirst);
        var best = new TransferAimResult(tFirst, solFirst.Dv, arrFirst, solFirst.A, solFirst.R, r2, inclination, errFirst,
            OutOfPlane(mu, chaser, target, tFirst, arrFirst));

        // A target whose plane differs: an in-plane transfer only meets it where it crosses the chaser plane. Plan 1191: only when asked for (the option "wait for an in-plane window"), the default
        // is the first window, with the plane difference reported. Look through the following windows
        // (one per synodic period) for the first whose arrival finds the target within a part of its sphere of influence of the plane.
        // Plan 1260 (owner, 2026-11-01): the default, fastest plan may miss an inclined target: the far apsis lands at the target's orbital radius at the angle the target's position projected into the
        // craft's plane has at arrival, no out-of-plane aiming. Only the option looks on for the window where the target is near the plane.
        const double planeFraction = OutOfPlaneSoiFraction;
        if (waitForInPlaneWindow && targetSoiRadius > 0 && best.OutOfPlaneMetres > planeFraction * targetSoiRadius)
        {
            var transit = arrFirst - tFirst;
            var nChaser = TwoBody.MeanMotion(mu, chaser.SemiMajorAxis);
            var nTarget = TwoBody.MeanMotion(mu, target.SemiMajorAxis);
            var synodic = OrbitalMath.TwoPi / System.Math.Max(1e-12, nChaser - nTarget);
            var horizon = TwoBody.Period(mu, target.SemiMajorAxis);
            var tSeed = tFirst;
            for (var k = 1; tSeed - tFirst < horizon && k < 20000; k++)
            {
                tSeed += synodic;
                var guessArrival = tSeed + transit;
                if (OutOfPlane(mu, chaser, target, tSeed, guessArrival) > planeFraction * targetSoiRadius)
                    continue;
                if (!RootIn(mu, chaser, target, outward, r2, aimOffsetRadians, tSeed - 0.12 * period, tSeed + 0.12 * period, out var tRoot))
                    continue;
                if (!Error(mu, chaser, target, outward, r2, aimOffsetRadians, tRoot, out var e2, out var sol2, out var arr2))
                    continue;
                var oop = OutOfPlane(mu, chaser, target, tRoot, arr2);
                if (oop > planeFraction * targetSoiRadius)
                    continue;
                best = new TransferAimResult(tRoot, sol2.Dv, arr2, sol2.A, sol2.R, r2, inclination, e2, oop);
                break;
            }
        }

        result = best;
        return true;
    }

    /// <summary>The target may be at most this fraction of its sphere radius from the chaser plane at arrival for the in-plane transfer to count as aimed.</summary>
    public const double OutOfPlaneSoiFraction = 0.35;

    private static double OutOfPlane(double mu, OrbitalElements chaser, OrbitalElements target, double tBurn, double tArrive)
    {
        var s = TwoBody.StateFromElements(mu, chaser, tBurn);
        var h = Vec3.Cross(s.Position, s.Velocity);
        if (h.SqrMagnitude == 0)
            return 0.0;
        var hHat = h.Normalized;
        var tgt = TwoBody.StateFromElements(mu, target, tArrive).Position;
        return System.Math.Abs(Vec3.Dot(tgt, hHat));
    }

    private static bool FirstRoot(
        double mu, OrbitalElements chaser, OrbitalElements target, bool outward, double r2, double offset,
        double t0, double period, double searchSeconds, out double root)
    {
        root = 0;
        var span = System.Math.Max(period * 1.25, searchSeconds);
        var steps = (int)System.Math.Ceiling(ScanSteps * span / (period * 1.25)); // the same step as one orbit's scan, however far it looks (plan 870)
        var step = span / steps;
        var prevT = t0;
        var havePrev = Error(mu, chaser, target, outward, r2, offset, prevT, out var prevErr, out _, out _);
        for (var i = 1; i <= steps; i++)
        {
            var t = t0 + step * i;
            var have = Error(mu, chaser, target, outward, r2, offset, t, out var err, out _, out _);
            if (have && havePrev && Bracketed(prevErr, err))
            {
                root = Bisect(mu, chaser, target, outward, r2, offset, prevT, t, prevErr);
                return true;
            }
            prevT = t;
            prevErr = err;
            havePrev = have;
        }
        return false;
    }

    private static bool RootIn(
        double mu, OrbitalElements chaser, OrbitalElements target, bool outward, double r2, double offset,
        double lo, double hi, out double root)
    {
        root = 0;
        if (!Error(mu, chaser, target, outward, r2, offset, lo, out var eLo, out _, out _)
            || !Error(mu, chaser, target, outward, r2, offset, hi, out var eHi, out _, out _)
            || !Bracketed(eLo, eHi))
            return false;
        root = Bisect(mu, chaser, target, outward, r2, offset, lo, hi, eLo);
        return true;
    }

    private static bool Bracketed(double a, double b) =>
        (a == 0.0 || a * b <= 0.0) && System.Math.Abs(a) < System.Math.PI / 2 && System.Math.Abs(b) < System.Math.PI / 2;

    private static double Bisect(
        double mu, OrbitalElements chaser, OrbitalElements target, bool outward, double r2, double offset,
        double lo, double hi, double eLo)
    {
        for (var k = 0; k < BisectIterations; k++)
        {
            var mid = 0.5 * (lo + hi);
            if (!Error(mu, chaser, target, outward, r2, offset, mid, out var eMid, out _, out _))
                break;
            if (eLo * eMid <= 0.0)
                hi = mid;
            else
            {
                lo = mid;
                eLo = eMid;
            }
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>Angle between the two orbit planes at <paramref name="ut"/> (radians, 0 to pi).</summary>
    public static double RelativeInclination(double mu, OrbitalElements chaser, OrbitalElements target, double ut)
    {
        var c = TwoBody.StateFromElements(mu, chaser, ut);
        var t = TwoBody.StateFromElements(mu, target, ut);
        var h1 = Vec3.Cross(c.Position, c.Velocity);
        var h2 = Vec3.Cross(t.Position, t.Velocity);
        if (h1.SqrMagnitude == 0 || h2.SqrMagnitude == 0)
            return 0.0;
        return System.Math.Acos(System.Math.Clamp(Vec3.Dot(h1.Normalized, h2.Normalized), -1.0, 1.0));
    }

    private readonly record struct Solution(double Dv, double A, double R);

    /// <summary>The signed angle (about the chaser's orbit normal) from the transfer's far apsis to the target at the arrival time, for a burn at <paramref name="t"/>.</summary>
    private static bool Error(
        double mu, OrbitalElements chaser, OrbitalElements target, bool outward, double r2, double offset, double t,
        out double error, out Solution solution, out double arrivalUt)
    {
        error = 0;
        solution = default;
        arrivalUt = 0;
        var s = TwoBody.StateFromElements(mu, chaser, t);
        var rMag = s.Position.Magnitude;
        var speed = s.Velocity.Magnitude;
        if (speed <= 0 || rMag <= 0)
            return false;
        var dir = s.Velocity * (1.0 / speed);
        var h = Vec3.Cross(s.Position, s.Velocity);
        if (h.SqrMagnitude == 0)
            return false;
        var hHat = h.Normalized;

        // Plan 1330: the far apsis must reach where the target really is at arrival (its radius there, in the chaser plane), not its semi-major axis:
        // an eccentric target is up to a*e off that, which was the whole miss. The arrival time depends on the radius aimed at, so iterate.
        var chaserApo = TwoBody.ApoapsisRadius(chaser.SemiMajorAxis, chaser.Eccentricity);
        var chaserPeri = TwoBody.PeriapsisRadius(chaser.SemiMajorAxis, chaser.Eccentricity);
        var aimR = r2;
        double dv = 0, transit = 0;
        OrbitalElements after = default;
        Vec3 tgt = default;
        for (var it = 0; it < 40; it++)
        {
            if (!SolveBurn(mu, s, dir, speed, outward, aimR, t, out dv, out after))
            {
                if (it == 0)
                    return false;
                break;
            }
            var nn = TwoBody.MeanMotion(mu, after.SemiMajorAxis);
            var apsisA = outward ? System.Math.PI : 0.0;
            transit = OrbitalMath.WrapTwoPi(apsisA - OrbitalMath.WrapTwoPi(after.MeanAnomaly)) / nn;
            tgt = TwoBody.StateFromElements(mu, target, t + transit).Position;
            tgt = tgt - hHat * Vec3.Dot(tgt, hHat);
            var next = tgt.Magnitude;
            if (next <= 0 || (outward ? next <= chaserApo : next >= chaserPeri) || System.Math.Abs(next - aimR) < 0.01)
                break;
            aimR = next;
        }
        arrivalUt = t + transit;
        var apsis = TwoBody.StateFromElements(mu, after, arrivalUt).Position;
        if (tgt.SqrMagnitude == 0 || apsis.SqrMagnitude == 0)
            return false;
        var a = apsis.Normalized;
        var b = tgt.Normalized;
        if (offset != 0.0)
        {
            // Rotate the target direction about the orbit normal: a positive offset aims ahead of it (prograde).
            var cos = System.Math.Cos(offset);
            var sin = System.Math.Sin(offset);
            b = b * cos + Vec3.Cross(hHat, b) * sin;
        }
        error = System.Math.Atan2(Vec3.Dot(Vec3.Cross(a, b), hHat), Vec3.Dot(a, b));
        solution = new Solution(dv, after.SemiMajorAxis, rMag);
        return true;
    }

    /// <summary>The along-velocity burn after which the far apsis (apoapsis outward, periapsis inward) is at <paramref name="r2"/>.</summary>
    private static bool SolveBurn(
        double mu, StateVector s, Vec3 dir, double speed, bool outward, double r2, double t,
        out double dv, out OrbitalElements after)
    {
        dv = 0;
        after = default;
        var rMag = s.Position.Magnitude;
        var escape = System.Math.Sqrt(2.0 * mu / rMag);

        bool Apsis(double v, out double apsisRadius, out OrbitalElements el)
        {
            apsisRadius = 0;
            el = default;
            try
            {
                el = TwoBody.ElementsFromState(mu, new StateVector(s.Position, dir * v), t);
            }
            catch (ArgumentException)
            {
                return false;
            }
            if (el.Eccentricity >= 1.0 || el.SemiMajorAxis <= 0)
                return false;
            apsisRadius = outward
                ? TwoBody.ApoapsisRadius(el.SemiMajorAxis, el.Eccentricity)
                : TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity);
            return true;
        }

        double lo, hi;
        if (outward)
        {
            lo = speed;
            hi = escape * (1.0 - 1e-9);
            if (!Apsis(lo, out var a0, out _) || a0 >= r2)
                return false;
            double a1;
            if (!Apsis(hi, out a1, out _) || a1 < r2)
            {
                // Too close to escape for a clean ellipse: back off until the apsis is above the target.
                var ok = false;
                for (var k = 0; k < 60 && !ok; k++)
                {
                    hi = speed + (hi - speed) * 0.7;
                    ok = Apsis(hi, out a1, out _) && a1 >= r2;
                }
                if (!ok)
                    return false;
            }
            for (var k = 0; k < BisectIterations; k++)
            {
                var mid = 0.5 * (lo + hi);
                if (Apsis(mid, out var am, out _) && am < r2)
                    lo = mid;
                else
                    hi = mid;
            }
        }
        else
        {
            // Inward: slow down until the periapsis drops to r2.
            hi = speed;
            lo = speed * 0.05;
            if (!Apsis(hi, out var p0, out _) || p0 <= r2)
                return false;
            if (!Apsis(lo, out var p1, out _) || p1 > r2)
                return false;
            for (var k = 0; k < BisectIterations; k++)
            {
                var mid = 0.5 * (lo + hi);
                if (Apsis(mid, out var pm, out _) && pm > r2)
                    hi = mid;
                else
                    lo = mid;
            }
        }
        var burn = 0.5 * (lo + hi);
        if (!Apsis(burn, out _, out after))
            return false;
        dv = burn - speed;
        return true;
    }
}
