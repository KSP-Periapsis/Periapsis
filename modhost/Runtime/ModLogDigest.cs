// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1638: groups the mod exceptions a run logs by type and site (the first stack frame, and the first frame in a mod's own code), so a head
/// can print the whole trace of the first of each group and one line for the rest, and a harness can report the groups with their counts.
/// </summary>
public sealed class ModLogDigest
{
    private readonly Dictionary<string, Group> _groups = new(StringComparer.Ordinal);

    /// <summary>One distinct exception type and site.</summary>
    public sealed class Group
    {
        public string Type { get; init; } = "";
        public string Site { get; init; } = "";
        public string ModFrame { get; init; } = "";
        public int Count { get; set; }
        public string FirstText { get; init; } = "";
    }

    /// <summary>Every group, the largest first.</summary>
    public IReadOnlyList<Group> Groups => _groups.Values.OrderByDescending(g => g.Count).ToList();

    public int Total { get; private set; }

    /// <summary>Records a logged line; true when it is the first of its group (print the whole text then).</summary>
    public bool Add(string text, Exception? exception = null)
    {
        Total++;
        var (type, site, mod) = exception is null ? KeyOf(text) : KeyOf(exception);
        var key = type + "|" + site + "|" + mod;
        if (_groups.TryGetValue(key, out var g))
        {
            g.Count++;
            return false;
        }
        _groups[key] = new Group { Type = type, Site = site, ModFrame = mod, Count = 1, FirstText = text };
        return true;
    }

    /// <summary>The exception type (the first line up to its colon), the first frame and the first frame outside the layer and the runtime.</summary>
    public static (string Type, string Site, string ModFrame) KeyOf(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        var head = lines.Count > 0 ? lines[0] : "";
        var colon = head.IndexOf(':');
        var type = colon > 0 ? head.Substring(0, colon) : head;
        var frames = lines.Where(l => l.StartsWith("at ", StringComparison.Ordinal)).Select(Frame).ToList();
        var site = frames.FirstOrDefault() ?? "";
        var mod = frames.FirstOrDefault(f => !IsLayerFrame(f)) ?? "";
        return (type, site, mod);
    }

    /// <summary>
    /// As <see cref="KeyOf(string)"/>, from the exception's own frames (an inner exception's when a reflection call wrapped it): the mod frame is the
    /// first one whose assembly is neither the runtime's nor ours nor a stand-in's (the stand-ins carry the names of the assemblies they stand in for).
    /// </summary>
    public static (string Type, string Site, string ModFrame) KeyOf(Exception exception)
    {
        var ex = exception;
        while (ex is System.Reflection.TargetInvocationException { InnerException: { } inner })
            ex = inner;
        var frames = new System.Diagnostics.StackTrace(ex, false).GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>();
        string Name(System.Diagnostics.StackFrame f) => f.GetMethod() is { } m ? (m.DeclaringType?.FullName ?? "?") + "." + m.Name : "?";
        var site = frames.Length > 0 ? Name(frames[0]) : "";
        var mod = frames.FirstOrDefault(f => f.GetMethod()?.DeclaringType?.Assembly is { } a && !IsLayerAssembly(a.GetName().Name ?? ""));
        var near = mod?.GetMethod() is { } mm && mod.GetILOffset() >= 0 ? NativeLoadCensus.MemberBefore(mm, mod.GetILOffset()) : null;
        return (ex.GetType().FullName ?? ex.GetType().Name, site,
            mod is null ? "" : mod.GetMethod()!.DeclaringType!.Assembly.GetName().Name + ": " + Name(mod) + (near is null ? "" : " near " + near));
    }

    private static readonly HashSet<string> StandInAssemblies = new(StringComparer.Ordinal)
    {
        "0Harmony", "Assembly-CSharp", "Assembly-CSharp-firstpass", "mscorlib", "netstandard",
    };

    internal static bool IsLayerAssembly(string name) =>
        StandInAssemblies.Contains(name) || name.StartsWith("UnityEngine", StringComparison.Ordinal) || name.StartsWith("System", StringComparison.Ordinal)
        || name.StartsWith("Microsoft", StringComparison.Ordinal) || name.StartsWith("Periapsis", StringComparison.Ordinal);

    private static string Frame(string line)
    {
        var s = line.Substring(3);
        var paren = s.IndexOf('(');
        return paren > 0 ? s.Substring(0, paren) : s;
    }

    /// <summary>A frame of the runtime, the reflection machinery or the layer's stand-ins (named after the engine and game namespaces they stand in for).</summary>
    public static bool IsLayerFrame(string frame) =>
        frame.StartsWith("System.", StringComparison.Ordinal) || frame.StartsWith("Periapsis.", StringComparison.Ordinal)
        || frame.StartsWith("UnityEngine.", StringComparison.Ordinal) || frame.StartsWith("Microsoft.", StringComparison.Ordinal);
}
