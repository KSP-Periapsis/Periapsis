// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1564: how steep the side of one of the small moon's flats is, varying along the edge. Plan 1411 levelled the flats by a biome weight blurred to one width everywhere, so every side rose at about
/// the same angle (a median of 19.6 degrees over the first 800 m of rise, 90 % of them between 8 and 26). The owner (2026-11-07): most sides should be less steep and some steeper, as in the original.
/// <para>
/// The install holds no slope data for the flats (the planet term's four altitude bands, <c>docs/14</c> 7.23.4, give a level floor and ranges, no side profile; the biome map says only where). So the edge is
/// now a distance from the flats' border (a signed distance field of the biome mask, so a ramp's width does not depend on how big the flat is) and the width of the ramp varies along the border with the
/// one varying quantity the stored term does hold, its own ruggedness field (stored seed, frequency 10, persistence 0.4: <see cref="PlanetNoiseTerm.RuggednessUnit"/>): the ruggeder the ground there, the
/// narrower the ramp. How that field maps to a width, and the three widths, are this project's <c>[H]</c> (tuned against the shares in <c>SmallMoonFlatsTests</c>).
/// </para>
/// </summary>
public static class FlatsEdgeProfile
{
    /// <summary>Terrain cache tag; changing any constant here changes it.</summary>
    public const string Tag = "surface-level-1592-v3";

    /// <summary>Ramp widths in metres (foot to floor): the gentle sides, plan 1411's single width (about 4 km), the steep sides.</summary>
    public const double WideMetres = 9000, MidMetres = 4500, NarrowMetres = 2000;

    /// <summary>The ruggedness value (0 to 1, mean about 0.5) up to which a side has the wide ramp, where it has plan 1411's, and from which it has the narrow one.</summary>
    public const double RuggedLow = 0.40, RuggedMid = 0.55, RuggedHigh = 0.70;

    /// <summary>The ramp starts this far outside the biome border (in ramp widths) and tops out this far inside it: the floor keeps the biome's full extent, the slope lies mostly outside it.</summary>
    public const double FootOutside = 0.8, TopInside = 0.2;

    private const double MapRadiusMetres = 60_000.0;

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>The ramp width (metres) at a ruggedness: wide up to <see cref="RuggedLow"/>, eased (in the logarithm of the width) to the mid at <see cref="RuggedMid"/>, then to the narrow by <see cref="RuggedHigh"/>.</summary>
    public static double WidthMetres(double ruggedness)
    {
        if (ruggedness <= RuggedMid)
            return Math.Exp(Math.Log(WideMetres) + (Math.Log(MidMetres) - Math.Log(WideMetres)) * Smooth((ruggedness - RuggedLow) / (RuggedMid - RuggedLow)));
        return Math.Exp(Math.Log(MidMetres) + (Math.Log(NarrowMetres) - Math.Log(MidMetres)) * Smooth((ruggedness - RuggedMid) / (RuggedHigh - RuggedMid)));
    }

    /// <summary>The level weight (0 at the foot, 1 on the floor, linear in the distance; the sampler eases it) from the signed distance to the border (positive inside the flats) and the ramp width.</summary>
    public static double Weight(double signedDistanceMetres, double widthMetres) =>
        Math.Clamp((signedDistanceMetres + FootOutside * widthMetres) / widthMetres, 0.0, 1.0);

    /// <summary>
    /// The signed distance (metres, positive inside, limited to 40 km) to the border of the area where <paramref name="weight"/> is at least 0.5, on a 0.5 degree raster of the moon (60 km radius),
    /// bilinear between cells. The distance is a chamfer (8 neighbours, the cells' real metres at their latitude) and the border is taken midway between an inside and an outside cell.
    /// </summary>
    public static Func<double, double, double> SignedDistance(Func<double, double, double> weight)
    {
        const int cols = 720, rows = 360;
        const double cell = 0.5 * Math.PI / 180.0, limit = 40_000.0;
        var inside = new bool[cols * rows];
        for (var r = 0; r < rows; r++)
        {
            var lat = (-90.0 + (r + 0.5) * 0.5) * Math.PI / 180.0;
            for (var c = 0; c < cols; c++)
                inside[r * cols + c] = weight(lat, (-180.0 + (c + 0.5) * 0.5) * Math.PI / 180.0) >= 0.5;
        }
        var dy = MapRadiusMetres * cell;
        var dx = new double[rows];
        for (var r = 0; r < rows; r++)
            dx[r] = MapRadiusMetres * cell * Math.Max(0.02, Math.Cos((-90.0 + (r + 0.5) * 0.5) * Math.PI / 180.0));
        // distance of every cell to the nearest cell of the other kind (0 never: an inside cell gets its distance to an outside one)
        var d = new double[cols * rows];
        for (var i = 0; i < d.Length; i++) d[i] = double.MaxValue;
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                var i = r * cols + c;
                var edge = false;
                for (var nr = Math.Max(r - 1, 0); nr <= Math.Min(r + 1, rows - 1) && !edge; nr++)
                    for (var dc = -1; dc <= 1 && !edge; dc++)
                        if (inside[nr * cols + (c + dc + cols) % cols] != inside[i]) edge = true;
                if (edge) d[i] = 0.0;
            }
        // seed: an edge cell is half a cell from the border of its own kind's neighbour; the sweeps below carry the distance out in real metres
        for (var pass = 0; pass < 3; pass++)
        {
            for (var r = 0; r < rows; r++)
                for (var k = 0; k < 2 * cols; k++) // two turns so the wrap in longitude settles
                {
                    var c = k % cols;
                    Relax(d, r, c, r, (c - 1 + cols) % cols, dx[r], cols);
                    if (r > 0)
                    {
                        Relax(d, r, c, r - 1, c, dy, cols);
                        Relax(d, r, c, r - 1, (c - 1 + cols) % cols, Math.Sqrt(dx[r] * dx[r] + dy * dy), cols);
                        Relax(d, r, c, r - 1, (c + 1) % cols, Math.Sqrt(dx[r] * dx[r] + dy * dy), cols);
                    }
                }
            for (var r = rows - 1; r >= 0; r--)
                for (var k = 2 * cols - 1; k >= 0; k--)
                {
                    var c = k % cols;
                    Relax(d, r, c, r, (c + 1) % cols, dx[r], cols);
                    if (r < rows - 1)
                    {
                        Relax(d, r, c, r + 1, c, dy, cols);
                        Relax(d, r, c, r + 1, (c - 1 + cols) % cols, Math.Sqrt(dx[r] * dx[r] + dy * dy), cols);
                        Relax(d, r, c, r + 1, (c + 1) % cols, Math.Sqrt(dx[r] * dx[r] + dy * dy), cols);
                    }
                }
        }
        // d is now the distance to an edge cell (of either kind); an inside cell's distance to the border is d plus half a cell, an outside cell's the same, with the sign
        var sd = new float[cols * rows];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                var i = r * cols + c;
                var m = Math.Min(d[i] + 0.5 * dy, limit);
                sd[i] = (float)(inside[i] ? m : -m);
            }
        // Plan 1592: the border of a raster mask is a staircase of whole cells, so the chamfer's gradient swung from cell to cell (a checkerboard of light and shade on the ramp).
        // A few box blurs of the field smooth that without moving the border (the field is odd about it) and keep its gradient near 1.
        for (var pass = 0; pass < BlurPasses; pass++) sd = BoxBlur(sd, cols, rows);
        return (lat, lon) =>
        {
            var fy = (lat * 180.0 / Math.PI + 90.0) / 0.5 - 0.5;
            var fx = ((lon * 180.0 / Math.PI + 180.0) % 360.0 + 360.0) % 360.0 / 0.5 - 0.5;
            var y0 = (int)Math.Floor(fy); var x0 = (int)Math.Floor(fx);
            var ty = fy - y0; var tx = fx - x0;
            double At(int x, int y) => sd[Math.Clamp(y, 0, rows - 1) * cols + ((x % cols) + cols) % cols];
            return (At(x0, y0) * (1 - tx) + At(x0 + 1, y0) * tx) * (1 - ty) + (At(x0, y0 + 1) * (1 - tx) + At(x0 + 1, y0 + 1) * tx) * ty;
        };
    }

    private const int BlurPasses = 4;

    private static float[] BoxBlur(float[] src, int cols, int rows)
    {
        var dst = new float[src.Length];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < cols; c++)
            {
                double sum = 0;
                for (var dr = -1; dr <= 1; dr++)
                {
                    var rr = Math.Clamp(r + dr, 0, rows - 1);
                    for (var dc = -1; dc <= 1; dc++)
                        sum += src[rr * cols + (c + dc + cols) % cols];
                }
                dst[r * cols + c] = (float)(sum / 9.0);
            }
        return dst;
    }

    private static void Relax(double[] d, int r, int c, int nr, int nc, double step, int cols)
    {
        var n = d[nr * cols + nc];
        if (n == double.MaxValue) return;
        var v = n + step;
        if (v < d[r * cols + c]) d[r * cols + c] = v;
    }
}
