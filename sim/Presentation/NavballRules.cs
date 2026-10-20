// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 436: the navball's player-set position along the bottom of the screen and its size (as the original's navball settings). Pure, so a head only
/// draws what these rules give.
/// </summary>
public static class NavballRules
{
    /// <summary>Smallest navball size factor (1 = as designed).</summary>
    public const double MinSize = 0.6;

    /// <summary>Largest navball size factor.</summary>
    public const double MaxSize = 1.6;

    /// <summary>Clamps a size factor into range; NaN gives 1.</summary>
    public static double ClampSize(double size) =>
        double.IsNaN(size) || double.IsInfinity(size) ? 1.0 : SysMath.Clamp(size, MinSize, MaxSize);

    /// <summary>
    /// The left edge of the navball's footprint. With no stored position (<paramref name="x"/> null) the plan 321 place: centred, shifted left by
    /// <paramref name="legacyShiftLeft"/>; else <paramref name="x"/> (0 left edge, 1 right edge) of the room the footprint can move in.
    /// </summary>
    public static double Left(double viewWidth, double footprintWidth, double? x, double legacyShiftLeft)
    {
        var room = SysMath.Max(0.0, viewWidth - footprintWidth);
        if (x is not { } stored || double.IsNaN(stored))
            return SysMath.Clamp(room * 0.5 - legacyShiftLeft, 0.0, room);
        return SysMath.Clamp(stored, 0.0, 1.0) * room;
    }

    /// <summary>The position fraction (0..1) a left edge stands for, the inverse of <see cref="Left"/> (what a slider shows).</summary>
    public static double FractionOf(double left, double viewWidth, double footprintWidth)
    {
        var room = viewWidth - footprintWidth;
        return room <= 0.0 ? 0.0 : SysMath.Clamp(left / room, 0.0, 1.0);
    }
}
