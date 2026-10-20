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
/// <param name="FadeHold">Plan 411: the fraction of its life a puff holds most of its opacity before it fades out (0.5 for most smoke; a booster's column stays thick longer).</param>
/// <param name="Buoyancy">Plan 411: upward acceleration of a puff, m/s^2 (hot booster smoke billows upward slowly; 0 for the rest).</param>
public readonly record struct SmokePuffSpec(
    SmokeRange StartSize, SmokeRange Lifetime, SmokeRange Speed, double Scatter,
    double Red, double Green, double Blue, double Alpha, double StartOffsetFraction, double SpawnRadiusMetres, double Growth = 2.5,
    double FadeHold = 0.5, double Buoyancy = 0.0);

/// <summary>
/// Smoke from engines and the launch cloud (plans 242, 253): puffs per second from style, throttle and air, the time smoke runs on under
/// warp and pause, and what a puff looks like. Pure functions shared by the heads (plan 277). Nothing here knows an engine type.
/// </summary>
public static class SmokeRules
{
    /// <summary>The most puffs a head keeps alive at once on any preset (the pool's size; the oldest is replaced when full). <see cref="CapForQuality"/> is the live cap.</summary>
    public const int MaxParticles = 6000;

    /// <summary>
    /// Plan 411: the live cap of the pool on a graphics preset (0 Low, 1 Medium, 2 High): 2,500, 4,000 and 6,000 puffs. Emission is thinned
    /// (<see cref="BudgetScale"/>) so a pool near its cap keeps long trails instead of replacing the young puffs.
    /// </summary>
    public static int CapForQuality(int level) => level <= 0 ? 2500 : level == 1 ? 4000 : MaxParticles;

    /// <summary>Plan 411: distance from the camera within which a plume's smoke is emitted in full, metres.</summary>
    public const double FullSmokeDistanceMetres = 150.0;

    /// <summary>Plan 411: the least share of its rate a far plume still emits.</summary>
    public const double MinDistanceFactor = 0.2;

    /// <summary>
    /// Plan 411: the share of a plume's smoke emitted at <paramref name="distanceMetres"/> from the camera: all of it within
    /// <see cref="FullSmokeDistanceMetres"/>, then falling as 1 / (1 + (d - 150) / 600) down to <see cref="MinDistanceFactor"/> (0.41 at 1 km, 0.2 from about 2.6 km).
    /// A far column is a few pixels wide, so the near plumes get the pool.
    /// </summary>
    public static double DistanceFactor(double distanceMetres)
    {
        if (distanceMetres <= FullSmokeDistanceMetres)
            return 1.0;
        return SysMath.Max(MinDistanceFactor, 1.0 / (1.0 + (distanceMetres - FullSmokeDistanceMetres) / 600.0));
    }

    /// <summary>The smallest share of the wanted emission the budget allows.</summary>
    public const double MinBudgetScale = 0.08;

    /// <summary>
    /// Plan 411: the share of the wanted emission the pool can carry. <paramref name="demand"/> is the sum over the plumes of puffs per second times
    /// mean lifetime (the live count the wanted rate would settle at); the pool is planned to 80 % of <paramref name="cap"/>, so a few boosters run at 1
    /// and a 600-part craft with many of them thins out evenly instead of every trail being cut short.
    /// </summary>
    public static double BudgetScale(double demand, int cap) =>
        demand <= 0.0 ? 1.0 : SysMath.Clamp(0.8 * cap / demand, MinBudgetScale, 1.0);

    /// <summary>
    /// Plan 411: the size factor that keeps a thinned column as thick: coverage is count times area, so the size grows as 1 / sqrt(scale),
    /// at most 2.5 times.
    /// </summary>
    public static double SizeScale(double budgetScale) =>
        SysMath.Clamp(1.0 / SysMath.Sqrt(SysMath.Clamp(budgetScale, MinBudgetScale, 1.0)), 1.0, 2.5);

    /// <summary>Mean lifetime of a style's engine puffs, seconds: what its emission adds to the pool per puff per second.</summary>
    public static double MeanLifetime(PlumeStyle style)
    {
        var life = EngineSpec(style, 1.0).Lifetime;
        return 0.5 * (life.Min + life.Max);
    }

    /// <summary>
    /// Plan 411: the opacity of a puff at fraction <paramref name="t"/> of its life: in over the first 8 %, down to 0.7 (0.75 for a held booster column) by
    /// <paramref name="fadeHold"/>, then out to nothing by the end.
    /// </summary>
    public static double Opacity(double t, double fadeHold)
    {
        var hold = SysMath.Clamp(fadeHold, 0.2, 0.9);
        var held = 0.5 + 0.5 * hold; // 0.6 at the default 0.5, 0.85 at 0.7
        if (t < 0.08)
            return SysMath.Max(0.0, t) / 0.08;
        if (t < hold)
            return 1.0 + (held - 1.0) * (t - 0.08) / (hold - 0.08);
        return SysMath.Max(0.0, held * (1.0 - (t - hold) / (1.0 - hold)));
    }

    /// <summary>The most sim time one frame of smoke may cover, seconds: a big warp step must not emit or age thousands of puffs at once.</summary>
    public const double MaxStepSeconds = 1.0;

    /// <summary>Ambient pressure, atm, from which the air shows smoke in full; none in vacuum.</summary>
    public const double FullAirPressureAtm = 0.3;

    /// <summary>Plan 377: a booster's puffs per second at full throttle in sea-level air (a liquid engine's is 25): a thick trail.</summary>
    public const double SolidPuffRate = 140.0;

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
            StartSize: new SmokeRange(r * (solid ? 22.0 : 12.0) * 0.8, r * (solid ? 22.0 : 12.0) * 1.3),
            Lifetime: solid ? new SmokeRange(20.0, 30.0) : new SmokeRange(6.0, 10.0),
            Speed: new SmokeRange(15.0, 30.0),
            Scatter: solid ? 6.0 : 3.0,
            Red: solid ? 0.89 : 0.85, Green: solid ? 0.89 : 0.85, Blue: solid ? 0.88 : 0.88, Alpha: solid ? 0.92 : 0.6,
            StartOffsetFraction: 0.3,
            SpawnRadiusMetres: r,
            Growth: solid ? 6.0 : 2.5,
            FadeHold: solid ? 0.7 : 0.5,
            Buoyancy: solid ? 0.6 : 0.0);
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
