// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>RCS translation is a force, not a torque (plan 023c, directional in 029).</summary>
public sealed class RcsTranslationTests
{
    private static FlightControls.RcsThruster Block(double thrust = 1000) =>
        new(Vec3.Zero, thrust, 240, "MonoPropellant");

    /// <summary>Helper: directional thruster at given position pushing in given direction.</summary>
    private static FlightControls.RcsThruster DirectionalBlock(
        Vec3 position, Vec3 direction, double thrust = 1000) =>
        new(position, thrust, 240, "MonoPropellant", Direction: direction);

    [Fact]
    public void Right_command_pushes_along_body_minus_X_the_pilots_right()
    {
        // Plan 278: body +X is the pilot's left in the right-handed frame (the craft file's left-handed numbers read right-handed), so a right command is a push along -X.
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block(), Block() }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(-2000, result.BodyForce.X, 6);
        Assert.Equal(0, result.BodyForce.Y, 6);
        Assert.Equal(0, result.BodyForce.Z, 6);
        Assert.Equal(result.BodyForce.X, result.WorldForce.X, 6);
        Assert.True(result.MassFlowKgPerSec > 0);
        Assert.Equal("MonoPropellant", result.ResourceName);
    }

    [Fact]
    public void Rcs_off_is_zero_force_and_no_drain()
    {
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: false, Quat.Identity);

        Assert.Equal(0, result.WorldForce.Magnitude, 12);
        Assert.Equal(0, result.MassFlowKgPerSec, 12);
        Assert.Null(result.ResourceName);
    }

    [Fact]
    public void Empty_command_is_zero()
    {
        var controls = new FlightControls(Throttle: 0, Attitude: Quat.Identity);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(0, result.WorldForce.Magnitude, 12);
        Assert.Equal(0, result.MassFlowKgPerSec, 12);
    }

    [Fact]
    public void World_force_follows_orientation()
    {
        // 90° about +Y takes body +X onto world −Z. A left command (plan 278: -1) is the push along body +X.
        var attitude = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
        var controls = new FlightControls(
            Throttle: 0, Attitude: attitude, TranslateRight: -1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: true, attitude);

        Assert.Equal(1000, result.BodyForce.X, 6);
        Assert.True(result.WorldForce.Z < -900, $"world force {result.WorldForce} should lie along −Z");
        Assert.Equal(0, result.WorldForce.X, 6);
    }

    // ---- Plan 029: directional thruster selection ----

    [Fact]
    public void Directional_plus_X_command_fires_only_plus_X_thrusters()
    {
        // +X and -X thrusters at origin. Only +X should fire for a +X push, which is a left command (plan 278: body +X is the pilot's left).
        var plusX = DirectionalBlock(Vec3.Zero, Vec3.UnitX);
        var minusX = DirectionalBlock(Vec3.Zero, new Vec3(-1, 0, 0));
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: -1);

        var result = FlightControls.TranslationForce(
            controls, new[] { plusX, minusX }, rcsEnabled: true, Quat.Identity);

        // Only the +X thruster fires: force = 1000 N along +X.
        Assert.Equal(1000, result.BodyForce.X, 6);
        Assert.Equal(0, result.BodyForce.Y, 9);
        Assert.Equal(0, result.BodyForce.Z, 9);

        // Firing state: first thruster fires, second doesn't.
        Assert.NotNull(result.FiringThrusters);
        Assert.Equal(2, result.FiringThrusters!.Length);
        Assert.True(result.FiringThrusters[0] > 0, "+X thruster should fire");
        Assert.Equal(0, result.FiringThrusters[1], 9);
    }

    [Fact]
    public void Directional_minus_X_command_fires_only_minus_X_thrusters()
    {
        var plusX = DirectionalBlock(Vec3.Zero, Vec3.UnitX);
        var minusX = DirectionalBlock(Vec3.Zero, new Vec3(-1, 0, 0));
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);

        var result = FlightControls.TranslationForce(
            controls, new[] { plusX, minusX }, rcsEnabled: true, Quat.Identity);

        // Only the -X thruster fires: force = 1000 N along -X (a right command, plan 278).
        Assert.Equal(-1000, result.BodyForce.X, 6);

        // Firing state: first thruster doesn't fire, second does.
        Assert.NotNull(result.FiringThrusters);
        Assert.Equal(0, result.FiringThrusters![0], 9);
        Assert.True(result.FiringThrusters[1] > 0, "-X thruster should fire");
    }

    [Fact]
    public void Off_CoM_thruster_produces_coupled_torque()
    {
        // Thruster at (0, 1, 0) pushing +X. Torque = r × F = (0,1,0) × (1000,0,0) = (0,0,-1000).
        var thruster = DirectionalBlock(new Vec3(0, 1, 0), Vec3.UnitX);
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: -1);

        var result = FlightControls.TranslationForce(
            controls, new[] { thruster }, rcsEnabled: true, Quat.Identity);

        // Force along +X.
        Assert.Equal(1000, result.BodyForce.X, 6);

        // Coupled torque: r × F = (0,1,0) × (1000,0,0) = (0*0 - 0*0, 0*1000 - 0*0, 0*0 - 1*1000)
        // = (0, 0, -1000).
        Assert.True(result.CoupledTorque.Magnitude > 0, "off-CoM thruster should produce torque");
        Assert.Equal(0, result.CoupledTorque.X, 6);
        Assert.Equal(0, result.CoupledTorque.Y, 6);
        Assert.Equal(-1000, result.CoupledTorque.Z, 3);
    }

    [Fact]
    public void On_CoM_thruster_produces_no_coupled_torque()
    {
        // Thruster at origin: no lever arm, no torque.
        var thruster = DirectionalBlock(Vec3.Zero, Vec3.UnitX);
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);

        var result = FlightControls.TranslationForce(
            controls, new[] { thruster }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(0, result.CoupledTorque.Magnitude, 9);
    }

    [Fact]
    public void Omnidirectional_fallback_still_works()
    {
        // Zero-direction thrusters should behave as before (pooled, along command direction: a left command pushes along +X, plan 278).
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: -1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block(), Block() }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(2000, result.BodyForce.X, 6);
        Assert.Equal(0, result.CoupledTorque.Magnitude, 9); // At origin, no torque.
    }

    [Fact]
    public void Firing_state_has_correct_length()
    {
        var thrusters = new[]
        {
            DirectionalBlock(Vec3.Zero, Vec3.UnitX),
            DirectionalBlock(Vec3.Zero, new Vec3(-1, 0, 0)),
            DirectionalBlock(Vec3.Zero, Vec3.UnitY),
        };
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);

        var result = FlightControls.TranslationForce(
            controls, thrusters, rcsEnabled: true, Quat.Identity);

        Assert.NotNull(result.FiringThrusters);
        Assert.Equal(3, result.FiringThrusters!.Length);
    }
}
