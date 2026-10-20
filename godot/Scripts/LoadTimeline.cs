// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 420: the wall-clock record of one load (a saved game, a new game's hub, a launch, the editor): when it started, which step each moment belonged to, when the scene was ready to use,
/// and how long the longest frame was in between (a load that stops the window shows as one long frame). It is written whether or not the loading screen is shown, so a load can be timed with
/// the screen off (<c>PERIAPSIS_LOADING=off</c>, the behaviour before plan 420) and on. Main thread only. One summary line is logged when the scene is ready:
/// <c>[Periapsis.Godot] load 'title': ready in 4210 ms; longest frame 380 ms; steps: reading the save 40, ...</c>.
/// </summary>
public static class LoadTimeline
{
    private static readonly List<(string Text, double Ms)> Closed = new();
    private static readonly Stopwatch Clock = new();
    private static string _title = "";
    private static string _current = "";
    private static double _currentStartedMs;
    private static double _longestFrameMs;
    private static int _framesOver100;
    private static int _frames;
    private static double _lastTickMs;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> WorkMs = new();

    /// <summary>The main-thread work the instrumented scopes added up during the last finished load, key and ms (texture decode and upload, model extraction, the space centre's nodes, ...).</summary>
    public static IReadOnlyDictionary<string, double> LastWork { get; private set; } = new Dictionary<string, double>();

    /// <summary>Adds <paramref name="ms"/> main-thread milliseconds of work called <paramref name="key"/> to the load running now (nothing when none runs).</summary>
    public static void AddWork(string key, double ms)
    {
        if (Active)
            WorkMs.AddOrUpdate(key, ms, (_, old) => old + ms);
    }

    /// <summary>Times a scope on the main thread into <see cref="AddWork"/>: <c>using (LoadTimeline.Time("tex.decode")) { ... }</c>.</summary>
    public static WorkScope Time(string key) => Active ? new WorkScope(key) : default;

    /// <summary>The timer <see cref="Time"/> returns.</summary>
    public readonly struct WorkScope : IDisposable
    {
        private readonly string? _key;
        private readonly long _start;

        internal WorkScope(string key)
        {
            _key = key;
            _start = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_key is not null)
                AddWork(_key, Stopwatch.GetElapsedTime(_start).TotalMilliseconds);
        }
    }

    /// <summary>True between <see cref="Start"/> and <see cref="Complete"/>.</summary>
    public static bool Active { get; private set; }

    /// <summary>The title of the load running now, or of the last one.</summary>
    public static string Title => _title;

    /// <summary>The summary line of the last finished load, or "".</summary>
    public static string LastSummary { get; private set; } = "";

    /// <summary>The last finished load's total, ms (request to ready), or -1.</summary>
    public static double LastTotalMs { get; private set; } = -1;

    /// <summary>The longest frame of the last finished load, ms, or -1.</summary>
    public static double LastLongestFrameMs { get; private set; } = -1;

    /// <summary>Frames of the last finished load that took longer than 100 ms.</summary>
    public static int LastFramesOver100 { get; private set; }

    /// <summary>Frames the last finished load rendered, request to ready.</summary>
    public static int LastFrames { get; private set; }

    /// <summary>The steps of the last finished load: text and milliseconds each.</summary>
    public static IReadOnlyList<(string Text, double Ms)> LastSteps { get; private set; } = Array.Empty<(string, double)>();

    /// <summary>Milliseconds since <see cref="Start"/>.</summary>
    public static double ElapsedMs => Active ? Clock.Elapsed.TotalMilliseconds : 0;

    /// <summary>Raised when a load is complete (title, total ms).</summary>
    public static event Action<string, double>? Completed;

    /// <summary>Starts a load called <paramref name="title"/> (a load already running is dropped).</summary>
    public static void Start(string title)
    {
        Closed.Clear();
        WorkMs.Clear();
        _title = title;
        _current = "";
        _currentStartedMs = 0;
        _longestFrameMs = 0;
        _framesOver100 = 0;
        _frames = 0;
        Clock.Restart();
        _lastTickMs = 0;
        Active = true;
        PerfLog.Event("load started: " + title);
    }

    /// <summary>The load moves on to the step <paramref name="text"/>; the one before it is closed with its duration.</summary>
    public static void Step(string text)
    {
        if (!Active || string.Equals(text, _current, StringComparison.Ordinal))
            return;

        var now = Clock.Elapsed.TotalMilliseconds;
        CloseCurrent(now);
        _current = text;
        _currentStartedMs = now;
    }

    /// <summary>One rendered frame while a load runs, timed on the wall clock between two calls (the engine's own frame delta is smoothed and capped): the longest frame and the count over 100 ms.</summary>
    public static void Tick()
    {
        if (!Active)
            return;
        var now = Clock.Elapsed.TotalMilliseconds;
        var ms = now - _lastTickMs;
        _lastTickMs = now;
        _frames++;
        _longestFrameMs = Math.Max(_longestFrameMs, ms);
        if (ms > 100.0)
            _framesOver100++;
    }

    /// <summary>The scene is ready to use: writes the summary line and ends the load. Idempotent.</summary>
    public static void Complete()
    {
        if (!Active)
            return;
        var now = Clock.Elapsed.TotalMilliseconds;
        CloseCurrent(now);
        Active = false;
        LastTotalMs = now;
        LastLongestFrameMs = _longestFrameMs;
        LastFramesOver100 = _framesOver100;
        LastFrames = _frames;
        LastSteps = Closed.ToArray();
        LastWork = WorkMs.ToDictionary(kv => kv.Key, kv => kv.Value);
        var sb = new StringBuilder();
        sb.Append("[Periapsis.Godot] load '").Append(_title).Append("': ready in ").Append(now.ToString("0", CultureInfo.InvariantCulture))
          .Append(" ms; longest frame ").Append(_longestFrameMs.ToString("0", CultureInfo.InvariantCulture)).Append(" ms; ")
          .Append(_framesOver100.ToString(CultureInfo.InvariantCulture)).Append(" of ").Append(_frames.ToString(CultureInfo.InvariantCulture)).Append(" frames over 100 ms; steps: ");
        for (var i = 0; i < Closed.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");
            sb.Append(Closed[i].Text).Append(' ').Append(Closed[i].Ms.ToString("0", CultureInfo.InvariantCulture));
        }
        if (LastWork.Count > 0)
        {
            sb.Append("; main-thread work: ");
            sb.Append(string.Join(", ", LastWork.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value.ToString("0", CultureInfo.InvariantCulture))));
        }
        LastSummary = sb.ToString();
        GD.Print(LastSummary);
        PerfLog.Event("load ready: " + _title + " in " + now.ToString("0", CultureInfo.InvariantCulture) + " ms");
        Completed?.Invoke(_title, now);
    }

    private static void CloseCurrent(double now)
    {
        if (_current.Length > 0)
            Closed.Add((_current, now - _currentStartedMs));
    }
}

/// <summary>
/// Plan 420: <c>PERIAPSIS_LOADING=off</c> runs the load as it ran before the plan (no loading screen, the site's prefabs read in the frame at the play budget, the bootstrap's data read one
/// piece after another and not kept), so a load can be timed before and after in one build. Anything else is the plan's behaviour.
/// </summary>
public static class LoadingMode
{
    /// <summary>True when the code before plan 420 is asked for.</summary>
    public static bool Legacy { get; } = string.Equals(System.Environment.GetEnvironmentVariable("PERIAPSIS_LOADING"), "off", StringComparison.OrdinalIgnoreCase);
}
