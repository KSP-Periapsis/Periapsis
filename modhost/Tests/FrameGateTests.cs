// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2092: the tick does not send a frame message to a behaviour whose gate says idle (a stand-in part that is not active), and reads "started" from
/// the behaviour. Each case compares with what a tick without the gates does: the same calls reach the code behind the gate, in the same tick.
/// </summary>
[Collection("NativeWorld")]
public sealed class FrameGateTests
{
    /// <summary>A behaviour whose own messages do nothing while idle, as the gate's contract asks; it counts the calls that reach it either way.</summary>
    private class Gated : MonoBehaviour, IPeriapsisFrameGate
    {
        public bool Idle = true;
        public int Sent, Worked, Starts;

        Type IPeriapsisFrameGate.PeriapsisFrameGateType => typeof(Gated);

        bool IPeriapsisFrameGate.PeriapsisFrameIdle => Idle;

        private void Start() => Starts++;

        private void FixedUpdate() => Step();

        private void Update() => Step();

        private void Step()
        {
            Sent++;
            if (!Idle)
                Worked++;
        }
    }

    /// <summary>A subclass with its own FixedUpdate: the gate type does not declare that method, so it is sent whatever the gate says.</summary>
    private sealed class OwnFixedUpdate : Gated
    {
        public int Own;

        private void FixedUpdate() => Own++;
    }

    /// <summary>Wakes the gated behaviour it is given from its own FixedUpdate (it is made first, so its turn in the loop comes first).</summary>
    private sealed class Waker : MonoBehaviour
    {
        public Gated? Target;

        private void FixedUpdate()
        {
            if (Target != null)
                Target.Idle = false;
        }
    }

    private static T Make<T>(string name) where T : MonoBehaviour => new GameObject(name).AddComponent<T>();

    private static void WithGates(bool on, Action work)
    {
        var before = EngineRuntime.FrameGatesOn;
        EngineRuntime.FrameGatesOn = on;
        try
        {
            work();
        }
        finally
        {
            EngineRuntime.FrameGatesOn = before;
        }
    }

    [Fact]
    public void An_idle_behaviour_is_not_sent_its_frame_messages_and_an_active_one_is_in_the_same_tick()
    {
        WithGates(true, () =>
        {
            var runtime = EngineRuntime.Current;
            var b = Make<Gated>("gate-idle");
            var skippedBefore = runtime.PeriapsisGatedSends;
            runtime.Tick(0.02f);
            runtime.Tick(0.02f);
            Assert.Equal(1, b.Starts);
            Assert.Equal(0, b.Sent);
            Assert.True(runtime.PeriapsisGatedSends - skippedBefore >= 4, "FixedUpdate and Update of two ticks were not sent");
            b.Idle = false;
            runtime.Tick(0.02f);
            Assert.Equal(2, b.Sent); // FixedUpdate and Update of the tick it became active in
            Assert.Equal(2, b.Worked);
            b.Idle = true;
            runtime.Tick(0.02f);
            Assert.Equal(2, b.Sent);
        });
    }

    [Fact]
    public void A_behaviour_made_active_earlier_in_the_loop_is_sent_the_message_that_tick()
    {
        WithGates(true, () =>
        {
            var runtime = EngineRuntime.Current;
            var waker = Make<Waker>("gate-waker");
            var b = Make<Gated>("gate-woken");
            runtime.Tick(0.02f); // both start; the waker has no target yet
            Assert.Equal(0, b.Sent);
            waker.Target = b;
            runtime.Tick(0.02f);
            Assert.Equal(2, b.Worked); // its FixedUpdate came after the waker's, and its Update after that
        });
    }

    [Fact]
    public void The_work_behind_the_gate_is_the_same_with_and_without_it()
    {
        int[] Run(bool gates)
        {
            var result = new int[2];
            WithGates(gates, () =>
            {
                var runtime = EngineRuntime.Current;
                var b = Make<Gated>("gate-compare-" + gates);
                runtime.Tick(0.02f);
                b.Idle = false;
                runtime.Tick(0.02f);
                runtime.Tick(0.02f);
                b.Idle = true;
                runtime.Tick(0.02f);
                result[0] = b.Worked;
                result[1] = b.Starts;
            });
            return result;
        }
        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void A_subclass_with_its_own_method_is_sent_it_whatever_the_gate_says()
    {
        WithGates(true, () =>
        {
            var runtime = EngineRuntime.Current;
            var b = Make<OwnFixedUpdate>("gate-subclass");
            runtime.Tick(0.02f);
            runtime.Tick(0.02f);
            Assert.Equal(2, b.Own); // its own FixedUpdate, sent while idle
            Assert.Equal(0, b.Sent); // Update is the gate type's own method: not sent while idle
        });
    }

    [Fact]
    public void With_the_gates_off_an_idle_behaviour_is_sent_every_message()
    {
        WithGates(false, () =>
        {
            var runtime = EngineRuntime.Current;
            var b = Make<Gated>("gate-off");
            runtime.Tick(0.02f);
            Assert.Equal(2, b.Sent);
            Assert.Equal(0, b.Worked);
        });
    }

    /// <summary>A gated behaviour whose Update throws while it is active and told to.</summary>
    private sealed class GatedThrower : MonoBehaviour, IPeriapsisFrameGate
    {
        public bool Idle, Broken;
        public int Calls;

        Type IPeriapsisFrameGate.PeriapsisFrameGateType => typeof(GatedThrower);

        bool IPeriapsisFrameGate.PeriapsisFrameIdle => Idle;

        private void Update()
        {
            if (Idle)
                return;
            Calls++;
            if (Broken)
                throw new InvalidOperationException("gated and broken");
        }
    }

    [Fact]
    public void An_idle_tick_ends_a_run_of_failures_as_the_send_that_returned_did()
    {
        // Two runs of failures, each shorter than the mute limit, with one idle tick between: the idle tick's Update returned without the gates, so
        // the run ended and the message was never muted. With the gates the message is not sent, and the run must end all the same.
        int Run(bool gates)
        {
            var calls = 0;
            WithGates(gates, () =>
            {
                var runtime = EngineRuntime.Current;
                var keep = Make<GatedThrower>("gate-thrower-sibling-" + gates); // a healthy instance, so the type is never muted whole
                var b = Make<GatedThrower>("gate-thrower-" + gates);
                b.Broken = true;
                for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames - 2; f++)
                    runtime.Tick(0.02f);
                b.Idle = true;
                runtime.Tick(0.02f);
                b.Idle = false;
                for (var f = 0; f < EngineRuntime.TypeMuteAfterFrames - 2; f++)
                    runtime.Tick(0.02f);
                b.Broken = false;
                runtime.Tick(0.02f);
                calls = b.Calls;
                Assert.True(keep.Calls > 0);
            });
            return calls;
        }
        var off = Run(false);
        Assert.Equal(2 * (EngineRuntime.TypeMuteAfterFrames - 2) + 1, off);
        Assert.Equal(off, Run(true));
    }

    /// <summary>A part module that counts its step calls.</summary>
    private sealed class CountingModule : PartModule
    {
        public int Fixed, Frame;

        public override void OnFixedUpdate() => Fixed++;

        public override void OnUpdate() => Frame++;
    }

    [Fact]
    public void A_part_calls_its_modules_only_while_active_with_the_gates_on_as_with_them_off()
    {
        int[] Run(bool gates)
        {
            var result = new int[4];
            WithGates(gates, () =>
            {
                var runtime = EngineRuntime.Current;
                var part = Make<Part>("gate-part-" + gates);
                var module = (CountingModule)part.AddModule(typeof(CountingModule), nameof(CountingModule));
                runtime.Tick(0.02f);
                runtime.Tick(0.02f);
                result[0] = module.Fixed;
                result[1] = module.Frame;
                part.force_activate();
                runtime.Tick(0.02f);
                runtime.Tick(0.02f);
                part.State = PartStates.DEACTIVATED;
                runtime.Tick(0.02f);
                result[2] = module.Fixed;
                result[3] = module.Frame;
            });
            return result;
        }
        var off = Run(false);
        var on = Run(true);
        Assert.Equal(new[] { 0, 0, 2, 2 }, off);
        Assert.Equal(off, on);
    }

    /// <summary>Counts its Start and Update.</summary>
    private sealed class Counter : MonoBehaviour
    {
        public int Starts, Updates;

        private void Start() => Starts++;

        private void Update() => Updates++;
    }

    [Fact]
    public void A_copy_of_a_started_behaviour_gets_its_own_start()
    {
        var runtime = EngineRuntime.Current;
        var original = Make<Counter>("started-original");
        runtime.Tick(0.02f);
        Assert.Equal(1, original.Starts);
        var copy = UnityEngine.Object.Instantiate(original.gameObject).GetComponent<Counter>();
        runtime.Tick(0.02f);
        runtime.Tick(0.02f);
        Assert.Equal(1, original.Starts);
        Assert.Equal(2, copy.Starts); // the field copy took the original's count of 1 with it; its own Start made it 2
        Assert.Equal(3, original.Updates);
    }

    [Fact]
    public void A_behaviour_is_started_once_and_a_destroyed_one_is_sent_nothing()
    {
        var runtime = EngineRuntime.Current;
        var b = Make<Counter>("started-once");
        runtime.StartNow(new MonoBehaviour[] { b });
        runtime.StartNow(new MonoBehaviour[] { b });
        runtime.Tick(0.02f);
        Assert.Equal(1, b.Starts);
        Assert.Equal(1, b.Updates);
        UnityEngine.Object.DestroyImmediate(b);
        runtime.Tick(0.02f);
        Assert.Equal(1, b.Updates);
    }

    [Fact]
    public void A_tick_over_idle_behaviours_allocates_nothing_for_them()
    {
        WithGates(true, () =>
        {
            var runtime = EngineRuntime.Current;
            const int n = 500;
            var holder = new GameObject("gate-alloc");
            for (var i = 0; i < n; i++)
                holder.AddComponent<Gated>();
            runtime.Tick(0.02f);
            runtime.Tick(0.02f); // warm-up: started, the candidate lists made
            var before = GC.GetAllocatedBytesForCurrentThread();
            runtime.Tick(0.02f);
            var with = GC.GetAllocatedBytesForCurrentThread() - before;
            UnityEngine.Object.DestroyImmediate(holder);
            runtime.Tick(0.02f);
            runtime.Tick(0.02f);
            before = GC.GetAllocatedBytesForCurrentThread();
            runtime.Tick(0.02f);
            var without = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(with - without < 4 * n, $"a tick allocated {with} bytes with {n} idle behaviours and {without} bytes without them");
        });
    }
}
