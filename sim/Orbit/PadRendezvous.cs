// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Plan 738: when to launch from the ground to meet a vessel that is already in orbit about the same body. Pure two-body geometry plus a deliberately simple ascent model.
/// </summary>
/// <remarks>
/// <para><b>Plane window.</b> The target's orbital plane is fixed (two-body, no precession). The site turns with the body about +Z, so it passes under the plane twice a sidereal day (once with the
/// orbit heading north across the site, once heading south), unless the site's latitude is beyond what the plane reaches (no window), or the plane stays within half a degree of the site all day
/// (an equatorial site and target: <see cref="Result.InPlane"/>, no plane window to wait for).</para>
/// <para><b>Ascent model <c>[H]</c> (every number is a guess, none comes from the install).</b> The craft is launched at the plane window and takes <see cref="Options.AscentSeconds"/> to reach the
/// target's altitude, flying <see cref="Options.DownrangeRadians"/> along the plane while it does; the body's turning during the ascent is ignored. They meet when the target, which moves meanwhile,
/// arrives at that insertion point: the launch is on time when <c>u_target(t + T) = u_site(t) + downrange</c> (<c>u</c> is the angle along the plane from its ascending node), and the phase
/// error is the difference. The defaults (<see cref="DefaultsFor"/>) are 0.4 of the period of a circular orbit at the surface for the ascent and <see cref="AscentRateFraction"/> of the surface orbital rate for its average
/// angular speed (a gravity turn burns from rest to orbital speed): about 85 degrees of downrange, whatever the body. Windows with a phase error within <see cref="Options.PhaseToleranceRadians"/>
/// count as meeting the phase (a few minutes of chase).</para>
/// </remarks>
public static class PadRendezvous
{
    /// <summary>The ascent assumptions.</summary>
    public readonly record struct Options(double AscentSeconds, double DownrangeRadians, double PhaseToleranceRadians, double HorizonSeconds);

    /// <summary>One launch time. <paramref name="PhaseErrorRadians"/> is how far the craft would end up from the target at insertion (positive = target ahead).</summary>
    public readonly record struct Window(double UniversalTime, WindowKind Kind, double PhaseErrorRadians);

    /// <summary>Which crossing of the plane the launch is at.</summary>
    public enum WindowKind { Northbound, Southbound, InPlane }

    /// <summary>The answer. Windows are absolute universal times; null where there is none.</summary>
    public readonly record struct Result(
        double PlaneOffsetRadians,
        bool InPlane,
        Window? NextNorthbound,
        Window? NextSouthbound,
        double PhaseNowRadians,
        double PhaseNeededRadians,
        Window? Best,
        bool BestMeetsPhase,
        Options Assumptions);

    /// <summary>Within this offset of the plane all day the site counts as in the plane.</summary>
    public const double InPlaneToleranceRadians = 0.5 * System.Math.PI / 180.0;

    /// <summary>The average angular speed of the ascent as a fraction of the surface orbital rate: 0.59 <c>[P]</c>, calibrated on the owner's flights (plan 831: 0.5, 72 degrees of downrange, launched 13 degrees of phase too early; the craft ended ahead of the target).</summary>
    public const double AscentRateFraction = 0.59;

    /// <summary>The default assumptions <c>[H]</c>: see the type remarks.</summary>
    public static Options DefaultsFor(double mu, double bodyRadius, double? rotationPeriod = null)
    {
        var surfacePeriod = 2.0 * System.Math.PI * System.Math.Sqrt(bodyRadius * bodyRadius * bodyRadius / mu);
        var ascent = System.Math.Clamp(0.4 * surfacePeriod, 120.0, 1200.0);
        var downrange = AscentRateFraction * (2.0 * System.Math.PI / surfacePeriod) * ascent;
        var horizon = (rotationPeriod is > 0 ? rotationPeriod.Value : 86400.0) * 20.0;
        return new Options(ascent, downrange, 10.0 * System.Math.PI / 180.0, horizon);
    }

    /// <summary>
    /// The launch windows for a site at <paramref name="siteNow"/> (body-centred inertial, metres) at <paramref name="ut"/>, on a body of period <paramref name="rotationPeriod"/> turning about +Z, to a
    /// target on <paramref name="target"/>. Null when the target's orbit is not a closed orbit clear of the ground or the body does not turn.
    /// </summary>
    public static Result? Compute(double mu, double bodyRadius, double rotationPeriod, Vec3 siteNow, double ut, OrbitalElements target, Options options)
    {
        if (mu <= 0 || rotationPeriod <= 0 || siteNow.Magnitude <= 0)
            return null;
        if (target.SemiMajorAxis <= 0 || target.Eccentricity >= 0.95 || target.SemiMajorAxis * (1.0 - target.Eccentricity) <= bodyRadius)
            return null;

        var state = TwoBody.StateFromElements(mu, target, ut);
        var normal = Vec3.Cross(state.Position, state.Velocity);
        if (normal.Magnitude <= 0)
            return null;
        var h = normal * (1.0 / normal.Magnitude);
        var node = Vec3.Cross(new Vec3(0, 0, 1), h);
        node = node.Magnitude > 1e-9 ? node * (1.0 / node.Magnitude) : new Vec3(1, 0, 0);
        var q = Vec3.Cross(h, node);

        var omega = 2.0 * System.Math.PI / rotationPeriod;
        var rho = System.Math.Sqrt(siteNow.X * siteNow.X + siteNow.Y * siteNow.Y);
        var radius = siteNow.Magnitude;

        double SiteAngle(double t) => PlaneAngle(Spin(siteNow, omega * (t - ut)), node, q);
        double TargetAngle(double t) => PlaneAngle(TwoBody.StateFromElements(mu, target, t).Position, node, q);
        double Error(double t) => OrbitalMath.WrapPi(TargetAngle(t + options.AscentSeconds) - SiteAngle(t) - options.DownrangeRadians);

        var offsetNow = System.Math.Asin(System.Math.Clamp(Vec3.Dot(siteNow, h) / radius, -1.0, 1.0));
        var phaseNow = OrbitalMath.WrapPi(TargetAngle(ut) - SiteAngle(ut));
        var phaseNeeded = OrbitalMath.WrapPi(options.DownrangeRadians - OrbitalMath.WrapPi(TargetAngle(ut + options.AscentSeconds) - TargetAngle(ut)));

        var hHorizontal = System.Math.Sqrt(h.X * h.X + h.Y * h.Y);
        var reach = rho * hHorizontal + System.Math.Abs(siteNow.Z * h.Z);
        var inPlane = reach <= radius * System.Math.Sin(InPlaneToleranceRadians);

        var windows = new List<Window>();
        if (inPlane)
        {
            ScanInPlane(mu, target, omega, options, ut, Error, windows);
        }
        else if (rho > 1e-6 * radius && hHorizontal > 1e-9)
        {
            var c = -siteNow.Z * h.Z / (rho * hHorizontal);
            if (System.Math.Abs(c) <= 1.0)
            {
                var spread = System.Math.Acos(c);
                var psi = System.Math.Atan2(h.Y, h.X);
                var lambda0 = System.Math.Atan2(siteNow.Y, siteNow.X);
                foreach (var sign in new[] { 1.0, -1.0 })
                {
                    var first = Wrap2Pi(psi + sign * spread - lambda0) / omega;
                    for (var k = 0; ut + first + k * rotationPeriod <= ut + options.HorizonSeconds; k++)
                    {
                        var t = ut + first + k * rotationPeriod;
                        var onPlane = Spin(siteNow, omega * (t - ut));
                        var north = Vec3.Cross(h, onPlane).Z > 0;
                        windows.Add(new Window(t, north ? WindowKind.Northbound : WindowKind.Southbound, Error(t)));
                    }
                }
                windows.Sort((a, b) => a.UniversalTime.CompareTo(b.UniversalTime));
            }
        }

        Window? nextNorth = null, nextSouth = null;
        foreach (var w in windows)
        {
            if (w.Kind == WindowKind.Northbound)
                nextNorth ??= w;
            else if (w.Kind == WindowKind.Southbound)
                nextSouth ??= w;
        }

        Window? best = null;
        var meets = false;
        foreach (var w in windows)
        {
            if (System.Math.Abs(w.PhaseErrorRadians) <= options.PhaseToleranceRadians)
            {
                best = w;
                meets = true;
                break;
            }
            if (best is null || System.Math.Abs(w.PhaseErrorRadians) < System.Math.Abs(best.Value.PhaseErrorRadians))
                best = w;
        }
        return new Result(offsetNow, inPlane, nextNorth, nextSouth, phaseNow, phaseNeeded, best, meets, options);
    }

    private static void ScanInPlane(double mu, OrbitalElements target, double omega, Options options, double ut, Func<double, double> error, List<Window> windows)
    {
        var n = System.Math.Sqrt(mu / (target.SemiMajorAxis * target.SemiMajorAxis * target.SemiMajorAxis));
        var rate = System.Math.Abs(n - omega);
        var synodic = rate > 1e-12 ? 2.0 * System.Math.PI / rate : options.HorizonSeconds;
        synodic = System.Math.Min(synodic, options.HorizonSeconds);
        var span = System.Math.Min(3.0 * synodic, options.HorizonSeconds);
        var step = System.Math.Max(synodic / 360.0, 5.0);
        var previousT = ut;
        var previous = error(ut);
        for (var t = ut + step; t <= ut + span; t += step)
        {
            var value = error(t);
            if (System.Math.Abs(previous) < System.Math.PI / 2 && System.Math.Abs(value) < System.Math.PI / 2 && System.Math.Sign(previous) != System.Math.Sign(value))
            {
                double lo = previousT, hi = t, fLo = previous;
                for (var i = 0; i < 50; i++)
                {
                    var mid = 0.5 * (lo + hi);
                    var fMid = error(mid);
                    if (System.Math.Sign(fMid) == System.Math.Sign(fLo)) { lo = mid; fLo = fMid; } else hi = mid;
                }
                windows.Add(new Window(0.5 * (lo + hi), WindowKind.InPlane, error(0.5 * (lo + hi))));
            }
            previousT = t;
            previous = value;
        }
        // "Now" only when the exact crossing is within a second of ut, on either side (a 10 degree tolerance said "launch now" a minute early, plan 831; a 0.5 degree one still 3 s early, plan 1489).
        // The window is put at the crossing itself, so the countdown and "launch now" reach zero together.
        var e0 = error(ut);
        var crossing = CrossingWithinOneSecond(error, ut);
        if (crossing is { } root)
            windows.Insert(0, new Window(root, WindowKind.InPlane, error(root)));
        else if (windows.Count == 0)
            windows.Insert(0, new Window(ut, WindowKind.InPlane, e0));
    }

    /// <summary>The time of the sign change of <paramref name="error"/> within a second either side of <paramref name="ut"/>, or null.</summary>
    private static double? CrossingWithinOneSecond(Func<double, double> error, double ut)
    {
        double lo = ut - 1.0, hi = ut + 1.0, fLo = error(lo), fHi = error(hi);
        if (System.Math.Abs(fLo) >= System.Math.PI / 2 || System.Math.Abs(fHi) >= System.Math.PI / 2 || System.Math.Sign(fLo) == System.Math.Sign(fHi))
            return null;
        for (var i = 0; i < 50; i++)
        {
            var mid = 0.5 * (lo + hi);
            var fMid = error(mid);
            if (System.Math.Sign(fMid) == System.Math.Sign(fLo)) { lo = mid; fLo = fMid; } else hi = mid;
        }
        return 0.5 * (lo + hi);
    }

    private static Vec3 Spin(Vec3 v, double angle)
    {
        var c = System.Math.Cos(angle);
        var s = System.Math.Sin(angle);
        return new Vec3(c * v.X - s * v.Y, s * v.X + c * v.Y, v.Z);
    }

    private static double PlaneAngle(Vec3 v, Vec3 node, Vec3 q) => System.Math.Atan2(Vec3.Dot(v, q), Vec3.Dot(v, node));

    private static double Wrap2Pi(double a)
    {
        var r = a % (2.0 * System.Math.PI);
        return r < 0 ? r + 2.0 * System.Math.PI : r;
    }
}
