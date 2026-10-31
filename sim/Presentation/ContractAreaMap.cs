// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Contracts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Where a contract's place is on its body (plan 793): a latitude and longitude raster of the cells that lie in the biome and satisfy the situation by our own terrain (splashed: below sea level, landed: above;
/// <see cref="BodyElevationSampler"/> heights, the same rule as plan 792's water table). Laid out like <see cref="Periapsis.Sim.Resources.AbundanceOverlayMap"/> (u = elevation longitude / 2 pi, row 0 is the
/// south), so the head draws it on the body's sphere with the ore overlay's stripe shader. Built once per area by a worker thread (the session caches it); never per frame.
/// </summary>
public sealed class ContractAreaMap
{
    /// <summary>The raster's width: 2048 texels (0.18 degrees), fine enough that a lake inside a desert is more than one texel.</summary>
    public const int DefaultWidth = 2048;

    /// <summary>Opacity of a covered texel, 0..255 (the ore overlay's).</summary>
    public const byte Alpha = Periapsis.Sim.Resources.AbundanceOverlayMap.Alpha;

    /// <summary>The overlay's colour, its own (the ore ramp runs blue to red): magenta. [H]</summary>
    public static readonly (byte R, byte G, byte B) Colour = (230, 50, 200);

    private readonly bool[] _covered;

    private ContractAreaMap(ContractArea area, int width, int height, bool[] covered, int cellCount)
    {
        Area = area;
        Width = width;
        Height = height;
        _covered = covered;
        CellCount = cellCount;
    }

    /// <summary>The place this raster shows.</summary>
    public ContractArea Area { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>How many texels the place covers.</summary>
    public int CellCount { get; }

    /// <summary>True when the texel is in the place.</summary>
    public bool Covers(int x, int y) => _covered[y * Width + x];

    /// <summary>
    /// The raster of a place; null when the body has no biome map or no biome of that name. A place no cell satisfies gives a raster of <see cref="CellCount"/> 0. Samples in parallel, safe for any thread.
    /// </summary>
    public static ContractAreaMap? Build(BodyElevationSampler sampler, BiomeLookup biomes, int bodyId, ContractArea area, int width = DefaultWidth)
    {
        if (!biomes.Catalogue.TryGetMap(bodyId, out _))
            return null;
        var names = biomes.BiomesOf(bodyId);
        var wanted = -1;
        for (var i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i].DisplayName, area.Biome, StringComparison.Ordinal) || string.Equals(names[i].Name, area.Biome, StringComparison.Ordinal))
                wanted = i;
        }
        if (wanted < 0)
            return null;
        var height = System.Math.Max(1, width / 2);
        var covered = new bool[width * height];
        var counts = new int[height];
        System.Threading.Tasks.Parallel.For(0, height, y =>
        {
            var latitude = (y + 0.5) / height * System.Math.PI - System.Math.PI / 2.0;
            var n = 0;
            for (var x = 0; x < width; x++)
            {
                var longitude = (x + 0.5) / width * 2.0 * System.Math.PI;
                if (longitude > System.Math.PI)
                    longitude -= 2.0 * System.Math.PI; // the samplers wrap at plus and minus pi
                if (biomes.Catalogue.Lookup(bodyId, latitude, longitude) is not { } sample || sample.AttributeIndex != wanted)
                    continue;
                if (area.Situation != ContractAreaSituation.Any)
                {
                    if (!sampler.TryGetElevationMetres(bodyId, latitude, longitude, out var h))
                        continue;
                    if ((area.Situation == ContractAreaSituation.Splashed) != (h < 0.0))
                        continue;
                }
                covered[y * width + x] = true;
                n++;
            }
            counts[y] = n;
        });
        return new ContractAreaMap(area, width, height, covered, counts.Sum());
    }

    /// <summary>
    /// The raster of a survey contract's waypoint discs: every texel whose centre is within a disc's range along the surface (great circle on a sphere of <paramref name="radiusMetres"/>), and always the texel the
    /// disc's centre is in, so a disc smaller than a texel still shows. Null when the area has no discs or the body no radius.
    /// </summary>
    public static ContractAreaMap? BuildDiscs(ContractArea area, double radiusMetres, int width = DefaultWidth)
    {
        if (area.Discs is not { Count: > 0 } discs || radiusMetres <= 0.0)
            return null;
        var height = System.Math.Max(1, width / 2);
        var covered = new bool[width * height];
        foreach (var d in discs)
        {
            // A waypoint's longitude is the geodetic one; the raster's is the elevation maps' (BodyFixedFrame).
            var unit = Periapsis.Sim.Frames.BodyFixedFrame.ToCartesian(d.LatitudeDegrees * System.Math.PI / 180.0, d.LongitudeDegrees * System.Math.PI / 180.0, 1.0);
            var (lat0, lon0, _) = Periapsis.Sim.Frames.BodyFixedFrame.ToElevationSpherical(unit);
            var angle = d.RangeMetres / radiusMetres;
            var centreRow = System.Math.Clamp((int)System.Math.Floor((lat0 + System.Math.PI / 2.0) / System.Math.PI * height), 0, height - 1);
            var lonU = (lon0 / (2.0 * System.Math.PI)) - System.Math.Floor(lon0 / (2.0 * System.Math.PI));
            var centreCol = System.Math.Clamp((int)System.Math.Floor(lonU * width), 0, width - 1);
            covered[centreRow * width + centreCol] = true;
            for (var y = 0; y < height; y++)
            {
                var latitude = (y + 0.5) / height * System.Math.PI - System.Math.PI / 2.0;
                if (System.Math.Abs(latitude - lat0) > angle)
                    continue;
                for (var x = 0; x < width; x++)
                {
                    var longitude = (x + 0.5) / width * 2.0 * System.Math.PI;
                    var cos = (System.Math.Sin(lat0) * System.Math.Sin(latitude)) + (System.Math.Cos(lat0) * System.Math.Cos(latitude) * System.Math.Cos(longitude - lon0));
                    if (System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0)) <= angle)
                        covered[y * width + x] = true;
                }
            }
        }
        var count = 0;
        foreach (var c in covered)
        {
            if (c)
                count++;
        }
        return new ContractAreaMap(area, width, height, covered, count);
    }

    /// <summary>
    /// How many texels (each about 3 km on the home body) the drawing grows every covered texel by, so a lake of a few texels inside a desert is a patch the eye finds. A drawing choice only: <see cref="CellCount"/>
    /// and <see cref="Covers"/> stay the exact cells. [H]
    /// </summary>
    public const int DrawGrowTexels = 2;

    /// <summary>The raster as RGBA bytes, row 0 first (the south): the colour at <see cref="Alpha"/> where the place is (grown by <see cref="DrawGrowTexels"/>), clear elsewhere.</summary>
    public byte[] ToRgba()
    {
        var bytes = new byte[Width * Height * 4];
        for (var i = 0; i < _covered.Length; i++)
        {
            bytes[i * 4] = Colour.R;
            bytes[i * 4 + 1] = Colour.G;
            bytes[i * 4 + 2] = Colour.B;
        }
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!_covered[y * Width + x])
                    continue;
                for (var dy = -DrawGrowTexels; dy <= DrawGrowTexels; dy++)
                {
                    var yy = y + dy;
                    if (yy < 0 || yy >= Height)
                        continue;
                    for (var dx = -DrawGrowTexels; dx <= DrawGrowTexels; dx++)
                        bytes[(yy * Width + ((x + dx + Width) % Width)) * 4 + 3] = Alpha;
                }
            }
        }
        return bytes;
    }
}
