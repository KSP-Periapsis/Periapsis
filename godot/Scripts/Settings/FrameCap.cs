// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead;

/// <summary>
/// The frame cap from the shared rule (plan 360): menus, loading and pause held at 240 fps and gameplay at the player's "Max frame rate", both only when vertical sync is off.
/// The engine's own <c>MaxFps</c> sleeps in whole timer ticks on Windows and overshoots a short frame (a 240 fps cap measured about 105 fps), so the cap is kept here: sleep for most of the
/// remaining time, spin for the last part. <c>Engine.MaxFps</c> is left at 0 (the harness scenarios that set it themselves are not touched).
/// </summary>
public static class FrameCap
{
    private const long SpinMicroseconds = 2500;
    private static ulong _last;

    /// <summary>The cap in force now (0 = none), as <see cref="Apply"/> last decided it.</summary>
    public static int TargetFps { get; private set; }

    /// <summary>Decides the cap for the current screen kind; returns it (0 = none).</summary>
    public static int Apply(GodotGraphicsSettings graphics, bool staticScreen)
    {
        TargetFps = FrameCapRules.Effective(graphics.VSync, graphics.MaxFps, staticScreen);
        return TargetFps;
    }

    /// <summary>Holds the frame to the cap: call once per frame at its start, after <see cref="Apply"/>.</summary>
    public static void Throttle()
    {
        var now = Time.GetTicksUsec();
        if (TargetFps > 0 && _last != 0)
        {
            var wanted = 1_000_000L / TargetFps;
            var remaining = wanted - (long)(now - _last);
            if (remaining > SpinMicroseconds + 500)
                OS.DelayUsec((int)(remaining - SpinMicroseconds));
            while ((long)(Time.GetTicksUsec() - _last) < wanted)
            {
            }
            now = Time.GetTicksUsec();
        }
        _last = now;
    }
}
