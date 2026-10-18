// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Scene;

/// <summary>One biome's share of a blended lookup (plan 343).</summary>
/// <param name="AttributeIndex">Index into the map's attribute array.</param>
/// <param name="Weight">Share in (0, 1]; the shares of one sample sum to 1.</param>
public readonly record struct BiomeWeight(int AttributeIndex, double Weight);

/// <summary>
/// A biome at a point with its blend: the biome the nearest texel names (what the HUD shows) and up to four biomes with
/// weights from a vote among the four texels around the point (docs/14 §7.22.3: vote among the neighbouring texels'
/// attributes, never interpolate colours). Weights are sorted heaviest first.
/// </summary>
public readonly struct BiomeBlendSample
{
    private readonly BiomeWeight _a, _b, _c, _d;

    internal BiomeBlendSample(BiomeMapData map, int dominant, BiomeWeight[] sorted, int count)
    {
        Map = map;
        Dominant = dominant;
        Count = count;
        _a = count > 0 ? sorted[0] : default;
        _b = count > 1 ? sorted[1] : default;
        _c = count > 2 ? sorted[2] : default;
        _d = count > 3 ? sorted[3] : default;
    }

    public BiomeMapData Map { get; }

    /// <summary>The attribute index of the nearest texel (the same biome <see cref="BiomeCatalogue.Lookup"/> gives), or -1 when it matches none.</summary>
    public int Dominant { get; }

    /// <summary>How many entries <see cref="this[int]"/> holds (1 to 4).</summary>
    public int Count { get; }

    public BiomeWeight this[int index] => index switch { 0 => _a, 1 => _b, 2 => _c, 3 => _d, _ => throw new ArgumentOutOfRangeException(nameof(index)) };

    public string DominantName => Dominant >= 0 ? Map.Attributes[Dominant].Name : "";

    /// <summary>The weight of one attribute (0 when it is not among the entries).</summary>
    public double WeightOf(int attributeIndex)
    {
        for (var i = 0; i < Count; i++)
            if (this[i].AttributeIndex == attributeIndex)
                return this[i].Weight;
        return 0.0;
    }
}

/// <summary>The biome blend over a catalogue (plan 343).</summary>
public static class BiomeBlend
{
    /// <summary>
    /// The blend at an elevation-convention latitude/longitude (radians): the four texels around the point, weighted bilinearly by their distance from the
    /// point (texel centres at half-integers, longitude wraps, latitude clamps), each texel voting for its attribute. Texels whose colour matches no attribute are dropped.
    /// </summary>
    public static BiomeBlendSample? Sample(BiomeMapData map, double latitudeRadians, double longitudeRadians)
    {
        var (u, v) = EquirectMap.WrappedUv(latitudeRadians, longitudeRadians);
        var x = u * map.Width - 0.5;
        var y = v * map.Height - 0.5;
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var votes = new BiomeWeight[4];
        var count = 0;
        double total = 0;
        for (var j = 0; j < 2; j++)
        {
            for (var i = 0; i < 2; i++)
            {
                var weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                if (weight <= 0)
                    continue;
                var tx = ((x0 + i) % map.Width + map.Width) % map.Width;
                var ty = Math.Clamp(y0 + j, 0, map.Height - 1);
                var attribute = map.AttributeIndexAtTexel(tx, ty);
                if (attribute < 0)
                    continue;
                total += weight;
                var slot = -1;
                for (var k = 0; k < count; k++)
                    if (votes[k].AttributeIndex == attribute)
                        slot = k;
                if (slot >= 0)
                    votes[slot] = new BiomeWeight(attribute, votes[slot].Weight + weight);
                else
                    votes[count++] = new BiomeWeight(attribute, weight);
            }
        }
        if (count == 0 || total <= 0)
            return null;
        for (var k = 0; k < count; k++)
            votes[k] = new BiomeWeight(votes[k].AttributeIndex, votes[k].Weight / total);
        Array.Sort(votes, 0, count, Comparer<BiomeWeight>.Create((p, q) => q.Weight.CompareTo(p.Weight)));
        var (nx, ny) = EquirectMap.NearestTexel(latitudeRadians, longitudeRadians, map.Width, map.Height);
        return new BiomeBlendSample(map, map.AttributeIndexAtTexel(nx, ny), votes, count);
    }
}
