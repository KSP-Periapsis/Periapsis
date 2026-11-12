// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.Career;

/// <summary>
/// The difficulty options of one game (plan 402, career step 01): what the new-game difficulty page sets and <c>game.json</c> stores under <c>difficulty</c>. One reader for every
/// rule that depends on a difficulty (the revert and quicksave gates, the crew respawn timer, the heat scale today; funds, science and reputation in later steps), so a later step
/// never takes a raw number. The option names follow the parameter blocks the install ships (<c>DIFFICULTY</c>, <c>CAREER</c>, <c>FLIGHT</c> in the mission files); the values of a
/// preset are in <see cref="DifficultyPresets"/>. A field absent from a stored file keeps the value of a new Normal game.
/// </summary>
public sealed class GameDifficulty
{
    /// <summary>The preset these values came from (<see cref="DifficultyPresets"/>), or Custom once any value was changed by hand.</summary>
    [JsonProperty("preset")]
    public string Preset { get; set; } = DifficultyPresets.NormalName;

    // ---- general ----------------------------------------------------------------------------------------------------------------

    /// <summary>The pause menu's "Revert to launch" (the shipped <c>CanRestart</c>).</summary>
    [JsonProperty("allowRevertToLaunch")]
    public bool AllowRevertToLaunch { get; set; } = true;

    /// <summary>The pause menu's "Revert to VAB / SPH" (the shipped <c>CanLeaveToEditor</c>).</summary>
    [JsonProperty("allowRevertToEditor")]
    public bool AllowRevertToEditor { get; set; } = true;

    /// <summary>F5 (the shipped <c>CanQuickSave</c>).</summary>
    [JsonProperty("allowQuicksave")]
    public bool AllowQuicksave { get; set; } = true;

    /// <summary>F9 (the shipped <c>CanQuickLoad</c>).</summary>
    [JsonProperty("allowQuickload")]
    public bool AllowQuickload { get; set; } = true;

    /// <summary>Whether a person marked missing comes back after <see cref="RespawnTimerSeconds"/>; false: they stay missing.</summary>
    [JsonProperty("missingCrewsRespawn")]
    public bool MissingCrewsRespawn { get; set; } = true;

    /// <summary>Seconds a missing person is away.</summary>
    [JsonProperty("respawnTimerSeconds")]
    public double RespawnTimerSeconds { get; set; } = DifficultyPresets.DefaultRespawnSeconds;

    /// <summary>Crew are hired automatically before a launch when none is available (stored; hiring is career step 11).</summary>
    [JsonProperty("autoHireCrews")]
    public bool AutoHireCrews { get; set; }

    /// <summary>A part unlocked by research needs no further entry purchase (stored; career steps 02 and 07).</summary>
    [JsonProperty("bypassEntryPurchaseAfterResearch")]
    public bool BypassEntryPurchaseAfterResearch { get; set; } = true;

    /// <summary>The prebuilt craft are offered in career and science games (stored).</summary>
    [JsonProperty("allowStockVessels")]
    public bool AllowStockVessels { get; set; }

    /// <summary>Buildings cannot be destroyed (stored; career step 03).</summary>
    [JsonProperty("indestructibleFacilities")]
    public bool IndestructibleFacilities { get; set; }

    /// <summary>Crew gain experience and levels (the original's "Enable Kerbal Experience", plan 408); off: everyone is top level. Only listed in career; sandbox and science never use it.</summary>
    [JsonProperty("enableKerbalExperience")]
    public bool EnableKerbalExperience { get; set; } = true;

    /// <summary>Experience counts as soon as it is earned instead of on recovery (the original's "Kerbals Level Up Immediately", plan 408).</summary>
    [JsonProperty("kerbalsLevelUpImmediately")]
    public bool KerbalsLevelUpImmediately { get; set; }

    // ---- game systems -----------------------------------------------------------------------------------------------------------

    /// <summary>Multiplier on aerodynamic heating (the shipped <c>ReentryHeatScale</c>); 1 is as before.</summary>
    [JsonProperty("reentryHeatScale")]
    public double ReentryHeatScale { get; set; } = 1.0;

    /// <summary>
    /// Plan 1618: multiplier on the strength of the joints between parts (aerodynamic, thrust and inertial loads break a joint over its limit); 0 turns the check off.
    /// On at 1 by default in every mode (owner decision 4, 2026-11-11), stored per game.
    /// </summary>
    [JsonProperty("structuralStrength")]
    public double StructuralStrength { get; set; } = 1.0;

    /// <summary>
    /// Multiplier on the ore abundance a drill or scanner finds (the shipped <c>ResourceAbundance</c>, 1 in 63 of 63 saves; plan 684). Its effect is not measurable from data, so it multiplies the field [H].
    /// Stored with the game; no option row (the original's label is not in the dictionary's new-game page).
    /// </summary>
    [JsonProperty("resourceAbundance")]
    public double ResourceAbundance { get; set; } = 1.0;

    /// <summary>
    /// Manual resource transfer only flows where the fuel itself could (the shipped <c>ResourceTransferObeyCrossfeed</c>, plan 758): False in 15 of 16 shipped mission and scenario blocks, True in 1,
    /// so off by default [P]. On: no transfer through a decoupler that does not cross-feed.
    /// </summary>
    [JsonProperty("resourceTransferObeysCrossfeed")]
    public bool ResourceTransferObeysCrossfeed { get; set; }

    /// <summary>Crew pass out under sustained high g (the shipped <c>GKerbalLimits</c>, plan 668; false in the install's default saves, true in 5 of 8 saves with a block); off: g never affects a person.</summary>
    [JsonProperty("gKerbalLimits")]
    public bool GKerbalLimits { get; set; }

    /// <summary>Multiplier on how much g crew tolerate before passing out (the shipped <c>KerbalGToleranceMult</c>, 1 in all 8 saves with a block; plan 668).</summary>
    [JsonProperty("kerbalGToleranceMultiplier")]
    public double KerbalGToleranceMultiplier { get; set; } = 1.0;

    /// <summary>Multiplier on the damage buildings take in a collision (the shipped <c>BuildingImpactDamageMult</c>; stored, career step 03).</summary>
    [JsonProperty("buildingImpactDamageMultiplier")]
    public double BuildingImpactDamageMultiplier { get; set; } = DifficultyPresets.DefaultBuildingImpactDamage;

    // ---- career (starting values and reward scaling; stored, used by steps 02, 06 and 08) ----------------------------------------

    [JsonProperty("startingFunds")]
    public double StartingFunds { get; set; } = DifficultyPresets.DefaultStartingFunds;

    [JsonProperty("startingScience")]
    public double StartingScience { get; set; }

    [JsonProperty("startingReputation")]
    public double StartingReputation { get; set; }

    [JsonProperty("fundsGainMultiplier")]
    public double FundsGainMultiplier { get; set; } = 1.0;

    [JsonProperty("scienceGainMultiplier")]
    public double ScienceGainMultiplier { get; set; } = 1.0;

    [JsonProperty("reputationGainMultiplier")]
    public double ReputationGainMultiplier { get; set; } = 1.0;

    [JsonProperty("fundsLossMultiplier")]
    public double FundsLossMultiplier { get; set; } = 1.0;

    [JsonProperty("reputationLossMultiplier")]
    public double ReputationLossMultiplier { get; set; } = 1.0;

    /// <summary>The reputation penalty multiplier for declining a contract (the shipped <c>RepLossDeclined</c>; stored, career step 09).</summary>
    [JsonProperty("declinePenaltyMultiplier")]
    public double DeclinePenaltyMultiplier { get; set; } = 1.0;

    // ---- communication network (plan 429, commnet step 08) -----------------------------------------------------------------------

    /// <summary>
    /// The network's options (<c>difficulty.commNet</c> in <c>game.json</c>). A stored file without the object reads as off (existing games are unchanged); a new game takes its preset's
    /// block (plan 444: on for Normal, Moderate and Hard, off for Easy).
    /// </summary>
    [JsonProperty("commNet")]
    public Periapsis.Sim.CommNet.CommNetOptions CommNet
    {
        get => _commNet;
        set => _commNet = value ?? new Periapsis.Sim.CommNet.CommNetOptions();
    }

    private Periapsis.Sim.CommNet.CommNetOptions _commNet = new();

    /// <summary>A copy that can be edited without touching this one (the network options are copied too).</summary>
    public GameDifficulty Clone()
    {
        var copy = (GameDifficulty)MemberwiseClone();
        copy._commNet = _commNet.Clone();
        return copy;
    }

    /// <summary>True when every option except <see cref="Preset"/> has the same value in <paramref name="other"/> (epsilon compare).</summary>
    public bool SameValues(GameDifficulty other)
    {
        foreach (var option in DifficultyOptions.All)
        {
            if (!option.Same(this, other))
                return false;
        }
        return true;
    }

    /// <summary>
    /// The preset these values are: the stored <see cref="Preset"/> when its row has these values (so a game made on a preset whose values are not known yet keeps its name), otherwise
    /// the first known <see cref="DifficultyPresets"/> row with these values, otherwise Custom.
    /// </summary>
    public string DetectedPreset()
    {
        if (DifficultyPresets.TryGet(Preset, out var stored) && SameValues(stored.Values))
            return stored.Name;
        foreach (var row in DifficultyPresets.Rows)
        {
            if (row.Known && SameValues(row.Values))
                return row.Name;
        }
        return DifficultyPresets.CustomName;
    }
}
