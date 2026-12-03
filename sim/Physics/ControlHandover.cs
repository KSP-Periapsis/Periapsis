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
        for (var i = 0; i < 3; i++)
            ObserveAxis(i, 0, false, 0); // plan 2104: the guard back to the design gain
    }

    /// <summary>
    /// The controls with each commanded rate moved toward its key value: a press ramps up over <see cref="RampSeconds"/>; a release starts from
    /// <paramref name="measured"/> (the craft's pitch, yaw and roll rates in the controls' own sign convention) and ramps to zero at <see cref="MaxReleaseDecel"/>.
    /// </summary>
    public FlightControls Ramp(FlightControls controls, Vec3 measured, double deltaTime, Vec3? releaseLimit = null)
    {
        var press = deltaTime > 0 ? deltaTime / RampSeconds : 0.0;
        var release = deltaTime > 0 ? deltaTime * MaxReleaseDecel : 0.0;
        // Plan 2093 (experiment): a per-axis limit on the release (rad/s^2), when it is lower than MaxReleaseDecel.
        double Release(double limit) => releaseLimit is null || limit <= 0 ? release : System.Math.Min(release, deltaTime * limit);
        _rate[0] = Axis(_rate[0], controls.PitchRate, measured.X, 0, press, Release(releaseLimit?.X ?? 0));
        _rate[1] = Axis(_rate[1], controls.YawRate, measured.Y, 1, press, Release(releaseLimit?.Y ?? 0));
        _rate[2] = Axis(_rate[2], controls.RollRate, measured.Z, 2, press, Release(releaseLimit?.Z ?? 0));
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

    /// <summary>Plan 2093 (experiment): the nozzle fractions moved toward the commanded ones by the share <paramref name="k"/> of the gap (a first-order response).</summary>
    public Vec3 EaseGimbal(double fractionX, double fractionY, double k)
    {
        _gimbal[0] += (fractionX - _gimbal[0]) * k;
        _gimbal[1] += (fractionY - _gimbal[1]) * k;
        return new Vec3(_gimbal[0], _gimbal[1], 0);
    }

    /// <summary>Plan 2093 (B): the lag's state held inside <paramref name="capacity"/> per axis, so it never carries more torque than the actuators can make; returns the state.</summary>
    public Vec3 ClampLag(Vec3 capacity)
    {
        _lagged[0] = System.Math.Clamp(_lagged[0], -capacity.X, capacity.X);
        _lagged[1] = System.Math.Clamp(_lagged[1], -capacity.Y, capacity.Y);
        _lagged[2] = System.Math.Clamp(_lagged[2], -capacity.Z, capacity.Z);
        return Delivered;
    }

    // Plan 2104 (limit-cycle guard): per axis, the gain factor the hold's natural frequency is scaled by (1 = as designed), the ceiling it may recover to, and
    // the half-cycle detector (side of the rate, peak of the half-cycle, the last one's peak, its age, consecutive half-cycles that did not decay).
    private readonly double[] _holdFactor = { 1.0, 1.0, 1.0 };
    private readonly double[] _holdCeiling = { 1.0, 1.0, 1.0 };
    private readonly int[] _side = new int[3];
    private readonly double[] _peak = new double[3];
    private readonly double[] _prevPeak = new double[3];
    private readonly double[] _halfAge = new double[3];
    private readonly int[] _rings = new int[3];
    private readonly double[] _sinceTrip = { 1e9, 1e9, 1e9 };

    /// <summary>The smallest factor the guard may bring the hold's natural frequency down to (plan 2104).</summary>
    public const double HoldFactorMin = 0.1;

    /// <summary>A rate swing below this (rad/s) is not a ring: 2 degrees per second (plan 2104).</summary>
    public const double RingRateRadPerSec = 0.035;

    /// <summary>The factor each axis of the hold's gain is scaled by (plan 2104); 1 until the guard has seen a ring on that axis.</summary>
    public Vec3 HoldFactor => new(_holdFactor[0], _holdFactor[1], _holdFactor[2]);

    /// <summary>
    /// Plan 2104 (limit-cycle guard): watches the rate of an axis the hold flies through aerodynamic surfaces and, when its swings stop decaying, backs the hold's
    /// gain off. The surfaces' real effect per command can be several times what the law sized its command by (the aerodynamics mod's reported authority falls
    /// short of the lift it makes in the transonic range), the loop's gain is then too high for its lag (0.15 s of the actuator, the surface's own lag), and the
    /// nose swings bang-bang between the stops. A ring is a half-cycle (a stretch of the rate on one side, past a 1 degree per second hysteresis) of 0.08 to 3 s
    /// whose peak is at least <see cref="RingRateRadPerSec"/> and at least 0.85 of the half-cycle before it; two in a row cut the factor to 0.6 of itself (not
    /// below <see cref="HoldFactorMin"/>) and the ceiling it may return to to that. The factor then recovers toward the ceiling (time constant 4 s, after 2 s
    /// without a trip, while the rate is quiet) and the ceiling toward 1 much more slowly (time constant 60 s), so a craft whose effectiveness changed is given
    /// its gain back.
    /// </summary>
    /// <param name="omega">The craft's rates about the control frame's axes (rad/s).</param>
    /// <param name="watchX">Per axis (X, Y, Z): the hold flies it through surfaces and the player is not commanding it. An axis not watched is reset to the design gain.</param>
    public void ObserveHold(Vec3 omega, bool watchX, bool watchY, bool watchZ, double deltaTime)
    {
        ObserveAxis(0, omega.X, watchX, deltaTime);
        ObserveAxis(1, omega.Y, watchY, deltaTime);
        ObserveAxis(2, omega.Z, watchZ, deltaTime);
    }

    private void ObserveAxis(int i, double rate, bool watch, double dt)
    {
        if (!watch || dt <= 0)
        {
            // Not watched (the player commands the axis, the surfaces are not most of its capacity for a moment): the detector starts again and the gain
            // is given back slowly, not at once: a share that dips for a step must not undo what the guard learned.
            _side[i] = 0; _peak[i] = 0; _prevPeak[i] = 0; _halfAge[i] = 0; _rings[i] = 0;
            if (dt <= 0)
            {
                _holdFactor[i] = 1.0; _holdCeiling[i] = 1.0; _sinceTrip[i] = 1e9;
            }
            else
            {
                var k = 1.0 - System.Math.Exp(-dt / 6.0);
                _holdFactor[i] += (1.0 - _holdFactor[i]) * k;
                _holdCeiling[i] += (1.0 - _holdCeiling[i]) * k;
            }
            return;
        }
        _sinceTrip[i] += dt;
        _halfAge[i] += dt;
        const double hysteresis = 0.0175;
        var a = System.Math.Abs(rate);
        if (a > _peak[i])
            _peak[i] = a;
        var side = rate > hysteresis ? 1 : rate < -hysteresis ? -1 : _side[i];
        if (side != _side[i])
        {
            if (_side[i] != 0)
            {
                // A half-cycle ended.
                var wrongLength = _halfAge[i] > 3.0 || _halfAge[i] < 0.08;
                if (wrongLength || _peak[i] < RingRateRadPerSec)
                    _rings[i] = 0;
                else if (_prevPeak[i] > 0 && _peak[i] >= 0.85 * _prevPeak[i])
                    _rings[i]++;
                else
                    _rings[i] = System.Math.Max(0, _rings[i] - 1);
                if (_rings[i] >= 2)
                {
                    _holdFactor[i] = System.Math.Max(HoldFactorMin, _holdFactor[i] * 0.6);
                    _holdCeiling[i] = _holdFactor[i];
                    _rings[i] = 0;
                    _sinceTrip[i] = 0;
                }
                _prevPeak[i] = _peak[i];
            }
            _side[i] = side;
            _peak[i] = 0;
            _halfAge[i] = 0;
        }
        if (_sinceTrip[i] > 2.0 && a < RingRateRadPerSec)
            _holdFactor[i] += (_holdCeiling[i] - _holdFactor[i]) * (1.0 - System.Math.Exp(-dt / 4.0));
        _holdCeiling[i] += (1.0 - _holdCeiling[i]) * (1.0 - System.Math.Exp(-dt / 60.0));
    }

    /// <summary>Plan 2093 (experiment): true while a released axis is still ramping its commanded rate down (the hold has not taken the axis back yet).</summary>
    public bool Releasing => _rate[0] != 0 || _rate[1] != 0 || _rate[2] != 0;
}

/// <summary>
/// Plan 2093 (experiment switches for the follow-up measurements of proposal C, read once from the environment; all off by default, so the game is
/// unchanged; to be removed when C is decided):
/// <c>PERIAPSIS_X_HOLD_SEAT=1</c> seats the hold when the release ramp ends,
/// <c>PERIAPSIS_X_RELEASE_SHARE=&lt;0..1&gt;</c> brakes a release with that share of the craft's authority, <c>PERIAPSIS_X_GIMBAL_EXP=1</c> reads the response speed as
/// a first-order rate (1/s) instead of degrees per second (C); <c>PERIAPSIS_X_GIMBAL_RANGE_SCALE</c> and <c>PERIAPSIS_X_GIMBAL_SPEED</c> stand in for a config patch
/// on every gimbal in the in-process probe, which applies no patches (the hosted aerodynamics mod's patch is 1.5 and 15).
/// </summary>
public static class SteerExperiment
{
    private static double Number(string name, double fallback) =>
        double.TryParse(System.Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static bool On(string name) => System.Environment.GetEnvironmentVariable(name) == "1";

    public static readonly double GimbalRangeScale = Number("PERIAPSIS_X_GIMBAL_RANGE_SCALE", 1.0);
    public static readonly double GimbalSpeed = Number("PERIAPSIS_X_GIMBAL_SPEED", 0.0);
    public static readonly bool GimbalExponential = On("PERIAPSIS_X_GIMBAL_EXP");
    public static readonly bool HoldSeat = On("PERIAPSIS_X_HOLD_SEAT");
    public static readonly double ReleaseShare = Number("PERIAPSIS_X_RELEASE_SHARE", 0.0);
}
