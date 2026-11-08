// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The constants one atmosphere shell's shader reads (plan 240, moved here by plan 283 so both heads feed their shaders from one place). Radii are in the
/// shell's own space: the body's surface is <see cref="AtmosphereRules.InnerRadiusLocal"/> (0.5), the top of the air
/// <see cref="OuterR"/>. A head converts a camera position to that space by dividing metres from the body centre by twice the body radius.
/// </summary>
/// <param name="InnerR">Surface radius, shell space (0.5).</param>
/// <param name="OuterR">Top of the atmosphere, shell space.</param>
/// <param name="InvWavelength4">1 / wavelength^4 per channel (wavelengths in micrometres), as in O'Neil's model.</param>
/// <param name="KrESun">Rayleigh constant times the sun intensity.</param>
/// <param name="KmESun">Mie constant times the sun intensity.</param>
/// <param name="Kr4PI">Rayleigh constant times 4 pi.</param>
/// <param name="Km4PI">Mie constant times 4 pi.</param>
/// <param name="ScaleDepth">Scale height as a fraction of the shell thickness.</param>
/// <param name="G">Mie asymmetry of the sky.</param>
/// <param name="Samples">Integration steps along the view ray.</param>
/// <param name="Exposure">Tone-map exposure of the sky and the haze.</param>
/// <param name="Absorption">Extra extinction per channel that scatters nothing back (plan 305: a stand-in for the ozone layer's green-yellow absorption), same units as the scattering extinction.</param>
public readonly record struct AtmosphereScatter(
    double InnerR, double OuterR, Vec3 InvWavelength4, double KrESun, double KmESun, double Kr4PI, double Km4PI,
    double ScaleDepth, double G, int Samples, double Exposure, Vec3 Absorption = default);

/// <summary>
/// The atmosphere and sky rules both heads share (plan 283): the shell's size and constants, the CPU port of the shader's sky integral (the sky brightness
/// straight overhead, the colour of the sunlight reaching the camera), the sun's visibility at the horizon and how far the stars fade under a bright
/// sky. Pure functions on numbers; a head draws with them and never decides a colour itself.
/// </summary>
/// <remarks>
/// The model is a single-scattering sky from O'Neil, "Accurate Atmospheric Scattering" (GPU Gems 2 ch. 16), with the project's own choices listed on
/// <see cref="BodyAtmosphereVisual"/> and below. The shaders of both heads (<c>Periapsis/Atmosphere</c> in Unity, <c>atmosphere_shell.gdshader</c> in
/// Godot) are the same integral on the GPU; this class is the CPU twin that the tests check by hand values.
/// </remarks>
public static class AtmosphereRules
{
    /// <summary>Surface radius in shell space. Fixed by the convention of the shader: a unit sphere mesh of radius 0.5 scaled to the body.</summary>
    public const double InnerRadiusLocal = 0.5;

    /// <summary>Tone-map exposure for the sky and the haze. Project choice (plan 240 tuning, against noon and sunset captures together).</summary>
    public const double SkyExposure = 1.2;

    /// <summary>Multiplier on extinction along the view path only (the sun path keeps full extinction), a stand-in for multiple scattering. Project choice.</summary>
    public const double ViewExtinction = 0.3;

    /// <summary>View-path extinction multiplier with the sun at or below the camera's horizon; blends to <see cref="ViewExtinction"/> by about 15 degrees of sun elevation. Project choice.</summary>
    public const double ViewExtinctionLow = 2.0;

    /// <summary>Sine of the sun elevation at which the view-path extinction reaches its high-sun value.</summary>
    public const double ViewExtinctionBlendSin = 0.26;

    /// <summary>Sun halo strength. Project choice (owner review, plan 240).</summary>
    public const double SunHaloIntensity = 6.0;

    /// <summary>Sun halo core sharpness (cosine power). Project choice.</summary>
    public const double SunHaloSharpness = 600.0;

    /// <summary>Steps of the short march to the top of the air along the sun direction.</summary>
    public const int SunSamples = 4;

    /// <summary>How fast the stars fade as the zenith sky brightens: at 10, a zenith brightness of 0.1 already removes them (plan 305: 4 left them at 16 % at 5 km on a clear noon). Project choice.</summary>
    public const double StarFadeStrength = 10.0;

    /// <summary>Width of the sun's fade as it crosses the horizon, degrees of elevation (centred on the horizon). Project choice: a little over the sun's disc.</summary>
    public const double HorizonFadeDegrees = 2.0;

    /// <summary>
    /// Extra green-channel extinction (no scattering back), per shell thickness at sea-level density, scaled by the body's density scale. Plan 305: the green
    /// wavelength that keeps a noon horizon blue-white made a low sun yellow and a high sunset sky olive; real air has an ozone layer absorbing green-yellow, which is
    /// what turns twilight blue-purple and the low sun orange. Project choice, tuned by <c>AtmosphereRules305Tests</c>.
    /// </summary>
    public const double OzoneAbsorptionGreen = 0.8;

    /// <summary>Outer radius over inner radius: the shell's scale relative to the body.</summary>
    /// <param name="radiusMetres">Body radius, metres.</param>
    /// <param name="outerAltitudeMetres">Height of the top of the air, metres.</param>
    public static double ShellRatio(double radiusMetres, double outerAltitudeMetres) =>
        (radiusMetres + outerAltitudeMetres) / radiusMetres;

    /// <summary>The shell constants for a body of <paramref name="radiusMetres"/> with the visual parameters <paramref name="v"/>.</summary>
    public static AtmosphereScatter Settings(BodyAtmosphereVisual v, double radiusMetres)
    {
        var outer = InnerRadiusLocal * ShellRatio(radiusMetres, v.OuterAltitudeMetres);
        var invWl = new Vec3(
            1.0 / SysMath.Pow(v.WavelengthRMicrometres, 4),
            1.0 / SysMath.Pow(v.WavelengthGMicrometres, 4),
            1.0 / SysMath.Pow(v.WavelengthBMicrometres, 4));
        // DensityScale: thin and dense atmospheres scatter less and more than the home body (plan 240 review).
        var kr = v.Kr * v.DensityScale;
        var km = v.Km * v.DensityScale;
        return new AtmosphereScatter(
            InnerRadiusLocal, outer, invWl, kr * v.ESun, km * v.ESun, kr * 4.0 * SysMath.PI, km * 4.0 * SysMath.PI,
            v.ScaleDepthFraction, v.SkyPhaseG, v.Samples, SkyExposure, new Vec3(0.0, OzoneAbsorptionGreen * v.DensityScale, 0.0));
    }

    /// <summary>
    /// Sky brightness straight overhead, 0 (black) to 1 (saturated): the shader's sky integral up from the camera, tone-mapped and averaged over the three
    /// channels. 0 in vacuum or with the camera above the top of the air. Positions are in shell space; the sun direction is a unit vector towards the sun.
    /// </summary>
    public static double ZenithBrightness(Vec3 cameraLocal, Vec3 sunDirLocal, AtmosphereScatter s)
    {
        var camDistance = cameraLocal.Magnitude;
        if (camDistance < 1e-9)
            return 0.0;
        var c = SkyColour(cameraLocal, cameraLocal / camDistance, sunDirLocal, s);
        return SysMath.Clamp((c.X + c.Y + c.Z) / 3.0, 0.0, 1.0);
    }

    /// <summary>
    /// The sky colour along one view direction (no sun halo): the shader's sky integral from the camera to the top of the air (or the ground), tone-mapped,
    /// each channel 0..1 (display value / 255 in the gamma Unity project). Black in vacuum or with the camera above the air. Plan 302: the check that a sun
    /// direction error shows in the sky (88 degrees instead of 70 moved a 45 degree view by levels, not by rounding).
    /// </summary>
    /// <param name="cameraLocal">Camera position in shell space.</param>
    /// <param name="viewDirUnit">Unit view direction.</param>
    /// <param name="sunDirLocal">Unit direction towards the sun in shell space.</param>
    public static Vec3 SkyColour(Vec3 cameraLocal, Vec3 viewDirUnit, Vec3 sunDirLocal, AtmosphereScatter s)
    {
        var dir = viewDirUnit;
        if (!RaySphere(cameraLocal, dir, s.OuterR, out var outerNear, out var outerFar))
            return Vec3.Zero;
        var tStart = SysMath.Max(outerNear, 0.0);
        var tEnd = outerFar;
        // A view that meets the surface ends there; straight up never does.
        if (RaySphere(cameraLocal, dir, s.InnerR, out var innerNear, out _) && innerNear > tStart)
            tEnd = SysMath.Min(tEnd, innerNear);
        if (tEnd <= tStart)
            return Vec3.Zero;

        var c = InScatter(cameraLocal, dir, tStart, tEnd, sunDirLocal, s);
        return new Vec3(1.0 - SysMath.Exp(-s.Exposure * c.X), 1.0 - SysMath.Exp(-s.Exposure * c.Y), 1.0 - SysMath.Exp(-s.Exposure * c.Z));
    }

    /// <summary>
    /// Colour of the direct sunlight reaching the camera through the air, normalised so the brightest channel is 1 (white with the camera above the air or
    /// in vacuum). Tints the sun's disc so a low sun is orange like its halo. Black when the sun is fully extinguished.
    /// </summary>
    public static Vec3 SunlightColour(Vec3 cameraLocal, Vec3 sunDirLocal, AtmosphereScatter s)
    {
        if (cameraLocal.SqrMagnitude >= s.OuterR * s.OuterR)
            return new Vec3(1, 1, 1);
        var extinction = Extinction(s);
        var depth = SunDepth(cameraLocal, sunDirLocal, s);
        var t = ExpComponents(extinction * -depth);
        var max = SysMath.Max(t.X, SysMath.Max(t.Y, t.Z));
        return max > 1e-6 ? new Vec3(t.X / max, t.Y / max, t.Z / max) : Vec3.Zero;
    }

    /// <summary>Plan 480: the sunlight's green share (<see cref="SunlightColour"/>, brightest channel 1) at and above which the light is left white, and at and below which it takes the sunlight colour whole.</summary>
    public const double LightTintNoneGreen = 0.85, LightTintFullGreen = 0.35;

    /// <summary>
    /// Plan 480: the colour of the sun's light for everything it lights (the sea's glint, the ground, the craft): white while the sun is high, the <see cref="SunlightColour"/> of the disc as it sinks.
    /// The model's colour is strongly red well before sunset (green 0.75 at a mid-morning sun, 0.22 at 3 degrees), while the sky overhead stays a bright blue; applied whole at every height it
    /// turned the grass olive and the concrete tan in the morning, so it fades in between the two green shares above. A project choice.
    /// </summary>
    public static Vec3 LightTint(Vec3 sunlight)
    {
        var t = SysMath.Clamp((LightTintNoneGreen - sunlight.Y) / (LightTintNoneGreen - LightTintFullGreen), 0.0, 1.0);
        var w = t * t * (3.0 - 2.0 * t);
        return new Vec3(1.0 + (sunlight.X - 1.0) * w, 1.0 + (sunlight.Y - 1.0) * w, 1.0 + (sunlight.Z - 1.0) * w);
    }

    /// <summary>
    /// How much of the sun the camera can see past the planet, 0..1: the light's strength at the horizon. <paramref name="sunElevationRadians"/> is the sun's
    /// elevation above the local horizontal; <paramref name="horizonDipRadians"/> how far below horizontal the true horizon lies at this height.
    /// </summary>
    public static double SunVisibility(double sunElevationRadians, double horizonDipRadians)
    {
        var aboveHorizonDegrees = (sunElevationRadians + horizonDipRadians) * 180.0 / SysMath.PI;
        return SysMath.Clamp(aboveHorizonDegrees / HorizonFadeDegrees + 0.5, 0.0, 1.0);
    }

    /// <summary>[H] Plan 1491: the share of the flat ambient light that is left with no sun on the craft (night, a planet's or moon's shadow). Chosen, not read from data: dark enough that a pale part (the Mk16 canopy) is dark at night, light enough that a part is still legible.</summary>
    public const double NightAmbientShare = 0.18;

    /// <summary>Plan 1491: the energy of the flight scene's flat ambient light for a sun level (<see cref="SunVisibility(double, double)"/>, 0..1): full in daylight, <see cref="NightAmbientShare"/> with no sun, linear between.</summary>
    public static double AmbientEnergy(double sunLevel) => NightAmbientShare + (1.0 - NightAmbientShare) * SysMath.Clamp(sunLevel, 0.0, 1.0);

    /// <summary>The same, from the radial up direction (unit), the unit direction to the sun, the body radius and the distance from its centre.</summary>
    public static double SunVisibility(Vec3 upUnit, Vec3 towardsSunUnit, double radiusMetres, double distanceFromCentreMetres)
    {
        var elevation = SysMath.Asin(SysMath.Clamp(Vec3.Dot(upUnit, towardsSunUnit), -1.0, 1.0));
        var dip = SysMath.Acos(SysMath.Clamp(radiusMetres / SysMath.Max(distanceFromCentreMetres, radiusMetres), -1.0, 1.0));
        return SunVisibility(elevation, dip);
    }

    /// <summary>
    /// Plan 1576: the sun light's level from the craft's dominant body. When that body is the star itself (a transfer between planets) the craft is never
    /// behind it, so the horizon term (which reads the star as a planet the sun is below: up points away from the sun, elevation -90 degrees) is skipped and the
    /// light is full; any other body takes <see cref="SunVisibility(Vec3, Vec3, double, double)"/>.
    /// </summary>
    public static double SunLightLevel(bool focusIsStar, Vec3 upUnit, Vec3 towardsSunUnit, double radiusMetres, double distanceFromCentreMetres)
        => focusIsStar ? 1.0 : SunVisibility(upUnit, towardsSunUnit, radiusMetres, distanceFromCentreMetres);

    /// <summary>Star brightness (the sky background's exposure) for a zenith sky brightness: 1 in vacuum, faded to 0 under a bright sky.</summary>
    public static double StarExposure(double zenithBrightness) =>
        SysMath.Clamp(1.0 - StarFadeStrength * SysMath.Clamp(zenithBrightness, 0.0, 1.0), 0.0, 1.0);

    // ---- the integral, a CPU twin of AtmosphereScatter.cginc ---------------------------------------------------------------------------------

    private static Vec3 InScatter(Vec3 origin, Vec3 dir, double tStart, double tEnd, Vec3 sunDir, AtmosphereScatter s)
    {
        // Mirrors AtmInScatterT: running view optical depth, a short march only towards the sun.
        var n = SysMath.Max(s.Samples, 1);
        var stepLength = (tEnd - tStart) / n;
        var thickness = s.OuterR - s.InnerR;
        var scaledStep = stepLength / thickness;
        var extinction = Extinction(s);

        var samplePoint = origin + dir * (tStart + stepLength * 0.5);
        var stepRay = dir * stepLength;
        var frontColour = Vec3.Zero;
        var viewDepth = 0.0;
        // Mirrors AtmEffectiveViewExtinction.
        var sinElevation = Vec3.Dot((origin + dir * tStart).Normalized, sunDir);
        var viewExtinction = Lerp(ViewExtinctionLow, ViewExtinction, SmoothStep01(SysMath.Clamp(sinElevation / ViewExtinctionBlendSin, 0.0, 1.0)));

        for (var i = 0; i < n; i++)
        {
            var density = Density(samplePoint.Magnitude, s);
            viewDepth += density * scaledStep * 0.5;
            var shadowed = RaySphere(samplePoint, sunDir, s.InnerR, out _, out var s1) && s1 > 0.0;
            if (!shadowed)
            {
                var sunDepth = SunDepth(samplePoint, sunDir, s);
                var attenuate = ExpComponents(extinction * -(sunDepth + viewDepth * viewExtinction));
                frontColour += attenuate * (density * scaledStep);
            }
            viewDepth += density * scaledStep * 0.5;
            samplePoint += stepRay;
        }

        var cosTheta = Vec3.Dot(sunDir, -dir);
        var rayleighPhase = 0.75 * (1.0 + cosTheta * cosTheta);
        var miePhase = MiePhase(cosTheta, s.G);
        var phase = s.InvWavelength4 * (s.KrESun * rayleighPhase) + new Vec3(s.KmESun * miePhase, s.KmESun * miePhase, s.KmESun * miePhase);
        return new Vec3(frontColour.X * phase.X, frontColour.Y * phase.Y, frontColour.Z * phase.Z);
    }

    /// <summary>Ray against a sphere about the origin; <paramref name="rd"/> is a unit vector. The roots may be negative (behind the origin).</summary>
    private static bool RaySphere(Vec3 ro, Vec3 rd, double radius, out double t0, out double t1)
    {
        var b = Vec3.Dot(ro, rd);
        var c = Vec3.Dot(ro, ro) - radius * radius;
        var disc = b * b - c;
        if (disc < 0.0)
        {
            t0 = 0.0;
            t1 = 0.0;
            return false;
        }
        var root = SysMath.Sqrt(disc);
        t0 = -b - root;
        t1 = -b + root;
        return true;
    }

    /// <summary>Mirrors AtmSunDepth: optical depth, in shell thicknesses, to the top of the air along the sun direction, by a short march.</summary>
    private static double SunDepth(Vec3 pos, Vec3 sunDir, AtmosphereScatter s)
    {
        if (!RaySphere(pos, sunDir, s.OuterR, out _, out var t1) || t1 <= 0.0)
            return 0.0;
        var stepLength = t1 / SunSamples;
        var depth = 0.0;
        for (var j = 0; j < SunSamples; j++)
            depth += Density((pos + sunDir * (stepLength * (j + 0.5))).Magnitude, s);
        return depth * stepLength / (s.OuterR - s.InnerR);
    }

    private static double Density(double height, AtmosphereScatter s)
    {
        var thickness = s.OuterR - s.InnerR;
        return SysMath.Exp(-(height - s.InnerR) / (s.ScaleDepth * thickness));
    }

    private static double MiePhase(double cosTheta, double g)
    {
        var g2 = g * g;
        var denom = SysMath.Max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4);
        return 1.5 * ((1.0 - g2) / (2.0 + g2)) * (1.0 + cosTheta * cosTheta) / SysMath.Pow(denom, 1.5);
    }

    /// <summary>Per-channel extinction per shell thickness at sea-level density: Rayleigh, Mie and the absorption. Mirrors the shader's <c>extinction</c>.</summary>
    private static Vec3 Extinction(AtmosphereScatter s) =>
        s.InvWavelength4 * s.Kr4PI + new Vec3(s.Km4PI, s.Km4PI, s.Km4PI) + s.Absorption;

    private static Vec3 ExpComponents(Vec3 v) => new(SysMath.Exp(v.X), SysMath.Exp(v.Y), SysMath.Exp(v.Z));

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStep01(double t) => t * t * (3.0 - 2.0 * t);
}
