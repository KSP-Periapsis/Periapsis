// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// What a jet engine's exhaust looks like at one moment (plan 361): the heat shimmer behind the nozzle and the vapour trail it leaves.
/// </summary>
/// <param name="Active">True when the engine runs in air (some throttle, some pressure): the head draws the shimmer and extends the trail.</param>
/// <param name="ShimmerLengthRadii">Length of the shimmer cone in nozzle radii.</param>
/// <param name="ShimmerStrength">How visible the shimmer streaks are, 0..1.</param>
/// <param name="TrailAlpha">Opacity of the freshly emitted trail, 0..1 (the head fades it with age).</param>
/// <param name="TrailStartRadii">Trail width at the nozzle in nozzle radii.</param>
/// <param name="TrailEndRadii">Trail width at the end of its life in nozzle radii.</param>
/// <param name="TrailLifetimeSeconds">Sim seconds a point of the trail lives; the trail's length is this times the airspeed.</param>
/// <param name="Contrail">0..1, how much the trail is a high-altitude contrail (whiter, wider, longer lived).</param>
public readonly record struct JetTrailParameters(
    bool Active, double ShimmerLengthRadii, double ShimmerStrength, double TrailAlpha,
    double TrailStartRadii, double TrailEndRadii, double TrailLifetimeSeconds, double Contrail);

/// <summary>
/// The shared rules of the jet exhaust's look (plan 361, replacing the sparse smoke puffs of plan 277). Pure functions; every number is a project
/// choice [H], nothing is read from the install. Every value varies smoothly with throttle, airspeed, pressure and altitude: nothing turns the effect
/// on or off but "the engine runs in air at all", and the trail has a floor so a jet at 10 % throttle still draws a thin continuous line, not dots.
/// </summary>
public static class JetTrailRules
{
    /// <summary>The smallest throttle that draws anything.</summary>
    public const double MinThrottle = 0.005;

    /// <summary>Sim seconds between two points of a trail (a ribbon, so the spacing is a smoothness, not a count of puffs).</summary>
    public const double SampleIntervalSeconds = 0.1;

    /// <summary>The most points one trail keeps: the longest lifetime over the interval, with some to spare.</summary>
    public const int MaxPoints = 96;

    /// <summary>The longest a point of the trail lives, sim seconds.</summary>
    public const double MaxLifetimeSeconds = 9.0;

    /// <summary>Altitude above sea level, metres, where the contrail begins (cold air, about 8 km).</summary>
    public const double ContrailStartMetres = 8000.0;

    /// <summary>Altitude, metres, from which the contrail is in full.</summary>
    public const double ContrailFullMetres = 10500.0;

    /// <summary>Pressure, atm, from which the air carries the effect in full; thinner air shows less of it.</summary>
    public const double FullAirPressureAtm = 0.12;

    /// <summary>Pressure, atm, under which the engine draws nothing (a jet is dead in near vacuum anyway).</summary>
    public const double MinPressureAtm = 0.004;

    /// <summary>
    /// True for an engine that burns the air: its propellant style is <see cref="PlumeStyle.AirBreathing"/> and the mode it runs in is not the dual-mode
    /// engine's closed cycle (<paramref name="flameStyle"/> <see cref="PlumeStyle.ShockBlue"/>).
    /// </summary>
    public static bool IsJet(PlumeStyle engineStyle, PlumeStyle? flameStyle) =>
        engineStyle == PlumeStyle.AirBreathing && flameStyle != PlumeStyle.ShockBlue;

    /// <summary>How much air there is: 0 at <see cref="MinPressureAtm"/> and below, 1 from <see cref="FullAirPressureAtm"/>.</summary>
    public static double AirFactor(double ambientPressureAtm) =>
        Smooth(MinPressureAtm, FullAirPressureAtm, ambientPressureAtm);

    /// <summary>The contrail share: 0 under <see cref="ContrailStartMetres"/>, 1 from <see cref="ContrailFullMetres"/>, smooth between.</summary>
    public static double ContrailFactor(double altitudeAboveSeaLevelMetres) =>
        Smooth(ContrailStartMetres, ContrailFullMetres, altitudeAboveSeaLevelMetres);

    /// <summary>The look at a throttle (0..1), an airspeed (m/s, relative to the air), an ambient pressure (atm) and an altitude over sea level (m).</summary>
    public static JetTrailParameters Evaluate(double throttle, double airspeedMetresPerSecond, double ambientPressureAtm, double altitudeAboveSeaLevelMetres)
    {
        var t = SysMath.Clamp(throttle, 0.0, 1.0);
        var air = AirFactor(ambientPressureAtm);
        if (t < MinThrottle || air <= 0.0)
            return default;
        var speed = SysMath.Min(SysMath.Max(0.0, airspeedMetresPerSecond), 300.0);
        var contrail = ContrailFactor(altitudeAboveSeaLevelMetres) * air;
        var root = SysMath.Sqrt(t);

        // The shimmer: 8 radii of hot air at idle to 30 at full throttle, stretched by the airspeed (at most doubled), more visible with throttle.
        var shimmerLength = (8.0 + 22.0 * t) * (1.0 + speed / 300.0);
        var shimmerStrength = (0.25 + 0.75 * root) * air;

        // The trail: faint (0.08 at idle to 0.24 at full throttle), stronger in thick air and as the contrail takes over; always a floor, never dots.
        var alpha = SysMath.Min(0.55, (0.08 + 0.16 * root) * air * (1.0 + 0.9 * contrail));
        var start = 1.1 + 0.3 * t;
        var end = 5.0 + 7.0 * t + 9.0 * contrail;
        var lifetime = SysMath.Min(MaxLifetimeSeconds, (2.2 + 2.3 * t) * (1.0 + 0.9 * contrail) * (1.0 + speed / 600.0));
        return new JetTrailParameters(true, shimmerLength, shimmerStrength, alpha, start, end, lifetime, contrail);
    }

    /// <summary>
    /// How fast the exhaust gas itself drifts back along the nozzle axis as the trail forms, m/s: a floor so a jet standing still (or creeping on a taxiway)
    /// still lays a short continuous plume, falling with the airspeed because a moving air mass takes the gas along.
    /// </summary>
    public static double ExhaustDriftSpeed(double throttle, double airspeedMetresPerSecond) =>
        (6.0 + 22.0 * SysMath.Clamp(throttle, 0.0, 1.0)) / (1.0 + SysMath.Max(0.0, airspeedMetresPerSecond) / 80.0);

    /// <summary>The colour of the trail, linear RGB: a grey vapour at low altitude, near white as the contrail takes over.</summary>
    public static (double R, double G, double B) TrailColour(double contrail)
    {
        var c = SysMath.Clamp(contrail, 0.0, 1.0);
        return (0.80 + 0.17 * c, 0.82 + 0.16 * c, 0.86 + 0.12 * c);
    }

    /// <summary>The opacity of a trail point at <paramref name="ageFraction"/> (0..1 of its life): it comes in quickly, then fades to nothing.</summary>
    public static double AgeFade(double ageFraction)
    {
        var a = SysMath.Clamp(ageFraction, 0.0, 1.0);
        var fadeIn = Smooth(0.0, 0.03, a);
        var rest = 1.0 - a;
        return fadeIn * rest * SysMath.Sqrt(rest);
    }

    /// <summary>The width of a trail point at <paramref name="ageFraction"/>, between the start and end widths (it spreads fast, then slowly).</summary>
    public static double AgeWidth(double startRadii, double endRadii, double ageFraction) =>
        startRadii + (endRadii - startRadii) * SysMath.Sqrt(SysMath.Clamp(ageFraction, 0.0, 1.0));

    private static double Smooth(double edge0, double edge1, double x)
    {
        var t = SysMath.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
