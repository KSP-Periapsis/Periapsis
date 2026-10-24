// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Physics;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>What the air around a craft shows (plan 610): condensation (white streaks) and plasma (the sheath that turns orange), each 0..1, and how far from white to orange.</summary>
/// <param name="Condensation">White streak strength, 0 = none.</param>
/// <param name="Plasma">Sheath strength, 0 = none.</param>
/// <param name="Orange">0 = white, 1 = fully orange (the colour of the whole effect).</param>
public readonly record struct AeroFxLevels(double Condensation, double Plasma, double Orange)
{
    /// <summary>True when nothing is drawn.</summary>
    public bool IsNone => Condensation <= 0.003 && Plasma <= 0.003;
}

/// <summary>
/// The look of the air effects around a craft in the atmosphere (plan 610, cosmetic only). The shape of the law comes from the install's <c>Physics.cfg</c>
/// <c>aeroFX*</c> keys (<see cref="PhysicsConfig.AeroFxVelocityExponent"/>, the two-term density sum, the Mach where white turns orange, the density where
/// the white fades and where the whole effect thins out); the transonic burst, the overall gain and the supersonic white share are project-chosen [H]
/// (the original's exact formula is not in data). The effect is one flow-aligned sheath per vessel, independent of the per-part heat tint (plan 265):
/// the tint is the part's own temperature over its limit, the sheath is the air's, so a part that glows under it adds to the sheath rather than repeating it.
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
            strength *= SysMath.Pow(density / fade, 2.0); // thins out faster at the edge of the atmosphere, no instant-on at high speed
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
        var plasma = SysMath.Clamp(strength, 0, 1) * orange;

        // White: the transonic burst (a cone of condensation round Mach 1 in thick air) plus the supersonic share of the strength, faded
        // out with the density the config names, and turning into the sheath as the Mach number climbs.
        var fadeStart = config?.AeroFxCondensationFadeStartDensity ?? 0.25;
        var fadeEnd = config?.AeroFxCondensationFadeEndDensity ?? 0.0875;
        var thick = SmoothStep(fadeEnd, fadeStart, density);
        var burst = SysMath.Exp(-SysMath.Pow((mach - 1.0) / 0.22, 2.0)) * 0.9;
        var supersonicWhite = SmoothStep(1.1, 1.5, mach) * SysMath.Clamp(strength * 6.0 + 0.25, 0, 0.75);
        var condensation = SysMath.Clamp(SysMath.Max(burst, supersonicWhite) * thick * (1.0 - orange), 0, 1);
        return new AeroFxLevels(condensation, plasma, orange);
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        if (edge1 <= edge0)
            return x >= edge1 ? 1.0 : 0.0;
        var t = SysMath.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
