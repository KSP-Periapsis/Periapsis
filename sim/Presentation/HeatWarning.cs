// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;

namespace Periapsis.Sim.Presentation;

/// <summary>How the heat line is drawn: not at all, amber, or red.</summary>
public enum HeatWarningLevel
{
    /// <summary>Below <see cref="HeatWarning.ShowRatio"/>: no line.</summary>
    Hidden,
    /// <summary>From <see cref="HeatWarning.ShowRatio"/>: amber.</summary>
    Warning,
    /// <summary>From <see cref="HeatWarning.DangerRatio"/>: red.</summary>
    Danger,
}

/// <summary>
/// The overheat indicator's rules (plan 070 section G, plan 268), shared by the Unity <c>HeatIndicator</c> and the Godot
/// <c>HeatIndicatorView</c>: one line for the hottest part, hidden below 70 % of its temperature limit, amber from 70 %, red from
/// 80 %, and the text of the line.
/// </summary>
public static class HeatWarning
{
    /// <summary>
    /// Below this fraction of the limit the line is hidden. Owner design choice (2026-10-21, plan 477): 70 %; the gauge showed from 50 %, long before a part was in danger. The one place to tune it.
    /// </summary>
    public const double ShowRatio = 0.7;

    /// <summary>From this fraction of the limit the line turns red.</summary>
    public const double DangerRatio = 0.8;

    /// <summary>The level of a temperature ratio (temperature over the part's limit).</summary>
    public static HeatWarningLevel Level(double ratio) =>
        ratio < ShowRatio ? HeatWarningLevel.Hidden : ratio >= DangerRatio ? HeatWarningLevel.Danger : HeatWarningLevel.Warning;

    /// <summary>The line's text, "Heat 85 %  Mk1 Command Pod 1020 K": the percentage, the part title, the kelvin.</summary>
    public static string Text(string? partTitle, double kelvin, double ratio) =>
        string.Format(CultureInfo.InvariantCulture, "Heat {0:F0} %  {1} {2:F0} K", ratio * 100, partTitle, kelvin);

    /// <summary>
    /// The line's text for a readout (plan 582): the temperature the percentage comes from, with its limit, and for a part with a skin
    /// the node's name: "Heat 78 %  Barometer skin 1560 K / 2000 K".
    /// </summary>
    public static string Text(PartThermalReadout r) =>
        string.Format(CultureInfo.InvariantCulture, "Heat {0:F0} %  {1}{2} {3:F0} K / {4:F0} K", r.Ratio * 100, r.Title,
            r.HasSkin ? (r.CriticalIsSkin ? " skin" : " interior") : "", r.CriticalKelvin, r.CriticalLimitKelvin);

    /// <summary>
    /// What the line shows for a vessel's readouts (hottest first, as <c>ThermalReadouts</c> delivers them): the level and the
    /// text, with no text when hidden. A crashed vessel shows nothing.
    /// </summary>
    public static (HeatWarningLevel Level, string? Text) Describe(IReadOnlyList<PartThermalReadout> readouts, bool crashed)
    {
        if (readouts.Count == 0 || crashed)
            return (HeatWarningLevel.Hidden, null);
        var hottest = readouts[0];
        var level = Level(hottest.Ratio);
        return level == HeatWarningLevel.Hidden ? (level, null) : (level, Text(hottest));
    }
}
