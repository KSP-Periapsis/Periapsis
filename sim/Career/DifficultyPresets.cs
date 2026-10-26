// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Career;

/// <summary>One difficulty preset: its name, its values, and whether the values are known.</summary>
/// <param name="Name">The preset's name (the original's dictionary names them Easy, Normal, Moderate, Hard and Custom).</param>
/// <param name="Known">False when this project has no reading of the preset's values: <paramref name="Values"/> are then Normal's and the new-game screen says so.</param>
/// <param name="Source">Where the values come from, with the evidence level (docs/04 labels).</param>
/// <param name="Values">The option values. Not shared: <see cref="DifficultyPresets.Create"/> hands out copies.</param>
public sealed record DifficultyPreset(string Name, bool Known, string Source, GameDifficulty Values);

/// <summary>
/// The difficulty presets (plan 402, career step 01). The preset values are not in a config file of the install (they live in compiled assets), so this is the one tuning table the
/// project owns, with a <c>Source</c> on every row (career README cross-cutting rule 1). What the install does show: its 16 shipped mission and scenario files
/// (<c>GameData/Squad/Missions/*/persistent.mission</c> and the mission-pack folders) each carry a <c>DIFFICULTY</c>, <c>CAREER</c>, <c>FLIGHT</c> and <c>AdvancedParams</c> block. Their
/// values are a mission's own, not a preset's, but where all or nearly all agree they are the best reading of a new Normal game that the install gives, so the Normal row takes the
/// modal value of each option [P], with the count in the option's comment below. The Easy, Moderate and Hard rows have no reading at all: they exist by name (the dictionary's
/// preset labels) with Normal's values, flagged not known, until an owner observation of the original's new-game screen fills them in (docs/plans/career/01, "Owner observations needed").
/// </summary>
public static class DifficultyPresets
{
    public const string EasyName = "Easy";
    public const string NormalName = "Normal";
    public const string ModerateName = "Moderate";
    public const string HardName = "Hard";
    public const string CustomName = "Custom";

    /// <summary><c>RespawnTimer = 7200</c> in 16 of 16 shipped blocks [P]: two hours.</summary>
    public const double DefaultRespawnSeconds = 7200.0;

    /// <summary><c>BuildingImpactDamageMult = 0.05</c> in 12 of 16 shipped blocks (0.03 in 3, 0.2 in 1) [P].</summary>
    public const double DefaultBuildingImpactDamage = 0.05;

    /// <summary><c>StartingFunds = 25000</c> in 12 of 16 shipped blocks (250000 in 3, 10000 in 1) [P].</summary>
    public const double DefaultStartingFunds = 25000.0;

    private const string NormalSource =
        "[P] modal value of each option across the 16 shipped mission/scenario parameter blocks (respawn 16/16, starting science and reputation 0 16/16, quick save 16/16, " +
        "quick load, restart and leave-to-editor 15/16, missing crews respawn 15/16, entry purchase bypass 15/16, stock vessels off 15/16, multipliers 1 in 12/16, heat 1 in 13/16, " +
        "starting funds 25000 in 12/16, decline penalty 1 in 12/16; plan 429's network block: require signal and plasma blackout false 16/16, extra stations true 16/16, DSN modifier 1 16/16, " +
        "range modifier 1 in 10/16, occlusion 0.9 and 0.75 in 12/16, and the network on from plan 444, below); a mission's values, not a preset definition";

    private const string UnknownSource = "[H] not known: no install file defines the preset; Normal's values stand in until an owner observation (docs/plans/career/01)";

    private static readonly DifficultyPreset[] Table =
    {
        // Plan 444: the network block of every preset is the wiki's table [P]: off for Easy (its other network rows read as Normal's), on for Normal, Moderate and Hard with range 1, 0.8 and
        // 0.65, vacuum occlusion 0.9, 1 and 1, atmosphere occlusion 0.75, 0.85 and 1; require signal, plasma blackout off and the DSN modifier 1 in all. The non-network rows of Easy,
        // Moderate and Hard stay Normal's (not known).
        new(EasyName, false, UnknownSource + "; network " + CommNetPresetSource, WithNetwork(EasyName, false, 1.0, 0.9, 0.75)),
        new(NormalName, true, NormalSource + "; network " + CommNetPresetSource, WithNetwork(NormalName, true, 1.0, 0.9, 0.75)),
        new(ModerateName, false, UnknownSource + "; network " + CommNetPresetSource, WithNetwork(ModerateName, true, 0.8, 1.0, 0.85)),
        new(HardName, false, UnknownSource + "; network " + CommNetPresetSource + "; plasma blackout on (owner, plan 661: on from Hard upward, off for the easier presets)", WithGLimits(WithPlasmaBlackout(WithNetwork(HardName, true, 0.65, 1.0, 1.0)))),
    };

    /// <summary>[H] plan 668: crew g blackout on from Hard upward, like the plasma blackout (the install's saves with a difficulty block: GKerbalLimits true in 5, false in 3, the default games).</summary>
    private static GameDifficulty WithGLimits(GameDifficulty d)
    {
        d.GKerbalLimits = true;
        return d;
    }

    private static GameDifficulty WithPlasmaBlackout(GameDifficulty d)
    {
        d.CommNet.PlasmaBlackout = true;
        return d;
    }

    /// <summary>The wiki page the network's per-preset values come from (plan 444, <c>[P]</c>, owner-approved secondary source).</summary>
    public const string CommNetPresetSource = "[P] " + Periapsis.Sim.CommNet.CommNetTuning.WikiCommNetUrl;

    private static GameDifficulty Normal(string name) => new() { Preset = name };

    private static GameDifficulty WithNetwork(string name, bool enabled, double range, double occlusionVacuum, double occlusionAtmosphere)
    {
        var d = Normal(name);
        d.CommNet.Enabled = enabled;
        d.CommNet.RangeMultiplier = range;
        d.CommNet.OcclusionVacuum = occlusionVacuum;
        d.CommNet.OcclusionAtmosphere = occlusionAtmosphere;
        return d;
    }

    /// <summary>The presets in the order the original's dictionary lists them (Easy, Normal, Moderate, Hard); Custom is not a row.</summary>
    public static IReadOnlyList<DifficultyPreset> Rows => Table;

    /// <summary>Finds a preset by name (case ignored).</summary>
    public static bool TryGet(string? name, out DifficultyPreset preset)
    {
        foreach (var row in Table)
        {
            if (string.Equals(row.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                preset = row;
                return true;
            }
        }
        preset = null!;
        return false;
    }

    /// <summary>A fresh copy of the preset's values, stamped with its name; Normal's for an unknown name (Custom included: a custom game starts from Normal).</summary>
    public static GameDifficulty Create(string? name)
    {
        var row = TryGet(name, out var found) ? found : Table[1];
        var copy = row.Values.Clone();
        copy.Preset = TryGet(name, out _) ? row.Name : CustomName;
        return copy;
    }

    /// <summary>
    /// The difficulty of a game of <paramref name="mode"/> that has none stored: Normal's values (sandbox keeps every permission on, so it reads as the same row), with the network
    /// <b>off</b>: a game saved before the network existed, and a session nobody gave a difficulty, play exactly as they did. A new game takes <see cref="Create"/>, whose Normal, Moderate
    /// and Hard rows have the network on (plan 444).
    /// </summary>
    public static GameDifficulty ForMode(string? mode)
    {
        var d = Create(NormalName);
        d.CommNet.Enabled = false;
        return d;
    }
}
