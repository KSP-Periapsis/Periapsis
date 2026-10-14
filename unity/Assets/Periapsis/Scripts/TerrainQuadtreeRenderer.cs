// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Geometry;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Renders terrain chunks from the quadtree LOD system (plan 058).
    /// <para>
    /// The quadtree operates in body-radius coordinates (metres), but meshes are built in the
    /// body's display mesh space (baseRadius=0.5) so the body transform's scale handles the
    /// conversion to display units. The camera position is passed in mesh space directly.
    /// </para>
    /// <para>
    /// Block 2: chunk data (disk load or sampling, then the mesh arrays) is built by a
    /// <see cref="TerrainBuildQueue"/> on worker threads; this class only turns finished results
    /// into Unity meshes, inside <see cref="UploadBudgetMs"/> per frame. What is drawn is chosen
    /// so the surface never has holes or overlaps while chunks are in flight: a leaf that is not
    /// ready is covered by what already covers its area (its displayed children on a merge, its
    /// displayed parent on a split), and nothing is drawn under a drawn ancestor.
    /// </para>
    /// </summary>
    public class TerrainQuadtreeRenderer : IDisposable
    {
        private readonly TerrainQuadtree _quadtree;
        private readonly TerrainBuildQueue _queue;
        private readonly double _bodyRadius;
        private readonly double _displayRadius;
        private readonly Transform _parent;
        private readonly Material _terrainMaterial;
        private readonly Material _waterMaterial;

        // Drawn chunks. Everything built but not drawn sits in the memory LRU below.
        private readonly Dictionary<TerrainQuadtreeKey, ChunkObject> _active = new();
        private readonly Stack<ChunkObject> _pool = new();
        private readonly Dictionary<TerrainQuadtreeKey, ChunkMeshes> _meshCache = new();
        private readonly LinkedList<TerrainQuadtreeKey> _cacheOrder = new();

        // Per-frame scratch, kept to avoid allocating every frame.
        private readonly HashSet<TerrainQuadtreeKey> _display = new();
        private readonly List<TerrainQuadtreeKey> _scratch = new();
        private readonly List<(double Distance, TerrainQuadtreeKey Key)> _requests = new();
        private readonly System.Diagnostics.Stopwatch _stopwatch = new();
        private bool _visible = true;

        /// <summary>Main-thread time per frame for turning finished chunk data into meshes.</summary>
        public double UploadBudgetMs { get; set; } = 2.0;
        public int MeshCacheCapacity { get; set; } = 512;

        public int ActiveChunkCount => _active.Count;
        public int PooledChunkCount => _pool.Count;
        public int PendingChunkCount => _queue.PendingCount;
        public int WorkerCount => _queue.WorkerCount;
        public int BackgroundJobCount => _queue.BackgroundCount;
        public int DiskHits { get; private set; }
        public int DiskMisses { get; private set; }
        public double LastUploadMs { get; private set; }
        public TerrainQuadtree Quadtree => _quadtree;
        public TerrainBuildQueue Queue => _queue;

        /// <param name="bodyRadius">Body radius in metres (for the quadtree's LOD decisions).</param>
        /// <param name="displayRadius">Body display radius in Unity units (for mesh building, typically 0.5).</param>
        /// <param name="parent">Parent transform (the body's spin transform).</param>
        /// <param name="terrainMaterial">Material for terrain chunks (typically BodyLOD).</param>
        /// <param name="elevationSampler">(lat, lon) → elevation in metres. Called from worker threads.</param>
        /// <param name="displacementScale">Exaggeration multiplier.</param>
        /// <param name="maxLevel">Maximum quadtree depth.</param>
        /// <param name="waterMaterial">Sea-level water for chunks that dip below 0 m; null for none.</param>
        /// <param name="diskCache">Elevation grids across sessions; null to always sample.</param>
        /// <param name="workerCount">Build threads; 0 = logical cores − 1 (one kept for the main thread).</param>
        public TerrainQuadtreeRenderer(
            double bodyRadius,
            double displayRadius,
            Transform parent,
            Material terrainMaterial,
            Func<double, double, double> elevationSampler,
            double displacementScale = 1.0,
            int maxLevel = 13,
            Material waterMaterial = null,
            TerrainChunkCache diskCache = null,
            int workerCount = 0)
        {
            _bodyRadius = bodyRadius;
            _displayRadius = displayRadius;
            _parent = parent;
            _terrainMaterial = terrainMaterial;
            _waterMaterial = waterMaterial;

            _quadtree = new TerrainQuadtree(bodyRadius, maxLevel);
            _queue = new TerrainBuildQueue(
                workerCount > 0 ? workerCount : TerrainBuildQueue.DefaultWorkerCount,
                bodyRadius, elevationSampler, diskCache, displacementScale,
                SkirtDepthForLevel, buildWater: waterMaterial != null);
        }

        /// <summary>
        /// Update the quadtree for the current camera position (in mesh space, where body
        /// radius = displayRadius), queue missing chunks, upload finished ones, and choose what
        /// is drawn.
        /// </summary>
        public void Update(Vector3 cameraPositionMeshSpace)
        {
            double scale = _bodyRadius / _displayRadius;
            var cameraBody = new Vec3d(
                cameraPositionMeshSpace.x * scale,
                cameraPositionMeshSpace.y * scale,
                cameraPositionMeshSpace.z * scale);

            _quadtree.Update(cameraBody);
            var leaves = _quadtree.Leaves;

            CancelUnwanted();
            RequestMissing(leaves, cameraBody);
            UploadFinished();
            ChooseDisplay(leaves);
            ApplyDisplay();
        }

        /// <summary>Drop queued builds for keys that are no longer leaves.</summary>
        private void CancelUnwanted()
        {
            _scratch.Clear();
            foreach (var key in _queue.PendingKeys)
                if (!_quadtree.IsLeaf(key))
                    _scratch.Add(key);
            foreach (var key in _scratch)
                _queue.Cancel(key);
        }

        /// <summary>Queue every leaf that has no mesh yet, nearest first.</summary>
        private void RequestMissing(IReadOnlyCollection<TerrainQuadtreeKey> leaves, Vec3d cameraBody)
        {
            _requests.Clear();
            foreach (var key in leaves)
            {
                if (HasMesh(key) || _queue.IsPending(key))
                    continue;
                _requests.Add(((cameraBody - _quadtree.NodeCentre(key)).Length, key));
            }
            if (_requests.Count == 0)
                return;
            _requests.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var (_, key) in _requests)
                _queue.Request(key);
        }

        /// <summary>Turn finished chunk data into meshes within the upload budget.</summary>
        private void UploadFinished()
        {
            _stopwatch.Restart();
            while (_stopwatch.Elapsed.TotalMilliseconds < UploadBudgetMs && _queue.TryDequeueResult(out var result))
            {
                _queue.Complete(result.Key);
                if (result.DiskHit) DiskHits++; else DiskMisses++;
                if (HasMesh(result.Key))
                    continue;

                var meshes = new ChunkMeshes { Terrain = BuildUnityMesh(result.Terrain) };
                if (result.Water.HasValue)
                    meshes.Water = BuildWaterMesh(result.Water.Value);
                CacheMesh(result.Key, meshes);
            }
            LastUploadMs = _stopwatch.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Decide which chunks to draw: each ready leaf; for a leaf not ready yet, whatever already
        /// covers it — drawn descendants (a merge in progress) or the nearest drawn ancestor (a
        /// split in progress), else the nearest built ancestor. Then drop anything under a drawn
        /// ancestor, so no area is drawn twice.
        /// </summary>
        private void ChooseDisplay(IReadOnlyCollection<TerrainQuadtreeKey> leaves)
        {
            _display.Clear();
            foreach (var leaf in leaves)
            {
                if (HasMesh(leaf))
                {
                    _display.Add(leaf);
                    continue;
                }

                bool keptDescendants = false;
                foreach (var key in _active.Keys)
                {
                    if (IsDescendant(key, leaf))
                    {
                        _display.Add(key);
                        keptDescendants = true;
                    }
                }
                if (keptDescendants)
                    continue;

                // A built-but-undrawn ancestor only from close by: a far coarser one (a face
                // root still in the memory cache) would hide every finished chunk under it.
                var cover = NearestAncestor(leaf, drawnOnly: true, maxUp: int.MaxValue)
                    ?? NearestAncestor(leaf, drawnOnly: false, maxUp: 2);
                if (cover.HasValue)
                    _display.Add(cover.Value);
                // else: nothing built covers this area yet (first frames only) — a brief hole.
            }

            _scratch.Clear();
            foreach (var key in _display)
                if (HasAncestorIn(key, _display))
                    _scratch.Add(key);
            foreach (var key in _scratch)
                _display.Remove(key);
        }

        /// <summary>Retire drawn chunks not in the display set to the memory cache; draw the rest.</summary>
        private void ApplyDisplay()
        {
            _scratch.Clear();
            foreach (var key in _active.Keys)
                if (!_display.Contains(key))
                    _scratch.Add(key);
            foreach (var key in _scratch)
            {
                var chunk = _active[key];
                _active.Remove(key);
                CacheMesh(key, new ChunkMeshes
                {
                    Terrain = chunk.MeshFilter.sharedMesh,
                    Water = chunk.WaterFilter != null ? chunk.WaterFilter.sharedMesh : null,
                });
                Assign(chunk, default);
                chunk.GameObject.SetActive(false);
                _pool.Push(chunk);
            }

            foreach (var key in _display)
            {
                if (_active.ContainsKey(key) || !_meshCache.TryGetValue(key, out var meshes))
                    continue;
                _meshCache.Remove(key);
                _cacheOrder.Remove(key);
                var chunk = GetOrCreateChunk();
                Assign(chunk, meshes);
                chunk.GameObject.SetActive(_visible);
                _active[key] = chunk;
            }
        }

        private bool HasMesh(TerrainQuadtreeKey key) => _active.ContainsKey(key) || _meshCache.ContainsKey(key);

        private TerrainQuadtreeKey? NearestAncestor(TerrainQuadtreeKey key, bool drawnOnly, int maxUp)
        {
            var k = key;
            for (int up = 0; up < maxUp && !k.IsRoot; up++)
            {
                k = k.Parent;
                if (drawnOnly ? _active.ContainsKey(k) : HasMesh(k))
                    return k;
            }
            return null;
        }

        private static bool IsDescendant(TerrainQuadtreeKey key, TerrainQuadtreeKey ancestor)
        {
            if (key.Face != ancestor.Face || key.Level <= ancestor.Level)
                return false;
            int shift = key.Level - ancestor.Level;
            return (key.X >> shift) == ancestor.X && (key.Y >> shift) == ancestor.Y;
        }

        private static bool HasAncestorIn(TerrainQuadtreeKey key, HashSet<TerrainQuadtreeKey> set)
        {
            var k = key;
            while (!k.IsRoot)
            {
                k = k.Parent;
                if (set.Contains(k))
                    return true;
            }
            return false;
        }

        /// <summary>Keep built meshes for reuse; evict the oldest past the cap.</summary>
        private void CacheMesh(TerrainQuadtreeKey key, ChunkMeshes meshes)
        {
            if (meshes.Terrain == null)
                return;
            if (_meshCache.TryGetValue(key, out var existing))
            {
                if (existing.Terrain != meshes.Terrain)
                    existing.Destroy();
            }
            else
            {
                _cacheOrder.AddLast(key);
            }
            _meshCache[key] = meshes;

            while (_meshCache.Count > MeshCacheCapacity && _cacheOrder.First != null)
            {
                var oldest = _cacheOrder.First.Value;
                _cacheOrder.RemoveFirst();
                if (_meshCache.TryGetValue(oldest, out var evicted))
                {
                    _meshCache.Remove(oldest);
                    evicted.Destroy();
                }
            }
        }

        private void Assign(ChunkObject chunk, ChunkMeshes meshes)
        {
            chunk.MeshFilter.sharedMesh = meshes.Terrain;
            if (chunk.WaterFilter == null)
                return;
            chunk.WaterFilter.sharedMesh = meshes.Water;
            bool hasWater = meshes.Water != null;
            if (chunk.WaterFilter.gameObject.activeSelf != hasWater)
                chunk.WaterFilter.gameObject.SetActive(hasWater);
        }

        /// <summary>
        /// Skirt depth scaled to the node's edge length (plan 058: "about one edge length").
        /// Coarse chunks need deeper skirts to hide cracks from neighbours at different levels.
        /// Called from worker threads; pure.
        /// </summary>
        private double SkirtDepthForLevel(TerrainQuadtreeKey key)
        {
            double edgeLen = 2.0 / (1 << key.Level);
            double arcLength = edgeLen * _bodyRadius;
            return Math.Min(arcLength, _bodyRadius * 0.01);
        }

        /// <summary>Hide all chunks (e.g. when switching away from the focused body).</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            foreach (var chunk in _active.Values)
                chunk.GameObject.SetActive(visible);
        }

        /// <summary>Stop the build workers. Meshes are left to the scene teardown.</summary>
        public void Dispose() => _queue.Dispose();

        private ChunkObject GetOrCreateChunk()
        {
            if (_pool.Count > 0)
                return _pool.Pop();

            var go = new GameObject("TerrainChunk", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_parent, worldPositionStays: false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.layer = _parent.gameObject.layer;

            var mf = go.GetComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _terrainMaterial;
            // Terrain chunks cast and receive the sun shadow (plan 113); water stays off.
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            MeshFilter waterFilter = null;
            if (_waterMaterial != null)
            {
                var water = new GameObject("TerrainChunkWater", typeof(MeshFilter), typeof(MeshRenderer));
                water.transform.SetParent(go.transform, worldPositionStays: false);
                water.layer = go.layer;
                var wr = water.GetComponent<MeshRenderer>();
                wr.sharedMaterial = _waterMaterial;
                wr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                wr.receiveShadows = false;
                waterFilter = water.GetComponent<MeshFilter>();
                water.SetActive(false);
            }

            return new ChunkObject { GameObject = go, MeshFilter = mf, WaterFilter = waterFilter };
        }

        /// <summary>
        /// Build a Unity mesh from chunk data. Positions are converted from body-radius
        /// coordinates (metres, chunk-local) to display mesh space (baseRadius=0.5).
        /// The chunk centre offset is baked into the vertex positions so the GameObject
        /// can stay at the origin.
        /// </summary>
        private Mesh BuildUnityMesh(TerrainChunk.MeshData data)
        {
            double displayScale = _displayRadius / _bodyRadius;
            var centre = data.CentreWorld;
            int count = data.PositionsLocal.Length;

            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var uvs = new Vector2[count];
            var uv2s = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var v = new Vector3(
                    (float)((centre.X + data.PositionsLocal[i].X) * displayScale),
                    (float)((centre.Y + data.PositionsLocal[i].Y) * displayScale),
                    (float)((centre.Z + data.PositionsLocal[i].Z) * displayScale));
                vertices[i] = v;

                // Radial normals (direction from body centre).
                var n = v.normalized;
                normals[i] = n;

                // Analytic tangents (east direction). RecalculateTangents breaks on the skirts,
                // whose UVs are copies of the edge row (zero UV area), and gives each chunk its
                // own tangents, so neighbours disagree along shared edges and shade as dark lines.
                var east = Vector3.Cross(Vector3.up, n);
                if (east.sqrMagnitude < 1e-10f)
                    east = Vector3.Cross(Vector3.forward, n);
                east.Normalize();
                tangents[i] = new Vector4(east.x, east.y, east.z, 1f);

                uvs[i] = new Vector2((float)data.Uvs[i].U, (float)data.Uvs[i].V);
                uv2s[i] = new Vector2((float)data.ElevationsMetres[i], 0f);
            }

            var mesh = new Mesh { name = "TerrainChunk" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.triangles = data.Triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Water mesh: positions (display mesh space) and radial normals only — the
        /// Water shader reads nothing else.</summary>
        private Mesh BuildWaterMesh(TerrainChunk.MeshData data)
        {
            double displayScale = _displayRadius / _bodyRadius;
            var centre = data.CentreWorld;
            var vertices = new Vector3[data.PositionsLocal.Length];
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = new Vector3(
                    (float)((centre.X + data.PositionsLocal[i].X) * displayScale),
                    (float)((centre.Y + data.PositionsLocal[i].Y) * displayScale),
                    (float)((centre.Z + data.PositionsLocal[i].Z) * displayScale));
                normals[i] = vertices[i].normalized;
            }

            var mesh = new Mesh { name = "TerrainChunkWater" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = data.Triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private struct ChunkObject
        {
            public GameObject GameObject;
            public MeshFilter MeshFilter;
            public MeshFilter WaterFilter;
        }

        private struct ChunkMeshes
        {
            public Mesh Terrain;
            public Mesh Water;

            public void Destroy()
            {
                if (Terrain != null) UnityEngine.Object.Destroy(Terrain);
                if (Water != null) UnityEngine.Object.Destroy(Water);
            }
        }
    }
}
