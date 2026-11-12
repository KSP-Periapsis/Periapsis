// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1618: the structural load line beside the heat line (owner decision 6): hidden below <see cref="ShowRatio"/> of the worst joint's limit, amber from there,
/// red from <see cref="DangerRatio"/>. Uses <see cref="HeatWarningLevel"/> so one view draws both.
/// </summary>
public static class StructuralWarning
{
    /// <summary>The line shows from 80 % of a joint's limit (owner, 2026-11-11).</summary>
    public const double ShowRatio = 0.8;

    /// <summary>From here (the limit) the line turns red: the joint breaks if it stays.</summary>
    public const double DangerRatio = 1.0;

    /// <summary>The level of a ratio.</summary>
    public static HeatWarningLevel Level(double ratio) =>
        ratio < ShowRatio ? HeatWarningLevel.Hidden : ratio >= DangerRatio ? HeatWarningLevel.Danger : HeatWarningLevel.Warning;

    /// <summary>The level and the line ("Structural load 86 %  Wing"), no text while hidden or crashed.</summary>
    public static (HeatWarningLevel Level, string? Text) Describe(double ratio, string? partTitle, bool crashed)
    {
        var level = crashed ? HeatWarningLevel.Hidden : Level(ratio);
        return level == HeatWarningLevel.Hidden
            ? (level, null)
            : (level, Txt.Get("#PERI_stress_warning", (ratio * 100.0).ToString("0", CultureInfo.InvariantCulture), partTitle ?? ""));
    }
}
