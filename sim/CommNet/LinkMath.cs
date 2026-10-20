// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>How a link's signal falls with distance. <c>[H]</c>; <see cref="CommNetTuning.StrengthCurve"/> picks it.</summary>
public enum SignalCurve
{
    /// <summary><c>s = 1 - d / range</c>.</summary>
    Linear = 0,

    /// <summary><c>s = 3x^2 - 2x^3</c> with <c>x = 1 - d / range</c>, the easing the roadmap names as the other candidate.</summary>
    Smooth = 1,
}

/// <summary>How the links of a path make its strength. <c>[H]</c>; <see cref="CommNetTuning.PathRule"/> picks it.</summary>
public enum PathStrengthRule
{
    /// <summary>The product of the link strengths (exact with a shortest-path search on <c>-ln s</c>).</summary>
    Product = 0,

    /// <summary>The weakest link's strength.</summary>
    Minimum = 1,
}

/// <summary>
/// The arithmetic of one link and of a path (commnet step 03, <c>docs/plans/commnet/03-link-graph.md</c>). Every rule is a <c>[H]</c> the owner checks against the original in play
/// (<c>docs/38</c> section 7); they are small, separate functions so a measurement swaps one.
/// </summary>
public static class LinkMath
{
    /// <summary>The range of a link: the geometric mean of the two ends' powers, zero when either end has none. <c>[H]</c></summary>
    public static double RangeMetres(double powerA, double powerB) => powerA > 0.0 && powerB > 0.0 ? System.Math.Sqrt(powerA * powerB) : 0.0;

    /// <summary>Signal strength (0 to 1) of a link of <paramref name="rangeMetres"/> at <paramref name="distanceMetres"/>: zero at or beyond the range, one at zero distance.</summary>
    public static double Strength(double distanceMetres, double rangeMetres, SignalCurve curve = SignalCurve.Linear)
    {
        if (rangeMetres <= 0.0 || distanceMetres >= rangeMetres)
            return 0.0;
        var x = 1.0 - System.Math.Max(distanceMetres, 0.0) / rangeMetres;
        return curve == SignalCurve.Smooth ? x * x * (3.0 - 2.0 * x) : x;
    }

    /// <summary>A path's strength after one more link of strength <paramref name="linkStrength"/>.</summary>
    public static double Extend(double pathStrength, double linkStrength, PathStrengthRule rule) =>
        rule == PathStrengthRule.Minimum ? System.Math.Min(pathStrength, linkStrength) : pathStrength * linkStrength;
}
