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
    /// raw opacity by <see cref="Weight"/>, which carries this, so turning the haze up or down is this one number.
    /// </summary>
    public const double Strength = 2.0 / 3.0;

    /// <summary>The haze is thinned toward space: whole below this fraction of the air's depth (plan 379: 0.25, was 0.5, a longer ramp), gone at <see cref="SpaceFadeEnd"/>.</summary>
    public const double SpaceFadeStart = 0.25, SpaceFadeEnd = 1.0;

    /// <summary>How far above the true horizon (the one the planet's curve makes, below the horizontal from up high) the haze colour is looked up, degrees: where the sky meets the far ground.</summary>
    public const double ColourElevationDegrees = 2.0;

    /// <summary>The exponent of the air column's integral is held within this, so a ray along the ground neither overflows nor divides by zero.</summary>
    private const double MaxExponent = 30.0;

    /// <summary>Extinction per metre at sea level for a body; 0 with no air.</summary>
    public static double SeaLevelExtinction(BodyAtmosphereVisual? visual) => visual is null ? 0.0 : SeaLevelExtinctionPerMetre * SysMath.Max(visual.DensityScale, 0.0);

    /// <summary>Scale height of the haze, metres (the same fraction of the air's depth the sky shell uses); 0 with no air.</summary>
    public static double ScaleHeight(BodyAtmosphereVisual? visual) => visual is null ? 0.0 : SysMath.Max(visual.ScaleDepthFraction * visual.OuterAltitudeMetres, 1.0);

    /// <summary>1 inside the air, fading to 0 by the top of it: the haze does not reach space. Plan 379: this multiplies the haze's opacity (see <see cref="Weight"/>), not its extinction: scaling the extinction
    /// made the far ground stay pinned at <see cref="MaxOpacity"/> while the air thinned, then clear within a few kilometres of climb.</summary>
    public static double SpaceFade(double cameraAltitudeMetres, double airDepthMetres)
    {
        if (airDepthMetres <= 0.0)
            return 0.0;
        return 1.0 - SmoothStep(SpaceFadeStart * airDepthMetres, SpaceFadeEnd * airDepthMetres, cameraAltitudeMetres);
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

    /// <summary>The factor on a surface's raw opacity this frame: <see cref="Strength"/> times <see cref="SpaceFade"/>. Whole, smooth and monotonic in the camera's height, so the haze thins steadily on the way up.</summary>
    public static double Weight(double cameraAltitudeMetres, double airDepthMetres) => Strength * SpaceFade(cameraAltitudeMetres, airDepthMetres);

    /// <summary>The drawn opacity of a surface: <see cref="Opacity"/> of its optical depth times <see cref="Weight"/>. The shaders do the same arithmetic.</summary>
    public static double Drawn(double opticalDepth, double cameraAltitudeMetres, double airDepthMetres) => Opacity(opticalDepth) * Weight(cameraAltitudeMetres, airDepthMetres);

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        var t = SysMath.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
