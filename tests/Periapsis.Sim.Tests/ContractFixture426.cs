// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// A small contract world for the plan 426 tests: a catalogue in the install's own format with round numbers for the survey, station, base and tour types, a home planet with air and a space centre,
/// a moon without, a sun. Water is everything at the home planet east of -74.5 degrees longitude, so waypoint placement has to retry.
/// </summary>
internal sealed class ContractFixture426
{
    public const double HomeRadius = 600_000.0;

    public const double SiteLatitude = -0.097;

    public const double SiteLongitude = -74.557;

    private const string Tiers = "\n" + """
                Trivial
                {
                    Weight = 5
                    FundsMultiplier = 1.5
                    ScienceMultiplier = 1.25
                    ReputationMultiplier = 1
                    Amount = 2000
                }
                Significant
                {
                    Weight = 5
                    FundsMultiplier = 1.5
                    ScienceMultiplier = 1.25
                    ReputationMultiplier = 1
                    Amount = 4000
                }
                Exceptional
                {
                    Weight = 5
                    FundsMultiplier = 1.5
                    ScienceMultiplier = 1.25
                    ReputationMultiplier = 1
                    Amount = 6000
                }
        """ + "\n";

    public const string CatalogueText = """
        Contracts
        {
            AverageAvailableContracts = 3
            Survey
            {
                MinimumTriggerRange = 500
                MaximumTriggerRange = 15000
                MinimumThreshold = 1400
                MaximumThreshold = 30000
                ThresholdDeviancy = 10
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    DefaultAdvance = 3000
                    DefaultReward = 5300
                    DefaultFailure = 0
                    WaypointDefaultReward = 800
                }
                Science
                {
                    DefaultReward = 0
                    WaypointDefaultReward = 3
                }
                Reputation
                {
                    DefaultReward = 9
                    DefaultFailure = 9
                    WaypointDefaultReward = 3
                }
                SURVEY_DEFINITION
                {
                    DataName = observational
                    AnomalyName = inconsistencies
                    ResultName = reports
                    FundsReward = 5300
                    FundsFailure = 0
                    ScienceReward = 0
                    ReputationReward = 9
                    ReputationFailure = 9
                    PARAM
                    {
                        Experiment = evaReport
                        Description = Take an EVA report
                        AllowGround = True
                        AllowLow = False
                        AllowHigh = False
                        AllowWater = False
                        AllowVacuum = True
                        EVARequired = True
                    }
                    PARAM
                    {
                        Experiment = crewReport
                        Description = Take a crew report
                        AllowGround = False
                        AllowLow = True
                        AllowHigh = True
                        AllowWater = False
                        AllowVacuum = True
                        CrewRequired = True
                    }
                }
                SURVEY_DEFINITION
                {
                    DataName = temperature
                    AnomalyName = fluctuations
                    ResultName = measurements
                    FundsReward = 5300
                    FundsFailure = 0
                    ScienceReward = 0
                    ReputationReward = 9
                    ReputationFailure = 9
                    PARAM
                    {
                        Experiment = temperatureScan
                        Description = Measure the temperature
                        Tech = thermo
                        AllowGround = True
                        AllowLow = True
                        AllowHigh = True
                        AllowWater = False
                        AllowVacuum = True
                    }
                }
                SURVEY_DEFINITION
                {
                    DataName = atmospheric
                    AnomalyName = abnormalities
                    ResultName = readings
                    FundsReward = 5300
                    FundsFailure = 0
                    ScienceReward = 0
                    ReputationReward = 9
                    ReputationFailure = 9
                    PARAM
                    {
                        Experiment = barometerScan
                        Description = Take pressure readings
                        AllowGround = True
                        AllowLow = True
                        AllowHigh = True
                        AllowWater = False
                        AllowVacuum = False
                    }
                }
            }
            Station
            {
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 3200
                    BaseReward = 8300
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 18
                    BaseFailure = 9
                }
                PART_REQUEST
                {
                    PartDescription = a viewing cupola
                    VesselDescription = station
                    Part = cupola
        """ + Tiers + """

                }
                RESOURCE_REQUEST
                {
                    Name = LiquidFuel
                    Title = liquid fuel
                    Part = tank
        """ + Tiers + """

                }
                CREW_REQUEST
                {
                    Trait = Pilot
                    Crew = 1
                    Module = ModuleCommand
        """ + Tiers + """

                }
            }
            Base
            {
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 3600
                    BaseReward = 9100
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 21
                    BaseFailure = 14
                }
                PART_REQUEST
                {
                    PartDescription = a viewing cupola
                    VesselDescription = outpost
                    Part = cupola
        """ + Tiers + """

                }
            }
            Tour
            {
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    DefaultFare = 1300
                }
                Science
                {
                    BaseReward = 0
                }
                Reputation
                {
                    BaseReward = 20
                    BaseFailure = 10
                }
            }
            CometDetection
            {
                MaximumAvailable = 1
                MaximumActive = 1
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 18000
                    BaseReward = 26000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 6
                }
                Reputation
                {
                    BaseReward = 10
                    BaseFailure = 5
                }
                Significant
                {
                    FundsMultiplier = 2f
                    ScienceMultiplier = 1.5f
                    ReputationMultiplier = 1.5f
                }
                Exceptional
                {
                    FundsMultiplier = 3f
                    ScienceMultiplier = 2f
                    ReputationMultiplier = 2f
                }
            }
            CometSample
            {
                MaximumAvailable = 1
                MaximumActive = 1
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 75000
                    BaseReward = 100000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 25
                }
                Reputation
                {
                    BaseReward = 25
                    BaseFailure = 10
                }
                Exceptional
                {
                    FundsMultiplier = 2
                    ScienceMultiplier = 1.5
                    ReputationMultiplier = 1.5
                }
            }
            ARM
            {
                MaximumExistent = 9999
                HomeLandingChance = 50
                AllowHomeLandings = True
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1000
                    BaseReward = 3000
                    BaseFailure = 0
                }
                Science
                {
                    BaseReward = 16
                }
                Reputation
                {
                    BaseReward = 26
                    BaseFailure = 13
                }
            }
            Sentinel
            {
                MaximumActive = 1
                MaximumAvailable = 3
                ScanTypeBaseMultiplier = 0.25
                ScanTypeClassMultiplier = 0.3
                ScanTypeInclinationMultiplier = 0.35
                ScanTypeEccentricityMultiplier = 0.35
                Expiration
                {
                    MinimumExpireDays = 1
                    MaximumExpireDays = 2
                    DeadlineDays = 10
                }
                Funds
                {
                    BaseAdvance = 1000
                    BaseReward = 3000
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
                Trivial
                {
                    MinAsteroids = 5
                    MaxAsteroids = 11
                }
                Significant
                {
                    MinAsteroids = 10
                    MaxAsteroids = 16
                }
                Exceptional
                {
                    MinAsteroids = 15
                    MaxAsteroids = 21
                }
            }
        }
        """;

    public CareerState State { get; }

    public ContractsCatalogue Catalogue { get; }

    public GameDifficulty Difficulty { get; }

    public ReputationAccount Reputation { get; }

    public CareerRewards Rewards { get; }

    public ContractEngine Engine { get; }

    public ContractTuning Tuning { get; }

    public int Seed { get; }

    public double Ut { get; set; } = 1000.0;

    public double SciencePoints { get; private set; }

    public Host TestHost { get; } = new();

    public HashSet<string> Unlocked { get; } = new(StringComparer.Ordinal) { "thermo", "cupola", "tank" };

    public bool CanName { get; set; } = true;

    public List<ContractNotice> Notices { get; } = new();

    public ContractFixture426(int seed = 7, Action<ContractTuning>? tune = null)
    {
        Seed = seed;
        Difficulty = DifficultyPresets.ForMode("Career");
        State = new CareerState { Funds = 100_000 };
        Catalogue = ContractsCatalogue.FromText(CatalogueText, ContractFixture.AgentsText);
        var funds = new FundsAccount(State, () => Difficulty);
        Reputation = new ReputationAccount(State, () => Difficulty, clock: () => Ut);
        Rewards = new CareerRewards(funds, Reputation, points => SciencePoints += points, () => Difficulty);
        Tuning = new ContractTuning(Catalogue) { OfferTarget = 3, MinimumOffers = 2, DaySeconds = 100.0 };
        tune?.Invoke(Tuning);
        Engine = new ContractEngine(State, Catalogue, Rewards, () => Difficulty, seed, tuning: Tuning)
        {
            HomeBody = "Home",
            Host = TestHost,
            World = BuildWorld,
        };
        Engine.Notice += Notices.Add;
    }

    public static readonly ContractBodyInfo Home = new("Home", true, false, true, true, HomeRadius, 70_000, 84_000_000, 1.0, (SiteLatitude, SiteLongitude));
    public static readonly ContractBodyInfo Moon = new("Moon", false, false, false, false, 200_000, 0, 2_400_000, 2.0);
    public static readonly ContractBodyInfo Sun = new("Sun", false, true, false, false, 260_000_000, 0, 1e12, 3.0);

    public ContractWorldInfo BuildWorld() => new(
        new[] { Home, Moon, Sun },
        Array.Empty<ContractTestPart>(),
        name => Unlocked.Contains(name),
        name => name,
        CanName ? seed => "Tourist" + seed.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
        IsLand: (body, lat, lon) => body != "Home" || lon <= -74.5,
        PartHasModule: (part, module) => false,
        UnlockedPartHasModule: module => module == "ModuleCommand",
        HasUnlockedCapability: Capabilities is { } have ? c => have.Contains(c) : null);

    /// <summary>Plan 636: the capabilities the player has a part for; null leaves it unasked (builds are then not gated).</summary>
    public HashSet<string>? Capabilities { get; set; }

    public ContractFixture426 WithProgress(params string[] milestones)
    {
        foreach (var m in milestones)
            State.Contracts!.Milestones.Add(m);
        return this;
    }

    /// <summary>The first contract of <paramref name="type"/> the generator makes (over many salts) that satisfies <paramref name="wanted"/>, put into the book as an offer; null when none does.</summary>
    public Contract? Offer(string type, Func<Contract, bool>? wanted = null)
    {
        var book = State.Contracts!;
        for (var salt = 0; salt < 400; salt++)
        {
            var made = Engine.Generator.TryMake(book, BuildWorld(), type, new ContractRandom(Seed, 1, salt), Ut, 0.5);
            if (made is null || (wanted is not null && !wanted(made)))
                continue;
            made.Id = book.NextId++;
            book.Contracts.Add(made);
            return made;
        }
        return null;
    }

    public Contract Accept(Contract contract, IReadOnlyList<VesselObservation>? current = null)
    {
        Assert.Null(Engine.Accept(contract.Id, Ut, current ?? Array.Empty<VesselObservation>()));
        return contract;
    }

    public static VesselObservation Obs(
        string name, string body, ContractSituation situation, double altitude = 0.0, string vesselType = "Ship", int capacity = 0, IReadOnlyList<string>? capabilities = null,
        IReadOnlyList<string>? crew = null, IReadOnlyList<string>? traits = null, IReadOnlyDictionary<string, double>? resources = null, IReadOnlyList<PartRef>? parts = null,
        bool person = false, Vec3? bodyFixed = null, double? pe = null, double? ap = null, double? inclination = null) =>
        new(name, body, situation, altitude, 0.0, 0.0, ap, pe, inclination, person, crew ?? Array.Empty<string>(), parts ?? Array.Empty<PartRef>(), Array.Empty<PartRef>(),
            vesselType, capacity, traits, resources, capabilities, bodyFixed);

    /// <summary>The body-fixed position of a point at <paramref name="latitude"/>, <paramref name="longitude"/> degrees and <paramref name="altitude"/> above the home planet's surface.</summary>
    public static Vec3 At(double latitude, double longitude, double altitude = 0.0) =>
        BodyFixedFrame.ToCartesian(latitude * System.Math.PI / 180.0, longitude * System.Math.PI / 180.0, HomeRadius + altitude);

    public sealed class Host : IContractHost
    {
        public List<string> Added { get; } = new();

        public List<string> Removed { get; } = new();

        public bool Succeeds { get; set; } = true;

        public bool SpawnStranded(string person, string body, double altitudeMetres) => true;

        public void RemoveStranded(string person)
        {
        }

        public bool AddTourists(IReadOnlyList<string> names)
        {
            if (!Succeeds)
                return false;
            Added.AddRange(names);
            return true;
        }

        public void RemoveTourists(IReadOnlyList<string> names) => Removed.AddRange(names);
    }
}
