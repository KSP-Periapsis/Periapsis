// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Career;
using Txt = Periapsis.Data.Localization.OwnText;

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
        var inHand = Txt.Get("#PERI_l4_adm_in_hand", (session.Funds?.Balance ?? 0.0).ToString("N0", Inv), session.ScienceBalance.ToString("N0", Inv), (session.Reputation?.Value ?? 0.0).ToString("N0", Inv));
        var header = (max is { } m ? Txt.Get("#PERI_l4_adm_in_force_of", active.Count.ToString(Inv), m.ToString(Inv)) : Txt.Get("#PERI_l4_adm_in_force", active.Count.ToString(Inv)))
            + " " + Txt.Get("#PERI_l4_adm_largest", (engine.MaximumCommitment * 100.0).ToString("0", Inv))
            + " " + inHand;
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
            parts.Add(Txt.Get("#PERI_mc_x_funds", cost.Funds.ToString("N0", Inv)));
        if (cost.Science > 0.5)
            parts.Add(Txt.Get("#PERI_mc_x_science", cost.Science.ToString("N0", Inv)));
        if (cost.Reputation > 0.5)
            parts.Add(Txt.Get("#PERI_mc_x_reputation", cost.Reputation.ToString("N0", Inv)));
        var costLine = Txt.Get("#PERI_l4_adm_cost", parts.Count == 0 ? Txt.Get("#PERI_l4_adm_nothing") : string.Join(", ", parts));
        var requires = Txt.Get("#PERI_l4_adm_needs_rep", StrategyEngine.RequiredReputation(def).ToString("0", Inv));
        string duration;
        if (StrategyEngine.IsInstant(def))
            duration = Txt.Get("#PERI_l4_adm_once");
        else
        {
            var least = StrategyEngine.LeastDays(def, c);
            var longest = StrategyEngine.LongestDays(def, c);
            duration = least > 0.5
                ? Txt.Get(longest > 0.5 ? "#PERI_l4_adm_least_longest" : "#PERI_l4_adm_least", least.ToString("0", Inv), longest.ToString("0", Inv))
                : Txt.Get(longest > 0.5 ? "#PERI_l4_adm_any_longest" : "#PERI_l4_adm_any", longest.ToString("0", Inv));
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
