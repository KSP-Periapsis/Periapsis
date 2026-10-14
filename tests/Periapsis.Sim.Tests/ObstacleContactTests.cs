// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for plan 042 Block 2: obstacle contact resolution maths.
/// Pure sim/ types, no Unity references.
/// </summary>
public class ObstacleContactTests
{
    private const double TestCrashThreshold = 5.0;

    private static PhysicsState MakeState(Vec3 position, Vec3 velocity, double mass = 1000.0)
        => new(DominantBodyId: 1, position, velocity, UniversalTime: 0, mass);

    [Fact]
    public void Separating_contact_pushes_out_but_preserves_velocity()
    {
        // Velocity pointing away from the obstacle (along the normal).
        // Overlap > 0 means vessel is inside geometry — must be pushed out.
        var state = MakeState(new Vec3(0, 0, 0), new Vec3(0, 0, 10));
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(0, 0, 1),
            NormalBodyFixed: new Vec3(0, 0, 1), // normal points away from obstacle
            OverlapDepth: 0.5);

        var (result, outcome) = ObstacleContactResolution.Resolve(
            state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

        // Position pushed out by overlap, velocity unchanged (separating).
        Assert.Equal(ObstacleContactOutcome.Resting, outcome);
        Assert.Equal(0.5, result.Position.Z, 1e-12);
        Assert.Equal(state.Velocity, result.Velocity);
    }

    [Fact]
    public void Zero_overlap_separating_returns_none()
    {
        // No overlap, separating — truly nothing to do.
        var state = MakeState(new Vec3(0, 0, 0), new Vec3(0, 0, 10));
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(0, 0, 1),
            NormalBodyFixed: new Vec3(0, 0, 1),
            OverlapDepth: 0);

        var (result, outcome) = ObstacleContactResolution.Resolve(
            state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

        Assert.Equal(ObstacleContactOutcome.None, outcome);
        Assert.Equal(state.Position, result.Position);
        Assert.Equal(state.Velocity, result.Velocity);
    }

    [Fact]
    public void Closing_contact_removes_normal_component_preserves_tangential()
    {
        // Velocity into the wall: -X direction. Normal points out of wall: +X.
        // Closing speed = 3 (below crash threshold of 5).
        var state = MakeState(
            new Vec3(0, 0, 0),
            new Vec3(-3, 5, 0)); // -3 into wall, +5 tangential (Y)
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(-1, 0, 0),
            NormalBodyFixed: new Vec3(1, 0, 0), // out of wall
            OverlapDepth: 0.5);

        var (result, outcome) = ObstacleContactResolution.Resolve(
            state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

        Assert.Equal(ObstacleContactOutcome.Resting, outcome);

        // Tangential component (Y) must be preserved exactly.
        Assert.Equal(5.0, result.Velocity.Y, 1e-12);

        // Normal component (X) must be zeroed — no bounce for heavy rocket hitting wall.
        Assert.Equal(0.0, result.Velocity.X, 1e-12);

        // Z component unchanged.
        Assert.Equal(0.0, result.Velocity.Z, 1e-12);
    }

    [Fact]
    public void Kinetic_energy_after_never_exceeds_before()
    {
        // Test multiple configurations.
        var configs = new (Vec3 velocity, Vec3 normal)[]
        {
            (new Vec3(-10, 0, 0), new Vec3(1, 0, 0)),
            (new Vec3(-5, 3, 0), new Vec3(1, 0, 0)),
            (new Vec3(0, -8, -6), new Vec3(0, 1, 0)),
            (new Vec3(-1, -1, -1), new Vec3(0, 0, 1)),
        };

        foreach (var (velocity, normal) in configs)
        {
            var state = MakeState(new Vec3(0, 0, 0), velocity);
            var contact = new ObstacleContact(
                PointBodyFixed: new Vec3(0, 0, 0),
                NormalBodyFixed: normal,
                OverlapDepth: 0.1);

            var (result, _) = ObstacleContactResolution.Resolve(
                state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

            var keBefore = 0.5 * state.Mass * Vec3.Dot(state.Velocity, state.Velocity);
            var keAfter = 0.5 * result.Mass * Vec3.Dot(result.Velocity, result.Velocity);

            Assert.True(keAfter <= keBefore + 1e-9,
                $"KE after ({keAfter}) must not exceed KE before ({keBefore}) " +
                $"for v={velocity}, n={normal}");
        }
    }

    [Fact]
    public void Crash_threshold_flips_at_LandSpeedThreshold()
    {
        // Just below threshold: resting.
        var slowState = MakeState(new Vec3(0, 0, 0), new Vec3(-(TestCrashThreshold - 0.1), 0, 0));
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(-1, 0, 0),
            NormalBodyFixed: new Vec3(1, 0, 0),
            OverlapDepth: 0.1);

        var (_, slowOutcome) = ObstacleContactResolution.Resolve(
            slowState, contact, TestCrashThreshold, localUp: Vec3.UnitZ);
        Assert.Equal(ObstacleContactOutcome.Resting, slowOutcome);

        // Just above threshold: crashed.
        var fastState = MakeState(new Vec3(0, 0, 0), new Vec3(-(TestCrashThreshold + 0.1), 0, 0));
        var (_, fastOutcome) = ObstacleContactResolution.Resolve(
            fastState, contact, TestCrashThreshold, localUp: Vec3.UnitZ);
        Assert.Equal(ObstacleContactOutcome.Crashed, fastOutcome);
    }

    [Fact]
    public void Positional_correction_pushes_vessel_out_by_overlap()
    {
        var state = MakeState(new Vec3(0, 0, 0), new Vec3(-1, 0, 0));
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(-1, 0, 0),
            NormalBodyFixed: new Vec3(1, 0, 0),
            OverlapDepth: 2.5);

        var (result, _) = ObstacleContactResolution.Resolve(
            state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

        // Position should be pushed out along the normal by the overlap.
        Assert.Equal(2.5, result.Position.X, 1e-12);
        Assert.Equal(0.0, result.Position.Y, 1e-12);
        Assert.Equal(0.0, result.Position.Z, 1e-12);
    }

    [Fact]
    public void Zero_overlap_still_corrects_velocity()
    {
        var state = MakeState(new Vec3(0, 0, 0), new Vec3(-5, 0, 0));
        var contact = new ObstacleContact(
            PointBodyFixed: new Vec3(0, 0, 0),
            NormalBodyFixed: new Vec3(1, 0, 0),
            OverlapDepth: 0);

        var (result, outcome) = ObstacleContactResolution.Resolve(
            state, contact, TestCrashThreshold, localUp: Vec3.UnitZ);

        Assert.Equal(ObstacleContactOutcome.Resting, outcome);
        // Position unchanged (zero overlap).
        Assert.Equal(0.0, result.Position.X, 1e-12);
        // Velocity normal component zeroed (no bounce).
        Assert.Equal(0.0, result.Velocity.X, 1e-12);
    }
}
