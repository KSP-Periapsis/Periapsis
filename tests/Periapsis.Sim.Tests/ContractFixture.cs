// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;

namespace Periapsis.Sim.Tests;

/// <summary>
/// A small contract world for the plan 421 tests: a catalogue written out in the install's own format with round numbers (so rewards are worked by hand), a home planet with air, a moon without,
/// a sun, one test part and one extra satellite part.
/// </summary>
internal sealed class ContractFixture
{
    public const string CatalogueText = """
        Contracts
        {
            AverageAvailableContracts = 3
            Flag
            {
                MaximumExistent = 9999
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 2000
                    BaseReward = 5000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 10
                    BaseFailure = 5
                }
            }
            Science
            {
                MaximumExistent = 9999
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1000
                    BaseReward = 2000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 3
                }
                Reputation
                {
                    BaseReward = 6
                    BaseFailure = 3
                }
            }
            Test
            {
                SubjectsToRepeat = 2
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1800
                    BaseReward = 4500
                    BaseFailure = 1800
                }
                Science
                {
                    BaseReward = 6
                }
                Reputation
                {
                    BaseReward = 12
                    BaseFailure = 9
                }
            }
            Satellite
            {
                MinimumDeviationWindow = 750
                TrivialDeviation = 7
                SignificantDeviation = 5
                ExceptionalDeviation = 3
                TrivialAltitudeDifficulty = 0.2
                SignificantAltitudeDifficulty = 0.4
                ExceptionalAltitudeDifficulty = 0.8
                TrivialInclinationDifficulty = 0.2
                SignificantInclinationDifficulty = 0.4
                ExceptionalInclinationDifficulty = 0.8
                AllowEquatorial = True
                AllowPolar = True
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1600
                    BaseReward = 4100
                    BaseFailure = 0
                    HomeMultiplier = 2
                }
                Science
                {
                    BaseReward = 0
                    HomeMultiplier = 0.5
                }
                Reputation
                {
                    BaseReward = 10
                    BaseFailure = 5
                    HomeMultiplier = 1.25
                }
                PART_REQUEST
                {
                    PartDescription = a thermometer
                    VesselDescription = satellite
                    Part = thermo
                    MinimumScience = 7
                    Trivial
                    {
                        Weight = 5
                        FundsMultiplier = 1.5
                        ScienceMultiplier = 1.25
                        ReputationMultiplier = 1
                    }
                    Significant
                    {
                        Weight = 5
                        FundsMultiplier = 1.5
                        ScienceMultiplier = 1.25
                        ReputationMultiplier = 1
                    }
                    Exceptional
                    {
                        Weight = 5
                        FundsMultiplier = 1.5
                        ScienceMultiplier = 1.25
                        ReputationMultiplier = 1
                    }
                }
            }
            Recovery
            {
                AllowKerbalRescue = True
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 2600
                    BaseReward = 6600
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 15
                    BaseFailure = 15
                }
            }
            Progression
            {
                PassiveBaseRatio = 0.2
                Funds
                {
                    BaseReward = 8000
                }
                Science
                {
                    BaseReward = 8
                }
                Reputation
                {
                    BaseReward = 16
                }
            }
        }
        """;

    public const string AgentsText = """
        AGENT
        {
            name = Plain Agency
            title = Plain Agency
            logoURL = none
        }
        """;

    public static readonly ContractBodyInfo Home = new("Home", true, false, true, true, 600_000, 70_000, 84_000_000, 1.0);
    public static readonly ContractBodyInfo Moon = new("Moon", false, false, false, false, 200_000, 0, 2_400_000, 2.0);
    public static readonly ContractBodyInfo Sun = new("Sun", false, true, false, false, 260_000_000, 0, 1e12, 3.0);

    public CareerState State { get; }

    public ContractsCatalogue Catalogue { get; }

    public GameDifficulty Difficulty { get; }

    public FundsAccount Funds { get; }

    public ReputationAccount Reputation { get; }

    public CareerRewards Rewards { get; }

    public ContractEngine Engine { get; }

    public double SciencePoints { get; private set; }

    public double Ut { get; set; } = 1000.0;

    public List<ContractNotice> Notices { get; } = new();

    public FakeHost Host { get; } = new();

    public bool CanRescue { get; set; } = true;

    public HashSet<string> Unlocked { get; } = new(StringComparer.Ordinal) { "thermo" };

    public ContractFixture(int seed = 7, double funds = 100_000, double reputation = 0, Action<ContractTuning>? tune = null)
    {
        Difficulty = DifficultyPresets.ForMode("Career");
        State = new CareerState { Funds = funds, Reputation = reputation };
        Catalogue = ContractsCatalogue.FromText(CatalogueText, AgentsText);
        Funds = new FundsAccount(State, () => Difficulty);
        Reputation = new ReputationAccount(State, () => Difficulty, clock: () => Ut);
        Rewards = new CareerRewards(Funds, Reputation, points => SciencePoints += points, () => Difficulty);
        var tuning = new ContractTuning(Catalogue) { OfferTarget = 3, MinimumOffers = 2, DaySeconds = 100.0 };
        tune?.Invoke(tuning);
        Engine = new ContractEngine(State, Catalogue, Rewards, () => Difficulty, seed, tuning: tuning)
        {
            HomeBody = "Home",
            Host = Host,
            World = BuildWorld,
        };
        Engine.Notice += Notices.Add;
    }

    public static TestSubjectModule Engine1Module(params TestConstraint[] constraints) => new("engineX", true, false, TestSituationBits.All, constraints);

    public static TestConstraint Limit(string type, string test, double value, string? prestige = null) =>
        new(type, test, value.ToString(System.Globalization.CultureInfo.InvariantCulture), value, prestige, null, null);

    public ContractWorldInfo BuildWorld() => new(
        new[] { Home, Moon, Sun },
        new[] { new ContractTestPart("engineX", "Engine X", Engine1Module(Limit("ALTITUDE", "GT", 1000), Limit("ALTITUDE", "LT", 5000, "Trivial"))) },
        name => Unlocked.Contains(name),
        name => name,
        CanRescue ? seed => "Person" + seed.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        HasUnlockedProbeCore: ProbeCore is { } probe ? () => probe : null,
        HasUnlockedCapability: Capabilities is { } have ? c => have.Contains(c) : null);

    /// <summary>Plan 636: the capabilities the player has a part for; null leaves it unasked (builds are then not gated).</summary>
    public HashSet<string>? Capabilities { get; set; }

    /// <summary>Plan 636: whether the player has a probe core unlocked; null leaves it unasked (a satellite is then not gated).</summary>
    public bool? ProbeCore { get; set; }

    /// <summary>The player has done these things (each is a milestone: <c>Space</c>, <c>Orbit:Home</c>, <c>Flyby:Moon</c>, ...), without paying for them.</summary>
    public ContractFixture WithProgress(params string[] milestones)
    {
        foreach (var m in milestones)
            State.Contracts!.Milestones.Add(m);
        return this;
    }

    public static VesselObservation Obs(
        string name, string body, ContractSituation situation, double altitude = 0.0, double speed = 0.0, double? ap = null, double? pe = null, double? inclination = null,
        IReadOnlyList<PartRef>? parts = null, IReadOnlyList<PartRef>? activated = null, double density = 0.0) =>
        new(name, body, situation, altitude, speed, density, ap, pe, inclination, false, Array.Empty<string>(), parts ?? Array.Empty<PartRef>(), activated ?? Array.Empty<PartRef>());

    public Contract Offer(string type) =>
        Engine.Offered.First(c => c.TypeName == type);

    public sealed class FakeHost : IContractHost
    {
        public List<(string Person, string Body, double Altitude)> Spawned { get; } = new();

        public List<string> Removed { get; } = new();

        public bool Succeeds { get; set; } = true;

        public bool SpawnStranded(string person, string body, double altitudeMetres)
        {
            if (!Succeeds)
                return false;
            Spawned.Add((person, body, altitudeMetres));
            return true;
        }

        public void RemoveStranded(string person) => Removed.Add(person);

        // plan 1405: the people of a configured contract
        public List<ContractPerson> People { get; } = new();

        public List<string> PeopleRemoved { get; } = new();

        public List<(string Name, string Type, string? Trait)> PeopleChanged { get; } = new();

        public List<(string Name, double Points)> Awards { get; } = new();

        public bool AddPeople(IReadOnlyList<ContractPerson> people)
        {
            People.AddRange(people);
            return Succeeds;
        }

        public void RemovePeople(IReadOnlyList<string> names) => PeopleRemoved.AddRange(names);

        public void ChangePerson(string name, string type, string? trait) => PeopleChanged.Add((name, type, trait));

        public void AwardExperience(string name, double points) => Awards.Add((name, points));

        // plan 1441: SpawnVessel
        public List<ContractVesselSpec> SpawnedVessels { get; } = new();

        public List<string> VesselsRemoved { get; } = new();

        /// <summary>The name of a vessel this host cannot place (null: all can).</summary>
        public string? FailSpawnOf { get; set; }

        public string? SpawnContractVessel(ContractVesselSpec spec)
        {
            if (!Succeeds || spec.Name == FailSpawnOf)
                return null;
            SpawnedVessels.Add(spec);
            return "spawned-" + SpawnedVessels.Count;
        }

        public void RemoveContractVessel(string vesselKey) => VesselsRemoved.Add(vesselKey);

        public List<(string Key, bool Owned)> Ownership { get; } = new();

        public void SetVesselOwned(string vesselKey, bool owned) => Ownership.Add((vesselKey, owned));
    }
}
