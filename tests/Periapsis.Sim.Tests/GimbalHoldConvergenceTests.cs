// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Does a craft steered by its ENGINE GIMBAL alone actually converge on the attitude assist is
/// holding? Nothing else covers this, and the gap is the shape of gap this project keeps shipping.
/// <para>
/// <c>ControlAuthorityTests</c>' convergence and limit-cycle properties all run on reaction wheels
/// with the throttle at zero, so the gimbal contributes nothing to any of them.
/// <c>GimbalAuthorityTests</c> checks the capacity blend, <c>GimbalThrustRotationTests</c> the
/// thrust rotation, <c>GimbalEndToEndTests</c> that a gimballed craft rotates at all. None of them
/// asks whether the torque the gimbal produces points the way that CLOSES an attitude error — and a
/// sign error there would make the gimbal drive the craft away from its hold target while every one
/// of those tests still passed. 024 has already shipped one sign defect of exactly this kind
/// (deflection taken from <c>Math.Abs(torque)</c>, so both stick directions tilted the nozzle the
/// same way).
/// </para>
/// <para>
/// The fixture is the player's own test craft, from
/// <c>Craft/launch.craft</c>: Mk1 pod + FL-T100 tank + LV-T45. Figures are the install's, not
/// invented — <c>maxThrust = 215</c> kN and <c>gimbalRange = 3</c> from
/// <c>liquidEngineLV-T45_v2.cfg</c>, masses 0.8 / 0.5625 / 1.5 t, and the part positions from the
/// craft file give a centre of mass 0.533 m ahead of the engine. That yields
/// <c>215000 * sin(3 deg) * 0.533 = 5998 N.m</c> of gimbal authority, which the original game gets
/// from the same numbers.
/// </para>
/// </summary>
public sealed class GimbalHoldConvergenceTests
{
    // ---- the player's craft, from the install and the craft file --------------------------------
    private const double ThrustNewtons = 215_000;          // liquidEngineLV-T45_v2, maxThrust = 215
    private const double GimbalConeRadians = 3.0 * System.Math.PI / 180.0;   // gimbalRange = 3
    private const double EngineArmMetres = 0.533;          // |CoM - engine| from launch.craft
    private const double CraftInertia = 1_975;             // point-mass + 021c shape terms

    /// <summary>No wheels: if the craft turns, the gimbal turned it.</summary>
    private static readonly ReactionWheelData.TorquePerAxis NoWheels = default;

    private static IReadOnlyList<FlightControls.GimbalMount> Mounts() =>
        new[]
        {
            // Engine aft of the centre of mass: body frame runs +Z through the nose, so the arm is -Z.
            new FlightControls.GimbalMount(
                new Vec3(0, 0, -EngineArmMetres), GimbalConeRadians, ThrustNewtons)
        };

    private static FlightControls.ControlTorqueResult Step(AttitudeState state, Quat hold) =>
        FlightControls.ControlTorque(
            new FlightControls(Throttle: 1.0, Attitude: state.Orientation),
            state,
            CraftInertia,
            NoWheels,
            rcsThrusters: null,
            rcsEnabled: false,
            stabilityAssist: true,
            gimbalMounts: Mounts(),
            throttle: 1.0,
            holdAttitude: hold);

    private static double ErrorDegrees(AttitudeState state, Quat hold)
    {
        var e = (state.Orientation.Inverse * hold).Normalized;
        return 2.0 * System.Math.Acos(System.Math.Min(1.0, System.Math.Abs(e.W))) * 180.0 / System.Math.PI;
    }

    [Fact]
    public void The_gimbal_carries_the_authority_the_install_data_implies()
    {
        // Independent anchor: 215000 N * sin(3 deg) * 0.533 m = 5998 N.m. Asserted against that
        // product of DECLARED figures, not against anything the controller recomputes. A large
        // attitude error saturates the gimbal, so the commanded torque must reach it.
        var expected = ThrustNewtons * System.Math.Sin(GimbalConeRadians) * EngineArmMetres;
        var atLargeError = Step(
            new AttitudeState(Quat.Identity, Vec3.Zero),
            Quat.FromAxisAngle(Vec3.UnitX, 60.0 * System.Math.PI / 180.0));

        Assert.True(
            System.Math.Abs(atLargeError.Torque.X) > expected * 0.95,
            $"gimbal produced {atLargeError.Torque.X:F0} N.m against the {expected:F0} N.m its " +
            "thrust, cone and lever arm imply. The install data is not reaching the controller.");
    }

    [Theory]
    [InlineData(5.0)]
    [InlineData(10.0)]     // the error the player could not counteract at 100-200 m/s
    [InlineData(30.0)]
    public void A_gimbal_only_craft_converges_on_its_hold_attitude(double startErrorDegrees)
    {
        const double dt = 0.05;                 // DemoFreePlaySession.PhysicsMaxStep
        var hold = Quat.Identity;
        var state = new AttitudeState(
            Quat.FromAxisAngle(Vec3.UnitX, startErrorDegrees * System.Math.PI / 180.0), Vec3.Zero);

        var start = ErrorDegrees(state, hold);
        var worst = start;

        for (var i = 0; i < 400; i++)           // 20 s
        {
            var result = Step(state, hold);
            state = AttitudeState.Integrate(state, result.Torque, CraftInertia, dt);
            var now = ErrorDegrees(state, hold);
            if (now > worst)
                worst = now;
        }

        var final = ErrorDegrees(state, hold);

        // Diverging is the failure this exists to catch: a gimbal whose torque pushes AWAY from the
        // hold target grows the error monotonically instead of closing it.
        Assert.True(
            worst < start * 3.0,
            $"error grew from {start:F1} to a worst of {worst:F1} degrees before ending at " +
            $"{final:F1}. A gimbal that drives the craft away from its hold target has its torque " +
            "sign inverted; it would feel like being unable to counteract an upset.");

        Assert.True(
            final < 1.0,
            $"after 20 s the craft sat {final:F1} degrees off a hold it started {start:F1} degrees " +
            $"from, with {ThrustNewtons * System.Math.Sin(GimbalConeRadians) * EngineArmMetres:F0} " +
            "N.m of gimbal authority available. It is not converging.");
    }
}
