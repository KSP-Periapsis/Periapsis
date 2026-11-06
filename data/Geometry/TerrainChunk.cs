// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Generates mesh data for one terrain chunk in the quadtree (plan 058).
/// Each chunk is a 32×32 quad grid on one cube face, projected onto the sphere and displaced
/// by an elevation sampler. Positions are relative to the chunk centre for float32 precision.
/// Includes a skirt (one extra row of quads per edge, dropped radially inward) to hide cracks
/// between LOD levels.
/// <para>
/// Generation is split in two: <see cref="SampleGrid"/> (the expensive part, one sampler call per
/// grid vertex, and the only part <see cref="TerrainChunkCache"/> stores) and
/// <see cref="Build"/> (cheap arithmetic from those elevations).
/// </para>
/// </summary>
public static class TerrainChunk
{
    public const int QuadsPerSide = 32;
    public const int VertsPerSide = QuadsPerSide + 1;
    public const int GridVertexCount = VertsPerSide * VertsPerSide;
    private const int SkirtVertexCount = 4 * VertsPerSide;

    /// <summary>Chunk mesh output. Positions are relative to <see cref="CentreWorld"/>.</summary>
    public readonly struct MeshData
    {
        public Vec3d[] PositionsLocal { get; }
        public Vec3d CentreWorld { get; }
        public (double U, double V)[] Uvs { get; }
        /// <summary>Shared per cube face (see <see cref="SharedTriangles"/>): do not modify.</summary>
        public int[] Triangles { get; }
        public double[] ElevationsMetres { get; }
        public double MinElevationMetres { get; }
        public double MaxElevationMetres { get; }
        /// <summary>
        /// The ground one grid step outside each edge (south, east, north, west, <see cref="VertsPerSide"/> each, see <see cref="SampleEdgeRing"/>), in the same local frame as
        /// <see cref="PositionsLocal"/>, or null when it was not sampled. It lets an edge vertex's normal be a central difference, so two chunks that share an edge agree on it.
        /// </summary>
        public Vec3d[]? EdgeNeighboursLocal { get; }

        public MeshData(
            Vec3d[] positionsLocal, Vec3d centreWorld,
            (double U, double V)[] uvs, int[] triangles, double[] elevationsMetres,
            double minElevationMetres, double maxElevationMetres, Vec3d[]? edgeNeighboursLocal = null)
        {
            EdgeNeighboursLocal = edgeNeighboursLocal;
            PositionsLocal = positionsLocal;
            CentreWorld = centreWorld;
            Uvs = uvs;
            Triangles = triangles;
            ElevationsMetres = elevationsMetres;
            MinElevationMetres = minElevationMetres;
            MaxElevationMetres = maxElevationMetres;
        }
    }

    /// <summary>
    /// Generate the mesh for one chunk. Positions are relative to the chunk centre (on the
    /// sphere surface, no elevation) for float32 precision at fine LOD levels.
    /// </summary>
    /// <param name="key">Quadtree node key.</param>
    /// <param name="bodyRadiusMetres">Body radius for the dimensionless displacement ratio.</param>
    /// <param name="elevationMetresSampler">(lat, lon) → elevation in metres, or null for a sphere.</param>
    /// <param name="displacementScale">Exaggeration multiplier.</param>
    /// <param name="skirtDepthMetres">How far the skirt drops radially inward from the edge.</param>
    /// <param name="includeSkirt">False for water (see <see cref="GenerateWater"/>).</param>
    public static MeshData Generate(
        TerrainQuadtreeKey key,
        double bodyRadiusMetres,
        Func<double, double, double>? elevationMetresSampler = null,
        double displacementScale = 1.0,
        double skirtDepthMetres = 100.0,
        bool includeSkirt = true)
    {
        if (bodyRadiusMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadiusMetres), "must be positive");
        return Build(key, bodyRadiusMetres, SampleGrid(key, elevationMetresSampler),
            displacementScale, skirtDepthMetres, includeSkirt);
    }

    /// <summary>
    /// Sea-level water for one chunk (plan 058 Block 3): the same grid and triangulation as
    /// <see cref="Generate"/> at elevation 0, so the coastline follows the terrain's own
    /// triangles. No skirt: water is drawn transparent without depth writes, where a skirt
    /// would show as a see-through wall, and the sphere-only edge mismatch between levels is
    /// the chord sag difference (under 0.2 m at level 5 on the home body).
    /// </summary>
    /// <remarks>
    /// Plan 1499: sea is a sphere, so a chunk whose quads are short enough needs no 32 x 32 grid. <see cref="WaterStep"/> takes every second or fourth vertex of the grid where the chord sag
    /// of the coarser quad stays under <paramref name="maxSagMetres"/> (0.25 m by default; 0 keeps the full grid). The kept vertices are exactly the full grid's, so the corners and the
    /// coastline stay where they were; only the chunk's middle sags under the sphere by at most that much.
    /// </remarks>
    public static MeshData GenerateWater(TerrainQuadtreeKey key, double bodyRadiusMetres, double maxSagMetres = DefaultWaterSagMetres)
    {
        var step = WaterStep(key.Level, bodyRadiusMetres, maxSagMetres);
        if (step == 1)
            return Generate(key, bodyRadiusMetres, elevationMetresSampler: null, includeSkirt: false);
        if (bodyRadiusMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadiusMetres), "must be positive");

        GridOrigin(key, out double uStart, out double vStart, out double fullStep);
        double edgeLen = TerrainQuadtree.NodeEdgeLength(key);
        var centreDir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + edgeLen * 0.5, vStart + edgeLen * 0.5);
        var centreWorld = centreDir * bodyRadiusMetres;
        int quads = QuadsPerSide / step;
        int side = quads + 1;
        var positions = new Vec3d[side * side];
        var uvs = new (double, double)[side * side];
        for (int j = 0; j < side; j++)
        {
            for (int i = 0; i < side; i++)
            {
                var dir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + i * step * fullStep, vStart + j * step * fullStep);
                positions[j * side + i] = dir * bodyRadiusMetres - centreWorld;
                var (lat, lon) = LatLon(dir);
                uvs[j * side + i] = EquirectUv(lat, lon);
            }
        }
        return new MeshData(positions, centreWorld, uvs, WaterTriangles(key.Face, quads), new double[side * side], 0.0, 0.0);
    }

    /// <summary>Plan 1499: the largest sag, in metres, a water quad may have under the sea sphere (the chord of a quad of the coarser grid against the sphere; 0.25 m is under the terrain's own 0.3 m at 32 quads on level 5).</summary>
    public const double DefaultWaterSagMetres = 0.25;

    /// <summary>
    /// Plan 1499: how many grid steps one water quad spans at <paramref name="level"/>: 4 (8 x 8 quads), 2 (16 x 16) or 1 (the full 32 x 32), the largest whose chord
    /// sag is at most <paramref name="maxSagMetres"/>. The worst sag of a quad is at the middle of its diagonal (the triangles' shared edge): <c>c²/8R</c> for the diagonal chord
    /// <c>c</c> = the quad's edge times the square root of 2, the edge being the nominal arc 2R/2^level/32 times the step (the cube projection only ever shortens it).
    /// A limit of 0 or less gives 1.
    /// </summary>
    public static int WaterStep(int level, double bodyRadiusMetres, double maxSagMetres)
    {
        if (maxSagMetres <= 0 || bodyRadiusMetres <= 0)
            return 1;
        double arc = 2.0 / (1L << level) * bodyRadiusMetres / QuadsPerSide;
        foreach (var step in new[] { 4, 2 })
        {
            var chord = arc * step * Math.Sqrt(2.0);
            if (chord * chord / (8.0 * bodyRadiusMetres) <= maxSagMetres)
                return step;
        }
        return 1;
    }

    private static readonly int[]?[,] WaterTriangleCache = new int[]?[6, 3];

    /// <summary>The index buffer of a coarser water grid (<paramref name="quads"/> 16 or 8 per side), shared per face and wound like the terrain's.</summary>
    private static int[] WaterTriangles(int face, int quads)
    {
        int slot = quads == 16 ? 0 : quads == 8 ? 1 : 2;
        if (WaterTriangleCache[face, slot] is { } cached)
            return cached;
        int side = quads + 1;
        var reference = new Vec3d[side * side];
        var key = new TerrainQuadtreeKey(face, 0, 0, 0);
        GridOrigin(key, out double uStart, out double vStart, out double fullStep);
        var centre = TerrainQuadtree.CubeToSphereDir(face, 0, 0);
        double step = fullStep * (QuadsPerSide / quads);
        for (int j = 0; j < side; j++)
            for (int i = 0; i < side; i++)
                reference[j * side + i] = TerrainQuadtree.CubeToSphereDir(face, uStart + i * step, vStart + j * step) - centre;
        var triangles = new int[quads * quads * 6];
        int at = 0;
        for (int j = 0; j < quads; j++)
        {
            for (int i = 0; i < quads; i++)
            {
                int i00 = j * side + i, i10 = j * side + i + 1, i01 = (j + 1) * side + i, i11 = (j + 1) * side + i + 1;
                EmitTriangle(reference, centre, triangles, ref at, i00, i10, i01);
                EmitTriangle(reference, centre, triangles, ref at, i10, i11, i01);
            }
        }
        WaterTriangleCache[face, slot] = triangles;
        return triangles;
    }

    /// <summary>
    /// Elevation in metres at each of the <see cref="GridVertexCount"/> grid vertices, row-major
    /// (j = v index, i = u index). All zeros when <paramref name="elevationMetresSampler"/> is null.
    /// </summary>
    public static double[] SampleGrid(TerrainQuadtreeKey key, Func<double, double, double>? elevationMetresSampler)
    {
        var grid = new double[GridVertexCount];
        if (elevationMetresSampler == null)
            return grid;

        GridOrigin(key, out double uStart, out double vStart, out double step);
        for (int j = 0; j < VertsPerSide; j++)
        {
            for (int i = 0; i < VertsPerSide; i++)
            {
                var dir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + i * step, vStart + j * step);
                var (lat, lon) = LatLon(dir);
                grid[j * VertsPerSide + i] = elevationMetresSampler(lat, lon);
            }
        }
        return grid;
    }

    /// <summary>
    /// Elevation in metres one grid step outside each edge, <see cref="VertsPerSide"/> values per side in the order south (row -1), east (column <see cref="QuadsPerSide"/> + 1),
    /// north (row <see cref="QuadsPerSide"/> + 1), west (column -1), each by the index along the edge. Not stored by <see cref="TerrainChunkCache"/> (136 samples, against 1,089 for the grid).
    /// </summary>
    public static double[] SampleEdgeRing(TerrainQuadtreeKey key, Func<double, double, double> elevationMetresSampler)
    {
        var ring = new double[RingLevels * 4 * VertsPerSide];
        GridOrigin(key, out double uStart, out double vStart, out double step);
        for (int level = 0; level < RingLevels; level++)
        {
            for (int side = 0; side < 4; side++)
            {
                for (int k = 0; k < VertsPerSide; k++)
                {
                    RingCell(side, k, level, out int i, out int j);
                    var dir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + i * step, vStart + j * step);
                    var (lat, lon) = LatLon(dir);
                    ring[(level * 4 + side) * VertsPerSide + k] = elevationMetresSampler(lat, lon);
                }
            }
        }
        return ring;
    }

    /// <summary>How many steps outside each edge <see cref="SampleEdgeRing"/> samples: one for a central difference across the edge, two for the difference over twice the step a coarser neighbour uses.</summary>
    public const int RingLevels = 2;

    /// <summary>The grid cell (column i, row j; <paramref name="level"/> + 1 steps outside the grid on the side's axis) of ring entry <paramref name="k"/> of an edge.</summary>
    private static void RingCell(int side, int k, int level, out int i, out int j)
    {
        switch (side)
        {
            case 0: i = k; j = -1 - level; break;
            case 1: i = VertsPerSide + level; j = k; break;
            case 2: i = k; j = VertsPerSide + level; break;
            default: i = -1 - level; j = k; break;
        }
    }

    /// <summary>Build a chunk mesh from elevations produced by <see cref="SampleGrid"/> (or loaded
    /// from <see cref="TerrainChunkCache"/>). <paramref name="edgeRingElevationsMetres"/> (<see cref="SampleEdgeRing"/>) is optional: with it the mesh carries <see cref="MeshData.EdgeNeighboursLocal"/>.</summary>
    public static MeshData Build(
        TerrainQuadtreeKey key,
        double bodyRadiusMetres,
        double[] gridElevationsMetres,
        double displacementScale = 1.0,
        double skirtDepthMetres = 100.0,
        bool includeSkirt = true,
        double[]? edgeRingElevationsMetres = null)
    {
        if (bodyRadiusMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadiusMetres), "must be positive");
        if (gridElevationsMetres == null || gridElevationsMetres.Length != GridVertexCount)
            throw new ArgumentException($"must hold {GridVertexCount} elevations", nameof(gridElevationsMetres));

        GridOrigin(key, out double uStart, out double vStart, out double step);
        double edgeLen = TerrainQuadtree.NodeEdgeLength(key);

        // Chunk centre (at body radius, no elevation) for local coordinates.
        var centreDir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + edgeLen * 0.5, vStart + edgeLen * 0.5);
        var centreWorld = centreDir * bodyRadiusMetres;

        int totalVerts = includeSkirt ? GridVertexCount + SkirtVertexCount : GridVertexCount;
        var positions = new Vec3d[totalVerts];
        var uvs = new (double, double)[totalVerts];
        var elevations = new double[totalVerts];

        double minElev = double.MaxValue;
        double maxElev = double.MinValue;

        for (int j = 0; j < VertsPerSide; j++)
        {
            for (int i = 0; i < VertsPerSide; i++)
            {
                int idx = j * VertsPerSide + i;
                var sphereDir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + i * step, vStart + j * step);
                var (lat, lon) = LatLon(sphereDir);

                double elevation = gridElevationsMetres[idx];
                double radius = bodyRadiusMetres * (1.0 + elevation / bodyRadiusMetres * displacementScale);

                elevations[idx] = elevation;
                if (elevation < minElev) minElev = elevation;
                if (elevation > maxElev) maxElev = elevation;

                positions[idx] = sphereDir * radius - centreWorld;
                uvs[idx] = EquirectUv(lat, lon);
            }
        }

        UnwrapU(uvs, centreDir);

        Vec3d[]? ringPositions = null;
        if (edgeRingElevationsMetres is { } ring)
        {
            if (ring.Length != RingLevels * 4 * VertsPerSide)
                throw new ArgumentException($"must hold {RingLevels * 4 * VertsPerSide} elevations", nameof(edgeRingElevationsMetres));
            ringPositions = new Vec3d[ring.Length];
            for (int level = 0; level < RingLevels; level++)
            for (int side = 0; side < 4; side++)
            {
                for (int k = 0; k < VertsPerSide; k++)
                {
                    RingCell(side, k, level, out int i, out int j);
                    var dir = TerrainQuadtree.CubeToSphereDir(key.Face, uStart + i * step, vStart + j * step);
                    int at = (level * 4 + side) * VertsPerSide + k;
                    ringPositions[at] = dir * (bodyRadiusMetres * (1.0 + ring[at] / bodyRadiusMetres * displacementScale)) - centreWorld;
                }
            }
        }

        if (!includeSkirt)
            return new MeshData(positions, centreWorld, uvs, SharedTriangles(key.Face, false), elevations, minElev, maxElev, ringPositions);

        // Skirt vertices: one row per edge (south, east, north, west), dropped radially inward.
        for (int k = 0; k < VertsPerSide; k++)
        {
            AddSkirtVertex(positions, uvs, elevations, SkirtIndex(0, k), k, centreWorld, skirtDepthMetres);
            AddSkirtVertex(positions, uvs, elevations, SkirtIndex(1, k), k * VertsPerSide + (VertsPerSide - 1), centreWorld, skirtDepthMetres);
            AddSkirtVertex(positions, uvs, elevations, SkirtIndex(2, k), (VertsPerSide - 1) * VertsPerSide + k, centreWorld, skirtDepthMetres);
            AddSkirtVertex(positions, uvs, elevations, SkirtIndex(3, k), k * VertsPerSide, centreWorld, skirtDepthMetres);
        }

        return new MeshData(positions, centreWorld, uvs, SharedTriangles(key.Face, true), elevations, minElev, maxElev, ringPositions);
    }

    // Per face: [0] grid only (water), [1] grid plus skirt (terrain). Filled on first use; a race
    // only builds an identical array twice.
    private static readonly int[]?[,] TriangleCache = new int[]?[6, 2];

    /// <summary>
    /// Index buffer shared by every chunk on a face (plan 058 Block 3b). Grid winding depends only
    /// on the face's (u, v, normal) handedness, so it is resolved once, on the undisplaced level-0
    /// chunk of that face, instead of by a cross product per triangle per chunk. That also makes
    /// skirt winding identical everywhere, where a per-chunk test on near-vertical skirt walls
    /// could flip with local terrain. The walls are wound away from the chunk's centre (<see cref="EmitWallTriangle"/>), not by the radial test the grid uses.
    /// </summary>
    public static int[] SharedTriangles(int face, bool includeSkirt)
    {
        if (face < 0 || face > 5)
            throw new ArgumentOutOfRangeException(nameof(face), face, "must be 0..5");
        int slot = includeSkirt ? 1 : 0;
        var cached = TriangleCache[face, slot];
        if (cached != null)
            return cached;

        var reference = BuildReferencePositions(face, includeSkirt, out var centreWorld);
        var triangles = BuildTriangles(reference, centreWorld, includeSkirt);
        TriangleCache[face, slot] = triangles;
        return triangles;
    }

    private static Vec3d[] BuildReferencePositions(int face, bool includeSkirt, out Vec3d centreWorld)
    {
        // Unit sphere; skirt dropped by a small fraction so its walls have area.
        var key = new TerrainQuadtreeKey(face, 0, 0, 0);
        GridOrigin(key, out double uStart, out double vStart, out double step);
        centreWorld = TerrainQuadtree.CubeToSphereDir(face, 0, 0);
        var positions = new Vec3d[includeSkirt ? GridVertexCount + SkirtVertexCount : GridVertexCount];
        for (int j = 0; j < VertsPerSide; j++)
            for (int i = 0; i < VertsPerSide; i++)
                positions[j * VertsPerSide + i] =
                    TerrainQuadtree.CubeToSphereDir(face, uStart + i * step, vStart + j * step) - centreWorld;
        if (includeSkirt)
        {
            var uvs = new (double, double)[positions.Length];
            var elev = new double[positions.Length];
            for (int k = 0; k < VertsPerSide; k++)
            {
                AddSkirtVertex(positions, uvs, elev, SkirtIndex(0, k), k, centreWorld, 0.01);
                AddSkirtVertex(positions, uvs, elev, SkirtIndex(1, k), k * VertsPerSide + (VertsPerSide - 1), centreWorld, 0.01);
                AddSkirtVertex(positions, uvs, elev, SkirtIndex(2, k), (VertsPerSide - 1) * VertsPerSide + k, centreWorld, 0.01);
                AddSkirtVertex(positions, uvs, elev, SkirtIndex(3, k), k * VertsPerSide, centreWorld, 0.01);
            }
        }
        return positions;
    }

    private static readonly int[]?[,] DecimatedCache = new int[]?[6, 2];

    /// <summary>
    /// Plan 1499: the terrain index buffer (grid and skirt) of a chunk drawn with every <paramref name="step"/>th vertex, 2 (16 x 16 quads) or 4 (8 x 8); the vertices are the full chunk's, only the
    /// triangles skip. Shared per face and winding like <see cref="SharedTriangles"/>; a step of 1 is that buffer.
    /// </summary>
    public static int[] DecimatedTriangles(int face, int step)
    {
        if (step <= 1)
            return SharedTriangles(face, true);
        if (step != 2 && step != 4)
            throw new ArgumentOutOfRangeException(nameof(step), step, "must be 1, 2 or 4");
        var cached = DecimatedCache[face, step == 2 ? 0 : 1];
        if (cached != null)
            return cached;
        var reference = BuildReferencePositions(face, true, out var centreWorld);
        var triangles = BuildTriangles(reference, centreWorld, true, step);
        DecimatedCache[face, step == 2 ? 0 : 1] = triangles;
        return triangles;
    }

    private static int[] BuildTriangles(Vec3d[] positions, Vec3d centreWorld, bool includeSkirt, int step = 1)
    {
        int quads = QuadsPerSide / step;
        int gridTriCount = quads * quads * 6;
        int skirtTriCount = includeSkirt ? 4 * quads * 6 : 0;
        var triangles = new int[gridTriCount + skirtTriCount];
        int triIdx = 0;

        for (int j = 0; j < QuadsPerSide; j += step)
        {
            for (int i = 0; i < QuadsPerSide; i += step)
            {
                int i00 = j * VertsPerSide + i;
                int i10 = j * VertsPerSide + (i + step);
                int i01 = (j + step) * VertsPerSide + i;
                int i11 = (j + step) * VertsPerSide + (i + step);

                EmitTriangle(positions, centreWorld, triangles, ref triIdx, i00, i10, i01);
                EmitTriangle(positions, centreWorld, triangles, ref triIdx, i10, i11, i01);
            }
        }

        if (!includeSkirt)
            return triangles;

        for (int k = 0; k < QuadsPerSide; k += step)
        {
            int k1 = k + step;
            // South (row 0) and east (col 32).
            EmitSkirtQuad(positions, centreWorld, triangles, ref triIdx, k, k1, SkirtIndex(0, k), SkirtIndex(0, k1));
            EmitSkirtQuad(positions, centreWorld, triangles, ref triIdx,
                k * VertsPerSide + (VertsPerSide - 1), k1 * VertsPerSide + (VertsPerSide - 1),
                SkirtIndex(1, k), SkirtIndex(1, k1));
            // North (row 32) and west (col 0).
            EmitSkirtQuad(positions, centreWorld, triangles, ref triIdx,
                (VertsPerSide - 1) * VertsPerSide + k, (VertsPerSide - 1) * VertsPerSide + k1,
                SkirtIndex(2, k), SkirtIndex(2, k1));
            EmitSkirtQuad(positions, centreWorld, triangles, ref triIdx,
                k * VertsPerSide, k1 * VertsPerSide, SkirtIndex(3, k), SkirtIndex(3, k1));
        }

        return triangles;
    }

    private static void EmitSkirtQuad(
        Vec3d[] positions, Vec3d centreWorld, int[] triangles, ref int triIdx, int m0, int m1, int s0, int s1)
    {
        EmitWallTriangle(positions, centreWorld, triangles, ref triIdx, m0, s0, m1);
        EmitWallTriangle(positions, centreWorld, triangles, ref triIdx, m1, s0, s1);
    }

    /// <summary>
    /// A skirt wall triangle, wound so that its front face points away from the chunk's centre (plan 296). The wall is a plane through the
    /// radial, so its normal is perpendicular to the radial and the "outward from the body" test used for the grid is zero up to rounding: it
    /// decided the facing of each wall by noise, and under back-face culling 182 of the 256 wall triangles of a chunk faced into the chunk and
    /// drew nothing from the neighbouring chunk's side, which is the side a crack is seen from.
    /// </summary>
    private static void EmitWallTriangle(
        Vec3d[] positions, Vec3d centreWorld, int[] triangles, ref int triIdx, int a, int b, int c)
    {
        var p0 = positions[a];
        var p1 = positions[b];
        var p2 = positions[c];
        var normal = (p1 - p0).Cross(p2 - p0);

        // Centroid relative to the chunk's centre, minus its radial part: the direction from the chunk's middle to the wall along the ground.
        var up = centreWorld.Normalized();
        var centroid = (p0 + p1 + p2) * (1.0 / 3.0);
        var away = centroid - up * centroid.Dot(up);

        if (normal.Dot(away) < 0)
        {
            triangles[triIdx++] = a;
            triangles[triIdx++] = c;
            triangles[triIdx++] = b;
        }
        else
        {
            triangles[triIdx++] = a;
            triangles[triIdx++] = b;
            triangles[triIdx++] = c;
        }
    }

    private static int SkirtIndex(int edge, int k) => GridVertexCount + edge * VertsPerSide + k;

    private static void GridOrigin(TerrainQuadtreeKey key, out double uStart, out double vStart, out double step)
    {
        double edgeLen = TerrainQuadtree.NodeEdgeLength(key);
        uStart = -1.0 + key.X * edgeLen;
        vStart = -1.0 + key.Y * edgeLen;
        step = edgeLen / QuadsPerSide;
    }

    private static (double Lat, double Lon) LatLon(Vec3d dir) =>
        (Math.Asin(Math.Clamp(dir.Y, -1.0, 1.0)), Math.Atan2(dir.X, dir.Z));

    private static void AddSkirtVertex(
        Vec3d[] positions, (double, double)[] uvs, double[] elevations,
        int skirtIdx, int mainIdx, Vec3d centreWorld, double skirtDepth)
    {
        var mainWorld = positions[mainIdx] + centreWorld;
        var dir = mainWorld.Normalized();
        positions[skirtIdx] = mainWorld - dir * skirtDepth - centreWorld;
        uvs[skirtIdx] = uvs[mainIdx];
        elevations[skirtIdx] = elevations[mainIdx];
    }

    private static void EmitTriangle(
        Vec3d[] positions, Vec3d centreWorld, int[] triangles, ref int triIdx,
        int a, int b, int c)
    {
        var p0 = positions[a];
        var p1 = positions[b];
        var p2 = positions[c];

        // Cross product is the same in local or world space (translation-invariant).
        var faceNormal = (p1 - p0).Cross(p2 - p0);

        // Outward reference: average world-space position.
        var outward = (p0 + p1 + p2) * (1.0 / 3.0) + centreWorld;

        if (faceNormal.Dot(outward) < 0)
        {
            triangles[triIdx++] = a;
            triangles[triIdx++] = c;
            triangles[triIdx++] = b;
        }
        else
        {
            triangles[triIdx++] = a;
            triangles[triIdx++] = b;
            triangles[triIdx++] = c;
        }
    }

    /// <summary>
    /// Keep a chunk's U continuous: a chunk straddling longitude ±180° would otherwise have one row
    /// of triangles interpolate U across the whole map. Each U is shifted by whole turns to within
    /// half a turn of the chunk centre's U; sampling repeats in U, so the texel is unchanged.
    /// </summary>
    private static void UnwrapU((double U, double V)[] uvs, Vec3d centreDir)
    {
        var (_, centreLon) = LatLon(centreDir);
        double centreU = EquirectMap.U(centreLon);
        for (int k = 0; k < GridVertexCount; k++)
        {
            double u = uvs[k].U;
            double shifted = u - Math.Round(u - centreU);
            uvs[k] = (shifted, uvs[k].V);
        }
    }

    private static (double U, double V) EquirectUv(double lat, double lon)
    {
        return (EquirectMap.U(lon), EquirectMap.V(lat));
    }
}
