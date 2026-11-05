// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>Plan 1488: the UI scale a player who never chose one starts with, taken from the display the window opens on.</summary>
public static class UiScaleDefaults
{
    /// <summary>The dots per inch a 100 % display has (Windows' and most desktops' reference).</summary>
    public const double ReferenceDpi = 96.0;

    /// <summary>The steps the automatic default picks from, and its bounds: 100 %, 125 %, 150 %; it never goes above 150 % by itself.</summary>
    public const double Step = 0.25;

    /// <summary>Smallest automatic scale.</summary>
    public const double AutoMin = 1.0;

    /// <summary>Largest automatic scale.</summary>
    public const double AutoMax = 1.5;

    /// <summary>
    /// The default scale for a display. <paramref name="osScale"/> is the operating system's scaling factor of the screen (1.25 for 125 %) where the platform reports a meaningful one (above 1);
    /// otherwise <paramref name="dpi"/> (dots per inch, over <see cref="ReferenceDpi"/>) is used. Rounded to the nearest <see cref="Step"/> and held between <see cref="AutoMin"/> and <see cref="AutoMax"/>;
    /// 100 % when nothing usable is given.
    /// </summary>
    public static double ForDisplay(double? osScale, double? dpi)
    {
        double factor;
        if (osScale is { } s && !double.IsNaN(s) && !double.IsInfinity(s) && s > 1.01)
            factor = s;
        else if (dpi is { } d && !double.IsNaN(d) && !double.IsInfinity(d) && d > 0.0)
            factor = d / ReferenceDpi;
        else
            return AutoMin;
        var rounded = Math.Round(factor / Step, MidpointRounding.AwayFromZero) * Step;
        return Math.Min(AutoMax, Math.Max(AutoMin, rounded));
    }
}
