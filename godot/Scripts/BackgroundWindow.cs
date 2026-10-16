// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 311: a window started by an agent must not take the owner's focus. <c>-background</c> (implied by <c>-harness</c>, unless <c>-foreground</c> is given)
/// sets the main window to no-focus and minimises it. Measured on Windows (plan 311): a minimised window still renders, the harness numbers and screenshots
/// are unchanged, and it never takes focus; moving the window off-screen with <c>WindowSetPosition</c> activates it (focus stolen), so that is not the default.
/// <c>PERIAPSIS_BG_MODE</c> (<c>minimize</c> default, <c>offscreen</c>, <c>nofocus</c>) exists to compare the modes.
/// </summary>
public static class BackgroundWindow
{
    /// <summary>True when the arguments ask for background mode.</summary>
    public static bool Wanted(string[] args) =>
        !Array.Exists(args, a => a == "-foreground")
        && (Array.Exists(args, a => a == "-background") || Array.Exists(args, a => a == "-harness"));

    /// <summary>Applies background mode as early as possible; returns the mode used, or null when it is not wanted.</summary>
    public static string? Apply(string[] args)
    {
        if (!Wanted(args))
            return null;
        var mode = (System.Environment.GetEnvironmentVariable("PERIAPSIS_BG_MODE") ?? "minimize").ToLowerInvariant();
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        if (mode == "minimize")
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        else if (mode == "offscreen")
            DisplayServer.WindowSetPosition(new Vector2I(-30000, -30000));
        return mode;
    }
}
