// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Numerics;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Plan 1524: the ground of a body that is not the home one (every other body draws its own colour map as the base, dressed by <c>macro_noise</c> and <c>body_look</c> in the terrain shader, plan 339 and 381),
/// baked the way plan 501 bakes the home ground: once per chunk on a background thread, so the pixel no longer evaluates the macro field (21 value-noise lookups of 8 hashes each), the two coarse octaves, the
/// biome dressing and the four crater lattices. What stays on the GPU: the fine noise octaves (they scale the tone, <c>0.3 x look.Macro x fine</c>), the detail textures, the lighting and the haze.
/// </summary>
/// <remarks>
/// <para>Two textures per chunk. The ground texture (the plan 501 array layer, RGBA8): the colour with the tone left out (<c>mix(palette, rocky palette, slope) x highland x biome tone x dust</c>, linear
/// colour over <see cref="AirColourScale"/>, sRGB-coded) and in alpha the tone without the fine noise (<c>1 + look.Macro (1.7 macro + 0.7 coarse)</c>, over <see cref="AirToneScale"/>). The crater texture
/// (<see cref="CraterSize"/> squared, the slot the home body's snow texture has): the craters' brightness change as <c>fresh + wall . sun</c>. A crater's wall shading depends on the sun only through
/// the dot product of the wall's ground direction with the sun (<c>sun_strength x side = flat_away . sun</c>), so the texture holds the sun-independent part (R) and the summed wall direction as an east
/// and a north component (G, B) and the shader takes the dot product with the live sun: the bake does not depend on the time of day. Each is coded over +-<see cref="CraterRange"/>.</para>
/// <para>A chunk with a snow share in it (the family weights of another body have none, a biome's family image can add some) is not baked (<c>null</c>): the snow cover follows the pixel's fine noise.</para>
/// </remarks>
public static partial class TerrainGroundBake
{
    /// <summary>The airless colour texture holds the colour over this (sRGB-coded): the palette times the biome tone (up to 2) and the highland term.</summary>
    public const float AirColourScale = 2.5f;

    /// <summary>The tone without the fine noise is stored as tone / this (alpha).</summary>
    public const float AirToneScale = 2.5f;

    /// <summary>The crater texture codes each value as 0.5 + value / (2 x this).</summary>
    public const float CraterRange = 1.0f;

    /// <summary>Texels a side of the crater texture (the snow texture's size: the same second array).</summary>
    public const int CraterSize = SnowSize;

    /// <summary>
    /// The pixel footprint the craters are baked for, as a share of the ground texture's texel (a facing pixel covers 0.3 to 0.65 of one, see <see cref="PixelPerTexel"/>): a crater's visibility fades with its
    /// width in pixels, and its far fade with the pixel's metres.
    /// </summary>
    public const float CraterFootprintScale = 0.5f;

    private static readonly float[] MacroCells = Array.ConvertAll(TerrainShadingRules.MacroCellMetres, c => (float)c);
    private static readonly float[] CraterCells = Array.ConvertAll(TerrainShadingRules.CraterCellMetres, c => (float)c);
    private static readonly float[] CraterOccupancy = Array.ConvertAll(TerrainShadingRules.CraterCellOccupancy, c => (float)c);

    [ThreadStatic]
    private static float[]? _airScratch;

    [ThreadStatic]
    private static float[]? _craterScratch;

    /// <summary>What a non-home body's ground depends on besides the chunk: the body's look rules, its colour map's two blurred copies and the biome images.</summary>
    public sealed class AirlessSurface
    {
        public readonly float Radius;
        public readonly TerrainShadingRules.BodyLookParams Look;
        public readonly MapMip Mip5;
        public readonly MapMip Mip6;
        public readonly BiomeSurfaceImages? Biome;
        public readonly bool WeightFix;
        public readonly bool EdgeFade;

        /// <param name="radiusMetres">The body radius the shader's <c>body_radius</c> holds.</param>
        /// <param name="bodyId">The body (its look parameters, <see cref="TerrainShadingRules.BodyLook"/>).</param>
        /// <param name="biome">The baked biome images, or null.</param>
        /// <param name="mip5">The colour map at mip 5 (the jittered palette lookup).</param>
        /// <param name="mip6">The colour map at mip 6 (the plain palette lookup).</param>
        /// <param name="weightFix">False draws the family shares as before plan 354.</param>
        /// <param name="cratersOn">False leaves the craters out (<c>PERIAPSIS_CRATER_EDGE=off</c>).</param>
        /// <param name="edgeFade">False draws a crater cut at its cell's face (<c>PERIAPSIS_CRATER_EDGE=0</c>).</param>
        public AirlessSurface(double radiusMetres, int bodyId, BiomeSurfaceImages? biome, MapMip mip5, MapMip mip6, bool weightFix = true, bool cratersOn = true, bool edgeFade = true)
        {
            Radius = (float)Math.Max(radiusMetres, 1000.0);
            var look = TerrainShadingRules.BodyLook(bodyId);
            Look = cratersOn ? look : look with { Crater = 0.0 };
            Mip5 = mip5;
            Mip6 = mip6;
            Biome = biome;
            WeightFix = weightFix;
            EdgeFade = edgeFade;
        }
    }

    /// <summary>
    /// Bakes one chunk of a non-home body: the ground texture (<paramref name="size"/> squared, with its mips) and the crater texture (<see cref="CraterSize"/> squared, with its mips; null when the body has no
    /// craters). Null when the chunk has snow in it (see the type's remarks).
    /// </summary>
    public static BakeResult? BakeAirlessChunk(AirlessSurface surface, ChunkAttributes grid, int size, float lodBias, bool biomeOn)
    {
        var quads = Side - 1;
        var texelsPerQuad = (size - 1) / (float)quads;
        var colour = _airScratch is { } kept && kept.Length == size * size * 4 ? kept : (_airScratch = new float[size * size * 4]);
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
                if (!AirGround(surface, attribute, footprint, lodBias, biomeOn, out var r, out var g, out var b, out var tone))
                    return null;
                var o = (y * size + x) * 4;
                colour[o] = r / AirColourScale;
                colour[o + 1] = g / AirColourScale;
                colour[o + 2] = b / AirColourScale;
                colour[o + 3] = Math.Clamp(tone / AirToneScale, 0.0f, 1.0f);
            }
        }
        var ground = EncodeWithMips(colour, size);
        if (surface.Look.Crater <= 0.001)
            return new BakeResult(ground, null);
        var craters = _craterScratch is { } keptCraters && keptCraters.Length == CraterSize * CraterSize * 4 ? keptCraters : (_craterScratch = new float[CraterSize * CraterSize * 4]);
        for (var y = 0; y < CraterSize; y++)
        {
            var sy = y / (float)(CraterSize - 1) * quads;
            var j = Math.Min((int)sy, quads - 1);
            var fy = sy - j;
            for (var x = 0; x < CraterSize; x++)
            {
                var sx = x / (float)(CraterSize - 1) * quads;
                var i = Math.Min((int)sx, quads - 1);
                var fx = sx - i;
                Interpolate(grid, i, j, fx, fy, attribute);
                var texel = QuadFootprint(grid, i, j) / texelsPerQuad * PixelPerTexel;
                AirCraters(surface, attribute, texel, texel * CraterFootprintScale, lodBias, biomeOn, out var fresh, out var east, out var north);
                var o = (y * CraterSize + x) * 4;
                craters[o] = 0.5f + fresh / (2.0f * CraterRange);
                craters[o + 1] = 0.5f + east / (2.0f * CraterRange);
                craters[o + 2] = 0.5f + north / (2.0f * CraterRange);
                craters[o + 3] = 1.0f;
            }
        }
        return new BakeResult(ground, EncodeWithMips(craters, CraterSize, srgb: false));
    }

    /// <summary>Test and tooling: the baked ground colour (linear, without the tone), the tone without the fine noise, at one place of a chunk's grid. False for a snowy place.</summary>
    public static bool AirGroundAt(AirlessSurface surface, ChunkAttributes grid, int quadI, int quadJ, float fx, float fy, float footprint, float lodBias, bool biomeOn, out (float R, float G, float B, float Tone) ground)
    {
        var attribute = new float[16];
        Interpolate(grid, quadI, quadJ, fx, fy, attribute);
        var ok = AirGround(surface, attribute, footprint, lodBias, biomeOn, out var r, out var g, out var b, out var tone);
        ground = (r, g, b, tone);
        return ok;
    }

    /// <summary>Test and tooling: the crater terms at one place: the sun-independent change, and the wall direction's east and north parts (the change at a sun is <c>fresh + east x sun.east + north x sun.north</c>).</summary>
    public static (float Fresh, float East, float North) CratersAt(AirlessSurface surface, ChunkAttributes grid, int quadI, int quadJ, float fx, float fy, float pixelFootprint, float lodBias, bool biomeOn)
    {
        var attribute = new float[16];
        Interpolate(grid, quadI, quadJ, fx, fy, attribute);
        AirCraters(surface, attribute, pixelFootprint * 2.0f, pixelFootprint, lodBias, biomeOn, out var fresh, out var east, out var north);
        return (fresh, east, north);
    }

    // ---- the shader's ground block for a body that is not the home one ---------------------------------------------------------------

    private struct BiomeSample
    {
        public float K;
        public float SoilR, SoilG, SoilB;
        public float LookX, LookY, LookZ;
        public float TargetR, TargetG, TargetB, TargetA;
    }

    private static bool Biome(AirlessSurface s, float[] a, float nMid, out BiomeSample biome)
    {
        biome = default;
        biome.LookX = biome.LookY = biome.LookZ = 1.0f;
        biome.SoilR = biome.SoilG = biome.SoilB = 1.0f;
        if (s.Biome is not { } images)
            return false;
        var wy = VNoise(a[8] + 371.0f, a[9] + 1013.0f, a[10] + 17.0f, 8, 4242u) * 2.0f - 1.0f;
        var buvX = a[0] + nMid * (1.2f / images.Width);
        var buvY = a[1] + wy * 0.5f * (1.2f / images.Width);
        Bilinear(images.Soil, images.Width, images.Height, buvX, buvY, out var sr, out var sg, out var sb, out var sa);
        Bilinear(images.Family, images.Width, images.Height, buvX, buvY, out var tr, out var tg, out var tb, out var ta);
        Bilinear(images.Look, images.Width, images.Height, buvX, buvY, out var lr, out var lg, out var lb, out _);
        biome.LookX = lr * 2.0f;
        biome.LookY = lg * 2.0f;
        biome.LookZ = lb * 2.0f;
        biome.K = sa;
        var inv = (float)images.SoilScale / MathF.Max(sa, 0.02f);
        biome.SoilR = sr * inv;
        biome.SoilG = sg * inv;
        biome.SoilB = sb * inv;
        biome.TargetR = tr;
        biome.TargetG = tg;
        biome.TargetB = tb;
        biome.TargetA = ta;
        return true;
    }

    private static void AirBodyPosition(AirlessSurface s, float[] a, out float bx, out float by, out float bz)
    {
        var lon = (a[0] - 0.5f) * 6.2831853f;
        var lat = (0.5f - a[1]) * 3.14159265f;
        var cosLat = MathF.Cos(lat);
        bx = cosLat * MathF.Sin(lon) * s.Radius;
        by = MathF.Sin(lat) * s.Radius;
        bz = -cosLat * MathF.Cos(lon) * s.Radius;
    }

    /// <summary>The ground noise's coarse part for a body whose colour map is the base: the shader retires the four patch octaves (cells 6 km to 512 m) whole, so only the 256 m and 128 m ones are made.</summary>
    private static float AirCoarseNoise(float px, float py, float pz, float footprint, float lodBias)
    {
        float lo = 0.0f, loN = 0.0f;
        for (var k = 0; k < 6; k++)
        {
            loN += CoarseAmps[k];
            if (k < 4)
                continue;
            var cell = CoarseCells[k];
            var vis = Clamp(1.0f - footprint * lodBias / cell, 0.0f, 1.0f);
            if (vis <= 0.0f)
                continue;
            Rotate(k % 3 == 0 ? Rot0 : (k % 3 == 1 ? Rot1 : Rot2), px, py, pz, out var rx, out var ry, out var rz);
            var raw = VNoiseNp(rx + k * 7919.0f + 311.0f, ry + k * 104729.0f + 17.0f, rz + k * 1299709.0f + 523.0f, cell * (1.0f + 0.037f * k), 11u + (uint)k * 7919u) * 2.0f - 1.0f;
            lo += CoarseAmps[k] * vis * raw;
        }
        return lo / loN;
    }

    /// <summary>The shader's <c>macro_noise</c>: three independent fields of seven octaves (cells 40 km to 240 m), each about -1 to 1.</summary>
    private static void AirMacro(float px, float py, float pz, float footprint, float lodBias, out float ma, out float mb, out float mc)
    {
        float sa = 0.0f, sb = 0.0f, sc = 0.0f, norm = 0.0f, amp = 1.0f;
        for (var k = 0; k < 7; k++)
        {
            var cell = MacroCells[k];
            var vis = Clamp(1.0f - footprint * lodBias / cell, 0.0f, 1.0f);
            if (vis > 0.0f)
            {
                Rotate(Rot0, px, py, pz, out var ax, out var ay, out var az);
                sa += amp * vis * (VNoiseNp(ax, ay, az, cell, 101u + (uint)k * 31u) * 2.0f - 1.0f);
                Rotate(Rot1, px, py, pz, out var bx, out var by, out var bz);
                sb += amp * vis * (VNoiseNp(bx + 7919.0f, by + 104729.0f, bz + 1299709.0f, cell * 1.13f, 211u + (uint)k * 37u) * 2.0f - 1.0f);
                Rotate(Rot2, px, py, pz, out var cx, out var cy, out var cz);
                sc += amp * vis * (VNoiseNp(cx + 15485863.0f, cy + 32452843.0f, cz + 49979687.0f, cell * 0.81f, 307u + (uint)k * 41u) * 2.0f - 1.0f);
            }
            norm += amp;
            amp *= (float)TerrainShadingRules.MacroPersistence;
        }
        ma = sa / norm;
        mb = sb / norm;
        mc = sc / norm;
    }

    /// <summary>The colour and the tone of one place; false when the place has a snow share (the chunk keeps the full shader).</summary>
    private static bool AirGround(AirlessSurface s, float[] a, float footprint, float lodBias, bool biomeOn, out float outR, out float outG, out float outB, out float outTone)
    {
        outR = outG = outB = outTone = 0.0f;
        var u = a[0];
        var v = a[1];
        var elev = a[2];
        var cosSlope = a[3];
        AirBodyPosition(s, a, out var bx, out var by, out var bz);
        var nMid = AirCoarseNoise(bx, by, bz, footprint, lodBias);

        float fx = a[4], fy = a[5], fz = a[6], fw = a[7];
        var biomeK = 0.0f;
        float soilR = 1, soilG = 1, soilB = 1;
        float lkX = 1.0f, lkZ = 1.0f;
        var biome = default(BiomeSample);
        var biomeActive = biomeOn && Biome(s, a, nMid, out biome);
        if (biomeActive)
        {
            lkX = biome.LookX;
            lkZ = biome.LookZ;
            biomeK = biome.K;
            soilR = biome.SoilR;
            soilG = biome.SoilG;
            soilB = biome.SoilB;
            var tx = fx * (1.0f - biomeK) + biome.TargetR;
            var ty = fy * (1.0f - biomeK) + biome.TargetG;
            var tz = fz * (1.0f - biomeK) + biome.TargetB;
            var tw = fw * (1.0f - biomeK) + biome.TargetA;
            var keepRock = MathF.Max(ty, fy);
            var others = MathF.Max(tx + tz + tw, 0.0001f);
            var k = (1.0f - keepRock) / others;
            fx = tx * k;
            fy = keepRock;
            fz = tz * k;
            fw = tw * k;
        }
        if (fw > SnowShareThreshold)
            return false;

        // The family shares (the home block's, without the beach: a body whose map is the base has no shore sand).
        var rock = fy > 0.02f ? Clamp(fy + 0.6f * nMid, 0.0f, 1.0f) : 0.0f;
        var rest = MathF.Max(1.0f - fy, 0.0001f);
        var scale = (1.0f - rock) / rest;
        var wg = fx * scale;
        var ws = fz * scale;
        // Under the threshold a snow share is under 2 %: its cover (which follows the pixel's fine noise) is taken as none, and the share goes back to rock as the shader does for the uncovered part.
        rock = Clamp(rock + fw, 0.0f, 1.0f);
        var shareSum = wg + rock + ws;
        if (s.WeightFix && shareSum < 1.0f)
            rock += 1.0f - shareSum;

        AirMacro(bx, by, bz, footprint, lodBias, out var ma, out var mb, out var mc);
        var jitterScale = (float)s.Look.TintJitterMetres / (6.2831853f * s.Radius);
        s.Mip6.Sample(u, v, out var p6r, out var p6g, out var p6b);
        s.Mip5.Sample(u + ma * jitterScale, v + mb * 0.5f * jitterScale, out var p5r, out var p5g, out var p5b);
        var share = wg * 1.0f + rock * 0.8f + ws * 1.1f;
        var palR = Mix(p6r, p5r, 0.7f) * share * (1.0f + 0.10f * mb);
        var palG = Mix(p6g, p5g, 0.7f) * share * (1.0f + 0.02f * mb);
        var palB = Mix(p6b, p5b, 0.7f) * share * (1.0f - 0.10f * mb);
        if (biomeActive)
        {
            palR *= Mix(1.0f, soilR, biomeK);
            palG *= Mix(1.0f, soilG, biomeK);
            palB *= Mix(1.0f, soilB, biomeK);
        }

        // body_look, without the fine noise (the tone) and the craters.
        var look = s.Look;
        var highland = 1.0f + (float)look.Highland * (2.0f * SmoothStep(-(float)look.ElevationScaleMetres, (float)look.ElevationScaleMetres, elev) - 1.0f);
        var macroK = (float)look.Macro;
        outTone = 1.0f + macroK * (1.7f * ma + 0.7f * nMid);
        var steep = 1.0f - SmoothStep(SlopeCosFull, SlopeCosStart, cosSlope);
        var lum = MathF.Max(palR * 0.2126f + palG * 0.7152f + palB * 0.0722f, 0.002f);
        var rockyR = Mix(palR, lum, 0.45f) * 0.62f;
        var rockyG = Mix(palG, lum, 0.45f) * 0.62f;
        var rockyB = Mix(palB, lum, 0.45f) * 0.62f;
        var patch = Clamp(0.65f + 0.7f * mc + 0.5f * nMid, 0.0f, 1.0f);
        var slopeMix = Clamp(steep * (float)look.SlopeDarken * lkZ * 2.0f * patch, 0.0f, 1.0f);
        var dust = 1.0f + (1.0f - steep) * SmoothStep(0.0f, 0.5f, 0.5f - mc) * 0.08f;
        var k2 = highland * lkX * dust;
        outR = Mix(palR, rockyR, slopeMix) * k2;
        outG = Mix(palG, rockyG, slopeMix) * k2;
        outB = Mix(palB, rockyB, slopeMix) * k2;
        return true;
    }

    private static readonly float SlopeCosStart = MathF.Cos((float)(TerrainShadingRules.LookSlopeStartDegrees * Math.PI / 180.0));
    private static readonly float SlopeCosFull = MathF.Cos((float)(TerrainShadingRules.LookSlopeFullDegrees * Math.PI / 180.0));

    private static readonly uint[] CraterSeeds = { 5003u, 6007u, 7019u, 8039u };

    /// <summary>
    /// The four crater lattices as a sun-independent brightness change and the summed wall direction (east and north parts), all times the strength the shader applies
    /// (<c>look.Crater x biome crater tone x CraterStrengthScale x far fade</c>). <paramref name="texelFootprint"/> places the coarse noise of the biome lookup, <paramref name="pixelFootprint"/> the craters' visibility.
    /// </summary>
    private static void AirCraters(AirlessSurface s, float[] a, float texelFootprint, float pixelFootprint, float lodBias, bool biomeOn, out float fresh, out float east, out float north)
    {
        fresh = east = north = 0.0f;
        var farFade = 1.0f - SmoothStep((float)TerrainShadingRules.CraterFadeStartFootprint, (float)TerrainShadingRules.CraterFadeEndFootprint, pixelFootprint);
        if (s.Look.Crater <= 0.001 || farFade <= 0.0f)
            return;
        AirBodyPosition(s, a, out var bx, out var by, out var bz);
        var lkY = 1.0f;
        if (biomeOn && s.Biome is not null)
        {
            var nMid = AirCoarseNoise(bx, by, bz, texelFootprint, lodBias);
            Biome(s, a, nMid, out var biome);
            lkY = biome.LookY;
        }
        var position = new Vector3(bx, by, bz);
        var up = Vector3.Normalize(position);
        var freshSum = 0.0f;
        var wall = Vector3.Zero;
        CraterLayer(Turn(Rot1, position), Turn(Rot1, up), pixelFootprint, lodBias, CraterCells[0], CraterSeeds[0], CraterOccupancy[0], s.EdgeFade, ref freshSum, ref wall, Rot1);
        CraterLayer(Turn(Rot2, position) + new Vector3(911f, 313f, 577f), Turn(Rot2, up), pixelFootprint, lodBias, CraterCells[1], CraterSeeds[1], CraterOccupancy[1], s.EdgeFade, ref freshSum, ref wall, Rot2);
        CraterLayer(Turn(Rot0, position) + new Vector3(2711f, 1931f, 877f), Turn(Rot0, up), pixelFootprint, lodBias, CraterCells[2], CraterSeeds[2], CraterOccupancy[2], s.EdgeFade, ref freshSum, ref wall, Rot0);
        CraterLayer(Turn(Rot1, position) + new Vector3(4241f, 3331f, 5167f), Turn(Rot1, up), pixelFootprint, lodBias, CraterCells[3], CraterSeeds[3], CraterOccupancy[3], s.EdgeFade, ref freshSum, ref wall, Rot1);
        var factor = (float)s.Look.Crater * lkY * (float)TerrainShadingRules.CraterStrengthScale * farFade;
        // East and north at this place, as the shader makes them from the longitude and latitude.
        var lon = (a[0] - 0.5f) * 6.2831853f;
        var lat = (0.5f - a[1]) * 3.14159265f;
        var eastDir = new Vector3(MathF.Cos(lon), 0.0f, MathF.Sin(lon));
        var northDir = new Vector3(-MathF.Sin(lat) * MathF.Sin(lon), MathF.Cos(lat), MathF.Sin(lat) * MathF.Cos(lon));
        fresh = factor * freshSum;
        east = factor * Vector3.Dot(wall, eastDir);
        north = factor * Vector3.Dot(wall, northDir);
    }

    private static Vector3 Turn(float[] m, Vector3 v) => new(m[0] * v.X + m[3] * v.Y + m[6] * v.Z, m[1] * v.X + m[4] * v.Y + m[7] * v.Z, m[2] * v.X + m[5] * v.Y + m[8] * v.Z);

    private static Vector3 TurnBack(float[] m, Vector3 v) => new(m[0] * v.X + m[1] * v.Y + m[2] * v.Z, m[3] * v.X + m[4] * v.Y + m[5] * v.Z, m[6] * v.X + m[7] * v.Y + m[8] * v.Z);

    /// <summary>One lattice (the shader's <c>crater_layer</c>): adds its sun-independent part to <paramref name="fresh"/> and its wall direction (turned back to the body's frame) to <paramref name="wall"/>.</summary>
    private static void CraterLayer(Vector3 p, Vector3 up, float footprint, float lodBias, float cell, uint seed, float occupancy, bool edgeFade, ref float fresh, ref Vector3 wall, float[] rotation)
    {
        var q = p / cell;
        var ci = new Vector3(MathF.Floor(q.X), MathF.Floor(q.Y), MathF.Floor(q.Z));
        var f = q - ci;
        int bx = (int)ci.X, by = (int)ci.Y, bz = (int)ci.Z;
        if (HashNp(bx, by, bz, seed) > occupancy)
            return;
        var age = HashNp(bx, by, bz, seed + 5u);
        var size = HashNp(bx, by, bz, seed + 4u);
        var r = 0.06f + (0.25f - 0.06f) * (size * size * size);
        var widthPx = 2.0f * r * cell / MathF.Max(footprint * (lodBias / 1.5f), 0.0001f);
        var seen = SmoothStep((float)TerrainShadingRules.CraterVisibleStartPixels, (float)TerrainShadingRules.CraterVisibleFullPixels, widthPx);
        if (seen <= 0.0f)
            return;
        var c = new Vector3(HashNp(bx, by, bz, seed + 1u), HashNp(bx, by, bz, seed + 2u), HashNp(bx, by, bz, seed + 3u)) * 0.3f + new Vector3(0.35f);
        var wobble = VNoiseNp(p.X, p.Y, p.Z, cell * 0.12f, seed + 9u) * 2.0f - 1.0f;
        var away = f - c;
        var d = away.Length() / r * (1.0f + 0.16f * wobble);
        var smallShare = 1.0f - SmoothStep((float)TerrainShadingRules.CraterSmallRadiusMetres, (float)TerrainShadingRules.CraterLargeRadiusMetres, r * cell);
        var freshValue = ((float)TerrainShadingRules.FreshFloorBoost * (1.0f - SmoothStep(0.2f, 1.0f, d))
            + (float)TerrainShadingRules.FreshHaloBoost * SmoothStep(0.7f, 1.0f, d) * (1.0f - SmoothStep(1.0f, 2.2f, d))) * (1.0f - 0.5f * age);
        var inner = SmoothStep(0.25f, 0.95f, d) * (1.0f - SmoothStep(0.95f, 1.15f, d));
        var outer = SmoothStep(0.95f, 1.15f, d) * (1.0f - SmoothStep(1.15f, 1.9f, d));
        var common = seen * (1.0f - 0.5f * age * (1.0f - smallShare));
        if (edgeFade)
            common *= SmoothStep(0.0f, TerrainCraterLattice.EdgeFadeCells, MathF.Min(MathF.Min(MathF.Min(f.X, 1.0f - f.X), MathF.Min(f.Y, 1.0f - f.Y)), MathF.Min(f.Z, 1.0f - f.Z)));
        fresh += freshValue * smallShare * common;
        var flatAway = away - up * Vector3.Dot(away, up);
        var length = flatAway.Length();
        if (length < 1e-6f)
            return;
        // wall = WallShade x sun_strength x side x (-inner + 0.5 outer) and sun_strength x side = (flat_away / |flat_away|) . sun (flat_away is along the ground): linear in the sun.
        var k = (float)TerrainShadingRules.WallShade * (-inner + 0.5f * outer) * (1.0f - smallShare) * common;
        wall += TurnBack(rotation, flatAway / length) * k;
    }
}
