// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Scene;

namespace Periapsis.Sim.Career;

/// <summary>One figure of <see cref="FacilityLimitsTable"/>: a building level's value for a stat, where it comes from, and what would settle it.</summary>
/// <param name="Building">The roster node name (<see cref="FacilityBuildings"/>).</param>
/// <param name="Level">1 to 3.</param>
/// <param name="Key">A <see cref="FacilityLimitKeys"/> key.</param>
/// <param name="Value">The figure (a flag is 1 or 0); null when it is not recorded.</param>
/// <param name="Source"><c>[C]</c> in the install, <c>[OBS]</c> an owner observation (cite the record), <c>[none]</c> not recorded.</param>
/// <param name="Note">What it is and what observation settles it.</param>
public sealed record FacilityLimitRow(string Building, int Level, string Key, double? Value, string Source, string Note);

/// <summary>
/// The limit figures of every building level (plan 417, career step 03), in one table with a source column so an owner observation fills a row and the code never changes. The install
/// names the stats each building's levels show (<c>FacilityLevelInfo.StatKeys</c>, docs/17 section 5.4) and the price of each level, but not the numbers behind the stats: the facility
/// component holds none and no other file was found to (docs/17 section 5.4 lists the searches). So <see cref="Default"/> holds every row with no value, and a stat with no value
/// is not limited. A figure is entered as a limits text line (<see cref="Parse"/>: <c>building level key value</c>) or as a row here, citing the observation record.
/// </summary>
public sealed class FacilityLimitsTable
{
    private readonly Dictionary<(string Building, int Level), FacilityLimits> _byLevel = new();

    /// <summary>Every row, including the ones with no value (the owner-observation list).</summary>
    public IReadOnlyList<FacilityLimitRow> Rows { get; }

    /// <summary>A table over <paramref name="rows"/>.</summary>
    public FacilityLimitsTable(IEnumerable<FacilityLimitRow> rows)
    {
        var all = new List<FacilityLimitRow>(rows);
        Rows = all;
        foreach (var row in all)
        {
            if (row.Value is not { } value)
                continue;
            var key = (row.Building, row.Level);
            _byLevel[key] = (_byLevel.TryGetValue(key, out var existing) ? existing : FacilityLimits.None).With(row.Key, value);
        }
    }

    /// <summary>The limits of a building at a level (levels outside 1 to 3 are clamped); <see cref="FacilityLimits.None"/> when no figure is recorded.</summary>
    public FacilityLimits For(string building, int level)
    {
        var clamped = System.Math.Clamp(level, FacilityBuildings.MinLevel, FacilityBuildings.MaxLevel);
        return _byLevel.TryGetValue((building, clamped), out var limits) ? limits : FacilityLimits.None;
    }

    /// <summary>How many rows have a value.</summary>
    public int RecordedCount
    {
        get
        {
            var n = 0;
            foreach (var row in Rows)
            {
                if (row.Value is not null)
                    n++;
            }
            return n;
        }
    }

    /// <summary>
    /// The table the game ships: a row for every stat of every level of every building (the keys are the install's own stat tags), every one with no value and the source
    /// <c>[none]</c>. Each note names the observation that fills it: the number on that level's upgrade tooltip.
    /// </summary>
    public static FacilityLimitsTable Default { get; } = BuildDefault();

    /// <summary>The table the running game uses; the head replaces it when a limits file is given (the harness uses a fixture to show the enforcement), and a test sets it back.</summary>
    public static FacilityLimitsTable Current { get; set; } = Default;

    private static FacilityLimitsTable BuildDefault()
    {
        var rows = new List<FacilityLimitRow>();
        foreach (var building in FacilityBuildings.All)
        {
            foreach (var key in FacilityLimitKeys.For(building))
            {
                for (var level = FacilityBuildings.MinLevel; level <= FacilityBuildings.MaxLevel; level++)
                {
                    rows.Add(new FacilityLimitRow(
                        building, level, key, null, "[none]",
                        "Owner observation needed: the " + FacilityLimitKeys.Label(key) + " line on the upgrade tooltip of " + Periapsis.Sim.Presentation.HubFacilityRules.DisplayName(building) + " level " + level.ToString(CultureInfo.InvariantCulture) + "."));
                }
            }
        }
        return new FacilityLimitsTable(rows);
    }

    /// <summary>
    /// Reads a limits text: one figure per line, <c>building level key value</c> separated by blanks (<c>#</c> starts a comment, a building is its roster node name or its display name without
    /// spaces, a flag's value is yes, no, 1 or 0, and <c>unlimited</c> is the same as leaving the line out). The source of every row read this way is <paramref name="source"/>.
    /// A line that cannot be read is listed in <paramref name="problems"/> and skipped. The result holds the default's rows for everything the text does not give.
    /// </summary>
    public static FacilityLimitsTable Parse(string text, string source, out IReadOnlyList<string> problems)
    {
        var issues = new List<string>();
        var given = new Dictionary<(string, int, string), double>();
        var lineNumber = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;
            var line = raw.Trim();
            var hash = line.IndexOf('#');
            if (hash >= 0)
                line = line.Substring(0, hash).Trim();
            if (line.Length == 0)
                continue;
            var parts = line.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) || level < 1 || level > 3)
            {
                issues.Add("line " + lineNumber + ": expected 'building level key value'");
                continue;
            }
            var building = ResolveBuilding(parts[0]);
            if (building is null || !Contains(FacilityLimitKeys.For(building), parts[2]))
            {
                issues.Add("line " + lineNumber + ": '" + parts[0] + "' has no stat '" + parts[2] + "'");
                continue;
            }
            double value;
            if (FacilityLimitKeys.IsFlag(parts[2]) && (parts[3].Equals("yes", System.StringComparison.OrdinalIgnoreCase) || parts[3].Equals("no", System.StringComparison.OrdinalIgnoreCase)))
            {
                value = parts[3].Equals("yes", System.StringComparison.OrdinalIgnoreCase) ? 1.0 : 0.0;
            }
            else if (parts[3].Equals("unlimited", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            else if (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                issues.Add("line " + lineNumber + ": '" + parts[3] + "' is not a number");
                continue;
            }
            given[(building, level, parts[2])] = value;
        }
        problems = issues;
        var rows = new List<FacilityLimitRow>();
        foreach (var row in Default.Rows)
        {
            rows.Add(given.TryGetValue((row.Building, row.Level, row.Key), out var v)
                ? new FacilityLimitRow(row.Building, row.Level, row.Key, v, source, row.Note)
                : row);
        }
        return new FacilityLimitsTable(rows);
    }

    private static bool Contains(IReadOnlyList<string> list, string item)
    {
        foreach (var entry in list)
        {
            if (entry == item)
                return true;
        }
        return false;
    }

    private static string? ResolveBuilding(string text)
    {
        foreach (var building in FacilityBuildings.All)
        {
            if (string.Equals(building, text, System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(Periapsis.Sim.Presentation.HubFacilityRules.DisplayName(building).Replace(" ", ""), text, System.StringComparison.OrdinalIgnoreCase))
                return building;
        }
        return null;
    }
}

/// <summary>
/// The price of each building level as the install stores it (<see cref="FacilityLevelInfo.Cost"/>, docs/17 section 5.4). <c>[P]</c>: the figure of level <c>n</c> is what an upgrade
/// <i>to</i> level <c>n</c> costs; level 1's is the base value and is never charged. Read at run time from the install's facility roster, never baked in.
/// </summary>
public sealed class FacilityPrices
{
    private readonly Dictionary<string, double[]> _costs;

    private FacilityPrices(Dictionary<string, double[]> costs) => _costs = costs;

    /// <summary>No prices: an upgrade has no known cost, so it is not offered.</summary>
    public static readonly FacilityPrices None = new(new Dictionary<string, double[]>());

    /// <summary>The prices of the roster's upgradable buildings.</summary>
    public static FacilityPrices FromCatalogue(FacilityCatalogue catalogue)
    {
        var costs = new Dictionary<string, double[]>();
        foreach (var node in catalogue.Nodes)
        {
            if (node.Levels is not { Count: > 0 } levels || !node.IsUpgradable)
                continue;
            var list = new double[levels.Count];
            for (var i = 0; i < list.Length; i++)
                list[i] = levels[i].Cost;
            costs[node.Name] = list;
        }
        return new FacilityPrices(costs);
    }

    /// <summary>Prices from plain numbers (tests): the cost of levels 1, 2 and 3 of each named building.</summary>
    public static FacilityPrices Of(IReadOnlyDictionary<string, double[]> costs)
    {
        var copy = new Dictionary<string, double[]>();
        foreach (var pair in costs)
            copy[pair.Key] = (double[])pair.Value.Clone();
        return new FacilityPrices(copy);
    }

    /// <summary>What an upgrade to <paramref name="level"/> costs, or null for level 1, a level the building does not have, or a building with no price.</summary>
    public double? UpgradeCost(string building, int level) =>
        level >= 2 && _costs.TryGetValue(building, out var list) && level <= list.Length ? list[level - 1] : null;

    /// <summary>True when any price is known.</summary>
    public bool Any => _costs.Count > 0;
}
