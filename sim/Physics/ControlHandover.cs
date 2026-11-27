// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 2083: the step edges of a steering input, made continuous. The state lives in the flight session (the flight step is rebuilt each tick, so the
/// session owns it and passes it in); the control law calls it once per sub-step, in order.
/// <list type="bullet">
/// <item>A key press ramps the commanded rate from zero to the key's value over <see cref="RampSeconds"/> (the original ramps keyboard axis input rather
/// than jumping 0 to 1).</item>
/// <item>A key release starts the commanded rate from the craft's measured rate (not the rate the key was asking for: the craft is usually still short of
/// it, and a command held above the real rate keeps the spin going) and takes it to zero at <see cref="MaxReleaseDecel"/>.</item>
/// <item>The actuators take time to produce torque: the torque demand reaches the wheels and the gimbal through a first-order lag of
/// <see cref="ActuatorLagSeconds"/>, so a stop builds over a fraction of a second instead of saturating every actuator in one tick.</item>
/// <item>A nozzle swings toward its commanded angle at its response speed (see <c>FlightControls.GimbalSlewRate</c>), the original's behaviour for parts that carry one.</item>
/// </list>
/// </summary>
public sealed class ControlHandover
{
    /// <summary>Time for a commanded rate to ramp across its full range on a press (s). Our choice, short enough that the player feels no lag.</summary>
    public const double RampSeconds = 0.2;

    /// <summary>The fastest a released commanded rate may fall toward zero (rad/s per s). Our choice: the spin comes off gently, not in a fraction of a second.</summary>
    public const double MaxReleaseDecel = 0.3;

    /// <summary>First-order lag (s) between the torque demand and what the wheels and nozzles deliver. Our choice (owner, 2026-11-27: an actuator takes time).</summary>
    public const double ActuatorLagSeconds = 0.15;

    private readonly double[] _rate = new double[3];
    private readonly bool[] _driven = new bool[3];
    private readonly double[] _lagged = new double[3];
    private readonly double[] _gimbal = new double[2];

    /// <summary>Clears the state (a new flight).</summary>
    public void Reset()
    {
        System.Array.Clear(_rate);
        System.Array.Clear(_driven);
        System.Array.Clear(_lagged);
        System.Array.Clear(_gimbal);
    }

    /// <summary>
    /// The controls with each commanded rate moved toward its key value: a press ramps up over <see cref="RampSeconds"/>; a release starts from
    /// <paramref name="measured"/> (the craft's pitch, yaw and roll rates in the controls' own sign convention) and ramps to zero at <see cref="MaxReleaseDecel"/>.
    /// </summary>
    public FlightControls Ramp(FlightControls controls, Vec3 measured, double deltaTime)
    {
        var press = deltaTime > 0 ? deltaTime / RampSeconds : 0.0;
        var release = deltaTime > 0 ? deltaTime * MaxReleaseDecel : 0.0;
        _rate[0] = Axis(_rate[0], controls.PitchRate, measured.X, 0, press, release);
        _rate[1] = Axis(_rate[1], controls.YawRate, measured.Y, 1, press, release);
        _rate[2] = Axis(_rate[2], controls.RollRate, measured.Z, 2, press, release);
        return controls with { PitchRate = _rate[0], YawRate = _rate[1], RollRate = _rate[2] };
    }

    /// <summary>
    /// The torque the actuators delivered in the last sub-step (N m, body frame): the state of the lag. The control law reads it to predict the rate the
    /// torque already on its way will add (plan 2088), so it need not wait for the lag to show it.
    /// </summary>
    public Vec3 Delivered => new(_lagged[0], _lagged[1], _lagged[2]);

    /// <summary>The torque demand (N m) as the actuators deliver it: a first-order lag of <see cref="ActuatorLagSeconds"/> behind the demand.</summary>
    public Vec3 Lag(Vec3 demand, double deltaTime)
    {
        var k = deltaTime > 0 ? 1.0 - System.Math.Exp(-deltaTime / ActuatorLagSeconds) : 1.0;
        _lagged[0] += (demand.X - _lagged[0]) * k;
        _lagged[1] += (demand.Y - _lagged[1]) * k;
        _lagged[2] += (demand.Z - _lagged[2]) * k;
        return new Vec3(_lagged[0], _lagged[1], _lagged[2]);
    }

    /// <summary>The nozzles' deflection fractions (of their capacity) moved toward the commanded ones by at most <paramref name="maxStep"/> each this sub-step.</summary>
    public Vec3 SlewGimbal(double fractionX, double fractionY, double maxStep)
    {
        _gimbal[0] = Approach(_gimbal[0], fractionX, maxStep);
        _gimbal[1] = Approach(_gimbal[1], fractionY, maxStep);
        return new Vec3(_gimbal[0], _gimbal[1], 0);
    }

    private double Axis(double rate, double target, double measured, int i, double press, double release)
    {
        if (target != 0)
        {
            _driven[i] = true;
            return Approach(rate, target, System.Math.Abs(target) < System.Math.Abs(rate) ? release : press);
        }
        if (_driven[i])
        {
            // The release: start from what the craft is actually doing.
            _driven[i] = false;
            rate = measured;
        }
        return Approach(rate, 0.0, release);
    }

    private static double Approach(double value, double target, double step)
    {
        var gap = target - value;
        if (System.Math.Abs(gap) <= step)
            return target;
        return value + (gap > 0 ? step : -step);
    }
}
