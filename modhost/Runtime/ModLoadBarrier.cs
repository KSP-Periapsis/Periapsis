// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.Threading;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2008: the per-mod load barrier. One mod's load work (its hooks, its loading addons, its coroutines and its tracked tasks) finishes before the next
/// mod's starts. <c>PERIAPSIS_MOD_LOAD_BARRIER=0</c> turns it off (the old single pass: the negative control of the race).
/// </summary>
public static class ModLoadBarrier
{
    public const string EnvironmentVariable = "PERIAPSIS_MOD_LOAD_BARRIER";

    /// <summary>The frames at most one mod's barrier runs (the cap is logged when hit).</summary>
    public const int MaxFrames = 1500;

    /// <summary>
    /// Plan 2051: the wall-clock seconds at most one mod's barrier runs. A mod whose coroutine never ends (a watchdog loop that waits on time, not on a
    /// condition) keeps its barrier busy to the frame cap; on Windows each barrier frame costs about 15 ms, so 1500 frames held the load for about 25 s
    /// per barrier, and the owner's load sat on the space centre step. The time bound ends that wait sooner and says so (a warning).
    /// </summary>
    public const double MaxSeconds = 4.0;

    /// <summary>Consecutive quiet frames that end a barrier (plan 2008: one; a 25-frame wait cost about 30 s over 58 mods).</summary>
    public const int QuietFrames = 1;

    /// <summary>True unless <c>PERIAPSIS_MOD_LOAD_BARRIER</c> is 0 or false.</summary>
    public static bool Enabled { get; } = Environment.GetEnvironmentVariable(EnvironmentVariable) is not ("0" or "false" or "False");

    /// <summary>
    /// Ticks the world until the mod is quiet: no tracked task of its scheduler outstanding and none of its coroutines runnable, for
    /// <paramref name="quietFrames"/> frames in a row (one frame by default). Returns the frames run; <paramref name="capped"/> is set when the frame cap or
    /// the time bound (<paramref name="maxSeconds"/>, plan 2051) ended it instead.
    /// </summary>
    public static int RunFrames(EngineRuntime runtime, Action tick, ModWorkScheduler? scheduler, Func<MonoBehaviour, bool> owned, out bool capped,
        int quietFrames = QuietFrames, double maxSeconds = MaxSeconds)
    {
        var result = new BarrierResult();
        var steps = RunFramesSteps(runtime, tick, scheduler, owned, result, quietFrames, maxSeconds);
        while (steps.MoveNext())
        {
        }
        capped = result.Capped;
        return result.Frames;
    }

    /// <summary>What <see cref="RunFramesSteps"/> reports when it has ended.</summary>
    public sealed class BarrierResult
    {
        public int Frames { get; internal set; }

        public bool Capped { get; internal set; }
    }

    /// <summary>
    /// Plan 2099: <see cref="RunFrames"/> as an enumerator that yields after every frame that found the mod busy (the caller may draw a frame of its own there;
    /// the time bound counts only the time inside the barrier, not the caller's frames). The frames, their order and the end are those of the one-call form;
    /// <paramref name="result"/> is set when the enumerator ends.
    /// </summary>
    public static IEnumerator<int> RunFramesSteps(EngineRuntime runtime, Action tick, ModWorkScheduler? scheduler, Func<MonoBehaviour, bool> owned,
        BarrierResult result, int quietFrames = QuietFrames, double maxSeconds = MaxSeconds)
    {
        var clock = Stopwatch.StartNew();
        int quiet = 0, frames = 0;
        for (; frames < MaxFrames && quiet < quietFrames; frames++)
        {
            if (clock.Elapsed.TotalSeconds >= maxSeconds)
                break;
            tick();
            var busy = scheduler is { Outstanding: > 0 } || runtime.PeriapsisRoutinesPendingOf(owned);
            quiet = busy ? 0 : quiet + 1;
            if (busy)
            {
                Thread.Sleep(1);
                clock.Stop();
                yield return frames;
                clock.Start();
            }
        }
        result.Frames = frames;
        result.Capped = quiet < quietFrames;
    }
}
