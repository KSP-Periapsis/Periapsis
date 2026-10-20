// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Career;

/// <summary>The one-line description of a game's mode and difficulty (plan 402): what the hub, the pause menu and the game list show.</summary>
public static class ModeSummary
{
    /// <summary>"Sandbox", or "Career, Normal difficulty" (the preset the values match, or Custom) for a mode with difficulty options.</summary>
    public static string Line(string? mode, GameDifficulty difficulty)
    {
        var name = GameModeRules.DisplayName(mode);
        return GameModeRules.HasDifficultyOptions(mode) ? name + ", " + difficulty.DetectedPreset() + " difficulty" : name;
    }
}
