// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The angular rate a mod reads for its vessel (plan 1700). A reaction wheel spins the craft; the rate handed to a module is the vessel-relative one
/// (<see cref="ExternalVesselState.AssemblyAngularVelocity"/>), and the same rate turned by the vessel's own rotation is the physical world rate.
/// </summary>
public sealed class AngularRateFrameTests
{
    /// <summary>The inertial-to-world map of the host: Y and Z swapped (an improper map, the frame's reflection).</summary>
    private static Vec3 Swap(Vec3 v) => new(v.X, v.Z, v.Y);

    /// <summary>The host's world image of an assembly-frame vector: the attitude turns the body frame, then the swap.</summary>
    private static Vec3 AssemblyToWorld(Quat orientation, Vec3 assembly) =>
        Swap(orientation.Rotate(CraftAssembly.AssemblyToBodyPosition(assembly)));

    private static void Near(double expected, double actual, string what) =>
        Assert.True(System.Math.Abs(expected - actual) < 1e-9, $"{what}: expected {expected:R}, got {actual:R}");

    private static void NearVec(Vec3 expected, Vec3 actual, string what)
    {
        Near(expected.X, actual.X, what + " x");
        Near(expected.Y, actual.Y, what + " y");
        Near(expected.Z, actual.Z, what + " z");
    }

    [Fact]
    public void A_wheel_spin_reads_as_the_vessel_relative_rate_and_turns_into_the_world_rate_with_the_vessel_rotation()
    {
        // A craft already turned, spun about a tilted axis by a wheel torque for half a second.
        var state = new AttitudeState(Quat.FromAxisAngle(new Vec3(1, 1, 0.5), 0.7).Normalized, Vec3.Zero);
        var wheel = new Vec3(300, -150, 800);
        for (var i = 0; i < 5; i++)
            state = AttitudeState.Integrate(state, wheel, 1000.0, 0.1);
        var bodyRate = state.AngularVelocity;
        Assert.True(bodyRate.Magnitude > 0.2, "the wheel spun the craft");

        // (1) What a module reads: the body rate through the body-to-assembly map, with the sign an axial vector takes through the reflection.
        var read = ExternalVesselState.AssemblyAngularVelocity(bodyRate);
        var mapped = CraftAssembly.BodyToAssemblyPosition(bodyRate);
        NearVec(new Vec3(-mapped.X, -mapped.Y, -mapped.Z), new Vec3(read.X, read.Y, read.Z), "vessel-relative rate");

        // (2) The vessel's rotation applied to that vector is the physical world rate: the body rate turned by the attitude, then swapped and negated
        // (an axial vector through an improper map takes the determinant's sign).
        var world = AssemblyToWorld(state.Orientation, new Vec3(read.X, read.Y, read.Z));
        var physical = Swap(state.Orientation.Rotate(bodyRate));
        NearVec(new Vec3(-physical.X, -physical.Y, -physical.Z), world, "world rate");

        // (3) The two maps are inverses: the vessel-relative rate maps back to the body rate.
        var back = CraftAssembly.AssemblyToBodyPosition(new Vec3(read.X, read.Y, read.Z));
        NearVec(bodyRate, new Vec3(-back.X, -back.Y, -back.Z), "inverse");
    }
}
