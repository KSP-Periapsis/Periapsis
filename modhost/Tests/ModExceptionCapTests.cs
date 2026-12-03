// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Engine;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>A behaviour whose Update throws every frame (a mod's broken callback).</summary>
public sealed class AlwaysThrowingBehaviour : MonoBehaviour
{
    public int Calls;

    public void Update()
    {
        Calls++;
        throw new InvalidOperationException("broken callback");
    }
}

/// <summary>
/// Plan 1781: a message that throws every frame is logged <see cref="EngineRuntime.ExceptionLogLimit"/> times and counted after that, and is not called
/// again for its behaviour's type after <see cref="EngineRuntime.TypeMuteAfterFrames"/> frames in a row (reported once; plan 1786).
/// </summary>
[Collection("NativeWorld")]
public sealed class ModExceptionCapTests
{
    [Fact]
    public void A_message_that_throws_every_frame_is_logged_capped_counted_and_then_muted()
    {
        var rt = EngineRuntime.Current;
        var behaviour = new GameObject("broken-mod-part").AddComponent<AlwaysThrowingBehaviour>();
        var frames = EngineRuntime.TypeMuteAfterFrames + 10;
        var loggedBefore = rt.Log.Count(l => l.Kind == LogKind.Exception);
        for (var f = 0; f < frames; f++)
        {
            rt.Tick(0.02f);
            rt.Send(behaviour, "Update");
            rt.Send(behaviour, "Update");
        }

        // The tick sends Update each frame and the test sends it twice more, so a frame holds three calls (more than the log cap of calls before
        // the mute, so the cap's message appears); the mute ends them after TypeMuteAfterFrames failing frames, and nothing more is called after that.
        Assert.True(behaviour.Calls < 3 * frames, "the mute must stop the calls: " + behaviour.Calls);
        var callsAtMute = behaviour.Calls;
        for (var f = 0; f < 5; f++)
        {
            rt.Tick(0.02f);
            rt.Send(behaviour, "Update");
        }
        Assert.Equal(callsAtMute, behaviour.Calls);
        // Every call that ran is counted; only the first ExceptionLogLimit are logged as exceptions.
        var key = rt.ExceptionCounts.Keys.Single(k => k.Contains("AlwaysThrowingBehaviour.Update", StringComparison.Ordinal));
        Assert.Equal(callsAtMute, rt.ExceptionCounts[key]);
        // A frame's two calls (the tick's and the test's) are both logged until the cap: the first ExceptionLogLimit of them.
        Assert.Equal(Math.Min(EngineRuntime.ExceptionLogLimit, callsAtMute), rt.Log.Count(l => l.Kind == LogKind.Exception) - loggedBefore);
        Assert.Contains(rt.Log, l => l.Kind == LogKind.Error && l.Text.Contains("identical exceptions logged", StringComparison.Ordinal));
        // Reported once, naming the method and the exception.
        // Plan 1790: the list is the session's (other tests mute their own methods), so count this method's entries.
        Assert.Single(rt.MutedMethods, k => k.Contains("AlwaysThrowingBehaviour.Update", StringComparison.Ordinal));
        Assert.Contains(rt.Log, l => l.Kind == LogKind.Error && l.Text.Contains("muted:", StringComparison.Ordinal) && l.Text.Contains("InvalidOperationException", StringComparison.Ordinal));
    }
}

/// <summary>A behaviour whose Update throws while <see cref="Broken"/> (one bad part among several of its type).</summary>
public sealed class PartBrokenBehaviour : MonoBehaviour
{
    public bool Broken;
    public int Calls;

    public void Update()
    {
        Calls++;
        if (Broken)
            throw new InvalidOperationException("one part broken");
    }
}

/// <summary>A behaviour whose Update always throws (a type whose parts all fail).</summary>
public sealed class WholeBrokenBehaviour : MonoBehaviour
{
    public int Calls;

    public void Update()
    {
        Calls++;
        throw new InvalidOperationException("every part broken");
    }
}

/// <summary>
/// Plan 1790: the exception mute is per instance after <see cref="EngineRuntime.TypeMuteAfterFrames"/> frames in a row; the type is muted only when
/// <see cref="EngineRuntime.TypeMuteMinInstances"/> of its instances (or all of them) are muted. One bad part no longer silences its type.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModExceptionMuteScopeTests
{
    [Fact]
    public void One_broken_instance_is_muted_and_its_healthy_siblings_keep_running()
    {
        var rt = EngineRuntime.Current;
        var parts = Enumerable.Range(0, 4).Select(i => new GameObject("mute-scope-part-" + i).AddComponent<PartBrokenBehaviour>()).ToList();
        parts[0].Broken = true;
        for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames + 5; f++)
            rt.Tick(0.02f);
        var brokenAtMute = parts[0].Calls;
        var healthyBefore = parts[1].Calls;
        for (var f = 0; f < 5; f++)
            rt.Tick(0.02f);
        Assert.Equal(brokenAtMute, parts[0].Calls);
        Assert.True(parts[1].Calls > healthyBefore, "a healthy sibling must keep receiving Update: " + parts[1].Calls);
        Assert.Contains(rt.MutedMethods, k => k.Contains("PartBrokenBehaviour.Update", StringComparison.Ordinal) && k.EndsWith(" (instance)", StringComparison.Ordinal));
        Assert.DoesNotContain(rt.MutedMethods, k => k.Contains("PartBrokenBehaviour.Update", StringComparison.Ordinal) && !k.EndsWith(" (instance)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_type_is_muted_when_all_of_its_instances_are_muted_and_a_later_instance_is_not_called()
    {
        var rt = EngineRuntime.Current;
        var parts = Enumerable.Range(0, 3).Select(i => new GameObject("mute-whole-part-" + i).AddComponent<WholeBrokenBehaviour>()).ToList();
        for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames + 5; f++)
            rt.Tick(0.02f);
        var callsAtMute = parts.Sum(p => p.Calls);
        Assert.Contains(rt.MutedMethods, k => k.Contains("WholeBrokenBehaviour.Update", StringComparison.Ordinal) && !k.EndsWith(" (instance)", StringComparison.Ordinal));
        var late = new GameObject("mute-whole-late").AddComponent<WholeBrokenBehaviour>();
        for (var f = 0; f < 5; f++)
            rt.Tick(0.02f);
        Assert.Equal(0, late.Calls);
        Assert.Equal(callsAtMute, parts.Sum(p => p.Calls));
    }

    // Plan 2092: a send asks the failure table and the muted sets only for a behaviour or a slot that has an entry. The answers must be the tables'.

    [Fact]
    public void A_call_that_returns_ends_a_run_of_failures_so_the_message_is_not_muted()
    {
        var rt = EngineRuntime.Current;
        var b = new GameObject("mute-recovering").AddComponent<RecoveringBehaviour>();
        var healthy = new GameObject("mute-recovering-sibling").AddComponent<RecoveringBehaviour>();
        b.Broken = true;
        for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames - 2; f++)
            rt.Tick(0.02f);
        b.Broken = false;
        rt.Tick(0.02f); // the call returns: the run of failures ends
        b.Broken = true;
        for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames - 2; f++)
            rt.Tick(0.02f);
        var calls = b.Calls;
        rt.Tick(0.02f);
        b.Broken = false; // the runtime is shared: a behaviour left throwing would log into the tests after this one
        Assert.Equal(calls + 1, b.Calls); // still called: neither run reached the limit
        Assert.DoesNotContain(rt.MutedMethods, k => k.Contains("RecoveringBehaviour.Update", StringComparison.Ordinal));
        Assert.True(healthy.Calls >= 2 * EngineRuntime.TypeMuteAfterFrames - 2, "the sibling was called every tick: " + healthy.Calls);
    }

    [Fact]
    public void A_copy_of_a_muted_instance_is_called_until_it_is_muted_itself()
    {
        var rt = EngineRuntime.Current;
        var healthy = new GameObject("mute-copy-sibling").AddComponent<CopiedBrokenBehaviour>();
        var b = new GameObject("mute-copy-original").AddComponent<CopiedBrokenBehaviour>();
        b.Broken = true;
        for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames + 3; f++)
            rt.Tick(0.02f);
        var callsAtMute = b.Calls;
        var copy = UnityEngine.Object.Instantiate(b.gameObject).GetComponent<CopiedBrokenBehaviour>();
        copy.Broken = false;
        var copied = copy.Calls;
        for (var f = 0; f < 3; f++)
            rt.Tick(0.02f);
        Assert.Equal(callsAtMute, b.Calls); // the original stays muted
        Assert.Equal(copied + 3, copy.Calls); // the copy is its own instance: not muted
        Assert.True(healthy.Calls >= EngineRuntime.TypeMuteAfterFrames + 6, "the sibling was called every tick: " + healthy.Calls);
    }
}

/// <summary>Plan 2092: a behaviour whose Update throws while <see cref="Broken"/> (its own type, so no other test's mute reaches it).</summary>
public sealed class RecoveringBehaviour : MonoBehaviour
{
    public bool Broken;
    public int Calls;

    public void Update()
    {
        Calls++;
        if (Broken)
            throw new InvalidOperationException("broken for now");
    }
}

/// <summary>Plan 2092: as <see cref="RecoveringBehaviour"/>, for the copy test (its own type).</summary>
public sealed class CopiedBrokenBehaviour : MonoBehaviour
{
    public bool Broken;
    public int Calls;

    public void Update()
    {
        Calls++;
        if (Broken)
            throw new InvalidOperationException("broken until copied");
    }
}
