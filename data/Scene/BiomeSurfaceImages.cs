// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Scene;

/// <summary>
/// A body's biome map turned into three smooth 8-bit RGBA images the terrain shader samples with a plain bilinear filter (plan 343). Each texel holds the
/// <see cref="BiomeSurface"/> numbers of its biome, the images are then blurred with a small Gaussian, so a border between two biomes is a ramp of
/// the two surfaces' numbers, never a pixel edge (blurring the numbers is the same as blurring each biome's weight, and never produces a colour that is no
/// biome's). The images are laid out like the map: row 0 is the first stored row (south), longitude wraps, and they are sampled with the body's own
/// equirectangular (u, v), so a texel here is the texel <see cref="BiomeCatalogue.Lookup"/> reads.
/// </summary>
/// <remarks>
/// Soil: rgb = strength x soil / <see cref="SoilScale"/>, a = strength. Family: rgba = strength x (grass, rock, sand, snow target shares). (Premultiplied by the strength, so a
/// neutral neighbour that has none pulls the blend's strength down without pulling its colour toward its own placeholder; the shader divides by the blurred strength.) Look: r = tone / 2, g = crater / 2, b = slope / 2, a = 1.
/// A map wider than <see cref="MaxWidth"/> is averaged down by a whole factor first (a 4096 x 2048 map becomes 2048 x 1024, about 1.8 km per texel on the home body),
/// which keeps the three images at 8 MB each.
/// </remarks>
public sealed class BiomeSurfaceImages
{
    /// <summary>The widest image baked; a wider map is averaged down by a whole factor.</summary>
    public const int MaxWidth = 2048;

    /// <summary>Standard deviation of the blur, in image texels.</summary>
    public const double BlurSigmaTexels = 0.7;

    public int Width { get; }
    public int Height { get; }

    /// <summary>The scale the soil colour was divided by (<see cref="BiomeSurfaceRules.SoilScale"/>).</summary>
    public double SoilScale { get; }

    /// <summary>RGBA8, <see cref="Width"/> x <see cref="Height"/>: soil colour and strength.</summary>
    public byte[] Soil { get; }

    /// <summary>RGBA8: family shares (grass, rock, sand, snow).</summary>
    public byte[] Family { get; }

    /// <summary>RGBA8: tone, crater and slope multipliers over two.</summary>
    public byte[] Look { get; }

    private BiomeSurfaceImages(int width, int height, double soilScale, byte[] soil, byte[] family, byte[] look)
    {
        Width = width;
        Height = height;
        SoilScale = soilScale;
        Soil = soil;
        Family = family;
        Look = look;
    }

    /// <summary>Bake one body's images from its map and the shared surface table.</summary>
    public static BiomeSurfaceImages Bake(BiomeMapData map, int bodyId, int maxWidth = MaxWidth, double sigmaTexels = BlurSigmaTexels, IReadOnlyList<SiteSurfaceOverride>? overrides = null)
    {
        Guard.ThrowIfNull(map);
        var factor = 1;
        while (map.Width / factor > maxWidth && map.Width % (factor * 2) == 0 && map.Height % (factor * 2) == 0)
            factor *= 2;
        var width = map.Width / factor;
        var height = map.Height / factor;
        var scale = BiomeSurfaceRules.SoilScale(bodyId);

        // Each attribute's twelve numbers, three images of four channels.
        var surfaces = new BiomeSurface[map.Attributes.Count];
        for (var i = 0; i < surfaces.Length; i++)
            surfaces[i] = BiomeSurfaceRules.Find(bodyId, map.Attributes[i].Name);
        var neutral = BiomeSurface.Neutral;

        // The attribute of every texel; runs of one colour (the usual case) reuse the previous lookup.
        var index = new short[map.Width * map.Height];
        var payload = map.Payload;
        var lastColour = -1;
        short lastIndex = -1;
        for (var t = 0; t < index.Length; t++)
        {
            var colour = (payload[t * 3] << 16) | (payload[t * 3 + 1] << 8) | payload[t * 3 + 2];
            if (colour != lastColour)
            {
                lastColour = colour;
                lastIndex = (short)map.AttributeIndexOfRgb(payload[t * 3], payload[t * 3 + 1], payload[t * 3 + 2]);
            }
            index[t] = lastIndex;
        }

        // Plan 349: site overrides, each a box of map texels holding the weight (0 to 1) of the replacement surface.
        var patches = new List<(int From, int To, int X0, int Y0, int W, int H, float[] Weight)>();
        foreach (var o in overrides ?? Array.Empty<SiteSurfaceOverride>())
        {
            if (o.BodyId != bodyId)
                continue;
            int from = -1, to = -1;
            for (var i = 0; i < map.Attributes.Count; i++)
            {
                if (string.Equals(map.Attributes[i].Name, o.FromBiome, StringComparison.OrdinalIgnoreCase)) from = i;
                if (string.Equals(map.Attributes[i].Name, o.ToBiome, StringComparison.OrdinalIgnoreCase)) to = i;
            }
            if (from < 0 || to < 0)
                continue;
            var lat0 = o.LatitudeDegrees * Math.PI / 180.0;
            var lon0 = o.ElevationLongitudeDegrees * Math.PI / 180.0;
            var dLat = o.OuterMetres / o.BodyRadiusMetres;
            var dLon = dLat / Math.Max(0.05, Math.Cos(lat0));
            var px = Math.Max(2, (int)Math.Ceiling(dLon / (2 * Math.PI) * map.Width) + 2);
            var py = Math.Max(2, (int)Math.Ceiling(dLat / Math.PI * map.Height) + 2);
            var (cx, cy) = EquirectMap.NearestTexel(lat0, lon0, map.Width, map.Height);
            var x0 = cx - px; var y0 = Math.Max(0, cy - py); var w = px * 2 + 1; var h = Math.Min(map.Height - 1, cy + py) - y0 + 1;
            var weight = new float[w * h];
            for (var yy = 0; yy < h; yy++)
                for (var xx = 0; xx < w; xx++)
                {
                    var lat = ((y0 + yy) + 0.5) / map.Height * Math.PI - Math.PI / 2;
                    var lon = (((x0 + xx) + 0.5) / map.Width - EquirectMap.UOffset) * 2 * Math.PI; // inverse of EquirectMap.U (u = lon / 2 pi + UOffset)
                    var sLat = Math.Sin((lat - lat0) / 2); var sLon = Math.Sin((lon - lon0) / 2);
                    var a = sLat * sLat + Math.Cos(lat) * Math.Cos(lat0) * sLon * sLon;
                    var metres = 2 * o.BodyRadiusMetres * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
                    weight[yy * w + xx] = (float)(1.0 - TerrainShadingRules.SmoothStep(o.InnerMetres, o.OuterMetres, metres));
                }
            patches.Add((from, to, x0, y0, w, h, weight));
        }

        float Channel(BiomeSurface s, int image, int channel) => (image, channel) switch
        {
            (0, 0) => (float)(s.SoilR * s.Strength / scale),
            (0, 1) => (float)(s.SoilG * s.Strength / scale),
            (0, 2) => (float)(s.SoilB * s.Strength / scale),
            (0, 3) => (float)s.Strength,
            (1, 0) => (float)(s.Grass * s.Strength),
            (1, 1) => (float)(s.Rock * s.Strength),
            (1, 2) => (float)(s.Sand * s.Strength),
            (1, 3) => (float)(s.Snow * s.Strength),
            (2, 0) => (float)(s.Tone / 2.0),
            (2, 1) => (float)(s.Crater / 2.0),
            (2, 2) => (float)(s.Slope / 2.0),
            _ => 1f,
        };

        // One row of twelve numbers per attribute (the last row is the "no attribute" texel: neutral), so the loop below is table lookups.
        var table = new float[(surfaces.Length + 1) * 12];
        for (var a = 0; a <= surfaces.Length; a++)
            for (var image = 0; image < 3; image++)
                for (var c = 0; c < 4; c++)
                    table[a * 12 + image * 4 + c] = Channel(a < surfaces.Length ? surfaces[a] : neutral, image, c);

        var images = new byte[3][];
        var plane = new float[width * height * 4];
        var scratch = new float[plane.Length];
        var weights = Kernel(sigmaTexels);
        var inverse = 1f / (factor * factor);
        for (var image = 0; image < 3; image++)
        {
            Array.Clear(plane, 0, plane.Length);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var o = (y * width + x) * 4;
                    float r = 0, g = 0, b = 0, a4 = 0;
                    for (var sy = 0; sy < factor; sy++)
                    {
                        var row = (y * factor + sy) * map.Width + x * factor;
                        for (var sx = 0; sx < factor; sx++)
                        {
                            var a = index[row + sx];
                            var t = (a >= 0 ? a : surfaces.Length) * 12 + image * 4;
                            var wt = 0f;
                            var tTo = 0;
                            foreach (var p in patches)
                            {
                                if (a != p.From)
                                    continue;
                                var mx = ((x * factor + sx - p.X0) % map.Width + map.Width) % map.Width;
                                var my = y * factor + sy - p.Y0;
                                if (mx < p.W && my >= 0 && my < p.H && p.Weight[my * p.W + mx] > wt)
                                {
                                    wt = p.Weight[my * p.W + mx];
                                    tTo = p.To * 12 + image * 4;
                                }
                            }
                            var keep = 1f - wt;
                            if (wt > 0f)
                            {
                                r += table[t] * keep + table[tTo] * wt; g += table[t + 1] * keep + table[tTo + 1] * wt;
                                b += table[t + 2] * keep + table[tTo + 2] * wt; a4 += table[t + 3] * keep + table[tTo + 3] * wt;
                            }
                            else
                            {
                                r += table[t]; g += table[t + 1]; b += table[t + 2]; a4 += table[t + 3];
                            }
                        }
                    }
                    plane[o] = r * inverse; plane[o + 1] = g * inverse; plane[o + 2] = b * inverse; plane[o + 3] = a4 * inverse;
                }
            }
            Blur(plane, scratch, width, height, weights);
            var bytes = new byte[plane.Length];
            for (var k = 0; k < bytes.Length; k++)
                bytes[k] = (byte)Math.Clamp((int)Math.Round(plane[k] * 255f), 0, 255);
            images[image] = bytes;
        }
        return new BiomeSurfaceImages(width, height, scale, images[0], images[1], images[2]);
    }

    private static float[] Kernel(double sigma)
    {
        var radius = Math.Max(1, (int)Math.Ceiling(3 * sigma));
        var k = new float[radius * 2 + 1];
        double sum = 0;
        for (var i = -radius; i <= radius; i++)
        {
            var w = Math.Exp(-0.5 * i * i / (sigma * sigma));
            k[i + radius] = (float)w;
            sum += w;
        }
        for (var i = 0; i < k.Length; i++)
            k[i] = (float)(k[i] / sum);
        return k;
    }

    // Separable blur of a four-channel float plane in place: longitude wraps, latitude clamps (the poles are a row, not a seam).
    private static void Blur(float[] plane, float[] scratch, int width, int height, float[] kernel)
    {
        var radius = kernel.Length / 2;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (var i = -radius; i <= radius; i++)
                {
                    var xx = ((x + i) % width + width) % width;
                    var o = (y * width + xx) * 4;
                    var w = kernel[i + radius];
                    r += plane[o] * w; g += plane[o + 1] * w; b += plane[o + 2] * w; a += plane[o + 3] * w;
                }
                var p = (y * width + x) * 4;
                scratch[p] = r; scratch[p + 1] = g; scratch[p + 2] = b; scratch[p + 3] = a;
            }
        }
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (var i = -radius; i <= radius; i++)
                {
                    var yy = Math.Clamp(y + i, 0, height - 1);
                    var o = (yy * width + x) * 4;
                    var w = kernel[i + radius];
                    r += scratch[o] * w; g += scratch[o + 1] * w; b += scratch[o + 2] * w; a += scratch[o + 3] * w;
                }
                var p = (y * width + x) * 4;
                plane[p] = r; plane[p + 1] = g; plane[p + 2] = b; plane[p + 3] = a;
            }
        }
    }

    /// <summary>The soil strength (the alpha of the soil image) at a texel, 0 to 1 (a test and harness reader).</summary>
    public double StrengthAt(int x, int y) => Soil[(y * Width + x) * 4 + 3] / 255.0;

    /// <summary>The tone multiplier at a texel (a test and harness reader).</summary>
    public double ToneAt(int x, int y) => Look[(y * Width + x) * 4] / 255.0 * 2.0;
}
