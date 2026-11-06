// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Geometry;

namespace Periapsis.GodotHead;

/// <summary>
/// Height-mapped terrain for one body (plan 261): quadtree LOD chunks drawn as one <see cref="ArrayMesh"/> per chunk under the
/// body's spin node. What is built, kept and drawn is decided by the shared <see cref="TerrainChunkScheduler{TMesh}"/>; this
/// class only turns finished <see cref="TerrainChunk.MeshData"/> into meshes and nodes.
/// </summary>
/// <remarks>
/// <para><b>Frame.</b> Chunk geometry is in the quadtree's mesh space (Y is the pole, longitude = atan2(X, Z)). The sim body-fixed
/// frame is (x, y, z) = (X, Z, Y) (<c>BodyFixedFrame.FromElevationSpherical</c>), and sim → Godot is (x, y, z) → (x, z, −y), so
/// mesh space → Godot body-local is (X, Y, −Z): a mirror in Z (the same mirror the Unity head gets from its Y/Z display swap).
/// It is applied to every vertex, normal and chunk centre here, and nowhere else. A mirror reverses winding, and the shared
/// index buffer is wound counter-clockwise seen from outside in mesh space, which is clockwise in Godot, the front-face
/// order, so the indices are used as they are.</para>
/// <para><b>Precision.</b> Each chunk is a node at its centre (a double-precision position under the double-precision engine
/// build) with float vertex offsets from that centre, as <see cref="TerrainChunk.MeshData"/> gives them. The body node moves
/// camera-relative every frame like the sphere, so no extra rebasing is done here.</para>
/// <para><b>Not done.</b> No disk cache of elevation grids (every run samples), no sun shadow on terrain. Shading is the colour map with detail textures (plan 316, <see cref="TerrainShader"/>).</para>
/// </remarks>
public sealed class TerrainNodes : IDisposable
{
    /// <summary>Deepest quadtree level: about 7 m triangles on the home body (the Unity default is 11, 13 is about 3.6 m).</summary>
    public const int MaxLevel = 12;

    /// <summary>Main-thread time per frame for turning finished chunk data into meshes, as in the Unity head.</summary>
    public const double UploadBudgetMs = 2.0;

    /// <summary>Consecutive quiet frames after which <see cref="IsSettled"/> holds.</summary>
    private const int SettledFrames = 5;

    private sealed class ChunkMeshes
    {
        public MeshInstance3D Terrain = null!;
        public MeshInstance3D? Water;
        public Vector3[]? Faces;
        /// <summary>Plan 501: the chunk's baked-ground state, or null when it keeps the full shader (a deep level, or no baking on this body).</summary>
        public TerrainBakeSystem.Slot? Bake;
        /// <summary>The data the mesh was built from, kept so its edge normals can be built again when a neighbour's level changes (see <see cref="RefreshEdgeNormals"/>).</summary>
        public TerrainChunk.MeshData Data;
        /// <summary>The edges (bit 0 south, 1 east, 2 north, 3 west) whose neighbour is one level coarser, as the mesh's normals were built for.</summary>
        public int CoarserEdges;
    }

    private readonly TerrainBakeSystem? _bake;
    private readonly int _bodyId;
    private readonly double _radiusMetres;
    private readonly Func<double, double, double> _elevation;
    private readonly Node3D _root;
    private readonly Material _terrainMaterial;
    private readonly Material? _waterMaterial;
    private readonly TerrainChunkScheduler<ChunkMeshes> _scheduler;
    private readonly Dictionary<TerrainQuadtreeKey, ChunkMeshes> _drawn = new();
    private int _lastActive = -1;
    private int _quietFrames;
    private bool _viewKnown;
    private Vector3 _lastCamera;
    private Vector3? _lastForward;
    private int _skippedUpdates;

    /// <param name="parent">The body's spin node: terrain turns with the body.</param>
    /// <param name="radiusMetres">Body radius used for the chunk grid (the elevation is added to it).</param>
    /// <param name="elevation">(lat, lon) → drawn elevation in metres; called from worker threads.</param>
    /// <param name="terrainMaterial">The body's colour-map material.</param>
    /// <param name="withWater">Sea-level water chunks where a chunk dips below 0 m.</param>
    /// <param name="bodyId">The body, for the detail family rule (<see cref="TerrainShadingRules"/>).</param>
    /// <param name="bake">Plan 501: the home ground bake (null: every chunk runs the full ground shader).</param>
    public TerrainNodes(
        Node3D parent, double radiusMetres, Func<double, double, double> elevation, Material terrainMaterial, bool withWater, int bodyId = 0, TerrainBakeSystem? bake = null)
    {
        _bake = bake;
        _bodyId = bodyId;
        _radiusMetres = radiusMetres;
        _elevation = elevation;
        _terrainMaterial = terrainMaterial;
        if (withWater)
        {
            _waterMaterial = WaterShader.CreateMaterial();
        }
        _root = new Node3D { Name = "Terrain" };
        parent.AddChild(_root);

        _scheduler = new TerrainChunkScheduler<ChunkMeshes>(
            radiusMetres, elevation,
            upload: Upload,
            release: Release,
            show: Show,
            hide: Hide,
            maxLevel: MaxLevel,
            buildWater: withWater)
        {
            UploadBudgetMs = UploadBudgetMs,
        };
    }

    public int DrawnChunkCount => _scheduler.ActiveChunkCount;
    public int CachedChunkCount => _scheduler.CachedChunkCount;
    public int PendingChunkCount => _scheduler.PendingChunkCount;
    public double LastUploadMs => _scheduler.LastUploadMs;
    public int DeepestDrawnLevel
    {
        get
        {
            var deepest = 0;
            foreach (var key in _drawn.Keys)
                deepest = Math.Max(deepest, key.Level);
            return deepest;
        }
    }

    /// <summary>True once no build is pending or waiting and the drawn set has stopped changing.</summary>
    public bool IsSettled => _scheduler.Queue.IsIdle && _scheduler.PendingChunkCount == 0 && _quietFrames >= SettledFrames;

    /// <summary>Plan 501 harness: the ground bake, or null when this terrain has none.</summary>
    public TerrainBakeSystem? Bake => _bake;

    /// <summary>Plan 501: drawn chunks that draw from a baked layer (current inputs), and those the bake covers (a level it takes) whether baked yet or not.</summary>
    public (int Baked, int Eligible) BakedDrawn()
    {
        int baked = 0, eligible = 0;
        if (_bake is null)
            return (0, 0);
        foreach (var chunk in _drawn.Values)
        {
            if (chunk.Bake is not { } slot)
                continue;
            eligible++;
            if (slot.IsBaked(_bake))
                baked++;
        }
        return (baked, eligible);
    }

    /// <summary>Plan 501: the preset's lod bias and the biome switch changed: the baked ground is made again (drawn chunks first, the old layers showing meanwhile).</summary>
    public void SetBakeInputs(float lodBias, bool biomeOn)
    {
        if (_bake is null || !_bake.SetInputs(lodBias, biomeOn))
            return;
        foreach (var chunk in _drawn.Values)
            if (chunk.Bake is { } slot)
                _bake.Request(slot);
    }

    /// <summary>The last exception a build job threw, or null.</summary>
    public Exception? LastError => _scheduler.Queue.LastError;

    /// <summary>
    /// Plan 345: frees everything this terrain holds (every chunk's nodes, the build workers and the root): the body is not the one the camera is at any more. The object is not usable
    /// afterwards.
    /// </summary>
    public void FreeAll()
    {
        _bake?.Stop();
        _scheduler.ReleaseAll();
        _drawn.Clear();
        if (GodotObject.IsInstanceValid(_root))
        {
            _root.GetParent()?.RemoveChild(_root);
            _root.Free();
        }
        // Plan 501: the texture array (85 MiB) goes with the terrain, not whenever the garbage collector reaches its handle.
        _bake?.Dispose();
    }

    /// <summary>Plan 345: the graphics preset's wave level on this terrain's water.</summary>
    public void SetWaterLodBias(float lodBias)
    {
        if (_waterMaterial is ShaderMaterial water)
            WaterShader.SetQuality(water, lodBias);
    }

    /// <summary>Plan 345 harness: shows or hides the drawn water chunks (to measure what the water costs).</summary>
    public void SetWaterVisible(bool visible)
    {
        foreach (var chunk in _drawn.Values)
        {
            if (chunk.Water is not null)
                chunk.Water.Visible = visible;
        }
    }

    /// <summary>Plan 1499 measurement: what the camera could see of the drawn chunks.</summary>
    public readonly record struct ViewStatsResult(
        int Drawn, int InFrustum, int InFrustumBelowHorizon, int Water, int WaterInFrustum, int WaterBelowHorizon, string VisibleLevels, double MedianVertexSpacingPixels, double MaxVertexSpacingPixels);

    /// <summary>
    /// Plan 1499 measurement: the drawn terrain and water chunks against the camera's frustum (the box of each mesh, as the renderer culls), those of them that lie wholly below the body's horizon seen
    /// from the camera (the chunk's direction further from the camera's than the horizon angle over the highest ground plus the chunk's own angular half size), the levels in the frustum, and the
    /// vertex spacing in pixels (the chunk edge over 32, at the distance of its centre, for a viewport of <paramref name="viewportHeight"/> pixels).
    /// </summary>
    public ViewStatsResult ViewStats(Camera3D camera, double maxElevationMetres, double viewportHeight)
    {
        var planes = camera.GetFrustum();
        var cameraBody = _root.ToLocal(camera.GlobalPosition);
        var d = cameraBody.Length();
        var up = cameraBody / d;
        var horizonAngle = d > _radiusMetres ? Math.Acos(_radiusMetres / d) : Math.PI;
        var highAngle = Math.Acos(_radiusMetres / (_radiusMetres + maxElevationMetres));
        var tanHalf = Math.Tan(Mathf.DegToRad(camera.Fov) * 0.5);
        var inFrustum = 0;
        var belowHorizon = 0;
        var water = 0;
        var waterIn = 0;
        var waterBelow = 0;
        var levels = new SortedDictionary<int, int>();
        var spacings = new List<double>();
        bool Hidden(MeshInstance3D node, double boundRadius)
        {
            var angle = Math.Acos(Math.Clamp(node.Position.Normalized().Dot(up), -1.0, 1.0));
            return angle > horizonAngle + highAngle + boundRadius / _radiusMetres;
        }
        bool InView(MeshInstance3D node)
        {
            var box = node.GlobalTransform * node.Mesh.GetAabb();
            foreach (var plane in planes)
            {
                var n = plane.Normal;
                // The planes' normals point out of the frustum: the box is outside when even its corner furthest against the normal is in front.
                var p = new Vector3(n.X >= 0 ? box.Position.X : box.End.X, n.Y >= 0 ? box.Position.Y : box.End.Y, n.Z >= 0 ? box.Position.Z : box.End.Z);
                if (n.Dot(p) > plane.D)
                    return false;
            }
            return true;
        }
        foreach (var (key, chunk) in _drawn)
        {
            var edge = 2.0 / (1 << key.Level) * _radiusMetres;
            var bound = edge * 0.75;
            if (chunk.Water is { } w)
            {
                water++;
                if (InView(w))
                {
                    waterIn++;
                    if (Hidden(w, bound))
                        waterBelow++;
                }
            }
            if (!InView(chunk.Terrain))
                continue;
            inFrustum++;
            levels[key.Level] = levels.GetValueOrDefault(key.Level) + 1;
            if (Hidden(chunk.Terrain, bound))
            {
                belowHorizon++;
                continue;
            }
            var distance = (chunk.Terrain.Position - cameraBody).Length();
            spacings.Add(edge / 32.0 / Math.Max(distance, 1.0) * viewportHeight * 0.5 / tanHalf);
        }
        spacings.Sort();
        return new ViewStatsResult(
            _drawn.Count, inFrustum, belowHorizon, water, waterIn, waterBelow, string.Join(" ", levels.Select(l => l.Key + ":" + l.Value)),
            spacings.Count == 0 ? 0 : spacings[spacings.Count / 2], spacings.Count == 0 ? 0 : spacings[^1]);
    }

    /// <summary>Plan 466 harness: how many chunks are drawn at each quadtree level, as "level:count" pairs (which levels the triangles are spent on).</summary>
    public string DrawnLevelHistogram() =>
        string.Join(" ", _drawn.Keys.GroupBy(k => k.Level).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()));

    /// <summary>Plan 466 harness: draws every drawn terrain chunk with <paramref name="material"/> (null: the body's own), to price the vertex and raster work apart from the shader.</summary>
    public void SetMaterialForHarness(Material? material)
    {
        foreach (var chunk in _drawn.Values)
            chunk.Terrain.MaterialOverride = material ?? (_bake is not null ? _bake.MaterialFor(chunk.Bake) : _terrainMaterial);
    }

    public bool Visible
    {
        get => _root.Visible;
        set => _root.Visible = value && !HideForMeasurement;
    }

    /// <summary>Plan 1499 measurement: <c>PERIAPSIS_TERRAIN_HIDE=1</c> never draws the terrain chunks (the water has <c>PERIAPSIS_NO_WATER=1</c>), to price the terrain against the rest of the scene in the same view.</summary>
    private static readonly bool PlainForMeasurement = System.Environment.GetEnvironmentVariable("PERIAPSIS_TERRAIN_PLAIN") == "1";
    private static StandardMaterial3D? PlainMaterial;
    private static readonly bool HideForMeasurement = System.Environment.GetEnvironmentVariable("PERIAPSIS_TERRAIN_HIDE") == "1";

    /// <summary>
    /// Updates the quadtree for a camera position given in the body's local Godot space (metres from the body centre, the spin
    /// node's own space), then uploads finished chunks and chooses what is drawn.
    /// </summary>
    public void Update(Vector3 cameraBodyLocal, Vector3? cameraForwardBodyLocal = null)
    {
        // Plan 505: a camera that has not moved (the hub between clicks) with every build done asks the quadtree the same question: the level-of-detail ground lookup, the
        // quadtree walk and the display choice are repeated for the answer it already has. Once a second the scheduler runs anyway.
        var sameView = _viewKnown && cameraBodyLocal == _lastCamera && cameraForwardBodyLocal == _lastForward;
        _lastCamera = cameraBodyLocal;
        _lastForward = cameraForwardBodyLocal;
        _viewKnown = true;
        if (sameView && _quietFrames >= SettledFrames && _scheduler.Queue.IsIdle && _scheduler.PendingChunkCount == 0 && !_edgesDirty && ++_skippedUpdates < 60)
        {
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("terrain.update-skipped", 0);
            _bake?.Pump();
            ++_quietFrames;
            return;
        }
        _skippedUpdates = 0;
        if (PlainForMeasurement)
            SetMaterialForHarness(PlainMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.5f, 0.5f) });
        using var scheduled = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("terrain.scheduler");
        // Plan 345: the chunks the camera looks at are built first (the forward is mapped like the position).
        _scheduler.Update(LodCamera(MeshSpace(cameraBodyLocal)), cameraForwardBodyLocal is { } look ? MeshSpace(look) : null);
        _bake?.Pump();
        RefreshEdgeNormals();
        var active = _scheduler.ActiveChunkCount;
        _quietFrames = active == _lastActive && _scheduler.Queue.IsIdle && !_edgesDirty ? _quietFrames + 1 : 0;
        _lastActive = active;
    }

    /// <summary>
    /// Casts a ray against the drawn chunks' triangles (the geometry that was uploaded, not the sampler) and returns the nearest
    /// hit and the quadtree level of the chunk it is in. Both vectors are in the body's local Godot space. Skirts are part of the mesh; a ray from above meets the surface
    /// first.
    /// </summary>
    public bool TryRayCast(Vector3 originBodyLocal, Vector3 directionBodyLocal, out Vector3 hitBodyLocal, out int hitLevel)
    {
        var direction = directionBodyLocal.Normalized();
        var best = double.PositiveInfinity;
        hitBodyLocal = default;
        hitLevel = -1;
        foreach (var (key, chunk) in _drawn)
        {
            var node = chunk.Terrain;
            var box = node.Mesh.GetAabb();
            box.Position += node.Position;
            if (!RayHitsBox(originBodyLocal, direction, box.Position, box.End))
                continue;
            chunk.Faces ??= node.Mesh.GetFaces();
            var faces = chunk.Faces;
            for (var i = 0; i + 2 < faces.Length; i += 3)
            {
                var t = RayTriangle(originBodyLocal, direction, node.Position + faces[i], node.Position + faces[i + 1],
                    node.Position + faces[i + 2]);
                if (t is { } hit && hit < best)
                {
                    best = hit;
                    hitLevel = key.Level;
                }
            }
        }
        if (double.IsPositiveInfinity(best))
            return false;
        hitBodyLocal = originBodyLocal + direction * best;
        return true;
    }

    /// <summary>Slab test of a ray against an axis-aligned box.</summary>
    private static bool RayHitsBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max)
    {
        double tMin = 0.0, tMax = double.PositiveInfinity;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = origin[axis];
            var d = direction[axis];
            if (Math.Abs(d) < 1e-12)
            {
                if (o < min[axis] || o > max[axis])
                    return false;
                continue;
            }
            var t1 = (min[axis] - o) / d;
            var t2 = (max[axis] - o) / d;
            tMin = Math.Max(tMin, Math.Min(t1, t2));
            tMax = Math.Min(tMax, Math.Max(t1, t2));
            if (tMin > tMax)
                return false;
        }
        return true;
    }

    /// <summary>Möller–Trumbore, two-sided. Returns the distance along the ray, or null on a miss.</summary>
    private static double? RayTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        var e1 = b - a;
        var e2 = c - a;
        var p = direction.Cross(e2);
        var det = e1.Dot(p);
        if (Math.Abs(det) < 1e-12)
            return null;
        var inv = 1.0 / det;
        var s = origin - a;
        var u = s.Dot(p) * inv;
        if (u < 0.0 || u > 1.0)
            return null;
        var q = s.Cross(e1);
        var v = direction.Dot(q) * inv;
        if (v < 0.0 || u + v > 1.0)
            return null;
        var t = e2.Dot(q) * inv;
        return t > 0.0 ? t : null;
    }

    /// <summary>
    /// Plan 341: the camera position the level of detail is chosen from. The quadtree measures distance to chunk centres that sit on the sea-level sphere, so a camera on
    /// high ground (a moon's plateau, thousands of metres up) was always far from every fine chunk and the ground under a craft stayed at level 7: tens of metres between vertices,
    /// 0.27 m above the surface the craft rests on. The camera is moved radially down by the ground's height under it (never up: sea floors keep their old behaviour), so
    /// the distance is the camera's height over the ground.
    /// </summary>
    private Vec3d LodCamera(Vec3d camera)
    {
        var length = camera.Length;
        if (length < 1.0)
            return camera;
        var dir = camera * (1.0 / length);
        var ground = _elevation(Math.Asin(Math.Clamp(dir.Y, -1.0, 1.0)), Math.Atan2(dir.X, dir.Z));
        if (!(ground > 0.0))
            return camera;
        var height = Math.Max(length - _radiusMetres - ground, 0.0);
        return dir * (_radiusMetres + height);
    }

    /// <summary>Harness result of <see cref="NormalSteps"/>: vertices a chunk edge shares with a neighbour, the angle between the two chunks' normals there (mean, worst, degrees), and the same angle between adjacent interior vertices (the baseline).</summary>
    public readonly record struct NormalStepStats(
        int SharedVertices, double EdgeMeanDegrees, double EdgeMaxDegrees, double InteriorMeanDegrees, double InteriorMaxDegrees,
        int CrossLevelVertices, double CrossLevelMeanDegrees, double CrossLevelMaxDegrees, string Levels);

    /// <summary>
    /// Harness measure of the shading seam between chunks (known-bugs, the moon's seam): within <paramref name="withinMetres"/> of a body-local point, the angle between the
    /// normals two drawn chunks give the same edge position, against the angle between neighbouring interior vertices of one chunk.
    /// </summary>
    public NormalStepStats NormalSteps(Vector3 pointLocal, double withinMetres, List<(Vector3 Position, double Degrees)>? crossLevel = null)
    {
        const int side = TerrainChunk.VertsPerSide;
        var byPosition = new Dictionary<(long, long, long), List<(Vector3 Normal, int Level)>>();
        double interiorSum = 0.0, interiorMax = 0.0;
        var interiorCount = 0;
        var levels = new SortedDictionary<int, int>();
        var positionByKey = new Dictionary<(long, long, long), Vector3>();
        foreach (var (chunkKey, chunk) in _drawn)
        {
            var centre = chunk.Terrain.Position;
            if (Math.Abs(centre.X - pointLocal.X) < withinMetres + 2000.0 && Math.Abs(centre.Y - pointLocal.Y) < withinMetres + 2000.0 && Math.Abs(centre.Z - pointLocal.Z) < withinMetres + 2000.0)
                levels[chunkKey.Level] = levels.GetValueOrDefault(chunkKey.Level) + 1;
            var arrays = chunk.Terrain.Mesh.SurfaceGetArrays(0);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            for (var j = 0; j < side; j++)
            {
                for (var i = 0; i < side; i++)
                {
                    var index = j * side + i;
                    var world = new Vector3d(centre.X + positions[index].X, centre.Y + positions[index].Y, centre.Z + positions[index].Z);
                    if (Math.Abs(world.X - pointLocal.X) > withinMetres || Math.Abs(world.Y - pointLocal.Y) > withinMetres || Math.Abs(world.Z - pointLocal.Z) > withinMetres)
                        continue;
                    if (i == 0 || j == 0 || i == side - 1 || j == side - 1)
                    {
                        var key = ((long)Math.Round(world.X * 20.0), (long)Math.Round(world.Y * 20.0), (long)Math.Round(world.Z * 20.0));
                        if (!byPosition.TryGetValue(key, out var list))
                            byPosition[key] = list = new List<(Vector3, int)>();
                        list.Add((normals[index], chunkKey.Level));
                        if (crossLevel is not null)
                            positionByKey[key] = new Vector3((float)world.X, (float)world.Y, (float)world.Z);
                    }
                    else
                    {
                        var angle = Mathf.RadToDeg(normals[index].AngleTo(normals[index + 1]));
                        interiorSum += angle;
                        interiorMax = Math.Max(interiorMax, angle);
                        interiorCount++;
                    }
                }
            }
        }
        double edgeSum = 0.0, edgeMax = 0.0, crossSum = 0.0, crossMax = 0.0;
        int shared = 0, cross = 0;
        foreach (var (positionKey, list) in byPosition)
        {
            if (list.Count < 2)
                continue;
            var angle = Mathf.RadToDeg(list[0].Normal.AngleTo(list[1].Normal));
            if (list[0].Level != list[1].Level)
            {
                if (crossLevel is not null)
                    crossLevel.Add((positionByKey[positionKey], angle));
                crossSum += angle;
                crossMax = Math.Max(crossMax, angle);
                cross++;
                continue;
            }
            edgeSum += angle;
            edgeMax = Math.Max(edgeMax, angle);
            shared++;
        }
        return new NormalStepStats(
            shared, shared == 0 ? 0.0 : edgeSum / shared, edgeMax, interiorCount == 0 ? 0.0 : interiorSum / interiorCount, interiorMax,
            cross, cross == 0 ? 0.0 : crossSum / cross, crossMax, string.Join(" ", levels.Select(l => $"L{l.Key}x{l.Value}")));
    }

    private readonly record struct Vector3d(double X, double Y, double Z);

    // Mesh space (X, Y, Z) <-> Godot body-local (X, Y, -Z): the same self-inverse map both ways.
    private static Vec3d MeshSpace(Vector3 godotLocal) => new(godotLocal.X, godotLocal.Y, -godotLocal.Z);

    private ChunkMeshes Upload(TerrainBuildQueue.Result result)
    {
        var chunk = new ChunkMeshes
        {
            Terrain = MakeNode("TerrainChunk", BuildMesh(result.Terrain, withUv: true, _bodyId, _bake is not null && result.Key.Level <= TerrainBakeSystem.MaxBakedLevel, out var bakeAttributes), _terrainMaterial, result.Terrain.CentreWorld),
            Data = result.Terrain,
        };
        if (_bake is not null && bakeAttributes is not null)
            chunk.Bake = _bake.CreateSlot(result.Key.Level, result.Terrain.MinElevationMetres, result.Terrain.MaxElevationMetres, chunk.Terrain, bakeAttributes);
        if (result.Water is { } water && _waterMaterial is not null)
            chunk.Water = MakeNode("TerrainChunkWater", BuildMesh(water, withUv: false, _bodyId, false, out _), _waterMaterial, water.CentreWorld);
        return chunk;
    }

    private static MeshInstance3D MakeNode(string name, ArrayMesh mesh, Material material, Vec3d centre) =>
        new()
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            Position = new Vector3(centre.X, centre.Y, -centre.Z),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };

    private void Show(TerrainQuadtreeKey key, ChunkMeshes chunk)
    {
        _root.AddChild(chunk.Terrain);
        if (chunk.Water is not null && System.Environment.GetEnvironmentVariable("PERIAPSIS_NO_WATER") != "1")
            _root.AddChild(chunk.Water);
        _drawn[key] = chunk;
        _edgesDirty = true;
        if (chunk.Bake is { } slot)
            _bake?.OnShow(slot);
    }

    private bool _edgesDirty;
    private readonly Dictionary<TerrainQuadtreeKey, TerrainQuadtreeKey[]> _neighbours = new();

    /// <summary>Chunk meshes whose normals may be built again per update: a rebuild is a few milliseconds, the rest wait for the next frame.</summary>
    private const int EdgeRebuildsPerUpdate = 2;

    /// <summary>
    /// The drawn chunks whose neighbour across an edge is one level coarser take their edge normals over twice the step (see <see cref="TerrainShadingRules.VertexNormals"/>), so the two meshes
    /// light the shared edge alike: before, a fine chunk beside a coarse one lit its edge differently (up to 8 degrees at 10 km on the major moon), a straight line across the ground.
    /// Runs when the drawn set changed; a mesh whose wanted edges differ from the ones it was built for is rebuilt from its kept data.
    /// </summary>
    private void RefreshEdgeNormals()
    {
        if (!_edgesDirty)
            return;
        var rebuilt = 0;
        var pending = false;
        foreach (var (key, chunk) in _drawn)
        {
            if (chunk.Data.EdgeNeighboursLocal is null)
                continue;
            if (!_neighbours.TryGetValue(key, out var around))
                _neighbours[key] = around = key.AllNeighbours();
            // AllNeighbours: north (v+), south (v-), east (u+), west (u-); the mask: south, east, north, west.
            var mask = 0;
            if (IsCoarser(around[1])) mask |= 1;
            if (IsCoarser(around[2])) mask |= 2;
            if (IsCoarser(around[0])) mask |= 4;
            if (IsCoarser(around[3])) mask |= 8;
            if (mask == chunk.CoarserEdges)
                continue;
            if (rebuilt >= EdgeRebuildsPerUpdate)
            {
                pending = true;
                continue;
            }
            chunk.Terrain.Mesh = BuildMesh(chunk.Data, withUv: true, _bodyId, false, out _, mask);
            chunk.CoarserEdges = mask;
            rebuilt++;
        }
        _edgesDirty = pending;
    }

    /// <summary>True when the same-level neighbour is not drawn but its parent is (the quadtree is 2:1 balanced: a coarser neighbour is one level up).</summary>
    private bool IsCoarser(TerrainQuadtreeKey neighbour) => !_drawn.ContainsKey(neighbour) && !neighbour.IsRoot && _drawn.ContainsKey(neighbour.Parent);

    private void Hide(TerrainQuadtreeKey key, ChunkMeshes chunk)
    {
        _root.RemoveChild(chunk.Terrain);
        if (chunk.Water is not null)
            _root.RemoveChild(chunk.Water);
        _drawn.Remove(key);
        _edgesDirty = true;
        if (chunk.Bake is { } slot)
            _bake?.OnHide(slot);
    }

    /// <summary>Evicted from the scheduler's LRU: neither drawn nor in the tree, so the nodes are freed directly.</summary>
    private void Release(ChunkMeshes chunk)
    {
        if (chunk.Bake is { } slot)
            _bake?.Release(slot);
        chunk.Terrain.Free();
        chunk.Water?.Free();
    }

    /// <summary>
    /// One mesh from chunk data: positions are the chunk-local offsets mapped to Godot, normals are radial, UV is the
    /// equirectangular map coordinate and UV2 carries the elevation in metres in x (the same channel the Unity head uses).
    /// </summary>
    private static ArrayMesh BuildMesh(TerrainChunk.MeshData data, bool withUv, int bodyId, bool wantBake, out TerrainGroundBake.ChunkAttributes? bakeAttributes, int coarserEdges = 0)
    {
        bakeAttributes = null;
        var count = data.PositionsLocal.Length;
        var centre = data.CentreWorld;
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            var p = data.PositionsLocal[i];
            positions[i] = new Vector3(p.X, p.Y, -p.Z);
            var world = new Vector3(centre.X + p.X, centre.Y + p.Y, -(centre.Z + p.Z));
            normals[i] = world.Normalized();
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        var flags = (Mesh.ArrayFormat)0;
        if (withUv)
        {
            // Plan 316: smooth surface normals (relief lighting) instead of radial ones, the detail family weights per vertex and the
            // tiling position (body-local metres modulo the tile period) for the shader. Water chunks keep radial normals.
            var surfaceNormals = TerrainShadingRules.VertexNormals(data.PositionsLocal, centre, data.EdgeNeighboursLocal, coarserEdges);
            var uvs = new Vector2[count];
            var elevations = new Vector2[count];
            var weights = new float[count * 4];
            var tile = new float[count * 3];
            var period = TerrainShadingRules.TilePeriodMetres;
            var originX = Mod(centre.X, period);
            var originY = Mod(centre.Y, period);
            var originZ = Mod(-centre.Z, period);
            for (var i = 0; i < count; i++)
            {
                var n = surfaceNormals[i];
                normals[i] = new Vector3((float)n.X, (float)n.Y, (float)-n.Z);
                var radial = normals[i];
                var world = new Vector3(centre.X + data.PositionsLocal[i].X, centre.Y + data.PositionsLocal[i].Y, -(centre.Z + data.PositionsLocal[i].Z)).Normalized();
                var cosSlope = Math.Clamp(radial.Dot(world), 0.0f, 1.0f);
                uvs[i] = new Vector2(data.Uvs[i].U, data.Uvs[i].V);
                elevations[i] = new Vector2(data.ElevationsMetres[i], cosSlope);
                var w = TerrainShadingRules.FamilyWeights(bodyId, data.ElevationsMetres[i], cosSlope);
                weights[i * 4] = (float)w.Grass;
                weights[i * 4 + 1] = (float)w.Rock;
                weights[i * 4 + 2] = (float)w.Sand;
                weights[i * 4 + 3] = (float)w.Snow;
                tile[i * 3] = (float)(originX + data.PositionsLocal[i].X);
                tile[i * 3 + 1] = (float)(originY + data.PositionsLocal[i].Y);
                tile[i * 3 + 2] = (float)(originZ - data.PositionsLocal[i].Z);
            }
            if (NanCheck)
            {
                int badNormals = 0, badElevations = 0, badWeights = 0, steep = 0;
                for (var i = 0; i < count; i++)
                {
                    var n = normals[i];
                    if (!double.IsFinite(n.X + n.Y + n.Z) || n.LengthSquared() < 0.5) badNormals++;
                    if (!double.IsFinite(elevations[i].X + elevations[i].Y)) badElevations++;
                    if (!float.IsFinite(weights[i * 4] + weights[i * 4 + 1] + weights[i * 4 + 2] + weights[i * 4 + 3])) badWeights++;
                    if (elevations[i].Y < 0.6)
                    {
                        steep++;
                        if (steep == 1)
                        {
                            var wp = new Vector3(centre.X + data.PositionsLocal[i].X, centre.Y + data.PositionsLocal[i].Y, -(centre.Z + data.PositionsLocal[i].Z)).Normalized();
                            GD.Print($"[Periapsis.Godot] terrain nancheck: steep vertex at lat {Math.Asin(Math.Clamp(wp.Y, -1.0, 1.0)) * 180.0 / Math.PI:F4} lon {Math.Atan2(wp.X, -wp.Z) * 180.0 / Math.PI:F4} elevation {elevations[i].X:F0} m cos {elevations[i].Y:F3}");
                        }
                    }
                }
                if (badNormals + badElevations + badWeights > 0 || steep > 0)
                    GD.Print($"[Periapsis.Godot] terrain nancheck: chunk {count} vertices, bad normals {badNormals}, bad elevations {badElevations}, bad weights {badWeights}, slopes past 53 degrees {steep}");
            }
            // Plan 501: each vertex's place on the chunk's grid (0 to 1), which the baked ground is looked up by; a skirt vertex sits where the edge vertex it hangs from does.
            var gridT = new float[count * 2];
            const int side = TerrainChunk.VertsPerSide;
            const int grid = TerrainChunk.GridVertexCount;
            for (var i = 0; i < count; i++)
            {
                int gi, gj;
                if (i < grid)
                {
                    gi = i % side;
                    gj = i / side;
                }
                else
                {
                    var edge = (i - grid) / side;
                    var k = (i - grid) % side;
                    (gi, gj) = edge switch { 0 => (k, 0), 1 => (side - 1, k), 2 => (k, side - 1), _ => (0, k) };
                }
                gridT[i * 2] = gi / (float)(side - 1);
                gridT[i * 2 + 1] = gj / (float)(side - 1);
            }
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.TexUV2] = elevations;
            arrays[(int)Mesh.ArrayType.Custom0] = weights;
            arrays[(int)Mesh.ArrayType.Custom1] = tile;
            arrays[(int)Mesh.ArrayType.Custom2] = gridT;
            flags = TerrainShader.CustomFlags;
            if (wantBake)
            {
                var au = new float[grid];
                var av = new float[grid];
                var ae = new float[grid];
                var ac = new float[grid];
                var fam = new float[grid * 4];
                var til = new float[grid * 3];
                for (var i = 0; i < grid; i++)
                {
                    au[i] = (float)uvs[i].X;
                    av[i] = (float)uvs[i].Y;
                    ae[i] = (float)elevations[i].X;
                    ac[i] = (float)elevations[i].Y;
                    Array.Copy(weights, i * 4, fam, i * 4, 4);
                    Array.Copy(tile, i * 3, til, i * 3, 3);
                }
                bakeAttributes = new TerrainGroundBake.ChunkAttributes(au, av, ae, ac, fam, til);
            }
        }
        else
        {
            // Water chunks carry the tiling position for the wave noise (plan 326).
            var tile = new float[count * 3];
            var period = TerrainShadingRules.TilePeriodMetres;
            var originX = Mod(centre.X, period);
            var originY = Mod(centre.Y, period);
            var originZ = Mod(-centre.Z, period);
            for (var i = 0; i < count; i++)
            {
                tile[i * 3] = (float)(originX + data.PositionsLocal[i].X);
                tile[i * 3 + 1] = (float)(originY + data.PositionsLocal[i].Y);
                tile[i * 3 + 2] = (float)(originZ - data.PositionsLocal[i].Z);
            }
            arrays[(int)Mesh.ArrayType.Custom1] = tile;
            flags = WaterShader.CustomFlags;
        }
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = data.Triangles;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, flags);
        return mesh;
    }

    /// <summary>Plan 354 diagnostic: <c>PERIAPSIS_TERRAIN_NANCHECK=1</c> reports chunks with non-finite or zero normals, elevations or family weights.</summary>
    private static readonly bool NanCheck = System.Environment.GetEnvironmentVariable("PERIAPSIS_TERRAIN_NANCHECK") == "1";

    private static double Mod(double value, double period) => value - Math.Floor(value / period) * period;

    /// <summary>Stops the build workers. Nodes go with the scene.</summary>
    public void Dispose() => _scheduler.Dispose();
}
