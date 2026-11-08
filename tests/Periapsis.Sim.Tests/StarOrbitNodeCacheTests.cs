// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1574: what a coasting vessel on the star's orbit with a transfer node keeps from one frame to the next (the folded plan and the nodes' bases, the landing aids), and what makes it
/// look again (an edit of the plan, a change of the orbit, the vessel passing the node, a pinned burn state, the clock passing a hundredth of the orbit).
/// </summary>
public class StarOrbitNodeCacheTests
{
    private const int StarId = 10;
    private const int HomeId = 20;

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
        BODY
        {
            id = 60
            name = Inner
            mu = 1.6e11
            radius = 250000
            soi = 9.6e6
            parent = 10
            sma = 5.26e9
            ecc = 0.0
            inc = 0.0
            lpe = 0.0
            lan = 0.0
            mna = 2.5
            epoch = 0
        }
        """;

    private static RailsVessel StarOrbit(double ut, double a = 1.3515e10, double meanAnomaly = -0.01) =>
        new(StarId, new OrbitalElements(a, 0.002, 0.0, 0.0, 0.0, meanAnomaly, ut, StarId), ut, "Solar");

    private static DemoFreePlaySession SessionWithNode()
    {
        var session = TestCraftHelper.CreateSession(bodyId: HomeId, altitudeAboveSurface: 100_000, bodiesConfigText: Bodies, spawnOnPad: false);
        var ut = session.UniversalTime;
        session.World.ReplaceVessel(0, StarOrbit(ut));
        Assert.True(session.TryAddManoeuvreNodeAtUt(ut + 2.0e6, out var why), why);
        session.SetManoeuvreNodeDeltaV(-1800.0, 0.0, 0.0);
        return session;
    }

    private static IReadOnlyList<RailsVessel> States(DemoFreePlaySession session, ChainedStateCache cache, RailsVessel? live = null, RailsVessel? pinned = null) =>
        cache.States(session.ManoeuvrePlan, live ?? session.World.Vessels[0].Vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, pinned)!;

    [Fact]
    public void The_same_orbit_and_plan_are_folded_once_and_the_kept_states_are_the_folded_ones()
    {
        var session = SessionWithNode();
        var cache = new ChainedStateCache();
        var first = States(session, cache);
        // The vessel a moment later on the same conic: the caller's vessel is the first entry, the later ones are the kept ones.
        var ut = session.UniversalTime + 5.0;
        var later = StarOrbit(ut, meanAnomaly: -0.01 + 5.0 * System.Math.Sqrt(1.17e18 / System.Math.Pow(1.3515e10, 3)));
        var second = States(session, cache, later);
        Assert.Equal(1, cache.Misses);
        Assert.Equal(1, cache.Hits);
        Assert.Same(later, second[0]);
        Assert.Same(first[1], second[1]);

        var fresh = session.ManoeuvrePlan.GetChainedStates(later, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        Assert.Equal(fresh.Count, second.Count);
        for (var i = 1; i < fresh.Count; i++)
        {
            Assert.Equal(fresh[i].DominantBodyId, second[i].DominantBodyId);
            Assert.Equal(fresh[i].UniversalTime, second[i].UniversalTime, 3);
            Assert.Equal(fresh[i].Elements.SemiMajorAxis, second[i].Elements.SemiMajorAxis, 0);
            Assert.Equal(fresh[i].Elements.Eccentricity, second[i].Elements.Eccentricity, 6);
        }
    }

    [Fact]
    public void An_edit_of_the_plan_a_changed_orbit_a_pinned_state_or_passing_the_node_fold_again()
    {
        var session = SessionWithNode();
        var cache = new ChainedStateCache();
        _ = States(session, cache);
        _ = States(session, cache);
        Assert.Equal((1, 1), (cache.Misses, cache.Hits));

        session.SetManoeuvreNodeDeltaV(-1700.0, 0.0, 0.0);
        var edited = States(session, cache);
        Assert.Equal(2, cache.Misses);
        _ = States(session, cache);
        Assert.Equal(2, cache.Misses);

        // A burn changed the orbit (here: a wider one).
        var ut = session.UniversalTime;
        _ = States(session, cache, StarOrbit(ut, a: 1.36e10));
        Assert.Equal(3, cache.Misses);

        // A pinned post-burn state is its own key.
        var pinned = edited[1];
        _ = States(session, cache, pinned: pinned);
        Assert.Equal(4, cache.Misses);

        // The vessel past the first node: the node is no longer ahead of it.
        var past = StarOrbit(session.ManoeuvrePlan.Nodes[0].UniversalTime + 10.0);
        _ = States(session, cache, past, pinned);
        Assert.Equal(5, cache.Misses);
    }

    [Fact]
    public void The_nodes_bases_are_kept_with_the_fold_and_are_the_folded_ones()
    {
        var session = SessionWithNode();
        var cache = new ChainedStateCache();
        var vessel = session.World.Vessels[0].Vessel;
        var a = cache.Bases(session.ManoeuvrePlan, vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        var b = cache.Bases(session.ManoeuvrePlan, vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        Assert.Same(a, b);
        Assert.Equal(1, cache.Misses);
        var fresh = session.ManoeuvrePlan.GetAllNodeBasesAtEpoch(vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        Assert.NotNull(a[0]);
        Assert.True((a[0]!.Value.Prograde - fresh[0]!.Value.Prograde).Magnitude < 1e-9);
        Assert.True((a[0]!.Value.Normal - fresh[0]!.Value.Normal).Magnitude < 1e-9);

        // An edit gives new bases, not the kept ones.
        session.SetManoeuvreNodeDeltaV(-1000.0, 5.0, 0.0);
        var c = cache.Bases(session.ManoeuvrePlan, vessel, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities)!;
        Assert.NotSame(a, c);
        Assert.Equal(2, cache.Misses);
    }

    [Fact]
    public void The_same_conic_with_the_noise_of_rebuilding_it_from_a_state_is_the_same_orbit_and_a_different_one_is_not()
    {
        var a = new OrbitalElements(1.3515e10, 0.002, 0.1, 1.0, 2.0, 0.3, 0.0, StarId);
        Assert.True(ChainedStateCache.SameOrbit(a, a with { SemiMajorAxis = a.SemiMajorAxis * (1 + 1e-12), Eccentricity = 0.002 + 1e-13, MeanAnomaly = 2.0, Epoch = 9.0 }));
        Assert.True(ChainedStateCache.SameOrbit(a, a with { ArgumentOfPeriapsis = 1.0 + 2.0 * System.Math.PI }));
        Assert.False(ChainedStateCache.SameOrbit(a, a with { SemiMajorAxis = a.SemiMajorAxis * (1 + 1e-6) }));
        Assert.False(ChainedStateCache.SameOrbit(a, a with { Eccentricity = 0.0021 }));
        Assert.False(ChainedStateCache.SameOrbit(a, a with { BodyRefId = HomeId }));
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void The_landing_aids_of_a_coasting_star_orbit_are_worked_out_once_and_again_when_the_orbit_or_the_plan_changes()
    {
        var session = SessionWithNode();
        _ = session.LandingAids;
        Assert.Equal(1, session.LandingAidsComputes);

        // Past the look-again pause of the aids (0.4 s of real time): the same orbit, the same plan, a little later: served as they were.
        Thread.Sleep(450);
        session.World.SetUniversalTime(session.UniversalTime + 5.0);
        _ = session.LandingAids;
        Assert.Equal(1, session.LandingAidsComputes);

        // The plan changes: worked out again at once.
        session.SetManoeuvreNodeDeltaV(-1700.0, 0.0, 0.0);
        _ = session.LandingAids;
        Assert.Equal(2, session.LandingAidsComputes);

        // The orbit changes (a burn): looked at again after the pause.
        Thread.Sleep(450);
        session.World.SetUniversalTime(session.UniversalTime + 1.0);
        session.World.ReplaceVessel(0, StarOrbit(session.UniversalTime, a: 1.36e10));
        _ = session.LandingAids;
        Assert.Equal(3, session.LandingAidsComputes);

        // A hundredth of the orbit's period of game time (clamped to ten hours) later: looked at again.
        Thread.Sleep(450);
        var vessel = session.World.Vessels[0].Vessel;
        session.World.SetUniversalTime(session.UniversalTime + 40_000.0);
        _ = session.LandingAids;
        Assert.Equal(4, session.LandingAidsComputes);
        Assert.NotNull(vessel);
    }
}
