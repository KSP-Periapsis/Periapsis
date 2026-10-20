// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 421 (career step 08): the reputation account and the one reward function. Expected amounts are worked by hand from the multipliers written in each test.</summary>
public class Reputation421Tests
{
    private static (CareerState State, GameDifficulty Difficulty, ReputationAccount Account) Make(double start = 0.0)
    {
        var state = new CareerState { Reputation = start };
        var difficulty = DifficultyPresets.ForMode("Career");
        return (state, difficulty, new ReputationAccount(state, () => difficulty));
    }

    [Fact]
    public void A_gain_and_a_loss_move_the_value_and_are_logged_with_their_reasons()
    {
        var (state, _, account) = Make(100);
        Assert.Equal(25.0, account.Add(25, ReputationReason.ContractReward, "Plant flag"), 9);
        Assert.Equal(-10.0, account.Add(-10, ReputationReason.ContractFailure, "Rescue"), 9);
        Assert.Equal(115.0, state.Reputation, 9);
        Assert.Equal(2, account.Log.Count);
        Assert.Equal("ContractReward", account.Log[0].Reason);
        Assert.Equal(-10.0, account.Last!.Delta, 9);
        Assert.Equal("Rescue", account.Last.Label);
    }

    [Fact]
    public void The_value_stops_at_the_floor_and_the_ceiling_and_reports_what_actually_moved()
    {
        var (state, _, account) = Make(990);
        Assert.Equal(10.0, account.Add(50, ReputationReason.Cheat, scale: false), 9);
        Assert.Equal(ReputationTuning.Maximum, state.Reputation, 9);
        Assert.Equal(0.0, account.Add(5, ReputationReason.Cheat), 9);
        Assert.Single(state.ReputationLog); // the do-nothing add was not logged
        Assert.Equal(-2000.0, account.Add(-5000, ReputationReason.Cheat, scale: false), 9);
        Assert.Equal(ReputationTuning.Minimum, state.Reputation, 9);
        Assert.Equal(0.0, account.Fraction, 9);
    }

    [Fact]
    public void The_difficulty_multipliers_scale_gains_and_losses_separately()
    {
        var (state, difficulty, account) = Make();
        difficulty.ReputationGainMultiplier = 2.0;
        difficulty.ReputationLossMultiplier = 0.5;
        Assert.Equal(20.0, account.Add(10, ReputationReason.ContractReward), 9);
        Assert.Equal(-5.0, account.Add(-10, ReputationReason.ContractFailure), 9);
        Assert.Equal(15.0, state.Reputation, 9);
        // The preview shows the same numbers without changing anything.
        Assert.Equal(8.0, account.Preview(4), 9);
        Assert.Equal(15.0, state.Reputation, 9);
    }

    [Fact]
    public void The_log_keeps_the_last_twenty_entries()
    {
        var (state, _, account) = Make();
        for (var i = 1; i <= 25; i++)
            account.Add(1, ReputationReason.Progression, "n" + i);
        Assert.Equal(ReputationTuning.LogLength, state.ReputationLog.Count);
        Assert.Equal("n6", state.ReputationLog[0].Label);
        Assert.Equal("n25", account.Last!.Label);
    }

    [Fact]
    public void A_revert_puts_the_launch_value_back_and_the_fraction_is_the_share_of_the_range()
    {
        var (state, _, account) = Make(50);
        account.MarkLaunch();
        account.Add(300, ReputationReason.ContractReward);
        account.Add(-40, ReputationReason.CrewLoss);
        Assert.Equal(310.0, state.Reputation, 9);
        account.RestoreLaunch();
        Assert.Equal(50.0, state.Reputation, 9);
        Assert.Equal((50.0 + 1000.0) / 2000.0, account.Fraction, 9);
        account.ClearLaunchMark();
        Assert.Null(state.LaunchReputation);
    }

    [Fact]
    public void Reputation_round_trips_through_the_career_file()
    {
        var (state, _, account) = Make(10);
        account.Add(5, ReputationReason.Progression, "Orbit");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-rep-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        CareerStore.Save(dir, state);
        var back = CareerStore.Load(dir);
        Assert.Equal(15.0, back.Reputation, 9);
        Assert.Single(back.ReputationLog);
        Assert.Equal("Orbit", back.ReputationLog[0].Label);
    }

    // ---- the reward function ----------------------------------------------------------------------------------------------------------

    private sealed class Bank
    {
        public double Science;
    }

    private static (CareerRewards Rewards, CareerState State, GameDifficulty Difficulty, Bank Bank) MakeRewards()
    {
        var state = new CareerState { Funds = 1000, Reputation = 0 };
        var difficulty = DifficultyPresets.ForMode("Career");
        var bank = new Bank();
        var rewards = new CareerRewards(new FundsAccount(state, () => difficulty), new ReputationAccount(state, () => difficulty), p => bank.Science += p, () => difficulty);
        return (rewards, state, difficulty, bank);
    }

    [Fact]
    public void A_reward_pays_the_three_currencies_through_the_multipliers()
    {
        var (rewards, state, difficulty, bank) = MakeRewards();
        difficulty.FundsGainMultiplier = 1.5;
        difficulty.ScienceGainMultiplier = 2.0;
        difficulty.ReputationGainMultiplier = 0.5;
        var applied = rewards.Apply(new CareerReward(RewardReason.ContractReward, "t", 200, 3, 10));
        Assert.Equal(300.0, applied.Funds, 9);
        Assert.Equal(6.0, applied.Science, 9);
        Assert.Equal(5.0, applied.Reputation, 9);
        Assert.Equal(1300.0, state.Funds, 9);
        Assert.Equal(6.0, bank.Science, 9);
        Assert.Equal(5.0, state.Reputation, 9);
    }

    [Fact]
    public void A_penalty_uses_the_loss_multiplier_and_may_take_funds_below_zero()
    {
        var (rewards, state, difficulty, _) = MakeRewards();
        difficulty.FundsLossMultiplier = 3.0;
        difficulty.ReputationLossMultiplier = 2.0;
        var applied = rewards.Apply(new CareerReward(RewardReason.ContractFailure, "t", -500, 0, -4));
        Assert.Equal(-1500.0, applied.Funds, 9);
        Assert.Equal(-8.0, applied.Reputation, 9);
        Assert.Equal(-500.0, state.Funds, 9);
        Assert.Equal(-8.0, state.Reputation, 9);
    }

    [Fact]
    public void The_preview_equals_what_apply_does_and_changes_nothing()
    {
        var (rewards, state, difficulty, bank) = MakeRewards();
        difficulty.FundsGainMultiplier = 0.5;
        var reward = new CareerReward(RewardReason.Milestone, "t", 1000, 4, 20);
        var preview = rewards.Preview(reward);
        Assert.Equal(1000.0, state.Funds, 9);
        Assert.Equal(0.0, bank.Science, 9);
        var applied = rewards.Apply(reward);
        Assert.Equal(preview.Funds, applied.Funds, 9);
        Assert.Equal(preview.Science, applied.Science, 9);
        Assert.Equal(preview.Reputation, applied.Reputation, 9);
    }

    [Fact]
    public void Each_application_is_reported_once_and_an_empty_reward_not_at_all()
    {
        var (rewards, _, _, _) = MakeRewards();
        var seen = new List<AppliedReward>();
        rewards.Applied += seen.Add;
        rewards.Apply(new CareerReward(RewardReason.Cheat, "none"));
        Assert.Empty(seen);
        rewards.Apply(new CareerReward(RewardReason.Cheat, "some", Funds: 5));
        Assert.Single(seen);
    }

    private sealed class Doubler : IRewardModifier
    {
        public CareerReward Modify(CareerReward reward) => reward with { Funds = reward.Funds * 2.0 };
    }

    [Fact]
    public void A_modifier_changes_a_reward_before_it_is_scaled_and_applied()
    {
        var (rewards, state, _, _) = MakeRewards();
        rewards.Modifiers.Add(new Doubler());
        rewards.Apply(new CareerReward(RewardReason.ContractReward, "t", Funds: 100));
        Assert.Equal(1200.0, state.Funds, 9);
    }

    [Fact]
    public void A_game_without_a_system_applies_nothing_for_it()
    {
        var state = new CareerState { Funds = 10 };
        var difficulty = DifficultyPresets.ForMode("Career");
        var rewards = new CareerRewards(null, null, null, () => difficulty);
        var applied = rewards.Apply(new CareerReward(RewardReason.ContractReward, "t", 100, 5, 5));
        Assert.Equal(0.0, applied.Funds, 9);
        Assert.Equal(0.0, applied.Science, 9);
        Assert.Equal(0.0, applied.Reputation, 9);
        Assert.Equal(10.0, state.Funds, 9);
    }

    [Fact]
    public void The_crew_loss_penalty_is_the_recovery_contracts_reputation_failure_value_from_the_data()
    {
        var catalogue = ContractsCatalogue.FromText("Contracts\n{\n\tRecovery\n\t{\n\t\tReputation\n\t\t{\n\t\t\tBaseReward = 15\n\t\t\tBaseFailure = 12\n\t\t}\n\t}\n}");
        Assert.Equal(12.0, ReputationTuning.CrewLossPenalty(catalogue), 9);
        Assert.Equal(ReputationTuning.FallbackCrewLoss, ReputationTuning.CrewLossPenalty(null), 9);
        Assert.All(ReputationTuning.Rows(catalogue), r => Assert.Contains(r.Source, new[] { "[C]", "[P]", "[H]" }));
    }
}
