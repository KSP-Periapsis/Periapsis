// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1419: the project's own shaping of the small moon's ground by biome (an owner-accepted stand-in, not a decode of the original's terrain code). The public description (label [P] wiki):
/// flats level at the datum; plateaus about 5 km high with flat tops and steep sides (the highest over 5.7 km, one near the north pole); lowlands below midlands below highlands, slopes between;
/// ground away from flats and plateaus typically 2,000 to 2,500 m. The noise (<see cref="ProceduralBodyTerrain"/>) keeps the detail; the biome decides the level band and where mesas stand.
/// Biome name patterns live in <see cref="GroupOf"/> only.
/// </summary>
public static class SmallMoonTopography
{
    /// <summary>Version tag, written into the terrain cache fingerprint.</summary>
    public const string Tag = "small-moon-topography-1419-v3";

    /// <summary>The tallest height the shaping can give (the mesa top cap), for the terrain bound.</summary>
    public const double MaxMetres = 5800;

    /// <summary>Plan 1419b: the share of the noise finer than the low-pass raster that stays in the ground (the rest is smoothed away).</summary>
    public const double ResidualScale = 0.15;

    public enum Group { Lowlands, Midlands, Highlands, Slopes, Poles, Count }

    /// <summary>The group of a biome name, or null for the flats (levelled elsewhere) and anything unknown.</summary>
    public static Group? GroupOf(string biomeName)
    {
        if (biomeName.Contains("flats", StringComparison.OrdinalIgnoreCase)) return null;
        if (biomeName.Contains("lowland", StringComparison.OrdinalIgnoreCase)) return Group.Lowlands;
        if (biomeName.Contains("midland", StringComparison.OrdinalIgnoreCase)) return Group.Midlands;
        if (biomeName.Contains("highland", StringComparison.OrdinalIgnoreCase)) return Group.Highlands;
        if (biomeName.Contains("slope", StringComparison.OrdinalIgnoreCase)) return Group.Slopes;
        if (biomeName.Contains("pole", StringComparison.OrdinalIgnoreCase)) return Group.Poles;
        return null;
    }

    /// <summary>Centre height (m) of each group's band.</summary>
    public static double Base(Group g) => g switch
    {
        Group.Lowlands => 1300, Group.Midlands => 2200, Group.Highlands => 2800, Group.Slopes => 2500, _ => 1800,
    };

    private const double NoiseMean = 1200, DetailRange = 2000, DetailScale = 0.5;
    private const double MesaNoiseRamp = 700, MesaTop = 5000, MesaTopSlope = 0.25, MesaTopMax = 5800;
    private const double PoleMesaLatDeg = 85, PoleMesaLonDeg = 0, PoleMesaRadiusDeg = 5, PoleMesaEdgeDeg = 1;

    /// <summary>Noise height above which a group stands as a plateau: the highlands nearly everywhere, the midlands on their higher part (the community map has 84 % and 29 % of them high), none elsewhere.</summary>
    private static double? MesaStart(Group g) => g switch { Group.Highlands => 400, Group.Midlands => 1900, _ => null };

    private static double Detail(double h) => DetailScale * DetailRange * Math.Tanh((h - NoiseMean) / DetailRange);

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>The shaped height for noise height <paramref name="noiseMetres"/>, given each group's blurred biome weight (their sum may be below 1 near flats).</summary>
    public static double Shape(double latRad, double lonRad, double noiseMetres, ReadOnlySpan<double> weights)
    {
        double sum = 0, acc = 0;
        var d = Detail(noiseMetres);
        var top = MesaTop + Math.Min(MesaTopMax - MesaTop, MesaTopSlope * Math.Max(0, noiseMetres - 2000));
        for (var i = 0; i < (int)Group.Count; i++)
        {
            var w = weights[i];
            if (w <= 0) continue;
            var h = Base((Group)i) + d;
            if (MesaStart((Group)i) is { } start) h += (top - h) * Smooth((noiseMetres - start) / MesaNoiseRamp);
            sum += w; acc += w * h;
        }
        var result = sum <= 0 ? noiseMetres : acc / sum;
        // the one north-pole mesa: a flat-topped disc with a steep edge
        var lon = lonRad * 180 / Math.PI;
        var cosd = Math.Sin(PoleMesaLatDeg * Math.PI / 180) * Math.Sin(latRad) + Math.Cos(PoleMesaLatDeg * Math.PI / 180) * Math.Cos(latRad) * Math.Cos((lon - PoleMesaLonDeg) * Math.PI / 180);
        var ang = Math.Acos(Math.Clamp(cosd, -1, 1)) * 180 / Math.PI;
        var m = 1 - Smooth((ang - PoleMesaRadiusDeg) / PoleMesaEdgeDeg);
        if (m > 0)
            result += (MesaTop + 0.03 * d - result) * m;
        return result;
    }
}
