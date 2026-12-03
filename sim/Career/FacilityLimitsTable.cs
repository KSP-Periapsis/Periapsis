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
/// component holds none and no other file was found to (docs/17 section 5.4 lists the searches). Plan 423 fills <see cref="Default"/> from the wiki (<c>[P]</c>, secondary source); a stat with no value
/// is not limited. A figure is entered as a limits text line (<see cref="Parse"/>: <c>building level key value</c>) or as a row here, citing the observation record.
/// </summary>
public sealed class FacilityLimitsTable
{
    private readonly Dictionary<(string Building, int Level), FacilityLimits> _byLevel = new();
    private readonly Dictionary<string, int> _topLevel = new();

    /// <summary>Every row, including the ones with no value (the owner-observation list).</summary>
    public IReadOnlyList<FacilityLimitRow> Rows { get; }

    /// <summary>A table over <paramref name="rows"/>.</summary>
    public FacilityLimitsTable(IEnumerable<FacilityLimitRow> rows)
    {
        var all = new List<FacilityLimitRow>(rows);
        Rows = all;
        foreach (var row in all)
        {
            // Plan 1666: a building's rows may run past level 3 (a facility-level mod's extra levels).
            if (!_topLevel.TryGetValue(row.Building, out var top) || row.Level > top)
                _topLevel[row.Building] = row.Level;
            if (row.Value is not { } value)
                continue;
            var key = (row.Building, row.Level);
            _byLevel[key] = (_byLevel.TryGetValue(key, out var existing) ? existing : FacilityLimits.None).With(row.Key, value);
        }
    }

    /// <summary>The limits of a building at a level (levels outside 1 to the building's highest row are clamped); <see cref="FacilityLimits.None"/> when no figure is recorded.</summary>
    public FacilityLimits For(string building, int level)
    {
        var top = _topLevel.TryGetValue(building, out var t) ? t : FacilityBuildings.MaxLevel;
        var clamped = System.Math.Clamp(level, FacilityBuildings.MinLevel, top);
        return _byLevel.TryGetValue((building, clamped), out var limits) ? limits : FacilityLimits.None;
    }

    /// <summary>
    /// Plan 2160: this table with every (building, key) that <paramref name="replacement"/> names replaced by the replacement's rows (all its levels, a null value being
    /// "no limit"); every other row stays. A host's mod that answers a limit gives its rows this way (<see cref="Periapsis.Sim.World.IExternalFacilityLevels"/>).
    /// </summary>
    public FacilityLimitsTable WithRows(IReadOnlyList<FacilityLimitRow> replacement)
    {
        var named = new HashSet<(string, string)>();
        foreach (var row in replacement)
            named.Add((row.Building, row.Key));
        var rows = new List<FacilityLimitRow>();
        foreach (var row in Rows)
        {
            if (!named.Contains((row.Building, row.Key)))
                rows.Add(row);
        }
        rows.AddRange(replacement);
        return new FacilityLimitsTable(rows);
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
    /// The table the game ships: a row for every stat of every level of every building (the keys are the install's own stat tags), a row carries its figure and the wiki page, or no value and the source
    /// <c>[none]</c>. Each note names the observation that fills it: the number on that level's upgrade tooltip.
    /// </summary>
    public static FacilityLimitsTable Default { get; } = BuildDefault();

    /// <summary>The table the running game uses; the head replaces it when a limits file is given (the harness uses a fixture to show the enforcement), and a test sets it back.</summary>
    public static FacilityLimitsTable Current { get; set; } = Default;

    private const string WikiBase = "https://wiki.kerbalspaceprogram.com/wiki/";

    /// <summary>
    /// The figures of plan 423 <c>[P]</c>: the wiki's building pages (owner-approved secondary source, 2026-10-20), by building then stat: the value at levels 1, 2 and 3, null at a level being
    /// "unlimited" (no limit, flag true). A stat missing here has no figure (its row stays <c>[none]</c>): the tracked object class and the tracking station's own manoeuvre-node
    /// stat (the wiki gates nodes by mission control's flight planning).
    /// </summary>
    private static (string Building, string Key, double?[] Levels, string Page)[] Wiki => new (string Building, string Key, double?[] Levels, string Page)[]
    {
        (FacilityBuildings.Vab, FacilityLimitKeys.MaxParts, new double?[] { 30, 255, null }, "Vehicle_Assembly_Building"),
        (FacilityBuildings.Vab, FacilityLimitKeys.ActionGroups, new double?[] { 0, 1, 1 }, "Vehicle_Assembly_Building"),
        (FacilityBuildings.Vab, FacilityLimitKeys.CustomActionGroups, new double?[] { 0, 0, 1 }, "Vehicle_Assembly_Building"),
        (FacilityBuildings.Sph, FacilityLimitKeys.MaxParts, new double?[] { 30, 255, null }, "Spaceplane_Hangar"),
        (FacilityBuildings.Sph, FacilityLimitKeys.ActionGroups, new double?[] { 0, 1, 1 }, "Spaceplane_Hangar"),
        (FacilityBuildings.Sph, FacilityLimitKeys.CustomActionGroups, new double?[] { 0, 0, 1 }, "Spaceplane_Hangar"),
        (FacilityBuildings.LaunchPad, FacilityLimitKeys.MaxMassTonnes, new double?[] { 18, 140, null }, "Launch_Pad"),
        (FacilityBuildings.LaunchPad, FacilityLimitKeys.MaxHeightMetres, new double?[] { 20, 36, null }, "Launch_Pad"),
        (FacilityBuildings.LaunchPad, FacilityLimitKeys.MaxWidthMetres, new double?[] { 21.2, 39.6, null }, "Launch_Pad"),
        (FacilityBuildings.Runway, FacilityLimitKeys.MaxMassTonnes, new double?[] { 18, 140, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.Runway, FacilityLimitKeys.MaxHeightMetres, new double?[] { 15, 28, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.Runway, FacilityLimitKeys.MaxWidthMetres, new double?[] { 15, 28, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.Runway, FacilityLimitKeys.MaxLengthMetres, new double?[] { 20, 36, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.TrackingStation, FacilityLimitKeys.PatchedConics, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        // Plan 444: the deep space network's range in metres, 2 Gm, 50 Gm and 250 Gm (the wiki's CommNet page, [P]).
        (FacilityBuildings.TrackingStation, FacilityLimitKeys.DsnPower, new double?[] { 2e9, 5e10, 2.5e11 }, "CommNet"),
        // Plan 772 (owner observation, [H]; the page is only the row's source label): unowned objects are detected from level 3; 1 = detected. The install's tag is UnownedObjects, the figure is in no file.
        (FacilityBuildings.TrackingStation, FacilityLimitKeys.TrackedObjectClass, new double?[] { 0, 0, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.ResearchAndDevelopment, FacilityLimitKeys.ScienceLimit, new double?[] { 100, 500, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.ResearchAndDevelopment, FacilityLimitKeys.EvaSurfaceSamples, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.ResearchAndDevelopment, FacilityLimitKeys.ResourceTransfer, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.AstronautComplex, FacilityLimitKeys.MaxCrew, new double?[] { 5, 12, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.AstronautComplex, FacilityLimitKeys.Eva, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.AstronautComplex, FacilityLimitKeys.EvaFlags, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.MissionControl, FacilityLimitKeys.MaxContracts, new double?[] { 2, 7, null }, "Kerbal_Space_Center"),
        (FacilityBuildings.MissionControl, FacilityLimitKeys.FlightPlanning, new double?[] { 0, 1, 1 }, "Kerbal_Space_Center"),
        (FacilityBuildings.Administration, FacilityLimitKeys.MaxStrategies, new double?[] { 1, 3, 5 }, "Kerbal_Space_Center"),
        (FacilityBuildings.Administration, FacilityLimitKeys.MaxCommitmentPercent, new double?[] { 25, 60, 100 }, "Kerbal_Space_Center"),
    };

    private static FacilityLimitsTable BuildDefault()
    {
        var wiki = new Dictionary<(string, string), (double?[] Levels, string Page)>();
        foreach (var (building, key, levels, page) in Wiki)
            wiki[(building, key)] = (levels, page);
        var rows = new List<FacilityLimitRow>();
        foreach (var building in FacilityBuildings.All)
        {
            foreach (var key in FacilityLimitKeys.For(building))
            {
                for (var level = FacilityBuildings.MinLevel; level <= FacilityBuildings.MaxLevel; level++)
                {
                    var label = FacilityLimitKeys.Label(key) + " of " + Periapsis.Sim.Presentation.HubFacilityRules.DisplayName(building) + " level " + level.ToString(CultureInfo.InvariantCulture);
                    if (wiki.TryGetValue((building, key), out var entry))
                    {
                        // A null level is "unlimited": no figure, the stat is open at that level (a flag reads as allowed).
                        rows.Add(new FacilityLimitRow(building, level, key, entry.Levels[level - 1], "[P] " + WikiBase + entry.Page,
                            entry.Levels[level - 1] is null ? label + ": unlimited (wiki)." : label + " (wiki, secondary source; an in-game tooltip reading would make it [OBS])."));
                    }
                    else
                    {
                        rows.Add(new FacilityLimitRow(building, level, key, null, "[none]",
                            "Not recorded: the " + label + " (no figure in the wiki notes; the stat limits nothing)."));
                    }
                }
            }
        }
        return new FacilityLimitsTable(rows);
    }

    /// <summary>
    /// Reads a limits text: one figure per line, <c>building level key value</c> separated by blanks (<c>#</c> starts a comment, a building is its roster node name or its display name without
    /// spaces, a flag's value is yes, no, 1 or 0, and <c>unlimited</c> is no limit at that level, over the default table's figure). The source of every row read this way is <paramref name="source"/>.
    /// A line that cannot be read is listed in <paramref name="problems"/> and skipped. The result holds the default's rows (the wiki figures, plan 423) for everything the text does not give.
    /// </summary>
    public static FacilityLimitsTable Parse(string text, string source, out IReadOnlyList<string> problems)
    {
        var issues = new List<string>();
        var given = new Dictionary<(string, int, string), double?>();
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
                given[(building, level, parts[2])] = null;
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
    private readonly Dictionary<string, int> _levelCounts;

    private FacilityPrices(Dictionary<string, double[]> costs, Dictionary<string, int>? levelCounts = null)
    {
        _costs = costs;
        _levelCounts = levelCounts ?? new Dictionary<string, int>();
    }

    /// <summary>
    /// Plan 1666: how many levels <paramref name="building"/> has (a facility-level mod may give a building more or fewer than the stock three): the count given
    /// to <see cref="Of"/>, else <see cref="FacilityBuildings.MaxLevel"/>.
    /// </summary>
    public int LevelCount(string building) =>
        _levelCounts.TryGetValue(building, out var n) && n >= FacilityBuildings.MinLevel ? n : FacilityBuildings.MaxLevel;

    /// <summary>The level counts given explicitly (plan 1666), by building.</summary>
    public IReadOnlyDictionary<string, int> LevelCounts => _levelCounts;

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
    public static FacilityPrices Of(IReadOnlyDictionary<string, double[]> costs, IReadOnlyDictionary<string, int>? levelCounts = null)
    {
        var copy = new Dictionary<string, double[]>();
        foreach (var pair in costs)
            copy[pair.Key] = (double[])pair.Value.Clone();
        var counts = new Dictionary<string, int>();
        if (levelCounts is not null)
            foreach (var pair in levelCounts)
                counts[pair.Key] = pair.Value;
        return new FacilityPrices(copy, counts);
    }

    /// <summary>
    /// Plan 1666: the level of a building with <paramref name="count"/> levels at the same fraction of its range as stock level <paramref name="stockLevel"/>
    /// (1 to 3) of three, rounded half to even (the facility-level mod's own reading). Identity for a three-level building.
    /// </summary>
    public static int FromStockLevel(int stockLevel, int count)
    {
        var s = System.Math.Clamp(stockLevel, FacilityBuildings.MinLevel, FacilityBuildings.MaxLevel);
        return 1 + (int)System.Math.Round((s - 1) * (count - 1) / (double)(FacilityBuildings.MaxLevel - 1), System.MidpointRounding.ToEven);
    }

    /// <summary>Plan 1666: the stock level (1 to 3, e.g. the building model drawn) at the same fraction of the range as <paramref name="level"/> of <paramref name="count"/>.</summary>
    public static int ToStockLevel(int level, int count)
    {
        if (count <= 1)
            return FacilityBuildings.MaxLevel;
        var l = System.Math.Clamp(level, FacilityBuildings.MinLevel, count);
        return 1 + (int)System.Math.Round((l - 1) * (FacilityBuildings.MaxLevel - 1) / (double)(count - 1), System.MidpointRounding.ToEven);
    }

    /// <summary>What an upgrade to <paramref name="level"/> costs, or null for level 1, a level the building does not have, or a building with no price.</summary>
    public double? UpgradeCost(string building, int level) =>
        level >= 2 && _costs.TryGetValue(building, out var list) && level <= list.Length ? list[level - 1] : null;

    /// <summary>True when any price is known.</summary>
    public bool Any => _costs.Count > 0;

    /// <summary>
    /// Plan 1898: these prices with the given buildings' costs replaced (and their level counts set to the lengths given); every other building keeps its own.
    /// A host's mod that re-prices a building supplies its list this way (<see cref="IExternalFacilityLevels"/>).
    /// </summary>
    public FacilityPrices WithCosts(IReadOnlyDictionary<string, double[]> costs)
    {
        var copy = new Dictionary<string, double[]>(_costs, System.StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(_levelCounts, System.StringComparer.Ordinal);
        foreach (var pair in costs)
        {
            copy[pair.Key] = (double[])pair.Value.Clone();
            counts[pair.Key] = pair.Value.Length;
        }
        return new FacilityPrices(copy, counts);
    }
}
