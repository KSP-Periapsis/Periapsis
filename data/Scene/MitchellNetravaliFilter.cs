// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Mitchell-Netravali cubic reconstruction filter (Mitchell &amp; Netravali, "Reconstruction Filters
/// in Computer Graphics", ACM SIGGRAPH Computer Graphics 22(4), 1988), fixed at B=1, C=0 — the
/// uniform cubic B-spline case, the smoothest/blurriest member of that family (plan 008). B and C
/// are baked-in constants here, not a general parameterised API: <see cref="BodyElevationSampler"/>
/// is this class's only caller today, and this project's convention is not to build for hypothetical
/// future ones.
///
/// Two properties this class's callers (and its own tests) rely on, and that aren't obvious from the
/// code alone:
/// <list type="bullet">
/// <item><description><b>Partition of unity.</b> The four weights <see cref="GetAxisTaps"/> returns
/// for any fractional offset always sum to exactly 1 (within floating-point tolerance). A caller can
/// therefore take a weighted sum over raw samples first and apply an affine conversion to the result
/// once, instead of per-tap.</description></item>
/// <item><description><b>Not interpolating.</b> Unlike Catmull-Rom (B=0, C=0.5), this filter does
/// <i>not</i> reproduce a sample's exact value when the query point sits exactly on that sample's own
/// centre — it blends in the neighbours even then. This is deliberate smoothing behaviour (plan 008),
/// not a defect to "fix" back toward interpolation.</description></item>
/// </list>
/// </summary>
public static class MitchellNetravaliFilter
{
    /// <summary>
    /// The 1D Mitchell-Netravali kernel at B=1, C=0, for <paramref name="x"/> the signed distance in
    /// texels from the sample point. Piecewise cubic, continuous (including its first derivative) at
    /// <c>|x| == 1</c>, and exactly zero for <c>|x| &gt;= 2</c> (plan 008, citing Mitchell &amp;
    /// Netravali, SIGGRAPH Computer Graphics 22(4), 1988).
    /// </summary>
    public static double Kernel(double x)
    {
        double ax = Math.Abs(x);

        if (ax < 1.0)
            return (3.0 * ax * ax * ax - 6.0 * ax * ax + 4.0) / 6.0;

        if (ax < 2.0)
            return (-ax * ax * ax + 6.0 * ax * ax - 12.0 * ax + 8.0) / 6.0;

        return 0.0;
    }

    /// <summary>
    /// For one fractional texel coordinate along a single axis, returns the four integer texel
    /// indices whose kernel support covers <paramref name="fractionalCoordinate"/> and their four
    /// corresponding kernel weights (summing to 1, see class doc). Called once per axis; a caller
    /// building the 2D weight for a tap takes the outer product of the two axes' weights (16 taps
    /// total for a full 2D sample).
    ///
    /// The returned indices are the raw integer results of <c>floor(fractionalCoordinate) - 1</c>
    /// through <c>floor(fractionalCoordinate) + 2</c> — not yet wrapped or clamped to any map's
    /// bounds. A tap can land outside a map's valid index range even when the sample point itself is
    /// nowhere near the edge (for small maps, or near the map's own edge); turning each index into a
    /// valid one (wrap for a looping axis, clamp for a non-looping one) is the caller's job, per-tap,
    /// not this class's — this class knows nothing about map bounds.
    /// </summary>
    /// <param name="fractionalCoordinate">The sample position in texel units, using the texel-centre
    /// convention (e.g. <c>u * width - 0.5</c>) — a caller decides that convention, this method just
    /// operates on whatever fractional value it's given.</param>
    /// <returns>The four integer texel indices and their four kernel weights, index-aligned.</returns>
    public static (int[] Offsets, double[] Weights) GetAxisTaps(double fractionalCoordinate)
    {
        int baseIndex = (int)Math.Floor(fractionalCoordinate);

        var offsets = new int[4];
        var weights = new double[4];

        for (int i = 0; i < 4; i++)
        {
            int index = baseIndex - 1 + i;
            offsets[i] = index;
            weights[i] = Kernel(index - fractionalCoordinate);
        }

        return (offsets, weights);
    }

    /// <summary>
    /// Allocation-free form of <see cref="GetAxisTaps(double)"/>: writes the same four indices and
    /// weights into caller-owned spans (typically <c>stackalloc</c>). The per-sample terrain path runs
    /// this millions of times on worker threads, where the array-returning form produced ~400 bytes
    /// of garbage per elevation sample and stalled the game in collections (plan 058).
    /// </summary>
    public static void GetAxisTaps(double fractionalCoordinate, Span<int> offsets, Span<double> weights)
    {
        if (offsets.Length < 4 || weights.Length < 4)
            throw new ArgumentException("need room for 4 taps");
        int baseIndex = (int)Math.Floor(fractionalCoordinate);
        for (int i = 0; i < 4; i++)
        {
            int index = baseIndex - 1 + i;
            offsets[i] = index;
            weights[i] = Kernel(index - fractionalCoordinate);
        }
    }
}
