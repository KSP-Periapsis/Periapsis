// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Contracts;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 421 against the reference install: the dictionary keys the engine uses, the real catalogue's numbers in generated offers, and the 66 test-subject parts.</summary>
[Trait("Tier", "Install")]
public class ContractsInstall421Tests
{
    private readonly ITestOutputHelper _out;

    public ContractsInstall421Tests(ITestOutputHelper output) => _out = output;

    private static LocalizationDictionary? Dictionary(string root) =>
        LocalizationDictionary.Load(File.ReadAllText(Path.Combine(root, "GameData", "Squad", "Localization", "dictionary.cfg")));

    [InstallFact]
    public void Every_dictionary_key_the_engine_uses_resolves_to_a_text()
    {
        var root = KspCorpus.InstallRootRequired;
        var texts = new ContractTexts(Dictionary(root));
        var keys = ContractTextKeys.All().ToList();
        foreach (var key in keys)
        {
            var text = texts.Render(key);
            Assert.NotEqual(key, text);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
        }
        Assert.Empty(texts.Missing);
        _out.WriteLine(keys.Count + " keys, all resolve");
        Assert.True(keys.Count >= 80);
    }

    [InstallFact]
    public void A_text_fills_its_placeholders_and_resolves_nested_keys_and_situation_phrases()
    {
        var root = KspCorpus.InstallRootRequired;
        var texts = new ContractTexts(Dictionary(root));
        Assert.Equal("Plant flag on Moon.", texts.Render(ContractTextKeys.FlagTitle, new[] { "Moon" }));
        Assert.Equal("Land on Moon", texts.Render(ContractTextKeys.LandParameter, new[] { "Moon" }));
        Assert.Equal("Test Engine X landed at Home.", texts.Render(ContractTextKeys.TestTitle, new[] { "Engine X", "@" + ContractTextKeys.TestLanded + "|Home" }));
        Assert.Equal("Test Engine X at the Launch Site.", texts.Render(ContractTextKeys.TestTitle, new[] { "Engine X", "@" + ContractTextKeys.TestAtLaunchSite + "|" }));
        // A key as an argument (a request's part description) is looked up; the pronoun tags of the rescue synopsis read as words.
        Assert.Contains("Have a mystery goo unit on the satellite", texts.Render(ContractTextKeys.SatellitePartParameter, new[] { "#autoLOC_500052", "satellite" }));
        var synopsis = texts.Render(ContractTextKeys.RescueSynopsis, new[] { "Jon", "Home", "Home" });
        Assert.DoesNotContain("<<", synopsis);
        Assert.StartsWith("Rescue Jon, who is stranded in orbit around Home. Return them safely to Home.", synopsis);
        // A missing key shows as itself and is recorded.
        Assert.Equal("#autoLOC_000", texts.Render("#autoLOC_000"));
        Assert.Contains("#autoLOC_000", texts.Missing);
    }

    private static ContractWorldInfo World(IReadOnlyList<ContractTestPart> parts, Func<string, bool> unlocked, Func<string, string>? title = null) => new(
        new[]
        {
            new ContractBodyInfo("Home", true, false, true, true, 600_000, 70_000, 84_159_286, 1.0),
            new ContractBodyInfo("Moon", false, false, false, false, 200_000, 0, 2_429_559, 2.0),
            new ContractBodyInfo("Sun", false, true, false, false, 261_600_000, 0, 1e15, 1.0),
        },
        parts,
        unlocked,
        title ?? (n => n),
        seed => "Person " + seed);

    private static CareerState NewState() => new() { Funds = 25_000 };

    [InstallFact]
    public void Offers_from_the_real_catalogue_carry_the_data_numbers_and_render_with_the_dictionary()
    {
        var root = KspCorpus.InstallRootRequired;
        var catalogue = ContractsCatalogue.FromInstall(root);
        var texts = new ContractTexts(Dictionary(root));
        var difficulty = DifficultyPresets.ForMode("Career");
        var state = NewState();
        var rewards = new CareerRewards(new FundsAccount(state, () => difficulty), new ReputationAccount(state, () => difficulty), null, () => difficulty);
        var parts = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Item1.Parts;
        var testParts = parts.Where(p => TestSubjectData.ReadPart(p) is not null).Select(p => new ContractTestPart(p.Name, p.Name, TestSubjectData.ReadPart(p)!)).ToList();
        var seen = new Dictionary<string, int>();
        var rendered = 0;
        for (var seed = 1; seed <= 40; seed++)
        {
            var s = NewState();
            var r = new CareerRewards(new FundsAccount(s, () => difficulty), new ReputationAccount(s, () => difficulty), null, () => difficulty);
            var tuning = new ContractTuning(catalogue) { OfferTarget = 30 };
            var engine = new ContractEngine(s, catalogue, r, () => difficulty, seed, tuning: tuning) { HomeBody = "Home" };
            engine.World = () => World(testParts, name => name is "thermometer" or "sensorThermometer" or "GooExperiment", n => n);
            s.Contracts!.Milestones.AddRange(new[] { "Space", "Orbit:Home", "Orbit:Moon", "Land:Moon" });
            engine.RefreshOffers(1000.0, false);
            foreach (var o in engine.Offered)
            {
                seen[o.TypeName] = seen.GetValueOrDefault(o.TypeName) + 1;
                Assert.True(o.Rewards.RewardFunds > 0 || o.TypeName == ContractTypes.Science, ContractGenerator.Describe(o));
                Assert.True(o.Rewards.AdvanceFunds >= 0);
                Assert.True(o.ExpireUt > 1000.0 && o.DeadlineSeconds > 0);
                Assert.NotNull(catalogue.FindAgent(o.Agent));
                var title = texts.Render(o.TitleKey, o.TitleArgs);
                var synopsis = texts.Render(o.SynopsisKey, o.SynopsisArgs);
                var complete = texts.Render(o.CompleteKey, o.CompleteArgs);
                Assert.DoesNotContain("<<", title + synopsis + complete);
                Assert.DoesNotContain("#autoLOC", title + synopsis + complete);
                foreach (var p in o.Parameters)
                {
                    var line = texts.Render(p.TitleKey, p.TitleArgs);
                    Assert.DoesNotContain("<<", line);
                    Assert.DoesNotContain("#autoLOC", line);
                }
                rendered++;
            }
        }
        _out.WriteLine(rendered + " offers rendered; by type: " + string.Join(", ", seen.OrderBy(kv => kv.Key).Select(kv => kv.Key + " " + kv.Value)));
        // Plan 426 added the survey, station, base and tour to the five of plan 421.
        // Plan 783: field research needs a science ledger and the science parts to name subjects, which this world has not (ContractVariantTests covers it).
        // Plan 790: the asteroid types need a grabbing unit and a survey telescope unlocked (AsteroidScienceTests covers them).
        Assert.True(seen.Keys.Count == ContractTypes.Generated.Count(t => t is not (ContractTypes.FieldResearch or ContractTypes.Arm or ContractTypes.Sentinel or ContractTypes.CometDetection or ContractTypes.CometSample)), "every generated type appears: " + string.Join(",", seen.Keys));
        Assert.Empty(texts.Missing);
        Assert.NotNull(rewards);
    }

    [InstallFact]
    public void A_flag_at_home_pays_the_data_base_numbers_times_the_agents_stakes()
    {
        var root = KspCorpus.InstallRootRequired;
        var catalogue = ContractsCatalogue.FromInstall(root);
        var def = catalogue.Find("Flag")!;
        var difficulty = DifficultyPresets.ForMode("Career");
        for (var seed = 1; seed <= 12; seed++)
        {
            var s = NewState();
            var r = new CareerRewards(new FundsAccount(s, () => difficulty), new ReputationAccount(s, () => difficulty), null, () => difficulty);
            var tuning = new ContractTuning(catalogue) { OfferTarget = 12 };
            var engine = new ContractEngine(s, catalogue, r, () => difficulty, seed, tuning: tuning) { HomeBody = "Home" };
            engine.World = () => World(Array.Empty<ContractTestPart>(), _ => true);
            engine.RefreshOffers(0.0, false);
            var flag = engine.Offered.FirstOrDefault(o => o.TypeName == ContractTypes.Flag);
            if (flag is null)
                continue;
            var agent = catalogue.FindAgent(flag.Agent)!;
            var funds = 1.0 + (agent.Has("Commercial") ? 0.25 * (agent.WeightOf("Commercial") <= 0 ? 1.0 : agent.WeightOf("Commercial")) : 0.0);
            var rep = 1.0 + (agent.Has("Stern") ? 0.25 * (agent.WeightOf("Stern") <= 0 ? 1.0 : agent.WeightOf("Stern")) : 0.0)
                - (agent.Has("EasyGoing") ? 0.25 * (agent.WeightOf("EasyGoing") <= 0 ? 1.0 : agent.WeightOf("EasyGoing")) : 0.0);
            // Trivial at home: since plan 782 the funds are the flag's own price (a quarter of the 40,000 base, 30 % of it at acceptance) scaled by the agent; the reputation is still the data's 14 and 7.
            Assert.Equal(ContractPrestige.Trivial, flag.Prestige);
            Assert.Equal(System.Math.Round(3_000.0 * funds), flag.Rewards.AdvanceFunds, 9);
            Assert.Equal(System.Math.Round(7_000.0 * funds), flag.Rewards.RewardFunds, 9);
            Assert.Equal(System.Math.Round(def.Block("Reputation", "BaseReward") * rep), flag.Rewards.RewardReputation, 9);
            Assert.Equal(System.Math.Round(def.Block("Reputation", "BaseFailure") * rep), flag.Rewards.FailureReputation, 9);
            Assert.Equal(23000.0, def.Block("Funds", "BaseAdvance"), 9); // the install's number, no longer the pay
            return;
        }
        Assert.Fail("no seed in twelve offered a flag");
    }

    [InstallFact]
    public void Part_test_subjects_in_the_install_can_be_planned_and_the_count_is_pinned()
    {
        var root = KspCorpus.InstallRootRequired;
        var parts = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Item1.Parts;
        var subjects = parts.Select(TestSubjectData.ReadPart).Where(m => m is not null).Select(m => m!).ToList();
        var home = new ContractBodyInfo("Home", true, false, true, true, 600_000, 70_000, 84_159_286, 1.0);
        var moon = new ContractBodyInfo("Moon", false, false, false, false, 200_000, 0, 2_429_559, 2.0);
        var situations = new[] { ContractSituation.Landed, ContractSituation.Splashed, ContractSituation.PreLaunch, ContractSituation.Flying, ContractSituation.SubOrbital, ContractSituation.Orbiting, ContractSituation.Escaping };
        var plannableAtHome = 0;
        var plannableAnywhere = 0;
        var planned = 0;
        foreach (var m in subjects)
        {
            var atHome = false;
            var anywhere = false;
            foreach (var prestige in new[] { ContractPrestige.Trivial, ContractPrestige.Significant, ContractPrestige.Exceptional })
            {
                foreach (var body in new[] { home, moon })
                {
                    foreach (var situation in situations)
                    {
                        if (ContractGenerator.PlanTest(m, prestige, body, situation) is not null)
                        {
                            planned++;
                            anywhere = true;
                            atHome |= body.IsHome;
                        }
                    }
                }
            }
            if (!atHome)
                _out.WriteLine("not plannable at home: " + m.PartName + " mask " + m.SituationMask + " " + string.Join(", ", m.Constraints.Select(c => c.Type + " " + c.Test + " " + c.Value + " " + c.Prestige + " " + c.Body + " " + c.SituationMask)));
            plannableAtHome += atHome ? 1 : 0;
            plannableAnywhere += anywhere ? 1 : 0;
        }
        _out.WriteLine("test subjects " + subjects.Count + ", plannable at home " + plannableAtHome + ", anywhere " + plannableAnywhere + ", (prestige, body, situation) plans " + planned);
        Assert.Equal(66, subjects.Count);
        Assert.Equal(66, plannableAnywhere);
        // The ion engine's only limits are altitude bands of 1000 to 8000 m for the space situations; above the home body's air none of them can be met, so it is tested at the moon only.
        Assert.Equal(65, plannableAtHome);
        Assert.True(planned >= 500);
    }

    [InstallFact]
    public void Test_offers_from_real_parts_render_and_carry_limits_that_fit_their_situation()
    {
        var root = KspCorpus.InstallRootRequired;
        var catalogue = ContractsCatalogue.FromInstall(root);
        var texts = new ContractTexts(Dictionary(root));
        var difficulty = DifficultyPresets.ForMode("Career");
        var parts = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Item1.Parts;
        var testParts = parts.Where(p => TestSubjectData.ReadPart(p) is not null).Select(p => new ContractTestPart(p.Name, p.Name, TestSubjectData.ReadPart(p)!)).ToList();
        var made = 0;
        for (var seed = 1; seed <= 25; seed++)
        {
            var s = NewState();
            var r = new CareerRewards(new FundsAccount(s, () => difficulty), new ReputationAccount(s, () => difficulty), null, () => difficulty);
            var tuning = new ContractTuning(catalogue) { OfferTarget = 40 };
            var engine = new ContractEngine(s, catalogue, r, () => difficulty, seed, tuning: tuning) { HomeBody = "Home" };
            engine.World = () => World(testParts, _ => false);
            s.Contracts!.Milestones.AddRange(new[] { "Space", "Orbit:Home" });
            engine.RefreshOffers(0.0, false);
            foreach (var o in engine.Offered.Where(o => o.TypeName == ContractTypes.Test))
            {
                var p = o.Parameters.Single();
                made++;
                Assert.Equal("Home", p.Body);
                Assert.NotNull(p.TestSituation);
                var title = texts.Render(o.TitleKey, o.TitleArgs);
                Assert.StartsWith("Test " + p.PartName + " ", title);
                // Re-planning the same subject gives the same limits, so the stored ones are the data's.
                var module = testParts.Single(t => t.PartName == p.PartName).Module;
                var again = ContractGenerator.PlanTest(module, o.Prestige, FixtureHome, p.TestSituation!.Value)!;
                Assert.Equal(again.Count, p.Constraints.Count);
            }
        }
        _out.WriteLine(made + " test offers from real parts");
        Assert.True(made > 0);
    }

    private static readonly ContractBodyInfo FixtureHome = new("Home", true, false, true, true, 600_000, 70_000, 84_159_286, 1.0);
}
