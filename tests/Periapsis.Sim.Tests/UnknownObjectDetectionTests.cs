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
    private static (DemoFreePlaySession Session, int RockIndex) Fixture(int stationLevel, bool tracked, bool telescope)
    {
        // Plan 1465: a telescope counts once it is switched on, with a generator and an antenna aboard, on an orbit about the star that passes near a planet's.
        var s = SurveyTelescopeFixture.Session(stationLevel);
        var elements = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        if (telescope)
            Assert.Null(s.SetSurveyTelescope(SurveyTelescopeFixture.AddTelescope(s, SurveyTelescopeFixture.HomeSma), true));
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
