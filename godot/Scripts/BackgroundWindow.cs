// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Runtime.InteropServices;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 311: a window started by an agent must not take the owner's focus. <c>-background</c> (implied by <c>-harness</c>, unless <c>-foreground</c> is given)
/// sets the main window to no-focus and minimises it. Measured on Windows (plan 311): a minimised window still renders, the harness numbers and screenshots
/// are unchanged, and it never takes focus; moving the window off-screen with <c>WindowSetPosition</c> activates it (focus stolen), so that is not the default.
/// <c>PERIAPSIS_BG_MODE</c> (<c>bottom</c> default on Windows, <c>minimize</c> default elsewhere, <c>offscreen</c>, <c>nofocus</c>) exists to compare the modes.
/// Plan 314: <c>bottom</c> keeps the window restored and visible (so it renders and resizes like a foreground window) but at the bottom of the z-order and never active.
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
        var mode = (System.Environment.GetEnvironmentVariable("PERIAPSIS_BG_MODE") ?? (OperatingSystem.IsWindows() ? "bottom" : "minimize")).ToLowerInvariant();
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        if (mode == "bottom")
            SendToBottom(true);
        else if (mode == "minimize")
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        else if (mode == "offscreen")
            DisplayServer.WindowSetPosition(new Vector2I(-30000, -30000));
        return mode;
    }

    /// <summary>In <c>bottom</c> mode keeps the window at the bottom: the engine raises a window it just restored, so the order is set again twice a second.</summary>
    public static void Keep(Node owner, string? mode)
    {
        if (mode != "bottom" || !OperatingSystem.IsWindows())
            return;
        var timer = new Godot.Timer { WaitTime = 0.5, Autostart = true, ProcessMode = Node.ProcessModeEnum.Always };
        timer.Timeout += () => SendToBottom(false);
        owner.AddChild(timer);
    }

    /// <summary>
    /// Plan 314: a minimised window draws no sun shadows and ignores resizes. Instead keep it restored (it renders like a foreground window) but at the
    /// bottom of the z-order and never activated. Windows only; elsewhere the no-focus flag alone is used.
    /// </summary>
    public static void SendToBottom(bool release)
    {
        if (!OperatingSystem.IsWindows())
            return;
        var handle = DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (handle == 0)
            return;
        if (release)
        {
            // The engine opens the window active. Minimising hands the activation to the next window; SW_SHOWNOACTIVATE restores it without taking it back.
            if (GetForegroundWindow() == (IntPtr)handle)
                ShowWindow((IntPtr)handle, 6);
            ShowWindow((IntPtr)handle, 4);
        }
        // HWND_BOTTOM = 1; SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        SetWindowPos((IntPtr)handle, (IntPtr)1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
