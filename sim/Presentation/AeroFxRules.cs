// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Physics;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>What the air around a craft shows (plans 610 and 646): condensation (the short white collars behind a craft's sharpest steps, transonic only) and plasma (the glowing sheet of re-entry), each 0..1.</summary>
/// <param name="Condensation">Collar strength, 0 = none.</param>
/// <param name="Plasma">Plasma intensity, 0 = none. This is the value a plasma-blackout option reads (plan 646).</param>
/// <param name="Orange">0 = the Mach number is below the install's thermal band, 1 = past it (the plasma's strength is scaled by it).</param>
/// <param name="Warmth">The plasma's colour by air density: 0 = violet (thin upper air), 1 = orange (deeper down).</param>
public readonly record struct AeroFxLevels(double Condensation, double Plasma, double Orange, double Warmth = 1.0)
{
    /// <summary>True when nothing is drawn.</summary>
    public bool IsNone => Condensation <= 0.003 && Plasma <= 0.003;
}

/// <summary>
/// The look of the air effects around a craft in the atmosphere (plans 610 and 646, cosmetic only). The shape of the law comes from the install's <c>Physics.cfg</c>
/// <c>aeroFX*</c> keys (<see cref="PhysicsConfig.AeroFxVelocityExponent"/>, the two-term density sum, the Mach band the plasma comes in over, the density where
/// the white fades and where the whole effect thins out); the collar band, the plasma gain and the density-to-colour mapping are project-chosen [H]
/// (the original's exact formula is not in data). The effects are independent of the per-part heat tint (plan 265):
/// the tint is the part's own temperature over its limit, the plasma is the air's, so a part that glows under it adds to the plasma rather than repeating it.
/// </summary>
public static class AeroFxRules
{
    /// <summary>[H] Gain on the data-driven strength, picked so a steep re-entry (5 km/s at 30 km) saturates and 2.5 km/s at 20 km is a faint sheath.</summary>
    public const double Gain = 4.0;

    /// <summary>[H] Speed unit the strength's speed term is taken in, m/s.</summary>
    public const double SpeedUnit = 1000.0;

    /// <summary>The effect's strength before the white/orange split: <c>gain * (v/unit)^e * (s1 d^e1 + s2 d^e2)</c>, thinned where the air is near the atmosphere's edge.</summary>
    public static double Strength(PhysicsConfig? config, double speed, double density)
    {
        if (speed <= 0 || density <= 0)
            return 0;
        var e = config?.AeroFxVelocityExponent ?? 3.5;
        var s1 = config?.AeroFxDensityScalar1 ?? 0.0091;
        var e1 = config?.AeroFxDensityExponent1 ?? 0.5;
        var s2 = config?.AeroFxDensityScalar2 ?? 0.09;
        var e2 = config?.AeroFxDensityExponent2 ?? 2.0;
        var fade = config?.AeroFxDensityFadeStart ?? 0.0015;
        var strength = Gain * SysMath.Pow(speed / SpeedUnit, e) * (s1 * SysMath.Pow(density, e1) + s2 * SysMath.Pow(density, e2));
        if (density < fade)
            strength *= SysMath.Sqrt(density / fade); // thins out at the edge of the atmosphere (a square root: the violet glow of the thin upper air still shows), no instant-on at high speed
        return strength;
    }

    /// <summary>The levels for a state: air density in kg per cubic metre, speed through the air in m/s, Mach number.</summary>
    public static AeroFxLevels Levels(PhysicsConfig? config, double density, double speed, double mach)
    {
        if (density <= 0 || speed <= 0 || mach < 0.7)
            return default;
        var strength = Strength(config, speed, density);
        var start = config?.AeroFxStartThermalMach ?? 2.5;
        var full = config?.AeroFxFullThermalMach ?? 3.75;
        var orange = SmoothStep(start, full, mach);
        // [H] Plan 646: the strength saturates (a sheet that is already bright does not get brighter linearly); PlasmaGain 14 makes 2.5 km/s at 40 km a clear sheet.
        // [H] Plan 657: a climb is not a re-entry. The Mach pair alone read a modest speed in thin cold air as plasma (1,000 m/s at 50 km is Mach 3), so the sheet also needs
        // real heating (HeatFlux) and a speed near orbital, both ramps below.
        var plasma = (1.0 - SysMath.Exp(-PlasmaGain * SysMath.Max(strength, 0))) * orange
            * SmoothStep(HeatOnset, HeatFull, HeatFlux(density, speed)) * SmoothStep(SpeedOnset, SpeedFull, speed);

        // White (plan 646): only a brief transonic collar, in thick air (the density the config names fades it). No supersonic share: the
        // owner found the long cone of plan 610 ugly.
        var fadeStart = config?.AeroFxCondensationFadeStartDensity ?? 0.25;
        var fadeEnd = config?.AeroFxCondensationFadeEndDensity ?? 0.0875;
        var thick = SmoothStep(fadeEnd, fadeStart, density);
        var burst = SysMath.Exp(-SysMath.Pow((mach - CollarMach) / CollarWidth, 2.0));
        var condensation = SysMath.Clamp(burst * thick, 0, 1);
        return new AeroFxLevels(condensation, plasma, orange, Warmth(density));
    }

    /// <summary>[H] Plan 646: the Mach number the collars peak at, and their half width (Mach 0.85 to 1.15 is the visible band).</summary>
    public const double CollarMach = 1.0;

    /// <summary>[H] See <see cref="CollarMach"/>.</summary>
    public const double CollarWidth = 0.1;

    /// <summary>
    /// Plan 657: the stagnation heating measure the plasma is gated on, <c>sqrt(rho) * (v / 1000)^3</c> (the Sutton-Graves form of the convective flux, the cousin of the
    /// <c>rho v^3</c> proxy the thermal model integrates; the square root keeps thin upper air from vanishing next to thick). Density in kg per cubic metre, speed in m/s.
    /// </summary>
    public static double HeatFlux(double density, double speed)
        => density <= 0 || speed <= 0 ? 0 : SysMath.Sqrt(density) * SysMath.Pow(speed / SpeedUnit, 3.0);

    /// <summary>
    /// [H] Plan 657: the plasma comes in over this <see cref="HeatFlux"/> range. In this system (home planet about a tenth of real size, orbit 2.3 km/s, atmosphere top 70 km) a
    /// climb at 1,000 m/s through 50 km reads 0.015 and a fast gravity turn about 0.1 at its worst; a re-entry from low orbit reads 0.18 at 50 km, 0.27 at 45 km and 0.47 at 40 km,
    /// the 2.5 km/s capsule at 42 km 0.43. So 0.1 (nothing a climb reaches) to 0.4 (the capsule is fully in) glows a low-orbit re-entry from about 50 km (faint) to clear by 45 km.
    /// </summary>
    public const double HeatOnset = 0.1, HeatFull = 0.4;

    /// <summary>[H] Plan 657: a second floor on the speed (m/s), 0.6 to 0.85 of orbital speed here: a climb through thick air at 1,200 m/s has the heating of a slow re-entry, but real launchers never glow, and a re-entry that has slowed below this is past its plasma.</summary>
    public const double SpeedOnset = 1400.0, SpeedFull = 2000.0;

    /// <summary>[H] Plan 646: the gain of the saturating plasma law.</summary>
    public const double PlasmaGain = 45.0;

    /// <summary>[H] Plan 646: the density (kg per cubic metre) below which the plasma is fully violet, and above which fully orange (on a log scale between).</summary>
    public const double VioletDensity = 0.00015, OrangeDensity = 0.003;

    /// <summary>The plasma's colour by air density: 0 violet in the thin upper air, 1 orange deeper down.</summary>
    public static double Warmth(double density)
    {
        if (density <= 0)
            return 0;
        return SmoothStep(SysMath.Log10(VioletDensity), SysMath.Log10(OrangeDensity), SysMath.Log10(density));
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        if (edge1 <= edge0)
            return x >= edge1 ? 1.0 : 0.0;
        var t = SysMath.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
