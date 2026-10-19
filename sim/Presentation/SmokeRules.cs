// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One range a head draws a random value from: <c>Min + u * (Max - Min)</c> for a uniform <c>u</c> in 0..1.
/// </summary>
public readonly record struct SmokeRange(double Min, double Max)
{
    /// <summary>The value for a uniform sample <paramref name="u"/> in 0..1.</summary>
    public double At(double u) => Min + (Max - Min) * u;
}

/// <summary>The look of the puffs a plume leaves behind it (plan 242): ranges the head samples, colour and where on the plume they start.</summary>
/// <param name="StartSize">Puff size at birth, metres.</param>
/// <param name="Lifetime">Puff lifetime, sim seconds.</param>
/// <param name="Speed">Speed along the exhaust at birth, m/s.</param>
/// <param name="Scatter">Random velocity added to each puff, m/s.</param>
/// <param name="Red">Colour red, 0..1.</param>
/// <param name="Green">Colour green, 0..1.</param>
/// <param name="Blue">Colour blue, 0..1.</param>
/// <param name="Alpha">Opacity at full strength.</param>
/// <param name="StartOffsetFraction">Where along the plume the puffs start, as a fraction of its length from the bell exit.</param>
/// <param name="SpawnRadiusMetres">Radius of the sphere around the start point the puff appears in.</param>
/// <param name="Growth">Plan 377: the size a puff reaches at the end of its life, over its start size (2.5 for most smoke; a booster's cloud billows to more).</param>
public readonly record struct SmokePuffSpec(
    SmokeRange StartSize, SmokeRange Lifetime, SmokeRange Speed, double Scatter,
    double Red, double Green, double Blue, double Alpha, double StartOffsetFraction, double SpawnRadiusMetres, double Growth = 2.5);

/// <summary>
/// Smoke from engines and the launch cloud (plans 242, 253): puffs per second from style, throttle and air, the time smoke runs on under
/// warp and pause, and what a puff looks like. Pure functions shared by the heads (plan 277). Nothing here knows an engine type.
/// </summary>
public static class SmokeRules
{
    /// <summary>The most puffs a head keeps alive at once (a cap for frame cost; the oldest is replaced when full).</summary>
    public const int MaxParticles = 4000;

    /// <summary>The most sim time one frame of smoke may cover, seconds: a big warp step must not emit or age thousands of puffs at once.</summary>
    public const double MaxStepSeconds = 1.0;

    /// <summary>Ambient pressure, atm, from which the air shows smoke in full; none in vacuum.</summary>
    public const double FullAirPressureAtm = 0.3;

    /// <summary>Plan 377: a booster's puffs per second at full throttle in sea-level air (a liquid engine's is 25): a thick trail.</summary>
    public const double SolidPuffRate = 80.0;

    /// <summary>Puffs per second at full throttle in sea-level air, per style. Project choices (plan 242).</summary>
    public static double RatePerSecond(PlumeStyle style) => style switch
    {
        PlumeStyle.Solid => SolidPuffRate,
        PlumeStyle.LiquidFuelOxidizer => 25.0,
        PlumeStyle.LiquidFuelOnly => 12.0,
        PlumeStyle.AirBreathing => 2.0,
        _ => 0.0,
    };

    /// <summary>How much air there is to show smoke: 0 in vacuum, 1 from <see cref="FullAirPressureAtm"/>.</summary>
    public static double AirFactor(double ambientPressureAtm) =>
        SysMath.Clamp(ambientPressureAtm / FullAirPressureAtm, 0.0, 1.0);

    /// <summary>Puffs per second from one plume: the style's rate times throttle times the air factor.</summary>
    public static double EmissionRate(PlumeStyle style, double throttle, double ambientPressureAtm) =>
        RatePerSecond(style) * SysMath.Max(0.0, throttle) * AirFactor(ambientPressureAtm);

    /// <summary>
    /// The sim time smoke advances this frame (plan 253): the real frame time times the warp rate (a trail at 4x is a quarter as long in
    /// real seconds), zero when paused, and never more than <see cref="MaxStepSeconds"/>.
    /// </summary>
    public static double StepSeconds(double realDeltaSeconds, double warp, bool paused) =>
        paused ? 0.0 : SysMath.Min(SysMath.Max(0.0, realDeltaSeconds) * SysMath.Max(0.0, warp), MaxStepSeconds);

    /// <summary>
    /// Whole puffs to emit now: adds <paramref name="ratePerSecond"/> times <paramref name="stepSeconds"/> to <paramref name="carry"/> and
    /// takes the whole part, keeping the fraction for the next frame. Zero for a zero step (paused) whatever the rate.
    /// </summary>
    public static int TakeWhole(ref double carry, double ratePerSecond, double stepSeconds)
    {
        if (stepSeconds <= 0.0 || ratePerSecond <= 0.0)
            return 0;
        carry += ratePerSecond * stepSeconds;
        var count = (int)carry;
        carry -= count;
        return count;
    }

    /// <summary>The look of the puffs behind a plume of a style and nozzle radius (plan 242: sizes 12 to 16 nozzle radii, growing 2.5x as they age).</summary>
    public static SmokePuffSpec EngineSpec(PlumeStyle style, double nozzleRadiusMetres)
    {
        var r = SysMath.Max(0.3, nozzleRadiusMetres);
        var solid = style == PlumeStyle.Solid;
        return new SmokePuffSpec(
            StartSize: new SmokeRange(r * (solid ? 18.0 : 12.0) * 0.8, r * (solid ? 18.0 : 12.0) * 1.3),
            Lifetime: solid ? new SmokeRange(14.0, 22.0) : new SmokeRange(6.0, 10.0),
            Speed: new SmokeRange(15.0, 30.0),
            Scatter: solid ? 6.0 : 3.0,
            Red: solid ? 0.89 : 0.85, Green: solid ? 0.89 : 0.85, Blue: solid ? 0.88 : 0.88, Alpha: solid ? 0.92 : 0.6,
            StartOffsetFraction: 0.3,
            SpawnRadiusMetres: r,
            Growth: solid ? 4.5 : 2.5);
    }

    /// <summary>
    /// Launch cloud emission, puffs per second (plan 242): while any plume can reach the ground (radar altitude under
    /// <paramref name="reachMetres"/>, 1.5 times the longest plume), billows at the ground point, stronger the closer the nozzle is.
    /// <paramref name="strength"/> is the sum over plumes of <see cref="LaunchCloudStrength"/>.
    /// </summary>
    public static double LaunchCloudRate(double radarAltitudeMetres, double reachMetres, double strength)
    {
        if (radarAltitudeMetres > reachMetres || strength <= 0.0)
            return 0.0;
        var nearness = 1.0 - SysMath.Clamp(radarAltitudeMetres / SysMath.Max(reachMetres, 1.0), 0.0, 1.0);
        return 30.0 * strength * nearness;
    }

    /// <summary>One plume's share of the launch cloud's strength.</summary>
    public static double LaunchCloudStrength(PlumeStyle style, double throttle, double nozzleRadiusMetres) =>
        throttle * SysMath.Max(0.5, (style == PlumeStyle.Solid ? 40.0 : RatePerSecond(style)) / 10.0) * nozzleRadiusMetres; // plan 377 thickened a booster's trail, not its launch cloud

    /// <summary>The distance from the ground at which a plume of a given length starts to raise the launch cloud.</summary>
    public static double LaunchCloudReach(double plumeLengthMetres) => plumeLengthMetres * 1.5;

    /// <summary>The look of a launch cloud billow (sizes in metres, lifetimes in sim seconds).</summary>
    public static SmokePuffSpec LaunchCloudSpec { get; } = new(
        StartSize: new SmokeRange(10.0, 20.0), Lifetime: new SmokeRange(8.0, 14.0), Speed: new SmokeRange(12.0, 30.0), Scatter: 0.0,
        Red: 0.9, Green: 0.89, Blue: 0.87, Alpha: 0.8, StartOffsetFraction: 0.0, SpawnRadiusMetres: 4.0);
}
