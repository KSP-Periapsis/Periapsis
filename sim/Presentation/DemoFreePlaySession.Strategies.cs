// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Parts;
using Periapsis.Data.Strategies;
using Periapsis.Sim.Career;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Save;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 424 (career step 12): the session's side of strategies. It binds the <see cref="StrategyEngine"/> to the game's funds, reputation, science and Administration limits, puts it into the reward
/// pipeline (<see cref="CareerRewards.Modifiers"/>) and the science ledger's banking, and lets the launch charge, a part's entry cost and the recovery payout read it. Sandbox and Science mode never bind it.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The install's strategy definitions (set by the session bootstrap).</summary>
    public StrategyCatalogue? StrategyCatalogue { get; set; }

    /// <summary>The words of strategies (the install's dictionary); keys until the host sets it.</summary>
    public StrategyTexts StrategyTexts { get; set; } = StrategyTexts.Plain;

    /// <summary>The strategies of a career game, or null (sandbox, science, or not yet bound).</summary>
    public StrategyEngine? Strategies { get; private set; }

    /// <summary>True when this is a career game with a bound strategy engine.</summary>
    public bool StrategiesActive => Strategies is not null && GameModeRules.HasStrategies(_gameMode);

    /// <summary>The largest commitment in percent the Administration's level allows, or null for 100 (plan 423's figures).</summary>
    public double? MaxCommitmentPercent => LimitsOf(FacilityBuildings.Administration).MaxCommitmentPercent;

    /// <summary>
    /// Binds the strategy engine to <paramref name="state"/> (the host calls it for a game whose mode has strategies, after <see cref="BindContracts"/>). Does nothing without <see cref="StrategyCatalogue"/>.
    /// The engine joins the reward pipeline when the game has one.
    /// </summary>
    public void BindStrategies(CareerState state, Action? save)
    {
        if (StrategyCatalogue is not { } catalogue || !GameModeRules.HasStrategies(_gameMode))
            return;
        var engine = new StrategyEngine(state, catalogue, () => World.UniversalTime, save)
        {
            Texts = StrategyTexts,
            MaxActive = () => ActiveStrategyLimit,
            MaxCommitmentPercent = () => MaxCommitmentPercent,
            Funds = _funds,
            Reputation = Reputation,
            ScienceBalance = () => RealScienceLedger?.Balance ?? 0.0,
            SpendScience = points => RealScienceLedger?.TrySpend(points) ?? false,
            AddScience = points => RealScienceLedger?.Add(points),
        };
        engine.Noted += note => PostMessage(MessageCategory.General, MessageSeverity.Info, note, toast: true);
        Strategies = engine;
        if (Rewards is { } rewards)
        {
            rewards.Modifiers.Add(engine);
            rewards.Applied += applied =>
            {
                if (applied.Reward.Notes is { Count: > 0 } notes)
                    PostMessage(MessageCategory.General, MessageSeverity.Info, Txt.Get("#PERI_st_changed", applied.Reward.Label), string.Join("\n", notes));
            };
        }
        // Field science (a transmission, a recovery) is banked by the ledger; what a strategy converts away is not banked there.
        if (RealScienceLedger is { } ledger)
            ledger.PointsFilter = (kind, points) => engine.FieldScience(kind == ScienceEventKind.Transmitted ? StrategyReasons.ScienceTransmission : StrategyReasons.VesselRecovery, points);
    }

    /// <summary>The strategy engine's clock work (a strategy past its longest duration ends); called with the contracts' clock.</summary>
    private void TickStrategies()
    {
        if (StrategiesActive)
            _ = Strategies!.Active;
    }

    /// <summary>What a launch of <paramref name="cost"/> takes now: the craft's launch charge with the strategies' discount (plan 424).</summary>
    public double LaunchChargeOf(CraftCost cost) => cost.LaunchCharge * (Strategies?.ChargeFactor(StrategyReasons.VesselRollout) ?? 1.0);

    /// <summary>A part's entry cost with the strategies' discount (plan 424).</summary>
    public double EntryCostOf(PartDefinition part) => (part.EntryCost ?? 0.0) * (Strategies?.ChargeFactor(StrategyReasons.RnDPartPurchase) ?? 1.0);

    /// <summary>
    /// Plan 427: what the strategies in force do to a charge of <paramref name="funds"/> for <paramref name="reason"/>, in words for the editor's readout and a part's tooltip ("strategy -25 %, costs 3 reputation"),
    /// or null when none touches it (or no strategy is in force).
    /// </summary>
    public string? StrategyChargeNote(string reason, double funds)
    {
        if (Strategies is null || funds <= 0.5)
            return null;
        var (charged, reputation) = Strategies.QuoteCharge(reason, funds);
        if (System.Math.Abs(charged - funds) < 0.5 && System.Math.Abs(reputation) < 0.05)
            return null;
        var percent = (charged / funds - 1.0) * 100.0;
        var text = Txt.Get("#PERI_st_charge", (percent < 0.0 ? "-" : "+") + System.Math.Abs(percent).ToString("0.#", CultureInfo.InvariantCulture));
        if (System.Math.Abs(reputation) >= 0.05)
            text += ", " + Txt.Get(reputation < 0.0 ? "#PERI_st_costs_rep" : "#PERI_st_gives_rep", System.Math.Abs(reputation).ToString("0.#", CultureInfo.InvariantCulture));
        return text;
    }

    /// <summary>The line the Administration building gives when it has nothing to offer in this game mode, or null when it does.</summary>
    public string? AdministrationNotice => StrategiesActive ? null : GameModeRules.HasStrategies(_gameMode) ? Txt.Get("#PERI_st_unreadable") : Txt.Get("#PERI_st_career_only");
}
