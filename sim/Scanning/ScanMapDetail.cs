// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Periapsis.Sim.Scanning;

/// <summary>A rectangle of the body in geodetic degrees (longitude -180..180, east positive), for the zoomed (hi-def) picture and the export.</summary>
public readonly record struct ScanMapRegion(double LonMin, double LonMax, double LatMin, double LatMax)
{
    /// <summary>The whole body.</summary>
    public static ScanMapRegion Whole => new(-180.0, 180.0, -90.0, 90.0);
}

/// <summary>
/// The hi-def picture and the exports of the scan map (plan 1443, S8 of plan 1400). <see cref="DrawRegion"/> samples the ground afresh for every pixel of a rectangle (the base picture is 720 x 360, two pixels a scan cell,
/// which is soft once zoomed); the scan coverage still decides what shows, per one-degree cell. Heavy (a pixel is a terrain sample): call it from a worker thread. <see cref="Csv"/> lists the scanned cells.
/// </summary>
public static class ScanMapDetail
{
    private const double Rad = System.Math.PI / 180.0;

    /// <summary>The picture of a layer over a region as RGBA bytes, row 0 the north, <paramref name="width"/> x <paramref name="height"/> pixels; unscanned pixels dark (or clear below 255 alpha, as <see cref="ScanMapRenderer.Draw(ScanMapBase, ScanMapLayer, string?, ScanMapCoverage, byte, ScanMapStyle?)"/>).</summary>
    public static byte[] DrawRegion(ScanMapSources sources, ScanMapBase ground, ScanMapLayer layer, string? resource, ScanMapCoverage coverage, ScanMapStyle? style, ScanMapRegion region, int width, int height, byte scannedAlpha = 255)
    {
        var pixels = new byte[width * height * 4];
        var (ur, ug, ub) = ScanMapPalette.Unscanned;
        var dLon = (region.LonMax - region.LonMin) / width;
        var dLat = (region.LatMax - region.LatMin) / height;
        ScanMapResource? res = null;
        if (layer == ScanMapLayer.Resource && resource is not null)
            foreach (var r in sources.Resources)
                if (r.Name == resource)
                    res = r;
        // Slope needs the neighbours: a height grid one pixel wider on every side.
        float[]? padded = null;
        if (layer == ScanMapLayer.Slope && sources.HeightAt is { } heightAt)
        {
            padded = new float[(width + 2) * (height + 2)];
            for (var y = -1; y <= height; y++)
            {
                var lat = System.Math.Clamp(region.LatMax - (y + 0.5) * dLat, -90.0, 90.0);
                for (var x = -1; x <= width; x++)
                {
                    var lon = region.LonMin + (x + 0.5) * dLon;
                    padded[(y + 1) * (width + 2) + x + 1] = (float)(heightAt(lat * Rad, ScanMapBase.ElevationLongitudeOf(lon) * Rad) ?? 0.0);
                }
            }
        }
        for (var y = 0; y < height; y++)
        {
            var lat = region.LatMax - (y + 0.5) * dLat;
            var cy = ScanCoverage.YOf(lat);
            var dsMetres = System.Math.Max(0.05, System.Math.Cos(lat * Rad)) * sources.Radius * dLon * Rad * 2.0;
            var dnMetres = sources.Radius * dLat * Rad * 2.0;
            for (var x = 0; x < width; x++)
            {
                var lon = ScanMapBase.WrapDegrees(region.LonMin + (x + 0.5) * dLon);
                var elonDegrees = ScanMapBase.ElevationLongitudeOf(lon);
                var cx = ScanCoverage.XOf(elonDegrees);
                var i = y * width + x;
                (byte R, byte G, byte B) colour = (ur, ug, ub);
                switch (layer)
                {
                    case ScanMapLayer.Altimetry when sources.HeightAt is { } h:
                    {
                        var hiRes = coverage.AltimetryHiRes?.IsCovered(cx, cy) == true;
                        if (!hiRes && coverage.AltimetryLoRes?.IsCovered(cx, cy) != true)
                            break;
                        if (h(lat * Rad, elonDegrees * Rad) is not { } v)
                            break;
                        colour = hiRes ? (style is null ? ScanMapPalette.Altitude(v, ground.MinHeight, ground.MaxHeight) : ScanMapRenderer.Tuple(style.Altitude(v, ground.MinHeight, ground.MaxHeight))) : ScanMapPalette.Grey(v, ground.MinHeight, ground.MaxHeight);
                        break;
                    }
                    case ScanMapLayer.Slope when padded is not null:
                        if (coverage.AltimetryHiRes?.IsCovered(cx, cy) == true)
                        {
                            var stride = width + 2;
                            var c = (y + 1) * stride + x + 1;
                            var dzx = (padded[c + 1] - padded[c - 1]) / dsMetres;
                            var dzy = (padded[c - stride] - padded[c + stride]) / dnMetres;
                            colour = ScanMapPalette.Slope(System.Math.Atan(System.Math.Sqrt(dzx * dzx + dzy * dzy)) * 180.0 / System.Math.PI);
                        }
                        break;
                    case ScanMapLayer.Biome when sources.BiomeAt is { } biome:
                        if (coverage.Biome?.IsCovered(cx, cy) == true)
                            colour = biome(lat * Rad, elonDegrees * Rad) is { } b ? (b.R, b.G, b.B) : ((byte)90, (byte)90, (byte)90);
                        break;
                    case ScanMapLayer.Imager when coverage.Imager?.IsCovered(cx, cy) == true:
                        colour = ScanMapPalette.Imaged;
                        break;
                    case ScanMapLayer.Resource when res is not null:
                        if (coverage.ResourceLoRes?.IsCovered(cx, cy) == true || coverage.ResourceHiRes?.IsCovered(cx, cy) == true)
                        {
                            var span = res.HighFraction - res.LowFraction;
                            var t = span <= 1e-12 ? 0.5 : System.Math.Clamp((res.AbundanceAt(lat * Rad, elonDegrees * Rad) - res.LowFraction) / span, 0.0, 1.0);
                            colour = ScanMapRenderer.ResourceColour(style, res.Name, t);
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
    /// The scanned cells of a body as CSV: one row per one-degree cell that any of the five scans covered, with the cell centre's geodetic latitude and longitude and, where its scan covered the cell, the height in metres
    /// (either altimetry scan), the slope in degrees (high-resolution altimetry), the biome colour as <c>RRGGBB</c> (biome scan) and the abundance in percent of each resource (either resource scan); a value that scan did not
    /// reveal is left empty. Values are the base picture's pixel under the cell centre. Invariant culture, <c>\n</c> line ends.
    /// </summary>
    public static string Csv(ScanMapBase ground, ScanMapCoverage coverage, IReadOnlyList<string> resourceNames)
    {
        var text = new StringBuilder(1 << 20);
        text.Append("latitude,longitude,altitude_m,slope_deg,biome");
        foreach (var name in resourceNames)
            text.Append(',').Append(name.Replace(',', ' ')).Append("_percent");
        text.Append('\n');
        var inv = CultureInfo.InvariantCulture;
        for (var cy = ScanCoverage.Height - 1; cy >= 0; cy--)
        {
            var lat = cy - 90.0 + 0.5;
            var row = System.Math.Clamp((int)System.Math.Floor((90.0 - lat) / 180.0 * ScanMapBase.Height), 0, ScanMapBase.Height - 1);
            for (var cx = 0; cx < ScanCoverage.Width; cx++)
            {
                var alt = coverage.AltimetryLoRes?.IsCovered(cx, cy) == true || coverage.AltimetryHiRes?.IsCovered(cx, cy) == true;
                var hi = coverage.AltimetryHiRes?.IsCovered(cx, cy) == true;
                var bio = coverage.Biome?.IsCovered(cx, cy) == true;
                var resc = coverage.ResourceLoRes?.IsCovered(cx, cy) == true || coverage.ResourceHiRes?.IsCovered(cx, cy) == true;
                if (!alt && !bio && !resc)
                    continue;
                // The cell's centre in the elevation convention is cx - 180 + 0.5 east of the zero meridian of the grid; geodetic is 90 minus it.
                var geodetic = ScanMapBase.GeodeticLongitudeOf(cx - 180.0 + 0.5);
                var column = System.Math.Clamp((int)System.Math.Floor((geodetic + 180.0) / 360.0 * ScanMapBase.Width), 0, ScanMapBase.Width - 1);
                var i = row * ScanMapBase.Width + column;
                text.Append(lat.ToString("0.0", inv)).Append(',').Append(geodetic.ToString("0.0", inv)).Append(',');
                if (alt && ground.Heights is { } heights)
                    text.Append(heights[i].ToString("0.#", inv));
                text.Append(',');
                if (hi && ground.Slopes is { } slopes)
                    text.Append(slopes[i].ToString("0.0", inv));
                text.Append(',');
                if (bio && ground.Biomes is { } biomes)
                    text.Append(biomes[i] < 0 ? "none" : biomes[i].ToString("X6", inv));
                foreach (var name in resourceNames)
                {
                    text.Append(',');
                    if (resc && ground.Resources.TryGetValue(name, out var values))
                        text.Append((values.Item1[i] * 100.0).ToString("0.##", inv));
                }
                text.Append('\n');
            }
        }
        return text.ToString();
    }
}
