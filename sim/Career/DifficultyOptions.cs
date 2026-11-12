// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Career;

/// <summary>How a difficulty option is edited and shown.</summary>
public enum DifficultyKind
{
    /// <summary>On or off.</summary>
    Toggle,

    /// <summary>A multiplier held as a fraction (1 = 100 %), edited as a percentage.</summary>
    Percent,

    /// <summary>A time held in seconds, edited in hours.</summary>
    Hours,

    /// <summary>A plain number (starting funds, science, reputation).</summary>
    Number,
}

/// <summary>The group an option is listed under (the original's three headings).</summary>
public enum DifficultyGroup
{
    General,
    Career,
    Systems,

    /// <summary>The communication network's options (plan 429; the dictionary's "CommNet Options").</summary>
    CommNet,
}

/// <summary>What an option does in this build.</summary>
public enum DifficultyEffect
{
    /// <summary>A rule reads it today.</summary>
    Active,

    /// <summary>Stored in the game; the career step that owns the system reads it later.</summary>
    Stored,
}

/// <summary>
/// One difficulty option of <see cref="GameDifficulty"/>: how it is edited, which text the original's dictionary labels it with, which modes list it, and accessors. The new-game
/// difficulty page is built from this list, so a new option is one row here (plan 402).
/// </summary>
public sealed class DifficultyOption
{
    public DifficultyOption(
        string id, string locKey, DifficultyGroup group, DifficultyKind kind, DifficultyEffect effect, Func<GameDifficulty, double> get, Action<GameDifficulty, double> set,
        double min = 0, double max = 1, double step = 1, Func<GameModeRules.ModeFlags, bool>? shownIn = null)
    {
        Id = id;
        LocKey = locKey;
        Group = group;
        Kind = kind;
        Effect = effect;
        Get = get;
        Set = set;
        Min = min;
        Max = max;
        Step = step;
        ShownIn = shownIn ?? (_ => true);
    }

    /// <summary>A stable name for the option (the harness and the tests find a row by it).</summary>
    public string Id { get; }

    /// <summary>The key of the label in the install's localisation dictionary (<c>#autoLOC_...</c>), the original's wording read at run time; the project writes no label of its own.</summary>
    public string LocKey { get; }

    public DifficultyGroup Group { get; }

    public DifficultyKind Kind { get; }

    public DifficultyEffect Effect { get; }

    /// <summary>The value in the unit the field holds (a toggle is 0 or 1, a multiplier a fraction, a time seconds).</summary>
    public Func<GameDifficulty, double> Get { get; }

    public Action<GameDifficulty, double> Set { get; }

    /// <summary>The edited range and step, in the unit the player sees (percent, hours, or the plain number); unused by a toggle.</summary>
    public double Min { get; }

    public double Max { get; }

    public double Step { get; }

    /// <summary>Which modes list the option (funds options only where there are funds, and so on).</summary>
    public Func<GameModeRules.ModeFlags, bool> ShownIn { get; }

    /// <summary>The value as the player reads it: a toggle as 0 or 1, a percentage in percent, a time in hours.</summary>
    public double Shown(GameDifficulty difficulty) => Kind switch
    {
        DifficultyKind.Percent => Get(difficulty) * 100.0,
        DifficultyKind.Hours => Get(difficulty) / 3600.0,
        _ => Get(difficulty),
    };

    /// <summary>Sets the value from the player's unit (clamped to the range of a number option).</summary>
    public void SetShown(GameDifficulty difficulty, double shown)
    {
        if (Kind != DifficultyKind.Toggle)
            shown = System.Math.Clamp(shown, Min, Max);
        Set(difficulty, Kind switch
        {
            DifficultyKind.Percent => shown / 100.0,
            DifficultyKind.Hours => shown * 3600.0,
            _ => shown,
        });
    }

    /// <summary>True when both difficulties hold the same value of this option (epsilon compare).</summary>
    public bool Same(GameDifficulty a, GameDifficulty b) => System.Math.Abs(Get(a) - Get(b)) < 1e-9;
}

/// <summary>The option list of <see cref="GameDifficulty"/> and the helpers the new-game page and the tests share (plan 402).</summary>
public static class DifficultyOptions
{
    private static DifficultyOption Toggle(string id, string key, DifficultyGroup group, DifficultyEffect effect, Func<GameDifficulty, bool> get, Action<GameDifficulty, bool> set,
        Func<GameModeRules.ModeFlags, bool>? shownIn = null) =>
        new(id, key, group, DifficultyKind.Toggle, effect, d => get(d) ? 1 : 0, (d, v) => set(d, v >= 0.5), 0, 1, 1, shownIn);

    private static DifficultyOption Multiplier(string id, string key, DifficultyGroup group, DifficultyEffect effect, Func<GameDifficulty, double> get, Action<GameDifficulty, double> set,
        double minPercent, double maxPercent, double stepPercent, Func<GameModeRules.ModeFlags, bool>? shownIn = null) =>
        new(id, key, group, DifficultyKind.Percent, effect, get, set, minPercent, maxPercent, stepPercent, shownIn);

    private static readonly DifficultyOption[] Table =
    {
        // General options (the dictionary's "General Options"). Keys: autoLOC_900426/900430/900425/900429 are the difficulty labels the debug toolbar uses for the four flight
        // permissions; 189677, 189637, 189651, 189690, 189707 and 189700 are the new-game page's own labels.
        Toggle("allowRevertToLaunch", "#autoLOC_900426", DifficultyGroup.General, DifficultyEffect.Active, d => d.AllowRevertToLaunch, (d, v) => d.AllowRevertToLaunch = v),
        Toggle("allowRevertToEditor", "#autoLOC_900430", DifficultyGroup.General, DifficultyEffect.Active, d => d.AllowRevertToEditor, (d, v) => d.AllowRevertToEditor = v),
        Toggle("allowQuicksave", "#autoLOC_900425", DifficultyGroup.General, DifficultyEffect.Active, d => d.AllowQuicksave, (d, v) => d.AllowQuicksave = v),
        Toggle("allowQuickload", "#autoLOC_900429", DifficultyGroup.General, DifficultyEffect.Active, d => d.AllowQuickload, (d, v) => d.AllowQuickload = v),
        Toggle("missingCrewsRespawn", "#autoLOC_189677", DifficultyGroup.General, DifficultyEffect.Active, d => d.MissingCrewsRespawn, (d, v) => d.MissingCrewsRespawn = v),
        new("respawnTimerSeconds", "#autoLOC_189637", DifficultyGroup.General, DifficultyKind.Hours, DifficultyEffect.Active, d => d.RespawnTimerSeconds, (d, v) => d.RespawnTimerSeconds = v, 0, 24 * 7, 1),
        Toggle("autoHireCrews", "#autoLOC_189651", DifficultyGroup.General, DifficultyEffect.Stored, d => d.AutoHireCrews, (d, v) => d.AutoHireCrews = v, f => f.CrewHireable),
        Toggle("bypassEntryPurchaseAfterResearch", "#autoLOC_189690", DifficultyGroup.General, DifficultyEffect.Stored, d => d.BypassEntryPurchaseAfterResearch, (d, v) => d.BypassEntryPurchaseAfterResearch = v, f => f.Funds),
        Toggle("enableKerbalExperience", "#autoLOC_140970", DifficultyGroup.General, DifficultyEffect.Active, d => d.EnableKerbalExperience, (d, v) => d.EnableKerbalExperience = v, f => f.CrewHireable),
        Toggle("kerbalsLevelUpImmediately", "#autoLOC_140984", DifficultyGroup.General, DifficultyEffect.Active, d => d.KerbalsLevelUpImmediately, (d, v) => d.KerbalsLevelUpImmediately = v, f => f.CrewHireable),
        Toggle("allowStockVessels", "#autoLOC_189707", DifficultyGroup.General, DifficultyEffect.Stored, d => d.AllowStockVessels, (d, v) => d.AllowStockVessels = v),
        Toggle("indestructibleFacilities", "#autoLOC_189700", DifficultyGroup.General, DifficultyEffect.Stored, d => d.IndestructibleFacilities, (d, v) => d.IndestructibleFacilities = v, f => f.FacilityLevels),

        // Career options (the dictionary's "Career Options"): starting values, then the reward and penalty multipliers.
        new("startingFunds", "#autoLOC_189725", DifficultyGroup.Career, DifficultyKind.Number, DifficultyEffect.Stored, d => d.StartingFunds, (d, v) => d.StartingFunds = v, 0, 10_000_000, 1000, f => f.Funds),
        new("startingScience", "#autoLOC_189736", DifficultyGroup.Career, DifficultyKind.Number, DifficultyEffect.Active, d => d.StartingScience, (d, v) => d.StartingScience = v, 0, 100_000, 10, f => f.Science),
        new("startingReputation", "#autoLOC_189747", DifficultyGroup.Career, DifficultyKind.Number, DifficultyEffect.Stored, d => d.StartingReputation, (d, v) => d.StartingReputation = v, -1000, 1000, 10, f => f.Reputation),
        Multiplier("scienceGainMultiplier", "#autoLOC_189762", DifficultyGroup.Career, DifficultyEffect.Active, d => d.ScienceGainMultiplier, (d, v) => d.ScienceGainMultiplier = v, 0, 500, 5, f => f.Science),
        Multiplier("fundsGainMultiplier", "#autoLOC_189776", DifficultyGroup.Career, DifficultyEffect.Stored, d => d.FundsGainMultiplier, (d, v) => d.FundsGainMultiplier = v, 0, 500, 5, f => f.Funds),
        Multiplier("reputationGainMultiplier", "#autoLOC_189786", DifficultyGroup.Career, DifficultyEffect.Stored, d => d.ReputationGainMultiplier, (d, v) => d.ReputationGainMultiplier = v, 0, 500, 5, f => f.Reputation),
        Multiplier("fundsLossMultiplier", "#autoLOC_189796", DifficultyGroup.Career, DifficultyEffect.Stored, d => d.FundsLossMultiplier, (d, v) => d.FundsLossMultiplier = v, 0, 500, 5, f => f.Funds),
        Multiplier("reputationLossMultiplier", "#autoLOC_189806", DifficultyGroup.Career, DifficultyEffect.Stored, d => d.ReputationLossMultiplier, (d, v) => d.ReputationLossMultiplier = v, 0, 500, 5, f => f.Reputation),
        Multiplier("declinePenaltyMultiplier", "#autoLOC_189816", DifficultyGroup.Career, DifficultyEffect.Stored, d => d.DeclinePenaltyMultiplier, (d, v) => d.DeclinePenaltyMultiplier = v, 0, 500, 5, f => f.Contracts),

        // Game systems (the dictionary's "Game Systems"): heating takes effect now; the building impact multiplier is the advanced option that carries "limited crash damage".
        Multiplier("reentryHeatScale", "#autoLOC_189833", DifficultyGroup.Systems, DifficultyEffect.Active, d => d.ReentryHeatScale, (d, v) => d.ReentryHeatScale = v, 0, 200, 5),
        // Plan 1618: joint strength against aerodynamic, thrust and inertial loads (0 % = parts never break off under load).
        Multiplier("structuralStrength", "#PERI_diff_structural", DifficultyGroup.Systems, DifficultyEffect.Active, d => d.StructuralStrength, (d, v) => d.StructuralStrength = v, 0, 400, 25),
        // Plan 668: g blackout. The labels are the dictionary's "Kerbal G-Force Limits" and "Kerbal G-Force Tolerance" ("Multiplier to how much G-force Kerbals tolerate before going unconscious").
        Toggle("gKerbalLimits", "#autoLOC_140953", DifficultyGroup.Systems, DifficultyEffect.Active, d => d.GKerbalLimits, (d, v) => d.GKerbalLimits = v),
        Multiplier("kerbalGToleranceMultiplier", "#autoLOC_140956", DifficultyGroup.Systems, DifficultyEffect.Active, d => d.KerbalGToleranceMultiplier, (d, v) => d.KerbalGToleranceMultiplier = v, 10, 500, 5),
        // Plan 758: "Resource Transfer Obeys Crossfeed Rules" (the dictionary's label; its tooltip is autoLoc_6002207).
        Toggle("resourceTransferObeysCrossfeed", "#autoLOC_140960", DifficultyGroup.Systems, DifficultyEffect.Active, d => d.ResourceTransferObeysCrossfeed, (d, v) => d.ResourceTransferObeysCrossfeed = v),
        Multiplier("buildingImpactDamageMultiplier", "#autoLOC_140966", DifficultyGroup.Systems, DifficultyEffect.Stored, d => d.BuildingImpactDamageMultiplier, (d, v) => d.BuildingImpactDamageMultiplier = v, 0, 100, 1, f => f.FacilityLevels),

        // The communication network (plan 429, commnet step 08; the dictionary's "CommNet Options"; the enable label is the one the game-systems group carries). The on switch is first:
        // every other row only matters while it is on. Off by default in every mode until the deep space network's powers are recorded (docs/38 section 4).
        Toggle("commNetEnabled", "#autoLOC_189857", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.Enabled, (d, v) => d.CommNet.Enabled = v),
        Toggle("commNetRequireSignal", "#autoLOC_117018", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.RequireSignalForControl, (d, v) => d.CommNet.RequireSignalForControl = v),
        Toggle("commNetPlasmaBlackout", "#autoLOC_117021", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.PlasmaBlackout, (d, v) => d.CommNet.PlasmaBlackout = v),
        Multiplier("commNetRangeModifier", "#autoLOC_117024", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.RangeMultiplier, (d, v) => d.CommNet.RangeMultiplier = v, 10, 1000, 5),
        Multiplier("commNetDsnModifier", "#autoLOC_117028", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.DsnMultiplier, (d, v) => d.CommNet.DsnMultiplier = v, 10, 1000, 5),
        Multiplier("commNetOcclusionVacuum", "#autoLOC_117032", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.OcclusionVacuum, (d, v) => d.CommNet.OcclusionVacuum = v, 0, 150, 5),
        Multiplier("commNetOcclusionAtmosphere", "#autoLOC_117036", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.OcclusionAtmosphere, (d, v) => d.CommNet.OcclusionAtmosphere = v, 0, 150, 5),
        Toggle("commNetExtraStations", "#autoLOC_117040", DifficultyGroup.CommNet, DifficultyEffect.Active, d => d.CommNet.ExtraGroundStations, (d, v) => d.CommNet.ExtraGroundStations = v),
    };

    /// <summary>Every option, in the order the page lists them.</summary>
    public static IReadOnlyList<DifficultyOption> All => Table;

    /// <summary>The options a game of <paramref name="mode"/> lists (none for sandbox).</summary>
    public static IReadOnlyList<DifficultyOption> For(string? mode)
    {
        var flags = GameModeRules.Flags(mode);
        var list = new List<DifficultyOption>();
        if (!flags.DifficultyOptions)
            return list;
        foreach (var option in Table)
        {
            if (option.ShownIn(flags))
                list.Add(option);
        }
        return list;
    }

    /// <summary>One option by its id, or null.</summary>
    public static DifficultyOption? Find(string id)
    {
        foreach (var option in Table)
        {
            if (string.Equals(option.Id, id, StringComparison.Ordinal))
                return option;
        }
        return null;
    }

    /// <summary>
    /// The label of an option without the value placeholder: the dictionary writes "Starting Funds: &lt;&lt;1&gt;&gt;" and "Crew respawn timer: &lt;&lt;1&gt;&gt; hours" for a slider that shows
    /// its value in the text; the page has the value in its own control, so only the part before the colon is kept.
    /// </summary>
    public static string LabelStem(string text)
    {
        var colon = text.IndexOf(':');
        return (colon > 0 && text.Contains("<<1>>") ? text.Substring(0, colon) : text).Trim();
    }
}
