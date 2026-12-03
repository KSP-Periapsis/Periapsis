// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// What a building's info panel shows (plan 417, career step 03): its level, what the level allows, what the next one would allow, the price and whether the Upgrade button is on. Built from
/// <see cref="DemoFreePlaySession.Facilities"/>; the head draws it and decides nothing.
/// </summary>
/// <param name="Building">The roster node name.</param>
/// <param name="Title">The building's plain name.</param>
/// <param name="LevelLine">"Level 2 of 3", or why levels do not apply in this game mode.</param>
/// <param name="NowLines">What the current level allows, one line per stat (empty outside career).</param>
/// <param name="NextLines">What the next level would allow (empty at the top or outside career).</param>
/// <param name="CostLine">"Upgrade cost: 75,000 funds", "Fully upgraded", or an empty line where there is no upgrade.</param>
/// <param name="CanUpgrade">True when the Upgrade button is enabled.</param>
/// <param name="UpgradeRefusal">Why the button is off (shown beside it), or null.</param>
/// <param name="ShowsUpgrade">True when the panel has an Upgrade button at all (a career game).</param>
public sealed record FacilityInfo(
    string Building, string Title, string LevelLine, IReadOnlyList<string> NowLines, IReadOnlyList<string> NextLines, string CostLine, bool CanUpgrade, string? UpgradeRefusal, bool ShowsUpgrade)
{
    /// <summary>The panel as plain text (the harness and the tests read it).</summary>
    public string Text() => Title + "\n" + LevelLine + "\n" + string.Join("\n", NowLines) + (NextLines.Count > 0 ? "\n" + Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_next_colon") + "\n" + string.Join("\n", NextLines) : "") + "\n" + CostLine;
}

/// <summary>Builds <see cref="FacilityInfo"/> and the hover line of a building.</summary>
public static class FacilityInfoModel
{
    /// <summary>The info of <paramref name="building"/> (a roster node name); null for a node that is not one of the nine buildings.</summary>
    public static FacilityInfo? Build(DemoFreePlaySession session, string building)
    {
        if (!FacilityBuildings.IsUpgradable(building))
            return null;
        var title = HubFacilityRules.DisplayName(building);
        var levels = session.Facilities;
        if (levels is null || !levels.Leveled)
        {
            var fixedLevel = levels?.LevelOf(building) ?? FacilityBuildings.MaxLevel;
            return new FacilityInfo(
                building, title, LevelLine(fixedLevel, levels?.MaxLevelOf(building) ?? FacilityBuildings.MaxLevel),
                new[] { Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_fixed") }, System.Array.Empty<string>(), "", false, null, false);
        }
        var level = levels.LevelOf(building);
        var max = levels.IsMaxLevel(building);
        var now = levels.LimitsOf(building).Lines(building);
        var next = levels.NextLimitsOf(building)?.Lines(building) ?? new List<string>();
        string cost;
        if (max)
            cost = Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_full");
        else if (levels.UpgradeCost(building) is { } price)
            cost = Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_cost", FacilityLevels.Money(price));
        else
            cost = Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_cost_unknown");
        var refusal = levels.UpgradeRefusal(building);
        return new FacilityInfo(
            building, title, LevelLine(level, levels.MaxLevelOf(building)),
            now, next, cost, refusal is null, refusal, true);
    }

    private static string LevelLine(int level, int count) =>
        Periapsis.Data.Localization.OwnText.Get("#PERI_l4_fi_level", level.ToString(CultureInfo.InvariantCulture), count.ToString(CultureInfo.InvariantCulture));

    /// <summary>The line a hover shows beside a building's name ("Level 2 of 3"), or null where levels are not kept (sandbox, science).</summary>
    public static string? HoverLevelLine(DemoFreePlaySession session, string nodeName)
    {
        if (session.Facilities is not { Leveled: true } levels || FacilityBuildings.LevelSourceOf(nodeName) != nodeName)
            return null;
        return LevelLine(levels.LevelOf(nodeName), levels.MaxLevelOf(nodeName));
    }

    /// <summary>True when a hover or a right click should pick this building though a click does nothing (a career game: every upgradable building shows its level).</summary>
    public static bool IsInfoTarget(DemoFreePlaySession session, string nodeName) =>
        session.Facilities is { Leveled: true } && FacilityBuildings.IsUpgradable(nodeName);
}
