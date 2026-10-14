// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Fixture-based coverage of <see cref="LiftingSurfaceSampler"/> (docs/09-simulation-core.md §1.5).
/// Uses the same hand-built <c>Physics.cfg</c> fixture as <see cref="DragCubeSamplerTests"/>.
/// </summary>
public class LiftingSurfaceSamplerTests
{
    private const double Deg = System.Math.PI / 180.0;

    [Theory]
    [InlineData(0.2, 1.225)]
    [InlineData(0.85, 1.225)]
    [InlineData(1.1, 0.4)]
    [InlineData(5.0, 0.02)]
    public void Lift_and_induced_drag_are_finite_and_signed_correctly(double mach, double density)
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];
        var speed = 300 * mach;

        var sample = LiftingSurfaceSampler.Sample(set, 10 * Deg, speed, mach, density, area: 2.0, physics);

        Assert.False(double.IsNaN(sample.Lift));
        Assert.False(double.IsNaN(sample.InducedDrag));
        Assert.True(sample.Lift > 0, "A positive angle of attack should give positive lift.");
        Assert.True(sample.InducedDrag > 0, "Induced drag is never negative.");
        Assert.Equal(0.5 * density * speed * speed, sample.DynamicPressure, 9);
    }

    [Fact]
    public void Zero_angle_of_attack_gives_no_lift_but_still_some_drag()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];

        var sample = LiftingSurfaceSampler.Sample(set, 0, 250, 0.8, 1.2, area: 2.0, physics);

        Assert.Equal(0, sample.Lift, 12);
        Assert.True(sample.InducedDrag > 0, "The drag curve is non-zero at zero AoA (0.01 in stock).");
    }

    [Fact]
    public void Negative_angle_of_attack_mirrors_the_lift_and_keeps_drag_positive()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];

        var up = LiftingSurfaceSampler.Sample(set, 12 * Deg, 250, 0.8, 1.2, 2.0, physics);
        var down = LiftingSurfaceSampler.Sample(set, -12 * Deg, 250, 0.8, 1.2, 2.0, physics);

        Assert.Equal(-up.Lift, down.Lift, 12);
        Assert.Equal(up.InducedDrag, down.InducedDrag, 12);
        Assert.True(down.InducedDrag > 0);
    }

    [Fact]
    public void Lift_scales_linearly_with_area()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];

        var small = LiftingSurfaceSampler.Sample(set, 8 * Deg, 200, 0.6, 1.0, 1.0, physics);
        var large = LiftingSurfaceSampler.Sample(set, 8 * Deg, 200, 0.6, 1.0, 4.0, physics);

        Assert.Equal(4 * small.Lift, large.Lift, 9);
        Assert.Equal(4 * small.InducedDrag, large.InducedDrag, 9);
    }

    [Fact]
    public void Zero_speed_or_vacuum_produces_nothing()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];

        Assert.Equal(0, LiftingSurfaceSampler.Sample(set, 10 * Deg, 0, 0, 1.2, 2, physics).Lift);
        Assert.Equal(0, LiftingSurfaceSampler.Sample(set, 10 * Deg, 250, 0.8, 0, 2, physics).Lift);
        Assert.Equal(0, LiftingSurfaceSampler.Sample(set, 10 * Deg, 250, 0.8, 1.2, 0, physics).InducedDrag);
    }

    [Fact]
    public void Lift_direction_is_perpendicular_to_the_airflow()
    {
        var v = new Vec3(1, 0.2, -0.3);
        var normal = new Vec3(0, 1, 0);

        var dir = LiftingSurfaceSampler.LiftDirection(v, normal);

        Assert.Equal(1.0, dir.Magnitude, 12);
        Assert.Equal(0, Vec3.Dot(dir, v.Normalized), 12);
        // Still on the same side as the surface normal.
        Assert.True(Vec3.Dot(dir, normal) > 0);
    }

    [Fact]
    public void Lift_direction_is_zero_when_the_normal_is_parallel_to_the_airflow()
    {
        Assert.Equal(Vec3.Zero, LiftingSurfaceSampler.LiftDirection(Vec3.UnitX, Vec3.UnitX));
        Assert.Equal(Vec3.Zero, LiftingSurfaceSampler.LiftDirection(Vec3.Zero, Vec3.UnitY));
    }

    [Fact]
    public void Force_splits_into_perpendicular_lift_and_opposing_induced_drag()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var set = physics.LiftingSurfaceCurves["Default"];
        var v = new Vec3(1, 0, 0);
        var normal = new Vec3(0, 1, 0);

        var sample = LiftingSurfaceSampler.Sample(set, 10 * Deg, 250, 0.8, 1.2, 2.0, physics);
        var force = LiftingSurfaceSampler.Force(sample, v, normal);

        // Plan 171: the lift term is a normal force. Along-flow = curve drag + |L| sin(alpha), opposing motion.
        var sin = System.Math.Sin(10 * Deg);
        Assert.Equal(-(sample.InducedDrag + sample.Lift * sin), Vec3.Dot(force, v.Normalized), 9);
        // Cross-flow component is L cos(alpha).
        Assert.Equal(sample.Lift * System.Math.Cos(10 * Deg), Vec3.Dot(force, normal.Normalized), 9);
    }
}
