// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Career;

/// <summary>Why a reward or penalty was applied (plan 421): the funds and reputation reasons are derived from it.</summary>
public enum RewardReason
{
    Milestone,

    ContractAdvance,

    ContractReward,

    ContractFailure,

    ContractCancel,

    ContractDecline,

    CrewLoss,

    Cheat,
}

/// <summary>
/// One reward or penalty in the three currencies, as the rules state it (plan 421): signed, a loss negative, before the difficulty's multipliers. Strategies (step 12) will modify it through
/// <see cref="CareerRewards.Modifiers"/>.
/// </summary>
public sealed record CareerReward(RewardReason Reason, string Label, double Funds = 0.0, double Science = 0.0, double Reputation = 0.0)
{
    public bool IsEmpty => System.Math.Abs(Funds) < 1e-9 && System.Math.Abs(Science) < 1e-9 && System.Math.Abs(Reputation) < 1e-9;

    /// <summary>Plan 424: what the active strategies did to this reward, one line each ("Fundraising Campaign: ..."); null when none touched it. The log shows them.</summary>
    public IReadOnlyList<string>? Notes { get; init; }
}

/// <summary>What was applied: the original request and the three amounts after the multipliers and the reputation range (signed).</summary>
public sealed record AppliedReward(CareerReward Reward, double Funds, double Science, double Reputation);

/// <summary>A hook that changes a reward before it is scaled and applied (a strategy of step 12 raises a contract reward, for example).</summary>
public interface IRewardModifier
{
    CareerReward Modify(CareerReward reward);
}

/// <summary>
/// The one function that pays out and charges (plan 421, career README rule 4): contracts, milestones and the crew loss all go through <see cref="Apply"/>. A gain in funds or science is scaled by the
/// difficulty's gain multiplier, a loss in funds by its loss multiplier (a loss is taken even below zero); reputation applies its own multipliers and range in <see cref="ReputationAccount"/>. Each
/// application is reported once on <see cref="Applied"/>, so messages and strategies subscribe there.
/// </summary>
public sealed class CareerRewards
{
    private readonly FundsAccount? _funds;
    private readonly ReputationAccount? _reputation;
    private readonly Action<double>? _addScience;
    private readonly Func<GameDifficulty> _difficulty;

    /// <param name="funds">The funds account; null in a game without funds.</param>
    /// <param name="reputation">The reputation account; null in a game without reputation.</param>
    /// <param name="addScience">Banks science points (the ledger's <c>Add</c>); null in a game without science.</param>
    /// <param name="difficulty">The game's difficulty.</param>
    public CareerRewards(FundsAccount? funds, ReputationAccount? reputation, Action<double>? addScience, Func<GameDifficulty> difficulty)
    {
        _funds = funds;
        _reputation = reputation;
        _addScience = addScience;
        _difficulty = difficulty;
    }

    /// <summary>Modifiers applied in order before scaling.</summary>
    public List<IRewardModifier> Modifiers { get; } = new();

    public event Action<AppliedReward>? Applied;

    public ReputationAccount? Reputation => _reputation;

    /// <summary>What the player would be given or charged for <paramref name="reward"/> (modifiers, multipliers and the reputation range), without applying it: the screens show this.</summary>
    public AppliedReward Preview(CareerReward reward)
    {
        reward = Modified(reward);
        return new AppliedReward(reward, ScaledFunds(reward.Funds), ScaledScience(reward.Science), _reputation?.Preview(reward.Reputation) ?? 0.0);
    }

    /// <summary>Applies <paramref name="reward"/> and reports it. An empty reward applies nothing and reports nothing.</summary>
    public AppliedReward Apply(CareerReward reward)
    {
        reward = Modified(reward);
        if (reward.IsEmpty)
            return new AppliedReward(reward, 0.0, 0.0, 0.0);
        var funds = ScaledFunds(reward.Funds);
        if (_funds is not null)
        {
            if (funds > 0.0)
                _funds.Earn(funds, FundsReasonOf(reward.Reason));
            else if (funds < 0.0)
                _funds.Lose(-funds, FundsReasonOf(reward.Reason));
        }
        else
        {
            funds = 0.0;
        }
        var science = ScaledScience(reward.Science);
        if (_addScience is not null && science > 0.0)
            _addScience(science);
        else
            science = 0.0;
        var reputation = _reputation?.Add(reward.Reputation, ReputationReasonOf(reward.Reason), reward.Label) ?? 0.0;
        var applied = new AppliedReward(reward, funds, science, reputation);
        Applied?.Invoke(applied);
        return applied;
    }

    private CareerReward Modified(CareerReward reward)
    {
        foreach (var modifier in Modifiers)
            reward = modifier.Modify(reward);
        return reward;
    }

    private double ScaledFunds(double funds)
    {
        if (_funds is null)
            return 0.0;
        return funds >= 0.0 ? funds * _difficulty().FundsGainMultiplier : funds * _difficulty().FundsLossMultiplier;
    }

    private double ScaledScience(double science) => _addScience is null || science <= 0.0 ? 0.0 : science * _difficulty().ScienceGainMultiplier;

    public static FundsReason FundsReasonOf(RewardReason reason) => reason switch
    {
        RewardReason.Milestone => FundsReason.Milestone,
        RewardReason.ContractAdvance => FundsReason.ContractAdvance,
        RewardReason.ContractReward => FundsReason.ContractReward,
        RewardReason.Cheat => FundsReason.Cheat,
        _ => FundsReason.ContractPenalty,
    };

    public static ReputationReason ReputationReasonOf(RewardReason reason) => reason switch
    {
        RewardReason.Milestone => ReputationReason.Progression,
        RewardReason.ContractReward or RewardReason.ContractAdvance => ReputationReason.ContractReward,
        RewardReason.ContractFailure => ReputationReason.ContractFailure,
        RewardReason.ContractCancel => ReputationReason.ContractCancel,
        RewardReason.ContractDecline => ReputationReason.ContractDecline,
        RewardReason.CrewLoss => ReputationReason.CrewLoss,
        _ => ReputationReason.Cheat,
    };
}
