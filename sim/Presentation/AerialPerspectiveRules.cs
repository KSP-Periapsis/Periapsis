// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 351: distance haze (aerial perspective) over ground seen through air. The air is not transparent: a far hill is paler and bluer than the same hill near, by a single-scattering
/// amount that is the sky's own colour in that direction. Both heads draw it from these rules. The model is an exponential air column: extinction per metre falls with height as
/// <c>k0 * exp(-height / H)</c>, <c>k0</c> from the body's density scale and <c>H</c> the body's scale height (<see cref="BodyAtmosphereVisual.ScaleDepthFraction"/> of the air's depth), so the haze
/// thins with altitude and an airless body has none. A view ray's optical depth is the integral of that along the ray, which for a straight ray has a closed form. The colour of the haze is the
/// sky colour toward the horizon (<see cref="AtmosphereRules.SkyColour"/>), which follows the sun's angle by itself: a bluish-white noon, an orange evening, dark at night.
/// </summary>
/// <remarks>The numbers are project choices tuned by eye on the home body (a clear day: a hill 10 km away loses about a quarter of its contrast, 40 km about two thirds).</remarks>
public static class AerialPerspectiveRules
{
    /// <summary>Extinction per metre at sea level on a body with density scale 1 (the home body). 10 km of level view: 23 % haze, 40 km: 65 %. Project choice.</summary>
    public const double SeaLevelExtinctionPerMetre = 2.6e-5;

    /// <summary>The most a surface is ever covered by haze (1 would make a far horizon pure sky colour and lose the coast there). Project choice.</summary>
    public const double MaxOpacity = 0.7;

    /// <summary>
    /// Plan 379: the one strength knob, the share of the plan-351 haze that is drawn (2/3: the owner found the original a bit thick). Every surface that is hazed (terrain, water, the far globe) multiplies its
    /// raw opacity by this, so turning the haze up or down is this one number.
    /// </summary>
    public const double Strength = 2.0 / 3.0;

    /// <summary>Plan 389: the camera's height range over which the haze's COLOUR changes from the camera's own sky colour (on the ground) to a noon sky colour with the sun's side taken per surface point (from space): a quarter of the air's depth to its top. It does not touch the opacity, which comes from the air the view ray crosses.</summary>
    public const double SpaceFadeStart = 0.25, SpaceFadeEnd = 1.0;

    /// <summary>Plan 389: segments the air path is cut into (the shaders use the same count).</summary>
    public const int PathSegments = 8;

    /// <summary>How far above the true horizon (the one the planet's curve makes, below the horizontal from up high) the haze colour is looked up, degrees: where the sky meets the far ground.</summary>
    public const double ColourElevationDegrees = 2.0;

    /// <summary>The exponent of the air column's integral is held within this, so a ray along the ground neither overflows nor divides by zero.</summary>
    private const double MaxExponent = 30.0;

    /// <summary>Extinction per metre at sea level for a body; 0 with no air.</summary>
    public static double SeaLevelExtinction(BodyAtmosphereVisual? visual) => visual is null ? 0.0 : SeaLevelExtinctionPerMetre * SysMath.Max(visual.DensityScale, 0.0);

    /// <summary>Scale height of the haze, metres (the same fraction of the air's depth the sky shell uses); 0 with no air.</summary>
    public static double ScaleHeight(BodyAtmosphereVisual? visual) => visual is null ? 0.0 : SysMath.Max(visual.ScaleDepthFraction * visual.OuterAltitudeMetres, 1.0);

    /// <summary>
    /// Plan 389: 0 inside the air, rising smoothly to 1 at the top of it and above. Only the haze colour uses it (ground: the camera's own sky colour, space: a noon colour lit per surface point; see the shader chunk).
    /// Plan 379 multiplied the haze's opacity by 1 minus this, which made the planet go fully clear from 60 km up although a view ray from there still crosses the whole air column.
    /// </summary>
    public static double SpaceFraction(double cameraAltitudeMetres, double airDepthMetres)
    {
        if (airDepthMetres <= 0.0)
            return 1.0;
        return SmoothStep(SpaceFadeStart * airDepthMetres, SpaceFadeEnd * airDepthMetres, cameraAltitudeMetres);
    }

    /// <summary>
    /// Optical depth along a straight view ray: from the camera at <paramref name="cameraAltitudeMetres"/> over sea level, to a point <paramref name="distanceMetres"/> away whose direction has sine of elevation
    /// <paramref name="sinElevation"/> (negative looking down). <c>k0 * integral of exp(-h / H) ds</c> with <c>h = camera altitude + s * sinElevation</c>.
    /// </summary>
    public static double OpticalDepth(double seaLevelExtinction, double scaleHeightMetres, double cameraAltitudeMetres, double sinElevation, double distanceMetres)
    {
        if (seaLevelExtinction <= 0.0 || scaleHeightMetres <= 0.0 || distanceMetres <= 0.0)
            return 0.0;
        var x = SysMath.Clamp(sinElevation * distanceMetres / scaleHeightMetres, -MaxExponent, MaxExponent);
        // (1 - exp(-x)) / x, 1 at x = 0.
        var f = SysMath.Abs(x) < 1e-3 ? 1.0 - 0.5 * x : (1.0 - SysMath.Exp(-x)) / x;
        return seaLevelExtinction * SysMath.Exp(-SysMath.Min(cameraAltitudeMetres, 50.0 * scaleHeightMetres) / scaleHeightMetres) * distanceMetres * f;
    }

    /// <summary>The share of a surface's colour replaced by haze (0 to <see cref="MaxOpacity"/>) for an optical depth.</summary>
    public static double Opacity(double opticalDepth) => SysMath.Min(1.0 - SysMath.Exp(-SysMath.Max(opticalDepth, 0.0)), MaxOpacity);

    /// <summary>The drawn opacity of a surface: <see cref="Opacity"/> of its optical depth times <see cref="Strength"/>. The shaders do the same arithmetic.</summary>
    public static double Drawn(double opticalDepth) => Opacity(opticalDepth) * Strength;

    /// <summary>
    /// Plan 389: optical depth of the air a straight view ray really crosses, on a spherical body. The camera is <paramref name="cameraAltitudeMetres"/> over the surface of a body of radius <paramref name="bodyRadiusMetres"/>;
    /// <paramref name="cosToUp"/> is the cosine between the ray and the local up at the camera (negative looking down) and <paramref name="distanceMetres"/> the length of the ray (to the surface it hits, or any length). The ray
    /// is clipped to the air shell (radius body + <paramref name="airDepthMetres"/>): from space the segment starts where it enters the shell, not at the camera. The segment is cut into <see cref="PathSegments"/> pieces, in each of which
    /// the height is taken as linear, so the integral of <c>exp(-h/H)</c> is closed form. The shaders do the same arithmetic.
    /// </summary>
    public static double AirPathOpticalDepth(
        double seaLevelExtinction, double scaleHeightMetres, double bodyRadiusMetres, double airDepthMetres, double cameraAltitudeMetres, double cosToUp, double distanceMetres)
    {
        if (seaLevelExtinction <= 0.0 || scaleHeightMetres <= 0.0 || distanceMetres < 1.0 || airDepthMetres <= 0.0 || bodyRadiusMetres <= 0.0)
            return 0.0;
        var rc = bodyRadiusMetres + cameraAltitudeMetres;
        var b = rc * cosToUp;
        // Ro^2 - Rc^2 written as a product: no cancellation between two huge squares.
        var x = (airDepthMetres - cameraAltitudeMetres) * (2.0 * bodyRadiusMetres + airDepthMetres + cameraAltitudeMetres);
        var disc = b * b + x;
        if (disc <= 0.0)
            return 0.0;
        var sq = SysMath.Sqrt(disc);
        double t0, t1;
        if (x >= 0.0)
        {
            t0 = 0.0;
            t1 = b >= 0.0 ? x / (b + sq) : sq - b;
        }
        else
        {
            if (b >= 0.0)
                return 0.0;
            t0 = -x / (sq - b);
            t1 = sq - b;
        }
        var end = SysMath.Min(t1, distanceMetres);
        if (end <= t0)
            return 0.0;
        var step = (end - t0) / PathSegments;
        var t = t0;
        var h0 = HeightAt(cameraAltitudeMetres, rc, b, t);
        var e0 = SysMath.Exp(-h0 / scaleHeightMetres);
        var sum = 0.0;
        for (var i = 0; i < PathSegments; i++)
        {
            t += step;
            var h1 = HeightAt(cameraAltitudeMetres, rc, b, t);
            var e1 = SysMath.Exp(-h1 / scaleHeightMetres);
            var dh = (h1 - h0) / scaleHeightMetres;
            sum += SysMath.Abs(dh) < 1e-3 ? 0.5 * (e0 + e1) * step : step * (e0 - e1) / dh;
            h0 = h1;
            e0 = e1;
        }
        return seaLevelExtinction * sum;
    }

    /// <summary>Height over the surface at distance t along the ray, computed without subtracting two large radii: (r^2 - rc^2) / (r + rc).</summary>
    private static double HeightAt(double cameraAltitude, double rc, double b, double t)
    {
        var d2 = 2.0 * t * b + t * t;
        var r = SysMath.Sqrt(SysMath.Max(rc * rc + d2, 0.0));
        return cameraAltitude + d2 / (r + rc);
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        var t = SysMath.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
