// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 367: a stall log a player can switch on and share. <c>-perf-log &lt;file&gt;</c> (or <c>PERIAPSIS_PERF_LOG=&lt;file&gt;</c>) writes one line for every frame that took longer than
/// <see cref="ThresholdMilliseconds"/> (50 ms): the frame's wall time, the work the main thread did in it that is instrumented (<see cref="Begin"/> scopes: prefab read, lock wait, texture decode
/// and upload, material, figure build, portrait build, viewport, warm-up step, press handlers; inclusive, so a nested scope counts in both), the part nothing accounts for (the engine's own
/// draw, first-use JIT and shader compilation are in it), and whether the background prefetch or the warm-up was running. Background-thread work is logged as its own lines (<c>bg</c>) with
/// start and end times, and presses and scene changes as <c>event</c> lines. Off, every call is a single static flag test.
/// </summary>
public static class PerfLog
{
    /// <summary>A frame longer than this is a stall and is logged.</summary>
    public const double ThresholdMilliseconds = 50.0;

    private static readonly object WriteGate = new();
    private static readonly Dictionary<string, (double Ms, int Calls)> Current = new();
    private static StreamWriter? _writer;
    private static int _mainThread = -1;
    private static long _origin;
    private static int _stalls;
    private static double _worst;
    private static readonly double[] _recent = new double[31];
    private static int _recentCount;
    private static int _slowSteady;

    /// <summary>True while a log is being written.</summary>
    public static bool On { get; private set; }

    /// <summary>Stalls logged so far.</summary>
    public static int Stalls => _stalls;

    /// <summary>The worst frame logged, in milliseconds.</summary>
    public static double WorstMilliseconds => _worst;

    /// <summary>What the line says about the scene (set by the boot flow: menu, hub, flight).</summary>
    public static string Scene { get; set; } = "boot";

    /// <summary>Starts writing to <paramref name="path"/> (the main thread calls it). A path that cannot be opened leaves the log off.</summary>
    public static void Start(string path)
    {
        if (On)
            return;
        try
        {
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            _writer = new StreamWriter(new FileStream(full, FileMode.Create, System.IO.FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Periapsis.Godot] perf log '{path}' cannot be opened: {ex.Message}");
            return;
        }
        _mainThread = System.Environment.CurrentManagedThreadId;
        _origin = Stopwatch.GetTimestamp();
        On = true;
        Line($"# perf log, stalls are frames over {ThresholdMilliseconds:0} ms; main thread {_mainThread}; build {(IsDebugBuild ? "Debug" : "Release")}; engine {Engine.GetVersionInfo()["string"]}");
    }

    /// <summary>True when this assembly was compiled without optimisations (the editor binary runs the Debug build unless told otherwise).</summary>
    public static bool IsDebugBuild
    {
        get
        {
#if DEBUG
            return true;
#else
            return false;
#endif
        }
    }

    private static double Now() => (Stopwatch.GetTimestamp() - _origin) * 1000.0 / Stopwatch.Frequency;

    private static void Line(string text)
    {
        lock (WriteGate)
            _writer?.WriteLine(text);
    }

    /// <summary>A note with a timestamp (a press, a scene change).</summary>
    public static void Event(string text)
    {
        if (On)
            Line($"{Now(),9:0.0} ms  event  [{Scene}] {text}");
    }

    /// <summary>Times a piece of work: <c>using (PerfLog.Begin("figure-build")) { ... }</c>. On the main thread it is added to the frame it ran in; on another thread it is logged as a <c>bg</c> line.</summary>
    public static Scope Begin(string phase) => On || Profiling ? new Scope(phase) : default;

    /// <summary>Plan 391: true while per-scope totals are being accumulated (<c>PERIAPSIS_FRAME_PROF=1</c>); the harness writes them as milliseconds per frame.</summary>
    public static bool Profiling => Periapsis.Sim.Diagnostics.FrameProfiler.Enabled;

    /// <summary>Plan 391: starts accumulating (the main thread calls it).</summary>
    public static void StartProfiling(bool allocations = false)
    {
        _mainThread = System.Environment.CurrentManagedThreadId;
        Periapsis.Sim.Diagnostics.FrameProfiler.Enable(allocations);
        if (double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_HITCH_MS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hitchMs) && hitchMs > 0)
            Periapsis.Sim.Diagnostics.FrameProfiler.HitchMs = hitchMs;
    }

    /// <summary>Plan 391: one harness frame is over (the first frames are dropped as warm-up).</summary>
    public static void ProfileFrame() => Periapsis.Sim.Diagnostics.FrameProfiler.EndFrame();

    /// <summary>Plan 391: milliseconds per frame and calls per frame of each scope since the warm-up.</summary>
    public static Dictionary<string, double[]> ProfileReportCumulative() => Periapsis.Sim.Diagnostics.FrameProfiler.ReportCumulative();

    public static List<string> ProfileHitches() => Periapsis.Sim.Diagnostics.FrameProfiler.Hitches;

    /// <summary>Plan 468: the frames that fired a stage with the scopes of the press (harness <c>profilePresses</c>).</summary>
    public static List<string> ProfilePresses() => Periapsis.Sim.Diagnostics.FrameProfiler.Presses;

    public static Dictionary<string, double[]> ProfileReport() => Periapsis.Sim.Diagnostics.FrameProfiler.Report();

    /// <summary>One timed piece of work.</summary>
    public readonly struct Scope : IDisposable
    {
        private readonly string? _phase;
        private readonly long _started;
        private readonly double _at;
        private readonly long _profileMark;

        internal Scope(string phase)
        {
            _phase = phase;
            _started = Stopwatch.GetTimestamp();
            _at = Now();
            _profileMark = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        }

        public void Dispose()
        {
            if (_phase is null)
                return;
            var ms = (Stopwatch.GetTimestamp() - _started) * 1000.0 / Stopwatch.Frequency;
            if (System.Environment.CurrentManagedThreadId == _mainThread)
            {
                if (On)
                {
                    Current.TryGetValue(_phase, out var entry);
                    Current[_phase] = (entry.Ms + ms, entry.Calls + 1);
                }
                if (Profiling && _profileMark != 0)
                    Periapsis.Sim.Diagnostics.FrameProfiler.Add(_phase, Periapsis.Sim.Diagnostics.FrameProfiler.ElapsedSince(_profileMark));
            }
            else if (ms >= 5.0)
            {
                Line($"{_at,9:0.0} ms  bg     {_phase} {ms:0} ms (thread {System.Environment.CurrentManagedThreadId})");
            }
        }
    }

    /// <summary>Closes the frame that just ended (called by <see cref="PerfLogNode"/> once per frame): logs it when it was a stall and starts a new one.</summary>
    internal static void EndFrame(double frameMs, string background)
    {
        // A machine whose ordinary frame is already over 50 ms (software rendering, a busy laptop) would log every frame: a stall is a frame over the threshold that is also well over the
        // recent ordinary frame (median of the last 31); the others are only counted.
        _recent[_recentCount++ % _recent.Length] = frameMs;
        var window = Math.Min(_recentCount, _recent.Length);
        var sorted = _recent.Take(window).OrderBy(x => x).ToArray();
        var median = sorted[window / 2];
        if (frameMs > ThresholdMilliseconds && frameMs <= 1.5 * median && _recentCount > 10)
            _slowSteady++;
        else if (frameMs > ThresholdMilliseconds)
        {
            _stalls++;
            _worst = Math.Max(_worst, frameMs);
            var text = new StringBuilder();
            text.Append($"{Now(),9:0.0} ms  STALL  [{Scene}] frame {frameMs:0} ms (ordinary {median:0})");
            double accounted = 0;
            foreach (var (name, (ms, calls)) in Current.OrderByDescending(p => p.Value.Ms))
            {
                text.Append($" | {name} {ms:0}ms{(calls > 1 ? $" x{calls}" : "")}");
                accounted = Math.Max(accounted, ms);
            }
            text.Append($" | largest-scope {accounted:0}ms, rest {Math.Max(0, frameMs - accounted):0}ms (draw, JIT, shader compile, other)");
            if (background.Length > 0)
                text.Append($" | running: {background}");
            Line(text.ToString());
        }
        Current.Clear();
    }

    /// <summary>The last line: totals.</summary>
    public static void Stop()
    {
        if (!On)
            return;
        Line($"# end: {_stalls} stall(s) over {ThresholdMilliseconds:0} ms and well over the ordinary frame, worst {_worst:0} ms; {_slowSteady} more frames over {ThresholdMilliseconds:0} ms were within 1.5 x the ordinary frame (a slow machine, not a stall)");
        On = false;
        lock (WriteGate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>Plan 367: the node that measures the frames for <see cref="PerfLog"/> (first in the tree's order so its delta spans a whole frame).</summary>
public sealed partial class PerfLogNode : Node
{
    private long _last;

    public PerfLogNode()
    {
        Name = "PerfLogNode";
        ProcessPriority = int.MinValue;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _Process(double delta)
    {
        var now = Stopwatch.GetTimestamp();
        if (_last != 0)
        {
            var ms = (now - _last) * 1000.0 / Stopwatch.Frequency;
            var running = new List<string>();
            if (CrewFigureLibrary.PrefetchBusy)
                running.Add("crew-prefetch");
            if (CrewWarmup.Busy)
                running.Add("crew-warmup");
            PerfLog.EndFrame(ms, string.Join(",", running));
        }
        _last = now;
    }

    public override void _ExitTree() => PerfLog.Stop();
}
