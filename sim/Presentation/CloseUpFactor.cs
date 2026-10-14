// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Pure close-up Factor policy: log-lerp between craft scale (ceiling = 1) and
/// distant / map scale (floor = 1/6000, 14 §7.16). Zero engine types. Body
/// focus never raises Factor.
/// </summary>
public static class CloseUpFactor
{
    /// <summary>Distant / map Factor (<c>14</c> §7.16).</summary>
    public const double Floor = 1.0 / 6000.0;

    /// <summary>Craft / local Factor — a metre is a display unit.</summary>
    public const double Ceiling = 1.0;

    /// <summary>Orbit metres at or below this (craft focus) → <see cref="Ceiling"/>.</summary>
    public const double NearMetresDefault = 20.0;

    /// <summary>Far-end orbit metres ≈ this × nearby body radius.</summary>
    public const double FarRadiusMultipleDefault = 2.0;

    /// <summary>Far-end orbit metres when the nearby radius is missing or non-positive.</summary>
    public const double FallbackFarMetres = 1_000_000_000.0;

    /// <summary>Map / orbit framing: this × nearby body radius.</summary>
    public const double MapOrbitRadiusMultiple = 2.5;

    /// <summary>
    /// Factor in <c>[floor, ceiling]</c> from camera orbit metres. Body focus is
    /// always the floor. Non-positive or NaN orbit metres are the near end.
    /// </summary>
    public static double Compute(
        double orbitMetres,
        bool hasCraftFocus,
        double nearbyBodyRadiusMetres,
        double nearMetres = NearMetresDefault,
        double farRadiusMultiple = FarRadiusMultipleDefault,
        double floor = Floor,
        double ceiling = Ceiling)
    {
        var lo = System.Math.Min(floor, ceiling);
        var hi = System.Math.Max(floor, ceiling);

        if (!hasCraftFocus)
            return Clamp(floor, lo, hi);

        if (double.IsNaN(orbitMetres) || orbitMetres <= 0.0)
            return Clamp(ceiling, lo, hi);

        var near = PositiveFinite(nearMetres) ? nearMetres : NearMetresDefault;
        var far = FarEndMetresCore(nearbyBodyRadiusMetres, farRadiusMultiple, near);

        if (orbitMetres <= near)
            return Clamp(ceiling, lo, hi);
        if (orbitMetres >= far)
            return Clamp(floor, lo, hi);

        // t = 0 at near (ceiling), t = 1 at far (floor).
        var t = System.Math.Log(orbitMetres / near) / System.Math.Log(far / near);
        var logFactor = System.Math.Log(ceiling) + (System.Math.Log(floor) - System.Math.Log(ceiling)) * t;
        return Clamp(System.Math.Exp(logFactor), lo, hi);
    }

    /// <summary>
    /// Far end of the blend band: <c>max(near × 2, farRadiusMultiple × radius)</c>.
    /// Missing or non-positive radius uses <see cref="FallbackFarMetres"/>.
    /// </summary>
    public static double FarEndMetres(
        double nearbyBodyRadiusMetres,
        double farRadiusMultiple = FarRadiusMultipleDefault) =>
        FarEndMetresCore(nearbyBodyRadiusMetres, farRadiusMultiple, NearMetresDefault);

    /// <summary>
    /// Canonical map / orbit framing distance. Non-positive radius uses
    /// <see cref="FallbackFarMetres"/>. Never below <c>NearMetresDefault × 10</c>.
    /// </summary>
    public static double MapOrbitMetres(
        double nearbyBodyRadiusMetres,
        double k = MapOrbitRadiusMultiple)
    {
        if (double.IsNaN(nearbyBodyRadiusMetres) || nearbyBodyRadiusMetres <= 0.0)
            return FallbackFarMetres;

        var multiple = PositiveFinite(k) ? k : MapOrbitRadiusMultiple;
        return System.Math.Max(multiple * nearbyBodyRadiusMetres, NearMetresDefault * 10.0);
    }

    /// <summary>
    /// True when orbit metres sit below the geometric midpoint of the default
    /// <c>[near, far]</c> band — the craft-scale half used by the map lerp.
    /// </summary>
    public static bool IsCraftScaleHalf(double orbitMetres, double nearbyBodyRadiusMetres)
    {
        var far = FarEndMetres(nearbyBodyRadiusMetres);
        var midpoint = System.Math.Sqrt(NearMetresDefault * far);
        return orbitMetres < midpoint;
    }

    /// <summary>
    /// True when Factor is at (or within 10% of) the floor, or no more than
    /// 1.5× the floor — the distant / map end of the slider.
    /// </summary>
    public static bool IsMapScale(double factor) =>
        !double.IsNaN(factor)
        && (factor <= Floor * 1.5 || System.Math.Abs(factor - Floor) <= Floor * 0.1);

    static double FarEndMetresCore(
        double nearbyBodyRadiusMetres,
        double farRadiusMultiple,
        double nearMetres)
    {
        if (double.IsNaN(nearbyBodyRadiusMetres) || nearbyBodyRadiusMetres <= 0.0)
            return FallbackFarMetres;

        var multiple = PositiveFinite(farRadiusMultiple) ? farRadiusMultiple : FarRadiusMultipleDefault;
        return System.Math.Max(nearMetres * 2.0, multiple * nearbyBodyRadiusMetres);
    }

    static bool PositiveFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;

    static double Clamp(double value, double lo, double hi)
    {
        if (value < lo)
            return lo;
        if (value > hi)
            return hi;
        return value;
    }
}
