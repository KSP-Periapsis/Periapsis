// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Crew;

namespace Periapsis.Sim.Career;

/// <summary>Why funds changed (plan 415): the log line and, later, contracts and strategies read it.</summary>
public enum FundsReason
{
    /// <summary>A craft was launched.</summary>
    Launch,

    /// <summary>A revert to the building gave the launch charge back.</summary>
    Refund,

    /// <summary>A recovered vessel paid out.</summary>
    Recovery,

    /// <summary>A person was hired.</summary>
    Hire,

    /// <summary>A part's entry cost was paid.</summary>
    EntryPurchase,

    /// <summary>The debug cheat.</summary>
    Cheat,

    /// <summary>A revert to launch put an earlier balance back.</summary>
    Revert,

    /// <summary>A building was upgraded (plan 417).</summary>
    Facility,

    /// <summary>A contract's advance, paid on accepting it (plan 421).</summary>
    ContractAdvance,

    /// <summary>A contract's completion reward (plan 421).</summary>
    ContractReward,

    /// <summary>A contract's failure or cancellation penalty (plan 421).</summary>
    ContractPenalty,

    /// <summary>A first-time milestone's reward (plan 421).</summary>
    Milestone,

    /// <summary>A strategy's activation cost, or funds a strategy converted from another currency (plan 424).</summary>
    Strategy,
}

/// <summary>One change of the balance: <paramref name="Amount"/> is signed (negative: spent).</summary>
public readonly record struct FundsChange(FundsReason Reason, double Amount, double Balance);

/// <summary>
/// The funds of a career game (plan 415, career step 02): every spend and every payout goes through here, so each carries a reason and the balance saves once. It is the session's
/// <see cref="ICrewFunds"/> (a hire spends from it). The difficulty's funds-rewards multiplier scales what a recovery pays (<see cref="FundsTuning"/> row <c>gainMultiplierOnRecovery</c>, <c>[H]</c>).
/// </summary>
public sealed class FundsAccount : ICrewFunds
{
    private readonly CareerState _state;
    private readonly Func<GameDifficulty> _difficulty;
    private readonly Action? _save;

    /// <param name="state">The game's career state; its <see cref="CareerState.Funds"/> is the balance.</param>
    /// <param name="difficulty">The game's difficulty (read at each payout, so an edit applies at once).</param>
    /// <param name="save">Called after each change so the head writes <c>career.json</c>; null saves nothing.</param>
    public FundsAccount(CareerState state, Func<GameDifficulty> difficulty, Action? save = null)
    {
        _state = state;
        _difficulty = difficulty;
        _save = save;
    }

    /// <summary>Raised after every change.</summary>
    public event Action<FundsChange>? Changed;

    /// <summary>Funds in hand.</summary>
    public double Balance => _state.Funds;

    /// <summary>True when <paramref name="amount"/> can be spent now.</summary>
    public bool CanAfford(double amount) => Balance + 1e-9 >= amount;

    /// <summary>The funds the difficulty's rewards multiplier turns <paramref name="amount"/> into.</summary>
    public double Rewarded(double amount) => amount * _difficulty().FundsGainMultiplier;

    /// <summary>A hire (<see cref="ICrewFunds"/>).</summary>
    public bool TrySpend(double amount) => TrySpend(amount, FundsReason.Hire);

    /// <summary>Takes <paramref name="amount"/> when the balance holds it; false (nothing taken) otherwise.</summary>
    public bool TrySpend(double amount, FundsReason reason)
    {
        if (amount < 0.0 || !CanAfford(amount))
            return false;
        Apply(-amount, reason);
        return true;
    }

    /// <summary>Adds <paramref name="amount"/> exactly (no multiplier: a caller that earns a reward passes <see cref="Rewarded"/>).</summary>
    public void Earn(double amount, FundsReason reason)
    {
        if (amount > 0.0)
            Apply(amount, reason);
    }

    /// <summary>A penalty (plan 421): takes <paramref name="amount"/> off the balance even when that leaves it below zero (a failed contract's fine is owed, not refused). A zero or negative amount does nothing.</summary>
    public void Lose(double amount, FundsReason reason)
    {
        if (amount > 0.0)
            Apply(-amount, reason);
    }

    /// <summary>Puts the balance at <paramref name="balance"/> (a revert, the cheat), recording the difference.</summary>
    public void SetBalance(double balance, FundsReason reason) => Apply(balance - _state.Funds, reason);

    // ---- launch, revert ---------------------------------------------------------------------------------------------------------------

    /// <summary>Charges a launch of <paramref name="charge"/> and remembers the balance after it for a revert; false (nothing taken, nothing remembered) when short.</summary>
    public bool TryCharge(double charge)
    {
        if (!TrySpend(charge, FundsReason.Launch))
            return false;
        _state.LaunchCharge = charge;
        _state.LaunchFundsAfter = _state.Funds;
        _save?.Invoke();
        return true;
    }

    /// <summary>Remembers the balance as the launch's (a launch that cost nothing, or that was not charged).</summary>
    public void MarkLaunchFree()
    {
        _state.LaunchCharge = 0.0;
        _state.LaunchFundsAfter = _state.Funds;
        _save?.Invoke();
    }

    /// <summary>True when a launch mark is held.</summary>
    public bool HasLaunchMark => _state.LaunchFundsAfter is not null;

    /// <summary>Revert to launch: the balance goes back to what it was right after the charge (what the flight earned is gone).</summary>
    public void RestoreLaunch()
    {
        if (_state.LaunchFundsAfter is double after)
            SetBalance(after, FundsReason.Revert);
    }

    /// <summary>Revert to the building: the balance goes back to before the launch (the charge is given back, what the flight earned is gone) and the mark is cleared.</summary>
    public void RefundLaunch()
    {
        if (_state.LaunchFundsAfter is double after)
            SetBalance(after + _state.LaunchCharge, FundsReason.Refund);
        _state.LaunchFundsAfter = null;
        _state.LaunchCharge = 0.0;
        _save?.Invoke();
    }

    private void Apply(double delta, FundsReason reason)
    {
        if (System.Math.Abs(delta) < 1e-12)
            return;
        _state.Funds += delta;
        _save?.Invoke();
        Changed?.Invoke(new FundsChange(reason, delta, _state.Funds));
    }
}
