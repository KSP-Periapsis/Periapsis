// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1754: the two-body link between craft (rope and rigid), on hand-made bodies with known answers (no install).</summary>
public class VesselTetherTests
{
    private const double Eps = 1e-9;

    private static TetherBody Body(Vec3 at, Vec3 velocity, double inverseMass) => new() { Position = at, Velocity = velocity, InverseMass = inverseMass };

    private static double Gap(TetherBody a, TetherBody b) => (b.Position - a.Position).Magnitude;

    private static double Along(TetherBody a, TetherBody b) => Vec3.Dot(b.Velocity - a.Velocity, (b.Position - a.Position).Normalized);

    [Fact]
    public void A_slack_rope_does_nothing_when_the_bodies_separate()
    {
        var tether = new VesselTether(TetherKind.Rope, 12.0);
        var a = Body(Vec3.Zero, new Vec3(0, 0, -1), 1.0);
        var b = Body(new Vec3(10, 0, 0), new Vec3(0, 0, 1), 1.0);
        var impulse = tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(impulse) < Eps);
        Assert.True(System.Math.Abs(Gap(a, b) - 10.0) < Eps);
        Assert.True(System.Math.Abs(a.Velocity.Z + 1) < Eps && System.Math.Abs(b.Velocity.Z - 1) < Eps);
    }

    [Fact]
    public void A_slack_rope_lets_the_bodies_close_without_a_push()
    {
        var tether = new VesselTether(TetherKind.Rope, 12.0);
        var a = Body(Vec3.Zero, new Vec3(1, 0, 0), 1.0);
        var b = Body(new Vec3(10, 0, 0), new Vec3(-1, 0, 0), 1.0);
        var impulse = tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(impulse) < Eps);
        Assert.True(System.Math.Abs(a.Velocity.X - 1) < Eps && System.Math.Abs(b.Velocity.X + 1) < Eps);
    }

    [Fact]
    public void A_stretched_rope_pulls_the_bodies_back_to_its_rest_length()
    {
        var tether = new VesselTether(TetherKind.Rope, 8.0);
        var a = Body(Vec3.Zero, Vec3.Zero, 1.0);
        var b = Body(new Vec3(10, 0, 0), Vec3.Zero, 1.0);
        tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(Gap(a, b) - 8.0) < Eps);
        Assert.True(System.Math.Abs(a.Position.X - 1.0) < Eps && System.Math.Abs(b.Position.X - 9.0) < Eps, "equal masses meet half-way");
    }

    [Fact]
    public void A_stretched_rope_stops_bodies_moving_apart()
    {
        var tether = new VesselTether(TetherKind.Rope, 9.5);
        var a = Body(Vec3.Zero, new Vec3(-2, 0, 0), 1.0);
        var b = Body(new Vec3(10, 0, 0), new Vec3(2, 0, 0), 1.0);
        var impulse = tether.Solve(ref a, ref b);
        Assert.True(impulse > 0);
        Assert.True(System.Math.Abs(Along(a, b)) < Eps, "relative speed along the line is zero after the pull");
        Assert.True(System.Math.Abs(a.Velocity.X + b.Velocity.X) < Eps, "equal masses: momentum is kept");
    }

    [Fact]
    public void A_rigid_link_holds_the_distance_when_the_bodies_are_too_far_or_too_close()
    {
        var tether = new VesselTether(TetherKind.Rigid, 10.0);
        var far = Body(Vec3.Zero, Vec3.Zero, 1.0);
        var farOther = Body(new Vec3(12, 0, 0), Vec3.Zero, 1.0);
        tether.Solve(ref far, ref farOther);
        Assert.True(System.Math.Abs(Gap(far, farOther) - 10.0) < Eps);

        var near = Body(Vec3.Zero, Vec3.Zero, 1.0);
        var nearOther = Body(new Vec3(7, 0, 0), Vec3.Zero, 1.0);
        tether.Solve(ref near, ref nearOther);
        Assert.True(System.Math.Abs(Gap(near, nearOther) - 10.0) < Eps);
    }

    [Fact]
    public void A_rigid_link_removes_a_closing_speed_at_its_length()
    {
        var tether = new VesselTether(TetherKind.Rigid, 10.0);
        var a = Body(Vec3.Zero, new Vec3(3, 0, 0), 1.0);
        var b = Body(new Vec3(10, 0, 0), new Vec3(-1, 0, 0), 1.0);
        tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(Along(a, b)) < Eps);
    }

    [Fact]
    public void An_anchored_end_does_not_move_and_the_other_end_takes_the_whole_correction()
    {
        var tether = new VesselTether(TetherKind.Rope, 8.0);
        var anchor = Body(Vec3.Zero, Vec3.Zero, 0.0);
        var craft = Body(new Vec3(10, 0, 0), Vec3.Zero, 0.5);
        tether.Solve(ref anchor, ref craft);
        Assert.True(anchor.Position.Magnitude < Eps);
        Assert.True(System.Math.Abs(craft.Position.X - 8.0) < Eps);
    }

    [Fact]
    public void Reeling_in_shortens_the_rest_length_and_pulls_the_bodies_together()
    {
        var tether = new VesselTether(TetherKind.Rope, 10.0);
        tether.Reel(metresPerSecond: 2.0, seconds: 1.0);
        Assert.True(System.Math.Abs(tether.RestLength - 8.0) < Eps);

        var a = Body(Vec3.Zero, Vec3.Zero, 1.0);
        var b = Body(new Vec3(10, 0, 0), Vec3.Zero, 1.0);
        tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(Gap(a, b) - 8.0) < Eps);
    }

    [Fact]
    public void Paying_out_lengthens_the_rest_length_and_never_goes_below_zero()
    {
        var tether = new VesselTether(TetherKind.Rope, 4.0);
        tether.Reel(metresPerSecond: -3.0, seconds: 1.0);
        Assert.True(System.Math.Abs(tether.RestLength - 7.0) < Eps);
        tether.Reel(metresPerSecond: 100.0, seconds: 1.0);
        Assert.True(tether.RestLength < Eps);
    }

    [Fact]
    public void Two_craft_on_a_rope_under_gravity_stay_within_the_rest_length_at_the_physics_tick()
    {
        // 10 Hz tick (the low physics rate), 1 g on both craft, the pair starts at the rope's full length moving apart at 3 m/s.
        const double dt = 0.1;
        const double g = 9.81;
        var tether = new VesselTether(TetherKind.Rope, 10.0);
        var a = Body(Vec3.Zero, new Vec3(-3, 0, 0), 1.0 / 1500.0);
        var b = Body(new Vec3(10, 0, 0), new Vec3(3, 0, 0), 1.0 / 600.0);
        var worst = 0.0;
        var tension = 0.0;
        for (var tick = 0; tick < 2000; tick++)
        {
            a.Velocity -= new Vec3(0, g * dt, 0);
            b.Velocity -= new Vec3(0, g * dt, 0);
            a.Position += a.Velocity * dt;
            b.Position += b.Velocity * dt;
            var impulse = tether.Solve(ref a, ref b);
            tension = System.Math.Max(tension, impulse / dt);
            worst = System.Math.Max(worst, Gap(a, b) - 10.0);
        }
        Assert.True(worst < 1e-6, $"gap over the rest length {worst}");
        Assert.True(tension > 0 && double.IsFinite(tension));
        Assert.True(double.IsFinite(a.Position.Y) && double.IsFinite(b.Velocity.Y), "the pair stays finite while it falls together");
    }

    [Fact]
    public void A_rigid_link_between_two_craft_at_the_tick_keeps_its_length_under_a_sideways_push()
    {
        const double dt = 0.1;
        var tether = new VesselTether(TetherKind.Rigid, 6.0);
        var a = Body(Vec3.Zero, Vec3.Zero, 1.0 / 900.0);
        var b = Body(new Vec3(6, 0, 0), Vec3.Zero, 1.0 / 900.0);
        var worst = 0.0;
        for (var tick = 0; tick < 500; tick++)
        {
            // A push on b only, sideways (+Y), as a thruster would give it.
            b.Velocity += new Vec3(0, 0.5, 0);
            a.Position += a.Velocity * dt;
            b.Position += b.Velocity * dt;
            tether.Solve(ref a, ref b);
            worst = System.Math.Max(worst, System.Math.Abs(Gap(a, b) - 6.0));
        }
        Assert.True(worst < 1e-6, $"length error {worst}");
    }

    [Fact]
    public void Coincident_bodies_get_no_impulse_and_no_nan()
    {
        var tether = new VesselTether(TetherKind.Rigid, 5.0);
        var a = Body(Vec3.Zero, Vec3.Zero, 1.0);
        var b = Body(Vec3.Zero, new Vec3(1, 0, 0), 1.0);
        var impulse = tether.Solve(ref a, ref b);
        Assert.True(System.Math.Abs(impulse) < Eps);
        Assert.True(double.IsFinite(a.Position.X) && double.IsFinite(b.Velocity.X));
    }
}
