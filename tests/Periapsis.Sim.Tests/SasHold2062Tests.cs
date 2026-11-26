// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2062: stability assist spends a reaction wheel's torque on a tilt it holds against, with no engine and no surface.
/// Pure sim test, no install. Frame as in <see cref="AssistTrim355Tests"/>: torque about +X positive takes the nose down.
/// </summary>
public class SasHold2062Tests
{
    private const double Deg = System.Math.PI / 180.0;

    [Fact]
    public void A_wheeled_craft_under_assist_spends_its_wheels_on_a_held_tilt()
    {
        var controls = new FlightControls(0, Quat.Identity);
        var tilted = new AttitudeState(Quat.FromAxisAngle(Vec3.UnitX, 5 * Deg), Vec3.Zero);
        var result = FlightControls.ControlTorque(
            controls, tilted, 1000.0, new ReactionWheelData.TorquePerAxis(5000, 5000, 5000),
            rcsThrusters: null, rcsEnabled: false, responseTimeSeconds: FlightControls.DefaultResponseTimeSeconds,
            stabilityAssist: true, gimbalMounts: null, throttle: 0, holdAttitude: Quat.Identity);

        Assert.True(System.Math.Abs(result.ReactionWheelTorque.X) > 1.0, $"wheel torque {result.ReactionWheelTorque.X} N m on a 5 degree held tilt");
        Assert.True(System.Math.Abs(result.Torque.X) > 1.0, $"demand {result.Torque.X} N m on a 5 degree held tilt");
    }
}
