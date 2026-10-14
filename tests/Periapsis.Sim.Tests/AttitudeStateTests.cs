// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

public class AttitudeStateTests
{
    [Fact]
    public void Constant_torque_grows_angular_velocity_linearly()
    {
        // omega(t) = (torque / I) * t. torque = (0,0,6), I = 2 -> alpha = (0,0,3) rad/s^2.
        // 50 steps of dt = 0.1 -> T = 5s -> expected omega = (0,0,15).
        var torque = new Vec3(0, 0, 6);
        const double momentOfInertia = 2.0;
        const double deltaTime = 0.1;
        const int steps = 50;

        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        for (var i = 0; i < steps; i++)
            state = AttitudeState.Integrate(state, torque, momentOfInertia, deltaTime);

        var expected = (torque / momentOfInertia) * (steps * deltaTime);
        Assert.Equal(expected.X, state.AngularVelocity.X, precision: 9);
        Assert.Equal(expected.Y, state.AngularVelocity.Y, precision: 9);
        Assert.Equal(expected.Z, state.AngularVelocity.Z, precision: 9);
        Assert.Equal(15.0, state.AngularVelocity.Z, precision: 9);
    }

    [Fact]
    public void Zero_torque_leaves_angular_velocity_and_orientation_unchanged()
    {
        var initial = new AttitudeState(Quat.Identity, Vec3.Zero);

        var after = AttitudeState.Integrate(initial, Vec3.Zero, momentOfInertia: 5.0, deltaTime: 1.0);

        Assert.Equal(0, after.AngularVelocity.X, precision: 12);
        Assert.Equal(0, after.AngularVelocity.Y, precision: 12);
        Assert.Equal(0, after.AngularVelocity.Z, precision: 12);
        Assert.Equal(initial.Orientation.X, after.Orientation.X, precision: 12);
        Assert.Equal(initial.Orientation.Y, after.Orientation.Y, precision: 12);
        Assert.Equal(initial.Orientation.Z, after.Orientation.Z, precision: 12);
        Assert.Equal(initial.Orientation.W, after.Orientation.W, precision: 12);
    }

    [Fact]
    public void Zero_torque_with_preexisting_angular_velocity_still_rotates_orientation()
    {
        // Zero torque means angular velocity doesn't change, but a nonzero existing angular
        // velocity must still advance orientation (coasting spin) — this isn't "nothing happens",
        // it's "no new torque is added."
        var spinning = new AttitudeState(Quat.Identity, new Vec3(0, 0, System.Math.PI / 2));

        var after = AttitudeState.Integrate(spinning, Vec3.Zero, momentOfInertia: 1.0, deltaTime: 1.0);

        Assert.Equal(0, after.AngularVelocity.X, precision: 12);
        Assert.Equal(0, after.AngularVelocity.Y, precision: 12);
        Assert.Equal(System.Math.PI / 2, after.AngularVelocity.Z, precision: 12);

        // 90 degree roll about +Z from identity: +X -> +Y.
        var right = after.Orientation.Rotate(Vec3.UnitX);
        Assert.Equal(0, right.X, precision: 9);
        Assert.Equal(1, right.Y, precision: 9);
        Assert.Equal(0, right.Z, precision: 9);
    }

    [Fact]
    public void Negative_delta_time_throws()
    {
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttitudeState.Integrate(state, Vec3.Zero, momentOfInertia: 1.0, deltaTime: -1.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void Nonpositive_moment_of_inertia_throws(double momentOfInertia)
    {
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttitudeState.Integrate(state, Vec3.Zero, momentOfInertia, deltaTime: 1.0));
    }
}
