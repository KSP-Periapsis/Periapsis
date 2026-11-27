// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2079: the harness run's watchdog, a node under <see cref="BootFlow"/> that runs every frame. It quits the tree when a failure came from another thread, and it fails
/// the run when the wall-clock limit has passed (<see cref="HarnessRunGuard.WallclockExpired"/>). It exists only in a harness run.
/// </summary>
public sealed partial class HarnessWatchdog : Node
{
    private readonly string? _repeatFault = System.Environment.GetEnvironmentVariable(HarnessRunGuard.RepeatFaultVariable);

    public override void _Process(double delta)
    {
        if (HarnessRunGuard.TakePendingExit(out var code))
        {
            GetTree().Quit(code);
            return;
        }
        if (HarnessRunGuard.WallclockExpired())
        {
            HarnessRunGuard.Fail(
                $"the wall-clock limit of {HarnessRunGuard.WallclockSeconds:0.#} s (-harness-wallclock) passed before the run finished; the scenario did not end",
                HarnessRunGuard.WallclockExitCode);
            return;
        }
        // Plan 2079's check of the repeat limit: PERIAPSIS_HARNESS_FAULT=repeat throws here every frame of the scenario, and the guard must end the run.
        if (_repeatFault == "repeat" && HarnessRunGuard.Running)
        {
            try
            {
                throw new InvalidOperationException("injected repeating fault (PERIAPSIS_HARNESS_FAULT=repeat)");
            }
            catch (InvalidOperationException ex)
            {
                HarnessRunGuard.Exception(ex, "watchdog");
            }
        }
    }
}
