// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Runtime.InteropServices;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 456: <c>PERIAPSIS_JIT_LOG=1</c> lists every method the runtime compiled on the main thread after the JIT warm-up, with the frame that waited for it, in the harness JSON
/// (<c>jitMethods</c>), and writes the distinct types of those methods to <c>jit-types.txt</c> beside it: the list <c>Data/jit-warm-types.txt</c> (which <see cref="JitWarmup"/> compiles whole at
/// load) is made from. A count in <c>jit.methods-this-frame</c> says a frame compiled; this says what. Off unless asked: a runtime event listener costs every compile.
/// </summary>
public sealed class JitTrace : EventListener
{
    private static JitTrace? _instance;
    private static readonly ConcurrentQueue<string> Lines = new();
    private static readonly ConcurrentDictionary<string, byte> Types = new();
    private static uint _mainThread;

    /// <summary>The frame number the head last set (the listener thread reads it).</summary>
    public static volatile int Frame;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    /// <summary>Starts the listener when <c>PERIAPSIS_JIT_LOG=1</c>; call on the main thread.</summary>
    public static void StartIfRequested()
    {
        if (_instance is not null || System.Environment.GetEnvironmentVariable("PERIAPSIS_JIT_LOG") != "1")
            return;
        _mainThread = OperatingSystem.IsWindows() ? GetCurrentThreadId() : 0;
        _instance = new JitTrace();
    }

    /// <summary>The compiled methods so far ("frame N: Namespace::Name"), capped; null when the trace is off.</summary>
    public static string[]? Snapshot() => _instance is null ? null : Lines.ToArray();

    /// <summary>The distinct declaring types of the methods compiled so far, sorted; null when the trace is off.</summary>
    public static string[]? TypeNames()
    {
        if (_instance is null)
            return null;
        var names = Types.Keys.ToArray();
        Array.Sort(names, StringComparer.Ordinal);
        return names;
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x10);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventName is null || !e.EventName.StartsWith("MethodJittingStarted", StringComparison.Ordinal))
            return;
        if (_mainThread != 0 && (uint)e.OSThreadId != _mainThread)
            return;
        if (JitWarmup.Milliseconds < 0 || e.Payload is null || e.PayloadNames is null)
            return;
        string ns = "", name = "";
        for (var i = 0; i < e.PayloadNames.Count; i++)
        {
            if (e.PayloadNames[i] == "MethodNamespace")
                ns = e.Payload[i]?.ToString() ?? "";
            else if (e.PayloadNames[i] == "MethodName")
                name = e.Payload[i]?.ToString() ?? "";
        }
        if (ns.Length > 0)
            Types.TryAdd(ns, 0);
        if (Lines.Count <= 4000)
            Lines.Enqueue($"frame {Frame}: {ns}::{name}");
    }
}
