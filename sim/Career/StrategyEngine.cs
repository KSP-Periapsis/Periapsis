// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Newtonsoft.Json;
using Periapsis.Data.Strategies;

namespace Periapsis.Sim.Career;

/// <summary>One strategy in force, as <c>career.json</c> keeps it (plan 424).</summary>
public sealed class StrategyEntry
{
    [JsonProperty("name")]
    public string Name { get; set; } = "";

    /// <summary>The commitment it was activated at, 0 to 1 (fixed while it is in force: to change it, cancel and activate again).</summary>
    [JsonProperty("commitment")]
    public double Commitment { get; set; }

    /// <summary>The universal time it was activated.</summary>
    [JsonProperty("activatedUT")]
    public double ActivatedUT { get; set; }
}

/// <summary>The names a strategy's <c>AffectReasons</c> use for the places currency changes (plan 424); <see cref="Of(RewardReason)"/> maps the reward pipeline's reasons onto them.</summary>
public static class StrategyReasons
{
    public const string Progression = "Progression";

    public const string ContractAdvance = "ContractAdvance";

    public const string ContractReward = "ContractReward";

    public const string ContractPenalty = "ContractPenalty";

    public const string ScienceTransmission = "ScienceTransmission";

    public const string VesselRecovery = "VesselRecovery";

    public const string VesselRollout = "VesselRollout";

    public const string RnDPartPurchase = "RnDPartPurchase";

    public const string StructureRepair = "StructureRepair";

    public const string StructureConstruction = "StructureConstruction";

    /// <summary>The strategy reason of a reward, or null when no strategy can touch it (a person lost, the debug cheat). A failed, cancelled or declined contract is a contract penalty.</summary>
    public static string? Of(RewardReason reason) => reason switch
    {
        RewardReason.Milestone => Progression,
        RewardReason.ContractAdvance => ContractAdvance,
        RewardReason.ContractReward => ContractReward,
        RewardReason.ContractFailure or RewardReason.ContractCancel or RewardReason.ContractDecline => ContractPenalty,
        _ => null,
    };
}

/// <summary>The <c>valueId</c> names of the <c>ValueModifier</c> effects the rules read (plan 424).</summary>
public static class StrategyValueIds
{
    /// <summary>Scales the share of a vessel's value a recovery pays at the far end (the minimum recovery).</summary>
    public const string RecoveryMinimumDelta = "RecoveryMinimumDelta";

    /// <summary>Scales the share paid at the space centre (the maximum recovery).</summary>
    public const string RecoveryMaximumDelta = "RecoveryMaximumDelta";
}

/// <summary>Funds, science and reputation together: the three amounts a strategy rewrites.</summary>
public readonly record struct StrategyAmounts(double Funds, double Science, double Reputation)
{
    public double Of(StrategyCurrency currency) => currency switch
    {
        StrategyCurrency.Funds => Funds,
        StrategyCurrency.Science => Science,
        _ => Reputation,
    };

    public StrategyAmounts With(StrategyCurrency currency, double value) => currency switch
    {
        StrategyCurrency.Funds => this with { Funds = value },
        StrategyCurrency.Science => this with { Science = value },
        _ => this with { Reputation = value },
    };

    public bool IsZero => System.Math.Abs(Funds) < 1e-12 && System.Math.Abs(Science) < 1e-12 && System.Math.Abs(Reputation) < 1e-12;
}

/// <summary>What the active strategies made of a transaction: the new amounts and one line for each change.</summary>
public sealed record StrategyResult(StrategyAmounts Amounts, IReadOnlyList<string> Notes);

/// <summary>What activating a strategy at a commitment costs.</summary>
public readonly record struct StrategyCost(double Funds, double Science, double Reputation);

/// <summary>
/// The strategies of a career game (plan 424, career step 12): which are in force, what activating one costs and needs, and what the ones in force do to every income and cost. The data is the
/// install's (<see cref="StrategyCatalogue"/>); the rules are the step document's, with each reading the data does not settle marked <c>[H]</c> in <see cref="StrategyTuning"/>.
/// <para>
/// <b>Commitment</b> is a number from 0 to 1 chosen at activation (a slider in steps of <c>1 / factorSliderSteps</c>, at least one step, at most the Administration level's maximum). Every range in the file
/// (cost, share, rate, value, duration) is read at that commitment, linearly from its Min to its Max.
/// </para>
/// <para>
/// <b>Applying</b>: for each transaction (a reward, a field science gain, a launch charge) <see cref="Evaluate"/> first applies every <c>CurrencyOperation</c> of the strategies in force that names the
/// transaction's reason (activation order), then every <c>CurrencyConverter</c>, which moves a share of a positive input amount into the output currency at the rate: the amount leaves the input and
/// <c>amount x share x rate</c> arrives, so a conversion never creates currency beyond the stated rate. The engine is also the reward pipeline's <see cref="IRewardModifier"/>.
/// </para>
/// </summary>
public sealed class StrategyEngine : IRewardModifier
{
    private readonly CareerState _state;
    private readonly Func<double> _clock;
    private readonly Action? _save;

    public StrategyEngine(CareerState state, StrategyCatalogue catalogue, Func<double> clock, Action? save = null)
    {
        _state = state;
        Catalogue = catalogue;
        _clock = clock;
        _save = save;
    }

    public StrategyCatalogue Catalogue { get; }

    /// <summary>The words of strategies (the install's dictionary); keys until the host sets it.</summary>
    public StrategyTexts Texts { get; set; } = StrategyTexts.Plain;

    /// <summary>The most strategies in force at once (the Administration level), or null for no limit.</summary>
    public Func<int?> MaxActive { get; set; } = () => null;

    /// <summary>The largest commitment in percent (the Administration level), or null for 100.</summary>
    public Func<double?> MaxCommitmentPercent { get; set; } = () => null;

    public FundsAccount? Funds { get; set; }

    public ReputationAccount? Reputation { get; set; }

    /// <summary>The science balance in hand, or null in a game with no science.</summary>
    public Func<double>? ScienceBalance { get; set; }

    /// <summary>Takes science points from the balance; false (nothing taken) when short. Null in a game with no science.</summary>
    public Func<double, bool>? SpendScience { get; set; }

    /// <summary>Banks science points a strategy converted into science. Null in a game with no science.</summary>
    public Action<double>? AddScience { get; set; }

    /// <summary>Raised after a strategy is activated, cancelled or ends.</summary>
    public event Action? Changed;

    /// <summary>Raised with a line to show the player (an exchange done, a strategy that ended).</summary>
    public event Action<string>? Noted;

    // ---- what is in force ---------------------------------------------------------------------------------------------------------------

    /// <summary>The strategies in force, oldest first. A strategy past its longest duration has ended and is not listed (it is removed here, once).</summary>
    public IReadOnlyList<ActiveStrategy> Active
    {
        get
        {
            Expire();
            var list = new List<ActiveStrategy>();
            foreach (var entry in _state.Strategies)
                if (Catalogue.Find(entry.Name) is { } def)
                    list.Add(new ActiveStrategy(def, entry));
            return list;
        }
    }

    public bool IsActive(string name) => Active.Any(a => a.Definition.Name == name);

    public ActiveStrategy? ActiveOf(string name) => Active.FirstOrDefault(a => a.Definition.Name == name);

    /// <summary>True when something is in force that converts currency (the top bar's marker).</summary>
    public bool IsConverting => Active.Any(a => a.Definition.Effects.Any(e => e.Kind == StrategyEffectKind.CurrencyConverter));

    private void Expire()
    {
        var ut = _clock();
        var ended = new List<StrategyEntry>();
        foreach (var entry in _state.Strategies)
            if (Catalogue.Find(entry.Name) is { } def && def.LongestDuration.At(entry.Commitment) is var days && days > 0.0 && ut >= entry.ActivatedUT + days * StrategyTuning.DaySeconds)
                ended.Add(entry);
        if (ended.Count == 0)
            return;
        foreach (var entry in ended)
            _state.Strategies.Remove(entry);
        _save?.Invoke();
        foreach (var entry in ended)
            Noted?.Invoke(Texts.Title(Catalogue.Find(entry.Name)!) + " has ended.");
        Changed?.Invoke();
    }

    // ---- the commitment -------------------------------------------------------------------------------------------------------------------

    /// <summary>The smallest commitment: one step of the slider (a strategy with no slider is always at full commitment).</summary>
    public static double MinimumCommitment(StrategyDef def) => def.HasFactorSlider ? 1.0 / def.FactorSteps : 1.0;

    /// <summary>The largest commitment the Administration allows now, 0 to 1.</summary>
    public double MaximumCommitment => System.Math.Clamp((MaxCommitmentPercent() ?? 100.0) / 100.0, 0.0, 1.0);

    /// <summary>The nearest allowed commitment to <paramref name="commitment"/>: on a step of the slider, between the smallest and the Administration's largest (never below one step).</summary>
    public double Snap(StrategyDef def, double commitment)
    {
        if (!def.HasFactorSlider)
            return 1.0;
        var step = 1.0 / def.FactorSteps;
        var steps = System.Math.Round(commitment / step);
        var snapped = System.Math.Clamp(steps * step, step, 1.0);
        // The cap falls on a step of the slider (25 % of 20 steps is 5 steps): round it down so the result is allowed.
        var cap = System.Math.Floor(MaximumCommitment / step + 1e-9) * step;
        return System.Math.Max(step, System.Math.Min(snapped, cap));
    }

    /// <summary>What activating <paramref name="def"/> at <paramref name="commitment"/> costs.</summary>
    public static StrategyCost CostAt(StrategyDef def, double commitment) =>
        new(def.CostFunds.At(commitment), def.CostScience.At(commitment), def.CostReputation.At(commitment));

    /// <summary>The days a strategy must stay in force before it can be cancelled.</summary>
    public static double LeastDays(StrategyDef def, double commitment) => def.LeastDuration.At(commitment);

    /// <summary>The days after which a strategy ends by itself, or 0 for never.</summary>
    public static double LongestDays(StrategyDef def, double commitment) => def.LongestDuration.At(commitment);

    /// <summary>True for a strategy that does its work once when activated and is not held (the emergency exchanges: every effect an exchanger, and no duration).</summary>
    public static bool IsInstant(StrategyDef def) => def.Effects.Count > 0 && def.Effects.All(e => e.Kind == StrategyEffectKind.CurrencyExchanger);

    /// <summary>The reputation a strategy needs to be offered.</summary>
    public static double RequiredReputation(StrategyDef def) => def.RequiredReputation.Min;

    // ---- activation -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Why <paramref name="def"/> cannot be offered now (the lock the list shows): reputation. Null when it can be chosen.</summary>
    public string? LockReason(StrategyDef def)
    {
        var need = RequiredReputation(def);
        var have = Reputation?.Value ?? 0.0;
        if (Reputation is not null && have + 1e-9 < need)
            return "Needs reputation " + need.ToString("0", CultureInfo.InvariantCulture) + " (it is " + have.ToString("0", CultureInfo.InvariantCulture) + ")";
        return null;
    }

    /// <summary>Why <paramref name="name"/> cannot be activated at <paramref name="commitment"/> now, or null when it can. Nothing changes.</summary>
    public string? ActivationRefusal(string name, double commitment)
    {
        if (Catalogue.Find(name) is not { } def)
            return "No such strategy.";
        if (IsActive(name))
            return Texts.Title(def) + " is already in force.";
        if (LockReason(def) is { } locked)
            return locked + ".";
        var instant = IsInstant(def);
        if (!instant)
        {
            if (Active.FirstOrDefault(a => a.Definition.GroupTag.Length > 0 && a.Definition.GroupTag == def.GroupTag) is { } rival)
                return "Cannot be combined with " + Texts.Title(rival.Definition) + " (the same kind of strategy).";
            if (MaxActive() is { } max && Active.Count >= max)
                return "The Administration allows " + max.ToString(CultureInfo.InvariantCulture) + (max == 1 ? " strategy" : " strategies") + " at once. Cancel one or upgrade the building.";
        }
        var snapped = Snap(def, commitment);
        if (System.Math.Abs(snapped - commitment) > 1e-6)
            return "That commitment is not allowed: the Administration allows up to " + (MaximumCommitment * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %.";
        var cost = CostAt(def, snapped);
        if (cost.Funds > 1e-9 && (Funds is null || !Funds.CanAfford(cost.Funds)))
            return "Needs " + cost.Funds.ToString("N0", CultureInfo.InvariantCulture) + " funds.";
        if (cost.Science > 1e-9 && (ScienceBalance is null || ScienceBalance() + 1e-9 < cost.Science))
            return "Needs " + cost.Science.ToString("N0", CultureInfo.InvariantCulture) + " science.";
        if (cost.Reputation > 1e-9 && (Reputation is null || Reputation.Value + 1e-9 < cost.Reputation))
            return "Needs " + cost.Reputation.ToString("N0", CultureInfo.InvariantCulture) + " reputation.";
        return null;
    }

    /// <summary>
    /// Activates <paramref name="name"/> at <paramref name="commitment"/>: pays its cost and puts it in force (an instant exchange is carried out and not held). Returns null, or why not (nothing is taken).
    /// </summary>
    public string? Activate(string name, double commitment)
    {
        if (ActivationRefusal(name, commitment) is { } refusal)
            return refusal;
        var def = Catalogue.Find(name)!;
        var cost = CostAt(def, commitment);
        if (cost.Funds > 1e-9)
            Funds!.TrySpend(cost.Funds, FundsReason.Strategy);
        if (cost.Science > 1e-9)
            SpendScience?.Invoke(cost.Science);
        if (cost.Reputation > 1e-9)
            Reputation!.Add(-cost.Reputation, ReputationReason.Strategy, Texts.Title(def), scale: false);
        if (IsInstant(def))
        {
            Exchange(def, commitment);
        }
        else
        {
            _state.Strategies.Add(new StrategyEntry { Name = name, Commitment = commitment, ActivatedUT = _clock() });
            _save?.Invoke();
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>Why <paramref name="name"/> cannot be cancelled now (it is not in force, or its least duration has not passed), or null.</summary>
    public string? DeactivationRefusal(string name)
    {
        if (ActiveOf(name) is not { } active)
            return "It is not in force.";
        var wait = active.Entry.ActivatedUT + LeastDays(active.Definition, active.Entry.Commitment) * StrategyTuning.DaySeconds - _clock();
        if (wait > 1e-6)
            return "Cannot be cancelled for another " + System.Math.Ceiling(wait / StrategyTuning.DaySeconds).ToString("0", CultureInfo.InvariantCulture) + " days.";
        return null;
    }

    /// <summary>Cancels <paramref name="name"/>; null, or why not.</summary>
    public string? Deactivate(string name)
    {
        if (DeactivationRefusal(name) is { } refusal)
            return refusal;
        _state.Strategies.RemoveAll(e => e.Name == name);
        _save?.Invoke();
        Changed?.Invoke();
        return null;
    }

    // ---- the emergency exchanges ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A <c>CurrencyExchanger</c> (<c>[H]</c>, <see cref="StrategyTuning"/>): the input stock above its floor, times the share at this commitment, is taken and the output arrives at the rate. The stock of
    /// reputation is measured from the reputation floor (so a negative reputation still has something to give up), the stock of science is the balance.
    /// </summary>
    private void Exchange(StrategyDef def, double commitment)
    {
        foreach (var effect in def.Effects.Where(e => e.Kind == StrategyEffectKind.CurrencyExchanger && e.Input is not null && e.Output is not null))
        {
            var input = effect.Input!.Value;
            var output = effect.Output!.Value;
            var stock = input switch
            {
                StrategyCurrency.Funds => Funds?.Balance ?? 0.0,
                StrategyCurrency.Science => ScienceBalance?.Invoke() ?? 0.0,
                _ => Reputation is { } r ? r.Value - ReputationTuning.Minimum : 0.0,
            };
            var amount = System.Math.Max(0.0, stock) * effect.Share.At(commitment);
            if (amount <= 1e-9)
                continue;
            var taken = Take(input, amount);
            if (taken <= 1e-9)
                continue;
            var gained = taken * effect.Rate.At(commitment);
            Give(output, gained, Texts.Title(def));
            Noted?.Invoke(Texts.Title(def) + ": " + Format(taken) + " " + Name(input) + " became " + Format(gained) + " " + Name(output) + ".");
        }
    }

    private double Take(StrategyCurrency currency, double amount)
    {
        switch (currency)
        {
            case StrategyCurrency.Funds:
                return Funds is not null && Funds.TrySpend(amount, FundsReason.Strategy) ? amount : 0.0;
            case StrategyCurrency.Science:
                return SpendScience is not null && SpendScience(amount) ? amount : 0.0;
            default:
                return Reputation is null ? 0.0 : -Reputation.Add(-amount, ReputationReason.Strategy, "Strategy", scale: false);
        }
    }

    private void Give(StrategyCurrency currency, double amount, string label)
    {
        switch (currency)
        {
            case StrategyCurrency.Funds:
                Funds?.Earn(Funds.Rewarded(amount), FundsReason.Strategy);
                break;
            case StrategyCurrency.Science:
                AddScience?.Invoke(amount);
                break;
            default:
                Reputation?.Add(amount, ReputationReason.Strategy, label);
                break;
        }
    }

    // ---- applying -----------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the strategies in force make of a transaction with the reason <paramref name="reason"/> (one of <see cref="StrategyReasons"/>) and these amounts. Pure: nothing is paid. A transaction no strategy
    /// names comes back unchanged with no notes.
    /// </summary>
    public StrategyResult Evaluate(string reason, StrategyAmounts amounts)
    {
        var notes = new List<string>();
        var active = Active;
        if (active.Count == 0)
            return new StrategyResult(amounts, notes);
        // First the operations (a multiplier on a currency, a fixed amount added), then the converters, each in the order the strategies were activated.
        foreach (var a in active)
        {
            foreach (var effect in a.Definition.Effects)
            {
                if (effect.Kind != StrategyEffectKind.CurrencyOperation || effect.Currency is not { } currency || !effect.Reasons.Contains(reason))
                    continue;
                var value = effect.Value.At(a.Entry.Commitment);
                var before = amounts.Of(currency);
                if (string.Equals(effect.Operation, "Multiply", StringComparison.OrdinalIgnoreCase))
                {
                    if (System.Math.Abs(before) < 1e-12)
                        continue;
                    amounts = amounts.With(currency, before * value);
                    notes.Add(Texts.Title(a.Definition) + ": " + Name(currency) + " " + Format(before) + " became " + Format(before * value) + ".");
                }
                else if (!amounts.IsZero)
                {
                    amounts = amounts.With(currency, before + value);
                    notes.Add(Texts.Title(a.Definition) + ": " + (value >= 0 ? "+" : "") + Format(value) + " " + Name(currency) + ".");
                }
            }
        }
        foreach (var a in active)
        {
            foreach (var effect in a.Definition.Effects)
            {
                if (effect.Kind != StrategyEffectKind.CurrencyConverter || effect.Input is not { } input || effect.Output is not { } output || !effect.Reasons.Contains(reason))
                    continue;
                var available = amounts.Of(input);
                if (available <= 1e-12)
                    continue;
                var moved = available * effect.Share.At(a.Entry.Commitment);
                var arrived = moved * effect.Rate.At(a.Entry.Commitment);
                amounts = amounts.With(input, available - moved).With(output, amounts.Of(output) + arrived);
                notes.Add(Texts.Title(a.Definition) + ": " + Format(moved) + " " + Name(input) + " became " + Format(arrived) + " " + Name(output) + ".");
            }
        }
        return new StrategyResult(amounts, notes);
    }

    /// <summary>The reward pipeline's hook (<see cref="CareerRewards.Modifiers"/>): the reward with the active strategies applied, and their notes.</summary>
    public CareerReward Modify(CareerReward reward)
    {
        if (StrategyReasons.Of(reward.Reason) is not { } reason)
            return reward;
        var result = Evaluate(reason, new StrategyAmounts(reward.Funds, reward.Science, reward.Reputation));
        if (result.Notes.Count == 0)
            return reward;
        var notes = reward.Notes is null ? result.Notes : reward.Notes.Concat(result.Notes).ToList();
        return reward with { Funds = result.Amounts.Funds, Science = result.Amounts.Science, Reputation = result.Amounts.Reputation, Notes = notes };
    }

    /// <summary>
    /// A charge of <paramref name="funds"/> for <paramref name="reason"/> (<see cref="StrategyReasons.VesselRollout"/>, <see cref="StrategyReasons.RnDPartPurchase"/>, <see cref="StrategyReasons.StructureConstruction"/>):
    /// the funds it comes to now and the reputation change a discount carries. Pure; <see cref="SettleCharge"/> applies the reputation change when the charge is made.
    /// </summary>
    public (double Funds, double Reputation) QuoteCharge(string reason, double funds)
    {
        if (funds <= 0.0)
            return (funds, 0.0);
        var result = Evaluate(reason, new StrategyAmounts(funds, 0.0, 0.0));
        return (result.Amounts.Funds, result.Amounts.Reputation);
    }

    /// <summary>The share of a charge for <paramref name="reason"/> that is still paid with the strategies in force (1 when none discounts it).</summary>
    public double ChargeFactor(string reason) => QuoteCharge(reason, 1000.0).Funds / 1000.0;

    /// <summary>Applies the reputation a discounted charge carries (the strategy's price for the discount) and reports it.</summary>
    public void SettleCharge(string reason, double funds)
    {
        var (_, reputation) = QuoteCharge(reason, funds);
        if (System.Math.Abs(reputation) < 1e-12 || Reputation is null)
            return;
        var applied = Reputation.Add(reputation, ReputationReason.Strategy, "Strategy discount", scale: false);
        if (System.Math.Abs(applied) > 1e-12)
            Noted?.Invoke("A strategy's discount cost " + Format(-applied) + " reputation.");
    }

    /// <summary>
    /// The science points a field gain of <paramref name="points"/> comes to once the strategies in force are applied (the ledger calls it as it banks): what a strategy converted away is not banked, and what
    /// it converted into funds or reputation is paid here. <paramref name="reason"/> is <see cref="StrategyReasons.ScienceTransmission"/> or <see cref="StrategyReasons.VesselRecovery"/>.
    /// </summary>
    public double FieldScience(string reason, double points)
    {
        if (points <= 0.0)
            return points;
        var result = Evaluate(reason, new StrategyAmounts(0.0, points, 0.0));
        if (result.Notes.Count == 0)
            return points;
        if (result.Amounts.Funds > 1e-12)
            Funds?.Earn(Funds.Rewarded(result.Amounts.Funds), FundsReason.Strategy);
        if (System.Math.Abs(result.Amounts.Reputation) > 1e-12)
            Reputation?.Add(result.Amounts.Reputation, ReputationReason.Strategy, result.Notes[0]);
        foreach (var note in result.Notes)
            Noted?.Invoke(note);
        return System.Math.Max(0.0, result.Amounts.Science);
    }

    /// <summary>The product of every <c>ValueModifier</c> of the strategies in force with this <paramref name="valueId"/> (1 when none): the recovery bounds read it.</summary>
    public double ValueFactor(string valueId)
    {
        var factor = 1.0;
        foreach (var a in Active)
            foreach (var effect in a.Definition.Effects)
                if (effect.Kind == StrategyEffectKind.ValueModifier && string.Equals(effect.ValueId, valueId, StringComparison.Ordinal))
                    factor *= effect.Value.At(a.Entry.Commitment);
        return factor;
    }

    // ---- words ---------------------------------------------------------------------------------------------------------------------------

    /// <summary>The effect lines of <paramref name="def"/> at <paramref name="commitment"/>: what the slider shows.</summary>
    public IReadOnlyList<string> Describe(StrategyDef def, double commitment) => StrategyDescriber.Lines(def, commitment, Texts);

    private static string Name(StrategyCurrency currency) => currency switch
    {
        StrategyCurrency.Funds => "funds",
        StrategyCurrency.Science => "science",
        _ => "reputation",
    };

    private static string Format(double amount) => amount.ToString(System.Math.Abs(amount) >= 100.0 ? "N0" : "0.##", CultureInfo.InvariantCulture);
}

/// <summary>A strategy in force with its saved entry.</summary>
public sealed record ActiveStrategy(StrategyDef Definition, StrategyEntry Entry);
