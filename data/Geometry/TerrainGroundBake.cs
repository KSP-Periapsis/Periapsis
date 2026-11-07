// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Plan 501: the home body's ground colour of one terrain chunk, computed once on a background thread into a small texture (<see cref="BakeChunk"/>) instead of per pixel on the GPU every frame.
/// It is the arithmetic of the terrain shader's procedural ground block (<c>TerrainShader</c>, plan 351, 343 and 411), written out in C#: the coarse noise octaves (cells of 128 m and up), the biome
/// dressing, the shoreline sand, the family shares and colours and the colour map's low-frequency tint. What stays on the GPU: the four fine noise octaves (cells of 64 m down to 8 m, whose
/// strength follows the pixel), the mix with the sea floor below the shore (by the pixel's own depth, so the coast stays as sharp as a pixel), the detail textures, the lighting and the haze.
/// </summary>
/// <remarks>
/// <para>The texture holds, per texel, the ground colour with the fine noise left out (the linear colour over <see cref="ColourScale"/>, sRGB-coded) and the coarse noise value in alpha. The
/// shader multiplies the colour by the ratio the fine noise makes to the brightness factor <c>max(1 + 1.1 n_mid + 0.8 n_fine, 0.3)</c>, the only place the fine noise enters apart from the snow patch
/// edges (plan 1516: a chunk with snow also gets a snow texture, the ground at full cover, and the shader mixes by the cover it makes per pixel). The fine octaves' strength follows the second coarse octave (2.5 km cells), which the shader makes itself, one lookup a pixel.</para>
/// <para>A texel is placed at its position on the chunk's 32 x 32 grid and gets its vertex attributes the way the GPU would interpolate them across the grid's triangles (the same diagonal), so the
/// baked and the live ground agree up to the texel size. The octave retirement (<c>vis</c>) uses the texel's own footprint, so the texture carries no noise finer than it can hold.</para>
/// </remarks>
public static partial class TerrainGroundBake
{
    /// <summary>Vertices per side of a chunk's grid (<see cref="TerrainChunk.VertsPerSide"/>).</summary>
    public const int Side = TerrainChunk.VertsPerSide;

    /// <summary>
    /// The footprint (metres per pixel) the octave retirement is computed with, as a share of a texel's size. The quadtree draws a chunk from about 1.5 to 3 of its half-widths away, where a pixel
    /// facing the ground (1080 lines, 70 degrees) covers 0.3 to 0.65 of a texel of a 256 texel chunk, and a pixel at a grazing angle (the shader's footprint is its longer side) covers more than a texel.
    /// 0.35 (the facing view) kept the 128 m and 256 m octaves the way the facing pixel does and measured worse against the full shader in all three of the harness's views (the oblique one most): the
    /// texel's own size is the setting.
    /// </summary>
    public const float PixelPerTexel = 1.0f;

    /// <summary>
    /// A texel is stored as the colour over this (sRGB coded), so a colour up to this survives: the brightest baked ground, sand under a bright noise value, is a little over 1 (snow, which would need
    /// more, is not baked). The shader multiplies it back. A smaller scale gives the dark greens more of the 8 bits.
    /// </summary>
    public const float ColourScale = 1.5f;

    /// <summary>The attributes of a chunk's grid vertices (the first <see cref="TerrainChunk.GridVertexCount"/> of the mesh), row-major (j = v index, i = u index).</summary>
    public sealed class ChunkAttributes
    {
        public readonly float[] U;
        public readonly float[] V;
        public readonly float[] ElevationMetres;
        public readonly float[] CosSlope;
        /// <summary>Family shares, four per vertex (grass, rock, sand, snow).</summary>
        public readonly float[] Family;
        /// <summary>The tiling position, three per vertex.</summary>
        public readonly float[] Tile;

        public ChunkAttributes(float[] u, float[] v, float[] elevationMetres, float[] cosSlope, float[] family, float[] tile)
        {
            U = u;
            V = v;
            ElevationMetres = elevationMetres;
            CosSlope = cosSlope;
            Family = family;
            Tile = tile;
        }
    }

    /// <summary>A low-resolution copy of the colour map (a mip level of it) in linear colour, repeating on both axes.</summary>
    public sealed class MapMip
    {
        public readonly int Width;
        public readonly int Height;
        public readonly float[] Rgb;

        private MapMip(int width, int height, float[] rgb)
        {
            Width = width;
            Height = height;
            Rgb = rgb;
        }

        /// <summary>The map's mip <paramref name="level"/> from its RGBA8 bytes (sRGB-coded): each level averages 2 x 2 texels of the one before in the coded values, then the result is decoded to linear.</summary>
        public static MapMip FromRgba8(byte[] rgba, int width, int height, int level)
        {
            var data = rgba;
            var w = width;
            var h = height;
            for (var l = 0; l < level && (w > 1 || h > 1); l++)
            {
                var nw = Math.Max(1, w / 2);
                var nh = Math.Max(1, h / 2);
                var next = new byte[nw * nh * 4];
                for (var y = 0; y < nh; y++)
                {
                    var y0 = Math.Min(h - 1, y * 2);
                    var y1 = Math.Min(h - 1, y * 2 + 1);
                    for (var x = 0; x < nw; x++)
                    {
                        var x0 = Math.Min(w - 1, x * 2);
                        var x1 = Math.Min(w - 1, x * 2 + 1);
                        for (var c = 0; c < 3; c++)
                        {
                            var sum = data[(y0 * w + x0) * 4 + c] + data[(y0 * w + x1) * 4 + c] + data[(y1 * w + x0) * 4 + c] + data[(y1 * w + x1) * 4 + c];
                            next[(y * nw + x) * 4 + c] = (byte)((sum + 2) / 4);
                        }
                    }
                }
                data = next;
                w = nw;
                h = nh;
            }
            var rgb = new float[w * h * 3];
            for (var i = 0; i < w * h; i++)
                for (var c = 0; c < 3; c++)
                    rgb[i * 3 + c] = SrgbToLinear(data[i * 4 + c] / 255.0f);
            return new MapMip(w, h, rgb);
        }

        internal void Sample(float u, float v, out float r, out float g, out float b)
        {
            var x = u * Width - 0.5f;
            var y = v * Height - 0.5f;
            var fx0 = MathF.Floor(x);
            var fy0 = MathF.Floor(y);
            var fx = x - fx0;
            var fy = y - fy0;
            var x0 = Wrap((int)fx0, Width);
            var x1 = Wrap((int)fx0 + 1, Width);
            var y0 = Wrap((int)fy0, Height);
            var y1 = Wrap((int)fy0 + 1, Height);
            r = Lerp2(0, x0, x1, y0, y1, fx, fy);
            g = Lerp2(1, x0, x1, y0, y1, fx, fy);
            b = Lerp2(2, x0, x1, y0, y1, fx, fy);
        }

        private float Lerp2(int c, int x0, int x1, int y0, int y1, float fx, float fy)
        {
            var a = Rgb[(y0 * Width + x0) * 3 + c];
            var bb = Rgb[(y0 * Width + x1) * 3 + c];
            var cc = Rgb[(y1 * Width + x0) * 3 + c];
            var d = Rgb[(y1 * Width + x1) * 3 + c];
            return (a * (1 - fx) + bb * fx) * (1 - fy) + (cc * (1 - fx) + d * fx) * fy;
        }
    }

    /// <summary>What a body's ground depends on besides the chunk: the rules' constants (as the shader's uniforms take them), the biome images and the colour map's two blurred copies.</summary>
    public sealed class Surface
    {
        public readonly float Radius;
        public readonly float[] FamilyColour = new float[12];
        public readonly float BeachFull, BeachEnd, BeachWobble;
        public readonly float BeachCosSteep, BeachCosFlat;
        public readonly float BeachWider, BeachNarrower, BeachSteepVariation;
        public readonly float BeachVaryCosSteep, BeachVaryCosFlat;
        public readonly float[] BeachColour = new float[3];
        public readonly bool WeightFix;
        public readonly BiomeSurfaceImages? Biome;
        public readonly MapMip Mid;
        public readonly MapMip Broad;

        /// <param name="radiusMetres">The body radius the shader's <c>body_radius</c> holds.</param>
        /// <param name="biome">The baked biome images, or null for no biome dressing at all.</param>
        /// <param name="mid">The colour map at mip 5.</param>
        /// <param name="broad">The colour map at mip 8.</param>
        /// <param name="beachVaries">False draws the even sand band of plan 351 (<c>PERIAPSIS_BEACH_VARY=0</c>).</param>
        /// <param name="weightFix">False draws the family shares as they were before plan 354.</param>
        public Surface(double radiusMetres, BiomeSurfaceImages? biome, MapMip mid, MapMip broad, bool beachVaries = true, bool weightFix = true)
        {
            Radius = (float)Math.Max(radiusMetres, 1000.0);
            for (var i = 0; i < 4; i++)
                for (var c = 0; c < 3; c++)
                    FamilyColour[i * 3 + c] = (float)TerrainShadingRules.FamilyColour[i][c];
            BeachFull = (float)TerrainShadingRules.ShoreSandFullMetres;
            BeachEnd = (float)TerrainShadingRules.ShoreSandEndMetres;
            BeachWobble = (float)TerrainShadingRules.ShoreSandWobbleMetres;
            BeachCosSteep = (float)Math.Cos(TerrainShadingRules.ShoreSandSteepDegrees * Math.PI / 180.0);
            BeachCosFlat = (float)Math.Cos(TerrainShadingRules.ShoreSandFlatDegrees * Math.PI / 180.0);
            BeachWider = beachVaries ? (float)TerrainShadingRules.ShoreSandWiderBy : 0f;
            BeachNarrower = beachVaries ? (float)TerrainShadingRules.ShoreSandNarrowerBy : 0f;
            BeachSteepVariation = beachVaries ? (float)TerrainShadingRules.ShoreSandSteepVariation : 1f;
            BeachVaryCosSteep = (float)Math.Cos(TerrainShadingRules.ShoreSandSteepVaryDegrees * Math.PI / 180.0);
            BeachVaryCosFlat = (float)Math.Cos(TerrainShadingRules.ShoreSandFlatVaryDegrees * Math.PI / 180.0);
            for (var c = 0; c < 3; c++)
                BeachColour[c] = (float)TerrainShadingRules.ShoreSandColour[c];
            WeightFix = weightFix;
            Biome = biome;
            Mid = mid;
            Broad = broad;
        }
    }

    /// <summary>The bytes of a baked texture of <paramref name="size"/> texels a side with its whole mip chain (RGBA8: sRGB-coded half colour, linear coarse noise in alpha).</summary>
    public static int ByteCount(int size)
    {
        var total = 0;
        for (var s = size; ; s /= 2)
        {
            total += s * s * 4;
            if (s == 1)
                break;
        }
        return total;
    }

    // Fixed turns of the body-fixed position (the shader's ROT0..2, column-major as GLSL's mat3(vec3, vec3, vec3)).
    /// <summary>The shader's <c>ROT0</c> to <c>ROT2</c> (column-major 3 x 3): fixed turns of the body-fixed position so no lattice lines up with the surface.</summary>
    public static readonly float[] Rot0 ={ 0.64864f, 0.68211f, -0.33762f, -0.57400f, 0.72972f, 0.37152f, 0.49979f, -0.04719f, 0.86486f };
    public static readonly float[] Rot1 ={ 0.59684f, 0.28817f, 0.74882f, -0.77196f, -0.04821f, 0.63384f, 0.21876f, -0.95636f, 0.19368f };
    public static readonly float[] Rot2 ={ -0.11965f, 0.19459f, -0.97356f, -0.81233f, -0.58296f, -0.01668f, -0.57079f, 0.78886f, 0.22783f };

    private static readonly float[] CoarseCells = { 6144.0f, 2560.0f, 1024.0f, 512.0f, 256.0f, 128.0f };
    private static readonly float[] CoarseAmps = { 0.6f, 0.8f, 1.0f, 0.7f, 0.49f, 0.343f };

    private static readonly float[] SrgbEncode = BuildEncodeTable();
    private const int EncodeSteps = 16384;

    private static float[] BuildEncodeTable()
    {
        var t = new float[EncodeSteps + 1];
        for (var i = 0; i <= EncodeSteps; i++)
            t[i] = LinearToSrgb(i / (float)EncodeSteps) * 255.0f;
        return t;
    }

    /// <summary>Linear colour to its sRGB code (0 to 1).</summary>
    public static float LinearToSrgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1.0f / 2.4f) - 0.055f;

    /// <summary>An sRGB code (0 to 1) to linear colour.</summary>
    public static float SrgbToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    /// <summary>
    /// Bakes one chunk: <paramref name="size"/> x <paramref name="size"/> texels (a power of two), texel (0, 0) at the chunk's first grid vertex and texel (size-1, size-1) at its last, with the mip chain.
    /// <paramref name="lodBias"/> is the preset's octave retirement bias (the shader's <c>lod_bias</c>); <paramref name="biomeOn"/> false leaves the biome dressing out.
    /// </summary>
    public static BakeResult BakeChunk(Surface surface, ChunkAttributes grid, int size, float lodBias, bool biomeOn)
    {
        var quads = Side - 1;
        var snowy = false;
        var texelsPerQuad = (size - 1) / (float)quads;
        // One megabyte of working floats per bake, kept per thread (every texel is written before it is read).
        var colour = _colourScratch is { } kept && kept.Length == size * size * 4 ? kept : (_colourScratch = new float[size * size * 4]);
        var attribute = new float[16];
        for (var y = 0; y < size; y++)
        {
            var sy = y / (float)(size - 1) * quads;
            var j = Math.Min((int)sy, quads - 1);
            var fy = sy - j;
            for (var x = 0; x < size; x++)
            {
                var sx = x / (float)(size - 1) * quads;
                var i = Math.Min((int)sx, quads - 1);
                var fx = sx - i;
                Interpolate(grid, i, j, fx, fy, attribute);
                var footprint = QuadFootprint(grid, i, j) / texelsPerQuad * PixelPerTexel;
                Ground(surface, attribute, footprint, lodBias, biomeOn, 0.0f, 0.0f, out var r, out var g, out var b, out var nMid, out var snow, out _);
                if (snow)
                    snowy = true;
                var o = (y * size + x) * 4;
                colour[o] = r / ColourScale;
                colour[o + 1] = g / ColourScale;
                colour[o + 2] = b / ColourScale;
                colour[o + 3] = Math.Clamp(nMid * 0.5f + 0.5f, 0.0f, 1.0f);
            }
        }
        var ground = EncodeWithMips(colour, size);
        if (!snowy)
            return new BakeResult(ground, null);
        // Plan 1516: snow lies in patches whose edges the fine noise moves (the shader's snow cover adds half of it), so a snowy chunk's texture above holds the ground at snow cover 0 and this second,
        // smaller texture the ground at cover 1 and the cover's argument without the fine noise. The shader makes the cover per pixel and mixes the two (the ground is linear in the cover but for the
        // rock share's clamp). The footprint is the full-size texel's, so both textures retire the noise octaves the same way.
        var snowColour = _snowScratch is { } keptSnow && keptSnow.Length == SnowSize * SnowSize * 4 ? keptSnow : (_snowScratch = new float[SnowSize * SnowSize * 4]);
        for (var y = 0; y < SnowSize; y++)
        {
            var sy = y / (float)(SnowSize - 1) * quads;
            var j = Math.Min((int)sy, quads - 1);
            var fy = sy - j;
            for (var x = 0; x < SnowSize; x++)
            {
                var sx = x / (float)(SnowSize - 1) * quads;
                var i = Math.Min((int)sx, quads - 1);
                var fx = sx - i;
                Interpolate(grid, i, j, fx, fy, attribute);
                var footprint = QuadFootprint(grid, i, j) / texelsPerQuad * PixelPerTexel;
                Ground(surface, attribute, footprint, lodBias, biomeOn, 1.0f, footprint * SnowArgumentFootprintScale, out var r, out var g, out var b, out _, out _, out var argument);
                var o = (y * SnowSize + x) * 4;
                snowColour[o] = r / SnowColourScale;
                snowColour[o + 1] = g / SnowColourScale;
                snowColour[o + 2] = b / SnowColourScale;
                snowColour[o + 3] = Math.Clamp((argument + SnowArgumentRange) / (2.0f * SnowArgumentRange), 0.0f, 1.0f);
            }
        }
        return new BakeResult(ground, EncodeWithMips(snowColour, SnowSize));
    }

    /// <summary>Test and tooling: the ground colour (linear, no fine noise) at one place of a chunk's grid at the given snow cover (0 to 1), with the cover's argument.</summary>
    public static (float R, float G, float B, float Argument) GroundAt(Surface surface, ChunkAttributes grid, int quadI, int quadJ, float fx, float fy, float footprint, float lodBias, bool biomeOn, float cover)
    {
        var attribute = new float[16];
        Interpolate(grid, quadI, quadJ, fx, fy, attribute);
        Ground(surface, attribute, footprint, lodBias, biomeOn, cover, footprint * SnowArgumentFootprintScale, out var r, out var g, out var b, out _, out _, out var argument);
        return (r, g, b, argument);
    }

    /// <summary>The baked textures of one chunk: the ground (cover 0 for a snowy chunk) and, for a chunk with snow in it, the snow texture.</summary>
    public sealed record BakeResult(byte[] Ground, byte[]? Snow);

    /// <summary>A family snow share above this at a texel marks the chunk as snowy (it gets the snow texture besides the ground one).</summary>
    public const float SnowShareThreshold = 0.02f;

    /// <summary>Texels a side of a snowy chunk's snow texture: a quarter of the ground texture's texels. What it holds (the full-snow colour, the cover's argument) is as smooth as the ground's coarse part.</summary>
    public const int SnowSize = 128;

    /// <summary>The footprint the snow cover's argument retires the coarse octaves with, as a share of the ground texture's (a pixel facing the ground covers 0.3 to 0.65 of a texel; the shader's own pixel is what the full block uses).</summary>
    public const float SnowArgumentFootprintScale = 0.4f;

    /// <summary>The snow texture's colour is stored over this (sRGB coded): snow under a bright noise value and the colour map's tint passes 1.5.</summary>
    public const float SnowColourScale = 2.5f;

    /// <summary>The snow cover's argument (coarse noise plus the snow share's term) is stored as (argument + this) / (2 x this), clamped: the cover's ramp spans -0.15 to 0.25 and saturates well inside.</summary>
    public const float SnowArgumentRange = 0.8f;

    [ThreadStatic]
    private static float[]? _snowScratch;

    [ThreadStatic]
    private static float[]? _colourScratch;

    // Attribute slots: 0 u, 1 v, 2 elevation, 3 cos slope, 4..7 family, 8..10 tile.
    private static void Interpolate(ChunkAttributes a, int i, int j, float fx, float fy, float[] outValues)
    {
        var v00 = j * Side + i;
        var v10 = v00 + 1;
        var v01 = v00 + Side;
        var v11 = v01 + 1;
        int p, q, r;
        float wp, wq, wr;
        if (fx + fy <= 1.0f)
        {
            p = v00; q = v10; r = v01;
            wp = 1.0f - fx - fy; wq = fx; wr = fy;
        }
        else
        {
            p = v10; q = v11; r = v01;
            wp = 1.0f - fy; wq = fx + fy - 1.0f; wr = 1.0f - fx;
        }
        outValues[0] = a.U[p] * wp + a.U[q] * wq + a.U[r] * wr;
        outValues[1] = a.V[p] * wp + a.V[q] * wq + a.V[r] * wr;
        outValues[2] = a.ElevationMetres[p] * wp + a.ElevationMetres[q] * wq + a.ElevationMetres[r] * wr;
        outValues[3] = a.CosSlope[p] * wp + a.CosSlope[q] * wq + a.CosSlope[r] * wr;
        for (var k = 0; k < 4; k++)
            outValues[4 + k] = a.Family[p * 4 + k] * wp + a.Family[q * 4 + k] * wq + a.Family[r * 4 + k] * wr;
        for (var k = 0; k < 3; k++)
            outValues[8 + k] = a.Tile[p * 3 + k] * wp + a.Tile[q * 3 + k] * wq + a.Tile[r * 3 + k] * wr;
    }

    /// <summary>Metres across one grid quad along its longer edge (the shader's footprint is metres per pixel).</summary>
    private static float QuadFootprint(ChunkAttributes a, int i, int j)
    {
        var v00 = (j * Side + i) * 3;
        var v10 = v00 + 3;
        var v01 = v00 + Side * 3;
        var dx = Dist(a.Tile, v00, v10);
        var dy = Dist(a.Tile, v00, v01);
        return Math.Max(Math.Max(dx, dy), 0.001f);
    }

    private static float Dist(float[] t, int a, int b)
    {
        var x = t[a] - t[b];
        var y = t[a + 1] - t[b + 1];
        var z = t[a + 2] - t[b + 2];
        return MathF.Sqrt(x * x + y * y + z * z);
    }

    private static byte[] EncodeWithMips(float[] colour, int size, bool srgb = true)
    {
        var data = new byte[ByteCount(size)];
        var offset = 0;
        var level = colour;
        var s = size;
        while (true)
        {
            for (var p = 0; p < s * s; p++)
            {
                data[offset + p * 4] = srgb ? EncodeColour(level[p * 4]) : (byte)(Math.Clamp(level[p * 4], 0.0f, 1.0f) * 255.0f + 0.5f);
                data[offset + p * 4 + 1] = srgb ? EncodeColour(level[p * 4 + 1]) : (byte)(Math.Clamp(level[p * 4 + 1], 0.0f, 1.0f) * 255.0f + 0.5f);
                data[offset + p * 4 + 2] = srgb ? EncodeColour(level[p * 4 + 2]) : (byte)(Math.Clamp(level[p * 4 + 2], 0.0f, 1.0f) * 255.0f + 0.5f);
                data[offset + p * 4 + 3] = (byte)(level[p * 4 + 3] * 255.0f + 0.5f);
            }
            offset += s * s * 4;
            if (s == 1)
                break;
            var n = s / 2;
            var next = new float[n * n * 4];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    for (var c = 0; c < 4; c++)
                        next[(y * n + x) * 4 + c] = 0.25f * (level[((y * 2) * s + x * 2) * 4 + c] + level[((y * 2) * s + x * 2 + 1) * 4 + c]
                            + level[((y * 2 + 1) * s + x * 2) * 4 + c] + level[((y * 2 + 1) * s + x * 2 + 1) * 4 + c]);
            level = next;
            s = n;
        }
        return data;
    }

    private static byte EncodeColour(float linearHalf)
    {
        var index = (int)(Math.Clamp(linearHalf, 0.0f, 1.0f) * EncodeSteps + 0.5f);
        return (byte)(SrgbEncode[index] + 0.5f);
    }

    // ---- the shader's ground block ------------------------------------------------------------------------------------------------

    private static void Ground(Surface s, float[] a, float footprint, float lodBias, bool biomeOn, float forcedCover, float argumentFootprint, out float outR, out float outG, out float outB, out float nMid, out bool snow, out float coverArgument)
    {
        var u = a[0];
        var v = a[1];
        var elev = a[2];
        var cosSlope = a[3];
        var lon = (u - 0.5f) * 6.2831853f;
        var lat = (0.5f - v) * 3.14159265f;
        var cosLat = MathF.Cos(lat);
        var bx = cosLat * MathF.Sin(lon) * s.Radius;
        var by = MathF.Sin(lat) * s.Radius;
        var bz = -cosLat * MathF.Cos(lon) * s.Radius;

        CoarseNoise(bx, by, bz, footprint, lodBias, out nMid, out var nCol);

        float fx = a[4], fy = a[5], fz = a[6], fw = a[7];
        var biomeK = 0.0f;
        float soilR = 1, soilG = 1, soilB = 1;
        var lookTone = 1.0f;
        if (biomeOn && s.Biome is { } biome)
        {
            var wy = VNoise(a[8] + 371.0f, a[9] + 1013.0f, a[10] + 17.0f, 8, 4242u) * 2.0f - 1.0f;
            var buvX = u + nMid * (1.2f / biome.Width);
            var buvY = v + wy * 0.5f * (1.2f / biome.Width);
            Bilinear(biome.Soil, biome.Width, biome.Height, buvX, buvY, out var sr, out var sg, out var sb, out var sa);
            Bilinear(biome.Family, biome.Width, biome.Height, buvX, buvY, out var tr, out var tg, out var tb, out var ta);
            Bilinear(biome.Look, biome.Width, biome.Height, buvX, buvY, out var lr, out _, out _, out _);
            lookTone = lr * 2.0f;
            biomeK = sa;
            var soilScale = (float)biome.SoilScale;
            var inv = soilScale / MathF.Max(sa, 0.02f);
            soilR = sr * inv;
            soilG = sg * inv;
            soilB = sb * inv;
            var tx = fx * (1.0f - biomeK) + tr;
            var ty = fy * (1.0f - biomeK) + tg;
            var tz = fz * (1.0f - biomeK) + tb;
            var tw = fw * (1.0f - biomeK) + ta;
            var keepRock = MathF.Max(ty, fy);
            var others = MathF.Max(tx + tz + tw, 0.0001f);
            var k = (1.0f - keepRock) / others;
            fx = tx * k;
            fy = keepRock;
            fz = tz * k;
            fw = tw * k;
        }

        snow = fw > SnowShareThreshold;
        var rock = fy > 0.02f ? Clamp(fy + 0.6f * nMid, 0.0f, 1.0f) : 0.0f;
        var rest = MathF.Max(1.0f - fy, 0.0001f);
        var scale = (1.0f - rock) / rest;
        var wg = fx * scale;
        var ws = fz * scale;
        var wn = fw * scale;
        // The snow patches are the far tail of the coarse noise (a share of a few per cent needs the sum to reach 0.2 or more), so the cover argument keeps the octaves a pixel keeps (a pixel covers well under
        // a texel, see PixelPerTexel), not the ones the texel keeps: with the texel's footprint the 128 and 256 m octaves were retired in the coarser chunks and most of the small patches were gone.
        var nArgument = nMid;
        if (argumentFootprint > 0.0f)
            CoarseNoise(bx, by, bz, argumentFootprint, lodBias, out nArgument, out _);
        coverArgument = nArgument + (fw - 0.5f) * 0.8f;
        var snowCover = forcedCover;
        wn *= snowCover;
        rock = Clamp(rock + fw * (1.0f - snowCover), 0.0f, 1.0f);

        // The shoreline sand.
        var shift = s.BeachWobble * Clamp(nMid * 2.0f, -1.0f, 1.0f);
        var widthK = 1.0f;
        if (elev < s.BeachEnd * (1.0f + s.BeachWider) + 2.0f)
        {
            Rotate(Rot1, bx, by, bz, out var r1x, out var r1y, out var r1z);
            Rotate(Rot2, bx, by, bz, out var r2x, out var r2y, out var r2z);
            var wide = 0.7f * (VNoiseNp(r1x + 913.0f, r1y + 2087.0f, r1z + 311.0f, 700.0f, 5113u) * 2.0f - 1.0f)
                     + 0.3f * (VNoiseNp(r2x + 77.0f, r2y + 1409.0f, r2z + 4241.0f, 200.0f, 7019u) * 2.0f - 1.0f);
            wide = Clamp(wide * 2.6f, -1.0f, 1.0f);
            var rawK = wide >= 0.0f ? 1.0f + s.BeachWider * wide : 1.0f + s.BeachNarrower * wide;
            var vary = Mix(s.BeachSteepVariation, 1.0f, SmoothStep(s.BeachVaryCosSteep, s.BeachVaryCosFlat, cosSlope));
            widthK = MathF.Max(0.02f, 1.0f + (rawK - 1.0f) * vary);
        }
        shift *= MathF.Min(widthK, 1.0f);
        var beach = (1.0f - SmoothStep(s.BeachFull * widthK + shift, s.BeachEnd * widthK + shift, elev)) * SmoothStep(s.BeachCosSteep, s.BeachCosFlat, cosSlope);
        wg *= 1.0f - beach;
        rock *= 1.0f - beach;
        wn *= 1.0f - beach;
        ws = ws * (1.0f - beach) + beach;

        var shareSum = wg + rock + ws + wn;
        if (s.WeightFix && shareSum < 1.0f)
            rock += 1.0f - shareSum;

        var homeBiome = biomeOn && s.Biome is not null;
        var fc = s.FamilyColour;
        float g0r = fc[0], g0g = fc[1], g0b = fc[2];
        float s0r = fc[6], s0g = fc[7], s0b = fc[8];
        if (homeBiome)
        {
            g0r = Mix(g0r, soilR, biomeK);
            g0g = Mix(g0g, soilG, biomeK);
            g0b = Mix(g0b, soilB, biomeK);
            s0r = Mix(s0r, soilR, biomeK);
            s0g = Mix(s0g, soilG, biomeK);
            s0b = Mix(s0b, soilB, biomeK);
        }
        var lushT = SmoothStep(-0.05f, 0.4f, nCol);
        // grass = grass_base * mix(vec3(1), mix(vec3(1.9, 1.5, 0.6), vec3(1.3, 1.15, 0.85), biome_k), t)
        var lushR = 1.0f * (1.0f - lushT) + Mix(1.9f, 1.3f, biomeK) * lushT;
        var lushG = 1.0f * (1.0f - lushT) + Mix(1.5f, 1.15f, biomeK) * lushT;
        var lushB = 1.0f * (1.0f - lushT) + Mix(0.6f, 0.85f, biomeK) * lushT;
        var grassR = g0r * lushR;
        var grassG = g0g * lushG;
        var grassB = g0b * lushB;
        var sandMul = 1.0f + 0.5f * nCol;
        var sandR = Mix(s0r, s.BeachColour[0], beach) * sandMul;
        var sandG = Mix(s0g, s.BeachColour[1], beach) * sandMul;
        var sandB = Mix(s0b, s.BeachColour[2], beach) * sandMul;
        var gr = grassR * wg + fc[3] * rock + sandR * ws + fc[9] * wn;
        var gg = grassG * wg + fc[4] * rock + sandG * ws + fc[10] * wn;
        var gb = grassB * wg + fc[5] * rock + sandB * ws + fc[11] * wn;
        var tone = MathF.Max(1.0f + 1.1f * nMid, s.WeightFix ? 0.3f : 0.1f);
        gr *= tone;
        gg *= tone;
        gb *= tone;
        if (homeBiome)
        {
            gr *= lookTone;
            gg *= lookTone;
            gb *= lookTone;
        }
        // Below the shore the shader mixes in the sand and the dark sea floor by the pixel's own depth (the land / sea edge is as sharp as a pixel, however coarse the texel), so the land colour is
        // baked as it is without the mix. The colour map's tint applies to both, so it is baked into the land colour and the shader makes it again for the pixels under water.
        // The colour map at low frequency: a tint only (the home map is one flat land colour with a coast outline).
        s.Mid.Sample(u, v, out var mr, out var mg, out var mb);
        s.Broad.Sample(u, v, out var br, out var bg, out var bb);
        var lMid = MathF.Max(mr * 0.2126f + mg * 0.7152f + mb * 0.0722f, 0.002f);
        var lBroad = MathF.Max(br * 0.2126f + bg * 0.7152f + bb * 0.0722f, 0.002f);
        var lumTint = Clamp(lMid / lBroad, 0.7f, 1.4f);
        var tintR = 1.0f * 0.3f + Clamp(mr / lMid / MathF.Max(br / lBroad, 0.02f), 0.8f, 1.25f) * lumTint * 0.7f;
        var tintG = 1.0f * 0.3f + Clamp(mg / lMid / MathF.Max(bg / lBroad, 0.02f), 0.8f, 1.25f) * lumTint * 0.7f;
        var tintB = 1.0f * 0.3f + Clamp(mb / lMid / MathF.Max(bb / lBroad, 0.02f), 0.8f, 1.25f) * lumTint * 0.7f;
        outR = gr * tintR;
        outG = gg * tintG;
        outB = gb * tintB;
    }

    /// <summary>The shader's <c>ground_noise</c> coarse part for the home body: x = the six octaves (cells 6 km to 128 m), z = the four patch octaves, each about -1 to 1.</summary>
    private static void CoarseNoise(float px, float py, float pz, float footprint, float lodBias, out float nMid, out float nCol)
    {
        float lo = 0.0f, col = 0.0f, loN = 0.0f, colN = 0.0f;
        for (var k = 0; k < 6; k++)
        {
            var cell = CoarseCells[k];
            var vis = Clamp(1.0f - footprint * lodBias / cell, 0.0f, 1.0f);
            var patch = k < 4;
            if (vis > 0.0f)
            {
                Rotate(k % 3 == 0 ? Rot0 : (k % 3 == 1 ? Rot1 : Rot2), px, py, pz, out var rx, out var ry, out var rz);
                var raw = VNoiseNp(rx + k * 7919.0f + 311.0f, ry + k * 104729.0f + 17.0f, rz + k * 1299709.0f + 523.0f, cell * (1.0f + 0.037f * k), 11u + (uint)k * 7919u) * 2.0f - 1.0f;
                lo += CoarseAmps[k] * vis * raw;
                if (patch)
                    col += CoarseAmps[k] * vis * raw;
            }
            loN += CoarseAmps[k];
            if (patch)
                colN += CoarseAmps[k];
        }
        nMid = lo / loN;
        nCol = col / colN;
    }

    private static void Rotate(float[] m, float x, float y, float z, out float ox, out float oy, out float oz)
    {
        ox = m[0] * x + m[3] * y + m[6] * z;
        oy = m[1] * x + m[4] * y + m[7] * z;
        oz = m[2] * x + m[5] * y + m[8] * z;
    }

    /// <summary>The shader's <c>hash_np</c>: a lattice cell's hash in [0, 1].</summary>
    public static float HashNp(int x, int y, int z, uint seed)
    {
        unchecked
        {
            var h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u ^ seed;
            h ^= h >> 15;
            h *= 0x2c1b3c6du;
            h ^= h >> 12;
            h *= 0x297a2d39u;
            h ^= h >> 15;
            return (h & 0xffffffu) / 16777215.0f;
        }
    }

    /// <summary>Non-periodic 3D value noise, <paramref name="cell"/> metres per lattice cell (the shader's <c>vnoise_np</c>).</summary>
    public static float VNoiseNp(float x, float y, float z, float cell, uint seed)
    {
        var qx = x / cell;
        var qy = y / cell;
        var qz = z / cell;
        var ix = MathF.Floor(qx);
        var iy = MathF.Floor(qy);
        var iz = MathF.Floor(qz);
        var fx = qx - ix;
        var fy = qy - iy;
        var fz = qz - iz;
        fx = fx * fx * (3.0f - 2.0f * fx);
        fy = fy * fy * (3.0f - 2.0f * fy);
        fz = fz * fz * (3.0f - 2.0f * fz);
        var bx = (int)ix;
        var by = (int)iy;
        var bz = (int)iz;
        var c000 = HashNp(bx, by, bz, seed);
        var c100 = HashNp(bx + 1, by, bz, seed);
        var c010 = HashNp(bx, by + 1, bz, seed);
        var c110 = HashNp(bx + 1, by + 1, bz, seed);
        var c001 = HashNp(bx, by, bz + 1, seed);
        var c101 = HashNp(bx + 1, by, bz + 1, seed);
        var c011 = HashNp(bx, by + 1, bz + 1, seed);
        var c111 = HashNp(bx + 1, by + 1, bz + 1, seed);
        var z0 = Mix(Mix(c000, c100, fx), Mix(c010, c110, fx), fy);
        var z1 = Mix(Mix(c001, c101, fx), Mix(c011, c111, fx), fy);
        return Mix(z0, z1, fz);
    }

    /// <summary>Periodic 3D value noise: the tiling position repeats every 4096 m, <paramref name="cells"/> (a power of two) lattice cells across the period (the shader's <c>vnoise</c>).</summary>
    public static float VNoise(float x, float y, float z, int cells, uint seed)
    {
        var k = cells / 4096.0f;
        var qx = x * k;
        var qy = y * k;
        var qz = z * k;
        var ix = MathF.Floor(qx);
        var iy = MathF.Floor(qy);
        var iz = MathF.Floor(qz);
        var fx = qx - ix;
        var fy = qy - iy;
        var fz = qz - iz;
        fx = fx * fx * (3.0f - 2.0f * fx);
        fy = fy * fy * (3.0f - 2.0f * fy);
        fz = fz * fz * (3.0f - 2.0f * fz);
        var mask = cells - 1;
        var bx = (int)ix;
        var by = (int)iy;
        var bz = (int)iz;
        var c000 = HashNp((bx) & mask, (by) & mask, (bz) & mask, seed);
        var c100 = HashNp((bx + 1) & mask, (by) & mask, (bz) & mask, seed);
        var c010 = HashNp((bx) & mask, (by + 1) & mask, (bz) & mask, seed);
        var c110 = HashNp((bx + 1) & mask, (by + 1) & mask, (bz) & mask, seed);
        var c001 = HashNp((bx) & mask, (by) & mask, (bz + 1) & mask, seed);
        var c101 = HashNp((bx + 1) & mask, (by) & mask, (bz + 1) & mask, seed);
        var c011 = HashNp((bx) & mask, (by + 1) & mask, (bz + 1) & mask, seed);
        var c111 = HashNp((bx + 1) & mask, (by + 1) & mask, (bz + 1) & mask, seed);
        var z0 = Mix(Mix(c000, c100, fx), Mix(c010, c110, fx), fy);
        var z1 = Mix(Mix(c001, c101, fx), Mix(c011, c111, fx), fy);
        return Mix(z0, z1, fz);
    }

    /// <summary>A texture lookup with the shader's bilinear filter and repeat on both axes (the biome images, sampled raw: 0 to 1).</summary>
    private static void Bilinear(byte[] rgba, int w, int h, float u, float v, out float r, out float g, out float b, out float a)
    {
        var x = u * w - 0.5f;
        var y = v * h - 0.5f;
        var fx0 = MathF.Floor(x);
        var fy0 = MathF.Floor(y);
        var fx = x - fx0;
        var fy = y - fy0;
        var x0 = Wrap((int)fx0, w);
        var x1 = Wrap((int)fx0 + 1, w);
        var y0 = Wrap((int)fy0, h);
        var y1 = Wrap((int)fy0 + 1, h);
        r = Tap(rgba, w, x0, x1, y0, y1, fx, fy, 0);
        g = Tap(rgba, w, x0, x1, y0, y1, fx, fy, 1);
        b = Tap(rgba, w, x0, x1, y0, y1, fx, fy, 2);
        a = Tap(rgba, w, x0, x1, y0, y1, fx, fy, 3);
    }

    private static float Tap(byte[] rgba, int w, int x0, int x1, int y0, int y1, float fx, float fy, int c)
    {
        var a = rgba[(y0 * w + x0) * 4 + c];
        var b = rgba[(y0 * w + x1) * 4 + c];
        var cc = rgba[(y1 * w + x0) * 4 + c];
        var d = rgba[(y1 * w + x1) * 4 + c];
        return ((a * (1 - fx) + b * fx) * (1 - fy) + (cc * (1 - fx) + d * fx) * fy) / 255.0f;
    }

    private static int Wrap(int i, int n)
    {
        var m = i % n;
        return m < 0 ? m + n : m;
    }

    private static float Mix(float a, float b, float t) => a * (1.0f - t) + b * t;

    private static float Clamp(float x, float lo, float hi) => x < lo ? lo : (x > hi ? hi : x);

    private static float SmoothStep(float e0, float e1, float x)
    {
        var t = Clamp((x - e0) / (e1 - e0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }
}
