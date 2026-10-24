// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Per-body "space" altitude. Atmosphere-bearing bodies use catalogue
/// <c>atmTop</c>. Bodies smaller than the home-body scale (airless moons)
/// use 20 km. The home body and other planet-scale worlds keep 70 km —
/// including when they have a parent star. Do not use <c>ParentId</c> to
/// detect moons: every planet except the star has a parent.
/// </summary>
public static class SpaceBoundary
{
    /// <summary>Space altitude for planet-scale bodies when no <c>atmTop</c> is set.</summary>
    public const double DefaultAltitudeMetres = 70_000;

    /// <summary>Space altitude for small airless moons (no <c>atmTop</c>).</summary>
    public const double AirlessMoonAltitudeMetres = 20_000;

    /// <summary>
    /// Radius below which a body without <c>atmTop</c> is treated as a moon
    /// (20 km line). Home body is 600 km; the major moon is 200 km.
    /// </summary>
    public const double MoonScaleRadiusMetres = 400_000;

    /// <summary>
    /// Space altitude above the equatorial / sea-level datum.
    /// <c>atmTop</c> always wins — including on moons that have an atmosphere.
    /// Without it: radius &lt; 400 km → 20 km, else 70 km.
    /// </summary>
    public static double AltitudeMetres(BodyRecord body)
    {
        if (body.AtmosphereTopAltitude is double top && top >= 0)
            return top;
        if (body.EquatorialRadius is double radius && radius > 0 && radius < MoonScaleRadiusMetres)
            return AirlessMoonAltitudeMetres;
        return DefaultAltitudeMetres;
    }

    /// <summary>
    /// Plan 602: the altitude (m above sea level) from which a rails rate is allowed on <paramref name="body"/>, from the body's own
    /// install limits (<see cref="BodyRecord.WarpAltitudeLimits"/>, one per rate of the ladder 1, 5, 10, 50, 100, 1000, 10000, 100000);
    /// a ladder rate takes the limit of the smallest of those rates that is at least as large. A body without limits (a synthetic one)
    /// uses its <see cref="AltitudeMetres"/> for every rails rate.
    /// </summary>
    public static double WarpAltitudeLimitMetres(BodyRecord body, double rate)
    {
        if (body.WarpAltitudeLimits is not { Length: > 0 } limits)
            return AltitudeMetres(body);
        int index = rate <= 5.0 ? 1 : rate <= 10.0 ? 2 : rate <= 50.0 ? 3 : rate <= 100.0 ? 4 : rate <= 1000.0 ? 5 : rate <= 10000.0 ? 6 : 7;
        return limits[System.Math.Min(index, limits.Length - 1)];
    }

    /// <summary>Plan 602: true when <paramref name="rate"/> (a rails rate) is allowed at <paramref name="altitudeMetres"/> above sea level on <paramref name="body"/>.</summary>
    public static bool WarpAllowedAt(BodyRecord body, double rate, double altitudeMetres)
    {
        // Plan 631: on-rails warp is never allowed inside an atmosphere (below its top), whatever the per-body list says (plan 602 had dropped this rule).
        if (body.AtmosphereTopAltitude is > 0 and var atmosphereTop && altitudeMetres < atmosphereTop)
            return false;
        var limit = WarpAltitudeLimitMetres(body, rate);
        return body.WarpAltitudeLimits is { Length: > 0 } ? altitudeMetres >= limit : altitudeMetres > limit;
    }

    /// <summary>
    /// Plan 416: how many space lines high the surface frame can still be chosen. Above that the vessel is in space whatever its periapsis says.
    /// </summary>
    public const double SurfaceFrameCeilingFactor = 4.0;

    /// <summary>The altitude above the equatorial datum beyond which the automatic view is never the surface one (Plan 416).</summary>
    public static double SurfaceFrameCeilingMetres(BodyRecord body) => AltitudeMetres(body) * SurfaceFrameCeilingFactor;

    /// <summary>
    /// True while the craft is landed/crashed, or while periapsis is still at or
    /// below this body's space line. A radial loft that cannot form Kepler
    /// elements falls back to current sea-level altitude.
    /// <para>
    /// <b>Plan 416: not at any height.</b> Periapsis alone chose the frame, so a small retrograde burn on a transfer, halfway to the moon and 6,000 km up, that lowered
    /// the periapsis through the 70 km line switched the automatic view to Surface. The surface frame subtracts the body's spin (<c>w x r</c>, 1,900 m/s that far out,
    /// more than the orbital speed), so prograde, retrograde and the hold swung about 96 degrees, and back as the periapsis wavered about the line. The frame is
    /// the surface one only inside <see cref="SurfaceFrameCeilingMetres"/>.
    /// </para>
    /// </summary>
    public static bool UseRadialCameraUp(
        BodyRecord body,
        StateVector relative,
        bool landedOrCrashed)
    {
        if (landedOrCrashed)
            return true;
        if (body.EquatorialRadius is not double radius || radius <= 0)
            return false;
        if (relative.Position.Magnitude - radius > SurfaceFrameCeilingMetres(body))
            return false;
        if (TryPeriapsisAltitude(body, relative, out var peAlt))
            return peAlt <= AltitudeMetres(body);
        return relative.Position.Magnitude - radius <= AltitudeMetres(body);
    }

    private static bool TryPeriapsisAltitude(
        BodyRecord body, StateVector relative, out double periapsisAltitudeMetres)
    {
        periapsisAltitudeMetres = 0;
        if (body.Mu <= 0 || relative.Position.SqrMagnitude == 0 || relative.Velocity.SqrMagnitude == 0)
            return false;
        if (Vec3.Cross(relative.Position, relative.Velocity).SqrMagnitude == 0)
            return false;
        if (body.EquatorialRadius is not double radius || radius <= 0)
            return false;

        try
        {
            var el = TwoBody.ElementsFromState(body.Mu, relative);
            periapsisAltitudeMetres = TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity) - radius;
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
