// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>The four ground detail families a terrain surface can show (plan 316).</summary>
public enum DetailFamily
{
    Grass = 0,
    Rock = 1,
    Sand = 2,
    Snow = 3,
}

/// <summary>Per-vertex weights of the detail families; they sum to 1.</summary>
public readonly record struct DetailWeights(double Grass, double Rock, double Sand, double Snow)
{
    public double Sum => Grass + Rock + Sand + Snow;

    public double Of(DetailFamily family) => family switch
    {
        DetailFamily.Grass => Grass,
        DetailFamily.Rock => Rock,
        DetailFamily.Sand => Sand,
        _ => Snow,
    };
}

/// <summary>
/// How terrain is shaded close up (plan 316), for every head that draws the quadtree. The rule is a colour-matched one: the
/// terrain's hue and brightness come from the body's colour map (the one seen from orbit), and the close-range detail is
/// a <b>mean-preserving luminance modulation</b> of that colour by tiling detail textures taken from the install. Slope and
/// height decide only <i>which</i> detail texture is used (<see cref="FamilyWeights"/>), never the hue. The detail fades out
/// with distance (<see cref="DetailFade"/>), and so does the smoothing of the colour map's coarse texels
/// (<see cref="SmoothFade"/>), so far terrain is exactly the colour map.
/// </summary>
/// <remarks>
/// <para>A detail texture's value <c>d</c> is its luminance divided by its own mean luminance, so the average of <c>d</c> over a large patch is 1.
/// <see cref="Modulation"/> is <c>1 + strength * fade * (d - 1)</c>: linear in <c>d</c>, so its average over such a patch is exactly 1 and the shaded
/// colour's average equals the colour map's. Two scales (fine and coarse) multiply; their product averages 1 when the two patterns are
/// uncorrelated, which the differing tile sizes give.</para>
/// <para>All tile sizes are powers of two that divide <see cref="TilePeriodMetres"/>, so a mesh can carry its tiling coordinates modulo that
/// period and every chunk still lines up with its neighbours.</para>
/// <para>Numbers (thresholds, strengths, tile sizes, distances) are an original design chosen by eye against the colour map; none is read from another
/// program.</para>
/// </remarks>
public static class TerrainShadingRules
{
    /// <summary>Tiling coordinates are kept modulo this many metres per axis (a multiple of every tile size below).</summary>
    public const double TilePeriodMetres = 4096.0;

    /// <summary>Tile size in metres for each family, indexed by <see cref="DetailFamily"/>: the fine detail layer.</summary>
    public static readonly double[] FineTileMetres = { 16.0, 16.0, 16.0, 16.0 };

    /// <summary>The detail is the texture's luminance over its own average over a block this many texels wide (a high-pass: the pattern's structure finer than the block, none of its blotches larger), limited to <see cref="MaxDetailRatio"/>.</summary>
    public const int ReferenceBlockTexels = 32;

    /// <summary>The largest luminance-to-local-average ratio a detail value can take.</summary>
    public const double MaxDetailRatio = 4.0;

    /// <summary>The coarse layer repeats this many times less often than the fine one.</summary>
    public const double CoarseTileFactor = 16.0;

    /// <summary>Strength of the fine layer per family (0 = none, 1 = the texture's full contrast).</summary>
    public static readonly double[] FineStrength = { 0.65, 0.8, 0.6, 0.45 };

    /// <summary>Strength of the coarse layer per family.</summary>
    public static readonly double[] CoarseStrength = { 0.35, 0.45, 0.3, 0.25 };

    /// <summary>
    /// Plan 326: the procedural ground colour (family colours, multi-scale noise, the colour map as a low-frequency tint) is whole inside
    /// <c>ProceduralFadeNear</c> metres of the camera and gone beyond <c>ProceduralFadeFar</c>, where the colour map alone is drawn.
    /// </summary>
    public const double ProceduralFadeNear = 20_000.0, ProceduralFadeFar = 150_000.0;

    /// <summary>Ground colour per family (grass, rock, sand, snow), linear RGB, for the home body, whose colour map is one flat land colour.</summary>
    public static readonly double[][] FamilyColour =
    {
        new[] { 0.0654, 0.0870, 0.004 },
        new[] { 0.156, 0.133, 0.107 },
        new[] { 0.434, 0.352, 0.181 },
        new[] { 0.85, 0.88, 0.92 },
    };

    /// <summary>True for a body whose own colour map is the ground colour (every body but the home one).</summary>
    public static bool UsesMapAsBase(int bodyId) => bodyId != HomeBodyId;

    /// <summary>Fine detail is whole inside <c>FineFadeNear</c> metres of the camera and gone beyond <c>FineFadeFar</c>.</summary>
    public const double FineFadeNear = 60.0, FineFadeFar = 700.0;

    /// <summary>The coarse layer's fade distances.</summary>
    /// <remarks>Plan 351: 300 to 3,500 m (was 500 to 6,000): its texture tile is 256 m, which from a hub-height view is a pattern repeating every 70 pixels, so it goes sooner and is also broken up by a non-repeating noise in the shader.</remarks>
    public const double CoarseFadeNear = 300.0, CoarseFadeFar = 3_500.0;

    /// <summary>The colour map's smoothing (a cubic filter that hides its coarse texels) is whole inside the first and gone beyond the second distance.</summary>
    public const double SmoothFadeNear = 1_500.0, SmoothFadeFar = 8_000.0;

    /// <summary>Slope: the surface is rock from this angle from the vertical up (degrees), and fully rock by the steep angle.</summary>
    public const double RockStartDegrees = 22.0, RockFullDegrees = 38.0;

    /// <summary>Snow line on the home body (metres): none below the first, all above the second.</summary>
    public const double SnowStartMetres = 1_800.0, SnowFullMetres = 2_600.0;

    /// <summary>Beach on the home body: sand at and below the first elevation, grass from the second.</summary>
    public const double BeachFullMetres = 8.0, BeachEndMetres = 40.0;

    /// <summary>
    /// Plan 351: the shoreline sand band, independent of the biome (a biome that dresses the coast as grass, such as the space centre's, would otherwise draw grass down to the water). Sand
    /// is whole up to <see cref="ShoreSandFullMetres"/> above sea level and gone by <see cref="ShoreSandEndMetres"/>, the upper edge moved by up to <see cref="ShoreSandWobbleMetres"/> of
    /// noise so it is not a contour line, and only on ground flatter than <see cref="ShoreSandSteepDegrees"/> (whole under <see cref="ShoreSandFlatDegrees"/>): a cliff stays rock. [H] by eye.
    /// </summary>
    public const double ShoreSandFullMetres = 4.0, ShoreSandEndMetres = 8.0, ShoreSandWobbleMetres = 1.5, ShoreSandFlatDegrees = 10.0, ShoreSandSteepDegrees = 26.0;

    /// <summary>
    /// Plan 411: the band's width is not the same along the coast. A large-scale noise (cells of about 700 m and 200 m, <paramref name="widthNoise"/> about -1 to 1) scales both height limits: up to
    /// <see cref="ShoreSandWiderBy"/> more at the top of the noise, down to nothing (<see cref="ShoreSandNarrowerBy"/> of 1.0 takes all of it) at the bottom. The variation is
    /// <see cref="ShoreSandSteepVariation"/> as strong on a steep coast (slope over <see cref="ShoreSandSteepVaryDegrees"/>) and full on ground flatter than <see cref="ShoreSandFlatVaryDegrees"/>. [H] by eye.
    /// </summary>
    public const double ShoreSandWiderBy = 3.0, ShoreSandNarrowerBy = 1.0, ShoreSandSteepVariation = 0.25, ShoreSandFlatVaryDegrees = 6.0, ShoreSandSteepVaryDegrees = 25.0;

    /// <summary>The factor the sand's height limits are multiplied by at a width noise and slope (1 for the plain band). The GPU does the same arithmetic.</summary>
    public static double ShoreSandWidthFactor(double widthNoise, double cosSlope)
    {
        var n = Math.Clamp(widthNoise, -1.0, 1.0);
        var raw = n >= 0.0 ? 1.0 + ShoreSandWiderBy * n : 1.0 + ShoreSandNarrowerBy * n;
        var cosSteep = Math.Cos(ShoreSandSteepVaryDegrees * Math.PI / 180.0);
        var cosFlat = Math.Cos(ShoreSandFlatVaryDegrees * Math.PI / 180.0);
        var amp = ShoreSandSteepVariation + (1.0 - ShoreSandSteepVariation) * SmoothStep(cosSteep, cosFlat, cosSlope);
        return Math.Max(0.02, 1.0 + (raw - 1.0) * amp);
    }

    /// <summary>The shoreline sand's colour, linear RGB (the same as the "Shores" biome's soil).</summary>
    public static readonly double[] ShoreSandColour = { 0.420, 0.360, 0.240 };

    /// <summary>
    /// Plan 351: the share of shoreline sand (0 to 1) at an elevation over sea level and a surface slope (cosine of the angle from the vertical), with <paramref name="wobble"/> (about -1 to 1)
    /// moving the upper edge. The GPU does the same arithmetic.
    /// </summary>
    public static double ShoreSand(double elevationMetres, double cosSlope, double wobble, double widthNoise = 0.0)
    {
        var k = ShoreSandWidthFactor(widthNoise, cosSlope);
        var shift = ShoreSandWobbleMetres * wobble * Math.Min(k, 1.0);
        var height = 1.0 - SmoothStep(ShoreSandFullMetres * k + shift, ShoreSandEndMetres * k + shift, elevationMetres);
        var cosFlat = Math.Cos(ShoreSandFlatDegrees * Math.PI / 180.0);
        var cosSteep = Math.Cos(ShoreSandSteepDegrees * Math.PI / 180.0);
        var flat = SmoothStep(cosSteep, cosFlat, cosSlope);
        return height * flat;
    }

    /// <summary>Layer strengths stay under this so <see cref="Modulation"/> never goes negative.</summary>
    public const double MaxStrength = 0.85;

    private const int HomeBodyId = 5;

    /// <summary>The family a body shows on flat ground: grass on the home body, sand on the desert-like bodies, bare rock elsewhere.</summary>
    public static DetailFamily BaseFamily(int bodyId) => bodyId switch
    {
        HomeBodyId => DetailFamily.Grass,
        3 or 8 or 12 => DetailFamily.Sand,
        _ => DetailFamily.Rock,
    };

    /// <summary>
    /// Plan 339: how a body that is not the home one is dressed on top of the palette taken from its own colour map. Every value is a strength in 0..1 (or metres).
    /// </summary>
    /// <param name="Macro">Brightness variation from the non-repeating large-scale noise (about 30 km down to 500 m features).</param>
    /// <param name="Highland">Brightness gained from the top to the bottom of the elevation range: high ground lighter, low ground darker.</param>
    /// <param name="SlopeDarken">How much a slope is darkened and turned rocky (grey, less saturated).</param>
    /// <param name="Crater">Strength of the crater-like rings (bright rim, dark floor); 0 for a body with weather.</param>
    /// <param name="ElevationScaleMetres">Half of the elevation range over which <paramref name="Highland"/> acts.</param>
    /// <param name="TintJitterMetres">How far the colour-map lookup is moved by the macro noise, so the palette's own colours recur in new places.</param>
    public readonly record struct BodyLookParams(double Macro, double Highland, double SlopeDarken, double Crater, double ElevationScaleMetres, double TintJitterMetres);

    /// <summary>Plan 339: the look parameters of a body (the home body is not dressed this way: it has its own ground families).</summary>
    public static BodyLookParams BodyLook(int bodyId) => bodyId switch
    {
        6 => new(0.55, 0.14, 0.40, 1.00, 4_000.0, 9_000.0),      // the large airless moon: maria and highlands, many craters
        2 => new(0.50, 0.10, 0.45, 0.85, 6_000.0, 9_000.0),
        4 or 7 or 9 or 10 or 15 or 16 => new(0.48, 0.10, 0.40, 0.70, 3_000.0, 6_000.0),
        13 or 14 => new(0.45, 0.10, 0.38, 0.50, 5_000.0, 12_000.0),
        17 => new(0.38, 0.08, 0.35, 0.35, 3_000.0, 12_000.0),    // ice: bright, few craters
        8 => new(0.50, 0.10, 0.45, 0.12, 4_000.0, 12_000.0),     // desert: wind, thin air
        3 or 12 => new(0.45, 0.08, 0.35, 0.0, 3_000.0, 10_000.0),
        _ => new(0.42, 0.08, 0.35, 0.30, 3_000.0, 8_000.0),
    };

    /// <summary>Plan 339: a slope is "steep" for the look from the first angle (degrees from the vertical) and fully so by the second.</summary>
    public const double LookSlopeStartDegrees = 4.0, LookSlopeFullDegrees = 24.0;

    /// <summary>Plan 339: the slope mask of the body look, 0 on flat ground and 1 on steep ground.</summary>
    public static double LookSlopeMask(double cosSlope)
    {
        var start = Math.Cos(LookSlopeStartDegrees * Math.PI / 180.0);
        var full = Math.Cos(LookSlopeFullDegrees * Math.PI / 180.0);
        return 1.0 - SmoothStep(full, start, cosSlope);
    }

    /// <summary>Plan 339: the highland term of the body look, a brightness factor from <c>1 - highland</c> at <c>-scale</c> metres to <c>1 + highland</c> at <c>+scale</c>.</summary>
    public static double HighlandFactor(double elevationMetres, double scaleMetres, double highland) =>
        1.0 + highland * (2.0 * SmoothStep(-scaleMetres, scaleMetres, elevationMetres) - 1.0);

    /// <summary>Plan 339: the macro noise lattice cell sizes in metres, coarsest first (7 octaves, none repeating over the body); and the amplitude falloff per octave.</summary>
    public static readonly double[] MacroCellMetres = { 40_000.0, 16_000.0, 7_000.0, 3_000.0, 1_300.0, 560.0, 240.0 };

    /// <summary>Plan 339: amplitude of each macro octave relative to the one before.</summary>
    public const double MacroPersistence = 0.78;

    /// <summary>Plan 339: crater lattice cell sizes in metres (a crater is at most a quarter cell across its radius), and the share of cells that hold one.</summary>
    public static readonly double[] CraterCellMetres = { 6_000.0, 1_500.0, 400.0, 100.0 };

    /// <summary>Plan 349: the share of cells of each crater lattice (same order as <see cref="CraterCellMetres"/>) that hold a crater: very few large ones, more small ones (plan 339 had 0.55 on every lattice, which spotted the whole body).</summary>
    public static readonly double[] CraterCellOccupancy = { 0.03, 0.07, 0.12, 0.18 };

    /// <summary>Plan 349: crater strength is scaled by this (gentle rim and floor tone change; plan 339's rings read as bright spots).</summary>
    public const double CraterStrengthScale = 0.6;

    /// <summary>Plan 349: the shader craters fade out between these two pixel footprints (metres per pixel): full strength close up, gone from map view and orbit where the body's own colour map shows its real craters.</summary>
    public const double CraterFadeStartFootprint = 3.0, CraterFadeEndFootprint = 30.0;

    // ---- Plan 381: craters read by size, not as dark dots ------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Plan 381: the colour map of an airless body has its craters painted in (a dark floor inside a light rim, hard edged): at full contrast they read as measles from orbit. Its detail finer than
    /// <see cref="MapBlurPixels"/> screen pixels is removed (the map is read at the mip level whose texel is that many pixels wide: a crater only a few pixels across disappears, and depth scales with diameter, so the
    /// small ones go first), and the band between that and <see cref="MapEdgeOctaves"/> octaves sharper is kept at a share of its contrast (<see cref="MapCraterContrast"/>), which also widens the edges.
    /// </summary>
    public const double MapBlurPixels = 9.0, MapEdgeOctaves = 1.3;

    /// <summary>Plan 381: the share of the colour map's own crater contrast that is kept, for a body whose <see cref="BodyLookParams.Crater"/> is <paramref name="craterStrength"/>: 1 (all of it) for none, 0.25 for the full strength.</summary>
    public static double MapCraterContrast(double craterStrength) => 1.0 - 0.75 * Math.Clamp(craterStrength, 0.0, 1.0);

    /// <summary>Plan 381: how strongly the colour map's soft relief tilts the lit surface (the shape of a crater seen from the sun: one inner wall lit, the other in shade); 0 for a body without craters.</summary>
    public static double MapCraterBump(double craterStrength) => 1.1 * Math.Clamp(craterStrength, 0.0, 1.0);

    /// <summary>The mip level the colour map is read at for the blur: a texel <see cref="MapBlurPixels"/> pixels wide, from the texels the pixel covers (at least level 3).</summary>
    public static double MapBlurLod(double texelsPerPixel) => Math.Max(3.0, Math.Log(Math.Max(texelsPerPixel, 1.0), 2.0) + Math.Log(MapBlurPixels, 2.0));

    /// <summary>The share of a crater's effect that is seen when it is <paramref name="widthPixels"/> wide on screen: nothing under <see cref="CraterVisibleStartPixels"/>, all from <see cref="CraterVisibleFullPixels"/>.</summary>
    public static double CraterVisibility(double widthPixels) => SmoothStep(CraterVisibleStartPixels, CraterVisibleFullPixels, widthPixels);

    /// <summary>Plan 381: the on-screen crater width (pixels) where a lattice crater starts to show and where it is whole.</summary>
    public const double CraterVisibleStartPixels = 4.0, CraterVisibleFullPixels = 18.0;

    /// <summary>Plan 381: a lattice crater whose radius is under the first radius (metres) is small and fresh (a brighter floor and halo); over the second it is large (sun-shaded walls only); between, a mix.</summary>
    public const double CraterSmallRadiusMetres = 70.0, CraterLargeRadiusMetres = 260.0;

    /// <summary>Plan 381: a small crater's floor and halo are this much brighter than the ground (fractions of the colour; young ones, by the crater's age, the most).</summary>
    public const double FreshFloorBoost = 0.30, FreshHaloBoost = 0.15;

    /// <summary>Plan 381: the brightness change of a large crater's walls at a low sun (the lit wall brighter, the one facing the sun darker); it falls to 0 with the sun overhead.</summary>
    public const double WallShade = 0.45;

    /// <summary>Plan 381: the share (0..1) of a lattice crater of radius <paramref name="radiusMetres"/> that is the small, fresh kind.</summary>
    public static double SmallShare(double radiusMetres) => 1.0 - SmoothStep(CraterSmallRadiusMetres, CraterLargeRadiusMetres, radiusMetres);

    /// <summary>Plan 381: the wall shading of a large crater: the sun's strength along the ground (1 at the horizon, 0 overhead) from the sun's elevation (sine).</summary>
    public static double WallSunStrength(double sinSunElevation) => Math.Sqrt(Math.Max(0.0, 1.0 - sinSunElevation * sinSunElevation));

    /// <summary>Hermite smooth step.</summary>
    public static double SmoothStep(double edge0, double edge1, double x)
    {
        var width = edge1 - edge0;
        var t = Math.Abs(width) < 1e-12 ? (x < edge0 ? 0.0 : 1.0) : Math.Clamp((x - edge0) / width, 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// Which detail texture shows at a surface point: <paramref name="cosSlope"/> is the cosine of the angle between the surface normal and the
    /// local vertical, <paramref name="elevationMetres"/> the height above the body's sea level. Rock on steep ground, snow above the snow line
    /// (home body only), sand on the beach (home body) or everywhere flat on a desert body, the base family elsewhere. The weights sum to 1.
    /// </summary>
    public static DetailWeights FamilyWeights(int bodyId, double elevationMetres, double cosSlope)
    {
        var cosStart = Math.Cos(RockStartDegrees * Math.PI / 180.0);
        var cosFull = Math.Cos(RockFullDegrees * Math.PI / 180.0);
        var rock = 1.0 - SmoothStep(cosFull, cosStart, cosSlope);
        var snow = bodyId == HomeBodyId ? SmoothStep(SnowStartMetres, SnowFullMetres, elevationMetres) * (1.0 - 0.6 * rock) : 0.0;
        var rest = Math.Max(0.0, 1.0 - rock - snow);
        double grass = 0.0, sand = 0.0;
        switch (BaseFamily(bodyId))
        {
            case DetailFamily.Grass:
                var beach = 1.0 - SmoothStep(BeachFullMetres, BeachEndMetres, elevationMetres);
                sand = rest * beach;
                grass = rest - sand;
                break;
            case DetailFamily.Sand:
                sand = rest;
                break;
            default:
                rock += rest;
                break;
        }
        var sum = grass + rock + sand + snow;
        return sum <= 1e-12 ? new DetailWeights(0, 1, 0, 0) : new DetailWeights(grass / sum, rock / sum, sand / sum, snow / sum);
    }

    /// <summary>Fraction of a layer's strength left at a camera distance: 1 inside <paramref name="near"/>, 0 beyond <paramref name="far"/>, smooth between.</summary>
    public static double DetailFade(double distanceMetres, double near, double far) => 1.0 - SmoothStep(near, far, distanceMetres);

    /// <summary>The fade of the fine layer.</summary>
    public static double FineFade(double distanceMetres) => DetailFade(distanceMetres, FineFadeNear, FineFadeFar);

    /// <summary>The fade of the coarse layer.</summary>
    public static double CoarseFade(double distanceMetres) => DetailFade(distanceMetres, CoarseFadeNear, CoarseFadeFar);

    /// <summary>The fraction of the colour map's smoothing left at a camera distance.</summary>
    public static double SmoothFade(double distanceMetres) => DetailFade(distanceMetres, SmoothFadeNear, SmoothFadeFar);

    /// <summary>
    /// The brightness factor of one detail layer for a normalised detail value (luminance over the texture's mean luminance): linear in the value,
    /// so it averages 1 wherever the value averages 1. <paramref name="fade"/> is the layer's distance fade.
    /// </summary>
    public static double Modulation(double normalisedDetail, double strength, double fade) => 1.0 + strength * fade * (normalisedDetail - 1.0);

    /// <summary>The install texture names for a family on a body, in priority order (data literals the install's catalogue is searched for).</summary>
    public static IReadOnlyList<string> TextureNames(int bodyId, DetailFamily family) => family switch
    {
        DetailFamily.Grass => GrassNames,
        DetailFamily.Sand => SandNames,
        DetailFamily.Snow => SnowNames,
        _ => AirlessBodies.Contains(bodyId) ? AirlessRockNames : RockNames,
    };

    private static readonly string[] GrassNames = { "terrain_grass00_new", "terrain_grass00" };
    private static readonly string[] SandNames = { "terrain_sand00", "SandyGround" };
    private static readonly string[] SnowNames = { "diffuse_005_snow", "SnowSheet" };
    private static readonly string[] RockNames = { "terrain_rock00", "rock00" };
    private static readonly string[] AirlessRockNames = { "RockyGround", "terrain_rock00" };
    private static readonly HashSet<int> AirlessBodies = new() { 2, 4, 6, 7, 9, 10, 15, 16 };

    /// <summary>
    /// Smooth per-vertex surface normals for a chunk, in the chunk's own (mesh) space and pointing out of the body. The grid
    /// (<see cref="TerrainChunk.VertsPerSide"/> squared, row-major) uses central differences inside and one-sided differences on the edge, which is
    /// the same surface slope an adjacent chunk gets, so chunks match at their seams to within the difference's order. Skirt vertices (after the
    /// grid) get the radial direction. <paramref name="centreWorld"/> orients the result outward.
    /// </summary>
    public static Vec3d[] VertexNormals(Vec3d[] positionsLocal, Vec3d centreWorld, Vec3d[]? edgeNeighboursLocal = null, int coarserEdges = 0)
    {
        const int n = TerrainChunk.VertsPerSide;
        var normals = new Vec3d[positionsLocal.Length];
        // The grid point (i, j), also one or two steps outside an edge (the ring, see TerrainChunk.SampleEdgeRing: level 1 first, then level 2, each south, east, north, west).
        Vec3d Pos(int i, int j)
        {
            if (j >= 0 && j < n && i >= 0 && i < n)
                return positionsLocal[j * n + i];
            if (j < 0) return edgeNeighboursLocal![(-j - 1) * 4 * n + 0 * n + i];
            if (i >= n) return edgeNeighboursLocal![(i - n) * 4 * n + 1 * n + j];
            if (j >= n) return edgeNeighboursLocal![(j - n) * 4 * n + 2 * n + i];
            return edgeNeighboursLocal![(-i - 1) * 4 * n + 3 * n + j];
        }
        Vec3d NormalAt(int c, int r, int step)
        {
            var du = edgeNeighboursLocal is null
                ? Sub(positionsLocal[r * n + Math.Min(n - 1, c + 1)], positionsLocal[r * n + Math.Max(0, c - 1)])
                : Sub(Pos(c + step, r), Pos(c - step, r));
            var dv = edgeNeighboursLocal is null
                ? Sub(positionsLocal[Math.Min(n - 1, r + 1) * n + c], positionsLocal[Math.Max(0, r - 1) * n + c])
                : Sub(Pos(c, r + step), Pos(c, r - step));
            var normal = Normalise(Cross(du, dv));
            var world = Add(centreWorld, positionsLocal[r * n + c]);
            return Dot(normal, world) < 0.0 ? new Vec3d(-normal.X, -normal.Y, -normal.Z) : normal;
        }
        // Edge vertices (see TerrainChunk.SampleEdgeRing): with the ground one step outside the edges a central difference there is what the chunk across the edge gets too (a one-sided
        // difference was a step of the whole slope change between the two chunks' first intervals). Across an edge whose neighbour is one level coarser (bit 0 south, 1 east, 2 north, 3 west of
        // coarserEdges; the tree is 2:1 balanced) the neighbour's step is twice ours, and its vertices are our even ones: those take a difference over two steps, from the very same four points the
        // neighbour's one-step difference reads, so the two agree; the odd ones between them take the mean of the two even ones beside them.
        for (var r = 0; r < n; r++)
            for (var c = 0; c < n; c++)
                normals[r * n + c] = NormalAt(c, r, 1);
        if (coarserEdges != 0 && edgeNeighboursLocal is not null && edgeNeighboursLocal.Length >= 8 * n)
        {
            for (var edge = 0; edge < 4; edge++)
            {
                if ((coarserEdges & (1 << edge)) == 0)
                    continue;
                int Index(int k) => edge switch { 0 => k, 1 => k * n + n - 1, 2 => (n - 1) * n + k, _ => k * n };
                for (var k = 0; k < n; k += 2)
                {
                    var c = edge == 1 ? n - 1 : edge == 3 ? 0 : k;
                    var r = edge == 0 ? 0 : edge == 2 ? n - 1 : k;
                    normals[Index(k)] = NormalAt(c, r, 2);
                }
                for (var k = 1; k < n; k += 2)
                {
                    var a = normals[Index(k - 1)];
                    var b = normals[Index(k + 1)];
                    normals[Index(k)] = Normalise(new Vec3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z));
                }
            }
        }
        for (var i = n * n; i < positionsLocal.Length; i++)
            normals[i] = Normalise(Add(centreWorld, positionsLocal[i]));
        return normals;
    }

    private static Vec3d Sub(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static Vec3d Add(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static double Dot(Vec3d a, Vec3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static Vec3d Cross(Vec3d a, Vec3d b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static Vec3d Normalise(Vec3d v)
    {
        var length = Math.Sqrt(Dot(v, v));
        return length < 1e-12 ? new Vec3d(0, 1, 0) : new Vec3d(v.X / length, v.Y / length, v.Z / length);
    }
}
