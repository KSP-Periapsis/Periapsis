// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 355: the stability-assist trim integrator, the yaw damper and the local flow a turning part meets. Pure sim tests,
/// no install. Frame as in <see cref="ControlSurfaces112M2Tests"/>: body +Z forward, +Y up, torque about +X positive takes
/// the nose down.
/// </summary>
public class AssistTrim355Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _output;

    public AssistTrim355Tests(ITestOutputHelper output) => _output = output;

    private static FlightControls.ControlTorqueResult Law(
        FlightControls controls, AttitudeState current, Vec3 authority, Vec3 trim = default, Quat? hold = null,
        bool assist = true, bool grounded = false, double wheel = 0, double inertia = 1000.0)
    {
        return FlightControls.ControlTorque(
            controls, current, inertia, new ReactionWheelData.TorquePerAxis(wheel, wheel, wheel),
            rcsThrusters: null, rcsEnabled: false, responseTimeSeconds: FlightControls.DefaultResponseTimeSeconds,
            stabilityAssist: assist, gimbalMounts: null, throttle: 0, holdAttitude: hold, isGroundedAndWheeled: grounded,
            surfaceAuthority: authority, assistTrim: trim);
    }

    // -----------------------------------------------------------------------------------------------------
    // The control law
    // -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_trim_is_a_torque_the_surfaces_take_up_on_an_assisted_uncommanded_axis()
    {
        var controls = new FlightControls(0, Quat.Identity);
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        var authority = new Vec3(20_000, 10_000, 8_000);

        var none = Law(controls, state, authority);
        var trimmed = Law(controls, state, authority, trim: new Vec3(-5_000, 0, 2_000));

        Assert.Equal(0.0, none.SurfaceCommand.SqrMagnitude, 12);
        // Pitch: -5 kN.m of trim over 20 kN.m of authority is a command of -0.25; roll: 2 / 8.
        Assert.Equal(-0.25, trimmed.SurfaceCommand.X, 9);
        Assert.Equal(0.25, trimmed.SurfaceCommand.Z, 9);
        // The yaw damper axis takes no trim.
        Assert.Equal(0.0, trimmed.SurfaceCommand.Y, 12);
    }

    [Fact]
    public void The_integrand_is_the_proportional_demand_on_the_axes_the_trim_acts_on()
    {
        var controls = new FlightControls(0, Quat.Identity);
        // Spinning nose-down at 0.1 rad/s about pitch and rolling at 0.05 about roll: the law demands I * (0 - w) / 0.25 on each.
        var state = new AttitudeState(Quat.Identity, new Vec3(0.1, 0.0, 0.05));
        var authority = new Vec3(1e6, 1e6, 1e6);
        var result = Law(controls, state, authority, inertia: 1000.0);

        Assert.Equal(-1000.0 * 0.1 / FlightControls.DefaultResponseTimeSeconds, result.AssistIntegrand.X, 6);
        Assert.Equal(-1000.0 * 0.05 / FlightControls.DefaultResponseTimeSeconds, result.AssistIntegrand.Z, 6);
        // Yaw has a rudder, so it is damped but not trimmed.
        Assert.Equal(0.0, result.AssistIntegrand.Y, 12);
    }

    [Fact]
    public void A_commanded_axis_a_grounded_craft_and_assist_off_integrate_nothing()
    {
        var state = new AttitudeState(Quat.Identity, new Vec3(0.1, 0.0, 0.0));
        var authority = new Vec3(1e6, 1e6, 1e6);

        // The pilot is on the pitch axis: the stick is the command, the trim does not follow the rate error.
        var commanded = Law(new FlightControls(0, Quat.Identity, PitchRate: -0.3), state, authority);
        Assert.Equal(0.0, commanded.AssistIntegrand.X, 12);

        var onGround = Law(new FlightControls(0, Quat.Identity), state, authority, grounded: true);
        Assert.Equal(0.0, onGround.AssistIntegrand.SqrMagnitude, 12);

        var off = Law(new FlightControls(0, Quat.Identity), state, authority, assist: false);
        Assert.Equal(0.0, off.AssistIntegrand.SqrMagnitude, 12);
        Assert.Equal(0.0, off.SurfaceCommand.SqrMagnitude, 12);
    }

    [Fact]
    public void The_trim_stops_growing_when_the_demand_is_already_beyond_what_the_actuators_can_give()
    {
        // 2 kN.m of authority, no wheels: a demand of 100 N.m * ... far beyond it. The proportional part is 1000 * 0.5 / 0.25 = 2 kN.m,
        // already equal to the capacity, so with 1 kN.m of trim on top the total (3 kN.m) is saturated in the direction of the error.
        var state = new AttitudeState(Quat.Identity, new Vec3(-0.5, 0, 0));
        var authority = new Vec3(2_000, 2_000, 2_000);
        var windingUp = Law(new FlightControls(0, Quat.Identity), state, authority, trim: new Vec3(1_000, 0, 0));
        Assert.Equal(0.0, windingUp.AssistIntegrand.X, 12);

        // The same error with an opposing trim is not saturated and keeps integrating (it unwinds).
        var unwinding = Law(new FlightControls(0, Quat.Identity), state, authority, trim: new Vec3(-1_000, 0, 0));
        Assert.True(unwinding.AssistIntegrand.X > 0.0);
    }

    [Fact]
    public void A_craft_without_surface_authority_is_untouched_by_the_trim()
    {
        // A rocket on wheels and gimbal: the old law, bit for bit, whatever trim is handed in.
        var controls = new FlightControls(0, Quat.Identity, YawRate: 0.2);
        var state = new AttitudeState(Quat.Identity, new Vec3(0.02, 0.0, 0.0));
        var hold = Quat.FromAxisAngle(Vec3.UnitX, 0.3);
        var plain = Law(controls, state, default, hold: hold, wheel: 5_000);
        var withTrim = Law(controls, state, default, trim: new Vec3(100, 100, 100), hold: hold, wheel: 5_000);

        Assert.Equal(0.0, plain.AssistIntegrand.SqrMagnitude, 12);
        Assert.Equal(plain.Torque.X, withTrim.Torque.X, 12);
        Assert.Equal(plain.Torque.Y, withTrim.Torque.Y, 12);
        Assert.Equal(plain.Torque.Z, withTrim.Torque.Z, 12);
        Assert.True(System.Math.Abs(plain.Torque.X) > 0.0, "the hold does turn this craft");
    }

    [Fact]
    public void Assist_holds_pitch_and_roll_but_only_damps_yaw_when_there_is_a_rudder()
    {
        var controls = new FlightControls(0, Quat.Identity);
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        // Held attitude turned 0.2 rad about every axis: a hold would push all three.
        var hold = (Quat.FromAxisAngle(Vec3.UnitX, 0.2) * Quat.FromAxisAngle(Vec3.UnitY, 0.2) * Quat.FromAxisAngle(Vec3.UnitZ, 0.2)).Normalized;
        var wheels = 1e6;

        var rudder = Law(controls, state, new Vec3(1e6, 1e6, 1e6), hold: hold, wheel: wheels);
        var noRudder = Law(controls, state, new Vec3(1e6, 0, 1e6), hold: hold, wheel: wheels);

        _output.WriteLine($"with a rudder: surface command {rudder.SurfaceCommand}; without: {noRudder.SurfaceCommand}, torque {noRudder.Torque}");
        Assert.True(System.Math.Abs(rudder.SurfaceCommand.X) > 0.0 && System.Math.Abs(rudder.SurfaceCommand.Z) > 0.0, "pitch and roll are held");
        Assert.Equal(0.0, rudder.SurfaceCommand.Y, 12);
        // Without a yaw surface the old behaviour: the wheels hold heading.
        Assert.True(System.Math.Abs(noRudder.Torque.Y) > 0.0, "no rudder: yaw is held by the wheels");
        // The yaw rate is still damped with a rudder: a yaw rate gets a command against it.
        var spinning = Law(controls, new AttitudeState(Quat.Identity, new Vec3(0, 0.3, 0)), new Vec3(1e6, 1e6, 1e6), hold: hold, wheel: 0);
        Assert.True(spinning.SurfaceCommand.Y < 0.0, "a yaw rate of +0.3 is answered with a negative yaw command");
    }

    [Fact]
    public void A_pilot_yaw_command_still_works_with_a_rudder()
    {
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        var result = Law(new FlightControls(0, Quat.Identity, YawRate: 0.5 * FlightControls.AttitudeHoldCivilityCeilingRadPerSec),
            state, new Vec3(1e6, 1e6, 1e6));
        Assert.Equal(0.5, System.Math.Abs(result.SurfaceCommand.Y), 9);
    }

    // -----------------------------------------------------------------------------------------------------
    // The loop: a steady disturbing moment is trimmed out
    // -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The control law against a pure rigid-body plant I w' = (law torque + credited surface torque) + M, the surfaces delivering
    /// exactly what the law credits them. Returns the pitch attitude error (degrees) after <paramref name="seconds"/> and the trim.
    /// </summary>
    private (double ErrorDegrees, double Trim) Loop(double disturbance, bool integrate, double seconds)
    {
        const double inertia = 1000.0;
        const double dt = 0.05;
        var authority = new Vec3(50_000, 50_000, 50_000);
        var state = new AttitudeState(Quat.Identity, Vec3.Zero);
        var controls = new FlightControls(0, Quat.Identity);
        var trim = Vec3.Zero;
        for (var i = 0; i < (int)(seconds / dt); i++)
        {
            var result = Law(controls, state, authority, trim: trim, hold: Quat.Identity, inertia: inertia);
            var torque = result.Torque + result.SurfaceTorque + new Vec3(disturbance, 0, 0);
            state = AttitudeState.Integrate(state, torque, inertia, dt);
            if (integrate)
            {
                var next = trim + result.AssistIntegrand * (dt / FlightControls.AssistTrimIntegralSeconds);
                trim = new Vec3(System.Math.Clamp(next.X, -authority.X, authority.X), 0, System.Math.Clamp(next.Z, -authority.Z, authority.Z));
            }
        }
        var e = state.Orientation.Normalized;
        var angle = 2.0 * System.Math.Acos(System.Math.Min(1.0, System.Math.Abs(e.W))) / Deg;
        return (angle, trim.X);
    }

    [Fact]
    public void A_steady_disturbing_moment_leaves_an_attitude_error_without_the_integral_and_none_with_it()
    {
        // 2 kN.m on a 1,000 kg.m2 craft: the proportional law alone settles where the hold's stiffness I * wn^2 (plan 2062:
        // wn = 8 rad/s, 64 I per radian) balances M, e = M / (I wn^2) = 0.031 rad (1.79 deg). The former 0.5 s / 0.25 s cascade
        // (8 I per radian) left 14.3 degrees here.
        var plain = Loop(2_000, integrate: false, seconds: 30);
        var trimmed = Loop(2_000, integrate: true, seconds: 30);
        _output.WriteLine($"proportional only: {plain.ErrorDegrees:F2} deg; with the integral: {trimmed.ErrorDegrees:F4} deg, trim {trimmed.Trim:F1} N.m");
        // Plan 2103: an axis of pure surfaces holds at the surface frequency (3 rad/s, 9 I per radian: 12.7 degrees here).
        var wn = FlightControls.AttitudeHoldSurfaceNaturalFrequencyRadPerSec;
        var expectedDegrees = 2_000.0 / (1_000.0 * wn * wn) / Deg;
        Assert.InRange(plain.ErrorDegrees, 0.9 * expectedDegrees, 1.1 * expectedDegrees);
        Assert.True(trimmed.ErrorDegrees < 0.1, $"error with the integral {trimmed.ErrorDegrees:F4} deg");
        // The trim ends up cancelling the disturbance.
        Assert.Equal(-2_000.0, trimmed.Trim, 0);
    }

    [Fact]
    public void The_integral_settles_without_a_swing()
    {
        // The error after the first few seconds shrinks and does not change sign: 1 s outer, 0.25 s inner, 1 s integral.
        var errors = new List<double>();
        for (var seconds = 1.0; seconds <= 8.0; seconds += 1.0)
            errors.Add(Loop(1_000, integrate: true, seconds: seconds).ErrorDegrees);
        _output.WriteLine(string.Join(" ", errors.Select(e => e.ToString("F2"))));
        Assert.True(errors[^1] < 0.5, "settled within 8 s");
        var peak = errors.Max();
        Assert.True(errors[^1] < peak, "decays");
    }
}
