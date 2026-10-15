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
    /// Plan 261: the engine-free half (quadtree, build queue, what is drawn, the memory LRU, request order, skirt depth)
    /// lives in <see cref="TerrainChunkScheduler{TMesh}"/>, shared with the Godot head. This class keeps what is Unity's:
    /// turning finished chunk data into Unity meshes (inside <see cref="UploadBudgetMs"/> per frame), the chunk
    /// GameObject pool, and visibility.
    /// </para>
    /// </summary>
    public class TerrainQuadtreeRenderer : IDisposable
    {
        private readonly TerrainChunkScheduler<ChunkMeshes> _scheduler;
        private readonly double _bodyRadius;
        private readonly double _displayRadius;
        private readonly Transform _parent;
        private readonly Material _terrainMaterial;
        private readonly Material _waterMaterial;

        // Drawn chunk objects; the scheduler decides which keys are drawn and keeps their meshes.
        private readonly Dictionary<TerrainQuadtreeKey, ChunkObject> _active = new();
        private readonly Stack<ChunkObject> _pool = new();
        private bool _visible = true;

        /// <summary>Main-thread time per frame for turning finished chunk data into meshes.</summary>
        public double UploadBudgetMs { get => _scheduler.UploadBudgetMs; set => _scheduler.UploadBudgetMs = value; }
        public int MeshCacheCapacity { get => _scheduler.MeshCacheCapacity; set => _scheduler.MeshCacheCapacity = value; }

        public int ActiveChunkCount => _scheduler.ActiveChunkCount;
        public int PooledChunkCount => _pool.Count;
        public int PendingChunkCount => _scheduler.PendingChunkCount;
        public int WorkerCount => _scheduler.WorkerCount;
        public int BackgroundJobCount => _scheduler.BackgroundJobCount;
        public int DiskHits => _scheduler.DiskHits;
        public int DiskMisses => _scheduler.DiskMisses;
        public double LastUploadMs => _scheduler.LastUploadMs;
        public TerrainQuadtree Quadtree => _scheduler.Quadtree;
        public TerrainBuildQueue Queue => _scheduler.Queue;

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

            _scheduler = new TerrainChunkScheduler<ChunkMeshes>(
                bodyRadius, elevationSampler,
                upload: UploadChunk,
                release: meshes => meshes.Destroy(),
                show: ShowChunk,
                hide: HideChunk,
                displacementScale: displacementScale,
                maxLevel: maxLevel,
                buildWater: waterMaterial != null,
                diskCache: diskCache,
                workerCount: workerCount);
        }

        /// <summary>
        /// Update the quadtree for the current camera position (in mesh space, where body
        /// radius = displayRadius), queue missing chunks, upload finished ones, and choose what
        /// is drawn.
        /// </summary>
        public void Update(Vector3 cameraPositionMeshSpace)
        {
            double scale = _bodyRadius / _displayRadius;
            _scheduler.Update(new Vec3d(
                cameraPositionMeshSpace.x * scale,
                cameraPositionMeshSpace.y * scale,
                cameraPositionMeshSpace.z * scale));
        }

        /// <summary>Scheduler callback: a finished build becomes Unity meshes.</summary>
        private ChunkMeshes UploadChunk(TerrainBuildQueue.Result result)
        {
            var meshes = new ChunkMeshes { Terrain = BuildUnityMesh(result.Terrain) };
            if (result.Water.HasValue)
                meshes.Water = BuildWaterMesh(result.Water.Value);
            return meshes;
        }

        /// <summary>Scheduler callback: draw a chunk (a pooled object gets its meshes).</summary>
        private void ShowChunk(TerrainQuadtreeKey key, ChunkMeshes meshes)
        {
            var chunk = GetOrCreateChunk();
            Assign(chunk, meshes);
            chunk.GameObject.SetActive(_visible);
            _active[key] = chunk;
        }

        /// <summary>Scheduler callback: stop drawing a chunk; its meshes stay in the scheduler's LRU.</summary>
        private void HideChunk(TerrainQuadtreeKey key, ChunkMeshes meshes)
        {
            var chunk = _active[key];
            _active.Remove(key);
            Assign(chunk, null);
            chunk.GameObject.SetActive(false);
            _pool.Push(chunk);
        }

        private void Assign(ChunkObject chunk, ChunkMeshes meshes)
        {
            chunk.MeshFilter.sharedMesh = meshes?.Terrain;
            if (chunk.WaterFilter == null)
                return;
            chunk.WaterFilter.sharedMesh = meshes?.Water;
            bool hasWater = meshes?.Water != null;
            if (chunk.WaterFilter.gameObject.activeSelf != hasWater)
                chunk.WaterFilter.gameObject.SetActive(hasWater);
        }

        /// <summary>Hide all chunks (e.g. when switching away from the focused body).</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            foreach (var chunk in _active.Values)
                chunk.GameObject.SetActive(visible);
        }

        /// <summary>Stop the build workers. Meshes are left to the scene teardown.</summary>
        public void Dispose() => _scheduler.Dispose();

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

        private sealed class ChunkMeshes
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
