// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 256: this project's own procedural relief, added on top of a body's elevation map. Three
/// terms, each fitted to the per-layer statistics of
/// <c>docs/observations/OBS-2026-10-14-terrain-grid-and-body-lift-reconstruction.md</c> §1
/// (home body, 2,121 points; capped at <c>[P]</c>):
/// <list type="bullet">
/// <item>a positive rolling layer everywhere (mean 241.6 m, sd 52.9 m in the record);</item>
/// <item>a signed ridged layer (mean −2.9 m, sd 36.6 m);</item>
/// <item>a layer whose envelope grows with map height (<see cref="HeightEnvelope"/>): about 0 below
///   −700 m, a few tens of metres on lowland, 0.7–1.2 km on the highest grid points.</item>
/// </list>
/// The noise is a value-noise fBm over the unit-sphere direction, so it has no seam at the
/// date line and no pinch at the poles. Nothing here is a decoded formula; only the target
/// statistics come from the record.
/// </summary>
public sealed class TerrainDetail
{
    /// <summary>Changing any constant must change this, so terrain caches rebuild.</summary>
    public const int Version = 3; // 3: plan 776 widened the shore fade (it lives in the sampler, and is part of what the cache holds)

    public const double RollingMeanMetres = 241.6;
    public const double RollingSdMetres = 52.9;
    public const double RidgedSdMetres = 36.6;

    /// <summary>
    /// (map height m, envelope m) knots. Up to 2,375 m they are the binned means of the
    /// noise-vs-height layer in the record; above that the record has 5 points, so the last two
    /// knots are this project's extrapolation, tuned live (plan 256) so the highest summits land near
    /// 6.7–7 km rather than overshooting to 8.5 km.
    /// </summary>
    private static readonly double[] KnotH = { -700, -125, 125, 375, 625, 875, 1125, 1625, 1875, 2125, 2375, 3000, 3600 };
    private static readonly double[] KnotV = { 0, 16, 30, 51, 76, 115, 159, 246, 337, 685, 1200, 1700, 2200 };

    private readonly int _seed;

    public TerrainDetail(int seed) => _seed = seed;

    public int Seed => _seed;

    /// <summary>Envelope of the height-scaled layer at map height <paramref name="mapMetres"/>.</summary>
    public static double HeightEnvelope(double mapMetres)
    {
        if (mapMetres <= KnotH[0]) return 0;
        int last = KnotH.Length - 1;
        if (mapMetres >= KnotH[last]) return KnotV[last];
        int i = 1;
        while (KnotH[i] < mapMetres) i++;
        var t = (mapMetres - KnotH[i - 1]) / (KnotH[i] - KnotH[i - 1]);
        return KnotV[i - 1] + (KnotV[i] - KnotV[i - 1]) * t;
    }

    /// <summary>Relief in metres at a body-fixed direction, given the map height there.</summary>
    public double DetailMetres(double latitudeRadians, double longitudeRadians, double mapMetres)
    {
        var cl = Math.Cos(latitudeRadians);
        var x = cl * Math.Cos(longitudeRadians);
        var y = cl * Math.Sin(longitudeRadians);
        var z = Math.Sin(latitudeRadians);

        // fBm in [-1, 1] with sd ~0.3: scale so each term hits its target sd.
        var rolling = RollingMeanMetres + RollingSdMetres / 0.3 * Fbm(x, y, z, 6.0, 4, _seed);
        if (rolling < 0) rolling = 0;
        var ridgedRaw = 1.0 - 2.0 * Math.Abs(Fbm(x, y, z, 14.0, 4, _seed + 101));
        var ridged = RidgedSdMetres / 0.6 * (ridgedRaw - 0.4);
        var high = HeightEnvelope(mapMetres) * (1.0 + 1.0 * Fbm(x, y, z, 24.0, 5, _seed + 211));
        if (high < 0) high = 0;
        return rolling + ridged + high;
    }

    private static double Fbm(double x, double y, double z, double frequency, int octaves, int seed)
    {
        double sum = 0, amp = 0.5, norm = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise(x * frequency, y * frequency, z * frequency, seed + o * 7919);
            norm += amp;
            amp *= 0.5;
            frequency *= 2.0;
        }
        return sum / norm;
    }

    /// <summary>Trilinear value noise with smoothstep fade, in [-1, 1].</summary>
    private static double ValueNoise(double x, double y, double z, int seed)
    {
        var xi = (int)Math.Floor(x); var yi = (int)Math.Floor(y); var zi = (int)Math.Floor(z);
        var fx = Fade(x - xi); var fy = Fade(y - yi); var fz = Fade(z - zi);
        double Lerp(double a, double b, double t) => a + (b - a) * t;
        var c00 = Lerp(Hash(xi, yi, zi, seed), Hash(xi + 1, yi, zi, seed), fx);
        var c10 = Lerp(Hash(xi, yi + 1, zi, seed), Hash(xi + 1, yi + 1, zi, seed), fx);
        var c01 = Lerp(Hash(xi, yi, zi + 1, seed), Hash(xi + 1, yi, zi + 1, seed), fx);
        var c11 = Lerp(Hash(xi, yi + 1, zi + 1, seed), Hash(xi + 1, yi + 1, zi + 1, seed), fx);
        return Lerp(Lerp(c00, c10, fy), Lerp(c01, c11, fy), fz);
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static double Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA6Bu; h = (h << 13) | (h >> 19);
            h ^= (uint)y * 0xC2B2AE35u; h = (h << 13) | (h >> 19);
            h ^= (uint)z * 0x27D4EB2Fu;
            h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
            return h / 2147483647.5 - 1.0;
        }
    }
}
