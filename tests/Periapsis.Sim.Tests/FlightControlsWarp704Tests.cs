// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Time;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 704: the plane/rocket layout is decided by the launch site, a modifier alone is no refused control, and the warp ladder reaches the install's top rate.</summary>
public sealed class FlightControlsWarp704Tests
{
    [Theory]
    [InlineData(null, true, false, false, false)]  // a jet rocket launched from a pad flies as a rocket
    [InlineData(null, false, false, true, true)]   // a gear-only craft on a runway is a plane
    [InlineData(null, true, false, null, true)]    // unknown site: the parts decide (a jet)
    [InlineData(null, false, false, null, false)]  // unknown site: a rocket
    [InlineData("Plane", false, false, false, true)] // the type Plane always wins
    public void Launch_site_decides_the_layout(string? type, bool jet, bool wheels, bool? runway, bool expected) =>
        Assert.Equal(expected, PlaneControlLayoutRules.IsPlane(type, jet, wheels, runway));

    [Theory]
    [InlineData("Pad", false)]
    [InlineData("Runway", true)]
    [InlineData("IslandRunway", true)]
    [InlineData("CovePad", false)]
    public void Session_reads_the_launch_site(string site, bool expectedPlane)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        session.PrimaryLaunchSite = site;
        Assert.Equal(expectedPlane, session.PrimaryIsPlane);
    }

    [Theory]
    [InlineData(false, false, false, false)] // AltGr alone: Ctrl+Alt
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]   // Ctrl alone is throttle down
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    public void A_modifier_chord_is_not_a_throttle_press(bool up, bool down, bool alt, bool expected) =>
        Assert.Equal(expected, ControlRules.RampKeyIsDeliberate(up, down, alt));

    [Fact]
    public void Warp_ladder_reaches_the_top_rate_and_the_session_grants_it_high_up()
    {
        Assert.Equal(100000.0, TimeWarp.Steps[^1]);
        var session = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, altitudeAboveSurface: 700_000, bodiesConfigText: """
            BODY
            {
                id = 2
                name = Homelike
                mu = 3.5316e12
                radius = 600000
                soi = 84159286
                parent = 0
                rotPeriod = 21600
                warpAltitudeLimits = 0 30000 30000 60000 120000 240000 480000 600000
            }
            """);
        Assert.Equal(100000.0, session.ClampWarpRate(100000.0));
        Assert.Equal(10000.0, session.ClampWarpRate(10000.0));
    }
}
