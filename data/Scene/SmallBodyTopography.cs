// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1428: the project's own shaping of the ground of the four other bodies that have no stored height map (ids 4, 9, 15 and 16), by biome, the way plan 1419 did for the small moon
/// (<see cref="SmallMoonTopography"/>). Not a decode of the original's terrain code: the public descriptions (label [P] wiki) say what each body looks like, and the biome map says where; the noise
/// (<see cref="ProceduralBodyTerrain"/>) keeps the broad shape and the detail. A biome group's height is its base plus an amplitude times a soft-limited low-pass of the noise, plus a share of the finer noise.
/// </summary>
public static class SmallBodyTopography
{
    /// <summary>A biome group: biome-name patterns (case-insensitive, first matching group wins), the centre height, the swing around it and the share of the fine noise kept (low = smooth ground).</summary>
    public sealed record Group(string[] Patterns, double Base, double Amp, double Residual);

    /// <summary>One body: its noise centre and half-range, how hard the soft limit bites (higher gives cliffs between two levels), the group table, the height limits and an optional last step (a basin, a summit).</summary>
    public sealed record Profile(int BodyId, string Tag, double NoiseMean, double NoiseRange, double Sharp, double MinMetres, double MaxMetres, Group[] Groups, Func<double, double, double, double>? Feature = null);

    /// <summary>Body 4 (the veiled world's captured moon, 13 km): very uneven; steep slopes and smooth areas. Lowlands smooth, highlands rough and steep.</summary>
    public static readonly Profile Gilly = new(4, "small-body-topography-1428-v1", 3691, 1250, 1.0, 1200, 6400, new[]
    {
        new Group(new[] { "lowland" }, 3000, 600, 0.10),
        new Group(new[] { "midland" }, 3800, 1000, 0.40),
        new Group(new[] { "highland" }, 4700, 1500, 0.90),
    });

    /// <summary>Body 9 (the rust world's moon, 130 km): very rocky, no craters; the highest point 12.75 km above the lowest; valley bottoms flattest. Datum of the lowest point is [H].</summary>
    public static readonly Profile Rocky = new(9, "small-body-topography-1428-v1", 7151, 1900, 1.3, 300, 13050, new[]
    {
        new Group(new[] { "lowland" }, 1950, 1800, 0.04),
        new Group(new[] { "ridge" }, 9800, 3000, 0.35),
        new Group(new[] { "range" }, 10300, 3000, 0.35),
        new Group(new[] { "midland" }, 6200, 2800, 0.25),
        new Group(new[] { "pole" }, 4800, 2000, 0.20),
    });

    public const double BopPeakLatDeg = 64.57, BopPeakLonDeg = -23.87, BopPeakMetres = 21758;
    private const double BopCraterLatDeg = 25, BopCraterLonDeg = -70, BopCraterRadiusDeg = 48.2;

    /// <summary>Body 15 (the tumbling moon, 65 km): mostly mountains, few flats; a huge impact crater in the northern hemisphere west of the prime meridian (about a sixth of the surface); the highest point 21,758 m at 64.57 N 23.87 W.</summary>
    public static readonly Profile Tumbling = new(15, "small-body-topography-1428-v1", 11877, 3570, 1.0, 3000, BopPeakMetres, new[]
    {
        new Group(new[] { "peak" }, 16500, 4500, 0.50),
        new Group(new[] { "ridge" }, 14500, 3500, 0.45),
        new Group(new[] { "slope" }, 11500, 3500, 0.40),
        new Group(new[] { "valley" }, 7500, 2500, 0.20),
        new Group(new[] { "pole" }, 10500, 3000, 0.35),
    }, TumblingFeature);

    /// <summary>Body 16 (the polar moon, 44 km): wrinkled, spiky peaks, cliffs up to 4 km, circular ranges around bowl valleys; a low orbit under 3 km meets terrain; less irregular than the tumbling moon.</summary>
    public static readonly Profile Polar = new(16, "small-body-topography-1428-v1", 2332, 740, 2.4, 700, 4600, new[]
    {
        new Group(new[] { "lowland" }, 1300, 600, 0.45),
        new Group(new[] { "midland" }, 2400, 1300, 0.55),
        new Group(new[] { "highland" }, 3500, 1100, 0.90),
        new Group(new[] { "pole" }, 2200, 1000, 0.50),
    });

    public static readonly Profile[] Profiles = { Gilly, Rocky, Tumbling, Polar };

    public static Profile? ProfileOf(int bodyId)
    {
        foreach (var p in Profiles)
            if (p.BodyId == bodyId) return p;
        return null;
    }

    /// <summary>The group index of a biome name in a profile, or -1.</summary>
    public static int GroupOf(Profile p, string biomeName)
    {
        for (var i = 0; i < p.Groups.Length; i++)
            foreach (var pattern in p.Groups[i].Patterns)
                if (biomeName.Contains(pattern, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private static double AngleDeg(double latRad, double lonRad, double latDeg, double lonDeg)
    {
        var la = latDeg * Math.PI / 180;
        var c = Math.Sin(la) * Math.Sin(latRad) + Math.Cos(la) * Math.Cos(latRad) * Math.Cos(lonRad - lonDeg * Math.PI / 180);
        return Math.Acos(Math.Clamp(c, -1, 1)) * 180 / Math.PI;
    }

    /// <summary>The crater basin (floor pulled down, a raised rim) and then the summit (the one highest point, every other height capped just below it).</summary>
    private static double TumblingFeature(double latRad, double lonRad, double h)
    {
        var ang = AngleDeg(latRad, lonRad, BopCraterLatDeg, BopCraterLonDeg);
        var inside = 1 - Smooth((ang - BopCraterRadiusDeg + 5) / 5);
        if (inside > 0)
            h += (6800 + 0.35 * (h - 11877) - h) * inside;
        var rim = Math.Exp(-Math.Pow((ang - BopCraterRadiusDeg) / 3.5, 2));
        h += 3200 * rim;
        h = Math.Min(h, BopPeakMetres - 400);
        var d = AngleDeg(latRad, lonRad, BopPeakLatDeg, BopPeakLonDeg);
        var bump = Math.Exp(-Math.Pow(d / 1.3, 2));
        return h + (BopPeakMetres - h) * bump;
    }

    /// <summary>The shaped height: <paramref name="lowPassMetres"/> is the broad noise, <paramref name="fineMetres"/> what the noise has finer, <paramref name="weights"/> each group's blurred biome weight.</summary>
    public static double Shape(Profile p, double latRad, double lonRad, double lowPassMetres, double fineMetres, ReadOnlySpan<double> weights)
    {
        var soft = Math.Tanh(p.Sharp * (lowPassMetres - p.NoiseMean) / p.NoiseRange);
        double sum = 0, acc = 0;
        for (var i = 0; i < p.Groups.Length; i++)
        {
            var w = weights[i];
            if (w <= 0) continue;
            var g = p.Groups[i];
            sum += w; acc += w * (g.Base + g.Amp * soft + g.Residual * fineMetres);
        }
        var h = sum <= 0 ? lowPassMetres + fineMetres : acc / sum;
        h = Math.Clamp(h, p.MinMetres, p.MaxMetres);
        return p.Feature == null ? h : Math.Min(p.MaxMetres, Math.Max(p.MinMetres, p.Feature(latRad, lonRad, h)));
    }
}
