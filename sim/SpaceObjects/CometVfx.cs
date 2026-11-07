// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>Plan 1092: where a comet is about the star, whichever body its own orbit is about.</summary>
public static class CometStarFrame
{
    /// <summary>
    /// The comet's state about the root body (the star): its state about <paramref name="body"/> plus the state of that body and each of its parents about their own parent.
    /// A comet on a star orbit is returned as it is. A captured comet (its orbit about a planet or moon) thus has its tail drawn away from the star, not away from the planet.
    /// </summary>
    public static StateVector AboutStar(StateVector local, BodyRecord body, Func<int, BodyRecord?> find, double universalTime)
    {
        var state = local;
        var current = body;
        for (var guard = 0; guard < 16 && current.ParentId is int parentId && current.Ephemeris is { } eph && find(parentId) is { } parent; guard++)
        {
            var about = TwoBody.StateFromElements(parent.Mu, eph.Elements, universalTime);
            state = new StateVector(state.Position + about.Position, state.Velocity + about.Velocity);
            current = parent;
        }
        return state;
    }
}

/// <summary>The sizes of a comet's coma and tails at one distance from the star, in metres (what the head draws).</summary>
/// <param name="ComaRadius">Coma radius; 0 when the effect has not started (or has faded).</param>
/// <param name="TailLength">Dust tail length.</param>
/// <param name="TailWidth">Dust tail width at the head.</param>
/// <param name="IonTailLength">Ion tail length.</param>
/// <param name="IonTailWidth">Ion tail width at the head.</param>
public readonly record struct CometVfxShape(double ComaRadius, double TailLength, double TailWidth, double IonTailLength, double IonTailWidth)
{
    /// <summary>True when nothing is to be drawn.</summary>
    public bool IsNone => ComaRadius <= 0.0;
}

/// <summary>
/// Plan 799 (docs/41 sections 2.2, 11): the coma and tail sizes of a comet from the <c>COMET_MANAGER</c> ratios, and the two fades. Pure numbers: the head only draws what this says.
/// The effect starts at a distance from the star drawn per comet between 1.9 and 2.25 times the home body's semi-major axis [C]; closer in, its size follows the install's <c>vfxSizeFromDistance</c> curve
/// of the distance over that start distance (1 up to 0.085, falling to 0 at the start distance) [C]. The coma radius is the nucleus radius times a ratio drawn between 300,000 and 1,200,000 through the
/// S-curve, the tail is 45 to 105 coma radii long [C]; the draws are made from the comet's seed [H].
/// </summary>
public static class CometVfx
{
    // Unity AnimationCurve keys of vfxSizeFromDistance: time, value, in tangent, out tangent [C].
    private static readonly double[,] SizeKeys =
    {
        { 0.0, 1.0, 0.0, 0.0 },
        { 0.08504562, 1.000809, 0.009512004, 0.003335021 },
        { 0.1, 0.948, -4.58, -4.58 },
        { 0.15, 0.516, -6.13, -6.13 },
        { 0.2, 0.335, -2.575, -2.575 },
        { 0.3, 0.182, -1.085, -1.085 },
        { 0.4, 0.118, -0.486, -0.486 },
        { 0.5, 0.0848, -0.26725, -0.26725 },
        { 0.6, 0.06455, -0.169, -0.169 },
        { 0.7, 0.051, -0.16775, -0.16775 },
        { 0.8, 0.031, -0.18, -0.18 },
        { 0.9, 0.015, -0.155, -0.155 },
        { 1.0, 0.0, -0.15, -0.15 },
    };

    /// <summary>The effect's size factor (0..1.0008) at <paramref name="t"/>, the distance from the star over the comet's effect start distance: the cubic Hermite curve of the keys; 0 from 1 on.</summary>
    public static double SizeFromDistance(double t) => Hermite(SizeKeys, t);

    /// <summary>The cubic Hermite curve of Unity key rows (time, value, in tangent, out tangent): 1 at or below 0 and 0 from 1 on (plan 1535 shares it with the geyser and near-dust curves).</summary>
    internal static double Hermite(double[,] keys, double t)
    {
        if (t >= 1.0)
            return 0.0;
        if (t <= 0.0)
            return 1.0;
        var n = keys.GetLength(0);
        for (var i = 1; i < n; i++)
        {
            if (t > keys[i, 0])
                continue;
            var t0 = keys[i - 1, 0];
            var t1 = keys[i, 0];
            var dt = t1 - t0;
            var u = (t - t0) / dt;
            var u2 = u * u;
            var u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * keys[i - 1, 1] + (u3 - 2 * u2 + u) * dt * keys[i - 1, 3]
                + (-2 * u3 + 3 * u2) * keys[i, 1] + (u3 - u2) * dt * keys[i, 2];
        }
        return 0.0;
    }

    /// <summary>The distance from the star, in multiples of the home body's semi-major axis, at which this comet's effect starts: 1.9 to 2.25, linearly (<c>vfxStartDistribution</c>) [C], drawn from the seed [H].</summary>
    public static double StartDistanceRatio(CometInfo comet) =>
        CometRules.VfxStartMin + (CometRules.VfxStartMax - CometRules.VfxStartMin) * SpaceObjectRules.Unit(comet.Seed, 0xC0DA57A27UL);

    /// <summary>The comet's coma radius over its nucleus radius at periapsis scale: 300,000 to 1,200,000 through the S-curve [C], drawn from the seed [H].</summary>
    public static double ComaRatio(CometInfo comet) =>
        CometRules.ComaRatioMin + (CometRules.ComaRatioMax - CometRules.ComaRatioMin) * CometRules.SCurve(SpaceObjectRules.Unit(comet.Seed, 0xC0DAC0DAUL));

    /// <summary>The tail length over the coma radius: 45 to 105 through the S-curve [C], drawn from the seed [H].</summary>
    public static double TailLengthRatio(CometInfo comet) =>
        CometRules.TailLengthMin + (CometRules.TailLengthMax - CometRules.TailLengthMin) * CometRules.SCurve(SpaceObjectRules.Unit(comet.Seed, 0x7A11C0DEUL));

    /// <summary>The coma and tails at <paramref name="distanceFromStar"/> metres from the star, scaled by <paramref name="fade"/> (0..1, <see cref="Fade"/>).</summary>
    public static CometVfxShape Shape(CometInfo comet, double distanceFromStar, double homeSemiMajorAxis, double fade = 1.0)
    {
        var start = StartDistanceRatio(comet) * homeSemiMajorAxis;
        var size = SizeFromDistance(distanceFromStar / start) * System.Math.Max(0.0, System.Math.Min(1.0, fade));
        if (size <= 0.0)
            return default;
        var coma = comet.RadiusMetres * ComaRatio(comet) * size;
        var length = coma * TailLengthRatio(comet);
        // The ion tail is straighter and longer than the dust tail in the original; the data gives one length, so both share it and differ in width [H].
        return new CometVfxShape(coma, length, 2.0 * coma * CometRules.TailWidthRatio, length, 2.0 * coma * CometRules.IonTailWidthRatio);
    }

    /// <summary>
    /// The fade from gravity: <c>(speed - fadeEnd) / (fadeStart - fadeEnd)</c>, <c>fadeEnd = |g| * 100 - 20</c>, <c>fadeStart = fadeEnd + 300</c> [C] (the comments of <c>CometDefs.cfg</c>), clamped to 0..1.
    /// <paramref name="gravity"/> is the pull in m/s^2 at the comet and <paramref name="speed"/> its speed over the surface of the body it is at (a comet at rest on a moon: 0, no effect) [P].
    /// </summary>
    public static double GravityFade(double gravity, double speed)
    {
        var end = System.Math.Abs(gravity) * CometRules.GravityFadeEndMultiplier - CometRules.GravityFadeEndSubtraction;
        var start = end + CometRules.GravityFadeStartAddition;
        return System.Math.Max(0.0, System.Math.Min(1.0, (speed - end) / (start - end)));
    }

    /// <summary>
    /// The fade from air at the viewer: <c>1 - p / 0.05 kPa</c> [C] pushed through the <c>atmospherePressureFadeDistributionForVFXFade</c> curve (linear between its keys) [P]; 1 in vacuum, 0 from 50 Pa up.
    /// </summary>
    public static double PressureFade(double pressureKPa)
    {
        var x = System.Math.Max(0.0, System.Math.Min(1.0, 1.0 - pressureKPa / CometRules.FadePressureKPa));
        double[] xs = { 0.0, 0.5, 0.7, 0.8, 0.95, 0.99, 1.0 };
        double[] ys = { 0.0, 0.1, 0.25, 0.5, 0.75, 0.9, 1.0 };
        for (var i = 1; i < xs.Length; i++)
        {
            if (x <= xs[i])
                return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
        }
        return 1.0;
    }

    /// <summary>Both fades together.</summary>
    public static double Fade(double gravity, double speed, double pressureKPa) => GravityFade(gravity, speed) * PressureFade(pressureKPa);
}
