// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for the burn execution direction tracker (plan 035, Block 2).
/// BurnExecution now only owns the inertial burn direction. Remaining Δv is tracked by
/// scalar accumulation in the session (the same mechanism the node planner uses).
/// </summary>
public class BurnExecutionTests
{
    private static readonly Vec3 Position = new(7e6, 0, 0);
    private static readonly Vec3 Velocity = new(0, 7500, 0);

    private static OrbitalBasis MakeBasis() => OrbitalBasis.FromState(Position, Velocity);

    /// <summary>
    /// Begin captures the inertial burn direction from the node's local-frame components.
    /// A pure-prograde burn should produce a direction equal to the orbital prograde axis.
    /// </summary>
    [Fact]
    public void Begin_captures_pure_prograde_direction()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 500, DeltaVNormal: 0, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);

        Assert.True(exec.IsActive);
        AssertEqual(basis.Prograde, exec.BurnDirection, 1e-12);
    }

    /// <summary>
    /// A pure-normal burn should produce a direction equal to the orbital normal axis.
    /// </summary>
    [Fact]
    public void Begin_captures_pure_normal_direction()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 0, DeltaVNormal: 200, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);

        Assert.True(exec.IsActive);
        AssertEqual(basis.Normal, exec.BurnDirection, 1e-12);
    }

    /// <summary>
    /// A mixed burn produces the correct blended direction.
    /// </summary>
    [Fact]
    public void Begin_captures_mixed_burn_direction()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 300, DeltaVNormal: 400, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);

        var expected = (basis.Prograde * 300 + basis.Normal * 400).Normalized;
        AssertEqual(expected, exec.BurnDirection, 1e-12);
    }

    /// <summary>
    /// End clears the active flag.
    /// </summary>
    [Fact]
    public void End_clears_active()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 500, DeltaVNormal: 0, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);
        Assert.True(exec.IsActive);

        exec.End();
        Assert.False(exec.IsActive);
    }

    /// <summary>
    /// Direction is preserved after End (for post-burn reference).
    /// </summary>
    [Fact]
    public void Direction_preserved_after_end()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 500, DeltaVNormal: 0, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);
        var dir = exec.BurnDirection;

        exec.End();

        AssertEqual(dir, exec.BurnDirection, 1e-15);
    }

    /// <summary>
    /// Zero-Δv node produces a zero direction vector.
    /// </summary>
    [Fact]
    public void Zero_dv_produces_zero_direction()
    {
        var basis = MakeBasis();
        var node = new ManoeuvreNode(100, DeltaVPrograde: 0, DeltaVNormal: 0, DeltaVRadial: 0);

        var exec = new BurnExecution();
        exec.Begin(node, basis);

        Assert.True(exec.BurnDirection.SqrMagnitude < 1e-18);
    }

    /// <summary>
    /// Removal threshold constant is 0.1 m/s (plan 1340: tiny burns kept their node until 1 m/s was left).
    /// </summary>
    [Fact]
    public void Removal_threshold_is_a_tenth_of_a_ms()
    {
        Assert.Equal(0.1,BurnExecution.RemovalThresholdMetresPerSecond);
    }

    private static void AssertEqual(Vec3 expected, Vec3 actual, double tolerance)
    {
        Assert.True(System.Math.Abs(expected.X - actual.X) < tolerance,
            $"X: expected {expected.X}, got {actual.X}");
        Assert.True(System.Math.Abs(expected.Y - actual.Y) < tolerance,
            $"Y: expected {expected.Y}, got {actual.Y}");
        Assert.True(System.Math.Abs(expected.Z - actual.Z) < tolerance,
            $"Z: expected {expected.Z}, got {actual.Z}");
    }
}
