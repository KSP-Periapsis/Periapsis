// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>One geyser or one dust emitter of a comet, in the nucleus's own frame (plan 1535).</summary>
/// <param name="Direction">Unit direction from the nucleus centre (a geyser's vent, a dust mote's bearing).</param>
/// <param name="Distance">A geyser: where along <paramref name="Direction"/> the vent sits, in nucleus radii. A dust mote: its distance from the centre, in nucleus radii.</param>
/// <param name="Variation">0..1, from the comet's seed: the geyser's length share, the mote's brightness share.</param>
public readonly record struct CometEmitter(Vec3 Direction, double Distance, double Variation);

/// <summary>
/// Plan 1535 (docs/41 section 11): the close-up effects of a comet, geysers on the nucleus and dust about it, from the <c>COMET_MANAGER</c> keys the first slice (plan 799) left. Pure numbers, as
/// <see cref="CometVfx"/>: the head draws what this says. <b>[C]</b> a key of <c>CometDefs.cfg</c>, <b>[P]</b> a reading of a key's comment, <b>[H]</b> ours.
/// </summary>
/// <remarks>
/// Counts are the nucleus radius times a per-metre ratio drawn between the file's minimum and maximum through its linear distribution curve (<c>geysersRatioDistribution</c> is the straight line,
/// so the draw is uniform) [P]. Both effects follow the star distance as the coma does, each through its own size curve (<c>geyserVFXSizeFromDistance</c>, <c>nearDustVFXSizeFromDistance</c>) [C].
/// </remarks>
public static class CometDetail
{
    // Unity AnimationCurve keys: time, value, in tangent, out tangent [C].
    private static readonly double[,] NearDustKeys =
    {
        { 0.0, 1.0, 0.0, 0.0 },
        { 0.08504562, 1.000809, 0.009512004, 0.009512004 },
        { 0.1195695, 0.9527226, -2.286928, -2.286928 },
        { 0.1637024, 0.7968841, -6.13, -6.13 },
        { 0.2078278, 0.486061, -2.575, -2.575 },
        { 0.3, 0.2952991, -1.259817, -1.259817 },
        { 0.3980431, 0.2029638, -0.6951531, -0.6951531 },
        { 0.4902267, 0.1438122, -0.4804623, -0.4804623 },
        { 0.5882736, 0.09759173, -0.3686515, -0.3686515 },
        { 0.6941369, 0.06280091, -0.3356795, -0.3356795 },
        { 0.7960938, 0.03100336, -0.1535307, -0.1535307 },
        { 0.892176, 0.01264073, -0.2346054, -0.2346054 },
        { 1.0, 0.0, -0.15, -0.15 },
    };

    private static readonly double[,] GeyserKeys =
    {
        { 0.0, 1.0, 0.0, 0.0 },
        { 0.08504562, 1.000809, 0.009512004, 0.009512004 },
        { 0.1195695, 0.9527226, -2.286928, -2.286928 },
        { 0.1637024, 0.7968841, -6.13, -6.13 },
        { 0.2078278, 0.497863, -2.575, -2.575 },
        { 0.3, 0.3165427, -1.259817, -1.259817 },
        { 0.3980431, 0.2407302, -0.6951531, -0.6951531 },
        { 0.4902267, 0.1815786, -0.4804623, -0.4804623 },
        { 0.5882736, 0.1353581, -0.3686515, -0.3686515 },
        { 0.6921799, 0.09112568, -0.3356795, -0.3356795 },
        { 0.7960938, 0.05224695, -0.3581125, -0.3581125 },
        { 0.892176, 0.02444272, -0.2346054, -0.2346054 },
        { 1.0, 0.0, -0.15, -0.15 },
    };

    /// <summary><c>minGeyserRadiusRatio</c>: geysers per metre of nucleus radius, fewest [C].</summary>
    public const double GeyserRatioMin = 0.1;

    /// <summary><c>maxGeyserRadiusRatio</c> [C].</summary>
    public const double GeyserRatioMax = 5.0;

    /// <summary><c>geyserVisibleDistance</c>: from the nucleus centre, metres [C].</summary>
    public const double GeyserVisibleMetres = 150_000.0;

    /// <summary><c>geyserSizeRadiusMultiplier</c>: a geyser's size is the nucleus radius times this [C] (the comment).</summary>
    public const double GeyserSizeRadiusMultiplier = 0.025;

    /// <summary><c>nearDustVisibleRadiusMultiplier</c>: the dust shows within this many nucleus radii of the centre [C].</summary>
    public const double NearDustVisibleRadii = 10.0;

    /// <summary><c>minNearDustEmitterRadiusRatio</c>: dust emitters per metre of nucleus radius, fewest [C].</summary>
    public const double NearDustRatioMin = 0.14;

    /// <summary><c>maxNearDustEmitterRadiusRatio</c> [C].</summary>
    public const double NearDustRatioMax = 2.0;

    /// <summary>A geyser's plume is this many geyser sizes long at full strength [H]: the file gives the size only.</summary>
    public const double GeyserLengthInSizes = 20.0;

    /// <summary>A geyser sits this far down inside the nucleus radius so its foot is hidden in the rock whatever the shape's roughness [H].</summary>
    public const double GeyserFootRadii = 0.9;

    /// <summary>The nearest a dust mote is to the centre, in nucleus radii [H] (outside the rock).</summary>
    public const double DustInnerRadii = 1.15;

    /// <summary>The geyser size factor (0..1.0008) at <paramref name="t"/>, the star distance over the comet's effect start distance [C].</summary>
    public static double GeyserSizeFromDistance(double t) => CometVfx.Hermite(GeyserKeys, t);

    /// <summary>The near-dust size factor (0..1.0008) at <paramref name="t"/> [C].</summary>
    public static double NearDustSizeFromDistance(double t) => CometVfx.Hermite(NearDustKeys, t);

    /// <summary>How many geysers a comet has: its radius times a ratio drawn between the file's two (uniformly, the distribution curve is the straight line) [P], at least one.</summary>
    public static int GeyserCount(CometInfo comet) => Count(comet, 0x6E75E5UL, GeyserRatioMin, GeyserRatioMax);

    /// <summary>How many dust emitters a comet has, as <see cref="GeyserCount"/> with the near-dust ratios.</summary>
    public static int DustCount(CometInfo comet) => Count(comet, 0xD057D057UL, NearDustRatioMin, NearDustRatioMax);

    private static int Count(CometInfo comet, ulong salt, double min, double max)
    {
        var ratio = min + (max - min) * SpaceObjectRules.Unit(comet.Seed, salt);
        return System.Math.Max(1, (int)System.Math.Floor(comet.RadiusMetres * ratio));
    }

    /// <summary>The geyser's size in metres at full strength.</summary>
    public static double GeyserSize(CometInfo comet) => comet.RadiusMetres * GeyserSizeRadiusMultiplier;

    /// <summary>
    /// How strong the geysers are at <paramref name="distanceFromStar"/> (0..1.0008): the size curve of the star distance over the effect start distance, times the fade of
    /// <see cref="CometVfx.Fade"/>. It does not depend on where the viewer is.
    /// </summary>
    public static double GeyserScale(CometInfo comet, double distanceFromStar, double homeSemiMajorAxis, double fade = 1.0) =>
        GeyserSizeFromDistance(distanceFromStar / (CometVfx.StartDistanceRatio(comet) * homeSemiMajorAxis)) * Clamp01(fade);

    /// <summary>How strong the near dust is at <paramref name="distanceFromStar"/>, as <see cref="GeyserScale"/> with the near-dust curve.</summary>
    public static double NearDustScale(CometInfo comet, double distanceFromStar, double homeSemiMajorAxis, double fade = 1.0) =>
        NearDustSizeFromDistance(distanceFromStar / (CometVfx.StartDistanceRatio(comet) * homeSemiMajorAxis)) * Clamp01(fade);

    /// <summary>Whether the geysers are drawn for a viewer <paramref name="distanceFromCentre"/> metres from the nucleus centre: within <see cref="GeyserVisibleMetres"/> [C].</summary>
    public static bool GeysersVisible(double distanceFromCentre) => distanceFromCentre <= GeyserVisibleMetres;

    /// <summary>
    /// How much of the near dust shows for a viewer <paramref name="distanceFromCentre"/> metres from the nucleus centre: 0 beyond <see cref="NearDustVisibleRadii"/> nucleus radii [C], rising
    /// smoothly to 1 over the outer half of that range (so it does not pop in) [H].
    /// </summary>
    public static double NearDustVisibility(CometInfo comet, double distanceFromCentre)
    {
        var limit = NearDustVisibleRadii * comet.RadiusMetres;
        if (distanceFromCentre >= limit)
            return 0.0;
        var t = Clamp01((limit - distanceFromCentre) / (0.5 * limit));
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>The <paramref name="index"/>th geyser (0 to <see cref="GeyserCount"/> minus 1): a direction spread evenly over the sphere by the seed, its foot at <see cref="GeyserFootRadii"/>, a length share 0.4..1 [H].</summary>
    public static CometEmitter Geyser(CometInfo comet, int index) =>
        new(Direction(comet.Seed, 0x6E75E500UL, index), GeyserFootRadii, 0.4 + 0.6 * SpaceObjectRules.Unit(comet.Seed, 0x6E75E5A0UL + (ulong)index * 7UL));

    /// <summary>The <paramref name="index"/>th dust mote: a direction and a distance between <see cref="DustInnerRadii"/> and <see cref="NearDustVisibleRadii"/> (uniform in volume) [H].</summary>
    public static CometEmitter Dust(CometInfo comet, int index)
    {
        var u = SpaceObjectRules.Unit(comet.Seed, 0xD057D0A0UL + (ulong)index * 11UL);
        var a = DustInnerRadii * DustInnerRadii * DustInnerRadii;
        var b = NearDustVisibleRadii * NearDustVisibleRadii * NearDustVisibleRadii;
        var distance = System.Math.Pow(a + (b - a) * u, 1.0 / 3.0);
        return new CometEmitter(Direction(comet.Seed, 0xD057D000UL, index), distance, SpaceObjectRules.Unit(comet.Seed, 0xD057D0B0UL + (ulong)index * 13UL));
    }

    private static Vec3 Direction(int seed, ulong salt, int index)
    {
        var z = 2.0 * SpaceObjectRules.Unit(seed, salt + (ulong)index * 3UL) - 1.0;
        var phi = 2.0 * System.Math.PI * SpaceObjectRules.Unit(seed, salt + (ulong)index * 3UL + 1UL);
        var ring = System.Math.Sqrt(System.Math.Max(0.0, 1.0 - z * z));
        return new Vec3(ring * System.Math.Cos(phi), ring * System.Math.Sin(phi), z);
    }

    private static double Clamp01(double x) => System.Math.Max(0.0, System.Math.Min(1.0, x));
}
