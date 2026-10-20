// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Save;

/// <summary>
/// What a game's mode (<see cref="GameInfo.Mode"/>, the <c>mode</c> key of <c>game.json</c>) switches on (plan 344, extended by plan 402 / career step 01). The one reader of the mode:
/// callers ask a flag (<see cref="HasFunds"/>, <see cref="CrewReturnsAtOnce"/>, ...), never compare the mode text. The table is one place, so a later career step turns its system on
/// by ticking its column here.
/// </summary>
public static class GameModeRules
{
    /// <summary>The mode of a free-play game (the default of a new game).</summary>
    public const string Sandbox = "Sandbox";

    /// <summary>The career mode's name.</summary>
    public const string Career = "Career";

    /// <summary>The science mode's name.</summary>
    public const string Science = "Science";

    /// <summary>The modes a player can create, in the order the new-game screen lists them.</summary>
    public static IReadOnlyList<string> Modes { get; } = new[] { Sandbox, Science, Career };

    /// <summary>The systems one mode has.</summary>
    /// <param name="Funds">Funds: part and launch costs, recovery value.</param>
    /// <param name="Science">Science points and experiments.</param>
    /// <param name="Reputation">Reputation.</param>
    /// <param name="Contracts">Contracts at Mission Control.</param>
    /// <param name="FacilityLevels">Space-centre buildings start low and are upgraded (not all built at the top tier).</param>
    /// <param name="TechTree">Parts are unlocked in the research building.</param>
    /// <param name="Strategies">Strategies at the Administration building.</param>
    /// <param name="CrewHireable">Crew are hired at the Astronaut Complex.</param>
    /// <param name="CrewRespawnDelay">A person whose vessel is gone goes missing for the respawn timer (sandbox: back at once).</param>
    /// <param name="DifficultyOptions">The new-game screen shows the difficulty page and the game stores its options.</param>
    public readonly record struct ModeFlags(
        bool Funds, bool Science, bool Reputation, bool Contracts, bool FacilityLevels, bool TechTree, bool Strategies, bool CrewHireable, bool CrewRespawnDelay, bool DifficultyOptions);

    private static readonly ModeFlags SandboxFlags = default;
    private static readonly ModeFlags ScienceFlags = new(false, true, false, false, false, true, false, false, true, true);
    private static readonly ModeFlags CareerFlags = new(true, true, true, true, true, true, true, true, true, true);

    /// <summary>A mode this build does not know (a hand-edited or future file): no system, and the crew rule of any game that is not sandbox (plan 344).</summary>
    private static readonly ModeFlags OtherFlags = new(false, false, false, false, false, false, false, false, true, false);

    /// <summary>The canonical name of a mode (case ignored): <see cref="Sandbox"/>, <see cref="Science"/> or <see cref="Career"/>; null when the text is none of them (blank is sandbox).</summary>
    public static string? Canonical(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
            return Sandbox;
        var text = mode!.Trim();
        foreach (var known in Modes)
        {
            if (string.Equals(text, known, StringComparison.OrdinalIgnoreCase))
                return known;
        }
        return null;
    }

    /// <summary>The flags of <paramref name="mode"/>; a missing mode is sandbox.</summary>
    public static ModeFlags Flags(string? mode) => Canonical(mode) switch
    {
        Sandbox => SandboxFlags,
        Science => ScienceFlags,
        Career => CareerFlags,
        _ => OtherFlags,
    };

    /// <summary>True for sandbox; a missing mode reads as sandbox (the default of <see cref="GameInfo"/>), the match ignores case.</summary>
    public static bool IsSandbox(string? mode) => Canonical(mode) == Sandbox;

    public static bool HasFunds(string? mode) => Flags(mode).Funds;

    /// <summary>Science mode and career mode.</summary>
    public static bool HasScience(string? mode) => Flags(mode).Science;

    public static bool HasReputation(string? mode) => Flags(mode).Reputation;

    public static bool HasContracts(string? mode) => Flags(mode).Contracts;

    public static bool HasFacilityLevels(string? mode) => Flags(mode).FacilityLevels;

    public static bool HasTechTree(string? mode) => Flags(mode).TechTree;

    public static bool HasStrategies(string? mode) => Flags(mode).Strategies;

    public static bool CrewHireable(string? mode) => Flags(mode).CrewHireable;

    /// <summary>
    /// Plan 408: true for a mode in which crew experience is a difficulty option that is on by default (career). In sandbox and science it is off: nothing is restricted and every person
    /// is top level (the original's rule, its option text says so; the defaults are <c>[P]</c> from the wiki page, docs/34).
    /// </summary>
    public static bool HasCrewExperienceOption(string? mode) => Canonical(mode) == Career;

    /// <summary>True for a mode that shows the difficulty page and stores its options (science and career).</summary>
    public static bool HasDifficultyOptions(string? mode) => Flags(mode).DifficultyOptions;

    /// <summary>True when crew of a vessel that is gone are available again at once (sandbox); false when they go missing for the respawn delay (any other mode).</summary>
    public static bool CrewReturnsAtOnce(string? mode) => !Flags(mode).CrewRespawnDelay;

    /// <summary>The line the new-game screen and the hub show for a mode: its name, or the stored text of a mode this build does not know.</summary>
    public static string DisplayName(string? mode) => Canonical(mode) ?? mode!.Trim();
}
