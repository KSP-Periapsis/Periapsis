// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Presentation;

/// <summary>One strategy in the Administration list (plan 424).</summary>
/// <param name="LockReason">Why it cannot be chosen yet (reputation), or null.</param>
/// <param name="Commitment">The commitment it is in force at, or null when it is not in force.</param>
public sealed record AdministrationStrategyRow(string Name, string Title, string? LockReason, bool Active, double? Commitment);

/// <summary>One department of the Administration list: its head, its words and its strategies.</summary>
public sealed record AdministrationDepartmentRow(string Name, string Title, string Head, string Description, IReadOnlyList<AdministrationStrategyRow> Strategies);

/// <summary>What the detail pane shows for a strategy at a commitment.</summary>
public sealed record AdministrationDetail(
    string Name,
    string Title,
    string Department,
    string Description,
    string CostLine,
    string RequiresLine,
    string DurationLine,
    IReadOnlyList<string> EffectLines,
    bool Active,
    double MinCommitment,
    double MaxCommitment,
    double DefaultCommitment,
    bool HasSlider,
    string? ActivationRefusal,
    string? DeactivationRefusal);

/// <summary>
/// What the Administration window shows (plan 424, career step 12), decided here so the window only draws it: the header line, the departments with their strategies and locks, the strategies in force, and
/// the detail of one strategy at a commitment (its effects at that commitment, its cost, why it cannot be activated or cancelled now).
/// </summary>
public sealed record AdministrationModel(
    string Header,
    string? Notice,
    IReadOnlyList<AdministrationDepartmentRow> Departments,
    IReadOnlyList<AdministrationStrategyRow> Active,
    string Signature)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static AdministrationModel Build(DemoFreePlaySession session)
    {
        if (!session.StrategiesActive || session.StrategyCatalogue is not { } catalogue)
            return new AdministrationModel(session.AdministrationNotice ?? "", session.AdministrationNotice, Array.Empty<AdministrationDepartmentRow>(), Array.Empty<AdministrationStrategyRow>(), "none");
        var engine = session.Strategies!;
        var texts = engine.Texts;
        var active = engine.Active;
        AdministrationStrategyRow Row(Periapsis.Data.Strategies.StrategyDef def)
        {
            var inForce = active.FirstOrDefault(a => a.Definition.Name == def.Name);
            return new AdministrationStrategyRow(def.Name, texts.Title(def), engine.LockReason(def), inForce is not null, inForce?.Entry.Commitment);
        }
        var departments = new List<AdministrationDepartmentRow>();
        foreach (var department in catalogue.Departments)
            departments.Add(new AdministrationDepartmentRow(department.Name, texts.DepartmentTitle(department), texts.DepartmentHead(department), texts.DepartmentDescription(department), catalogue.OfDepartment(department.Name).Select(Row).ToList()));
        // A strategy whose department the file does not list still appears, in a department of its own name.
        foreach (var group in catalogue.Strategies.Where(s => catalogue.FindDepartment(s.Department) is null).GroupBy(s => s.Department))
            departments.Add(new AdministrationDepartmentRow(group.Key, group.Key, "", "", group.Select(Row).ToList()));
        var inForceRows = active.Select(a => Row(a.Definition)).ToList();
        var max = engine.MaxActive();
        var header = "Strategies in force: " + active.Count.ToString(Inv) + (max is { } m ? " of " + m.ToString(Inv) : "")
            + ". Largest commitment: " + (engine.MaximumCommitment * 100.0).ToString("0", Inv) + " %."
            + " In hand: " + (session.Funds?.Balance ?? 0.0).ToString("N0", Inv) + " funds, " + session.ScienceBalance.ToString("N0", Inv) + " science, "
            + (session.Reputation?.Value ?? 0.0).ToString("N0", Inv) + " reputation.";
        var signature = header + "|" + string.Join(";", departments.SelectMany(d => d.Strategies).Select(s => s.Name + ":" + s.Active + ":" + s.LockReason));
        return new AdministrationModel(header, null, departments, inForceRows, signature);
    }

    /// <summary>The detail of strategy <paramref name="name"/> at <paramref name="commitment"/> (snapped to what the slider and the building allow), or null for a name the install does not have.</summary>
    public static AdministrationDetail? DetailOf(DemoFreePlaySession session, string name, double? commitment = null)
    {
        if (!session.StrategiesActive || session.StrategyCatalogue?.Find(name) is not { } def)
            return null;
        var engine = session.Strategies!;
        var texts = engine.Texts;
        var inForce = engine.ActiveOf(name);
        var min = StrategyEngine.MinimumCommitment(def);
        var max = System.Math.Max(min, engine.Snap(def, 1.0));
        var c = inForce?.Entry.Commitment ?? engine.Snap(def, commitment ?? def.FactorDefault);
        var cost = StrategyEngine.CostAt(def, c);
        var parts = new List<string>();
        if (cost.Funds > 0.5)
            parts.Add(cost.Funds.ToString("N0", Inv) + " funds");
        if (cost.Science > 0.5)
            parts.Add(cost.Science.ToString("N0", Inv) + " science");
        if (cost.Reputation > 0.5)
            parts.Add(cost.Reputation.ToString("N0", Inv) + " reputation");
        var costLine = "Cost to activate: " + (parts.Count == 0 ? "nothing" : string.Join(", ", parts));
        var requires = "Needs reputation " + StrategyEngine.RequiredReputation(def).ToString("0", Inv);
        string duration;
        if (StrategyEngine.IsInstant(def))
            duration = "Done once, when activated.";
        else
        {
            var least = StrategyEngine.LeastDays(def, c);
            var longest = StrategyEngine.LongestDays(def, c);
            duration = (least > 0.5 ? "Cannot be cancelled for " + least.ToString("0", Inv) + " days" : "Can be cancelled at any time")
                + (longest > 0.5 ? "; ends by itself after " + longest.ToString("0", Inv) + " days." : ".");
        }
        return new AdministrationDetail(
            name,
            texts.Title(def),
            DepartmentTitleOf(session, def),
            texts.Description(def),
            costLine,
            requires,
            duration,
            engine.Describe(def, c),
            inForce is not null,
            min,
            max,
            engine.Snap(def, def.FactorDefault),
            def.HasFactorSlider,
            inForce is null ? engine.ActivationRefusal(name, c) : null,
            inForce is not null ? engine.DeactivationRefusal(name) : null);
    }

    private static string DepartmentTitleOf(DemoFreePlaySession session, Periapsis.Data.Strategies.StrategyDef def) =>
        session.StrategyCatalogue?.FindDepartment(def.Department) is { } d ? session.Strategies!.Texts.DepartmentTitle(d) : def.Department;
}
