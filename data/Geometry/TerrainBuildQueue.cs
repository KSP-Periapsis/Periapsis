// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Builds terrain chunk mesh data on worker threads (plan 058 Block 2). Engine-agnostic: the
/// output is <see cref="TerrainChunk.MeshData"/>; turning it into engine meshes stays on the
/// caller's (main) thread.
/// <para>
/// <b>Urgent</b> jobs are chunk requests for the current view, run by the worker pool: each loads its
/// elevations from <see cref="TerrainChunkCache"/> or samples them (writing them back), then builds the
/// terrain mesh and, where the chunk dips below sea level, its water. <b>Background</b> jobs (the
/// coarse-level pre-bake) run on <b>one</b> extra thread at the lowest priority, which also stands
/// aside while any urgent job is queued.
/// <para>
/// CORRECTION: background jobs first shared the whole pool. A cold-cache launch then ran 15 threads of
/// sampling and small-file writes at once and the game rendered 4 frames in ~100 s (measured with
/// the harness, 2026-09-28). One thread bakes levels 0–5 in about 35 s, which is plenty for work
/// nobody is waiting on.
/// </para>
/// </para>
/// <para>
/// A request stays pending until the caller drains its result and calls <see cref="Complete"/>,
/// so it is never requested twice. <see cref="Cancel"/> drops a pending key; a worker that has
/// not started it skips it, and one that already finished still delivers it (useful as cache).
/// The sampler must be safe to call from several threads.
/// </para>
/// </summary>
public sealed class TerrainBuildQueue : IDisposable
{
    public readonly struct Result
    {
        public TerrainQuadtreeKey Key { get; }
        public TerrainChunk.MeshData Terrain { get; }
        public TerrainChunk.MeshData? Water { get; }
        public bool DiskHit { get; }

        public Result(TerrainQuadtreeKey key, TerrainChunk.MeshData terrain, TerrainChunk.MeshData? water, bool diskHit)
        {
            Key = key;
            Terrain = terrain;
            Water = water;
            DiskHit = diskHit;
        }
    }

    private readonly double _bodyRadius;
    private readonly Func<double, double, double> _sampler;
    private readonly TerrainChunkCache? _cache;
    private readonly double _displacementScale;
    private readonly Func<TerrainQuadtreeKey, double> _skirtDepth;
    private readonly bool _buildWater;
    private readonly double _waterMaxSag;

    private readonly ConcurrentDictionary<TerrainQuadtreeKey, byte> _pending = new();
    private readonly ConcurrentQueue<TerrainQuadtreeKey> _urgent = new();
    private readonly ConcurrentQueue<Action> _background = new();
    private readonly ConcurrentQueue<Result> _results = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread[] _workers;
    private readonly Thread _backgroundThread;
    private readonly SemaphoreSlim _backgroundSignal = new(0);
    private int _backgroundCount;
    private int _busy;

    public int WorkerCount => _workers.Length;
    public int PendingCount => _pending.Count;
    public int BackgroundCount => Volatile.Read(ref _backgroundCount);
    /// <summary>True when no job is queued or running and no result is waiting.</summary>
    public bool IsIdle => _pending.IsEmpty && BackgroundCount == 0 && Volatile.Read(ref _busy) == 0 && _results.IsEmpty;
    /// <summary>Last exception a job threw (the job is dropped, its key un-pended so it can be retried).</summary>
    public Exception? LastError { get; private set; }

    public void ClearLastError() => LastError = null;

    /// <summary>View-worker count such that the pool plus the one background thread leave a logical
    /// core for the caller's thread: cores − 2, at least 1.</summary>
    public static int DefaultWorkerCount => Math.Max(1, Environment.ProcessorCount - 2);

    public TerrainBuildQueue(
        int workerCount,
        double bodyRadiusMetres,
        Func<double, double, double> elevationMetresSampler,
        TerrainChunkCache? cache,
        double displacementScale,
        Func<TerrainQuadtreeKey, double> skirtDepthMetres,
        bool buildWater,
        ThreadPriority priority = ThreadPriority.BelowNormal,
        double waterMaxSagMetres = TerrainChunk.DefaultWaterSagMetres)
    {
        if (workerCount < 1)
            throw new ArgumentOutOfRangeException(nameof(workerCount), "must be at least 1");
        if (bodyRadiusMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadiusMetres), "must be positive");
        Guard.ThrowIfNull(elevationMetresSampler);
        Guard.ThrowIfNull(skirtDepthMetres);

        _bodyRadius = bodyRadiusMetres;
        _sampler = elevationMetresSampler;
        _cache = cache;
        _displacementScale = displacementScale;
        _skirtDepth = skirtDepthMetres;
        _buildWater = buildWater;
        _waterMaxSag = waterMaxSagMetres;

        _workers = new Thread[workerCount];
        for (int i = 0; i < workerCount; i++)
        {
            _workers[i] = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Priority = priority,
                Name = $"TerrainBuild{i}",
            };
            _workers[i].Start();
        }

        _backgroundThread = new Thread(BackgroundLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.Lowest,
            Name = "TerrainPrebake",
        };
        _backgroundThread.Start();
    }

    public bool IsPending(TerrainQuadtreeKey key) => _pending.ContainsKey(key);

    /// <summary>Snapshot of pending keys (for cancelling ones the view no longer wants).</summary>
    public ICollection<TerrainQuadtreeKey> PendingKeys => _pending.Keys;

    /// <summary>Queue a chunk build. False when it is already pending.</summary>
    public bool Request(TerrainQuadtreeKey key)
    {
        if (!_pending.TryAdd(key, 0))
            return false;
        _urgent.Enqueue(key);
        _signal.Release();
        return true;
    }

    public void Cancel(TerrainQuadtreeKey key) => _pending.TryRemove(key, out _);

    /// <summary>Call once a drained result has been consumed.</summary>
    public void Complete(TerrainQuadtreeKey key) => _pending.TryRemove(key, out _);

    public bool TryDequeueResult(out Result result) => _results.TryDequeue(out result);

    /// <summary>Queue low-priority work for the single background thread, which runs it only
    /// while no urgent request is queued.</summary>
    public void EnqueueBackground(Action job)
    {
        Guard.ThrowIfNull(job);
        Interlocked.Increment(ref _backgroundCount);
        _background.Enqueue(job);
        _backgroundSignal.Release();
    }

    /// <summary>Queue the pre-bake of every chunk up to <paramref name="maxLevel"/> not yet in
    /// the disk cache, as background jobs. Returns the number queued.</summary>
    public int EnqueuePrebake(int maxLevel, Action<int>? onChunkGenerated = null)
    {
        if (_cache == null)
            return 0;
        var cache = _cache;
        int queued = 0;
        for (int level = 0; level <= maxLevel; level++)
        {
            int n = 1 << level;
            for (int face = 0; face < 6; face++)
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var key = new TerrainQuadtreeKey(face, level, x, y);
                if (cache.Contains(key))
                    continue;
                EnqueueBackground(() =>
                {
                    if (cache.Contains(key))
                        return;
                    cache.Store(key, TerrainChunk.SampleGrid(key, _sampler));
                    onChunkGenerated?.Invoke(1);
                });
                queued++;
            }
        }
        return queued;
    }

    /// <summary>Build one chunk synchronously — the work a worker does for a request.</summary>
    public Result BuildNow(TerrainQuadtreeKey key)
    {
        bool diskHit = false;
        double[] grid;
        if (_cache != null && _cache.TryLoad(key, out var cached))
        {
            grid = cached;
            diskHit = true;
        }
        else
        {
            grid = TerrainChunk.SampleGrid(key, _sampler);
            _cache?.Store(key, grid);
        }

        // The ground one step outside the edges (136 samples): an edge vertex's normal is then a central difference that the chunk across the edge also gets.
        var terrain = TerrainChunk.Build(key, _bodyRadius, grid, _displacementScale, _skirtDepth(key),
            edgeRingElevationsMetres: TerrainChunk.SampleEdgeRing(key, _sampler));
        TerrainChunk.MeshData? water = _buildWater && terrain.MinElevationMetres < 0.0
            ? TerrainChunk.GenerateWater(key, _bodyRadius, _waterMaxSag)
            : null;
        return new Result(key, terrain, water, diskHit);
    }

    private void WorkerLoop()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                _signal.Wait(token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Interlocked.Increment(ref _busy);
            try
            {
                if (_urgent.TryDequeue(out var key))
                {
                    if (!_pending.ContainsKey(key))
                        continue; // cancelled before it started
                    try
                    {
                        _results.Enqueue(BuildNow(key));
                    }
                    catch (Exception ex)
                    {
                        LastError = ex;
                        _pending.TryRemove(key, out _);
                    }
                }
            }
            finally
            {
                Interlocked.Decrement(ref _busy);
            }
        }
    }

    private void BackgroundLoop()
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                _backgroundSignal.Wait(token);
                // Stand aside while the view is waiting on chunks.
                while (!_urgent.IsEmpty)
                    token.WaitHandle.WaitOne(2);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            if (token.IsCancellationRequested || !_background.TryDequeue(out var job))
                continue;

            Interlocked.Increment(ref _busy);
            try
            {
                job();
            }
            catch (Exception ex)
            {
                LastError = ex;
            }
            finally
            {
                Interlocked.Decrement(ref _backgroundCount);
                Interlocked.Decrement(ref _busy);
            }
        }
    }

    /// <summary>Stop the workers. Jobs already running finish; queued ones are dropped.</summary>
    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
            return;
        _stop.Cancel();
        foreach (var w in _workers)
            w.Join(TimeSpan.FromSeconds(2));
        _backgroundThread.Join(TimeSpan.FromSeconds(2));
        _stop.Dispose();
        _signal.Dispose();
        _backgroundSignal.Dispose();
    }
}
