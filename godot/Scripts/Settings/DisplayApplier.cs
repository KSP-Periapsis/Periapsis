// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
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
        if (graphics.HasResolution && graphics.WindowMode == GodotGraphicsSettings.WindowModeWindowed)
            ApplyWindowSize(graphics.ResolutionWidth, graphics.ResolutionHeight);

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

        // Plan 345: the 3D render scale (the picture is drawn smaller and upscaled by FSR below 1); the UI is not touched.
        var scale = (float)graphics.RenderScale;
        EffectBudget.Level = graphics.Quality is >= 0 and <= 2 ? graphics.Quality : scale < 0.7f ? 0 : scale < 0.9f ? 1 : 2; // plan 411: effect budgets follow the preset
        if (!Mathf.IsEqualApprox(window.Scaling3DScale, scale))
            window.Scaling3DScale = scale;
        var scaling = scale < 0.999f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        if (window.Scaling3DMode != scaling)
            window.Scaling3DMode = scaling;

        var factor = (float)UiSettings.ClampUiScale(uiScale);
        if (!Mathf.IsEqualApprox(window.ContentScaleFactor, factor))
            window.ContentScaleFactor = factor;
    }

    /// <summary>The preset a machine starts on (plan 345): the adapter the renderer found, integrated or discrete, through the shared rule.</summary>
    public static int DefaultQualityForThisMachine()
    {
        bool? integrated = RenderingServer.GetVideoAdapterType() switch
        {
            RenderingDevice.DeviceType.IntegratedGpu => true,
            RenderingDevice.DeviceType.DiscreteGpu => false,
            _ => null,
        };
        return GraphicsQualityRules.DefaultFor(integrated);
    }

    /// <summary>
    /// The sizes the picker offers (plan 313): the shared rule over the standard sizes that fit the screen the window is on, plus the screen's own size. Godot reports no list of display modes, so the
    /// screen size is the bound.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> AvailableResolutions()
    {
        var screen = DisplayServer.WindowGetCurrentScreen();
        var size = DisplayServer.ScreenGetSize(screen);
        var candidates = new List<(int, int)> { (size.X, size.Y) };
        foreach (var standard in StandardSizes)
        {
            if (standard.Item1 <= size.X && standard.Item2 <= size.Y)
                candidates.Add(standard);
        }
        return ResolutionRules.Available(candidates);
    }

    private static readonly (int, int)[] StandardSizes =
    {
        (3840, 2160), (2560, 1440), (2560, 1080), (1920, 1200), (1920, 1080), (1680, 1050), (1600, 900), (1440, 900), (1366, 768), (1280, 800), (1280, 720), (1024, 768),
    };

    /// <summary>The window's size now.</summary>
    public static (int Width, int Height) CurrentWindowSize()
    {
        var size = DisplayServer.WindowGetSize();
        return (size.X, size.Y);
    }

    /// <summary>Sets a windowed window's size (a window in a fullscreen mode keeps the screen's size); true when it changed.</summary>
    public static bool ApplyWindowSize(int width, int height)
    {
        // A minimised window (a harness run in the background) is a windowed one that is hidden: it takes the size without being restored.
        if (DisplayServer.WindowGetMode() is not (DisplayServer.WindowMode.Windowed or DisplayServer.WindowMode.Minimized))
            return false;
        var wanted = new Vector2I(width, height);
        if (DisplayServer.WindowGetSize() == wanted)
            return false;
        DisplayServer.WindowSetSize(wanted);
        return true;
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
