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
    /// True while the craft is landed/crashed, or while periapsis is still at or
    /// below this body's space line. A radial loft that cannot form Kepler
    /// elements falls back to current sea-level altitude.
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
