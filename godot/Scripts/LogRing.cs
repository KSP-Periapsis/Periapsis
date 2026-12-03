// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// The last lines the engine logged (plan 641), kept in memory: what <c>GD.Print</c>, warnings and errors wrote, from the moment <see cref="Start"/> ran. The pause menu's
/// "Report bug" reads the tail of it, so a report carries the log without reading the engine's own log file (which another process may hold open, and which is not
/// where every platform puts it). Registered as an engine <see cref="Logger"/>; any thread may log, so every access is under one lock.
/// </summary>
public sealed partial class LogRing : Logger
{
    /// <summary>How many lines are kept (the report uses the newest 200).</summary>
    public const int Capacity = 600;

    private static readonly object Gate = new();
    private static readonly Queue<string> Lines = new();
    private static readonly List<string> Head = new();

    /// <summary>Plan 2019: how many of the first lines the run logged are kept (<see cref="HeadLines"/>).</summary>
    public const int HeadCapacity = 40;
    private static readonly Dictionary<string, int> EngineErrors = new();
    private static readonly Dictionary<string, int> Problems = new();
    private static int ProblemTotal;
    private static LogRing? _instance;

    /// <summary>Plan 2019: how many distinct warning and error texts the whole-log tally keeps.</summary>
    public const int ProblemKindCapacity = 500;

    /// <summary>Plan 2019: the longest text of a warning or error the tally keeps as its key.</summary>
    public const int ProblemTextLength = 400;

    /// <summary>Plan 1702: how many engine errors (not warnings) were logged since the process started, every kind.</summary>
    public static int EngineErrorTotal
    {
        get
        {
            lock (Gate)
                return EngineErrors.Values.Sum();
        }
    }

    /// <summary>Plan 1702: each distinct engine error with its count, most frequent first ("N x text"), for the harness reports.</summary>
    public static List<string> EngineErrorSummary()
    {
        lock (Gate)
            return EngineErrors.OrderByDescending(e => e.Value).Select(e => e.Value + " x " + e.Key).ToList();
    }

    /// <summary>
    /// Plan 2019: the warning and error lines of the whole process so far (not only the lines kept above): the total, and each distinct text with its count
    /// (the first <see cref="ProblemKindCapacity"/> texts; later new texts are counted in the total only). The "Report bug" groups these by scrubbed text.
    /// </summary>
    public static (int Total, List<(string Text, int Count)> Kinds) ProblemLog()
    {
        lock (Gate)
            return (ProblemTotal, Problems.Select(p => (p.Key, p.Value)).ToList());
    }

    /// <summary>Plan 2019: an error or warning line counted by its text (the first line of it, cut to <see cref="ProblemTextLength"/>).</summary>
    private static void CountProblem(string line)
    {
        var first = line.Split('\n')[0].TrimEnd('\r');
        if (first.Length > ProblemTextLength)
            first = first.Substring(0, ProblemTextLength);
        lock (Gate)
        {
            ProblemTotal++;
            if (Problems.ContainsKey(first) || Problems.Count < ProblemKindCapacity)
                Problems[first] = Problems.GetValueOrDefault(first) + 1;
        }
    }

    /// <summary>Starts keeping the log. Safe to call again.</summary>
    public static void Start()
    {
        lock (Gate)
        {
            if (_instance is not null)
                return;
            _instance = new LogRing();
        }
        OS.AddLogger(_instance);
    }

    /// <summary>The newest <paramref name="count"/> lines, oldest first.</summary>
    public static List<string> Tail(int count)
    {
        lock (Gate)
        {
            var all = new List<string>(Lines);
            return all.Count <= count ? all : all.GetRange(all.Count - count, count);
        }
    }

    public override void _LogMessage(string message, bool error)
    {
        Add(error ? "ERROR: " + message : message);
        // Plan 2079: an exception the engine printed as a plain error line (a signal callback's) ends a harness run that cannot go on.
        if (error)
        {
            CountProblem("ERROR: " + message);
            HarnessRunGuard.OnEngineError(message);
        }
    }

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        var text = (string.IsNullOrEmpty(rationale) ? code : rationale) + " (" + function + ", " + System.IO.Path.GetFileName(file) + ":" + line + ")";
        Add((errorType == 1 ? "WARNING: " : "ERROR: ") + text);
        CountProblem((errorType == 1 ? "WARNING: " : "ERROR: ") + text);
        if (errorType == 1)
            return;
        HarnessRunGuard.OnEngineError(string.IsNullOrEmpty(rationale) ? code : rationale);
        // Plan 1702: an engine error is counted by its condition and place, so a harness report can say what it logged (and physics-rate fails on any).
        lock (Gate)
        {
            var key = (string.IsNullOrEmpty(code) ? rationale : code) + " in " + function + " (" + System.IO.Path.GetFileName(file) + ":" + line + ")";
            EngineErrors[key] = EngineErrors.GetValueOrDefault(key) + 1;
        }
    }

    /// <summary>
    /// Plan 2019: the first lines the process logged (the version line and the start of the mod load), kept whatever comes after: the report's log.txt
    /// starts with them, so a load that failed at the start is in the report even when the tail has moved past it.
    /// </summary>
    public static List<string> HeadLines()
    {
        lock (Gate)
            return new List<string>(Head);
    }

    /// <summary>Adds text as lines (a message may hold several); the oldest go when over <see cref="Capacity"/>.</summary>
    public static void Add(string text)
    {
        lock (Gate)
        {
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length > 0 && Head.Count < HeadCapacity)
                    Head.Add(line);
                if (line.Length == 0)
                    continue;
                Lines.Enqueue(line);
                while (Lines.Count > Capacity)
                    Lines.Dequeue();
            }
        }
    }
}
