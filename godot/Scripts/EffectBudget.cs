// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>Plan 411: the graphics preset (0 Low, 1 Medium, 2 High) that frame-cost budgets of effects follow, set by the display applier from the options.</summary>
public static class EffectBudget
{
    /// <summary>The preset now in force; Medium until the options are applied.</summary>
    public static int Level { get; set; } = 1;
}
