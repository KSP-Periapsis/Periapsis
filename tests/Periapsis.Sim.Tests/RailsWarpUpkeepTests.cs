// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1578: a head that plays rails warp through <see cref="DemoFreePlaySession.StepFrame"/> takes one step of hundreds of game seconds per frame. The upkeep that works from game time alone
/// (the network solve, the landing aids' look-again, the unfocused craft's charge catch-up) must not run in every such frame; a step taken by hand (a test, <see cref="DemoFreePlaySession.Step"/>)
/// keeps its old behaviour.
/// </summary>
public class RailsWarpUpkeepTests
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
        """;

    private static DemoFreePlaySession OnStarOrbit()
    {
        var session = TestCraftHelper.CreateSession(bodyId: HomeId, altitudeAboveSurface: 100_000, bodiesConfigText: Bodies, spawnOnPad: false);
        var ut = session.UniversalTime;
        session.World.ReplaceVessel(0, new RailsVessel(StarId, new OrbitalElements(1.3515e10, 0.002, 0.0, 0.0, 0.0, -0.01, ut, StarId), ut, "Solar"));
        return session;
    }

    [Fact]
    public void The_network_is_solved_every_tenth_of_a_real_second_on_a_heads_rails_warp_and_every_step_on_a_hand_step()
    {
        var session = OnStarOrbit();
        session.CommNetEnabled = true;
        var first = session.CommNetNow();

        // A head's frames of 20 ms real time at 10,000x: 200 game seconds each, well past the one-second solve period, but less than 0.1 s of real time between solves.
        session.StepFrame(0.02, 10000.0);
        Assert.Same(first, session.CommNetNow());
        session.StepFrame(0.02, 10000.0);
        Assert.Same(first, session.CommNetNow());
        for (var i = 0; i < 3; i++)
            session.StepFrame(0.02, 10000.0);
        var later = session.CommNetNow();
        Assert.NotSame(first, later);

        // The same jump taken by hand: solved at once, as before.
        session.Step(200.0, 10000.0);
        Assert.NotSame(later, session.CommNetNow());
    }

    [Fact]
    public void A_hand_step_ends_the_gating_a_head_started()
    {
        var session = OnStarOrbit();
        session.CommNetEnabled = true;
        session.StepFrame(0.02, 10000.0);
        var held = session.CommNetNow();
        session.StepFrame(0.02, 10000.0);
        Assert.Same(held, session.CommNetNow());

        // Back at the physics rate through the head's own call: the network follows the one-second period again.
        session.StepFrame(0.05, 1.0);
        session.StepFrame(0.5, 1.0);
        session.StepFrame(0.5, 1.0);
        session.StepFrame(0.5, 1.0);
        Assert.NotSame(held, session.CommNetNow());
    }

    [Trait("Tier", "Slow")]
    [Fact]
    public void The_landing_aids_of_a_star_orbit_are_kept_a_twentieth_of_a_revolution_on_a_heads_rails_warp_and_a_hundredth_clamped_otherwise()
    {
        var head = OnStarOrbit();
        _ = head.LandingAids;
        Assert.Equal(1, head.LandingAidsComputes);
        Thread.Sleep(450);
        // 40,000 game seconds in four head frames: past the old 36,000 s hold, far inside a twentieth of the revolution (about 4.6e5 s).
        for (var i = 0; i < 4; i++)
            head.StepFrame(1.0, 10000.0);
        _ = head.LandingAids;
        Assert.Equal(1, head.LandingAidsComputes);

        var byHand = OnStarOrbit();
        _ = byHand.LandingAids;
        Thread.Sleep(450);
        byHand.Step(40_000.0, 10000.0);
        _ = byHand.LandingAids;
        Assert.Equal(2, byHand.LandingAidsComputes);
    }
}
