// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead;

/// <summary>
/// Applies the settings that are the window's: the window mode, vertical sync, antialiasing and the UI scale (plan 273). A value that already holds is not set
/// again, so a run with default settings touches nothing (the harness baselines and screenshots are unchanged). The UI scale is the window's content
/// scale factor: every canvas item, the HUD and every window of the kit, is drawn that much larger, and the 3D view is not touched.
/// </summary>
public static class DisplayApplier
{
    /// <summary>Applies the options to <paramref name="window"/> (the main window) and its viewport.</summary>
    public static void Apply(Window window, GodotGraphicsSettings graphics, double uiScale)
    {
        ApplyWindowMode(graphics.WindowMode);

        var vsync = graphics.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled;
        if (DisplayServer.WindowGetVsyncMode() != vsync)
            DisplayServer.WindowSetVsyncMode(vsync);

        var msaa = graphics.Msaa switch
        {
            2 => Viewport.Msaa.Msaa2X,
            4 => Viewport.Msaa.Msaa4X,
            8 => Viewport.Msaa.Msaa8X,
            _ => Viewport.Msaa.Disabled,
        };
        if (window.Msaa3D != msaa)
            window.Msaa3D = msaa;

        var factor = (float)UiSettings.ClampUiScale(uiScale);
        if (!Mathf.IsEqualApprox(window.ContentScaleFactor, factor))
            window.ContentScaleFactor = factor;
    }

    private static void ApplyWindowMode(int windowMode)
    {
        var wanted = windowMode switch
        {
            GodotGraphicsSettings.WindowModeFullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
            GodotGraphicsSettings.WindowModeBorderless => DisplayServer.WindowMode.Fullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        };
        if (DisplayServer.WindowGetMode() != wanted)
            DisplayServer.WindowSetMode(wanted);
    }
}
