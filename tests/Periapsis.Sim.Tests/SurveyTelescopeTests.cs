// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Career;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.Vessel;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>A session with a star, a home planet and an outer planet, and a survey telescope part (plan 1465); shared by the telescope tests.</summary>
public static class SurveyTelescopeFixture
{
    public const double HomeSma = 1.35e10;
    public const double OuterSma = 2.0e10;

    public const string BodiesText = """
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
        BODY
        {
            id = 30
            name = Outer
            mu = 3.5316e12
            radius = 600000
            soi = 8.4e7
            parent = 10
            sma = 2.0e10
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 0.0
            epoch = 0
        }
        """;

    /// <summary>A telescope with a generator and an antenna aboard.</summary>
    public const string FullPart = "demo_sentinel";

    /// <summary>A telescope alone.</summary>
    public const string BarePart = "demo_sentinel_bare";

    public const string Parts = """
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
            MODULE
            {
                name = ModuleGenerator
            }
            MODULE
            {
                name = ModuleDataTransmitter
            }
        }
        PART
        {
            name = demo_sentinel_bare
            title = Demo Bare Telescope
            category = Science
            mass = 0.1
            MODULE
            {
                name = SentinelModule
            }
        }
        """;

    public static DemoFreePlaySession Session(int stationLevel = 1)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + "\n" + Parts);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "test-craft.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var s = DemoFreePlaySession.Create(bodyId: 20, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodiesText, externalCraftPath: craftPath,
            externalPartCatalogue: catalogue, externalResourceDensities: densities);
        var state = CareerState.ForNewGame("Career", DifficultyPresets.ForMode("Career"));
        state.FacilityLevels![FacilityBuildings.TrackingStation] = stationLevel;
        s.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.None, null, null, FacilityLimitsTable.Default);
        return s;
    }

    /// <summary>Adds a vessel with a telescope part about the star on a circular orbit of the given size; returns its index.</summary>
    public static int AddTelescope(DemoFreePlaySession s, double sma, string part = FullPart, int bodyId = 10, string name = "Telescope")
    {
        var orbit = Periapsis.Sim.Orbit.OrbitalElements.FromSaveDegrees(sma, 0.0, 0.0, 0.0, 0.0, 0.0, s.UniversalTime, bodyId);
        s.World.AddVessel(new RailsVessel(bodyId, orbit, s.UniversalTime, name: name), null, new[] { part });
        return s.World.Vessels.Count - 1;
    }
}

/// <summary>
/// Plan 1465 (docs/41 section 10.1): the survey telescope's own switch, the checks the install's texts name (power, antenna, a solar orbit), the planet it maps, and the spawn group around that planet.
/// </summary>
public class SurveyTelescopeTests
{
    [Fact]
    public void Status_goes_through_the_checks_in_the_order_of_the_installs_texts()
    {
        Assert.Equal(SurveyTelescopeStatus.Off, SurveyTelescopeRules.Status(false, false, false, false, false));
        Assert.Equal(SurveyTelescopeStatus.NoPower, SurveyTelescopeRules.Status(true, false, false, false, false));
        Assert.Equal(SurveyTelescopeStatus.NoAntenna, SurveyTelescopeRules.Status(true, true, false, false, false));
        Assert.Equal(SurveyTelescopeStatus.NotSolar, SurveyTelescopeRules.Status(true, true, true, false, false));
        Assert.Equal(SurveyTelescopeStatus.Misaligned, SurveyTelescopeRules.Status(true, true, true, true, false));
        Assert.Equal(SurveyTelescopeStatus.Mapping, SurveyTelescopeRules.Status(true, true, true, true, true));
    }

    [Fact]
    public void The_mapped_planet_is_the_nearest_of_those_the_orbit_passes_near()
    {
        var planets = new[] { 1.0e10, 1.2e10 };
        Assert.Equal(0, SurveyTelescopeRules.MappedBody(1.0e10, 0.0, planets));
        Assert.Equal(1, SurveyTelescopeRules.MappedBody(1.2e10, 0.0, planets));
        Assert.Equal(1, SurveyTelescopeRules.MappedBody(1.22e10, 0.0, planets)); // passes near both, nearer the second
        Assert.Equal(-1, SurveyTelescopeRules.MappedBody(5.0e10, 0.0, planets));
    }

    [Fact]
    public void A_group_spawn_needs_the_time_and_room()
    {
        Assert.True(SurveyTelescopeRules.GroupSpawnDue(100.0, 0, 50.0, 10));
        Assert.True(SurveyTelescopeRules.GroupSpawnDue(100.0, 0, double.NaN, 10));
        Assert.False(SurveyTelescopeRules.GroupSpawnDue(40.0, 0, 50.0, 10));
        Assert.False(SurveyTelescopeRules.GroupSpawnDue(100.0, 10, 50.0, 10));
    }

    [Fact]
    public void A_telescope_is_off_until_switched_on_and_then_maps_the_planet_its_orbit_passes_near()
    {
        var s = SurveyTelescopeFixture.Session();
        var t = SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.HomeSma * 1.1);
        Assert.Equal(SurveyTelescopeStatus.Off, s.SurveyTelescopeOf(t)!.Value.Status);
        Assert.Equal(0, s.ActiveSurveyTelescopeCount());
        Assert.Equal("Off", s.SurveyTelescopeLine(t));

        Assert.Null(s.SetSurveyTelescope(t, true));
        var info = s.SurveyTelescopeOf(t)!.Value;
        Assert.Equal(SurveyTelescopeStatus.Mapping, info.Status);
        Assert.Equal("Home", info.BodyName);
        Assert.Equal("Mapping Home", s.SurveyTelescopeLine(t));
        Assert.Equal(1, s.ActiveSurveyTelescopeCount());

        Assert.Null(s.SetSurveyTelescope(t, false));
        Assert.Equal(0, s.ActiveSurveyTelescopeCount());
    }

    [Fact]
    public void An_orbit_that_passes_near_no_planet_is_misaligned_and_counts_for_nothing()
    {
        var s = SurveyTelescopeFixture.Session();
        var t = SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.OuterSma * 3.0);
        Assert.Null(s.SetSurveyTelescope(t, true));
        Assert.Equal(SurveyTelescopeStatus.Misaligned, s.SurveyTelescopeOf(t)!.Value.Status);
        Assert.Equal("Misaligned with Outer", s.SurveyTelescopeLine(t));
        Assert.Equal(0, s.ActiveSurveyTelescopeCount());
    }

    [Fact]
    public void A_telescope_without_power_and_antenna_or_off_the_solar_orbit_cannot_be_started_and_says_why()
    {
        var s = SurveyTelescopeFixture.Session();
        var bare = SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.HomeSma, SurveyTelescopeFixture.BarePart, name: "Bare");
        Assert.Contains("power generator", s.SetSurveyTelescope(bare, true));
        Assert.Equal(SurveyTelescopeStatus.Off, s.SurveyTelescopeOf(bare)!.Value.Status);

        var aroundHome = SurveyTelescopeFixture.AddTelescope(s, 2.0e6, bodyId: 20, name: "Low");
        Assert.Contains("solar orbit", s.SetSurveyTelescope(aroundHome, true));
    }

    [Fact]
    public void The_switch_is_saved_with_the_spawners_node_and_survives_the_spawn_pass()
    {
        var s = SurveyTelescopeFixture.Session();
        var t = SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.HomeSma);
        Assert.Null(s.SetSurveyTelescope(t, true));
        var pid = s.World.Vessels[t].Pid!;
        SpaceObjectScenario.Write(s.World.ResourceScenario!, 123.0, 4);
        Assert.True(SpaceObjectScenario.IsTelescopeOn(s.World.ResourceScenario, pid));
        Assert.Equal(4, SpaceObjectScenario.ReadSpawnCount(s.World.ResourceScenario));
        SpaceObjectScenario.SetTelescope(s.World.ResourceScenario!, pid, false);
        Assert.False(SpaceObjectScenario.IsTelescopeOn(s.World.ResourceScenario, pid));
    }

    [Fact]
    public void A_telescope_at_another_planet_gets_a_spawn_group_of_its_own_and_one_at_home_does_not()
    {
        var s = SurveyTelescopeFixture.Session();
        s.SetResourceSeed(1465);
        s.SpaceObjectSpawning = true;
        s.RunSpaceObjectPass(); // the home group fills first
        var home = Untracked(s);
        Assert.InRange(home, SpaceObjectRules.HomeMinUntracked, SpaceObjectRules.HomeMaxUntracked);
        Assert.Equal(0, NearOuter(s)); // nothing is drawn for the outer planet yet

        var t = SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.OuterSma * 1.05);
        Assert.Null(s.SetSurveyTelescope(t, true));
        Assert.Equal("Outer", s.SurveyTelescopeOf(t)!.Value.BodyName);
        // Run the pass a day apart until the outer group has its objects; each pass adds at most one to it.
        for (var day = 1; day <= 40 && NearOuter(s) < 3; day++)
        {
            s.World.SetUniversalTime(s.UniversalTime + 30000.0);
            s.RunSpaceObjectPass();
        }
        var outer = NearOuter(s);
        Assert.InRange(outer, 3, SpaceObjectRules.PerSurveyTelescopeUntracked);
        // The new objects have the outer planet's size (0.997 to 1.25 times its axis), which no home-group object has.
        Assert.True(Rocks(s).Count(r => r.Orbit.SemiMajorAxis >= SpaceObjectRules.SmaRatioMin * SurveyTelescopeFixture.OuterSma) >= outer);
    }

    private static System.Collections.Generic.List<AsteroidState> Rocks(DemoFreePlaySession s)
    {
        var list = new System.Collections.Generic.List<AsteroidState>();
        for (var i = 0; i < s.World.Vessels.Count; i++)
        {
            if (s.SpaceObjectAt(i) is { IsTracked: false } rock)
                list.Add(rock);
        }
        return list;
    }

    private static int Untracked(DemoFreePlaySession s) => s.UntrackedSpaceObjectCount();

    private static int NearOuter(DemoFreePlaySession s) =>
        Rocks(s).Count(r => SpaceObjectRules.PassesNear(r.Orbit.SemiMajorAxis, r.Orbit.Eccentricity, SurveyTelescopeFixture.OuterSma)
            && !SpaceObjectRules.PassesNear(r.Orbit.SemiMajorAxis, r.Orbit.Eccentricity, SurveyTelescopeFixture.HomeSma));
}
