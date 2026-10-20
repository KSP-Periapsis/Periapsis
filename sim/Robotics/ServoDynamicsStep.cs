// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Robotics;

/// <summary>Everything one servo's dynamic step needs from its surroundings (plan 447, robotics step 5), gathered by the session.</summary>
/// <param name="Spec">The servo's config.</param>
/// <param name="Link">The link below the servo: mass properties about the pivot, assembly frame.</param>
/// <param name="Axis">The joint axis, unit, assembly frame.</param>
/// <param name="SpecificForce">The vessel's specific force (acceleration without gravity) in the assembly frame, m/s^2: what loads a joint (<see cref="LinkMass.CoordinateLoad"/>).</param>
/// <param name="MomentumBasis">The angular momentum of the link's motion about the vessel's centre of mass per unit rate, assembly frame (<see cref="LinkMass.MomentumBasis"/>).</param>
/// <param name="VesselInertia">The vessel's scalar inertia when its base is free to turn (the reduced inertia then follows), 0 when the ground holds it.</param>
/// <param name="PoolFraction">The charge pool as a fraction of its capacity, or null with no storage.</param>
/// <param name="Rule">The auto-shift rule of the part, or null.</param>
/// <param name="Locked">The rig holds the joint rigid (a loop): no equation.</param>
/// <param name="ForceLimit">The joint's limit for force in newtons (breaking force times the joint factor), 0 for none.</param>
/// <param name="TorqueLimit">The joint's limit for torque in newton metres, 0 for none.</param>
public readonly record struct ServoDynamicsContext(
    RoboticServoSpec Spec,
    LinkMass Link,
    Vec3 Axis,
    Vec3 SpecificForce,
    Vec3 MomentumBasis,
    double VesselInertia,
    double? PoolFraction,
    AutoShiftSpec? Rule,
    bool Locked,
    double ForceLimit,
    double TorqueLimit);

/// <summary>What one dynamic step of a servo did.</summary>
/// <param name="State">The servo after the step (coordinate, rate, command, latches).</param>
/// <param name="Speed">The speed the joint ran at (the larger of the command's ramp and the joint's own rate), for the charge draw: units per second, never negative.</param>
/// <param name="Force">The force the joint carries, newtons.</param>
/// <param name="Torque">The torque the joint carries about its pivot, newton metres.</param>
/// <param name="Ratio">The share of the joint's limit that load uses, 0 when it has none.</param>
/// <param name="NewOverload">The load went over the limit this step and the joint was not already latched.</param>
/// <param name="Released">The joint was latched and the load has fallen under the release level.</param>
/// <param name="Saturated">The motor reached its output limit.</param>
/// <param name="StopImpulse">The hard stop's impulse on the link (N m s or N s), 0 when none.</param>
public readonly record struct ServoDynamicsResult(
    ServoState State,
    double Speed,
    double Force,
    double Torque,
    double Ratio,
    bool NewOverload,
    bool Released,
    bool Saturated,
    double StopImpulse);

/// <summary>
/// One servo's dynamic step (plan 447, robotics step 5): the pure function the session runs for every joint of the vessel in a fixed order. The command follows the target at the set speed (the kinematic law of step 4,
/// so a servo with nothing to carry behaves as before up to its drive's lag); the joint follows the command through its spring and damper with the motor limit, the load of the vessel's acceleration field on the link
/// and the hard stops (<see cref="JointDynamics"/>), against the reduced inertia of a free base. A locked servo, a motor that is off, a cut power supply and an overloaded joint hold the coordinate (a brake <c>[H]</c>) but
/// still report the load. No state outside its arguments: the same inputs give the same bits, which is what a save and resume must reproduce.
/// </summary>
public static class ServoDynamicsStep
{
    /// <summary>A rate under this (degrees or metres per second) with a move under <see cref="SettledMove"/> in the step is a joint at rest.</summary>
    public const double SettledRate = 1e-10;

    public const double SettledMove = 1e-11;

    /// <summary>One step of <paramref name="dt"/> seconds.</summary>
    public static ServoDynamicsResult Advance(ServoState state, in ServoDynamicsContext ctx, double dt)
    {
        var spec = ctx.Spec;
        var linear = spec.IsLinear;
        var cut = ServoMotion.NextPowerCut(ctx.Rule, state.PowerCut, ctx.PoolFraction);
        var hold = ctx.Locked || state.Settings.Locked || !state.Settings.MotorOn || cut || state.Overloaded;
        var unit = linear ? 1.0 : System.Math.PI / 180.0;

        var coordinate = state.Coordinate;
        var rate = state.Rate;
        double? command = null;
        var speed = 0.0;
        var saturated = false;
        var stop = 0.0;
        var acceleration = 0.0;

        if (dt > 0 && !hold)
        {
            var cmd0 = state.Command ?? state.Coordinate;
            var ramp = ServoMotion.Step(spec, state with { Coordinate = cmd0, PowerCut = cut }, dt, ctx.PoolFraction, null);
            command = ramp.Coordinate;
            speed = ramp.Speed;

            var load = ctx.Link.CoordinateLoad(ctx.Axis, linear, ctx.SpecificForce);
            var inertia = ctx.Link.CoordinateInertia(ctx.Axis, linear);
            if (ctx.VesselInertia > 0)
            {
                var b = ctx.MomentumBasis.Magnitude;
                inertia = System.Math.Max(inertia - b * b / ctx.VesselInertia, inertia * JointConstants.MinReducedInertiaShare);
            }
            var drive = JointDynamics.DriveOf(spec, state.Settings);
            var lower = (spec.HardMin ?? double.NegativeInfinity) * unit;
            var upper = (spec.HardMax ?? double.PositiveInfinity) * unit;
            var step = JointDynamics.Step(coordinate * unit, rate * unit, command.Value * unit, inertia, load, drive, lower, upper, dt);
            acceleration = (step.Rate - rate * unit) / dt;
            var newCoordinate = step.Coordinate / unit;
            var newRate = step.Rate / unit;
            // A joint that has come to rest keeps its exact value: the unit conversion and the closed form otherwise leave it a last-digit different every step (state churn, and a pose that never rests).
            if (System.Math.Abs(newRate) < SettledRate && System.Math.Abs(newCoordinate - coordinate) < SettledMove && System.Math.Abs(rate) < SettledRate)
            {
                newCoordinate = coordinate;
                newRate = 0.0;
            }
            coordinate = newCoordinate;
            rate = newRate;
            saturated = step.Saturated;
            stop = step.StopImpulse;
            speed = System.Math.Max(speed, System.Math.Abs(rate));
        }
        else if (hold)
        {
            // A held joint stops where it is (a lock mid-swing stops the link at once; the base takes the momentum through the vessel's conservation).
            rate = 0.0;
        }

        // The load the joint carries after the step (at the pose the step started from).
        var q = rate * unit;
        var force = ctx.Link.ReactionForce(ctx.Axis, linear, ctx.SpecificForce, q, acceleration).Magnitude;
        var torque = ctx.Link.ReactionTorque(ctx.Axis, linear, ctx.SpecificForce, q, acceleration).Magnitude;
        var ratio = JointDynamics.LoadRatio(force, torque, ctx.ForceLimit, ctx.TorqueLimit);
        var overloaded = state.Overloaded;
        var newOverload = false;
        var released = false;
        if (!overloaded && ratio > 1.0)
        {
            overloaded = true;
            newOverload = true;
        }
        else if (overloaded && ratio < JointConstants.OverloadReleaseRatio)
        {
            overloaded = false;
            released = true;
        }

        var next = state with { Coordinate = coordinate, Rate = rate, Command = command, PowerCut = cut, Overloaded = overloaded };
        return new ServoDynamicsResult(next, speed, force, torque, ratio, newOverload, released, saturated, stop);
    }
}
