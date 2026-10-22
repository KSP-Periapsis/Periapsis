// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 501: the baked ground colour of a terrain chunk. No engine and no install: a flat grey colour map stands in for the home body's, the chunk attributes are made from <see cref="TerrainChunk"/> the
/// way the head makes them (equirectangular UV, elevation, family weights from the shared rules, the tiling position).
/// </summary>
public class TerrainGroundBake501Tests
{
    private const double Radius = 600_000.0;
    private const int Size = 64;

    private static TerrainGroundBake.Surface FlatSurface()
    {
        var grey = new byte[8 * 4 * 4];
        for (var i = 0; i < grey.Length; i += 4)
        {
            grey[i] = 90;
            grey[i + 1] = 100;
            grey[i + 2] = 80;
            grey[i + 3] = 255;
        }
        return new TerrainGroundBake.Surface(Radius, null, TerrainGroundBake.MapMip.FromRgba8(grey, 8, 4, 1), TerrainGroundBake.MapMip.FromRgba8(grey, 8, 4, 2));
    }

    private static double Mod(double value, double period) => value - Math.Floor(value / period) * period;

    /// <summary>The attributes of the chunk's grid vertices, as the head's mesh builder makes them, for the elevation sampler.</summary>
    private static TerrainGroundBake.ChunkAttributes Attributes(TerrainQuadtreeKey key, Func<double, double, double> elevation)
    {
        var data = TerrainChunk.Generate(key, Radius, elevation);
        var n = TerrainChunk.GridVertexCount;
        var u = new float[n];
        var v = new float[n];
        var e = new float[n];
        var c = new float[n];
        var fam = new float[n * 4];
        var tile = new float[n * 3];
        var centre = data.CentreWorld;
        for (var i = 0; i < n; i++)
        {
            u[i] = (float)data.Uvs[i].U;
            v[i] = (float)data.Uvs[i].V;
            e[i] = (float)data.ElevationsMetres[i];
            c[i] = 1.0f;
            var w = TerrainShadingRules.FamilyWeights(5, data.ElevationsMetres[i], 1.0);
            fam[i * 4] = (float)w.Grass;
            fam[i * 4 + 1] = (float)w.Rock;
            fam[i * 4 + 2] = (float)w.Sand;
            fam[i * 4 + 3] = (float)w.Snow;
            tile[i * 3] = (float)(Mod(centre.X, 4096.0) + data.PositionsLocal[i].X);
            tile[i * 3 + 1] = (float)(Mod(centre.Y, 4096.0) + data.PositionsLocal[i].Y);
            tile[i * 3 + 2] = (float)(Mod(centre.Z, 4096.0) + data.PositionsLocal[i].Z);
        }
        return new TerrainGroundBake.ChunkAttributes(u, v, e, c, fam, tile);
    }

    private static double Hill(double lat, double lon) => 300.0 + 40.0 * Math.Sin(lat * 900.0) * Math.Cos(lon * 700.0);

    [Fact]
    public void ABakeHoldsTheWholeMipChainAndIsDeterministic()
    {
        var surface = FlatSurface();
        var attributes = Attributes(new TerrainQuadtreeKey(4, 6, 20, 21), Hill);
        var first = TerrainGroundBake.BakeChunk(surface, attributes, Size, 1.5f, false);
        var second = TerrainGroundBake.BakeChunk(surface, attributes, Size, 1.5f, false);
        Assert.NotNull(first);
        Assert.Equal(TerrainGroundBake.ByteCount(Size), first!.Length);
        // 64 + 32 + ... + 1 texels, four bytes each.
        Assert.Equal((64 * 64 + 32 * 32 + 16 * 16 + 8 * 8 + 4 * 4 + 2 * 2 + 1) * 4, first.Length);
        Assert.Equal(first, second);
    }

    [Fact]
    public void NeighbouringChunksAgreeOnTheirSharedEdge()
    {
        // Texel (size - 1, y) of a chunk and texel (0, y) of the next chunk along the face's u axis are the same place: with the same sampler they hold the same colour and noise value, so a
        // chunk border has no step in it. (Not exactly equal: each is rounded to a byte, and the attributes a chunk interpolates between its own grid vertices are not the neighbour's.)
        var surface = FlatSurface();
        var left = TerrainGroundBake.BakeChunk(surface, Attributes(new TerrainQuadtreeKey(4, 6, 20, 21), Hill), Size, 1.5f, false)!;
        var right = TerrainGroundBake.BakeChunk(surface, Attributes(new TerrainQuadtreeKey(4, 6, 21, 21), Hill), Size, 1.5f, false)!;
        var worst = 0;
        for (var y = 0; y < Size; y++)
        {
            var a = (y * Size + (Size - 1)) * 4;
            var b = (y * Size) * 4;
            for (var c = 0; c < 4; c++)
                worst = Math.Max(worst, Math.Abs(left[a + c] - right[b + c]));
        }
        Assert.True(worst <= 3, $"the shared edge differs by {worst} of 255");
    }

    [Fact]
    public void TheBakedColourIsSensibleAndTheCoarseNoiseFillsTheAlpha()
    {
        var surface = FlatSurface();
        var bytes = TerrainGroundBake.BakeChunk(surface, Attributes(new TerrainQuadtreeKey(4, 6, 20, 21), Hill), Size, 1.5f, false)!;
        var alphaMin = 255;
        var alphaMax = 0;
        for (var p = 0; p < Size * Size; p++)
        {
            alphaMin = Math.Min(alphaMin, bytes[p * 4 + 3]);
            alphaMax = Math.Max(alphaMax, bytes[p * 4 + 3]);
            // Land at 300 m: grass and rock colours, never black and never past the half-scale range.
            Assert.InRange(bytes[p * 4 + 1], 1, 255);
        }
        Assert.True(alphaMax - alphaMin > 4, "the coarse noise value varies across the chunk");
    }

    [Fact]
    public void ASnowyChunkIsNotBaked()
    {
        // Above the snow line the family shares carry snow; the full shader's snow cover takes the fine noise in, which the baked colour leaves out, so such a chunk keeps the full shader.
        var surface = FlatSurface();
        var snowy = TerrainGroundBake.BakeChunk(surface, Attributes(new TerrainQuadtreeKey(4, 6, 20, 21), (lat, lon) => 3000.0), Size, 1.5f, false);
        Assert.Null(snowy);
        var bare = TerrainGroundBake.BakeChunk(surface, Attributes(new TerrainQuadtreeKey(4, 6, 20, 21), (lat, lon) => 500.0), Size, 1.5f, false);
        Assert.NotNull(bare);
    }

    [Fact]
    public void NoiseRepeatsEveryTilePeriodAndTheLatticeHashIsStable()
    {
        // The periodic noise wraps at 4096 m for every lattice size; the non-periodic one does not.
        foreach (var cells in new[] { 8, 64, 512 })
        {
            var a = TerrainGroundBake.VNoise(123.4f, 2501.7f, 3999.9f, cells, 99u);
            var b = TerrainGroundBake.VNoise(123.4f + 4096.0f, 2501.7f, 3999.9f - 4096.0f, cells, 99u);
            Assert.True(Math.Abs(a - b) < 1e-4f, $"{cells} cells: {a} against {b}");
        }
        var p = TerrainGroundBake.VNoiseNp(10.0f, 20.0f, 30.0f, 128.0f, 5u);
        Assert.InRange(p, 0.0f, 1.0f);
        Assert.NotEqual(p, TerrainGroundBake.VNoiseNp(10.0f + 4096.0f, 20.0f, 30.0f, 128.0f, 5u));
    }

    [Fact]
    public void AMapMipAveragesBlocksAndRepeats()
    {
        // 4 x 2, left half white, right half black: mip 1 is 2 x 1 (a white texel, a black one), mip 2 one grey texel.
        var bytes = new byte[4 * 2 * 4];
        for (var y = 0; y < 2; y++)
            for (var x = 0; x < 4; x++)
                for (var c = 0; c < 4; c++)
                    bytes[(y * 4 + x) * 4 + c] = x < 2 ? (byte)255 : (byte)(c == 3 ? 255 : 0);
        var one = TerrainGroundBake.MapMip.FromRgba8(bytes, 4, 2, 1);
        Assert.Equal(2, one.Width);
        Assert.Equal(1, one.Height);
        Assert.True(one.Rgb[0] > 0.99f && one.Rgb[3] < 0.01f);
        var two = TerrainGroundBake.MapMip.FromRgba8(bytes, 4, 2, 2);
        Assert.Equal(1, two.Width);
        Assert.InRange(two.Rgb[0], 0.15f, 0.30f); // sRGB 128 coded is about 0.21 linear.
    }
}
