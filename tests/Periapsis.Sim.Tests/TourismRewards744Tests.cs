// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Data.Science;
using Periapsis.Data.Tests;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 744: a tour's funds are the install's fare (<c>Tour.Funds.DefaultFare</c>) times tourists times destinations times the prestige factor times the body's recovery slot, and the
/// install states no advance, no failure fine and no science for a tour. The sweep prints every body and destination kind the generator offers against that expectation.
/// </summary>
public class TourismRewards744Tests
{
    private readonly ITestOutputHelper _out;

    /// <summary>Plan 748's example table (owner design decision 2026-10-29): fare before the prestige factor, by (body factor, trip, tourists). Home 1, first moon 2, second moon 2.5.</summary>
    private static readonly Dictionary<(double, SituationGoal, int), double> Examples = new()
    {
        [(1.0, SituationGoal.Space, 1)] = 9_600, [(1.0, SituationGoal.Space, 2)] = 13_200, [(1.0, SituationGoal.Space, 3)] = 16_800,
        [(1.0, SituationGoal.Orbit, 1)] = 16_000, [(1.0, SituationGoal.Orbit, 2)] = 22_000, [(1.0, SituationGoal.Orbit, 3)] = 28_000,
        [(2.0, SituationGoal.Flyby, 1)] = 22_400, [(2.0, SituationGoal.Flyby, 2)] = 30_800, [(2.0, SituationGoal.Flyby, 3)] = 39_200,
        [(2.0, SituationGoal.Orbit, 1)] = 32_000, [(2.0, SituationGoal.Orbit, 2)] = 44_000, [(2.0, SituationGoal.Orbit, 3)] = 56_000,
        // Plan 789: a landing's trip factor is 1 (the place factor carries it), so a landing at a place of factor 2 or 2.5 pays what an orbit there did.
        [(2.0, SituationGoal.Landed, 1)] = 32_000, [(2.0, SituationGoal.Landed, 2)] = 44_000, [(2.0, SituationGoal.Landed, 3)] = 56_000,
        [(2.5, SituationGoal.Landed, 1)] = 40_000, [(2.5, SituationGoal.Landed, 2)] = 55_000, [(2.5, SituationGoal.Landed, 3)] = 70_000,
    };

    public TourismRewards744Tests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void The_fare_formula_gives_the_owner_example_table_exactly()
    {
        var tuning = new ContractTuning(ContractsCatalogue.FromText(""));
        foreach (var ((body, goal, tourists), expected) in Examples)
            Assert.Equal(expected, body * (tuning.TourFareBase + tuning.TourFarePerTourist * tourists) * tuning.TourTripFactor(goal), 6);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_tour_the_generator_offers_pays_the_install_fare_times_tourists_prestige_and_the_body_factor()
    {
        var root = KspCorpus.InstallRoot;
        var data = KspCorpus.KspDataDirectory;
        if (root == null || data == null)
            return;
        var catalogue = ContractsCatalogue.FromInstall(root);
        var tour = catalogue.Find(ContractTypes.Tour)!;
        // Plan 748: the install's flat fare is no longer used (our own design, owner-chosen); it is still read, as the old figure.
        Assert.Equal(13000.0, tour.Block("Funds", "DefaultFare"));
        Assert.Equal(0.0, tour.Block("Funds", "BaseAdvance"));
        Assert.Equal(0.0, tour.Block("Funds", "BaseReward"));
        Assert.Equal(0.0, tour.Block("Science", "BaseReward"));
        Assert.Equal(20.0, tour.Block("Reputation", "BaseReward"));
        Assert.Equal(10.0, tour.Block("Reputation", "BaseFailure"));

        var table = BodyScienceReader.ReadFromDataDirectory(data);
        // The home slot: the one body whose landed multiplier is 0.3 and recovery 1 (names are never written here).
        var homeName = table.Values.Single(v => v.Recovery == 1.0 && System.Math.Abs(v.Landed - 0.3) < 1e-9).BodyName;
        var infos = new List<ContractBodyInfo>();
        foreach (var v in table.Values)
        {
            var home = v.BodyName == homeName;
            infos.Add(new ContractBodyInfo(v.BodyName, home, false, home, home, 200_000, home ? 70_000 : 0, 1e9, v.Recovery, home ? (-0.1, -74.5) : null, true, home ? null : homeName));
        }
        var difficulty = DifficultyPresets.ForMode("Career");
        var state = new CareerState { Funds = 100_000 };
        var funds = new FundsAccount(state, () => difficulty);
        var reputation = new ReputationAccount(state, () => difficulty);
        var rewards = new CareerRewards(funds, reputation, _ => { }, () => difficulty);
        var world = new ContractWorldInfo(
            infos, Array.Empty<ContractTestPart>(), _ => true, name => name, s => "Person" + s.ToString(System.Globalization.CultureInfo.InvariantCulture),
            IsLand: (body, lat, lon) => true, PartHasModule: (part, module) => false, UnlockedPartHasModule: module => true);
        state.Contracts = new ContractBook { Seed = 1 };
        state.Contracts.Milestones.Add("Space");
        foreach (var v in infos)
        {
            state.Contracts.Milestones.Add("Orbit:" + v.Name);
            state.Contracts.Milestones.Add("Flyby:" + v.Name);
            state.Contracts.Milestones.Add("Land:" + v.Name);
        }
        var engine = new ContractEngine(state, catalogue, rewards, () => difficulty, 1) { HomeBody = homeName, World = () => world };
        var tuning = engine.Tuning;

        var agentRatio = new Dictionary<string, double>();
        var examplesSeen =new HashSet<(double, SituationGoal, int)>();
        var rows = new SortedDictionary<string, (double Funds, double Expected, int Tourists, ContractPrestige Prestige, double Rep, double Factor)>(StringComparer.Ordinal);
        for (var salt = 0; salt < 4000; salt++)
        {
            var made = engine.Generator.TryMake(state.Contracts!, world, ContractTypes.Tour, new ContractRandom(salt + 1, 1, salt), 0.0, 0.9);
            if (made is null)
                continue;
            var stop = made.Parameters.First(p => p.Kind == ParameterKind.ReachSituation);
            // Plan 789: the place factor of plan 782 (this fixture has no orbit data, so the recovery-slot stand-in), with the trip factor inside.
            var factor = engine.Generator.Pricing.TourStopFactor(infos.First(b => b.Name == stop.Body), stop.Goal!.Value);
            var tourists = made.Parameters.SelectMany(p => p.People).Distinct().Count();
            // The issuing agent's mentality then bends the stakes (plan 421, [H] size): funds up for a commercial one.
            var agent = catalogue.Agents.First(a => a.Name == made.Agent);
            var fundsScale = 1.0 + (agent.Has("Commercial") ? tuning.MentalityStrength * (agent.WeightOf("Commercial") <= 0.0 ? 1.0 : agent.WeightOf("Commercial")) : 0.0);
            // No prestige factor on the fare (owner, 2026-10-29): the table is what a tour pays at any star level.
            var expected = System.Math.Round(factor * (10_000.0 + 6_000.0 * tourists) * fundsScale);
            if (fundsScale == 1.0 && Examples.TryGetValue((System.Math.Round(factor, 6), stop.Goal!.Value, tourists), out var example))
            {
                Assert.Equal(example, made.Rewards.RewardFunds, 3);
                examplesSeen.Add((System.Math.Round(factor, 6), stop.Goal!.Value, tourists));
            }
            var expectedRep = System.Math.Round(20.0 * tuning.PrestigeReputation[made.Prestige] * factor);
            // The issuing agent bends reputation too (plan 421), so the ratio to the plain figure must be one constant per agent.
            var ratio = made.Rewards.RewardReputation / expectedRep;
            if (agentRatio.TryGetValue(made.Agent, out var seen))
                Assert.True(System.Math.Abs(seen - ratio) <= 0.1 * seen, made.Agent + " " + seen + " vs " + ratio);
            else
                agentRatio[made.Agent] = ratio;
            Assert.True(System.Math.Abs(expected - made.Rewards.RewardFunds) <= 1.0, expected + " vs " + made.Rewards.RewardFunds);
            Assert.Equal(0.0, made.Rewards.AdvanceFunds);
            Assert.Equal(0.0, made.Rewards.RewardScience);
            if (fundsScale != 1.0)
                continue;
            rows[stop.Body + "|" + stop.Goal + "|" + made.Prestige] = (made.Rewards.RewardFunds, expected, tourists, made.Prestige, made.Rewards.RewardReputation, factor);
        }
        Assert.NotEmpty(rows);
        Assert.NotEmpty(examplesSeen);
        foreach (var (key, r) in rows)
            _out.WriteLine($"{key,-34} tourists {r.Tourists} factor {r.Factor,4} funds {r.Funds,8} expected {r.Expected,8} rep {r.Rep}");
    }
}
