// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Engine-free scheduling of terrain chunks (plan 058 block 2, moved out of the Unity renderer by plan 261 so the Unity and
/// Godot heads share it). Owns the <see cref="TerrainQuadtree"/>, the <see cref="TerrainBuildQueue"/>, which built chunks are
/// drawn, the LRU of built-but-undrawn meshes, request ordering, cancellation and skirt depth. The head supplies only what
/// is engine-specific, through four callbacks, and keeps its own scene objects.
/// <para>
/// What is drawn is chosen so the surface never has holes or overlaps while chunks are in flight: a leaf that is not ready is
/// covered by what already covers its area (its drawn descendants on a merge, its drawn parent on a split), and nothing is
/// drawn under a drawn ancestor.
/// </para>
/// </summary>
/// <typeparam name="TMesh">
/// The head's handle for one built chunk (its terrain mesh and, where the chunk dips below sea level, its water mesh). Held
/// from upload until <c>release</c> is called for it.
/// </typeparam>
public sealed class TerrainChunkScheduler<TMesh> : IDisposable where TMesh : class
{
    private readonly TerrainQuadtree _quadtree;
    private readonly TerrainBuildQueue _queue;
    private readonly double _bodyRadius;
    private readonly Func<TerrainBuildQueue.Result, TMesh?> _upload;
    private readonly Action<TMesh> _release;
    private readonly Action<TerrainQuadtreeKey, TMesh> _show;
    private readonly Action<TerrainQuadtreeKey, TMesh> _hide;

    // Drawn chunks. Everything built but not drawn sits in the memory LRU below.
    private readonly Dictionary<TerrainQuadtreeKey, TMesh> _active = new();
    private readonly Dictionary<TerrainQuadtreeKey, TMesh> _meshCache = new();
    private readonly LinkedList<TerrainQuadtreeKey> _cacheOrder = new();

    // Per-frame scratch, kept to avoid allocating every frame.
    private readonly HashSet<TerrainQuadtreeKey> _display = new();
    private readonly List<TerrainQuadtreeKey> _scratch = new();
    private readonly List<(double Distance, TerrainQuadtreeKey Key)> _requests = new();
    private readonly Stopwatch _stopwatch = new();

    /// <summary>Main-thread time per update for turning finished chunk data into meshes.</summary>
    public double UploadBudgetMs { get; set; } = 2.0;

    /// <summary>Most built-but-undrawn meshes kept; the oldest is released past this.</summary>
    public int MeshCacheCapacity { get; set; } = 512;

    public int ActiveChunkCount => _active.Count;
    public int CachedChunkCount => _meshCache.Count;
    public int PendingChunkCount => _queue.PendingCount;
    public int WorkerCount => _queue.WorkerCount;
    public int BackgroundJobCount => _queue.BackgroundCount;
    public int DiskHits { get; private set; }
    public int DiskMisses { get; private set; }
    public double LastUploadMs { get; private set; }
    public TerrainQuadtree Quadtree => _quadtree;
    public TerrainBuildQueue Queue => _queue;

    /// <summary>The keys drawn now, in no particular order.</summary>
    public IReadOnlyCollection<TerrainQuadtreeKey> DrawnKeys => _active.Keys;

    /// <summary>The keys of the cached (built, undrawn) meshes, oldest first.</summary>
    public IEnumerable<TerrainQuadtreeKey> CachedKeysOldestFirst => _cacheOrder;

    /// <param name="bodyRadius">Body radius in metres (for the quadtree's LOD decisions and the skirt depth).</param>
    /// <param name="elevationSampler">(lat, lon) → elevation in metres. Called from worker threads.</param>
    /// <param name="upload">Turns a finished build into the head's mesh handle, on the caller's thread; null drops the chunk.</param>
    /// <param name="release">The head frees the handle (it left the LRU, or was replaced).</param>
    /// <param name="show">A chunk starts being drawn.</param>
    /// <param name="hide">A chunk stops being drawn; its handle stays alive in the LRU.</param>
    /// <param name="displacementScale">Exaggeration multiplier.</param>
    /// <param name="maxLevel">Maximum quadtree depth.</param>
    /// <param name="buildWater">Build sea-level water for chunks that dip below 0 m.</param>
    /// <param name="diskCache">Elevation grids across sessions; null to always sample.</param>
    /// <param name="workerCount">Build threads; 0 = <see cref="TerrainBuildQueue.DefaultWorkerCount"/>.</param>
    /// <param name="waterMaxSagMetres">Plan 1499: the most a coarser water grid may sag under the sea sphere (0 keeps the full grid at every level).</param>
    public TerrainChunkScheduler(
        double bodyRadius,
        Func<double, double, double> elevationSampler,
        Func<TerrainBuildQueue.Result, TMesh?> upload,
        Action<TMesh> release,
        Action<TerrainQuadtreeKey, TMesh> show,
        Action<TerrainQuadtreeKey, TMesh> hide,
        double displacementScale = 1.0,
        int maxLevel = 13,
        bool buildWater = false,
        TerrainChunkCache? diskCache = null,
        int workerCount = 0,
        double waterMaxSagMetres = TerrainChunk.DefaultWaterSagMetres)
    {
        Guard.ThrowIfNull(upload);
        Guard.ThrowIfNull(release);
        Guard.ThrowIfNull(show);
        Guard.ThrowIfNull(hide);
        _bodyRadius = bodyRadius;
        _upload = upload;
        _release = release;
        _show = show;
        _hide = hide;

        _quadtree = new TerrainQuadtree(bodyRadius, maxLevel);
        _queue = new TerrainBuildQueue(
            workerCount > 0 ? workerCount : TerrainBuildQueue.DefaultWorkerCount,
            bodyRadius, elevationSampler, diskCache, displacementScale,
            key => SkirtDepthMetres(key, bodyRadius), buildWater, waterMaxSagMetres: waterMaxSagMetres);
    }

    /// <summary>
    /// Update the quadtree for the current camera position (body-fixed metres), queue missing chunks, upload finished
    /// ones, and choose what is drawn.
    /// </summary>
    public void Update(Vec3d cameraBodyFixedMetres, Vec3d? cameraForwardBodyFixed = null)
    {
        _quadtree.Update(cameraBodyFixedMetres);
        var leaves = _quadtree.Leaves;

        CancelUnwanted();
        RequestMissing(leaves, cameraBodyFixedMetres, cameraForwardBodyFixed);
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

    /// <summary>How many times its distance a chunk straight behind the camera counts when requests are ordered (1 straight ahead).</summary>
    public const double BehindWeight = 4.0;

    /// <summary>The request order key: the distance from the camera, times a weight from 1 (in the view direction) to <see cref="BehindWeight"/> (opposite it).</summary>
    public static double RequestScore(Vec3d cameraBody, Vec3d chunkCentre, Vec3d? forward)
    {
        var offset = chunkCentre - cameraBody;
        var distance = offset.Length;
        if (forward is not { } look || distance < 1e-6)
            return distance;
        var length = look.Length;
        if (length < 1e-9)
            return distance;
        var cosine = (offset.X * look.X + offset.Y * look.Y + offset.Z * look.Z) / (distance * length);
        return distance * (1.0 + (BehindWeight - 1.0) * 0.5 * (1.0 - System.Math.Clamp(cosine, -1.0, 1.0)));
    }

    /// <summary>
    /// Queue every leaf that has no mesh yet, the one the camera looks at first (plan 345): the order is the distance, weighted up to <see cref="BehindWeight"/> times for a chunk straight
    /// behind the camera. Only the order of the requests changes, never which chunks are wanted, so the coverage rule (no holes, no overlap) is untouched.
    /// </summary>
    private void RequestMissing(IReadOnlyCollection<TerrainQuadtreeKey> leaves, Vec3d cameraBody, Vec3d? forward)
    {
        _requests.Clear();
        foreach (var key in leaves)
        {
            if (HasMesh(key) || _queue.IsPending(key))
                continue;
            _requests.Add((RequestScore(cameraBody, _quadtree.NodeCentre(key), forward), key));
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

            var mesh = _upload(result);
            if (mesh != null)
                CacheMesh(result.Key, mesh);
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
            var mesh = _active[key];
            _active.Remove(key);
            _hide(key, mesh);
            CacheMesh(key, mesh);
        }

        foreach (var key in _display)
        {
            if (_active.ContainsKey(key) || !_meshCache.TryGetValue(key, out var mesh))
                continue;
            _meshCache.Remove(key);
            _cacheOrder.Remove(key);
            _active[key] = mesh;
            _show(key, mesh);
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

    /// <summary>Keep built meshes for reuse; release the oldest past the cap.</summary>
    private void CacheMesh(TerrainQuadtreeKey key, TMesh mesh)
    {
        if (_meshCache.TryGetValue(key, out var existing))
        {
            if (!ReferenceEquals(existing, mesh))
                _release(existing);
        }
        else
        {
            _cacheOrder.AddLast(key);
        }
        _meshCache[key] = mesh;

        while (_meshCache.Count > MeshCacheCapacity && _cacheOrder.First != null)
        {
            var oldest = _cacheOrder.First.Value;
            _cacheOrder.RemoveFirst();
            if (_meshCache.TryGetValue(oldest, out var evicted))
            {
                _meshCache.Remove(oldest);
                _release(evicted);
            }
        }
    }

    /// <summary>
    /// Skirt depth scaled to the node's edge length (plan 058: "about one edge length"), capped at 1 % of the body radius.
    /// Coarse chunks need deeper skirts to hide cracks from neighbours at different levels. Pure.
    /// </summary>
    public static double SkirtDepthMetres(TerrainQuadtreeKey key, double bodyRadiusMetres)
    {
        double edgeLen = 2.0 / (1 << key.Level);
        double arcLength = edgeLen * bodyRadiusMetres;
        return Math.Min(arcLength, bodyRadiusMetres * 0.01);
    }

    /// <summary>Stop the build workers. Meshes are left to the head's scene teardown.</summary>
    public void Dispose() => _queue.Dispose();

    /// <summary>
    /// Plan 345: gives every mesh back to the head (drawn ones are hidden first, then released) and stops the build workers: a body the camera has left for good frees its terrain. The
    /// scheduler is not usable afterwards.
    /// </summary>
    public void ReleaseAll()
    {
        _queue.Dispose();
        var released = new HashSet<TMesh>();
        foreach (var pair in _active.ToList())
        {
            _hide(pair.Key, pair.Value);
            if (released.Add(pair.Value))
                _release(pair.Value);
        }
        _active.Clear();
        foreach (var mesh in _meshCache.Values)
        {
            if (released.Add(mesh))
                _release(mesh);
        }
        _meshCache.Clear();
        _cacheOrder.Clear();
    }
}
