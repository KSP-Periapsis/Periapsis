// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Bodies;

/// <summary>
/// Per-body parameters for the atmosphere shell (plan 240, docs/16 §9). The wavelength triple is decoded from the
/// install (docs/16 §9.3, <c>[P]</c> meaning). Every other value is a <b>project choice</b>, taken from the published
/// single-scattering defaults (O'Neil, GPU Gems 2 ch. 16), and is marked as such on its property. None of them is
/// read from the install (docs/16 §9.2: the shared material's saved values are stale).
/// </summary>
/// <remarks>
/// <b>Outer radius.</b> The files hold no visual outer radius (docs/16 §9.1). <see cref="OuterAltitudeMetres"/> is the
/// physics <c>atmTop</c> (docs/16 §3.3), so the shell matches the atmosphere the flight model uses.
/// <b>Not used:</b> the second per-body colour on <c>CelestialBody</c> (docs/16 §9.4), which also appears on airless
/// bodies, and the <c>+252</c> factor on Duna (docs/16 §9.3, meaning <c>[H]</c>).
/// </remarks>
public sealed record BodyAtmosphereVisual
{
    /// <summary>
    /// Wavelengths (µm, R, G, B) used when the decoded triple is all zero (docs/16 §9.3 directs a project-chosen value
    /// for the home body). Project choice: 0.68 / 0.59 / 0.44 (plan 305: green was 0.55, which leaned the noon horizon teal; the low sun's green is now taken out by the ozone absorption, <see cref="Periapsis.Sim.Presentation.AtmosphereRules.OzoneAbsorptionGreen"/>). The published sample's
    /// 0.650 / 0.570 / 0.475 kept green too close to red, so a low sun went yellow rather than orange (plan 240 tuning).
    /// </summary>
    public static readonly (double R, double G, double B) FallbackWavelengthsMicrometres = (0.68, 0.59, 0.44);

    /// <summary>Red-channel wavelength, µm. Decoded from the install, or the fallback when the stored triple is zero.</summary>
    public double WavelengthRMicrometres { get; init; }

    /// <summary>Green-channel wavelength, µm. Decoded from the install, or the fallback when the stored triple is zero.</summary>
    public double WavelengthGMicrometres { get; init; }

    /// <summary>Blue-channel wavelength, µm. Decoded from the install, or the fallback when the stored triple is zero.</summary>
    public double WavelengthBMicrometres { get; init; }

    /// <summary>
    /// True when the decoded triple was all zero and the published fallback was used instead (the home body's case,
    /// docs/16 §9.3). A caller can report which bodies took the fallback.
    /// </summary>
    public bool UsedFallbackWavelengths { get; init; }

    /// <summary>
    /// Outer radius above the surface, metres. Equal to the physics <c>atmTop</c> (docs/16 §3.3). Always greater than
    /// zero. Project choice of source, not a decoded value.
    /// </summary>
    public double OuterAltitudeMetres { get; init; }

    /// <summary>
    /// Scale depth as a fraction of the shell thickness. Project choice: 0.12 (8.4 km on a 70 km shell, Earth-like). The
    /// published 0.25 made a low sun's path too short against a high sun's for any sunset colour (plan 240 tuning); the
    /// sun-path depth is now marched, so the published polynomial's 0.25-only fit no longer applies.
    /// </summary>
    public double ScaleDepthFraction { get; init; } = 0.12;

    /// <summary>
    /// Rayleigh scattering constant Kr. Project choice: 0.02, eight times the published default. At 0.0025 a low sun lost
    /// too little blue over its path and the sunset sky stayed blue-grey with a white glare (owner report, plan 240).
    /// Tuned together with the exposure and the view-path extinction in <c>AtmosphereShell.ScatterSettings</c>, which keep
    /// the noon sky blue.
    /// </summary>
    public double Kr { get; init; } = 0.02;

    /// <summary>Mie scattering constant Km. Project choice: 0.0005, half the published default, so the sun glare does not saturate white.</summary>
    public double Km { get; init; } = 0.0005;

    /// <summary>
    /// Sun intensity ESun. Project choice: 10, the constant the stored data holds (docs/16 §9.3, <c>+208</c>), used as a
    /// starting value and tuned in the Editor. Its meaning is <c>[H]</c>.
    /// </summary>
    public double ESun { get; init; } = 10.0;

    /// <summary>Phase asymmetry g for the sky (Mie). Project choice: −0.85 (published −0.95 gave a glare too tight and too white).</summary>
    public double SkyPhaseG { get; init; } = -0.85;

    /// <summary>Phase asymmetry g for haze along terrain (Mie). Project choice: −0.75. Used only by plan 240 block 4.</summary>
    public double HazePhaseG { get; init; } = -0.75;

    /// <summary>Samples along the view ray. Project choice: 5.</summary>
    public int Samples { get; init; } = 5;

    /// <summary>
    /// Multiplier on Kr and Km for this body (1 when the sea-level pressure is unknown). See <see cref="DensityScaleFor"/>.
    /// </summary>
    public double DensityScale { get; init; } = 1.0;

    /// <summary>Reference sea-level pressure, kPa, of the atmosphere the published defaults are tuned on. Project choice.</summary>
    public const double ReferencePressureKPa = 101.325;

    /// <summary>
    /// Reference shell thickness, metres: the home body's <c>atmTop</c> (docs/16 §3.3), where Kr/Km and the exposure were
    /// tuned (plan 240). Project choice.
    /// </summary>
    public const double ReferenceThicknessMetres = 70000.0;

    /// <summary>Clamp on <see cref="DensityScale"/>. Project choice: keeps very thin skies visible and very dense ones from washing out. Plan 305 raised the floor from 0.05 to 0.15: at 0.05 the thin-air body's limb peaked at 18 % of the home body's, at 0.15 at 44 %, still tinted rather than white.</summary>
    public const double MinDensityScale = 0.15, MaxDensityScale = 2.0;

    /// <summary>
    /// The published model measures optical depth in units of the shell thickness, so with one Kr every body scatters as
    /// strongly as the home body whatever its air. Real optical depth goes with density times path length, so the
    /// scale is (sea-level pressure / reference) x (shell thickness / reference), pressure standing in for density,
    /// clamped to [<see cref="MinDensityScale"/>, <see cref="MaxDensityScale"/>]. Project choice (plan 240 review: a
    /// thin-air body's limb saturated to white instead of showing its tint).
    /// </summary>
    public static double DensityScaleFor(double seaLevelPressureKPa, double outerAltitudeMetres)
    {
        if (!double.IsFinite(seaLevelPressureKPa) || seaLevelPressureKPa <= 0 || !double.IsFinite(outerAltitudeMetres) || outerAltitudeMetres <= 0)
            return 1.0;
        var scale = seaLevelPressureKPa / ReferencePressureKPa * (outerAltitudeMetres / ReferenceThicknessMetres);
        return System.Math.Clamp(scale, MinDensityScale, MaxDensityScale);
    }

    /// <summary>
    /// Builds the visual parameters for one body.
    /// </summary>
    /// <param name="wavelengthRMicrometres">Decoded red-channel wavelength, µm (docs/16 §9.3).</param>
    /// <param name="wavelengthGMicrometres">Decoded green-channel wavelength, µm.</param>
    /// <param name="wavelengthBMicrometres">Decoded blue-channel wavelength, µm.</param>
    /// <param name="outerAltitudeMetres">The body's <c>atmTop</c>, metres above the surface. Must be greater than zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">The outer altitude is not positive, or a wavelength is not finite and positive when set.</exception>
    public static BodyAtmosphereVisual Create(
        double wavelengthRMicrometres, double wavelengthGMicrometres, double wavelengthBMicrometres,
        double outerAltitudeMetres)
    {
        if (!double.IsFinite(outerAltitudeMetres) || outerAltitudeMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(outerAltitudeMetres), "The outer altitude must be greater than zero.");

        bool allZero =
            System.Math.Abs(wavelengthRMicrometres) < 1e-6 &&
            System.Math.Abs(wavelengthGMicrometres) < 1e-6 &&
            System.Math.Abs(wavelengthBMicrometres) < 1e-6;
        if (allZero)
        {
            return new BodyAtmosphereVisual
            {
                WavelengthRMicrometres = FallbackWavelengthsMicrometres.R,
                WavelengthGMicrometres = FallbackWavelengthsMicrometres.G,
                WavelengthBMicrometres = FallbackWavelengthsMicrometres.B,
                UsedFallbackWavelengths = true,
                OuterAltitudeMetres = outerAltitudeMetres,
            };
        }

        RequirePositiveWavelength(wavelengthRMicrometres, nameof(wavelengthRMicrometres));
        RequirePositiveWavelength(wavelengthGMicrometres, nameof(wavelengthGMicrometres));
        RequirePositiveWavelength(wavelengthBMicrometres, nameof(wavelengthBMicrometres));

        return new BodyAtmosphereVisual
        {
            WavelengthRMicrometres = wavelengthRMicrometres,
            WavelengthGMicrometres = wavelengthGMicrometres,
            WavelengthBMicrometres = wavelengthBMicrometres,
            UsedFallbackWavelengths = false,
            OuterAltitudeMetres = outerAltitudeMetres,
        };
    }

    private static void RequirePositiveWavelength(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name, "A set wavelength must be finite and greater than zero.");
    }
}
