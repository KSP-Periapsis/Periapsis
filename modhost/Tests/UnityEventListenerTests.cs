// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using UnityEngine.Events;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1800: a runtime listener (<c>AddListener</c>) that throws is logged as an exception, the way the engine logs one from a listener, and the
/// listeners after it still run. Before, the stand-in event let the exception escape unlogged, so a mod's failing click handler left no trace.
/// </summary>
[Collection("NativeWorld")]
public sealed class UnityEventListenerTests
{
    /// <summary>A one-argument event (the abstract stand-in, given a concrete class for the test).</summary>
    private sealed class IntEvent : UnityEvent<int>
    {
    }

    [Fact]
    public void A_listener_that_throws_is_logged_and_the_others_still_run()
    {
        var rt = EngineRuntime.Current;
        var ev = new UnityEvent();
        var ran = 0;
        ev.AddListener(() => throw new InvalidOperationException("listener broke"));
        ev.AddListener(() => ran++);
        var loggedBefore = rt.Log.Count(l => l.Kind == LogKind.Exception);

        ev.Invoke();

        Assert.Equal(1, ran);
        Assert.Equal(loggedBefore + 1, rt.Log.Count(l => l.Kind == LogKind.Exception));
        Assert.Contains(rt.Log, l => l.Kind == LogKind.Exception && l.Text.Contains("listener broke", StringComparison.Ordinal));
    }

    [Fact]
    public void A_listener_with_an_argument_that_throws_is_logged_and_the_others_still_run()
    {
        var rt = EngineRuntime.Current;
        var ev = new IntEvent();
        var seen = 0;
        ev.AddListener(_ => throw new InvalidOperationException("argument listener broke"));
        ev.AddListener(v => seen = v);
        var loggedBefore = rt.Log.Count(l => l.Kind == LogKind.Exception);

        ev.Invoke(7);

        Assert.Equal(7, seen);
        Assert.Equal(loggedBefore + 1, rt.Log.Count(l => l.Kind == LogKind.Exception));
    }
}
