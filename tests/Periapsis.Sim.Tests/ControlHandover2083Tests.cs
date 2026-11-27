// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2083: a steering key press and release must not step the torque. These check each edge of the session's smoothing.
/// </summary>
public class ControlHandover2083Tests
{
    private const double Tick = 1.0 / 30.0;

    [Fact]
    public void A_press_ramps_the_commanded_rate_over_RampSeconds()
    {
        var handover = new ControlHandover();
        var pressed = new FlightControls(1.0, Quat.Identity) with { PitchRate = 1.0 };
        var previous = 0.0;
        for (var i = 0; i < 20; i++)
        {
            var rate = handover.Ramp(pressed, Vec3.Zero, Tick).PitchRate;
            Assert.True(rate - previous <= Tick / ControlHandover.RampSeconds + 1e-12, $"tick {i}: rate rose by {rate - previous}");
            previous = rate;
        }
        Assert.Equal(1.0, previous, 9);
    }

    [Fact]
    public void A_release_starts_from_the_measured_rate_and_falls_at_the_release_decel()
    {
        var handover = new ControlHandover();
        var driven = new FlightControls(1.0, Quat.Identity) with { PitchRate = 0.5 };
        var measured = new Vec3(0.14, 0, 0);
        for (var i = 0; i < 30; i++)
            handover.Ramp(driven, measured, Tick);
        var released = new FlightControls(1.0, Quat.Identity);
        var first = handover.Ramp(released, measured, Tick).PitchRate;
        Assert.True(System.Math.Abs(first - 0.14) <= ControlHandover.MaxReleaseDecel * Tick + 1e-9, $"first release rate {first}");
        var previous = first;
        for (var i = 0; i < 60; i++)
        {
            var rate = handover.Ramp(released, measured, Tick).PitchRate;
            Assert.True(previous - rate <= ControlHandover.MaxReleaseDecel * Tick + 1e-12, $"tick {i}: fell by {previous - rate}");
            previous = rate;
        }
        Assert.Equal(0.0, previous, 9);
    }

    [Fact]
    public void The_actuators_follow_the_demand_with_a_first_order_lag()
    {
        var handover = new ControlHandover();
        var demand = new Vec3(1000, 0, 0);
        var afterOneLag = 0.0;
        var delivered = 0.0;
        for (var i = 0; i < 60; i++)
        {
            delivered = handover.Lag(demand, Tick).X;
            if (i == 4)
                afterOneLag = delivered;
        }
        // After 5 ticks (1/6 s) a 0.15 s lag has covered 1 - exp(-(1/6)/0.15) of the step; the output is monotone and reaches the demand.
        var expected = 1000 * (1.0 - System.Math.Exp(-5 * Tick / ControlHandover.ActuatorLagSeconds));
        Assert.True(System.Math.Abs(afterOneLag - expected) < 1e-6, $"after 5 ticks {afterOneLag}, expected {expected}");
        Assert.True(System.Math.Abs(delivered - 1000) < 1.0, $"settles to {delivered}");
    }

    [Fact]
    public void A_nozzle_swings_toward_its_commanded_angle_at_its_response_speed()
    {
        var handover = new ControlHandover();
        const double maxStep = 0.05;
        var previous = 0.0;
        for (var i = 0; i < 20; i++)
        {
            var fraction = handover.SlewGimbal(1.0, -1.0, maxStep).X;
            Assert.True(fraction - previous <= maxStep + 1e-12, $"tick {i}: nozzle moved {fraction - previous}");
            previous = fraction;
        }
        Assert.Equal(1.0, previous, 9);
    }

    [Fact]
    public void The_gimbal_slew_rate_is_the_slowest_nozzle_with_a_speed_and_zero_when_none_has_one()
    {
        var none = new[] { new FlightControls.GimbalMount(Vec3.Zero, 0.1, 1.0) };
        Assert.Equal(0.0, FlightControls.GimbalSlewRate(none));
        Assert.Equal(0.0, FlightControls.GimbalSlewRate(null));
        var mixed = new[]
        {
            new FlightControls.GimbalMount(Vec3.Zero, 0.1, 1.0, 0.3),
            new FlightControls.GimbalMount(Vec3.Zero, 0.1, 1.0, 0.2),
            new FlightControls.GimbalMount(Vec3.Zero, 0.1, 1.0),
        };
        Assert.Equal(0.2, FlightControls.GimbalSlewRate(mixed));
    }
}
