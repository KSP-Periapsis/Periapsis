// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Data.Localization;
using Periapsis.Data.Tests;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 426 against the reference install: the survey definitions and request rows it states, and the texts of the new contract types written out with the install's own dictionary.</summary>
[Trait("Tier", "Install")]
public class ContractsInstall426Tests
{
    private readonly ITestOutputHelper _out;

    public ContractsInstall426Tests(ITestOutputHelper output) => _out = output;

    private static readonly string[] RealParts =
    {
        "cupola", "Large_Crewed_Lab", "ISRU", "MiniISRU", "fuelTankSmallFlat", "batteryPack", "rcsTankMini", "xenonTank",
        "sensorThermometer", "sensorBarometer", "sensorAccelerometer", "sensorGravimeter", "sensorAtmosphere",
    };

    [InstallFact]
    public void The_install_states_five_survey_definitions_with_eight_experiments_and_twelve_request_rows_a_station_and_an_outpost()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var catalogue = ContractsCatalogue.FromInstall(root);
        var survey = catalogue.Find(ContractTypes.Survey)!;
        var definitions = survey.RequestsOf("SURVEY_DEFINITION").ToList();
        Assert.Equal(5, definitions.Count);
        var experiments = definitions.SelectMany(d => d.Children).ToList();
        Assert.Equal(8, experiments.Count);
        Assert.All(experiments, p =>
        {
            Assert.NotNull(p.First("Experiment"));
            Assert.NotNull(p.First("Description"));
            Assert.True(p.First("AllowGround") is not null && p.First("AllowLow") is not null && p.First("AllowHigh") is not null && p.First("AllowVacuum") is not null);
        });
        Assert.Equal(3, experiments.Count(p => p.First("Tech") is null)); // eva report, crew report, surface sample need no part
        Assert.Equal(500.0, survey.Number("MinimumTriggerRange"));
        Assert.Equal(15000.0, survey.Number("MaximumTriggerRange"));
        foreach (var type in new[] { ContractTypes.Station, ContractTypes.Base })
        {
            var def = catalogue.Find(type)!;
            Assert.Equal(3, def.RequestsOf("PART_REQUEST").Count());
            Assert.Equal(5, def.RequestsOf("RESOURCE_REQUEST").Count());
            Assert.Equal(4, def.RequestsOf("CREW_REQUEST").Count());
        }
        Assert.Equal(13000.0, catalogue.Find(ContractTypes.Tour)!.Block("Funds", "DefaultFare"));
    }

    private static ContractEngine Engine(string root, out ContractWorldInfo world, out CareerState state, int seed)
    {
        var catalogue = ContractsCatalogue.FromInstall(root);
        var difficulty = DifficultyPresets.ForMode("Career");
        state = new CareerState { Funds = 100_000 };
        var funds = new FundsAccount(state, () => difficulty);
        var reputation = new ReputationAccount(state, () => difficulty);
        var rewards = new CareerRewards(funds, reputation, _ => { }, () => difficulty);
        var home = new ContractBodyInfo("Home", true, false, true, true, 600_000, 70_000, 84_000_000, 1.0, (-0.0969, -74.5577));
        var moon = new ContractBodyInfo("Moon", false, false, false, false, 200_000, 0, 2_400_000, 2.0);
        var star = new ContractBodyInfo("Star", false, true, false, false, 260_000_000, 0, 1e12, 3.0);
        world = new ContractWorldInfo(
            new[] { home, moon, star },
            Array.Empty<ContractTestPart>(),
            name => RealParts.Contains(name),
            name => name,
            seed2 => "Person" + seed2.ToString(System.Globalization.CultureInfo.InvariantCulture),
            IsLand: (body, lat, lon) => true,
            PartHasModule: (part, module) => false,
            UnlockedPartHasModule: module => module is "ModuleCommand" or "ModuleResourceHarvester");
        state.Contracts = new ContractBook { Seed = seed };
        foreach (var milestone in new[] { "Launch", "Space", "Orbit:Home", "Flyby:Moon", "Orbit:Moon", "Land:Moon" })
            state.Contracts.Milestones.Add(milestone);
        var w = world;
        return new ContractEngine(state, catalogue, rewards, () => difficulty, seed) { HomeBody = "Home", World = () => w };
    }

    [InstallFact]
    public void The_new_types_make_offers_from_the_real_data_and_every_text_reads_whole()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var texts = new ContractTexts(LocalizationDictionary.Load(File.ReadAllText(Path.Combine(root, "GameData", "Squad", "Localization", "dictionary.cfg"))));
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var seed = 1; seed <= 12; seed++)
        {
            var engine = Engine(root, out var world, out var state, seed);
            for (var salt = 0; salt < 25; salt++)
            {
                foreach (var type in new[] { ContractTypes.Survey, ContractTypes.Station, ContractTypes.Base, ContractTypes.Tour })
                {
                    var made = engine.Generator.TryMake(state.Contracts!, world, type, new ContractRandom(seed, 1, salt), 0.0, 0.5);
                    if (made is null)
                        continue;
                    seen[type] = seen.GetValueOrDefault(type) + 1;
                    var lines = new List<string>
                    {
                        texts.Render(made.TitleKey, made.TitleArgs),
                        texts.Render(made.SynopsisKey, made.SynopsisArgs),
                        texts.Render(made.CompleteKey, made.CompleteArgs),
                    };
                    lines.AddRange(made.Parameters.Select(p => texts.Render(p.TitleKey, p.TitleArgs)));
                    foreach (var line in lines)
                    {
                        Assert.False(string.IsNullOrWhiteSpace(line), type);
                        Assert.DoesNotContain("<<", line);
                        Assert.DoesNotContain("#autoLOC", line);
                        Assert.DoesNotContain("  ", line);
                    }
                    if (salt == 0 && seed <= 3)
                        _out.WriteLine(type + " (" + made.Prestige + ", " + made.Body + "): " + string.Join(" | ", lines));
                }
            }
        }
        Assert.Empty(texts.Missing);
        foreach (var type in new[] { ContractTypes.Survey, ContractTypes.Station, ContractTypes.Base, ContractTypes.Tour })
            Assert.True(seen.GetValueOrDefault(type) > 0, type + " was never made");
    }
}
