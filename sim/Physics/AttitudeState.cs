// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Rotational state for a vessel: orientation plus angular velocity. Immutable.
/// </summary>
/// <remarks>
/// <see cref="AngularVelocity"/> is expressed in <b>body frame</b> (the frame
/// <see cref="Orientation"/> itself rotates: <c>Orientation.Rotate(v)</c> maps a body-frame
/// vector <c>v</c> into world/parent frame), not world frame. This mirrors the convention
/// <see cref="FlightControls.Integrate"/> already uses for its own rate integration: it forms
/// <c>Quat.FromAxisAngle(omega, angle)</c> from the commanded body rates and composes it as
/// <c>controls.Attitude * dq</c> — post-multiplying the current orientation by a delta expressed
/// in the body's own (not world) frame. <see cref="Integrate"/> below follows the same pattern so
/// that a control-torque contribution (Block 4, proportional to commanded body rates) and an
/// aerodynamic-torque contribution (computed in the part's own body-relative frame, Block 3) can
/// both accumulate directly into this one <see cref="AngularVelocity"/> without an extra
/// world/body conversion at the point they're combined.
/// </remarks>
public readonly record struct AttitudeState(Quat Orientation, Vec3 AngularVelocity)
{
    /// <summary>
    /// Advance <paramref name="state"/> by <paramref name="deltaTime"/> under a constant net
    /// torque and a scalar moment of inertia (see <see cref="MomentOfInertia"/> — a point-mass
    /// approximation, not a full inertia tensor, so this division is scalar/uniform across axes,
    /// not per-axis).
    /// </summary>
    /// <remarks>
    /// <c>AngularVelocity</c> updates first (<c>+= (netTorque / momentOfInertia) * deltaTime</c>),
    /// then <c>Orientation</c> advances by the standard quaternion derivative built from the
    /// *updated* angular velocity: <c>Quat.FromAxisAngle(angularVelocity direction, |angularVelocity|
    /// * deltaTime)</c> composed as <c>Orientation * dq</c> (body-frame delta, same order
    /// <see cref="FlightControls.Integrate"/> uses), normalized afterward.
    /// </remarks>
    public static AttitudeState Integrate(
        AttitudeState state, Vec3 netTorque, double momentOfInertia, double deltaTime)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (momentOfInertia <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(momentOfInertia), "Moment of inertia must be positive.");

        if (deltaTime == 0)
            return state;

        var angularVelocity = state.AngularVelocity + (netTorque / momentOfInertia) * deltaTime;

        var angle = angularVelocity.Magnitude * deltaTime;
        if (angle == 0)
            return state with { AngularVelocity = angularVelocity };

        var dq = Quat.FromAxisAngle(angularVelocity, angle);
        var orientation = (state.Orientation * dq).Normalized;
        return new AttitudeState(orientation, angularVelocity);
    }
}
