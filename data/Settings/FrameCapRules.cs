// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Settings;

/// <summary>
/// The frame-rate cap rules (plan 360). With vertical sync off a static screen (menu, loading, pause) would draw as fast as the machine can (about 1500 fps on the main menu),
/// so it is held at <see cref="StaticScreenFps"/>; gameplay scenes use the player's "Max frame rate" (0 = off). With vertical sync on the display holds the rate and no cap is set.
/// </summary>
public static class FrameCapRules
{
    /// <summary>The cap on menus, loading and other screens where the simulation is not running, used whenever vertical sync is off.</summary>
    public const int StaticScreenFps = 240;

    /// <summary>The choices of the "Max frame rate" setting; 0 is off (uncapped).</summary>
    public static IReadOnlyList<int> MaxFpsOptions { get; } = new[] { 0, 30, 60, 120, 144, 240 };

    /// <summary>The labels of <see cref="MaxFpsOptions"/>.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { "Off", "30", "60", "120", "144", "240" };

    /// <summary>The option nearest below or equal to <paramref name="fps"/>; anything below the first real option, or negative, is 0 (off).</summary>
    public static int Clamp(int fps)
    {
        var best = 0;
        foreach (var option in MaxFpsOptions)
        {
            if (option <= fps)
                best = option;
        }
        return best;
    }

    /// <summary>The cap to set now: 0 (none) with vertical sync on, <see cref="StaticScreenFps"/> on a static screen, else the player's choice.</summary>
    public static int Effective(bool vsync, int maxFps, bool staticScreen)
    {
        if (vsync)
            return 0;
        return staticScreen ? StaticScreenFps : Clamp(maxFps);
    }
}
