// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1957: a message used to set the thread's culture to the invariant one and restore it, every send. A change of the culture allocates, and setting
/// the value the thread already has does not, so the 55-mod launch allocated 211 KiB a frame in the Part messages. The tick and the GUI pass now set it
/// once; a message sent inside them sets nothing.
/// </summary>
[Collection("NativeWorld")]
public sealed class MessageCultureTests
{
    private sealed class Probe : MonoBehaviour
    {
        public int Updates;
        public CultureInfo? Seen;

        private void Update()
        {
            Updates++;
            Seen = CultureInfo.CurrentCulture;
        }
    }

    private static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Setting_the_culture_to_the_value_it_has_allocates_nothing_and_changing_it_allocates()
    {
        var previous = CultureInfo.CurrentCulture;
        var other = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            const int n = 2000;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Allocated(() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture); // warm-up
            var same = Allocated(() =>
            {
                for (var i = 0; i < n; i++)
                    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            });
            var changed = Allocated(() =>
            {
                for (var i = 0; i < n; i++)
                {
                    CultureInfo.CurrentCulture = other;
                    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                }
            });
            Assert.True(same < 1024, $"a set to the current value allocated {same} bytes over {n} calls");
            Assert.True(changed > 64 * n, $"a changing set allocated {changed} bytes over {n} pairs");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_send_under_the_invariant_culture_allocates_nothing_for_the_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var runtime = EngineRuntime.Current;
            var probe = new GameObject("culture-send").AddComponent<Probe>();
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            runtime.Send(probe, "Update"); // warm-up: the slot is made
            const int n = 2000;
            var bytes = Allocated(() =>
            {
                for (var i = 0; i < n; i++)
                    runtime.Send(probe, "Update");
            });
            Assert.Equal(n + 1, probe.Updates);
            Assert.True(bytes < 64 * n, $"a send under the invariant culture allocated {bytes} bytes over {n} sends");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_tick_runs_its_messages_under_the_invariant_culture_and_gives_the_callers_culture_back()
    {
        var previous = CultureInfo.CurrentCulture;
        var other = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var runtime = EngineRuntime.Current;
            var probe = new GameObject("culture-tick").AddComponent<Probe>();
            CultureInfo.CurrentCulture = other;
            runtime.Tick(0.02f);
            Assert.True(probe.Updates >= 1, "the probe's Update ran in the tick");
            Assert.Equal(CultureInfo.InvariantCulture.Name, probe.Seen!.Name);
            Assert.Equal(other.Name, CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // Plan 1968: the host's per-step paths (a guard per module, per event handler, per UI field) changed the culture twice per call on the launch thread.

    [Fact]
    public void A_guarded_call_under_the_invariant_culture_allocates_nothing()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var runtime = EngineRuntime.Current;
            var count = 0;
            Action work = () => count++; // made once, outside the measured calls
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            runtime.Guard(work); // warm-up
            const int n = 2000;
            var bytes = Allocated(() =>
            {
                for (var i = 0; i < n; i++)
                    runtime.Guard(work);
            });
            Assert.Equal(n + 1, count);
            Assert.True(bytes < 64 * n, $"a guarded call under the invariant culture allocated {bytes} bytes over {n} calls");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_pass_runs_its_guards_under_the_invariant_culture_and_gives_the_callers_culture_back()
    {
        var previous = CultureInfo.CurrentCulture;
        var other = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var runtime = EngineRuntime.Current;
            CultureInfo? seen = null;
            Action look = () => seen = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = other;
            using (EngineRuntime.EnterModCulturePass())
            {
                Assert.Equal(CultureInfo.InvariantCulture.Name, CultureInfo.CurrentCulture.Name);
                runtime.Guard(look);
                Assert.Equal(CultureInfo.InvariantCulture.Name, seen!.Name);
            }
            Assert.Equal(other.Name, CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_pass_on_the_invariant_culture_allocates_nothing()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            using (EngineRuntime.EnterModCulturePass()) { } // warm-up
            const int n = 2000;
            var bytes = Allocated(() =>
            {
                for (var i = 0; i < n; i++)
                    using (EngineRuntime.EnterModCulturePass()) { }
            });
            Assert.True(bytes < 64 * n, $"a pass on the invariant culture allocated {bytes} bytes over {n} passes");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
