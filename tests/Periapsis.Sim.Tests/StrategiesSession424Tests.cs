// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Data.Strategies;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 424: the session's side of strategies, on the demo session: binding by game mode, the reward pipeline, the launch charge and the Administration model.</summary>
public class StrategiesSession424Tests
{
    private const string BodiesText = """
        BODY
        {
            id = 10
            name = Star
            mu = 1.17e18
            radius = 2.6e8
            soi = 1e15
            parent = 0
        }
        BODY
        {
            id = 20
            name = Home
            mu = 3.5316e12
            radius = 600000
            soi = 8.4e7
            parent = 10
            sma = 1.35e10
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 0.0
            epoch = 0
        }
        """;

    private const string Departments = @"
STRATEGY_DEPARTMENT
{
  name = Finances
  title = Finances
  desc = Money
  headName = Head of Money
}
STRATEGY_DEPARTMENT
{
  name = Operations
  title = Operations
  desc = Works
  headName = Head of Works
}";

    private const string Strategies = @"
STRATEGY
{
  name = ConvA
  title = Conv A
  department = Finances
  groupTag = Basic,A
  minLeastDuration = 10
  maxLeastDuration = 20
  minLongestDuration = 100
  maxLongestDuration = 200
  requiredReputationMin = -500
  requiredReputationMax = 750
  initialCostFundsMin = 1000
  initialCostFundsMax = 5000
  initialCostReputation = 0
  initialCostScience = 0
  hasFactorSlider = True
  factorSliderDefault = 0.05
  factorSliderSteps = 20
  EFFECT
  {
    name = CurrencyConverter
    input = Funds
    output = Reputation
    minShare = 0.0
    maxShare = 1.0
    minRate = 0.001
    maxRate = 0.003
    AffectReasons = ContractReward, Progression
    effectDescription = Income
  }
}
STRATEGY
{
  name = ConvB
  title = Conv B
  department = Science
  groupTag = Basic,A
  minLeastDuration = 0
  maxLeastDuration = 0
  minLongestDuration = 0
  maxLongestDuration = 0
  requiredReputationMin = 100
  requiredReputationMax = 100
  initialCostFunds = 0
  initialCostReputation = 0
  initialCostScience = 0
  hasFactorSlider = True
  factorSliderSteps = 20
  EFFECT
  {
    name = CurrencyConverter
    input = Science
    output = Funds
    minShare = 0.0
    maxShare = 1.0
    minRate = 100
    maxRate = 300
    AffectReasons = ScienceTransmission
    effectDescription = gains
  }
}
STRATEGY
{
  name = Plain
  title = Plain
  department = Operations
  groupTag = Misc,D
  minLeastDuration = 60
  maxLeastDuration = 100
  minLongestDuration = 1200
  maxLongestDuration = 1600
  requiredReputationMin = -1000
  requiredReputationMax = -1000
  initialCostFunds = 0
  initialCostReputation = 0
  initialCostScience = 0
  hasFactorSlider = True
  factorSliderSteps = 20
  EFFECT
  {
    name = CurrencyOperation
    currency = Funds
    operation = Multiply
    minValue = 1.00
    maxValue = 0.70
    AffectReasons = VesselRollout
    effectDescription = Off on launches
  }
  EFFECT
  {
    name = CurrencyOperation
    currency = Reputation
    operation = Add
    minValue = -1
    maxValue = -6
    AffectReasons = VesselRollout
    effectDescription = on each discount
  }
  EFFECT
  {
    name = CurrencyOperation
    currency = Funds
    operation = Multiply
    minValue = 1.00
    maxValue = 2.50
    AffectReasons = Progression
    effectDescription = to milestones
  }
  EFFECT
  {
    name = ValueModifier
    valueId = RecoveryMinimumDelta
    minValue = 1.05
    maxValue = 1.15
    effectDescription = to the minimum
  }
}
STRATEGY
{
  name = Grant
  title = Grant
  department = Public Relations
  groupTag = Emergency,A
  minLeastDuration = 0
  maxLeastDuration = 0
  minLongestDuration = 0
  maxLongestDuration = 0
  requiredReputationMin = -1000
  requiredReputationMax = 0
  initialCostFundsMin = 0.0
  initialCostReputation = 0.0
  initialCostScience = 0.0
  hasFactorSlider = True
  factorSliderSteps = 20
  EFFECT
  {
    name = CurrencyExchanger
    input = Reputation
    output = Funds
    minShare = 0.1
    maxShare = 1.0
    minRate = 100
    maxRate = 200
  }
}";


    private static (DemoFreePlaySession Session, CareerState State) Session(string mode = GameModeRules.Career)
    {
        var s = TestCraftHelper.CreateSession(bodyId: 20, bodiesConfigText: BodiesText);
        s.GameMode = mode;
        s.Difficulty = DifficultyPresets.ForMode(mode);
        s.ContractCatalogue = ContractsCatalogue.FromText(ContractFixture.CatalogueText, ContractFixture.AgentsText);
        s.StrategyCatalogue = StrategyCatalogue.FromText(Strategies, Departments);
        var state = new CareerState { Funds = 1_000_000 };
        if (GameModeRules.HasFunds(mode))
            s.Funds = new FundsAccount(state, () => s.Difficulty);
        s.BindContracts(state, 5, null);
        s.BindStrategies(state, null);
        return (s, state);
    }

    [Fact]
    public void A_career_game_binds_strategies_and_sandbox_and_science_do_not()
    {
        var (career, _) = Session();
        Assert.True(career.StrategiesActive);
        Assert.Null(career.AdministrationNotice);
        foreach (var mode in new[] { GameModeRules.Sandbox, GameModeRules.Science })
        {
            var (other, _) = Session(mode);
            Assert.False(other.StrategiesActive);
            Assert.Null(other.Strategies);
            Assert.Contains("career", other.AdministrationNotice);
            Assert.Empty(AdministrationModel.Build(other).Departments);
        }
    }

    [Fact]
    public void The_session_s_reward_function_applies_the_strategy_and_a_cancelled_one_is_whole_again()
    {
        var (s, state) = Session();
        Assert.Null(s.Strategies!.Activate("Plain", 0.5));
        // Milestones x 1.75 at half commitment (fixture): the reward function the contracts engine uses.
        var applied = s.Rewards!.Apply(new CareerReward(RewardReason.Milestone, "first flight", Funds: 1000));
        Assert.Equal(1750.0, applied.Funds, 9);
        Assert.Equal(1_000_000 + 1750.0, state.Funds, 9);
        Assert.Single(applied.Reward.Notes!);
        s.World.SetUniversalTime(s.World.UniversalTime + 100 * StrategyTuning.DaySeconds);
        Assert.Null(s.Strategies.Deactivate("Plain"));
        Assert.Equal(1000.0, s.Rewards.Preview(new CareerReward(RewardReason.Milestone, "again", Funds: 1000)).Funds, 9);
    }

    [Fact]
    public void A_launch_discount_lowers_the_launch_charge_and_the_entry_cost()
    {
        var (s, _) = Session();
        var cost = new CraftCost(20000, 0, 0, 0);
        Assert.Equal(20000.0, s.LaunchChargeOf(cost), 9);
        Assert.Null(s.Strategies!.Activate("Plain", 0.5));
        Assert.Equal(17000.0, s.LaunchChargeOf(cost), 9);
        // The refusal quotes the discounted charge: 17,000 is affordable at 18,000 and not at 16,999.
        s.Funds!.SetBalance(16999, FundsReason.Cheat);
        Assert.Contains("17,000", s.LaunchFundsRefusal(cost));
        s.Funds.SetBalance(17000, FundsReason.Cheat);
        Assert.Null(s.LaunchFundsRefusal(cost));
    }

    [Fact]
    public void The_administration_model_lists_departments_with_their_strategies_and_the_header_counts()
    {
        var (s, state) = Session();
        state.Reputation = 50; // ConvB needs 100: locked
        var model = AdministrationModel.Build(s);
        Assert.Equal(new[] { "Finances", "Operations", "Science", "Public Relations" }, model.Departments.Select(d => d.Name).ToArray());
        Assert.Equal(new[] { "ConvA" }, model.Departments[0].Strategies.Select(r => r.Name).ToArray());
        Assert.Equal("Head of Money", model.Departments[0].Head);
        var conv = model.Departments.SelectMany(d => d.Strategies).Single(r => r.Name == "ConvB");
        Assert.Contains("Needs reputation 100", conv.LockReason);
        Assert.Contains("Strategies in force: 0.", model.Header);
        Assert.Null(s.Strategies!.Activate("ConvA", 0.25));
        model = AdministrationModel.Build(s);
        Assert.Contains("Strategies in force: 1.", model.Header);
        Assert.Equal(0.25, Assert.Single(model.Active).Commitment!.Value, 9);
        var detail = AdministrationModel.DetailOf(s, "ConvA")!;
        Assert.True(detail.Active);
        Assert.Equal("Cost to activate: 2,000 funds", AdministrationModel.DetailOf(s, "ConvA")!.CostLine);
        Assert.Contains("Cannot be cancelled for 13 days", detail.DurationLine);
        Assert.Equal("Done once, when activated.", AdministrationModel.DetailOf(s, "Grant")!.DurationLine);
        Assert.Null(AdministrationModel.DetailOf(s, "Nothing"));
    }
}
