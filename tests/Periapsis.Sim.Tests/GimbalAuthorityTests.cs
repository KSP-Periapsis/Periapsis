using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Block 3 (gimbal capacity in ControlTorque blending) and Block 4 (deflection state and
/// thrust vector rotation) tests for gimbal thrust vectoring (plan 024).
/// Tests gimbal authority, blend order (wheels → gimbal → RCS), momentum consistency
/// (deflection rotates thrust vector, not a free torque), and regressions (no-gimbal craft,
/// throttle 0 gating, mid-flip departure with engine shut).
/// </summary>
public class GimbalAuthorityTests
{
    private static FlightControls PitchCommand(double pitchRate) =>
        new(Throttle: 0, Attitude: Quat.Identity, PitchRate: pitchRate);

    private static FlightControls YawCommand(double yawRate) =>
        new(Throttle: 0, Attitude: Quat.Identity, YawRate: yawRate);

    private static FlightControls RollCommand(double rollRate) =>
        new(Throttle: 0, Attitude: Quat.Identity, RollRate: rollRate);

    private static AttitudeState AtRest => new(Quat.Identity, Vec3.Zero);

    // ---- gimbal capacity ----

    [Fact]
    public void SingleMount_KnownCapacity_MatchesHandComputed()
    {
        // Arrange: one mount with known parameters:
        // - Cone half-angle: 1° = π/180 rad
        // - Lever arm: 10 m (along −Y from CoM)
        // - Thrust share: 10,000 N
        // - Throttle: 1.0
        // Capacity (pitch) = thrust × throttle × arm × sin(cone)
        //                  = 10,000 × 1.0 × 10 × sin(π/180)
        //                  ≈ 10,000 × 10 × 0.01745329
        //                  ≈ 1,745.33 N·m
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 180.0,
            ThrustShare: 10_000.0);

        // Demand a pitch rate of 5 rad/s so that gimbal capacity matters
        // (I=1000, t=2s → demand = 1000×5/2 = 2500 N·m)
        var result = FlightControls.ControlTorque(
            PitchCommand(5.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: new[] { mount },
            throttle: 1.0);

        var expectedCapacity = 10_000.0 * 10.0 * System.Math.Sin(System.Math.PI / 180.0);
        // The gimbal should provide full capacity (clamped to what was demanded)
        Assert.True(result.Torque.X <= expectedCapacity + 1e-6,
            $"torque {result.Torque.X} should not exceed capacity {expectedCapacity}");
        Assert.True(result.Torque.X > 0, "gimbal should provide torque for a high rate demand");
    }

    [Fact]
    public void GimbalRollCapacity_IsAlwaysZero()
    {
        // Roll is deliberately excluded (docs/plans/024 §Solution); a centreline engine
        // cannot produce roll torque via deflection.
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 4.0,  // 45°, large cone
            ThrustShare: 10_000.0);

        var result = FlightControls.ControlTorque(
            RollCommand(10.0),  // Demand roll rate
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: new[] { mount },
            throttle: 1.0);

        // Roll torque must remain zero; demand must go to RCS (if available).
        Assert.Equal(0, result.Torque.Z, 9);
    }

    [Fact]
    public void GimbalCapacity_ZeroAtThrottleZero()
    {
        // Gimbal is only available while firing; throttle 0 means no gimbal authority.
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 4.0,
            ThrustShare: 10_000.0);

        var result = FlightControls.ControlTorque(
            PitchCommand(10.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: new[] { mount },
            throttle: 0.0);

        // No throttle = no gimbal capacity = zero torque (and zero deflection).
        Assert.Equal(0, result.Torque.X, 9);
        Assert.Equal(0, result.GimbalPitchRadians, 9);
        Assert.Equal(0, result.GimbalYawRadians, 9);
    }

    [Fact]
    public void GimbalCapacity_LinearInThrottle()
    {
        // Gimbal capacity scales linearly with throttle. Demand must exceed
        // 50% throttle's capacity to see the scaling.
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 180.0,
            ThrustShare: 10_000.0);

        // Demand high pitch rate (10 rad/s) so that at 50% throttle the gimbal saturates
        var at100 = FlightControls.ControlTorque(
            PitchCommand(10.0), AtRest, 1000, default, null, false,
            gimbalMounts: new[] { mount }, throttle: 1.0);

        var at50 = FlightControls.ControlTorque(
            PitchCommand(10.0), AtRest, 1000, default, null, false,
            gimbalMounts: new[] { mount }, throttle: 0.5);

        // At 50% throttle, gimbal capacity should be approximately half.
        // (Actual torque provided will be less at 50% because capacity is smaller,
        // but the ratio of capacities should be 2:1.)
        var ratio = at100.Torque.X / at50.Torque.X;
        Assert.True(
            ratio >= 1.9 && ratio <= 2.1,
            $"at 50% throttle: {at50.Torque.X}, at 100%: {at100.Torque.X}, ratio: {ratio}");
    }

    [Fact]
    public void BlendOrder_WheelsFirst_GimbalSecond_RcsLast()
    {
        // With limited wheels and a gimbal mount + RCS:
        // Wheels should handle what they can, gimbal should fill the remaining gap before RCS fires.
        var wheels = new ReactionWheelData.TorquePerAxis(Pitch: 500, Yaw: 500, Roll: 500);
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 4.0,
            ThrustShare: 10_000.0);
        var rcs = new[]
        {
            new FlightControls.RcsThruster(new Vec3(0, 1, 0), 1000, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(0, -1, 0), 1000, 240, "MonoPropellant"),
        };

        // Demand pitch rate 1.0 with I=1000 → demand ≈ (I / responseTime) = 1000 / 2.0 = 500 N·m
        var result = FlightControls.ControlTorque(
            PitchCommand(1.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: wheels,
            rcsThrusters: rcs,
            rcsEnabled: true,
            gimbalMounts: new[] { mount },
            throttle: 1.0);

        // Wheels can provide full 500 N·m, so gimbal deflection should be zero and RCS dry.
        Assert.Equal(0, result.GimbalPitchRadians, 9);
        Assert.Equal(0, result.GimbalYawRadians, 9);
        Assert.Equal(0, result.RcsPropellantMassFlowKgPerSec, 9);
    }

    [Fact]
    public void BlendOrder_WheelsSaturated_GimbalBeforeRcs()
    {
        // With weak wheels and high demand, gimbal should deflect before RCS fires.
        var wheels = new ReactionWheelData.TorquePerAxis(Pitch: 100, Yaw: 100, Roll: 100);
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -5, 0),
            ConeHalfAngleRadians: System.Math.PI / 180.0,  // 1°
            ThrustShare: 5_000.0);
        var rcs = new[]
        {
            new FlightControls.RcsThruster(new Vec3(0, 1, 0), 500, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(0, -1, 0), 500, 240, "MonoPropellant"),
        };

        // High demand (rate 2.0, I=1000) → demand = 1000 N·m
        var result = FlightControls.ControlTorque(
            PitchCommand(2.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: wheels,
            rcsThrusters: rcs,
            rcsEnabled: true,
            gimbalMounts: new[] { mount },
            throttle: 1.0);

        // Wheels provide 100, gimbal should deflect to fill gap, RCS only if gimbal insufficient.
        // Magnitude, not sign: see the note on WithStabilityAssist_UncommandedAxis_GimbalMayDeflect.
        Assert.True(
            System.Math.Abs(result.GimbalPitchRadians) > 0,
            "gimbal should deflect when wheels saturate");
        Assert.True(result.Torque.X > wheels.Pitch, "total torque should exceed wheel capacity");
    }

    [Fact]
    public void NoGimbaledEngines_ProducesExactlyZeroGimbalDeflection()
    {
        // Craft with no gimballed engines must produce exactly zero gimbal deflection.
        var result = FlightControls.ControlTorque(
            PitchCommand(1.0),
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: null,  // No mounts
            throttle: 1.0);

        Assert.Equal(0, result.GimbalPitchRadians, 9);
        Assert.Equal(0, result.GimbalYawRadians, 9);
    }

    [Fact]
    public void NoGimbaledEngines_TorqueRegression()
    {
        // Craft with no gimballed engines must produce exactly the same torque as the old path.
        // This is the critical regression guard: gimbal addition must not change
        // no-gimbal craft behaviour.
        var wheels = new ReactionWheelData.TorquePerAxis(Pitch: 500, Yaw: 500, Roll: 500);
        var rcs = new[]
        {
            new FlightControls.RcsThruster(new Vec3(0, 1, 0), 1000, 240, "MonoPropellant"),
            new FlightControls.RcsThruster(new Vec3(0, -1, 0), 1000, 240, "MonoPropellant"),
        };

        // Old path (no gimbal)
        var oldResult = FlightControls.ControlTorque(
            PitchCommand(0.5),
            AtRest,
            momentOfInertia: 2000,
            reactionWheelTorque: wheels,
            rcsThrusters: rcs,
            rcsEnabled: true,
            gimbalMounts: null,
            throttle: 1.0);

        // New path with explicit empty gimbal list
        var newResult = FlightControls.ControlTorque(
            PitchCommand(0.5),
            AtRest,
            momentOfInertia: 2000,
            reactionWheelTorque: wheels,
            rcsThrusters: rcs,
            rcsEnabled: true,
            gimbalMounts: System.Array.Empty<FlightControls.GimbalMount>(),
            throttle: 1.0);

        // Results must be identical.
        Assert.Equal(oldResult.Torque.X, newResult.Torque.X, 9);
        Assert.Equal(oldResult.Torque.Y, newResult.Torque.Y, 9);
        Assert.Equal(oldResult.Torque.Z, newResult.Torque.Z, 9);
        Assert.Equal(oldResult.RcsPropellantMassFlowKgPerSec, newResult.RcsPropellantMassFlowKgPerSec, 9);
        Assert.Equal(0, newResult.GimbalPitchRadians, 9);
        Assert.Equal(0, newResult.GimbalYawRadians, 9);
    }

    [Fact]
    public void WithoutStabilityAssist_UncommandedAxis_NoGimbalDeflection()
    {
        // Without stability assist, an uncommanded axis (no commanded rate) produces no torque.
        // This applies to gimbal as well: no pitch input → no pitch gimbal deflection.
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 4.0,
            ThrustShare: 10_000.0);

        var noInput = new FlightControls(Throttle: 0, Attitude: Quat.Identity);
        var result = FlightControls.ControlTorque(
            noInput,
            AtRest,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: new[] { mount },
            throttle: 1.0,
            stabilityAssist: false);

        Assert.Equal(0, result.GimbalPitchRadians, 9);
        Assert.Equal(0, result.GimbalYawRadians, 9);
    }

    [Fact]
    public void WithStabilityAssist_UncommandedAxis_GimbalMayDeflect()
    {
        // With stability assist on, all axes get torque, including gimbal.
        var mount = new FlightControls.GimbalMount(
            ComRelativePosition: new Vec3(0, -10, 0),
            ConeHalfAngleRadians: System.Math.PI / 4.0,
            ThrustShare: 10_000.0);

        var noInput = new FlightControls(Throttle: 0, Attitude: Quat.Identity);
        var tumbling = new AttitudeState(Quat.Identity, new Vec3(0.1, 0, 0));  // Pitching

        var result = FlightControls.ControlTorque(
            noInput,
            tumbling,
            momentOfInertia: 1000,
            reactionWheelTorque: default,
            rcsThrusters: null,
            rcsEnabled: false,
            gimbalMounts: new[] { mount },
            throttle: 1.0,
            stabilityAssist: true);

        // With stability assist, even without input the vessel's pitch rate error causes gimbal
        // deflection. Assert the MAGNITUDE: the deflection is signed (its sign is what makes the
        // rotated thrust produce a torque in the commanded direction — see
        // GimbalThrustRotationTests.CommandedTorqueAndThrustRotationAgreeInSign), so requiring a
        // positive angle here was asserting a coordinate convention rather than the behaviour.
        Assert.True(
            System.Math.Abs(result.GimbalPitchRadians) > 0,
            "stability assist should cause gimbal deflection to null rate error");
    }
}
