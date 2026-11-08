// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Tests;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1573: a click on the vessel's orbit line puts a node there: all round the line, behind the craft meaning the next pass.</summary>
public class NodeClickPlacementTests
{
    private readonly ITestOutputHelper _output;

    public NodeClickPlacementTests(ITestOutputHelper output) => _output = output;

    private const string Bodies = """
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
            rotPeriod = 21600
        }
        """;

    private static DemoFreePlaySession Session() =>
        TestCraftHelper.CreateSession(bodyId: 20, altitudeAboveSurface: 150_000, bodiesConfigText: Bodies, spawnOnPad: false);

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.01)]
    [InlineData(0.25)]
    public void A_click_anywhere_on_a_closed_orbit_places_a_node(double eccentricity)
    {
        var session = Session();
        var ut = session.UniversalTime;
        var a = 750_000.0;
        session.World.ReplaceVessel(0, new RailsVessel(20, new OrbitalElements(a, eccentricity, 0.0, 0.0, 0.0, 1.0, ut, 20), ut, "Orbiter"));
        var period = TwoBody.Period(3.5316e12, a);
        // The clicks round the path, a few degrees either side of the craft included (the sampled path starts at the craft, and what is just behind it is a period ahead).
        foreach (var fraction in new[] { -0.02, -0.01, -0.0001, 0.0, 0.0001, 0.01, 0.1, 0.25, 0.5, 0.75, 0.9, 0.99 })
        {
            var s = Session();
            var t0 = s.UniversalTime;
            s.World.ReplaceVessel(0, new RailsVessel(20, new OrbitalElements(a, eccentricity, 0.0, 0.0, 0.0, 1.0, t0, 20), t0, "Orbiter"));
            var click = t0 + fraction * period;
            Assert.True(s.TryAddManoeuvreNodeAtUt(click, out var reason), $"fraction {fraction}: {reason}");
            var node = s.ManoeuvrePlan.Nodes[0];
            // Ahead of the craft, never more than a period away; a click behind it is the next pass.
            Assert.InRange(node.UniversalTime, t0 - 1e-6, t0 + period + 1e-6);
            var expected = fraction < 0.0 ? click + period : click;
            Assert.Equal(expected, node.UniversalTime, 3);
        }
        _ = _output;
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.0, 3.0 * 21600.0)]
    [InlineData(0.01, 3.0 * 21600.0)]
    [InlineData(0.0, -3.0 * 21600.0)]
    public void A_click_resolves_to_the_next_pass_however_old_the_orbits_elements_and_the_vessel_record_are(double eccentricity, double recordAgeSeconds)
    {
        var a = 750_000.0;
        var period = TwoBody.Period(3.5316e12, a);
        var sessionProbe = Session();
        // The clock has run for days; the elements are from the start of it, the record's time as old as asked.
        var now = sessionProbe.UniversalTime + 5.0 * 21600.0;
        foreach (var fraction in new[] { -0.02, 0.0001, 0.1, 0.5, 0.9, 0.99 })
        {
            var s = Session();
            s.World.AdvanceRails(5.0 * 21600.0, 600.0);
            var t0 = s.UniversalTime;
            Assert.Equal(now, t0, 3);
            var epoch = t0 - 5.0 * 21600.0;
            s.World.ReplaceVessel(0, new RailsVessel(20, new OrbitalElements(a, eccentricity, 0.0, 0.0, 0.0, 1.0, epoch, 20), t0 - recordAgeSeconds, "Orbiter"));
            var click = t0 + fraction * period;
            Assert.True(s.TryAddManoeuvreNodeAtUt(click, out var reason), $"fraction {fraction}, record age {recordAgeSeconds}: {reason}");
            var node = s.ManoeuvrePlan.Nodes[0];
            Assert.InRange(node.UniversalTime, t0 - 1e-6, t0 + period + 1e-6);
        }
    }

    [Fact]
    public void A_click_when_the_vessel_record_is_a_little_behind_the_clock_still_places_a_node()
    {
        // The rails record of a craft under physics carries the time of its last update; a path sampled from the clock's time then starts a little after it.
        var session = Session();
        var t0 = session.UniversalTime;
        var a = 750_000.0;
        session.World.ReplaceVessel(0, new RailsVessel(20, new OrbitalElements(a, 0.0, 0.0, 0.0, 0.0, 1.0, t0 - 5.0, 20), t0 - 5.0, "Orbiter"));
        Assert.True(session.TryAddManoeuvreNodeAtUt(t0 + 100.0, out var reason), reason);
    }
}
