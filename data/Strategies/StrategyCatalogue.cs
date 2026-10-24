// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Data.Strategies;

/// <summary>A value that runs from <see cref="Min"/> at no commitment to <see cref="Max"/> at full commitment (a strategy cfg writes it as <c>xMin</c> and <c>xMax</c>, or as one plain <c>x</c>).</summary>
public readonly record struct StrategyRange(double Min, double Max)
{
    /// <summary>The value at commitment <paramref name="t"/> (0 to 1, clamped): linear from <see cref="Min"/> to <see cref="Max"/>.</summary>
    public double At(double t) => Min + (Max - Min) * Math.Min(1.0, Math.Max(0.0, t));

    /// <summary>True when the value does not depend on the commitment.</summary>
    public bool IsFixed => Min == Max;
}

/// <summary>The three currencies a strategy moves.</summary>
public enum StrategyCurrency
{
    Funds,

    Science,

    Reputation,
}

/// <summary>What an <c>EFFECT</c> node of a strategy does.</summary>
public enum StrategyEffectKind
{
    /// <summary>A share of an income stream of one currency is turned into another currency at a rate (<c>CurrencyConverter</c>).</summary>
    CurrencyConverter,

    /// <summary>A share of the stock of one currency is exchanged for another once, at activation (<c>CurrencyExchanger</c>).</summary>
    CurrencyExchanger,

    /// <summary>A currency amount is multiplied or added to for some reasons (<c>CurrencyOperation</c>).</summary>
    CurrencyOperation,

    /// <summary>A named game value is scaled (<c>ValueModifier</c>: the recovery bounds).</summary>
    ValueModifier,
}

/// <summary>
/// One <c>EFFECT</c> node (plan 424, career step 12), exactly as the file states it. The fields a kind does not use stay at their defaults. <see cref="Reasons"/> are the <c>AffectReasons</c> names
/// (<c>ContractReward</c>, <c>Progression</c>, <c>ScienceTransmission</c>, <c>VesselRecovery</c>, <c>VesselRollout</c>, ...); empty when the node names none.
/// </summary>
public sealed record StrategyEffectDef(
    StrategyEffectKind Kind,
    StrategyCurrency? Input,
    StrategyCurrency? Output,
    StrategyCurrency? Currency,
    string Operation,
    string ValueId,
    StrategyRange Share,
    StrategyRange Rate,
    StrategyRange Value,
    IReadOnlyList<string> Reasons,
    string DescriptionKey);

/// <summary>One <c>STRATEGY</c> node. Durations are in days and the reputation range is the one the file gives; see the specification for how each is read.</summary>
public sealed record StrategyDef(
    string Name,
    string TitleKey,
    string DescriptionKey,
    string Department,
    string Icon,
    string GroupTag,
    StrategyRange LeastDuration,
    StrategyRange LongestDuration,
    StrategyRange RequiredReputation,
    StrategyRange CostFunds,
    StrategyRange CostScience,
    StrategyRange CostReputation,
    bool HasFactorSlider,
    double FactorDefault,
    int FactorSteps,
    IReadOnlyList<StrategyEffectDef> Effects);

/// <summary>One <c>STRATEGY_DEPARTMENT</c> node: its head and the keys of its words.</summary>
public sealed record StrategyDepartmentDef(string Name, string TitleKey, string DescriptionKey, string HeadNameKey, string HeadImage, string Avatar, (int R, int G, int B) Color);

/// <summary>
/// The strategies of the install (plan 424, career step 12): <c>GameData/Squad/Strategies/Strategies.cfg</c> (the strategies with their costs, durations, commitment curves and effects) and
/// <c>Departments.cfg</c> (the four departments). Read at run time and never baked in; whatever could not be read is listed in <see cref="Problems"/>.
/// </summary>
public sealed class StrategyCatalogue
{
    public StrategyCatalogue(IReadOnlyList<StrategyDepartmentDef> departments, IReadOnlyList<StrategyDef> strategies, IReadOnlyList<string> problems)
    {
        Departments = departments;
        Strategies = strategies;
        Problems = problems;
    }

    /// <summary>The departments in file order.</summary>
    public IReadOnlyList<StrategyDepartmentDef> Departments { get; }

    /// <summary>The strategies in file order.</summary>
    public IReadOnlyList<StrategyDef> Strategies { get; }

    public IReadOnlyList<string> Problems { get; }

    public StrategyDef? Find(string name) => Strategies.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal));

    public StrategyDepartmentDef? FindDepartment(string name) => Departments.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.Ordinal));

    /// <summary>The strategies of one department, in file order.</summary>
    public IEnumerable<StrategyDef> OfDepartment(string department) => Strategies.Where(s => string.Equals(s.Department, department, StringComparison.Ordinal));

    /// <summary>Reads the two files under <paramref name="installRoot"/>; the departments file is optional (the strategies still load).</summary>
    public static StrategyCatalogue FromInstall(string installRoot)
    {
        Guard.ThrowIfNull(installRoot);
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot));
    }

    /// <summary>Plan 625: every top-level <c>STRATEGY_DEPARTMENT</c> and <c>STRATEGY</c> node of the database, a mod's too.</summary>
    public static StrategyCatalogue FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        return FromNodes(
            new List<string>(),
            database.TopLevel("STRATEGY_DEPARTMENT").Select(e => e.Node),
            database.TopLevel("STRATEGY").Select(e => e.Node));
    }

    public static StrategyCatalogue FromText(string strategiesText, string? departmentsText = null)
    {
        var problems = new List<string>();
        var departmentNodes = new List<ConfigNode>();
        if (departmentsText is not null)
        {
            var parsedDepartments = ConfigParser.Parse(departmentsText);
            foreach (var d in parsedDepartments.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
                problems.Add("Departments.cfg: " + d);
            departmentNodes.AddRange((parsedDepartments.File?.Nodes ?? Enumerable.Empty<ConfigNode>()).Where(n => string.Equals(n.Name.Trim(), "STRATEGY_DEPARTMENT", StringComparison.Ordinal)));
        }

        var parsed = ConfigParser.Parse(strategiesText);
        foreach (var d in parsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
            problems.Add("Strategies.cfg: " + d);
        return FromNodes(problems, departmentNodes, (parsed.File?.Nodes ?? Enumerable.Empty<ConfigNode>()).Where(n => string.Equals(n.Name.Trim(), "STRATEGY", StringComparison.Ordinal)));
    }

    private static StrategyCatalogue FromNodes(List<string> problems, IEnumerable<ConfigNode> departmentNodes, IEnumerable<ConfigNode> strategyNodes)
    {
        var departments = new List<StrategyDepartmentDef>();
        var strategies = new List<StrategyDef>();
        foreach (var node in departmentNodes)
            departments.Add(ReadDepartment(node, problems));
        foreach (var node in strategyNodes)
            if (ReadStrategy(node, problems) is { } def)
                strategies.Add(def);
        if (strategies.Count == 0)
            problems.Add("Strategies.cfg: no STRATEGY node");
        return new StrategyCatalogue(departments, strategies, problems);
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    private static StrategyDepartmentDef ReadDepartment(ConfigNode node, List<string> problems)
    {
        var color = Text(node, "color").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var rgb = (0, 0, 0);
        if (color.Length == 3 && int.TryParse(color[0], out var r) && int.TryParse(color[1], out var g) && int.TryParse(color[2], out var b))
            rgb = (r, g, b);
        else
            problems.Add("department '" + Text(node, "name") + "': colour not read");
        return new StrategyDepartmentDef(Text(node, "name"), Text(node, "title"), Text(node, "desc"), Text(node, "headName"), Text(node, "headImage"), Text(node, "avatar"), rgb);
    }

    private static StrategyDef? ReadStrategy(ConfigNode node, List<string> problems)
    {
        var name = Text(node, "name");
        if (name.Length == 0)
        {
            problems.Add("a STRATEGY node has no name");
            return null;
        }
        var effects = new List<StrategyEffectDef>();
        foreach (var child in node.Nodes.Where(n => string.Equals(n.Name.Trim(), "EFFECT", StringComparison.Ordinal)))
            if (ReadEffect(name, child, problems) is { } effect)
                effects.Add(effect);
        var steps = (int)Math.Round(Number(node, "factorSliderSteps", 20.0));
        return new StrategyDef(
            name,
            Text(node, "title"),
            Text(node, "desc"),
            Text(node, "department"),
            Text(node, "icon"),
            Text(node, "groupTag"),
            Range(node, "minLeastDuration", "maxLeastDuration"),
            Range(node, "minLongestDuration", "maxLongestDuration"),
            Range(node, "requiredReputationMin", "requiredReputationMax"),
            Spread(node, "initialCostFunds"),
            Spread(node, "initialCostScience"),
            Spread(node, "initialCostReputation"),
            string.Equals(Text(node, "hasFactorSlider"), "True", StringComparison.OrdinalIgnoreCase),
            Number(node, "factorSliderDefault", 0.05),
            steps > 0 ? steps : 20,
            effects);
    }

    private static StrategyEffectDef? ReadEffect(string strategy, ConfigNode node, List<string> problems)
    {
        var kindName = Text(node, "name");
        if (!Enum.TryParse(kindName, out StrategyEffectKind kind))
        {
            problems.Add("strategy '" + strategy + "': effect '" + kindName + "' is not known");
            return null;
        }
        var reasons = Text(node, "AffectReasons").Split(',').Select(r => r.Trim()).Where(r => r.Length > 0).ToList();
        return new StrategyEffectDef(
            kind,
            Currency(strategy, node, "input", problems),
            Currency(strategy, node, "output", problems),
            Currency(strategy, node, "currency", problems),
            Text(node, "operation"),
            Text(node, "valueId"),
            new StrategyRange(Number(node, "minShare", 0.0), Number(node, "maxShare", 1.0)),
            new StrategyRange(Number(node, "minRate", 0.0), Number(node, "maxRate", 0.0)),
            new StrategyRange(Number(node, "minValue", 0.0), Number(node, "maxValue", 0.0)),
            reasons,
            Text(node, "effectDescription"));
    }

    private static StrategyCurrency? Currency(string strategy, ConfigNode node, string key, List<string> problems)
    {
        var text = Text(node, key);
        if (text.Length == 0)
            return null;
        if (Enum.TryParse(text, out StrategyCurrency currency))
            return currency;
        problems.Add("strategy '" + strategy + "': currency '" + text + "' is not known");
        return null;
    }

    /// <summary>The value of a key with a trailing comment (<c>// ...</c>) removed, trimmed; empty when absent.</summary>
    private static string Text(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        if (values.Count == 0)
            return "";
        var text = values[0];
        var cut = text.IndexOf("//", StringComparison.Ordinal);
        return (cut >= 0 ? text.Substring(0, cut) : text).Trim();
    }

    private static double Number(ConfigNode node, string key, double fallback)
    {
        var text = Text(node, key);
        return text.Length > 0 && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
    }

    private static bool Has(ConfigNode node, string key) => node.GetValues(key).Count > 0;

    /// <summary>A range written as two keys; a missing end is the other end, both missing is zero.</summary>
    private static StrategyRange Range(ConfigNode node, string minKey, string maxKey)
    {
        var hasMin = Has(node, minKey);
        var hasMax = Has(node, maxKey);
        var min = Number(node, minKey, 0.0);
        var max = Number(node, maxKey, 0.0);
        if (hasMin && !hasMax)
            max = min;
        else if (hasMax && !hasMin)
            min = max;
        return new StrategyRange(min, max);
    }

    /// <summary>A range written as <c>xMin</c> and <c>xMax</c>, or as one plain <c>x</c>.</summary>
    private static StrategyRange Spread(ConfigNode node, string key)
    {
        if (Has(node, key))
        {
            var v = Number(node, key, 0.0);
            return new StrategyRange(v, v);
        }
        return Range(node, key + "Min", key + "Max");
    }
}
