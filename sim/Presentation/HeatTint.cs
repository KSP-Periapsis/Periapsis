// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>A heat glow colour, components 0..1 (alpha 0 is no tint).</summary>
public readonly record struct HeatTintColor(float R, float G, float B, float A);

/// <summary>
/// Reentry heating tint from a part's temperature over its limit (plan 216, moved here by plan 265). The ramp is project-chosen
/// [H]: nothing below half the limit, then a dull red rising to orange, alpha up to 0.8 at the limit. Not measured against the
/// original's look.
/// </summary>
public static class HeatTint
{
    /// <summary>Below this fraction of the limit the part shows no tint.</summary>
    public const float ThresholdRatio = 0.5f;

    /// <summary>The alpha at the limit.</summary>
    public const float MaxAlpha = 0.8f;

    /// <summary>The tint for a temperature ratio (kelvin over limit).</summary>
    public static HeatTintColor TintFor(double ratio)
    {
        var t = (float)SysMath.Clamp((ratio - ThresholdRatio) / (1.0 - ThresholdRatio), 0.0, 1.0);
        if (t <= 0f)
            return new HeatTintColor(0, 0, 0, 0);
        // Dull (0.55, 0.08, 0.02) to hot (1.0, 0.45, 0.10).
        return new HeatTintColor(
            0.55f + (1.0f - 0.55f) * t,
            0.08f + (0.45f - 0.08f) * t,
            0.02f + (0.10f - 0.02f) * t,
            MaxAlpha * t);
    }
}
