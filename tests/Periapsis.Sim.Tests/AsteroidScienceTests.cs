// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Contracts;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Career;
using Periapsis.Sim.Config;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 790 (docs/41 section 10): the asteroid sample taken on foot, the survey telescope's finds and their notification, and the install's two asteroid contract types (ARM, Sentinel). The install's numbers
/// (chances, tiers, multipliers) are put into the fixture's catalogue as Contracts.cfg states them; the rest is worked by hand.
/// </summary>
public class AsteroidScienceTests
{
    private const string Grab = "ModuleGrappleNode";
    private const string Telescope = "SentinelModule";

    private static ContractWorldInfo World(bool grab, bool telescope) =>
        new ContractFixture426().BuildWorld() with { UnlockedPartHasModule = m => (grab && m == Grab) || (telescope && m == Telescope) };

    private static ContractBook Book(params string[] milestones)
    {
        var book = new ContractBook();
        book.Milestones.AddRange(milestones);
        return book;
    }

    private static ContractGenerator Generator() => new(new ContractTuning(new ContractFixture426().Catalogue) { DaySeconds = 100.0 });

    private static List<Contract> Draw(ContractGenerator generator, ContractBook book, ContractWorldInfo world, string type, int count)
    {
        var made = new List<Contract>();
        for (var salt = 0; salt < count; salt++)
        {
            if (generator.TryMake(book, world, type, new ContractRandom(7, 1, salt), 0.0, 0.5) is { } c)
                made.Add(c);
        }
        return made;
    }

    private static double Pay(Contract c) => c.Rewards.AdvanceFunds + c.Rewards.RewardFunds;

    // ---- ARM --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_asteroid_recovery_is_offered_only_when_a_grabbing_unit_is_unlocked()
    {
        var generator = Generator();
        var book = Book("Launch", "Space", "Orbit:Home");
        Assert.Empty(Draw(generator, book, World(grab: false, telescope: true), ContractTypes.Arm, 60));
        Assert.NotEmpty(Draw(generator, book, World(grab: true, telescope: false), ContractTypes.Arm, 60));
    }

    [Fact]
    public void A_recovery_asks_a_class_for_its_stars_lands_only_at_home_and_orbits_a_body_reached_and_pays_by_class_and_place()
    {
        var generator = Generator();
        var tuning = new ContractTuning(new ContractFixture426().Catalogue);
        var book = Book("Launch", "Space", "Orbit:Home", "Orbit:Moon");
        var made = Draw(generator, book, World(grab: true, telescope: false), ContractTypes.Arm, 300);
        Assert.NotEmpty(made);
        var landings = 0;
        var moonOrbits = 0;
        foreach (var c in made)
        {
            var p = c.Parameters.Single();
            Assert.Equal(ParameterKind.DeliverAsteroid, p.Kind);
            var (min, max) = tuning.ArmClasses[c.Prestige];
            Assert.InRange(p.RockClass!.Value, min, max);
            var landing = p.Goal == SituationGoal.Landed;
            if (landing)
            {
                landings++;
                Assert.Equal("Home", p.Body);
                Assert.Equal(ContractTextKeys.ArmLandTitle, c.TitleKey);
            }
            else
            {
                if (p.Body == "Moon")
                    moonOrbits++;
                Assert.Contains(p.Body, new[] { "Home", "Moon" });
                Assert.Equal(ContractTextKeys.ArmOrbitTitle, c.TitleKey);
            }
            var body = p.Body == "Moon" ? ContractFixture426.Moon : ContractFixture426.Home;
            Assert.Equal(generator.Pricing.ArmPay(body, p.RockClass.Value, landing), Pay(c), 0);
            Assert.Equal(new List<string> { SpaceObjectRules.Letter(p.RockClass.Value).ToString() }, p.TitleArgs);
        }
        // The install's HomeLandingChance (here 50 %) draws both.
        Assert.InRange(landings, 100, 200);
        Assert.True(moonOrbits > 0);
        // Pay: 80,000 x (1 + 0.25 per class) at home, a class C orbit.
        Assert.Equal(80_000.0 * 1.5, generator.Pricing.ArmPay(ContractFixture426.Home, 2, false), 6);
        Assert.True(generator.Pricing.ArmPay(ContractFixture426.Home, 4, false) > generator.Pricing.ArmPay(ContractFixture426.Home, 1, false));
    }

    [Fact]
    public void Before_any_orbit_a_recovery_is_a_landing_at_home()
    {
        var made = Draw(Generator(), Book("Launch"), World(grab: true, telescope: false), ContractTypes.Arm, 40);
        Assert.NotEmpty(made);
        Assert.All(made, c => Assert.Equal(SituationGoal.Landed, c.Parameters[0].Goal));
    }

    [Fact]
    public void A_recovery_is_met_by_a_new_rock_of_its_class_at_its_place_and_not_by_one_held_when_it_was_accepted()
    {
        var f = new ContractFixture426().WithProgress("Launch", "Space", "Orbit:Home");
        var world = World(grab: true, telescope: false);
        f.Engine.World = () => world;
        var book = f.State.Contracts!;
        var offer = Draw(f.Engine.Generator, book, world, ContractTypes.Arm, 100).First(c => c.Parameters[0].Goal == SituationGoal.Orbit && c.Parameters[0].Body == "Home");
        offer.Id = book.NextId++;
        book.Contracts.Add(offer);
        var wanted = offer.Parameters[0].RockClass!.Value;
        var other = (wanted + 1) % SpaceObjectRules.SizeClassCount;

        VesselObservation Hold(string name, int rockClass, ContractSituation situation = ContractSituation.Orbiting) =>
            ContractFixture426.Obs(name, "Home", situation, 100_000, capabilities: new[] { ContractCapabilities.Asteroid }) with { HeldRockClasses = new[] { rockClass } };

        // "Old" already held a rock of the class when the contract was accepted.
        var old = Hold("Old", wanted);
        f.Accept(offer, new[] { old });
        Assert.Contains("Old", offer.Parameters[0].Excluded);
        f.Engine.Observe(10.0, new[] { old, Hold("Wrong class", other), Hold("Landed", wanted, ContractSituation.Landed) });
        Assert.Equal(ContractState.Active, offer.State);
        f.Engine.Observe(20.0, new[] { old, Hold("New", wanted) });
        Assert.Equal(ContractState.Completed, offer.State);
        Assert.Equal("New", offer.Parameters[0].MetBy);
    }

    // ---- Sentinel ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_mapping_contract_needs_a_survey_telescope_unlocked_asks_the_installs_number_for_its_stars_and_pays_the_installs_multiplier()
    {
        var generator = Generator();
        var book = Book("Launch", "Space", "Orbit:Home");
        Assert.Empty(Draw(generator, book, World(grab: true, telescope: false), ContractTypes.Sentinel, 60));
        var made = Draw(generator, book, World(grab: false, telescope: true), ContractTypes.Sentinel, 300);
        Assert.NotEmpty(made);
        var ranges = new Dictionary<ContractPrestige, (int Min, int Max)>
        {
            [ContractPrestige.Trivial] = (5, 11), [ContractPrestige.Significant] = (10, 16), [ContractPrestige.Exceptional] = (15, 21),
        };
        var classed = 0;
        foreach (var c in made)
        {
            var p = c.Parameters.Single();
            Assert.Equal(ParameterKind.MapAsteroids, p.Kind);
            Assert.Equal("Home", p.Body);
            Assert.InRange(p.Count!.Value, ranges[c.Prestige].Min, ranges[c.Prestige].Max);
            var multiplier = p.RockClass is not null ? 0.3 : p.MinInclination is not null || p.MinEccentricity is not null ? 0.35 : 0.25;
            if (p.RockClass is not null)
            {
                classed++;
                Assert.InRange(p.RockClass.Value, 0, 4);
                Assert.Equal(ContractTextKeys.ScanClassTitle, c.TitleKey);
            }
            else if (p.MinInclination is not null)
                Assert.Equal(ContractTextKeys.ScanInclinationTitle, c.TitleKey);
            else if (p.MinEccentricity is not null)
                Assert.Equal(ContractTextKeys.ScanEccentricityTitle, c.TitleKey);
            else
            {
                Assert.Equal(ContractTextKeys.ScanTitle, c.TitleKey);
            }
            Assert.Equal(generator.Pricing.SentinelPay(p.Count.Value, multiplier), Pay(c), 0);
        }
        // The class variant is the tuning's 40 %.
        Assert.InRange(classed, 60, 180);
        Assert.Equal(12_000.0 * 10 * 0.25, generator.Pricing.SentinelPay(10, 0.25), 6);
    }

    [Fact]
    public void Found_objects_count_for_a_mapping_contract_of_their_class_and_it_completes_at_its_number()
    {
        var f = new ContractFixture426().WithProgress("Launch", "Space", "Orbit:Home");
        var world = World(grab: false, telescope: true);
        f.Engine.World = () => world;
        var book = f.State.Contracts!;
        var any = Draw(f.Engine.Generator, book, world, ContractTypes.Sentinel, 100).First(c => c.Parameters[0].RockClass is null && c.Parameters[0].MinInclination is null && c.Parameters[0].MinEccentricity is null);
        any.Id = book.NextId++;
        book.Contracts.Add(any);
        f.Accept(any);
        var goal = any.Parameters[0].Count!.Value;

        f.Engine.OnAsteroidsMapped(new[] { 0, 3, 8 }, 10.0);
        Assert.Equal(3, any.Parameters[0].Mapped);
        Assert.Equal(ContractState.Active, any.State);
        f.Engine.OnAsteroidsMapped(Enumerable.Repeat(2, goal).ToList(), 20.0);
        Assert.Equal(ContractState.Completed, any.State);

        // A class contract counts only its class.
        var f2 = new ContractFixture426().WithProgress("Launch", "Space", "Orbit:Home");
        f2.Engine.World = () => world;
        var book2 = f2.State.Contracts!;
        var classed = Draw(f2.Engine.Generator, book2, world, ContractTypes.Sentinel, 200).First(c => c.Parameters[0].RockClass is not null);
        classed.Id = book2.NextId++;
        book2.Contracts.Add(classed);
        f2.Accept(classed);
        var want = classed.Parameters[0].RockClass!.Value;
        f2.Engine.OnAsteroidsMapped(new[] { (want + 1) % 9, (want + 2) % 9, want }, 10.0);
        Assert.Equal(1, classed.Parameters[0].Mapped);
    }

    // ---- the survey telescope's ceiling and its notification --------------------------------------------------------------------------

    [Fact]
    public void Each_survey_telescope_raises_the_untracked_ceiling_by_the_installs_ten()
    {
        const double due = 100.0;
        Assert.Equal(0, SpaceObjectScenario.SpawnsDue(due, SpaceObjectRules.HomeMaxUntracked, 0.0));
        Assert.Equal(1, SpaceObjectScenario.SpawnsDue(due, SpaceObjectRules.HomeMaxUntracked, 0.0, surveyTelescopes: 1));
        Assert.Equal(0, SpaceObjectScenario.SpawnsDue(due, SpaceObjectRules.HomeMaxUntracked + SpaceObjectRules.PerSurveyTelescopeUntracked, 0.0, surveyTelescopes: 1));
        Assert.Equal(1, SpaceObjectScenario.SpawnsDue(due, SpaceObjectRules.HomeMaxUntracked + SpaceObjectRules.PerSurveyTelescopeUntracked, 0.0, surveyTelescopes: 2));
    }

    private const string SentinelPart = """
        PART
        {
            name = demo_sentinel
            title = Demo Survey Telescope
            category = Science
            mass = 0.1
            MODULE
            {
                name = SentinelModule
            }
        }
        """;

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + "\n" + SentinelPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "test-craft.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var s = DemoFreePlaySession.Create(bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: TestCraftHelper.TestBodiesText, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities);
        var state = CareerState.ForNewGame("Career", DifficultyPresets.ForMode("Career"));
        state.FacilityLevels![FacilityBuildings.TrackingStation] = 1;
        s.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.None, null, null, FacilityLimitsTable.Default);
        return s;
    }

    private static int FoundMessages(DemoFreePlaySession s) => s.Messages.NewestFirst().Count(m => m.Title.Contains("unknown object", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void A_telescope_that_reaches_space_announces_the_unknown_objects_it_finds_once()
    {
        var s = Session();
        var elements = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        s.RunSpaceObjectPass(); // a level 1 station sees nothing: nothing is known, nothing is announced
        s.AddSpaceObject(AsteroidGenerator.GenerateAt(786, 1, s.UniversalTime, elements, 3));
        s.AddSpaceObject(AsteroidGenerator.GenerateAt(786, 2, s.UniversalTime, elements, 4));
        s.RunSpaceObjectPass();
        Assert.Equal(0, s.ActiveSurveyTelescopeCount());
        Assert.Equal(0, FoundMessages(s));

        s.World.AddVessel(new RailsVessel(s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId, elements, s.UniversalTime, name: "Telescope"), null, new[] { "demo_sentinel" });
        Assert.Equal(1, s.ActiveSurveyTelescopeCount());
        s.RunSpaceObjectPass();
        Assert.Equal(1, FoundMessages(s)); // one message for the two objects
        s.RunSpaceObjectPass();
        Assert.Equal(1, FoundMessages(s)); // not again
        s.AddSpaceObject(AsteroidGenerator.GenerateAt(786, 3, s.UniversalTime, elements, 2));
        s.RunSpaceObjectPass();
        Assert.Equal(2, FoundMessages(s)); // a new one is announced as it appears
    }

    [Fact]
    public void Objects_already_detectable_at_the_first_look_are_known_without_a_message()
    {
        var s = Session();
        var elements = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        s.World.AddVessel(new RailsVessel(s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId, elements, s.UniversalTime, name: "Telescope"), null, new[] { "demo_sentinel" });
        s.AddSpaceObject(AsteroidGenerator.GenerateAt(786, 1, s.UniversalTime, elements, 3));
        s.RunSpaceObjectPass();
        Assert.Equal(0, FoundMessages(s));
    }

    // ---- the sample on foot (install) -------------------------------------------------------------------------------------------------

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Install_a_person_at_a_rock_takes_the_installs_sample_once_into_their_own_pack()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        Assert.NotNull(root);
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "SPH", "Crater Crawler.craft"),
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), SpawnOnPad = true, RequestRunway = true,
        });
        var s = result.Session;
        var moon = s.DebugBodies().First(b => b.Name == "Mun");
        Assert.True(s.DebugLandOnSurface(moon.Id, 5, 5, out var landMessage), landMessage);
        Run(s, 3);
        var crew = s.PrimaryCrew.Values.SelectMany(n => n).First();
        s.EvaStartsOnLadder = false;
        Assert.Null(s.GoEva(crew));
        s.TryPrimaryPhys(out var standing, out var body);
        var bodyFixed = BodyFixedFrame.FromInertial(standing.Position, body.RotationAngleAt(standing.UniversalTime));
        var up = bodyFixed.Normalized;
        s.SetEvaGroundProbeOverride(new PlaneGroundProbe(bodyFixed - up * EvaMotion.RadiusMetres, up));
        Run(s, 3);
        Assert.Equal(VesselKind.Eva, s.PrimaryKind);

        Assert.Equal("walk up to an asteroid first", s.AsteroidSampleRefusal());
        s.TryPrimaryPhys(out var phys, out body);
        var probe = AsteroidGenerator.GenerateAt(786, 5, phys.UniversalTime, TwoBody.ElementsFromState(body.Mu, new StateVector(phys.Position * 2.0, phys.Velocity), phys.UniversalTime, body.Id), 2);
        var centre = phys.Position + phys.Position.Normalized * (probe.RadiusMetres + EvaMotion.RadiusMetres + 1.0);
        var rock = AsteroidGenerator.GenerateAt(786, 5, phys.UniversalTime, TwoBody.ElementsFromState(body.Mu, new StateVector(centre, phys.Velocity), phys.UniversalTime, body.Id), 2);
        s.AddSpaceObject(rock);
        Assert.Equal(new AsteroidSampleSource(rock.Name, 2, false), s.AsteroidSampleSourceNear());
        Assert.Null(s.AsteroidSampleRefusal());

        Assert.Null(s.TakeAsteroidSample());
        var data = s.ScienceDataOf(DemoFreePlaySession.PrimaryVesselIndex).Single(d => d.Data.ExperimentId == DemoFreePlaySession.AsteroidSampleExperimentId).Data;
        Assert.StartsWith("asteroidSample@Mun", data.SubjectId);
        Assert.Equal(60.0, data.Amount, 9); // baseValue 60, dataScale 1 [C]
        Assert.Contains("already have", s.AsteroidSampleRefusal());
    }
}
