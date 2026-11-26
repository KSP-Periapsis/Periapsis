// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>What the parts grid can be ordered by (plan 1230; the original's sort buttons). Name is the default.</summary>
public enum PartSortKey
{
    Name,
    Mass,
    Cost,
    Size,
    /// <summary>Plan 2074: an engine's max thrust (kN). Offered by the editor only where engines are listed; a part with no engine sorts last.</summary>
    Thrust,
    /// <summary>Plan 2074: an engine's vacuum specific impulse (s). Offered by the editor only where engines are listed; a part with no engine sorts last.</summary>
    Isp,
}

/// <summary>
/// The catalogue panel's rules (plan 274), shared by the Unity and Godot heads: which category a part is listed under, the fixed section order, the
/// catch-all, the search, and the order within a category. The display name is the head's (it needs the localisation dictionary), passed in as a function.
/// Section order is docs/10-presentation-layer.md section 1.6.
/// </summary>
public static class PartCatalogueQuery
{
    /// <summary>The fixed category order; a part whose category is not here (or has none) is listed under <see cref="CatchAllCategory"/>, last.</summary>
    public static readonly IReadOnlyList<string> FixedCategories = new[]
    {
        "Aero", "FuelTank", "Engine", "Utility", "Structural", "Pods", "Coupling", "Electrical", "Science", "Ground", "Cargo", "Thermal",
        "Payload", "Communication", "Control", "Robotics",
    };

    /// <summary>The section for a part with no category or an unknown one.</summary>
    public const string CatchAllCategory = "Other";

    // "Propulsion" is not a genuine separate section: every part carrying it in the reference install is fuel-tank-like (folder Parts/FuelTank/*, or in one
    // case a nose cone with a LiquidFuel resource and no engine module), so it folds into FuelTank (function over skin, docs/10 section 1.6).
    private static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Propulsion"] = "FuelTank",
    };

    /// <summary>The section a part is listed under.</summary>
    public static string CategoryOf(PartDefinition part)
    {
        var category = part.Category;
        if (string.IsNullOrEmpty(category))
            return CatchAllCategory;
        // Plan 1471: a number is the original's PartCategories value (B9 Aerospace HX writes `category = 2`: Structural), read as the name it stands for.
        if (int.TryParse(category.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number))
            category = NumericCategories.TryGetValue(number, out var named) ? named : category;
        // Plan 1471: "Propulsion" is the original's combined filter for engines and tanks, so a part carrying it is listed by what it does: a part with an engine module
        // is an engine (Near Future's electric engines say Propulsion and were folded into the tanks), any other part is tank-like.
        if (string.Equals(category, "Propulsion", StringComparison.Ordinal) && HasEngineModule(part))
            return "Engine";
        if (Aliases.TryGetValue(category, out var aliased))
            category = aliased;
        foreach (var fixedCategory in FixedCategories)
        {
            if (string.Equals(fixedCategory, category, StringComparison.Ordinal))
                return fixedCategory;
        }
        return CatchAllCategory;
    }

    /// <summary>
    /// The original's <c>PartCategories</c> enum values by number (order from the public modding documentation, <b>[P]</b>: not checked against the game's own files; the
    /// only numeric values in the modded test copy are 28 B9 Aerospace HX parts with 2, which a shared Structural reading fits). -1 is "none" and is handled by <see cref="PartDefinition.HiddenFromCatalogue"/>.
    /// </summary>
    private static readonly IReadOnlyDictionary<int, string> NumericCategories = new Dictionary<int, string>
    {
        [0] = "Propulsion", [1] = "Control", [2] = "Structural", [3] = "Aero", [4] = "Utility", [5] = "Science", [6] = "Pods", [7] = "FuelTank", [8] = "Engine",
        [9] = "Communication", [10] = "Electrical", [11] = "Ground", [12] = "Thermal", [13] = "Payload", [14] = "Coupling", [15] = "Cargo", [16] = "Robotics",
    };

    private static bool HasEngineModule(PartDefinition part) =>
        part.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } names && names[0].Trim() is { } m && (m.StartsWith("ModuleEngines", StringComparison.Ordinal) || Modules.ModuleBehaviourRegistry.IsEngine(m)));

    /// <summary>Parts grouped by section, each section's parts sorted by display name (ordinal, case-insensitive), then by part name for a tie.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<PartDefinition>> GroupByCategory(IEnumerable<PartDefinition> parts, Func<PartDefinition, string> displayName)
    {
        var groups = new Dictionary<string, List<PartDefinition>>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var key = CategoryOf(part);
            if (!groups.TryGetValue(key, out var list))
                groups[key] = list = new List<PartDefinition>();
            list.Add(part);
        }
        var result = new Dictionary<string, IReadOnlyList<PartDefinition>>(StringComparer.Ordinal);
        foreach (var (key, list) in groups)
            result[key] = Sort(list, displayName);
        return result;
    }

    /// <summary>The sections that have parts, in the fixed order with the catch-all last (the category bar's buttons).</summary>
    public static IReadOnlyList<string> CategoriesWithParts(IEnumerable<PartDefinition> parts)
    {
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
            present.Add(CategoryOf(part));
        var ordered = new List<string>();
        foreach (var category in FixedCategories)
        {
            if (present.Contains(category))
                ordered.Add(category);
        }
        if (present.Contains(CatchAllCategory))
            ordered.Add(CatchAllCategory);
        return ordered;
    }

    /// <summary>Sorts by display name (ordinal, case-insensitive), then by part name, so the order never depends on the input's.</summary>
    public static IReadOnlyList<PartDefinition> Sort(IEnumerable<PartDefinition> parts, Func<PartDefinition, string> displayName)
    {
        var list = new List<PartDefinition>(parts);
        list.Sort((a, b) =>
        {
            var c = string.Compare(displayName(a), displayName(b), StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
        });
        return list;
    }

    /// <summary>
    /// The parts in the order of <paramref name="key"/> (the original's sort buttons: name, mass, cost, size), ties broken by the name order of <see cref="Sort"/>.
    /// Descending is the exact reverse of ascending. A part with no mass or cost sorts as 0; a part with no size profile sorts after every sized one when ascending.
    /// </summary>
    public static IReadOnlyList<PartDefinition> SortBy(IEnumerable<PartDefinition> parts, Func<PartDefinition, string> displayName, PartSortKey key, bool descending)
    {
        var byName = Sort(parts, displayName);
        if (key is PartSortKey.Thrust or PartSortKey.Isp)
            return SortByEngineValue(byName, key == PartSortKey.Thrust ? PartInfoLines.EngineMaxThrustKn : PartInfoLines.EngineVacuumIsp, descending);        IReadOnlyList<PartDefinition> ordered = key switch
        {
            PartSortKey.Mass => byName.OrderBy(p => p.MassTonnes ?? 0.0).ToList(),
            PartSortKey.Cost => byName.OrderBy(p => p.Cost ?? 0.0).ToList(),
            PartSortKey.Size => byName.OrderBy(PartSizeRules.SizeRank).ToList(),
            _ => byName,
        };
        if (!descending)
            return ordered;
        var reversed = ordered.ToList();
        reversed.Reverse();
        return reversed;
    }

    /// <summary>
    /// Plan 2074: the thrust or Isp order. The parts that have the value come first, ordered by it (ascending, or its exact reverse); the parts with no engine value
    /// follow in name order whichever way the list runs, so an engine-less part is always last.
    /// </summary>
    private static IReadOnlyList<PartDefinition> SortByEngineValue(IReadOnlyList<PartDefinition> byName, Func<PartDefinition, double?> value, bool descending)
    {
        var valued = new List<(PartDefinition Part, double Value)>();
        var without = new List<PartDefinition>();
        foreach (var part in byName)
        {
            if (value(part) is { } v)
                valued.Add((part, v));
            else
                without.Add(part);
        }
        // OrderBy is stable, so equal values keep the name order of byName.
        var ordered = valued.OrderBy(x => x.Value).Select(x => x.Part).ToList();
        if (descending)
            ordered.Reverse();
        ordered.AddRange(without);
        return ordered;
    }

    /// <summary>
    /// The parts a search shows: every term (split on whitespace) must appear, case-insensitively, in the display name, the part name or the category. An empty
    /// search keeps all. With <paramref name="category"/> only that section's parts are kept.
    /// </summary>
    public static IReadOnlyList<PartDefinition> Filter(IEnumerable<PartDefinition> parts, Func<PartDefinition, string> displayName, string? search = null, string? category = null)
    {
        var terms = string.IsNullOrWhiteSpace(search)
            ? Array.Empty<string>()
            : search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<PartDefinition>();
        foreach (var part in parts)
        {
            if (category is not null && !string.Equals(CategoryOf(part), category, StringComparison.Ordinal))
                continue;
            if (terms.Length > 0)
            {
                var haystack = displayName(part) + "\n" + part.Name + "\n" + CategoryOf(part);
                var all = true;
                foreach (var term in terms)
                {
                    if (haystack.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        all = false;
                        break;
                    }
                }
                if (!all)
                    continue;
            }
            kept.Add(part);
        }
        return Sort(kept, displayName);
    }
}
