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
/// Plan 516: the Windows default is <c>hidden</c> (<c>bottom</c> plus moved far off-screen and no taskbar button), so the window is out of the owner's sight and still renders.
/// <c>PERIAPSIS_BG_MODE</c> (<c>hidden</c> default on Windows, <c>minimize</c> default elsewhere, <c>offscreen</c>, <c>nofocus</c>) exists to compare the modes.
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
        var mode = (System.Environment.GetEnvironmentVariable("PERIAPSIS_BG_MODE") ?? (OperatingSystem.IsWindows() ? "hidden" : "minimize")).ToLowerInvariant();
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        if (mode == "hidden" && !OperatingSystem.IsWindows())
            mode = "minimize"; // plan 516: no non-activating off-screen move elsewhere (macOS clamps windows to the screen, Wayland ignores positions)
        if (mode == "hidden")
        {
            SendToBottom(true);
            MoveOffscreen();
        }
        else if (mode == "bottom")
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
        if (mode == "hidden")
        {
            SendToBottom(false);
            MoveOffscreen();
        }
        else if (mode == "bottom")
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
            visibleNow = windows ? IsWindowVisible(handle) : (bool?)null, // plan 516: true and iconicNow false = restored, rendering
            iconicNow = windows ? IsIconic(handle) : (bool?)null,
            toolWindowNow = windows ? (GetWindowLong(handle, -20) & 0x80) != 0 : (bool?)null,
            rectLeftNow = windows && GetWindowRect(handle, out var rc) ? rc.Left : (int?)null,
            rectTopNow = windows && GetWindowRect(handle, out var rc2) ? rc2.Top : (int?)null,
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

    private const int OffscreenX = -20000, OffscreenY = -20000;

    /// <summary>
    /// Plan 516 (<c>hidden</c>, the Windows default): the window stays restored (a minimised one draws no sun shadows and ignores resizes, plan 314) but is moved far off every
    /// screen with a non-activating <c>SetWindowPos</c> (Godot's own <c>WindowSetPosition</c> activates it, plan 311) and made a tool window, which has no taskbar button.
    /// Idempotent: only acts when the window is not already there, so the 0.25 s keeper costs nothing.
    /// </summary>
    private static void MoveOffscreen()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var handle = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (handle == IntPtr.Zero)
            return;
        // WS_EX_TOOLWINDOW 0x80, WS_EX_NOACTIVATE 0x08000000. A style change reaches the taskbar only through hide and show.
        var ex = GetWindowLong(handle, -20);
        const int wanted = 0x80 | 0x08000000;
        if ((ex & wanted) != wanted)
        {
            ShowWindow(handle, 0);
            SetWindowLong(handle, -20, ex | wanted);
            ShowWindow(handle, 4);
        }
        if (GetWindowRect(handle, out var r) && (r.Left != OffscreenX || r.Top != OffscreenY))
            // SWP_NOSIZE | SWP_NOACTIVATE
            SetWindowPos(handle, (IntPtr)1, OffscreenX, OffscreenY, 0, 0, 0x0001 | 0x0010);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out Rect r);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr h, int index, int value);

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
