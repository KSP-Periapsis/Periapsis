// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Scanning;

/// <summary>The layers of the big map (plan 1404, S4 of plan 1400): what the scanned cells show.</summary>
public enum ScanMapLayer
{
    /// <summary>Terrain height: a colour ramp where the high-resolution altimetry scan covered the cell, grey where only the low-resolution one did.</summary>
    Altimetry,

    /// <summary>Slope of the terrain, from the heights of the neighbouring cells (the high-resolution altimetry scan).</summary>
    Slope,

    /// <summary>The biome map's own colours (the biome scan).</summary>
    Biome,

    /// <summary>One resource's abundance (the low- or high-resolution resource scan).</summary>
    Resource,

    /// <summary>Where the imager (SCANsat's visual scan, plan 1699) has covered the ground: one flat colour on the covered cells, no picture of the ground.</summary>
    Imager,
}

/// <summary>One resource the big map can show on a body: the value at a point (a fraction of 1, difficulty applied) and the ends of the colour ramp.</summary>
public sealed record ScanMapResource(string Name, Func<double, double, double> AbundanceAt, double LowFraction, double HighFraction);

/// <summary>
/// Where the big map reads the ground from (plan 1404): a body's terrain height, biome colour and resource abundance at an elevation-convention latitude and longitude in radians
/// (<c>BodyFixedFrame.ToElevationSpherical</c>, the convention the scan grid is in). Every delegate must be safe to call from a worker thread.
/// </summary>
public sealed class ScanMapSources
{
    /// <summary>The body's name (the key of its coverage).</summary>
    public required string Body { get; init; }

    /// <summary>The body's radius in metres (slope needs the size of a cell).</summary>
    public required double Radius { get; init; }

    /// <summary>The height above sea level in metres at a point; null when the body has no terrain.</summary>
    public Func<double, double, double?>? HeightAt { get; init; }

    /// <summary>The colour of the biome at a point, or null for none (a body with no biome map).</summary>
    public Func<double, double, (byte R, byte G, byte B)?>? BiomeAt { get; init; }

    /// <summary>The resources the body has.</summary>
    public IReadOnlyList<ScanMapResource> Resources { get; init; } = Array.Empty<ScanMapResource>();
}

/// <summary>The ground the big map draws, sampled once per body at <see cref="Width"/> by <see cref="Height"/> (two pixels to a one-degree scan cell): heights, slopes, biome colours and resources. Row 0 is the north.</summary>
public sealed class ScanMapBase
{
    /// <summary>Pixels across (two per degree of longitude, so a scan cell is 2 by 2 pixels).</summary>
    public const int Width = 720;

    /// <summary>Pixels up.</summary>
    public const int Height = 360;

    /// <summary>The height of each pixel in metres, or null when the body has no terrain.</summary>
    public float[]? Heights { get; private init; }

    /// <summary>The slope of each pixel in degrees (null without heights).</summary>
    public float[]? Slopes { get; private init; }

    /// <summary>The packed biome colour of each pixel (0xRRGGBB), -1 for none; null when the body has no biome map.</summary>
    public int[]? Biomes { get; private init; }

    /// <summary>The lowest and highest height.</summary>
    public float MinHeight { get; private init; }

    public float MaxHeight { get; private init; }

    /// <summary>The raster of each resource, by name, with the ramp ends.</summary>
    public IReadOnlyDictionary<string, (float[] Values, double Low, double High)> Resources { get; private init; } = new Dictionary<string, (float[], double, double)>();

    /// <summary>The geodetic longitude in degrees of the centre of column <paramref name="x"/>, -180 to 180 (west to east, left to right).</summary>
    public static double LongitudeOfColumn(int x) => -180.0 + (x + 0.5) * 360.0 / Width;

    /// <summary>The latitude in degrees of the centre of row <paramref name="y"/> (row 0 is the north).</summary>
    public static double LatitudeOfRow(int y) => 90.0 - (y + 0.5) * 180.0 / Height;

    /// <summary>The elevation-convention longitude in degrees of a geodetic one (<c>90 - lon</c>, docs/17), wrapped to -180..180.</summary>
    public static double ElevationLongitudeOf(double geodeticDegrees) => Wrap(90.0 - geodeticDegrees);

    /// <summary>The geodetic longitude in degrees of an elevation-convention one (the same formula), wrapped to -180..180.</summary>
    public static double GeodeticLongitudeOf(double elevationDegrees) => Wrap(90.0 - elevationDegrees);

    /// <summary>A longitude in degrees wrapped to -180..180.</summary>
    public static double WrapDegrees(double degrees) => Wrap(degrees);

    private static double Wrap(double degrees)
    {
        var d = (degrees + 180.0) % 360.0;
        if (d < 0.0)
            d += 360.0;
        return d - 180.0;
    }

    /// <summary>Samples the ground. Heavy (a few hundred thousand terrain samples): call from a worker thread.</summary>
    public static ScanMapBase Build(ScanMapSources source)
    {
        const double Rad = System.Math.PI / 180.0;
        var count = Width * Height;
        float[]? heights = null;
        float[]? slopes = null;
        var min = 0f;
        var max = 0f;
        if (source.HeightAt is { } heightAt)
        {
            heights = new float[count];
            var any = false;
            min = float.MaxValue;
            max = float.MinValue;
            for (var y = 0; y < Height; y++)
            {
                var lat = LatitudeOfRow(y) * Rad;
                for (var x = 0; x < Width; x++)
                {
                    var h = heightAt(lat, ElevationLongitudeOf(LongitudeOfColumn(x)) * Rad);
                    if (h is not { } v)
                        continue;
                    any = true;
                    heights[y * Width + x] = (float)v;
                    min = System.Math.Min(min, (float)v);
                    max = System.Math.Max(max, (float)v);
                }
            }
            if (!any)
            {
                heights = null;
                min = max = 0f;
            }
            else
            {
                slopes = SlopesOf(heights, source.Radius);
            }
        }
        int[]? biomes = null;
        if (source.BiomeAt is { } biomeAt)
        {
            biomes = new int[count];
            var any = false;
            for (var y = 0; y < Height; y++)
            {
                var lat = LatitudeOfRow(y) * Rad;
                for (var x = 0; x < Width; x++)
                {
                    var c = biomeAt(lat, ElevationLongitudeOf(LongitudeOfColumn(x)) * Rad);
                    biomes[y * Width + x] = c is { } v ? (v.R << 16) | (v.G << 8) | v.B : -1;
                    any |= c is not null;
                }
            }
            if (!any)
                biomes = null;
        }
        var resources = new Dictionary<string, (float[], double, double)>(StringComparer.Ordinal);
        foreach (var resource in source.Resources)
        {
            var values = new float[count];
            for (var y = 0; y < Height; y++)
            {
                var lat = LatitudeOfRow(y) * Rad;
                for (var x = 0; x < Width; x++)
                    values[y * Width + x] = (float)resource.AbundanceAt(lat, ElevationLongitudeOf(LongitudeOfColumn(x)) * Rad);
            }
            resources[resource.Name] = (values, resource.LowFraction, resource.HighFraction);
        }
        return new ScanMapBase { Heights = heights, Slopes = slopes, Biomes = biomes, MinHeight = min, MaxHeight = max, Resources = resources };
    }

    /// <summary>The slope in degrees of every pixel from the heights of its four neighbours (central differences over the size of a pixel on the ground; the longitude wraps, the poles clamp).</summary>
    public static float[] SlopesOf(float[] heights, double radius)
    {
        var slopes = new float[heights.Length];
        var dLat = System.Math.PI / Height;
        var dLon = 2.0 * System.Math.PI / Width;
        for (var y = 0; y < Height; y++)
        {
            var lat = LatitudeOfRow(y) * System.Math.PI / 180.0;
            var ds = System.Math.Max(0.05, System.Math.Cos(lat)) * radius * dLon * 2.0;
            var dn = radius * dLat * 2.0;
            var up = System.Math.Max(0, y - 1);
            var down = System.Math.Min(Height - 1, y + 1);
            for (var x = 0; x < Width; x++)
            {
                var west = (x + Width - 1) % Width;
                var east = (x + 1) % Width;
                var dzx = (heights[y * Width + east] - heights[y * Width + west]) / ds;
                var dzy = (heights[up * Width + x] - heights[down * Width + x]) / dn;
                slopes[y * Width + x] = (float)(System.Math.Atan(System.Math.Sqrt(dzx * dzx + dzy * dzy)) * 180.0 / System.Math.PI);
            }
        }
        return slopes;
    }
}

/// <summary>The coverage a render reads: snapshots (<see cref="ScanCoverage.Clone"/>) of the maps of one body, taken on the thread that scans. A missing map is an empty one.</summary>
public sealed class ScanMapCoverage
{
    public ScanCoverage? AltimetryLoRes { get; init; }
    public ScanCoverage? AltimetryHiRes { get; init; }
    public ScanCoverage? Biome { get; init; }
    public ScanCoverage? ResourceLoRes { get; init; }
    public ScanCoverage? ResourceHiRes { get; init; }

    /// <summary>The imager's coverage (plan 1699): where the visual scan has covered the ground.</summary>
    public ScanCoverage? Imager { get; init; }

    /// <summary>The snapshot of a body's maps.</summary>
    public static ScanMapCoverage Snapshot(ScanCoverageStore store, string body) => new()
    {
        AltimetryLoRes = store.Find(body, ScanBits.AltimetryLoRes)?.Clone(),
        AltimetryHiRes = store.Find(body, ScanBits.AltimetryHiRes)?.Clone(),
        Biome = store.Find(body, ScanBits.Biome)?.Clone(),
        ResourceLoRes = store.Find(body, ScanBits.ResourceLoRes)?.Clone(),
        ResourceHiRes = store.Find(body, ScanBits.ResourceHiRes)?.Clone(),
        Imager = store.Find(body, ScanBits.VisualHiRes)?.Clone(),
    };

    /// <summary>A number that changes whenever a cell of this body's maps is covered (the maps only grow, so the sum of their counts is one); the map window rebuilds its picture when it changes.</summary>
    public static long Signature(ScanCoverageStore store, string body)
    {
        long sum = 0;
        foreach (var bit in new[] { ScanBits.AltimetryLoRes, ScanBits.AltimetryHiRes, ScanBits.Biome, ScanBits.ResourceLoRes, ScanBits.ResourceHiRes, ScanBits.VisualHiRes })
            sum += store.Find(body, bit)?.Count ?? 0;
        return sum;
    }
}

/// <summary>The scan-type bits the big map reads (the values of the mod's published scan types, plan 1402; the data layer's names for them are <c>ScanTypes</c>, which <c>sim</c> does not reference).</summary>
public static class ScanBits
{
    public const int AltimetryLoRes = 1, AltimetryHiRes = 2, Biome = 8, ResourceLoRes = 128, ResourceHiRes = 256;

    /// <summary>The imager's visual scan (plan 1699): the high-resolution visual type (SCANsat's <c>VisualHiRes</c>, the High Resolution Imager's sensor). Only coverage is kept, never imagery.</summary>
    public const int VisualHiRes = 64;
}

/// <summary>The colours of the big map (our own palettes <b>[H]</b>; SCANsat's published source draws its map from a palette lookup with a grey table for low-resolution altimetry, github.com/S-C-A-N/SCANsat SCAN_Map/SCANmap.cs, read as text 2026-11-02).</summary>
public static class ScanMapPalette
{
    /// <summary>A cell nothing has scanned (SCANsat fills unscanned ground with grey or clear; ours is dark so the scanned ground shows).</summary>
    public static readonly (byte R, byte G, byte B) Unscanned = (22, 25, 32);

    /// <summary>The colour of a cell the imager covered (plan 1699): one flat colour, so the layer shows coverage and no picture of the ground.</summary>
    public static readonly (byte R, byte G, byte B) Imaged = (60, 190, 200);

    private static readonly (double At, byte R, byte G, byte B)[] Land =
    {
        (0.00, 70, 140, 60),
        (0.20, 150, 175, 70),
        (0.45, 200, 170, 90),
        (0.70, 150, 110, 80),
        (1.00, 245, 245, 245),
    };

    private static readonly (double At, byte R, byte G, byte B)[] Slopes =
    {
        (0.0, 70, 160, 80),
        (10.0, 210, 210, 70),
        (25.0, 230, 120, 40),
        (45.0, 190, 30, 30),
    };

    private static (byte R, byte G, byte B) Ramp((double At, byte R, byte G, byte B)[] stops, double position)
    {
        if (position <= stops[0].At)
            return (stops[0].R, stops[0].G, stops[0].B);
        for (var i = 1; i < stops.Length; i++)
        {
            if (position > stops[i].At)
                continue;
            var f = (position - stops[i - 1].At) / (stops[i].At - stops[i - 1].At);
            byte Mix(byte a, byte b) => (byte)System.Math.Round(a + (b - a) * f);
            return (Mix(stops[i - 1].R, stops[i].R), Mix(stops[i - 1].G, stops[i].G), Mix(stops[i - 1].B, stops[i].B));
        }
        var last = stops[^1];
        return (last.R, last.G, last.B);
    }

    /// <summary>The colour of a height: water (below 0) in blues deeper the lower, land from green through tan and brown to white at the highest point; a body whose lowest point is above 0 spreads the land ramp over its whole range.</summary>
    public static (byte R, byte G, byte B) Altitude(double height, double minHeight, double maxHeight)
    {
        if (height < 0.0 && minHeight < 0.0)
        {
            var depth = System.Math.Clamp(height / minHeight, 0.0, 1.0);
            byte Mix(byte shallow, byte deep) => (byte)System.Math.Round(shallow + (deep - shallow) * depth);
            return (Mix(110, 15), Mix(170, 40), Mix(225, 110));
        }
        var low = System.Math.Max(0.0, minHeight);
        var span = maxHeight - low;
        return Ramp(Land, span <= 1e-9 ? 0.0 : System.Math.Clamp((height - low) / span, 0.0, 1.0));
    }

    /// <summary>The grey of a height (the low-resolution altimetry scan): black at the lowest point to white at the highest.</summary>
    public static (byte R, byte G, byte B) Grey(double height, double minHeight, double maxHeight)
    {
        var t = maxHeight - minHeight <= 1e-9 ? 0.5 : System.Math.Clamp((height - minHeight) / (maxHeight - minHeight), 0.0, 1.0);
        var v = (byte)System.Math.Round(40.0 + 200.0 * t);
        return (v, v, v);
    }

    /// <summary>The colour of a slope in degrees: green flat, yellow at 10, orange at 25, red from 45.</summary>
    public static (byte R, byte G, byte B) Slope(double degrees) => Ramp(Slopes, degrees);
}

/// <summary>Draws the scanned cells of a body's big map into pixels (plan 1404). Pure and thread-safe: the window calls it from a worker thread.</summary>
public static class ScanMapRenderer
{
    internal static (byte R, byte G, byte B) Tuple(ScanRgb c) => (c.R, c.G, c.B);

    internal static (byte R, byte G, byte B) ResourceColour(ScanMapStyle? style, string resource, double t)
    {
        if (style?.Resource(resource, t) is { } own)
            return Tuple(own);
        var (r, g, b, _) = AbundanceOverlayMap.Colour(t);
        return (r, g, b);
    }

    /// <summary>The picture of a layer as RGBA bytes, row 0 first (the north): the ground where the layer's scan covers the cell, the dark unscanned colour elsewhere.</summary>
    public static byte[] Draw(ScanMapBase ground, ScanMapLayer layer, string? resource, ScanMapCoverage coverage) => Draw(ground, layer, resource, coverage, 255);

    /// <summary>The same picture with the cells the layer's scan did not cover left clear (alpha 0) when <paramref name="scannedAlpha"/> is below 255, the scanned ones at that alpha (plan 1414: the overlay on the 3D body).</summary>
    public static byte[] Draw(ScanMapBase ground, ScanMapLayer layer, string? resource, ScanMapCoverage coverage, byte scannedAlpha, ScanMapStyle? style = null)
    {
        var w = ScanMapBase.Width;
        var h = ScanMapBase.Height;
        var pixels = new byte[w * h * 4];
        var cellX = new int[w];
        for (var x = 0; x < w; x++)
            cellX[x] = ScanCoverage.XOf(ScanMapBase.ElevationLongitudeOf(ScanMapBase.LongitudeOfColumn(x)));
        var (ur, ug, ub) = ScanMapPalette.Unscanned;
        (float[] Values, double Low, double High)? values = null;
        if (layer == ScanMapLayer.Resource && resource is not null && ground.Resources.TryGetValue(resource, out var found))
            values = found;
        for (var y = 0; y < h; y++)
        {
            var cy = ScanCoverage.YOf(ScanMapBase.LatitudeOfRow(y));
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                var cx = cellX[x];
                (byte R, byte G, byte B) colour = (ur, ug, ub);
                switch (layer)
                {
                    case ScanMapLayer.Altimetry when ground.Heights is { } heights:
                        if (coverage.AltimetryHiRes?.IsCovered(cx, cy) == true)
                            colour = style is null ? ScanMapPalette.Altitude(heights[i], ground.MinHeight, ground.MaxHeight) : Tuple(style.Altitude(heights[i], ground.MinHeight, ground.MaxHeight));
                        else if (coverage.AltimetryLoRes?.IsCovered(cx, cy) == true)
                            colour = ScanMapPalette.Grey(heights[i], ground.MinHeight, ground.MaxHeight);
                        break;
                    case ScanMapLayer.Slope when ground.Slopes is { } slopes:
                        if (coverage.AltimetryHiRes?.IsCovered(cx, cy) == true)
                            colour = ScanMapPalette.Slope(slopes[i]);
                        break;
                    case ScanMapLayer.Biome when ground.Biomes is { } biomes:
                        if (coverage.Biome?.IsCovered(cx, cy) == true)
                        {
                            var packed = biomes[i];
                            colour = packed < 0 ? ((byte)90, (byte)90, (byte)90) : ((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
                        }
                        break;
                    case ScanMapLayer.Imager when coverage.Imager?.IsCovered(cx, cy) == true:
                        colour = ScanMapPalette.Imaged;
                        break;
                    case ScanMapLayer.Resource when values is { } v:
                        if (coverage.ResourceLoRes?.IsCovered(cx, cy) == true || coverage.ResourceHiRes?.IsCovered(cx, cy) == true)
                        {
                            var span = v.High - v.Low;
                            var t = span <= 1e-12 ? 0.5 : System.Math.Clamp((v.Values[i] - v.Low) / span, 0.0, 1.0);
                            colour = ResourceColour(style, resource!, t);
                        }
                        break;
                }
                pixels[i * 4] = colour.R;
                pixels[i * 4 + 1] = colour.G;
                pixels[i * 4 + 2] = colour.B;
                pixels[i * 4 + 3] = scannedAlpha == 255 || colour != (ur, ug, ub) ? scannedAlpha : (byte)0;
            }
        }
        return pixels;
    }

    /// <summary>
    /// A picture of <see cref="Draw(ScanMapBase, ScanMapLayer, string?, ScanMapCoverage, byte)"/> laid out for a body's sphere (plan 1414): the layout of the body's colour map and of the abundance
    /// overlay, row 0 the south, column u the elevation-convention longitude over 360 degrees (docs/17: geodetic is 90 minus it), the same size as the flat map.
    /// </summary>
    public static byte[] DrawOnSphere(ScanMapBase ground, ScanMapLayer layer, string? resource, ScanMapCoverage coverage, byte scannedAlpha)
    {
        var flat = Draw(ground, layer, resource, coverage, scannedAlpha);
        var w = ScanMapBase.Width;
        var h = ScanMapBase.Height;
        var sphere = new byte[flat.Length];
        var source = new int[w];
        for (var xe = 0; xe < w; xe++)
        {
            var geodetic = ScanMapBase.GeodeticLongitudeOf((xe + 0.5) * 360.0 / w);
            source[xe] = System.Math.Clamp((int)System.Math.Floor((geodetic + 180.0) / 360.0 * w), 0, w - 1);
        }
        for (var ye = 0; ye < h; ye++)
        {
            var from = (h - 1 - ye) * w;
            for (var xe = 0; xe < w; xe++)
                Array.Copy(flat, (from + source[xe]) * 4, sphere, (ye * w + xe) * 4, 4);
        }
        return sphere;
    }

    /// <summary>A coverage with every cell covered (plan 1414: a body surveyed from orbit for a resource shows that resource everywhere, as the stock overlay does).</summary>
    public static ScanCoverage FullCoverage()
    {
        var full = new ScanCoverage();
        for (var y = 0; y < ScanCoverage.Height; y++)
            for (var x = 0; x < ScanCoverage.Width; x++)
                full.Mark(x, y);
        return full;
    }
}
