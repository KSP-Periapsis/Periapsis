// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Godot;
using Periapsis.Data.Geometry;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 372: bakes each body's relief maps (<see cref="ReliefMapRules"/>) on one background thread, one body at a time, the first time the body is wanted, and hands the finished
/// pixels back to the main thread, which makes the textures (<see cref="TryTake"/>). Cached for the run: a body is baked once.
/// </summary>
public sealed class ReliefLibrary
{
    /// <summary>The textures of one body and what the bake measured (written to the log and the harness's JSON).</summary>
    public sealed record Maps(ImageTexture Slope, ImageTexture HorizonA, ImageTexture HorizonB, double BakeMilliseconds, double TextureMilliseconds,
        double MaxElevationMetres, double MaxElevationLatitudeDegrees, double MaxElevationLongitudeDegrees, double MaxSlope, double MeanHorizonDegrees, long Bytes);

    private sealed class Job
    {
        public int BodyId;
        public Func<double, double, double> Elevation = null!;
        public double Radius;
        public bool Ocean;
        public volatile ReliefMapRules.Bake? Bake;
        public Image? Slope;
        public Image? HorizonA;
        public Image? HorizonB;
        public double BakeMs;
        public double ImageMs;
    }

    private readonly Action<string> _log;
    private readonly BlockingCollection<Job> _queue = new();
    private readonly ConcurrentDictionary<int, Job> _jobs = new();
    private readonly HashSet<int> _taken = new();
    private Thread? _worker;

    public ReliefLibrary(Action<string> log) => _log = log;

    /// <summary>True once the body has been asked for.</summary>
    public bool Requested(int bodyId) => _jobs.ContainsKey(bodyId);

    public void Request(int bodyId, Func<double, double, double> elevation, double radiusMetres, bool seaIsFlat)
    {
        if (_stop)
            return;
        var job = new Job { BodyId = bodyId, Elevation = elevation, Radius = radiusMetres, Ocean = seaIsFlat };
        if (!_jobs.TryAdd(bodyId, job))
            return;
        if (_worker is null)
        {
            _worker = new Thread(Work) { IsBackground = true, Name = "ReliefBake", Priority = ThreadPriority.BelowNormal };
            _worker.Start();
        }
        _queue.Add(job);
    }

    private volatile bool _stop;

    /// <summary>
    /// Plan 431: stops the bake thread and waits for the job it is on (a few seconds at most). The worker makes Godot <c>Image</c> objects, so it must not still be running when the engine tears
    /// down (a harness run that quit while the later bodies were baking crashed at exit with a segfault inside <c>Image.CreateFromData</c>), nor outlive a flight the player leaves.
    /// </summary>
    public void Stop()
    {
        _stop = true;
        _queue.CompleteAdding();
        _worker?.Join(TimeSpan.FromSeconds(15));
    }

    private void Work()
    {
        foreach (var job in _queue.GetConsumingEnumerable())
        {
            if (_stop)
                break;
            var clock = Stopwatch.StartNew();
            try
            {
                var bake = ReliefMapRules.Compute(job.Elevation, job.Radius, job.Ocean);
                job.BakeMs = clock.Elapsed.TotalMilliseconds;
                if (_stop)
                    break;
                // The images (half-float packing and the mip chains) are made here too; the main thread only uploads them.
                clock.Restart();
                job.Slope = MakeSlope(bake);
                job.HorizonA = MakeHorizon(bake.HorizonA, bake.HorizonWidthTexels, bake.HorizonHeightTexels);
                job.HorizonB = MakeHorizon(bake.HorizonB, bake.HorizonWidthTexels, bake.HorizonHeightTexels);
                job.ImageMs = clock.Elapsed.TotalMilliseconds;
                job.Bake = bake;
            }
            catch (Exception e)
            {
                _log($"[Periapsis.Godot] relief bake for body {job.BodyId} failed: {e.Message}");
            }
        }
    }

    /// <summary>The finished maps of a body (once; null while the bake runs, after it was taken, or if it failed). Call on the main thread.</summary>
    public Maps? TryTake(int bodyId)
    {
        if (!_jobs.TryGetValue(bodyId, out var job) || job.Bake is not { } bake || _taken.Contains(bodyId))
            return null;
        _taken.Add(bodyId);
        var clock = Stopwatch.StartNew();
        var slope = job.Slope!;
        var a = job.HorizonA!;
        var b = job.HorizonB!;
        var bytes = (long)slope.GetWidth() * slope.GetHeight() * 4 * 4 / 3 + 2L * a.GetWidth() * a.GetHeight() * 4 * 4 / 3;
        var maps = new Maps(ImageTexture.CreateFromImage(slope), ImageTexture.CreateFromImage(a), ImageTexture.CreateFromImage(b), job.BakeMs + job.ImageMs, clock.Elapsed.TotalMilliseconds,
            bake.MaxElevationMetres, bake.MaxElevationLatitudeRadians * 180.0 / Math.PI, bake.MaxElevationLongitudeRadians * 180.0 / Math.PI, bake.MaxSlope,
            bake.MeanHorizonRadians * 180.0 / Math.PI, bytes);
        job.Bake = null;
        job.Slope = job.HorizonA = job.HorizonB = null;
        return maps;
    }

    private static Image MakeSlope(ReliefMapRules.Bake bake)
    {
        var w = bake.SlopeWidthTexels;
        var h = bake.SlopeHeightTexels;
        var data = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            BitConverter.TryWriteBytes(new Span<byte>(data, i * 4, 2), (Half)bake.SlopeEast[i]);
            BitConverter.TryWriteBytes(new Span<byte>(data, i * 4 + 2, 2), (Half)bake.SlopeNorth[i]);
        }
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgh, data);
        image.GenerateMipmaps();
        return image;
    }

    private static Image MakeHorizon(byte[] rgba, int w, int h)
    {
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, rgba);
        image.GenerateMipmaps();
        return image;
    }
}
