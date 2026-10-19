// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 348: what a person outside reports for drawing them (<see cref="DemoFreePlaySession.CrewMotionOf"/>): standing, walking in their own frame, turning, floating, the jetpack keys,
/// and the planted-flag window. On the bare-sphere pod fixture of <see cref="EvaSessionTests"/>.
/// </summary>
public class CrewMotion348Tests
{
    private const double Radius = 600_000.0;

    private static void Run(DemoFreePlaySession session, double seconds, EvaInput? hold = null)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
        {
            if (hold is { } input)
                session.SetEvaInputOverride(input, 1);
            session.Step(0.02);
        }
    }

    private static DemoFreePlaySession Outside()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        Assert.Null(session.GoEva(session.PrimaryCrew.Values.Single().Single()));
        Run(session, 1.0);
        Assert.True(session.EvaOnGround);
        return session;
    }

    [Fact]
    public void A_person_standing_on_the_ground_is_still()
    {
        var session = Outside();
        var motion = session.CrewMotionOf(0);
        Assert.True(motion.OnGround);
        Assert.False(motion.OnLadder);
        Assert.False(motion.JetpackThrust);
        Assert.Equal(ParachutePhase.Stowed, motion.Chute);
        Assert.Equal(0.0, motion.GroundSpeed, 1e-6);
        Assert.Equal(0.0, motion.TurnInput, 1e-9);
    }

    [Fact]
    public void Walking_backwards_is_the_walk_speed_against_the_facing_and_walking_on_is_with_it()
    {
        var session = Outside();
        Run(session, 0.5, new EvaInput(Forward: -1));
        var back = session.CrewMotionOf(0);
        Assert.True(back.OnGround);
        Assert.Equal(-EvaMotion.WalkSpeedMetresPerSecond, back.ForwardSpeed, 1e-3);
        Assert.Equal(0.0, back.RightSpeed, 1e-3);
        Assert.Equal(0.0, back.UpSpeed, 1e-3);

        // Half the key, half the speed.
        Run(session, 0.5, new EvaInput(Forward: -0.5));
        Assert.Equal(-0.5 * EvaMotion.WalkSpeedMetresPerSecond, session.CrewMotionOf(0).ForwardSpeed, 1e-3);
    }

    [Fact]
    public void The_turn_key_is_reported_and_a_turn_on_the_spot_moves_nowhere()
    {
        var session = Outside();
        Run(session, 0.3, new EvaInput(Turn: 1));
        var motion = session.CrewMotionOf(0);
        Assert.Equal(1.0, motion.TurnInput, 1e-9);
        Assert.Equal(0.0, motion.GroundSpeed, 1e-3);
        Run(session, 0.3, new EvaInput(Turn: -0.5));
        Assert.Equal(-0.5, session.CrewMotionOf(0).TurnInput, 1e-9);
    }

    [Fact]
    public void Floating_free_is_off_the_ground_and_a_jetpack_key_with_fuel_is_thrust()
    {
        var session = Outside();
        session.TryPrimaryPhys(out var phys, out _);
        // 10 km up: no ground within reach.
        var position = phys.Position.Normalized * (Radius + 10_000.0);
        session.SetPrimaryPhysics(phys with { Position = position, Velocity = BodyFixedFrame.SurfaceVelocity(position, 21600) });
        session.RcsEnabled = true; // plan 358: out of a craft on the ground the jetpack is off until R
        Run(session, 0.2);
        var drifting = session.CrewMotionOf(0);
        Assert.False(drifting.OnGround);
        Assert.False(drifting.JetpackThrust);

        Run(session, 0.2, new EvaInput(Forward: 1));
        var pushing = session.CrewMotionOf(0);
        Assert.False(pushing.OnGround);
        Assert.True(pushing.JetpackThrust);

        Run(session, 0.2);
        Assert.False(session.CrewMotionOf(0).JetpackThrust);
    }

    [Fact]
    public void Planting_a_flag_opens_a_window_of_the_plant_clips_length()
    {
        var session = Outside();
        // The person comes out facing the pod: walk backwards, away from it, so the flag one metre ahead is not planted into the hull.
        Run(session, 1.5, new EvaInput(Forward: -1));
        Run(session, 0.5);
        Assert.True(session.EvaOnGround);
        Assert.False(session.CrewMotionOf(0).PlantingFlag);
        Assert.Null(session.PlantFlag("Test"));
        // The window opens with the plant (the bare-sphere fixture has no ground for the person after a step or two, which the check does not depend on).
        Assert.True(session.CrewMotionOf(0).PlantingFlag);
        Run(session, CrewClipTable.FlagPlantSeconds + 0.2);
        Assert.False(session.CrewMotionOf(0).PlantingFlag);
    }

    [Fact]
    public void A_vessel_that_is_not_the_controlled_person_is_still_and_grounded_when_held()
    {
        var session = Outside();
        // Vessel 1 is the pod they left, held where it stood.
        var other = session.CrewMotionOf(1);
        Assert.True(other.OnGround);
        Assert.Equal(0.0, other.GroundSpeed, 1e-9);
        Assert.Equal(CrewMotion.Standing, session.CrewMotionOf(-1));
        Assert.Equal(CrewMotion.Standing, session.CrewMotionOf(99));
    }

    [Fact]
    public void The_motion_drives_the_clip_table_as_a_person_would_see_it()
    {
        var session = Outside();
        var controller = new CrewAnimationController(name => name is "idle" or "wkC_run" or "wkC_forward" or "wkC_backwards" or "leftTurn" or "rightTurn" or "suspended" or "jp_suspended" ? 1.0 : 0.0);
        Assert.Equal("idle", controller.Update(session.CrewMotionOf(0), 0.02).Clip);
        Run(session, 0.5, new EvaInput(Forward: -1));
        Assert.Equal("wkC_backwards", controller.Update(session.CrewMotionOf(0), 0.02).Clip);
        Run(session, 0.5);
        Run(session, 0.3, new EvaInput(Turn: 1));
        Assert.Equal("rightTurn", controller.Update(session.CrewMotionOf(0), 0.02).Clip);
    }
}
