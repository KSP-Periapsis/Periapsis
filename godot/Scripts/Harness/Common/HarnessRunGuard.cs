// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2079: a harness run always ends. Before this, a run that met a screen waiting for a click (the install-folder picker, a choice dialog), threw during boot,
/// or threw every frame sat there until someone killed it, and a scenario's own timeout counted summed frame time, which barely moves when the frames are stuck.
/// This guard is the one place those cases end the run: it writes <c>harness-&lt;scenario&gt;.json</c> with <c>"status": "failed"</c>, the reason and the last log line,
/// logs the error, and quits with a non-zero exit code.
/// </summary>
/// <remarks>
/// <para>Cases (each ends the run at once):</para>
/// <list type="bullet">
/// <item>the install-folder picker or a choice dialog is shown in a run with no flow check driving it (<see cref="BootFlow"/>): no player is there to answer;</item>
/// <item>an exception escapes boot or scenario setup (before the scenario's first frame, see <see cref="MarkRunning"/>): the run fails on the first one;</item>
/// <item>the same exception escapes the frame more than <see cref="RepeatLimit"/> times (<see cref="Exception"/>, counted by type and message);</item>
/// <item>the wall-clock limit (<c>-harness-wallclock &lt;s&gt;</c>, default <see cref="DefaultWallclockSeconds"/>, 0 turns it off) passes, measured with <c>Time.GetTicksMsec</c>, not frame time.</item>
/// </list>
/// <para>Exit codes: 1 for a failure, 124 for the wall-clock limit (the timeout command's convention). A run that is not a harness run is never affected.</para>
/// <para>A failure on the main thread quits the tree at once. One on another thread is picked up by <see cref="HarnessWatchdog"/> on the next frame.</para>
/// </remarks>
public static class HarnessRunGuard
{
    /// <summary>The exit code of a failed harness run.</summary>
    public const int FailureExitCode = 1;

    /// <summary>The exit code when the wall-clock limit ends the run.</summary>
    public const int WallclockExitCode = 124;

    /// <summary>How many times the same exception may escape the frame before the run fails (the run fails on the one after).</summary>
    public const int RepeatLimit = 100;

    /// <summary>The wall-clock limit of a harness run when <c>-harness-wallclock</c> is not given, in seconds.</summary>
    public const double DefaultWallclockSeconds = 900.0;

    /// <summary>Environment variable that makes the watchdog throw every frame (plan 2079's check of <see cref="RepeatLimit"/>).</summary>
    public const string RepeatFaultVariable = "PERIAPSIS_HARNESS_FAULT";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> Counts = new();
    private static readonly Regex ExceptionLine = new(@"^\s*[A-Za-z_][\w.+]*Exception: ", RegexOptions.CultureInvariant);
    private static int _mainThread;
    private static string _scenario = "";
    private static string _outDir = "";
    private static double _wallclockSeconds;
    private static ulong _startedMsec;
    private static ulong _deadlineMsec;
    private static bool _running;
    private static bool _failed;
    private static int _pendingExit = -1;
    private static bool _handlerAdded;

    /// <summary>True in a harness run (<c>-harness</c> on the command line after the separator).</summary>
    public static bool Active { get; private set; }

    /// <summary>The scenario name the run was started with ("" outside a harness run).</summary>
    public static string Scenario => _scenario;

    /// <summary>The wall-clock limit of this run in seconds (0 when off).</summary>
    public static double WallclockSeconds => _wallclockSeconds;

    /// <summary>True once the run has been failed (by any case above).</summary>
    public static bool Failed
    {
        get
        {
            lock (Gate)
                return _failed;
        }
    }

    /// <summary>Reads the run's arguments once, at the start of boot. Does nothing outside a harness run.</summary>
    public static void Begin(string[] args)
    {
        if (Active)
            return;
        var harness = Arg(args, "-harness");
        if (harness is null)
            return;
        Active = true;
        _scenario = harness;
        _mainThread = Thread.CurrentThread.ManagedThreadId;
        _outDir = Arg(args, "-out") ?? OS.GetUserDataDir();
        _wallclockSeconds = DefaultWallclockSeconds;
        if (Arg(args, "-harness-wallclock") is { } text)
        {
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
                _wallclockSeconds = seconds;
            else
                GD.PushError($"[Periapsis.Godot] -harness-wallclock must be a number of seconds >= 0, got \"{text}\"; the limit stays {DefaultWallclockSeconds:0} s.");
        }
        _startedMsec = Time.GetTicksMsec();
        _deadlineMsec = _wallclockSeconds > 0 ? _startedMsec + (ulong)(_wallclockSeconds * 1000.0) : 0;
        if (!_handlerAdded)
        {
            _handlerAdded = true;
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Exception(
                e.ExceptionObject as System.Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString() ?? "unknown exception"), "unhandled");
        }
        GD.Print($"[Periapsis.Godot] harness run guard: scenario {harness}, wall-clock limit "
            + (_wallclockSeconds > 0 ? $"{_wallclockSeconds:0.#} s" : "off") + " (-harness-wallclock)");
    }

    /// <summary>True from the scenario's first frame (see <see cref="MarkRunning"/>).</summary>
    public static bool Running => _running;

    /// <summary>Called at the first frame of the scenario: from then on an exception in a frame is counted, not fatal on its own.</summary>
    public static void MarkRunning()
    {
        if (Active)
            _running = true;
    }

    /// <summary>
    /// An exception that escaped <paramref name="phase"/>. During boot or scenario setup the run fails on the first one; during the scenario's frames it fails when the same
    /// exception (type and message) has escaped <see cref="RepeatLimit"/> times.
    /// </summary>
    public static void Exception(System.Exception ex, string phase)
    {
        if (!Active)
            return;
        Record(ex.GetType().FullName + ": " + ex.Message, phase, ex);
    }

    /// <summary>
    /// An engine log line (<c>print_error</c> or a logger error) that starts like an exception ("System.X: message"). Godot prints an exception that a signal
    /// callback or an engine call did not handle as such a line and goes on, so this is how those reach the guard. Other error lines are not counted.
    /// </summary>
    public static void OnEngineError(string text)
    {
        if (!Active || string.IsNullOrEmpty(text) || !ExceptionLine.IsMatch(text))
            return;
        // Only the first line: the rest is the stack trace, which the log keeps.
        var firstLine = text.Trim();
        var end = firstLine.IndexOfAny(new[] { '\r', '\n' });
        Record(end >= 0 ? firstLine[..end] : firstLine, "engine", null);
    }

    private static void Record(string text, string phase, System.Exception? ex)
    {
        int count;
        lock (Gate)
        {
            if (_failed)
                return;
            var key = phase + "|" + text;
            count = Counts.GetValueOrDefault(key) + 1;
            Counts[key] = count;
        }
        if (!_running)
        {
            Fail($"an exception escaped {phase} during boot or scenario setup: {text}", FailureExitCode, ex);
            return;
        }
        if (count == 1)
            GD.PushError($"[Periapsis.Godot] harness: exception in {phase} (the run fails if it repeats more than {RepeatLimit} times): {text}");
        if (count > RepeatLimit)
            Fail($"the same exception escaped {phase} {count} times (more than {RepeatLimit}): {text}", FailureExitCode, ex);
    }

    /// <summary>
    /// Ends the run as a failure: logs the reason, writes the failure report and quits with <paramref name="exitCode"/>. Idempotent; a second call does nothing.
    /// </summary>
    public static void Fail(string reason, int exitCode = FailureExitCode, System.Exception? ex = null)
    {
        if (!Active)
            return;
        var onMain = Thread.CurrentThread.ManagedThreadId == _mainThread;
        lock (Gate)
        {
            if (_failed)
                return;
            _failed = true;
            if (!onMain)
                _pendingExit = exitCode;
        }
        GD.PushError($"[Periapsis.Godot] harness run FAILED (scenario {_scenario}, exit code {exitCode}): {reason}" + (ex is null ? "" : "\n" + ex));
        WriteFailureReport(reason, exitCode);
        if (onMain && Engine.GetMainLoop() is SceneTree tree)
            tree.Quit(exitCode);
    }

    /// <summary>The watchdog's check, once a frame: true (and the code) when a failure from another thread waits for its quit.</summary>
    public static bool TakePendingExit(out int exitCode)
    {
        lock (Gate)
        {
            exitCode = _pendingExit;
            if (_pendingExit < 0)
                return false;
            _pendingExit = -1;
            return true;
        }
    }

    /// <summary>True when the wall-clock limit has passed and the run is still going.</summary>
    public static bool WallclockExpired() => Active && _deadlineMsec > 0 && !Failed && Time.GetTicksMsec() >= _deadlineMsec;

    /// <summary>The last line the engine logged (the place the run had got to), or "" when none.</summary>
    public static string LastStep()
    {
        var tail = LogRing.Tail(1);
        return tail.Count == 0 ? "" : tail[^1];
    }

    private static void WriteFailureReport(string reason, int exitCode)
    {
        try
        {
            Directory.CreateDirectory(_outDir);
            var report = new Dictionary<string, object?>
            {
                ["scenario"] = _scenario,
                ["status"] = "failed",
                ["reason"] = reason,
                ["exitCode"] = exitCode,
                ["lastStep"] = LastStep(),
                ["lastLog"] = LogRing.Tail(8),
                ["wallclockSeconds"] = (Time.GetTicksMsec() - _startedMsec) / 1000.0,
                ["wallclockLimitSeconds"] = _wallclockSeconds,
            };
            File.WriteAllText(Path.Combine(_outDir, $"harness-{_scenario}.json"), HarnessJson.Serialize(report));
        }
        catch (System.Exception ex)
        {
            GD.PushWarning($"[Periapsis.Godot] harness failure report not written to {_outDir}: {ex.Message}");
        }
    }

    private static string? Arg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
