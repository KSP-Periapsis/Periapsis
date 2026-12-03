// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1879: the inner exception of a wrapper that a mod threw without one. Kopernicus's body loader catches a body's failure, logs its message and
/// throws <c>new Exception("Failed to load Body: " + name + ": " + ex.Message)</c>, so the exception the head logs has no <c>InnerException</c> and the
/// null reference that caused it (its trace is the only place its throw site is) is lost. This keeps the last few first-chance exceptions of the
/// process; <see cref="Describe"/> finds the one a wrapper's message ends with and returns its full text, for the log line.
/// </summary>
public static class WrappedExceptions
{
    /// <summary>How many first-chance exceptions are kept (the newest). A wrapper is logged within the same catch that it was thrown from.</summary>
    public const int Capacity = 32;

    private static readonly Exception[] Recent = new Exception[Capacity];
    private static readonly object Gate = new object();
    private static int _next;
    private static bool _installed;

    /// <summary>Subscribes to the process's first-chance exceptions once (a second call does nothing).</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (_installed)
                return;
            _installed = true;
            AppDomain.CurrentDomain.FirstChanceException += (_, e) => Note(e.Exception);
            if (Environment.GetEnvironmentVariable("PERIAPSIS_FAULT_SITES") == "1")
                AppDomain.CurrentDomain.FirstChanceException += (_, e) => LogMechJebFrames(e.Exception);
        }
    }

    /// <summary>
    /// Plan 2002 (PERIAPSIS_FAULT_SITES=1, diagnostic): every MuMech or MechJebLib frame of a first-chance NullReferenceException, with its IL offset
    /// and the opcode there, so the exact instruction of each frame is named (the offsets are the JIT's, approximate in optimised code). Never throws.
    /// </summary>
    private static void LogMechJebFrames(Exception e)
    {
        try
        {
            if (e is not NullReferenceException)
                return;
            var parts = new List<string>();
            foreach (var f in new System.Diagnostics.StackTrace(e, false).GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>())
            {
                var m = f.GetMethod();
                var type = m?.DeclaringType;
                var ns = type?.Namespace ?? "";
                if (!ns.StartsWith("MuMech", StringComparison.Ordinal) && !ns.StartsWith("MechJebLib", StringComparison.Ordinal))
                    continue;
                var offset = f.GetILOffset();
                var il = m.GetMethodBody()?.GetILAsByteArray();
                var op = il is not null && offset >= 0 && offset < il.Length ? $"opcode 0x{il[offset]:X2}" : "no opcode";
                parts.Add($"{type!.Name}.{m!.Name} +IL {offset} {op}");
            }
            if (parts.Count == 0)
                return;
            Periapsis.ModHost.Native.Engine.EngineRuntime.Current?.LogSink?.Invoke(Periapsis.ModHost.Native.Engine.LogKind.Info,
                "[2002] MechJeb frames of a first-chance NRE: " + string.Join(" < ", parts));
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Keeps an exception as the newest of the recent ones (the subscription calls it; a test may too).</summary>
    public static void Note(Exception exception)
    {
        lock (Gate)
        {
            Recent[_next] = exception;
            _next = (_next + 1) % Capacity;
        }
    }

    /// <summary>
    /// The text to append to a logged exception that has no inner exception: the newest recent exception whose message the thrown message ends with
    /// (<c>": " + message</c>), with its own chain; empty when there is none (an exception with an inner one needs nothing).
    /// </summary>
    public static string Describe(Exception thrown)
    {
        if (thrown is null || thrown.InnerException is not null || string.IsNullOrEmpty(thrown.Message))
            return "";
        var message = thrown.Message;
        Exception inner = null;
        lock (Gate)
        {
            for (var back = 1; back <= Capacity && inner is null; back++)
            {
                var candidate = Recent[(_next - back + Capacity) % Capacity];
                if (candidate is null || ReferenceEquals(candidate, thrown) || string.IsNullOrEmpty(candidate.Message))
                    continue;
                if (message.EndsWith(": " + candidate.Message, StringComparison.Ordinal))
                    inner = candidate;
            }
        }
        return inner is null
            ? ""
            : "\n--- the thrown exception has no InnerException; the first-chance exception with its message follows (Plan 1879):\n" + inner
              + "\n" + Offsets(inner)
              // Plan 1903: the innermost exception's frames too (a setter's fault is the NullReferenceException inside the wrapper's exception).
              + (inner.InnerException is { } deepest ? "\n--- the inner exception of that one (Plan 1903):\n" + deepest + "\n" + Offsets(deepest) : "");
    }

    /// <summary>
    /// The first frames of the exception with their IL offsets: a release build's trace has no line numbers, and the offset names the instruction
    /// (it reads in the mod's IL dump). Inlined callees do not appear as frames, so the first frame may be a caller.
    /// </summary>
    private static string Offsets(Exception exception)
    {
        var frames = new System.Diagnostics.StackTrace(exception, false).GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>();
        var text = new System.Text.StringBuilder("--- IL offsets of the first frames (Plan 1879):");
        for (var i = 0; i < frames.Length && i < 4; i++)
        {
            var method = frames[i].GetMethod();
            text.Append("\n   ").Append(method?.DeclaringType?.FullName ?? "?").Append('.').Append(method?.Name ?? "?")
                .Append(" IL 0x").Append(frames[i].GetILOffset().ToString("X4"));
            // Plan 1895: the member the method's IL names just before the faulting offset (the host's census reads the tokens; the body is not printed).
            if (method is not null && frames[i].GetILOffset() >= 0 && NearMember is not null)
            {
                string near = null;
                try { near = NearMember(method, frames[i].GetILOffset()); }
                catch (Exception) { near = null; }
                if (!string.IsNullOrEmpty(near))
                    text.Append(" near ").Append(near);
            }
            // Plan 1895: the frame's tokens in IL order with their offsets (the frames that have a method).
            if (method is not null && Tokens is not null)
            {
                try { text.Append("\n   tokens: ").Append(string.Join(" | ", Tokens(method))); }
                catch (Exception) { }
            }
            // Plan 1895: the methods of the frame's type whose names say geosphere (the reference mesh the frame reads; its maker's tokens).
            if (method?.DeclaringType is { } owner && i == 0 && Tokens is not null)
            {
                foreach (var other in owner.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (other.Name.IndexOf("Geosphere", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    try { text.Append("\n   maker " + other.Name + ": ").Append(string.Join(" | ", Tokens(other))); }
                    catch (Exception) { }
                }
                // Plan 1895: the type's static initializer (where a static reference field is usually set).
                if (owner.TypeInitializer is { } cctor)
                {
                    try { text.Append("\n   maker .cctor: ").Append(string.Join(" | ", Tokens(cctor))); }
                    catch (Exception) { }
                }
            }
        }
        return text.ToString();
    }

    /// <summary>Plan 1895: the tokens of a method in IL order with their offsets, set by the native host (see <see cref="NearMember"/>).</summary>
    public static Func<System.Reflection.MethodBase, IReadOnlyList<string>> Tokens { get; set; }

    /// <summary>
    /// Plan 1895: the member reference before an IL offset of a method, set by the native host (which reads the method's tokens; this stub assembly
    /// cannot name the host's census). Null when no host is set, so the log carries no "near" part.
    /// </summary>
    public static Func<System.Reflection.MethodBase, int, string> NearMember { get; set; }
}
