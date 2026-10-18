// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Save;

/// <summary>
/// Plan 344: what a game's mode (<see cref="GameInfo.Mode"/>, the <c>mode</c> key of <c>game.json</c>) changes. The one rule today is the fate of people whose vessel is
/// terminated or destroyed: in sandbox they are back in the roster at once; in career and science they go missing and return after the respawn delay (plan 334).
/// </summary>
public static class GameModeRules
{
    /// <summary>The mode of a free-play game (the default of a new game).</summary>
    public const string Sandbox = "Sandbox";

    /// <summary>The career mode's name.</summary>
    public const string Career = "Career";

    /// <summary>The science mode's name.</summary>
    public const string Science = "Science";

    /// <summary>True for sandbox; a missing mode reads as sandbox (the default of <see cref="GameInfo"/>), the match ignores case.</summary>
    public static bool IsSandbox(string? mode) =>
        string.IsNullOrWhiteSpace(mode) || string.Equals(mode.Trim(), Sandbox, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>True when crew of a vessel that is gone are available again at once (sandbox); false when they go missing for the respawn delay (any other mode).</summary>
    public static bool CrewReturnsAtOnce(string? mode) => IsSandbox(mode);
}
