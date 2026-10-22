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
        Mode = mode;
        return mode;
    }

    /// <summary>The mode <see cref="Apply"/> used, or null when the window is not in background mode (a foreground run, the owner's launch).</summary>
    public static string? Mode { get; private set; }

    /// <summary>True while the window is in background mode.</summary>
    public static bool Active => Mode is not null;

    /// <summary>
    /// Plan 485: puts background mode back after a display or window change (a window mode, a size, a position): a change can restore a minimised window, raise the window or take
    /// the no-focus flag with it. A no-op outside background mode. Never activates the window.
    /// </summary>
    public static void Reapply()
    {
        if (Mode is not { } mode)
            return;
        if (!DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.NoFocus))
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        if (DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.AlwaysOnTop))
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, false);
        if (mode == "bottom")
            SendToBottom(false);
        else if (mode == "minimize" && DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Minimized)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
    }

    private static int _samples, _foregroundSamples, _topmostSamples, _belowMin = int.MaxValue, _belowMax;

    /// <summary>In <c>bottom</c> mode keeps the window at the bottom: the engine raises a window it just restored, so the order is set again four times a second (and sampled for the harness report).</summary>
    public static void Keep(Node owner, string? mode)
    {
        if (mode is null || !OperatingSystem.IsWindows())
            return;
        var timer = new Godot.Timer { WaitTime = 0.25, Autostart = true, ProcessMode = Node.ProcessModeEnum.Always };
        timer.Timeout += () =>
        {
            Sample();
            Reapply();
        };
        owner.AddChild(timer);
    }

    private static void Sample()
    {
        var handle = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (handle == IntPtr.Zero)
            return;
        _samples++;
        if (GetForegroundWindow() == handle)
            _foregroundSamples++;
        if ((GetWindowLong(handle, -20) & 0x8) != 0)
            _topmostSamples++;
        var below = CountBelow(handle);
        _belowMin = Math.Min(_belowMin, below);
        _belowMax = Math.Max(_belowMax, below);
    }

    private static int CountBelow(IntPtr handle)
    {
        var count = 0;
        for (var h = GetWindow(handle, 2); h != IntPtr.Zero && count < 10000; h = GetWindow(h, 2))
            count++;
        return count;
    }

    /// <summary>
    /// Plan 485 harness report: whether the window is in background mode and what it did over the run. <c>foregroundNow</c>/<c>topmostNow</c> are read now (Windows), the counts are of the
    /// samples taken four times a second (<c>foregroundSamples</c>: the window was the active one; <c>topmostSamples</c>: always on top). Both zero is the pass.
    /// </summary>
    public static object Report()
    {
        var handle = OperatingSystem.IsWindows() ? (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle) : IntPtr.Zero;
        var windows = OperatingSystem.IsWindows() && handle != IntPtr.Zero;
        return new
        {
            mode = Mode,
            windowMode = DisplayServer.WindowGetMode().ToString(),
            noFocusFlag = DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.NoFocus),
            alwaysOnTopFlag = DisplayServer.WindowGetFlag(DisplayServer.WindowFlags.AlwaysOnTop),
            foregroundNow = windows ? GetForegroundWindow() == handle : (bool?)null,
            topmostNow = windows ? (GetWindowLong(handle, -20) & 0x8) != 0 : (bool?)null,
            windowsBelowNow = windows ? CountBelow(handle) : (int?)null,
            samples = _samples,
            foregroundSamples = _foregroundSamples,
            topmostSamples = _topmostSamples,
            windowsBelowMin = _samples > 0 ? _belowMin : (int?)null, // equal min and max: the window never left the bottom of the z-order (the baseline is the desktop's own bottom windows)
            windowsBelowMax = _samples > 0 ? _belowMax : (int?)null,
        };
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
    private static extern IntPtr GetWindow(IntPtr h, uint cmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr h, int index);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
