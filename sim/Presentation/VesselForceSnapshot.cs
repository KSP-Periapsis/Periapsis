// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// A single force or torque vector from a vessel's physics step, with application point and magnitude.
/// Used to carry per-source force and torque components from sim to presentation (docs/plans/025-force-vector-overlay.md).
/// </summary>
public readonly struct VesselForceSnapshot
{
    /// <summary>
    /// Thrust FORCE in newtons, world frame (the step reports an acceleration; the session multiplies
    /// by vessel mass before populating this).
    /// Applied at the engine mount (vessel-body-frame position, CoM-relative).
    /// Zero when no thruster is active or firing.
    /// </summary>
    public Vec3 ThrustAcceleration { get; }

    /// <summary>
    /// Engine mount position where thrust is applied, in vessel body frame relative to centre of mass.
    /// Zero vector when no gimbal mounts are defined.
    /// </summary>
    public Vec3 ThrustApplicationPointBodyFrame { get; }

    /// <summary>
    /// Magnitude of thrust acceleration in newtons (derived from ThrustAcceleration for rendering).
    /// </summary>
    public double ThrustMagnitudeNewtons { get; }

    /// <summary>
    /// Aerodynamic drag force in newtons, world frame.
    /// Opposes the airflow direction. Zero in vacuum or at zero airspeed.
    /// </summary>
    public Vec3 DragForce { get; }

    /// <summary>
    /// Drag force application point (centre of pressure), in vessel body frame relative to centre of mass.
    /// Derived from net drag force and net drag torque via the relationship: torque = arm × force.
    /// Zero vector when no atmosphere or no airspeed.
    /// </summary>
    public Vec3 DragApplicationPointBodyFrame { get; }

    /// <summary>
    /// Magnitude of drag force in newtons (derived from DragForce for rendering).
    /// </summary>
    public double DragMagnitudeNewtons { get; }

    /// <summary>
    /// Aerodynamic lift force in newtons, world frame.
    /// Perpendicular to airflow, produced by lifting surfaces at angle of attack.
    /// Zero in vacuum, at zero airspeed, or with no lifting surfaces.
    /// </summary>
    public Vec3 LiftForce { get; }

    /// <summary>
    /// Lift force application point (centre of pressure), in vessel body frame relative to centre of mass.
    /// Derived from net lift force and net lift torque via the relationship: torque = arm × force.
    /// Zero vector when no lifting surfaces or no lift production.
    /// </summary>
    public Vec3 LiftApplicationPointBodyFrame { get; }

    /// <summary>
    /// Magnitude of lift force in newtons (derived from LiftForce for rendering).
    /// </summary>
    public double LiftMagnitudeNewtons { get; }

    /// <summary>
    /// Gravitational FORCE in newtons, world frame (recomputed from position and the body's mu, then
    /// multiplied by vessel mass — it is not captured from the step).
    /// Always applied at the centre of mass (no offset in body frame).
    /// Derived from vessel position and gravitational parameter (μ) of the dominant body.
    /// </summary>
    public Vec3 GravityForce { get; }

    /// <summary>
    /// Reaction-wheel (momentum wheel) control torque in N·m, body frame.
    /// Free moment, no application point (torques draw as axis arrows through CoM).
    /// Zero when no reaction wheels are active or available.
    /// </summary>
    public Vec3 ReactionWheelTorque { get; }

    /// <summary>
    /// Engine gimbal control torque in N·m, body frame.
    /// Produced by tilting the thrust vector within its gimbal cone.
    /// Free moment, no application point. Zero when no gimbal mounts are active.
    /// </summary>
    public Vec3 GimbalTorque { get; }

    /// <summary>
    /// RCS thruster control torque in N·m, body frame.
    /// Produced by differential RCS thruster firing. Free moment, no application point.
    /// Zero when RCS is disabled or no propellant available.
    /// </summary>
    public Vec3 RcsTorque { get; }

    public VesselForceSnapshot(
        Vec3 thrustAcceleration,
        Vec3 thrustApplicationPointBodyFrame,
        Vec3 dragForce,
        Vec3 dragApplicationPointBodyFrame,
        Vec3 liftForce,
        Vec3 liftApplicationPointBodyFrame,
        Vec3 gravityForce,
        Vec3 reactionWheelTorque,
        Vec3 gimbalTorque,
        Vec3 rcsTorque)
    {
        ThrustAcceleration = thrustAcceleration;
        ThrustApplicationPointBodyFrame = thrustApplicationPointBodyFrame;
        ThrustMagnitudeNewtons = thrustAcceleration.Magnitude;

        DragForce = dragForce;
        DragApplicationPointBodyFrame = dragApplicationPointBodyFrame;
        DragMagnitudeNewtons = dragForce.Magnitude;

        LiftForce = liftForce;
        LiftApplicationPointBodyFrame = liftApplicationPointBodyFrame;
        LiftMagnitudeNewtons = liftForce.Magnitude;

        GravityForce = gravityForce;

        ReactionWheelTorque = reactionWheelTorque;
        GimbalTorque = gimbalTorque;
        RcsTorque = rcsTorque;
    }

    /// <summary>
    /// Zero snapshot — all forces and torques are zero vectors.
    /// </summary>
    public static VesselForceSnapshot Zero => new(
        Vec3.Zero, Vec3.Zero,
        Vec3.Zero, Vec3.Zero,
        Vec3.Zero, Vec3.Zero,
        Vec3.Zero,
        Vec3.Zero, Vec3.Zero, Vec3.Zero);
}
