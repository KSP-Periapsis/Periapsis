// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Content;
using Periapsis.Data.Scene;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 772: unknown objects (asteroids nobody tracks) are detected, and so listed and marked, only when the tracking station's level allows it (the table's tracked-object-class figure,
/// the owner's level 3) or an infrared survey telescope (the part with the install's <c>SentinelModule</c>) is in space; a tracked one stays whatever the level.
/// </summary>
public class UnknownObjectDetectionTests
{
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

    private static (DemoFreePlaySession Session, int RockIndex) Fixture(int stationLevel, bool tracked, bool telescope)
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
        state.FacilityLevels![FacilityBuildings.TrackingStation] = stationLevel;
        s.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.None, null, null, FacilityLimitsTable.Default);

        var elements = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        if (telescope)
            s.World.AddVessel(new RailsVessel(s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId, elements, s.UniversalTime, name: "Telescope"), null, new[] { "demo_sentinel" });
        var rock = AsteroidGenerator.GenerateAt(772, 1, s.UniversalTime, elements, 3);
        if (tracked)
            rock = rock.WithDiscovery(SpaceObjectRules.StateTracked, s.UniversalTime);
        var index = s.AddSpaceObject(rock);
        return (s, index);
    }

    private static bool Listed(DemoFreePlaySession s, int index) => s.VesselList().Any(r => r.Index == index);

    [Fact]
    public void A_level_1_station_sees_no_unknown_object()
    {
        var (s, rock) = Fixture(1, tracked: false, telescope: false);
        Assert.False(s.UnknownObjectsDetectable);
        Assert.False(Listed(s, rock));
        Assert.False(s.SpaceObjectKnown(rock));
    }

    [Fact]
    public void Level_2_still_sees_none_and_level_3_sees_them()
    {
        var (two, rock2) = Fixture(2, tracked: false, telescope: false);
        Assert.False(Listed(two, rock2));
        var (three, rock3) = Fixture(3, tracked: false, telescope: false);
        Assert.True(Listed(three, rock3));
        Assert.True(three.SpaceObjectKnown(rock3));
    }

    [Fact]
    public void A_survey_telescope_in_space_finds_them_at_level_1()
    {
        var (s, rock) = Fixture(1, tracked: false, telescope: true);
        Assert.True(s.UnknownObjectsDetectable);
        Assert.True(Listed(s, rock));
    }

    [Fact]
    public void A_tracked_object_stays_at_level_1()
    {
        var (s, rock) = Fixture(1, tracked: true, telescope: false);
        Assert.True(Listed(s, rock));
        Assert.True(s.SpaceObjectKnown(rock));
    }

    [Fact]
    public void A_game_without_levels_detects_them()
    {
        var (s, rock) = Fixture(1, tracked: false, telescope: false);
        s.Facilities = null;
        Assert.True(Listed(s, rock));
    }
}
