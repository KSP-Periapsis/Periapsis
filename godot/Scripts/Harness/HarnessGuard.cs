// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Godot;
using Periapsis.Sim.Diagnostics;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1858: a flight harness run always leaves its JSON. A run that ends without its report (the window or console asked to close, the process
/// exiting from managed code, an unhandled exception on any thread, a flight that did not load, a harness frame that threw, or no frame for
/// <see cref="StallAbortSeconds"/>) writes <c>harness-&lt;scenario&gt;.json</c> with <c>"aborted": true</c> and the reason, so the agent or the owner
/// reads what the run was in instead of a silent exit 0. The stall watchdog logs (once per stall) the phase the frame loop last marked after
/// <see cref="StallLogSeconds"/>. A managed thread's stack cannot be read from another thread in-process, so the phase marks are the breadcrumbs:
/// <see cref="Mark"/> names the step the frame loop is in, and the modhost's own watchdog (<c>PERIAPSIS_MODHOST_WATCHDOG</c>) names a stuck mod message.
/// </summary>
public static class HarnessGuard
{
    /// <summary>No harness frame for this long is logged with the phase the frame loop last marked (a diagnostic only).</summary>
    public static readonly double StallLogSeconds = LimitFromEnvironment("PERIAPSIS_HARNESS_STALL_LOG", 30.0);

    /// <summary>No harness frame for this long ends the run: the partial report is written and the process exits with 1.</summary>
    public static readonly double StallAbortSeconds = LimitFromEnvironment("PERIAPSIS_HARNESS_STALL_ABORT", 300.0);

    private static readonly object Gate = new();
    private static string? _scenario;
    private static string? _jsonPath;
    private static bool _written;
    private static bool _hooked;
    private static Thread? _watch;
    private static long _lastBeat;
    private static int _frames;
    private static double _simSeconds;
    private static volatile string _phase = "load";

    /// <summary>Names the harness run before its first frame: the JSON path it will write if it ends without a report.</summary>
    public static void Arm(string scenario, string jsonPath)
    {
        lock (Gate)
        {
            _scenario = scenario;
            _jsonPath = jsonPath;
            _written = false;
        }
        if (_hooked)
            return;
        _hooked = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Abort("process exit before the report");
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Abort("unhandled exception on thread " + ThreadName() + ": " + Describe(args.ExceptionObject));
    }

    /// <summary>One harness frame has started: the stall clock restarts from it.</summary>
    public static void Beat(double simSeconds)
    {
        _simSeconds = simSeconds;
        _phase = "frame start";
        Interlocked.Increment(ref _frames);
        Volatile.Write(ref _lastBeat, Stopwatch.GetTimestamp());
        if (_watch is null)
        {
            _watch = new Thread(Watch) { IsBackground = true, Name = "harness-watchdog" };
            _watch.Start();
        }
    }

    /// <summary>The step of the frame loop now running, for the stall log.</summary>
    public static void Mark(string phase) => _phase = phase;

    /// <summary>The report was written: nothing is left to write for this run.</summary>
    public static void Reported()
    {
        lock (Gate)
            _written = true;
    }

    /// <summary>
    /// Writes the partial report with <paramref name="reason"/> unless the real one is written or the run is not armed. Safe from any thread and
    /// never throws: it only touches the file system and the plain fields above (no scene access).
    /// </summary>
    public static void Abort(string reason)
    {
        string path;
        string? scenario;
        lock (Gate)
        {
            if (_written || _jsonPath is null)
                return;
            _written = true;
            path = _jsonPath;
            scenario = _scenario;
        }
        try
        {
            var last = Volatile.Read(ref _lastBeat);
            var report = new JsonObject
            {
                ["version"] = BuildInfo.Display,
                ["scenario"] = scenario,
                ["aborted"] = true,
                ["reason"] = reason,
                ["phase"] = _phase,
                ["frames"] = Volatile.Read(ref _frames),
                ["simSeconds"] = Math.Round(_simSeconds, 3),
                ["secondsSinceLastFrame"] = last == 0 ? null : Math.Round(SecondsSince(last), 1),
            };
            File.WriteAllText(path, report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            GD.Print($"[Periapsis.Godot] harness ended without its report ({reason}); partial report written: {path}");
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] harness could not write its partial report ({reason}): {ex.Message}");
        }
    }

    private static void Watch()
    {
        long loggedBeat = 0;
        while (true)
        {
            Thread.Sleep(1000);
            lock (Gate)
            {
                if (_written)
                    return;
            }
            var beat = Volatile.Read(ref _lastBeat);
            if (beat == 0)
                continue;
            var idle = SecondsSince(beat);
            if (idle > StallLogSeconds && beat != loggedBeat)
            {
                loggedBeat = beat;
                GD.Print(FormattableString.Invariant($"[Periapsis.Godot] harness stalled: no frame for {idle:F0} s at sim {_simSeconds:F2} s, frame {Volatile.Read(ref _frames)}; ")
                    + $"the frame loop last marked '{_phase}'");
            }
            if (idle > StallAbortSeconds)
            {
                Abort(FormattableString.Invariant($"no harness frame for {idle:F0} s; the frame loop last marked '{_phase}'"));
                System.Environment.Exit(1);
            }
        }
    }

    private static double SecondsSince(long timestamp) => (Stopwatch.GetTimestamp() - timestamp) / (double)Stopwatch.Frequency;

    private static string ThreadName() => Thread.CurrentThread.Name ?? "an unnamed thread";

    private static string Describe(object? error)
    {
        var text = error is Exception ex ? ex.GetType().Name + ": " + ex.Message : error?.ToString() ?? "null";
        return text.Length > 300 ? text.Substring(0, 300) : text;
    }

    private static double LimitFromEnvironment(string name, double fallback) =>
        double.TryParse(System.Environment.GetEnvironmentVariable(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : fallback;
}
