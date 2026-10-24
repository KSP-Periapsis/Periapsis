// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 586: a craft rolling over the ground when its crew member goes outside keeps rolling instead of being frozen.</summary>
public class EvaRollingCraft586Tests
{
    private static double GroundSpeed(DemoFreePlaySession session, int index)
    {
        var body = session.World.Bodies.First();
        var rel = session.World.Vessels[index].Vessel.RelativeState(body.Mu);
        return (rel.Velocity - BodyFixedFrame.SurfaceVelocity(rel.Position, body.RotationPeriod)).Magnitude;
    }

    private static double GroundSpeed(PhysicsState phys, Periapsis.Sim.Bodies.BodyRecord body) =>
        (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;

    private static (DemoFreePlaySession Session, int CraftIndex) GoEvaRolling(double speed, bool brake)
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        Assert.True(session.IsLanded);
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var along = Vec3.Cross(up, Vec3.UnitZ).Normalized;
        session.SetPrimaryPhysicsOnGround(phys with { Velocity = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod) + along * speed });
        Assert.True(session.IsLanded);
        session.BrakeLatched = brake;
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        var craft = Enumerable.Range(0, session.World.Vessels.Count).First(i => session.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.Craft);
        return (session, craft);
    }

    private static Vec3 CraftPosition(DemoFreePlaySession session, int index)
    {
        var body = session.World.Bodies.First();
        return session.World.Vessels[index].Vessel.RelativeState(body.Mu).Position;
    }

    [Fact]
    public void A_craft_rolling_at_3_ms_keeps_rolling_and_slows_by_rolling_resistance()
    {
        var (session, craft) = GoEvaRolling(3.0, brake: false);
        Assert.True(session.IsRolling(craft));
        var p0 = CraftPosition(session, craft);
        for (var i = 0; i < 50; i++) // 1 s
            session.Step(0.02);
        var speed = GroundSpeed(session, craft);
        Assert.InRange(speed, 2.4, 2.8); // 3 - 0.4 * 1
        Assert.True((CraftPosition(session, craft) - p0).Magnitude > 2.0, "the craft did not travel on");
        for (var i = 0; i < 50 * 10; i++)
            session.Step(0.02);
        Assert.False(session.IsRolling(craft)); // stopped by itself after about 7.5 s
        Assert.NotNull(session.World.Vessels[craft].LandedBodyFixed);
    }

    [Fact]
    public void A_craft_with_the_brake_on_stops_by_braking_not_at_once()
    {
        var (session, craft) = GoEvaRolling(3.0, brake: true);
        Assert.True(session.IsRolling(craft));
        session.Step(0.02);
        Assert.True(GroundSpeed(session, craft) > 2.5, "stopped at once");
        for (var i = 0; i < 50; i++) // 1 s: 3 - 3 * 1.02 -> stopped
            session.Step(0.02);
        Assert.False(session.IsRolling(craft));
    }

    [Fact]
    public void A_craft_at_rest_is_held_as_before()
    {
        var (session, craft) = GoEvaRolling(0.0, brake: false);
        Assert.False(session.IsRolling(craft));
        Assert.NotNull(session.World.Vessels[craft].LandedBodyFixed);
    }
}
