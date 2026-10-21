// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;

namespace Periapsis.Sim.Robotics;

/// <summary>A servo in flight (plan 432, robotics step 4): the player's settings and where the joint is now. <see cref="Coordinate"/> is the position the vessel's part poses are built at (degrees or metres).</summary>
/// <param name="Settings">The settings (launch values and what the part window or an action changed since).</param>
/// <param name="Coordinate">The joint position now, degrees or metres. The part poses of the moving side are at this coordinate.</param>
/// <param name="PowerCut">The auto-shift latch (<c>ModuleResourceAutoShiftState</c>): true while the pool ran below the shut-off level and has not yet reached the start-up level.</param>
/// <param name="Posed">The coordinate the vessel's part poses stand at when it differs from <paramref name="Coordinate"/> (a joint that moved by less than the pose tolerance since the parts were last posed); null when they agree.</param>
/// <param name="Rate">Plan 447, robotics step 5: the joint's rate now (degrees or metres per second), 0 for a servo that follows its command kinematically or holds.</param>
/// <param name="Command">Plan 447: where the rate-limited command to the joint's drive stands (degrees or metres); null when the drive has not run yet (it then starts from <paramref name="Coordinate"/>). The joint follows it through the drive's spring and damper, so under load it lags or sags.</param>
/// <param name="Overloaded">Plan 447: the joint's load went over its limit and it holds until the load falls; a latch so the overload is reported once.</param>
/// <param name="Omega">plan 458, robotics step 6: a rotor's spin now, rad/s, signed (positive turns right-handed about the rotor's axis). 0 for every other servo.</param>
/// <param name="Angle">plan 458: a rotor's spin angle, rad in [0, 2 pi): where its blades stand in their turn (the heads draw them there; the aero averages over a revolution and does not read it).</param>
/// <param name="PitchNow">plan 458: where a rotor's blade pitch has got to, as a share of the blades' control range (-1 to 1); null before it has run (it then starts at the commanded pitch).</param>
/// <param name="Kal">plan 459, robotics step 7: a KAL controller's program and play head (the record of a KAL part keeps them here, so a save, a split and a dock carry them like every servo record); null for every servo and rotor.</param>
public readonly record struct ServoState(RoboticSettings Settings, double Coordinate, bool PowerCut = false, double? Posed = null, double Rate = 0.0, double? Command = null, bool Overloaded = false,
    double Omega = 0.0, double Angle = 0.0, double? PitchNow = null, KalState? Kal = null)
{
    /// <summary>The coordinate the part poses stand at.</summary>
    public double PosedCoordinate => Posed ?? Coordinate;
}

/// <summary>What one step did to a servo.</summary>
/// <param name="Coordinate">The coordinate after the step.</param>
/// <param name="Moving">The coordinate changed this step.</param>
/// <param name="Speed">The rate the coordinate changed at (units per second, never negative), 0 when it did not move.</param>
/// <param name="PowerCut">The auto-shift latch after the step.</param>
public readonly record struct ServoStepResult(double Coordinate, bool Moving, double Speed, bool PowerCut);

/// <summary>
/// The motion law of a kinematic servo (plan 432, robotics step 4) and the rules around it, all pure. The coordinate follows its target at the set speed, in closed form: it moves by at most speed times
/// the step, stops exactly on the target, never overshoots. A locked servo, one with its motor off and one whose power is cut do not move. Every number marked <c>[H]</c> is a named constant here, so an owner
/// observation changes one place.
/// </summary>
public static class ServoMotion
{
    /// <summary><c>[H]</c> The speed a servo takes when the player has not set one: this share of the config's largest traverse speed.</summary>
    public const double DefaultSpeedFraction = 0.5;

    /// <summary><c>[H]</c> One increment action moves the target by this share of the soft travel when the player has set no step.</summary>
    public const double DefaultIncrementFraction = 1.0 / 12.0;

    /// <summary><c>[H]</c> The pose tolerance: a coordinate that moved by less than this (degrees, or metres for a piston) since the parts were last posed does not re-pose them (roadmap section 3, step 4).</summary>
    public const double PoseToleranceAngle = 1e-4 * 180.0 / System.Math.PI;

    public const double PoseToleranceLength = 1e-5;

    /// <summary>The pose tolerance of <paramref name="spec"/>'s unit.</summary>
    public static double PoseTolerance(RoboticServoSpec spec) => spec.IsLinear ? PoseToleranceLength : PoseToleranceAngle;

    /// <summary>The soft limits the servo keeps to: the player's, else the config's, kept inside the hard limits and ordered.</summary>
    public static (double Min, double Max) SoftLimits(RoboticServoSpec spec, RoboticSettings settings)
    {
        var hardMin = spec.HardMin ?? double.NegativeInfinity;
        var hardMax = spec.HardMax ?? double.PositiveInfinity;
        var min = System.Math.Clamp(settings.SoftMin ?? spec.SoftMin ?? hardMin, hardMin, hardMax);
        var max = System.Math.Clamp(settings.SoftMax ?? spec.SoftMax ?? hardMax, hardMin, hardMax);
        return min <= max ? (min, max) : (max, min);
    }

    /// <summary>The target the player set (the config's when none), before inversion and the soft limits.</summary>
    public static double RawTarget(RoboticServoSpec spec, RoboticSettings settings) => settings.Target ?? spec.DefaultTarget;

    /// <summary>The position the servo moves toward: the set target, mirrored inside the soft travel when inverted <c>[H]</c> (for symmetric limits that is the sign flip), kept inside the soft limits.</summary>
    public static double EffectiveTarget(RoboticServoSpec spec, RoboticSettings settings)
    {
        var (min, max) = SoftLimits(spec, settings);
        var target = System.Math.Clamp(RawTarget(spec, settings), min, max);
        return settings.Inverted ? min + max - target : target;
    }

    /// <summary>The traverse speed in effect: the player's, else <see cref="DefaultSpeedFraction"/> of the largest, clamped to the config's limits.</summary>
    public static double Speed(RoboticServoSpec spec, RoboticSettings settings)
    {
        var speed = settings.Speed ?? spec.TraverseMax * DefaultSpeedFraction;
        return System.Math.Clamp(speed, spec.TraverseMin, System.Math.Max(spec.TraverseMin, spec.TraverseMax));
    }

    /// <summary>The step one increment action takes: the player's, else <see cref="DefaultIncrementFraction"/> of the soft travel.</summary>
    public static double IncrementStep(RoboticServoSpec spec, RoboticSettings settings)
    {
        if (settings.Increment is { } own && own > 0)
            return own;
        var (min, max) = SoftLimits(spec, settings);
        return (max - min) * DefaultIncrementFraction;
    }

    /// <summary>The settings after one increment (<paramref name="direction"/> +1) or decrement (-1): the target moves by the step and stays inside the soft limits.</summary>
    public static RoboticSettings Nudge(RoboticServoSpec spec, RoboticSettings settings, int direction)
    {
        var (min, max) = SoftLimits(spec, settings);
        var target = System.Math.Clamp(RawTarget(spec, settings) + System.Math.Sign(direction) * IncrementStep(spec, settings), min, max);
        return settings with { Target = target };
    }

    /// <summary>
    /// The auto-shift latch after looking at the pool (<c>ModuleResourceAutoShiftState</c>, <c>[P]</c> from the names): cut when the pool fraction is at or below the shut-off level, released again once it is at or
    /// above the start-up level. A part with no rule, and a vessel with no charge storage (<paramref name="poolFraction"/> null: not judged, as the reaction wheels are), is never cut.
    /// </summary>
    public static bool NextPowerCut(AutoShiftSpec? rule, bool cut, double? poolFraction)
    {
        if (rule is null || poolFraction is not { } fraction)
            return false;
        var off = rule.UsesPercent ? rule.ShutOffPercent / 100.0 : 0.0;
        var on = rule.UsesPercent ? rule.StartUpPercent / 100.0 : 0.0;
        if (fraction <= off + 1e-12)
            return true;
        if (cut && fraction >= on - 1e-12)
            return false;
        return cut;
    }

    /// <summary>
    /// One step of <paramref name="dt"/> seconds. Moves toward <see cref="EffectiveTarget"/> by at most <see cref="Speed"/> times <paramref name="dt"/> unless the servo is locked, its motor is off or its power is cut; a coordinate
    /// outside the hard limits is brought back inside them at once. A rotor does not move here (its spin is robotics step 6).
    /// </summary>
    /// <param name="poolFraction">The vessel's charge as a fraction of its capacity, or null with no storage.</param>
    public static ServoStepResult Step(RoboticServoSpec spec, ServoState state, double dt, double? poolFraction, AutoShiftSpec? rule)
    {
        var cut = NextPowerCut(rule, state.PowerCut, poolFraction);
        var coordinate = state.Coordinate;
        if (!spec.IsPositionServo || dt <= 0 || state.Settings.Locked || !state.Settings.MotorOn || cut)
            return new ServoStepResult(coordinate, false, 0.0, cut);
        var target = EffectiveTarget(spec, state.Settings);
        var gap = target - coordinate;
        if (System.Math.Abs(gap) < 1e-12)
            return new ServoStepResult(coordinate, false, 0.0, cut);
        var maxMove = Speed(spec, state.Settings) * dt;
        var move = System.Math.Abs(gap) <= maxMove ? gap : System.Math.Sign(gap) * maxMove;
        var next = coordinate + move;
        return new ServoStepResult(next, true, System.Math.Abs(move) / dt, cut);
    }

    /// <summary>
    /// The EC per second a servo draws at <paramref name="speed"/>: zero when it does not move (a held servo draws nothing <c>[H]</c>, roadmap observation 4), else the config's rate scaled by speed over the reference
    /// speed (<see cref="RoboticServoSpec.ElectricChargeRate"/>).
    /// </summary>
    public static double ElectricChargeRate(RoboticServoSpec spec, double speed) => speed > 0 ? spec.ElectricChargeRate(speed) : 0.0;

    /// <summary>The coordinate as a fraction of the hard travel, 0 to 1 (plan 396's drag-cube label <c>0</c>, <c>50</c>, <c>100</c>); 0 when the part has no travel.</summary>
    public static double TravelFraction(RoboticServoSpec spec, double coordinate)
    {
        if (spec.HardMin is not { } min || spec.HardMax is not { } max || max - min <= 1e-9)
            return 0.0;
        return System.Math.Clamp((coordinate - min) / (max - min), 0.0, 1.0);
    }

    /// <summary>
    /// The state a freshly placed or loaded servo starts from: the settings and the coordinate the craft's part poses are at, which is where the editor left them, the effective target (a rotor: its rpm target, not a
    /// position).
    /// </summary>
    public static ServoState Initial(RoboticServoSpec spec, RoboticSettings? settings)
    {
        var s = settings ?? new RoboticSettings();
        return new ServoState(s, spec.IsPositionServo ? EffectiveTarget(spec, s) : RawTarget(spec, s));
    }
}
