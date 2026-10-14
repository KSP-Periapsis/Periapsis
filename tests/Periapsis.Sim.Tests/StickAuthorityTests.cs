// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The player's own requirement for stability assist, stated during 023b's flight testing:
/// <i>"I feel like it can drift by itself under load, but I should be able to force it with
/// controls."</i>
/// <para>
/// That splits the controller's obligations in two, and only the second is absolute. Assist is a
/// P-only cascade with no integral term, so under a sustained aerodynamic moment it reaches an
/// equilibrium offset rather than driving the error out — <c>theta_eq = aero * tau_outer *
/// tau_inner / I</c>, which for a 2000 kg.m2 craft against 1400 N.m settles at almost exactly the
/// 10 degrees that prompted this. That drift is accepted, and deliberately: an assist that always
/// won would make aerodynamic departure impossible, which the whole 021 series exists to prevent.
/// </para>
/// <para>
/// What is NOT negotiable is that the stick reaches the craft's real authority. These tests pin
/// that, because it is the property whose loss would feel exactly like the drift being accepted
/// above and could not be told apart from it by eye.
/// </para>
/// </summary>
public sealed class StickAuthorityTests
{
    /// <summary>Full deflection, mirroring <c>DemoFreePlayHost.attitudeRateDegrees</c> = 45 deg/s.</summary>
    private const double FullStickRadPerSec = 0.7854;

    private const double PodWheelTorque = 5_000;

    private static readonly Quat TenDegreesOff =
        Quat.FromAxisAngle(Vec3.UnitX, 10.0 * System.Math.PI / 180.0);

    private static double FullStickPitchTorque(double momentOfInertia, bool stabilityAssist, Quat? hold)
    {
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        var result = FlightControls.ControlTorque(
            new FlightControls(Throttle: 0, Attitude: state.Orientation, PitchRate: FullStickRadPerSec),
            state,
            momentOfInertia,
            new ReactionWheelData.TorquePerAxis(PodWheelTorque, PodWheelTorque, PodWheelTorque),
            rcsThrusters: null,
            rcsEnabled: false,
            stabilityAssist: stabilityAssist,
            holdAttitude: hold);
        return System.Math.Abs(result.Torque.X);
    }

    [Theory]
    [InlineData(2_000.0)]
    [InlineData(10_000.0)]
    [InlineData(40_000.0)]
    public void Assist_does_not_reduce_what_the_stick_can_command(double momentOfInertia)
    {
        // Same craft, same full deflection, assist off versus assist on while holding an attitude
        // the stick is fighting. The player's axis is the player's: a hold must never quietly take
        // a share of it.
        var withoutAssist = FullStickPitchTorque(momentOfInertia, stabilityAssist: false, hold: null);
        var withAssist = FullStickPitchTorque(momentOfInertia, stabilityAssist: true, hold: TenDegreesOff);

        Assert.Equal(withoutAssist, withAssist, precision: 6);
    }

    [Theory]
    [InlineData(2_000.0)]
    [InlineData(10_000.0)]
    [InlineData(40_000.0)]
    public void Full_stick_saturates_the_wheels_the_craft_actually_carries(double momentOfInertia)
    {
        // Asserted against the part's DECLARED 5000 N.m, not against any expression the controller
        // also computes — the rule 026 established after a tautological test let a flat
        // angular-acceleration ceiling survive review.
        //
        // Demand at full stick is I * 0.7854 / 0.25, which exceeds 5000 N.m for every craft at or
        // above roughly 1600 kg.m2, so each fixture here must clamp at exactly capacity. A craft
        // LIGHTER than that legitimately asks for less (500 kg.m2 needs only 1571 N.m to reach
        // 45 deg/s) and is deliberately not in this set: for those, commanding less than capacity is
        // correct, not a defect.
        var torque = FullStickPitchTorque(momentOfInertia, stabilityAssist: true, hold: TenDegreesOff);

        Assert.True(
            torque >= PodWheelTorque * 0.999,
            $"full stick on a {momentOfInertia:F0} kg.m2 craft commanded {torque:F0} N.m of the " +
            $"{PodWheelTorque:F0} N.m it carries. The player cannot reach the craft's own authority, " +
            "which is the one thing manual control must always be able to do.");
    }

    [Fact]
    public void A_held_axis_the_stick_is_not_driving_keeps_its_own_authority()
    {
        // The converse, so the per-axis split cannot silently become a shared budget: pitch at full
        // stick must not consume the yaw and roll capacity the hold is using, because the clamp is
        // per axis. Without this, a craft would lose attitude hold on two axes the moment the player
        // touched a third.
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        var hold = Quat.FromAxisAngle(new Vec3(1, 1, 1), 30.0 * System.Math.PI / 180.0);

        var result = FlightControls.ControlTorque(
            new FlightControls(Throttle: 0, Attitude: state.Orientation, PitchRate: FullStickRadPerSec),
            state,
            2_000,
            new ReactionWheelData.TorquePerAxis(PodWheelTorque, PodWheelTorque, PodWheelTorque),
            rcsThrusters: null,
            rcsEnabled: false,
            stabilityAssist: true,
            holdAttitude: hold);

        Assert.True(
            System.Math.Abs(result.Torque.X) >= PodWheelTorque * 0.999,
            $"the driven pitch axis got {result.Torque.X:F0} N.m, not its full {PodWheelTorque:F0}.");
        Assert.True(
            System.Math.Abs(result.Torque.Y) > 1.0 && System.Math.Abs(result.Torque.Z) > 1.0,
            $"the undriven axes produced {result.Torque.Y:F1} and {result.Torque.Z:F1} N.m: the hold " +
            "lost the axes the player was not touching.");
    }
}
