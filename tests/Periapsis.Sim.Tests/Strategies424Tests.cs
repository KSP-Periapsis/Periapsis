// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Data.Strategies;
using Periapsis.Data.Tests;
using Periapsis.Sim.Career;
using Periapsis.Sim.Science;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 424 (career step 12): the strategy catalogue read from the install, and the engine's rules. The rule tests use a small catalogue whose every number is written in the fixture below, so each
/// expected amount is worked by hand from it; the install tests count what the shipped files hold.
/// </summary>
[Trait("Tier", "Install")]
public class Strategies424Tests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly List<string> _folders = new();

    public Strategies424Tests(ITestOutputHelper output) => _out = output;

    public void Dispose()
    {
        foreach (var folder in _folders)
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
    }

    // A fixture, not the install's figures. Costs and rates are round so the hand sums are exact.
    private const string Fixture = @"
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

    private sealed class Rig
    {
        public CareerState State = new() { Funds = 100000, Reputation = 0, Science = 0 };
        public GameDifficulty Difficulty = DifficultyPresets.ForMode("Career");
        public double Ut;
        public double ScienceBalance;
        public int? MaxActive = 3;
        public double? MaxPercent = 100.0;
        public FundsAccount Funds = null!;
        public ReputationAccount Reputation = null!;
        public CareerRewards Rewards = null!;
        public StrategyEngine Engine = null!;
        public double ScienceBanked;
        public List<string> Notes = new();
    }

    private static Rig Make(string? text = null, double funds = 100000, double reputation = 0, StrategyCatalogue? catalogue = null)
    {
        var rig = new Rig();
        rig.State.Funds = funds;
        rig.State.Reputation = reputation;
        rig.Funds = new FundsAccount(rig.State, () => rig.Difficulty);
        rig.Reputation = new ReputationAccount(rig.State, () => rig.Difficulty);
        rig.Rewards = new CareerRewards(rig.Funds, rig.Reputation, points => rig.ScienceBanked += points, () => rig.Difficulty);
        rig.Engine = new StrategyEngine(rig.State, catalogue ?? StrategyCatalogue.FromText(text ?? Fixture), () => rig.Ut)
        {
            Funds = rig.Funds,
            Reputation = rig.Reputation,
            ScienceBalance = () => rig.ScienceBalance,
            SpendScience = p =>
            {
                if (rig.ScienceBalance + 1e-9 < p)
                    return false;
                rig.ScienceBalance -= p;
                return true;
            },
            AddScience = p => rig.ScienceBalance += p,
            MaxActive = () => rig.MaxActive,
            MaxCommitmentPercent = () => rig.MaxPercent,
        };
        rig.Engine.Noted += rig.Notes.Add;
        rig.Rewards.Modifiers.Add(rig.Engine);
        return rig;
    }

    // ---- the catalogue ---------------------------------------------------------------------------------------------------------------

    [InstallFact]
    public void The_fixture_reads_with_every_range_and_effect()
    {
        var catalogue = StrategyCatalogue.FromText(Fixture);
        Assert.Empty(catalogue.Problems);
        Assert.Equal(4, catalogue.Strategies.Count);
        var a = catalogue.Find("ConvA")!;
        Assert.Equal(new StrategyRange(1000, 5000), a.CostFunds);
        Assert.Equal(new StrategyRange(0, 0), a.CostReputation); // one plain key is a fixed value
        Assert.Equal(new StrategyRange(10, 20), a.LeastDuration);
        Assert.Equal("Basic,A", a.GroupTag);
        Assert.Equal(20, a.FactorSteps);
        var effect = Assert.Single(a.Effects);
        Assert.Equal(StrategyEffectKind.CurrencyConverter, effect.Kind);
        Assert.Equal(StrategyCurrency.Funds, effect.Input);
        Assert.Equal(StrategyCurrency.Reputation, effect.Output);
        Assert.Equal(new[] { "ContractReward", "Progression" }, effect.Reasons);
        Assert.Equal(0.002, effect.Rate.At(0.5), 12);
        // A range with only a Min key is fixed at it (the exchange strategy's cost).
        Assert.Equal(new StrategyRange(0, 0), catalogue.Find("Grant")!.CostFunds);
    }

    [InstallFact]
    public void The_install_holds_four_departments_and_eleven_strategies_with_twenty_one_effects()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var catalogue = StrategyCatalogue.FromInstall(root);
        Assert.Empty(catalogue.Problems);
        Assert.Equal(new[] { "Finances", "Science", "Public Relations", "Operations" }, catalogue.Departments.Select(d => d.Name).ToArray());
        Assert.Equal(11, catalogue.Strategies.Count);
        var effects = catalogue.Strategies.SelectMany(s => s.Effects).ToList();
        Assert.Equal(21, effects.Count);
        Assert.Equal(8, effects.Count(e => e.Kind == StrategyEffectKind.CurrencyConverter));
        Assert.Equal(2, effects.Count(e => e.Kind == StrategyEffectKind.CurrencyExchanger));
        Assert.Equal(9, effects.Count(e => e.Kind == StrategyEffectKind.CurrencyOperation));
        Assert.Equal(2, effects.Count(e => e.Kind == StrategyEffectKind.ValueModifier));
        // Every strategy belongs to a department the install lists; each department has at least one strategy.
        Assert.All(catalogue.Strategies, s => Assert.NotNull(catalogue.FindDepartment(s.Department)));
        Assert.All(catalogue.Departments, d => Assert.NotEmpty(catalogue.OfDepartment(d.Name)));
        // The groups the data pairs: A with A, B with B, C with C, D with D, and the two emergency strategies.
        var groups = catalogue.Strategies.GroupBy(s => s.GroupTag).ToDictionary(g => g.Key, g => g.Select(s => s.Name).OrderBy(n => n).ToArray());
        Assert.Equal(5, groups.Count(g => g.Value.Length == 2)); // the sixth group (recovery) has one
        Assert.Equal(11, groups.Values.Sum(v => v.Length));
        _out.WriteLine(string.Join("; ", groups.Select(g => g.Key + ": " + string.Join("+", g.Value))));
    }

    [InstallFact]
    public void The_install_numbers_come_through_unchanged()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var catalogue = StrategyCatalogue.FromInstall(root);
        var appreciation = catalogue.Find("AppreciationCampaignCfg")!;
        Assert.Equal(new StrategyRange(35000.0, 750000.0), appreciation.CostFunds);
        Assert.Equal(new StrategyRange(-500, 750), appreciation.RequiredReputation);
        Assert.Equal(new StrategyRange(60, 100), appreciation.LeastDuration);
        Assert.Equal(0.00015959268119807379, appreciation.Effects[0].Rate.Min, 15);
        Assert.Equal("Public Relations", appreciation.Department);
        var leadership = catalogue.Find("LeadershipInitiative")!;
        Assert.Equal(6, leadership.Effects.Count);
        Assert.Equal(new StrategyRange(1.0, 0.25), leadership.Effects[3].Value);
        Assert.Equal(new[] { "ContractAdvance", "ContractPenalty", "ContractReward" }, leadership.Effects[3].Reasons);
        var transponders = catalogue.Find("RecoveryTransponders")!;
        Assert.Equal(new[] { "RecoveryMinimumDelta", "RecoveryMaximumDelta" }, transponders.Effects.Select(e => e.ValueId).ToArray());
        Assert.Equal(new StrategyRange(-1000, -1000), transponders.RequiredReputation);
    }

    [InstallFact]
    public void Every_title_description_and_effect_phrase_resolves_in_the_install_dictionary()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var catalogue = StrategyCatalogue.FromInstall(root);
        var texts = new StrategyTexts(LocalizationDictionary.Load(File.ReadAllText(Path.Combine(root, "GameData", "Squad", "Localization", "dictionary.cfg"))));
        foreach (var s in catalogue.Strategies)
        {
            Assert.DoesNotContain("#autoLOC", texts.Title(s));
            Assert.DoesNotContain("#autoLOC", texts.Description(s));
            foreach (var line in StrategyDescriber.Lines(s, 0.5, texts))
                Assert.DoesNotContain("#autoLOC", line);
        }
        foreach (var d in catalogue.Departments)
        {
            Assert.DoesNotContain("#autoLOC", texts.DepartmentTitle(d));
            Assert.DoesNotContain("#autoLOC", texts.DepartmentDescription(d));
            Assert.DoesNotContain("#autoLOC", texts.DepartmentHead(d));
        }
        Assert.Empty(texts.Missing);
        Assert.Equal("Appreciation Campaign", texts.Title(catalogue.Find("AppreciationCampaignCfg")!));
    }

    // ---- an active conversion changes the reward by the expected factor ------------------------------------------------------------

    [InstallFact]
    public void A_funds_to_reputation_strategy_at_half_commitment_moves_half_of_a_contract_reward_at_the_rate()
    {
        var rig = Make();
        Assert.Null(rig.Engine.Activate("ConvA", 0.5));
        var before = rig.State.Funds;
        // Half the 10,000 funds (5,000) stays; 5,000 x 0.002 = 10 reputation arrives.
        var applied = rig.Rewards.Apply(new CareerReward(RewardReason.ContractReward, "Plant a flag", Funds: 10000));
        Assert.Equal(5000.0, applied.Funds, 9);
        Assert.Equal(10.0, applied.Reputation, 9);
        Assert.Equal(before + 5000.0, rig.State.Funds, 9);
        Assert.Equal(10.0, rig.State.Reputation, 9);
        Assert.NotNull(applied.Reward.Notes);
        Assert.Contains("Conv A", applied.Reward.Notes![0]);
    }

    [InstallFact]
    public void A_conversion_never_creates_currency_beyond_the_stated_rate()
    {
        foreach (var commitment in new[] { 0.05, 0.25, 0.5, 0.95, 1.0 })
            foreach (var income in new[] { 1.0, 137.5, 10000.0, 2.5e6 })
            {
                var rig = Make();
                Assert.Null(rig.Engine.Activate("ConvA", commitment));
                var result = rig.Engine.Evaluate(StrategyReasons.ContractReward, new StrategyAmounts(income, 0, 5));
                var share = commitment;
                var rate = 0.001 + 0.002 * commitment;
                // What left funds is what the rate turns into reputation, and the total in the input currency is conserved.
                Assert.Equal(income * (1 - share), result.Amounts.Funds, 6);
                Assert.Equal(5 + income * share * rate, result.Amounts.Reputation, 6);
                Assert.Equal(income, result.Amounts.Funds + income * share, 6);
            }
    }

    [InstallFact]
    public void A_transaction_no_strategy_names_is_left_alone_and_a_loss_is_never_converted()
    {
        var rig = Make();
        Assert.Null(rig.Engine.Activate("ConvA", 1.0));
        // The cheat, a person lost and a contract failure are not in the strategy's reasons; a failed contract is a penalty (not income).
        Assert.Equal(1000.0, rig.Rewards.Preview(new CareerReward(RewardReason.Cheat, "cheat", Funds: 1000)).Funds, 9);
        Assert.Equal(-50.0, rig.Rewards.Preview(new CareerReward(RewardReason.CrewLoss, "loss", Reputation: -50)).Reputation, 9);
        Assert.Equal(-300.0, rig.Rewards.Preview(new CareerReward(RewardReason.ContractFailure, "fail", Funds: -300)).Funds, 9);
        // Income of zero or less has nothing to convert.
        Assert.Empty(rig.Engine.Evaluate(StrategyReasons.ContractReward, new StrategyAmounts(0, 0, 0)).Notes);
    }

    [InstallFact]
    public void With_no_strategy_in_force_the_pipeline_is_unchanged()
    {
        var rig = Make();
        var applied = rig.Rewards.Apply(new CareerReward(RewardReason.ContractReward, "x", Funds: 777, Reputation: 3));
        Assert.Equal(777.0, applied.Funds, 9);
        Assert.Equal(3.0, applied.Reputation, 9);
        Assert.Null(applied.Reward.Notes);
    }

    [InstallFact]
    public void A_multiplier_is_read_at_the_commitment_and_applies_to_the_named_reason_only()
    {
        var rig = Make();
        Assert.Null(rig.Engine.Activate("Plain", 0.5));
        // Milestones x 1.75 (1.0 to 2.5 at half); contract rewards are not named.
        Assert.Equal(1750.0, rig.Rewards.Preview(new CareerReward(RewardReason.Milestone, "first flight", Funds: 1000)).Funds, 9);
        Assert.Equal(1000.0, rig.Rewards.Preview(new CareerReward(RewardReason.ContractReward, "x", Funds: 1000)).Funds, 9);
    }

    [InstallFact]
    public void A_launch_discount_costs_reputation_and_a_free_launch_costs_none()
    {
        var rig = Make();
        Assert.Null(rig.Engine.Activate("Plain", 0.5));
        // 0.85 of the charge at half commitment; reputation -3.5 (-1 to -6) for the discount.
        Assert.Equal(0.85, rig.Engine.ChargeFactor(StrategyReasons.VesselRollout), 9);
        var quote = rig.Engine.QuoteCharge(StrategyReasons.VesselRollout, 20000);
        Assert.Equal(17000.0, quote.Funds, 9);
        Assert.Equal(-3.5, quote.Reputation, 9);
        rig.Engine.SettleCharge(StrategyReasons.VesselRollout, 20000);
        Assert.Equal(-3.5, rig.State.Reputation, 9);
        // Nothing to discount: no reputation is taken.
        rig.Engine.SettleCharge(StrategyReasons.VesselRollout, 0);
        Assert.Equal(-3.5, rig.State.Reputation, 9);
    }

    [InstallFact]
    public void A_value_modifier_scales_the_named_value_at_the_commitment()
    {
        var rig = Make();
        Assert.Equal(1.0, rig.Engine.ValueFactor(StrategyValueIds.RecoveryMinimumDelta), 9);
        Assert.Null(rig.Engine.Activate("Plain", 1.0));
        Assert.Equal(1.15, rig.Engine.ValueFactor(StrategyValueIds.RecoveryMinimumDelta), 9);
        Assert.Equal(1.0, rig.Engine.ValueFactor(StrategyValueIds.RecoveryMaximumDelta), 9);
        // The recovery share at the far end rises by that factor (the floor 0.25, times 1.15).
        Assert.Equal(FundsTuning.RecoveryFloor * 1.15, FundsTuning.RecoveryFraction(1e9, 1000, 1.0, 1.15), 9);
    }

    [InstallFact]
    public void Field_science_is_converted_before_it_is_banked()
    {
        var rig = Make();
        rig.State.Reputation = 200; // above the strategy's reputation gate
        Assert.Null(rig.Engine.Activate("ConvB", 0.5));
        var fundsBefore = rig.State.Funds;
        // 40 points at half commitment: 20 stay science, 20 x 200 funds (rate 100 to 300 at half) = 4,000 funds.
        var kept = rig.Engine.FieldScience(StrategyReasons.ScienceTransmission, 40);
        Assert.Equal(20.0, kept, 9);
        Assert.Equal(fundsBefore + 4000.0, rig.State.Funds, 9);
        // A recovery is not a transmission: untouched.
        Assert.Equal(40.0, rig.Engine.FieldScience(StrategyReasons.VesselRecovery, 40), 9);
    }

    [InstallFact]
    public void The_science_ledger_banks_only_what_the_strategy_left()
    {
        var rig = Make();
        rig.State.Reputation = 200;
        Assert.Null(rig.Engine.Activate("ConvB", 0.5));
        // A made-up experiment: a full result of 20 Mits is worth 5 points (base 10, cap 20, data scale 2, body multiplier 0.5), as in the ledger's own tests.
        var probe = new ScienceSubjectValue("Probe", 10, 20, 2, 0.5, 1.0);
        var ledger = new ScienceLedger { Enabled = true, Resolver = (_, _, _) => probe };
        ledger.UseBalance(rig.State);
        ledger.PointsFilter = (kind, points) => rig.Engine.FieldScience(kind == ScienceEventKind.Transmitted ? StrategyReasons.ScienceTransmission : StrategyReasons.VesselRecovery, points);
        var before = rig.State.Funds;
        ledger.Record(new ScienceEvent(ScienceEventKind.Transmitted, 100, "Vessel", "part", "probe@BodySrfLanded", "probe", "Body", ScienceSituation.Landed, 20, 0.0, 1.0));
        // The subject earned the whole 5; half of it (2.5) is banked as science, the other half became 2.5 x 200 funds (rate 100 to 300 at half).
        Assert.Equal(5.0, ledger.EarnedOf("probe@BodySrfLanded"), 9);
        Assert.Equal(2.5, rig.State.Science, 9);
        Assert.Equal(before + 500.0, rig.State.Funds, 9);
        // A recovery is a different reason: banked whole.
        ledger.Record(new ScienceEvent(ScienceEventKind.Recovered, 100, "Vessel", "part", "probe@BodySrfLanded", "probe", "Body", ScienceSituation.Landed, 20, 0.0));
        Assert.Equal(2.5 + 2.5, rig.State.Science, 9); // 20 Mits at half of what is left of the cap (5 of 10): 2.5
        Assert.Equal(before + 500.0, rig.State.Funds, 9);
    }

    // ---- the activation limits ----------------------------------------------------------------------------------------------------------

    [InstallFact]
    public void Two_strategies_of_one_group_cannot_be_in_force_together()
    {
        var rig = Make(reputation: 200);
        Assert.Null(rig.Engine.Activate("ConvA", 0.25));
        var refusal = rig.Engine.ActivationRefusal("ConvB", 0.25);
        Assert.NotNull(refusal);
        Assert.Contains("Conv A", refusal);
        Assert.Single(rig.State.Strategies);
        // Cancel it (after its least duration) and the other can take the place.
        rig.Ut = 100 * StrategyTuning.DaySeconds;
        Assert.Null(rig.Engine.Deactivate("ConvA"));
        Assert.Null(rig.Engine.ActivationRefusal("ConvB", 0.25));
    }

    [InstallFact]
    public void The_administration_level_caps_how_many_strategies_are_in_force()
    {
        var rig = Make(reputation: 200);
        rig.MaxActive = 1;
        Assert.Null(rig.Engine.Activate("ConvA", 0.25));
        var refusal = rig.Engine.ActivationRefusal("Plain", 0.25);
        Assert.Contains("1 strategy", refusal);
        rig.MaxActive = 3;
        Assert.Null(rig.Engine.Activate("Plain", 0.25));
        Assert.Equal(2, rig.Engine.Active.Count);
    }

    [InstallFact]
    public void The_commitment_is_limited_by_the_building_level_and_snapped_to_the_slider()
    {
        var rig = Make();
        var def = rig.Engine.Catalogue.Find("ConvA")!;
        rig.MaxPercent = 25.0;
        Assert.Equal(0.25, rig.Engine.MaximumCommitment, 9);
        Assert.Equal(0.25, rig.Engine.Snap(def, 0.9), 9);
        Assert.Equal(0.05, rig.Engine.Snap(def, 0.0), 9); // at least one step
        Assert.Equal(0.15, rig.Engine.Snap(def, 0.14), 9);
        Assert.Contains("up to 25 %", rig.Engine.ActivationRefusal("ConvA", 0.5));
        Assert.Contains("not allowed", rig.Engine.ActivationRefusal("ConvA", 0.0));
        Assert.Empty(rig.State.Strategies);
        rig.MaxPercent = 60.0;
        Assert.Equal(0.6, rig.Engine.Snap(def, 1.0), 9);
        rig.MaxPercent = 100.0;
        Assert.Equal(1.0, rig.Engine.Snap(def, 1.0), 9);
        Assert.Null(rig.Engine.Activate("ConvA", 1.0));
    }

    [InstallFact]
    public void Reputation_gates_a_strategy_and_the_lock_says_why()
    {
        var rig = Make(reputation: 99);
        var def = rig.Engine.Catalogue.Find("ConvB")!;
        Assert.Contains("Needs reputation 100", rig.Engine.LockReason(def));
        Assert.Contains("Needs reputation 100", rig.Engine.ActivationRefusal("ConvB", 0.5));
        rig.State.Reputation = 100;
        Assert.Null(rig.Engine.LockReason(def));
        Assert.Null(rig.Engine.Activate("ConvB", 0.5));
    }

    [InstallFact]
    public void Activation_takes_the_cost_at_the_commitment_and_a_short_balance_takes_nothing()
    {
        var rig = Make(funds: 1999);
        // 1,000 to 5,000 funds: 2,000 at a quarter commitment.
        Assert.Equal(2000.0, StrategyEngine.CostAt(rig.Engine.Catalogue.Find("ConvA")!, 0.25).Funds, 9);
        Assert.Contains("2,000 funds", rig.Engine.Activate("ConvA", 0.25));
        Assert.Equal(1999.0, rig.State.Funds, 9);
        Assert.Empty(rig.State.Strategies);
        rig.State.Funds = 2500;
        Assert.Null(rig.Engine.Activate("ConvA", 0.25));
        Assert.Equal(500.0, rig.State.Funds, 9);
        var entry = Assert.Single(rig.State.Strategies);
        Assert.Equal(0.25, entry.Commitment, 9);
        Assert.Contains("already in force", rig.Engine.Activate("ConvA", 0.25));
    }

    [InstallFact]
    public void A_strategy_cannot_be_cancelled_before_its_least_duration_and_ends_at_its_longest()
    {
        var rig = Make();
        // Half commitment: least 15 days, longest 150 days.
        Assert.Null(rig.Engine.Activate("ConvA", 0.5));
        rig.Ut = 14 * StrategyTuning.DaySeconds;
        Assert.Contains("another 1 days", rig.Engine.Deactivate("ConvA"));
        Assert.Single(rig.State.Strategies);
        rig.Ut = 15 * StrategyTuning.DaySeconds;
        Assert.Null(rig.Engine.DeactivationRefusal("ConvA"));
        Assert.Contains("not in force", rig.Engine.DeactivationRefusal("Nothing"));
        // Reactivate and let it run out.
        Assert.Null(rig.Engine.Deactivate("ConvA"));
        rig.Ut = 20 * StrategyTuning.DaySeconds;
        Assert.Null(rig.Engine.Activate("ConvA", 0.5));
        rig.Ut = (20 + 149.9) * StrategyTuning.DaySeconds;
        Assert.True(rig.Engine.IsActive("ConvA"));
        rig.Ut = (20 + 150) * StrategyTuning.DaySeconds;
        Assert.False(rig.Engine.IsActive("ConvA"));
        Assert.Empty(rig.State.Strategies);
        Assert.Contains(rig.Notes, n => n.Contains("Conv A has ended"));
    }

    [InstallFact]
    public void An_emergency_exchange_is_done_once_and_not_held()
    {
        var rig = Make(reputation: -400, funds: 0);
        // Half commitment: share 0.55 of the stock above the floor (-1000): 600 x 0.55 = 330 reputation, at 150 funds each = 49,500.
        Assert.Null(rig.Engine.Activate("Grant", 0.5));
        Assert.Empty(rig.State.Strategies);
        Assert.Equal(-400.0 - 330.0, rig.State.Reputation, 9);
        Assert.Equal(330.0 * 150.0, rig.State.Funds, 9);
        Assert.Contains(rig.Notes, n => n.Contains("Grant"));
    }

    // ---- save and load -----------------------------------------------------------------------------------------------------------------

    [InstallFact]
    public void The_strategies_in_force_survive_a_save_and_a_load()
    {
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-424-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        var rig = Make(reputation: 200);
        rig.Ut = 5 * StrategyTuning.DaySeconds;
        Assert.Null(rig.Engine.Activate("ConvA", 0.4));
        rig.Ut = 6 * StrategyTuning.DaySeconds;
        Assert.Null(rig.Engine.Activate("Plain", 0.7));
        CareerStore.Save(folder, rig.State);
        Assert.Contains("\"strategies\"", File.ReadAllText(CareerStore.PathIn(folder)));

        var loaded = CareerStore.Load(folder);
        Assert.Equal(new[] { "ConvA", "Plain" }, loaded.Strategies.Select(s => s.Name).ToArray());
        Assert.Equal(0.4, loaded.Strategies[0].Commitment, 9);
        Assert.Equal(5 * StrategyTuning.DaySeconds, loaded.Strategies[0].ActivatedUT, 6);
        Assert.Equal(0.7, loaded.Strategies[1].Commitment, 9);
        // An engine over the loaded state applies the same effect: the conversion at 0.4 of 1,000 funds moves 400, rate 0.0018.
        var again = Make();
        again.State.Strategies = loaded.Strategies;
        again.Ut = 7 * StrategyTuning.DaySeconds;
        var result = again.Engine.Evaluate(StrategyReasons.ContractReward, new StrategyAmounts(1000, 0, 0));
        Assert.Equal(600.0, result.Amounts.Funds, 9);
        Assert.Equal(400.0 * (0.001 + 0.002 * 0.4), result.Amounts.Reputation, 9);
    }

    [InstallFact]
    public void A_game_saved_before_strategies_loads_with_none_in_force()
    {
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-424-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        File.WriteAllText(CareerStore.PathIn(folder), "{ \"version\": 1, \"funds\": 5, \"activeStrategies\": [\"old\"] }");
        var loaded = CareerStore.Load(folder);
        Assert.Equal(5.0, loaded.Funds, 9);
        Assert.Empty(loaded.Strategies);
    }

    // ---- the install's own strategies through the engine --------------------------------------------------------------------------

    [InstallFact]
    public void The_installs_launch_discount_strategy_prices_a_launch_by_its_commitment()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var rig = Make(catalogue: StrategyCatalogue.FromInstall(root), reputation: 100, funds: 1e7);
        // Aggressive Negotiations: reputation 10 to 100 to activate (55 at half), launches x 1.00 to 0.70 (0.85 at half), -1 to -6 reputation on each discount (-3.5).
        Assert.Null(rig.Engine.Activate("AgressiveNegotiations", 0.5));
        Assert.Equal(100.0 - 55.0, rig.State.Reputation, 9);
        Assert.Equal(0.85, rig.Engine.ChargeFactor(StrategyReasons.VesselRollout), 9);
        Assert.Equal(0.995, rig.Engine.ChargeFactor(StrategyReasons.StructureConstruction), 9);
        var quote = rig.Engine.QuoteCharge(StrategyReasons.VesselRollout, 10000);
        Assert.Equal(8500.0, quote.Funds, 9);
        Assert.Equal(-3.5, quote.Reputation, 9);
        // The other strategy of its group (Leadership Initiative) is refused while it is in force.
        Assert.Contains("Cannot be combined", rig.Engine.ActivationRefusal("LeadershipInitiative", 0.25));
        Assert.NotNull(rig.Engine.ActivationRefusal("LeadershipInitiative", 0.25));
    }

    [InstallFact]
    public void The_installs_leadership_strategy_multiplies_milestones_and_cuts_contract_penalties()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var rig = Make(catalogue: StrategyCatalogue.FromInstall(root), reputation: 200, funds: 1e7);
        rig.MaxPercent = 100.0;
        rig.State.Science = rig.ScienceBalance = 1000;
        Assert.Null(rig.Engine.Activate("LeadershipInitiative", 1.0));
        // Full commitment: milestone gains x 2.5 in funds and reputation, contract gains and penalties x 0.25.
        var milestone = rig.Rewards.Preview(new CareerReward(RewardReason.Milestone, "m", Funds: 1000, Reputation: 10));
        Assert.Equal(2500.0, milestone.Funds, 9);
        Assert.Equal(25.0, milestone.Reputation, 9);
        Assert.Equal(250.0, rig.Rewards.Preview(new CareerReward(RewardReason.ContractReward, "c", Funds: 1000)).Funds, 9);
        Assert.Equal(-75.0, rig.Rewards.Preview(new CareerReward(RewardReason.ContractFailure, "c", Funds: -300)).Funds, 9);
    }

    [InstallFact]
    public void The_installs_conversion_strategies_never_turn_a_unit_into_more_than_their_rate()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var catalogue = StrategyCatalogue.FromInstall(root);
        foreach (var def in catalogue.Strategies.Where(s => s.Effects.Any(e => e.Kind == StrategyEffectKind.CurrencyConverter)))
            foreach (var commitment in new[] { 0.05, 0.5, 1.0 })
            {
                var rig = Make(catalogue: catalogue, reputation: 500, funds: 1e9);
                rig.State.Science = rig.ScienceBalance = 1e6;
                Assert.Null(rig.Engine.Activate(def.Name, commitment));
                foreach (var effect in def.Effects.Where(e => e.Kind == StrategyEffectKind.CurrencyConverter))
                    foreach (var reason in effect.Reasons)
                    {
                        var income = new StrategyAmounts(0, 0, 0).With(effect.Input!.Value, 1000.0);
                        var result = rig.Engine.Evaluate(reason, income);
                        var share = effect.Share.At(commitment);
                        Assert.Equal(1000.0 * (1 - share), result.Amounts.Of(effect.Input!.Value), 6);
                        Assert.Equal(1000.0 * share * effect.Rate.At(commitment), result.Amounts.Of(effect.Output!.Value), 6);
                    }
            }
    }

    [InstallFact]
    public void The_effect_lines_show_the_share_the_rate_and_the_change_at_the_commitment()
    {
        var catalogue = StrategyCatalogue.FromText(Fixture);
        var convA = StrategyDescriber.Lines(catalogue.Find("ConvA")!, 0.5, StrategyTexts.Plain);
        Assert.Equal("Income: 50 % of the funds becomes reputation, 0.002 reputation per funds", Assert.Single(convA));
        var plain = StrategyDescriber.Lines(catalogue.Find("Plain")!, 0.5, StrategyTexts.Plain);
        Assert.Equal("Off on launches: funds -15 %", plain[0]);
        Assert.Equal("On each discount: reputation -3.5", plain[1]);
        Assert.Equal("To milestones: funds +75 %", plain[2]);
        Assert.Equal("To the minimum: x1.1", plain[3]);
    }
}
