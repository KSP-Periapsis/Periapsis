// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

public class WheelSuspensionTests
{
    /// <summary>
    /// Verify suspension force is computed for a wheel in contact (plan 039b Block 2).
    /// </summary>
    [Fact]
    public void Wheel_in_compression_produces_upward_force()
    {
        var wheelSpec = new WheelSpec(
            WheelName: "testWheel",
            RadiusMetres: 0.5,
            SpringRatio: 28.0,
            DamperRatio: 2.0,
            SuspensionDistanceMetres: 0.2,
            MaximumLoadTonnes: 50.0,
            MaxBrakeTorque: 2.0,
            SteeringRangeDegreesOrZero: 20.0,
            WheelSpeedMax: 20.0,
            HasMotor: true);

        var wheelState = new WheelState(
            CompressionMetres: 0.05,    // 5 cm compression
            SpinAngleRadians: 0.0,
            SteeringAngleRadians: 0.0);

        var wheelPos = new Vec3(0, -0.5, 0);
        var contact = new WheelContactPoint(
            PositionBodyFrame: wheelPos,
            SurfaceNormalBodyFrame: Vec3.UnitY,
            PenetrationDepthMetres: 0.05);

        var result = WheelSuspension.ComputeWheelForce(
            wheelSpec,
            wheelState,
            contact,
            vesselVelocityBodyFrame: Vec3.Zero,
            vesselAngularVelocityBodyFrame: Vec3.Zero,
            throttleInput: 0.0,
            brakeInput: 0.0,
            deltaTime: 0.05,
            gravity: 9.81);

        // Spring force should be positive (upward).
        Assert.True(result.ForceBodyFrame.Y > 0,
            $"Compressed wheel should produce positive (upward) force, got {result.ForceBodyFrame.Y} N.");
    }

    /// <summary>
    /// Verify suspension force increases with compression (plan 039b Block 2).
    /// </summary>
    [Fact]
    public void Wheel_force_increases_with_compression()
    {
        var wheelSpec = new WheelSpec(
            WheelName: "testWheel",
            RadiusMetres: 0.5,
            SpringRatio: 28.0,
            DamperRatio: 2.0,
            SuspensionDistanceMetres: 0.2,
            MaximumLoadTonnes: 50.0,
            MaxBrakeTorque: 2.0,
            SteeringRangeDegreesOrZero: 20.0,
            WheelSpeedMax: 20.0,
            HasMotor: true);

        var wheelPos = new Vec3(0, -0.5, 0);
        var contactNormal = Vec3.UnitY;

        // Test two compression levels.
        var state1 = new WheelState(CompressionMetres: 0.05, SpinAngleRadians: 0.0, SteeringAngleRadians: 0.0);
        var contact1 = new WheelContactPoint(
            PositionBodyFrame: wheelPos,
            SurfaceNormalBodyFrame: contactNormal,
            PenetrationDepthMetres: 0.05);

        var state2 = new WheelState(CompressionMetres: 0.10, SpinAngleRadians: 0.0, SteeringAngleRadians: 0.0);
        var contact2 = new WheelContactPoint(
            PositionBodyFrame: wheelPos,
            SurfaceNormalBodyFrame: contactNormal,
            PenetrationDepthMetres: 0.10);

        var result1 = WheelSuspension.ComputeWheelForce(
            wheelSpec, state1, contact1, Vec3.Zero, Vec3.Zero, 0.0, 0.0, 0.05, 9.81);

        var result2 = WheelSuspension.ComputeWheelForce(
            wheelSpec, state2, contact2, Vec3.Zero, Vec3.Zero, 0.0, 0.0, 0.05, 9.81);

        // Greater compression should produce greater upward force.
        Assert.True(result2.ForceBodyFrame.Y > result1.ForceBodyFrame.Y,
            $"Force at 0.10m compression ({result2.ForceBodyFrame.Y} N) should exceed force at 0.05m ({result1.ForceBodyFrame.Y} N).");
    }

    /// <summary>
    /// Verify wheel with no compression produces minimal force (plan 039b Block 2).
    /// </summary>
    [Fact]
    public void Wheel_without_compression_produces_zero_force()
    {
        var wheelSpec = new WheelSpec(
            WheelName: "testWheel",
            RadiusMetres: 0.5,
            SpringRatio: 28.0,
            DamperRatio: 2.0,
            SuspensionDistanceMetres: 0.2,
            MaximumLoadTonnes: 50.0,
            MaxBrakeTorque: 2.0,
            SteeringRangeDegreesOrZero: 20.0,
            WheelSpeedMax: 20.0,
            HasMotor: true);

        var wheelState = new WheelState(
            CompressionMetres: 0.0,
            SpinAngleRadians: 0.0,
            SteeringAngleRadians: 0.0);

        var wheelPos = new Vec3(0, -0.5, 0);
        var contact = new WheelContactPoint(
            PositionBodyFrame: wheelPos,
            SurfaceNormalBodyFrame: Vec3.UnitY,
            PenetrationDepthMetres: 0.0);

        var result = WheelSuspension.ComputeWheelForce(
            wheelSpec,
            wheelState,
            contact,
            vesselVelocityBodyFrame: Vec3.Zero,
            vesselAngularVelocityBodyFrame: Vec3.Zero,
            throttleInput: 0.0,
            brakeInput: 0.0,
            deltaTime: 0.05,
            gravity: 9.81);

        // No compression should produce near-zero force.
        Assert.True(System.Math.Abs(result.ForceBodyFrame.Y) < 100.0,
            $"Uncompressed wheel should produce negligible force, got {result.ForceBodyFrame.Y} N.");
    }

    /// <summary>
    /// Test brake produces force opposing motion (plan 039b Block 3).
    /// </summary>
    /// <remarks>
    /// <c>MaxBrakeTorque</c> is set far above the other fixtures' 2.0 N·m deliberately: at this
    /// wheel's spring/grip settings, an unpowered coasting wheel already produces a large
    /// "drag" friction (this milestone has no free-wheel inertia, so a wheel with zero throttle is
    /// modelled as though its spin were locked at zero rather than spinning up to match ground
    /// speed — a known, documented limitation, not something this test works around silently). A
    /// brake torque capacity below that coasting drag would make full braking produce a *smaller*
    /// retarding force than mere coasting, which is not what this test means to demonstrate.
    /// </remarks>
    [Fact]
    public void Brake_input_produces_opposing_friction()
    {
        var wheelSpec = new WheelSpec(
            WheelName: "testWheel",
            RadiusMetres: 0.5,
            SpringRatio: 28.0,
            DamperRatio: 2.0,
            SuspensionDistanceMetres: 0.2,
            MaximumLoadTonnes: 50.0,
            MaxBrakeTorque: 1000.0,
            SteeringRangeDegreesOrZero: 20.0,
            WheelSpeedMax: 20.0,
            HasMotor: true);

        var wheelState = new WheelState(
            CompressionMetres: 0.05,
            SpinAngleRadians: 0.0,
            SteeringAngleRadians: 0.0);

        var wheelPos = new Vec3(0, -0.5, 0);
        var contact = new WheelContactPoint(
            PositionBodyFrame: wheelPos,
            SurfaceNormalBodyFrame: Vec3.UnitY,
            PenetrationDepthMetres: 0.05);

        // Moving forward at 5 m/s.
        var forwardVelocity = new Vec3(0, 0, 5.0);

        // Result with no brake.
        var resultNoBrake = WheelSuspension.ComputeWheelForce(
            wheelSpec,
            wheelState,
            contact,
            vesselVelocityBodyFrame: forwardVelocity,
            vesselAngularVelocityBodyFrame: Vec3.Zero,
            throttleInput: 0.0,
            brakeInput: 0.0,
            deltaTime: 0.05,
            gravity: 9.81);

        // Result with full brake.
        var resultWithBrake = WheelSuspension.ComputeWheelForce(
            wheelSpec,
            wheelState,
            contact,
            vesselVelocityBodyFrame: forwardVelocity,
            vesselAngularVelocityBodyFrame: Vec3.Zero,
            throttleInput: 0.0,
            brakeInput: 1.0,
            deltaTime: 0.05,
            gravity: 9.81);

        // With brake, the longitudinal force should oppose forward motion more than without brake.
        var forceWithoutBrakeZ = resultNoBrake.ForceBodyFrame.Z;
        var forceWithBrakeZ = resultWithBrake.ForceBodyFrame.Z;

        Assert.True(forceWithBrakeZ < forceWithoutBrakeZ,
            $"Brake should increase opposing force. Without brake: {forceWithoutBrakeZ} N, with brake: {forceWithBrakeZ} N.");
    }

    /// <summary>
    /// The task doc's actual Block 4 acceptance test: drop a test vehicle onto flat ground from a
    /// small height and step the suspension model repeatedly, asserting it settles to a stable
    /// resting compression rather than oscillating without bound or penetrating through the ground —
    /// "the 'does it explode on contact' check every physics feature in this project has needed at
    /// least once" (039b task doc). A one-wheel vertical drop is enough to exercise the spring-damper
    /// loop end to end; run repeatedly (different starting heights) so a marginally-stable case isn't
    /// masked by one lucky run.
    /// </summary>
    [Theory]
    [InlineData(0.05)]
    [InlineData(0.10)]
    [InlineData(0.15)]
    public void DroppedWheel_settlesToStableRestingCompression(double dropHeightMetres)
    {
        var wheelSpec = new WheelSpec(
            WheelName: "testWheel",
            RadiusMetres: 0.5,
            SpringRatio: 28.0,
            DamperRatio: 2.0,
            SuspensionDistanceMetres: 0.3,
            MaximumLoadTonnes: 50.0,
            MaxBrakeTorque: 2.0,
            SteeringRangeDegreesOrZero: 20.0,
            WheelSpeedMax: 20.0,
            HasMotor: true);

        const double quarterVehicleMassKg = 200.0; // one corner's share of a light rover
        const double gravity = 9.81;
        const double dt = 0.001; // small fixed step; this test is about stability, not a real loop's cadence

        var contact = new WheelContactPoint(
            PositionBodyFrame: new Vec3(0, -0.5, 0),
            SurfaceNormalBodyFrame: Vec3.UnitY,
            PenetrationDepthMetres: 0.0);

        // State: the wheel starts uncompressed, falling from `dropHeightMetres` (encoded as a
        // downward velocity for simplicity — the settle behaviour cares about the impact speed and
        // the subsequent spring-damper response, not literally about integrating a free-fall arc
        // first).
        var compression = 0.0;
        var verticalVelocity = -System.Math.Sqrt(2 * gravity * dropHeightMetres); // downward, so negative along +Y

        var compressionHistory = new List<double>();

        const int steps = 20_000; // 20 s of simulated time at dt = 0.001
        for (var i = 0; i < steps; i++)
        {
            var state = new WheelState(compression, SpinAngleRadians: 0.0, SteeringAngleRadians: 0.0);
            var velocity = new Vec3(0, verticalVelocity, 0);

            var result = WheelSuspension.ComputeWheelForce(
                wheelSpec, state, contact, velocity, Vec3.Zero,
                throttleInput: 0.0, brakeInput: 0.0, deltaTime: dt, gravity: gravity);

            var weightForce = -quarterVehicleMassKg * gravity; // downward
            var netVerticalForce = result.ForceBodyFrame.Y + weightForce;
            var acceleration = netVerticalForce / quarterVehicleMassKg;

            verticalVelocity += acceleration * dt;
            // Compression increases as the wheel moves toward the ground (negative Y velocity).
            compression = System.Math.Clamp(compression - verticalVelocity * dt, 0.0, wheelSpec.SuspensionDistanceMetres);

            compressionHistory.Add(compression);

            Assert.True(compression < wheelSpec.SuspensionDistanceMetres,
                $"Step {i}: wheel penetrated through its full suspension travel (compression {compression} >= {wheelSpec.SuspensionDistanceMetres}).");
        }

        // Static equilibrium: spring force balances the quarter-vehicle weight.
        var springConstant = wheelSpec.SpringRatio * 1000.0;
        var expectedEquilibriumCompression = (quarterVehicleMassKg * gravity) / springConstant;

        var lastQuarter = compressionHistory.Skip(steps * 3 / 4).ToList();
        var finalMin = lastQuarter.Min();
        var finalMax = lastQuarter.Max();

        Assert.True(finalMax - finalMin < 0.005,
            $"Compression should have settled (not still oscillating) after {steps * dt:F1}s: last-quarter range was [{finalMin}, {finalMax}] for a {dropHeightMetres}m drop.");
        Assert.True(System.Math.Abs(lastQuarter.Average() - expectedEquilibriumCompression) < 0.01,
            $"Settled compression {lastQuarter.Average()} should be near the static equilibrium {expectedEquilibriumCompression} for a {dropHeightMetres}m drop.");
    }
}
