// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Outcome of resolving a vessel contact against an obstacle (plan 042).
/// </summary>
public enum ObstacleContactOutcome
{
    /// <summary>No contact occurred, or the vessel was separating. State is unchanged.</summary>
    None,

    /// <summary>Contact resolved: vessel resting against the surface (below crash threshold).</summary>
    Resting,

    /// <summary>Contact resolved: vessel destroyed (closing speed exceeded crash threshold).</summary>
    Crashed,
}

/// <summary>
/// A contact between the vessel and an obstacle, all in body-fixed (rotating) sim metres.
/// The contact normal points <em>out of</em> the obstacle surface (into the vessel).
/// </summary>
/// <param name="PointBodyFixed">Contact point in body-fixed sim coordinates (metres).</param>
/// <param name="NormalBodyFixed">
/// Unit contact normal in body-fixed sim coordinates, pointing <em>out of</em> the obstacle.
/// </param>
/// <param name="OverlapDepth">
/// Penetration depth in metres — how far the vessel sphere centre is inside the obstacle
/// surface along the normal. Always non-negative when a contact is reported.
/// </param>
/// <param name="PartInstanceId">
/// Part instance id of the vessel sphere that produced this contact (plan 062). Null when
/// the contact came from the bounding-sphere level or the probe did not report a part.
/// </param>
public readonly record struct ObstacleContact(
    Vec3 PointBodyFixed,
    Vec3 NormalBodyFixed,
    double OverlapDepth,
    string? PartInstanceId = null);

/// <summary>
/// Pure response maths for vessel-obstacle contact (plan 042 Block 2).
/// No Unity references; unit-testable in isolation.
/// </summary>
public static class ObstacleContactResolution
{
    /// <summary>
    /// Resolve a contact between the vessel and an infinite-mass obstacle.
    /// Returns the corrected state and a classification.
    /// </summary>
    /// <param name="state">Vessel physics state (inertial frame, but position/velocity are
    /// treated as body-fixed for the duration of this call — the caller is responsible for
    /// frame conversion at the seam).</param>
    /// <param name="contact">The contact record (body-fixed metres).</param>
    /// <param name="crashThreshold">Closing speed above which the vessel is destroyed.
    /// Pass <c>DemoFreePlaySession.LandSpeedThresholdMetresPerSecond</c>.</param>
    /// <param name="localUp">Local "up" direction at the contact point (body-fixed), used to
    /// decide whether a sub-crash contact is a resting touchdown or a wall slide.</param>
    /// <param name="upTolerance">Cosine of the maximum angle between the contact normal and
    /// local up for a contact to count as a resting touchdown. Default ~30° (cos 30° ≈ 0.866).</param>
    /// <returns>The corrected state and outcome classification.</returns>
    public static (PhysicsState State, ObstacleContactOutcome Outcome) Resolve(
        PhysicsState state,
        ObstacleContact contact,
        double crashThreshold,
        Vec3 localUp,
        double upTolerance = 0.866)
    {
        var n = contact.NormalBodyFixed;
        if (n.Magnitude < 1e-12)
            return (state, ObstacleContactOutcome.None);

        n = n.Normalized;

        // Closing speed along the normal: positive means into the obstacle.
        var closingSpeed = -Vec3.Dot(state.Velocity, n);

        // Always push out positionally if there's overlap — even if the vessel is stationary
        // or separating. A vessel trapped inside geometry must be freed.
        var correctedPosition = state.Position;
        if (contact.OverlapDepth > 0)
            correctedPosition = state.Position + n * contact.OverlapDepth;

        // Velocity correction: only if moving into the obstacle.
        // Remove the normal component (stop moving into the wall).
        // A heavy rocket hitting an immovable building should stop, not bounce.
        var correctedVelocity = state.Velocity;
        if (closingSpeed > 0)
        {
            var vDotN = Vec3.Dot(state.Velocity, n);
            var vNormal = n * vDotN;
            var vTangent = state.Velocity - vNormal;
            correctedVelocity = vTangent;
        }

        // If no correction was needed, return early.
        var posDelta = correctedPosition - state.Position;
        var velDelta = correctedVelocity - state.Velocity;
        if (posDelta.SqrMagnitude < 1e-18 && velDelta.SqrMagnitude < 1e-18)
            return (state, ObstacleContactOutcome.None);

        var correctedState = state with
        {
            Position = correctedPosition,
            Velocity = correctedVelocity,
        };

        // Classification: closing speed along the normal determines crash vs rest.
        // If not moving into the obstacle, it's always resting (just positional correction).
        if (closingSpeed > crashThreshold)
            return (correctedState, ObstacleContactOutcome.Crashed);

        // Below crash threshold: resting if the normal is close to local up (a surface),
        // otherwise still resting (a wall slide is also "resting" — the craft stops moving
        // into the surface but keeps tangential velocity).
        var normalDotUp = Vec3.Dot(n, localUp);
        if (normalDotUp >= upTolerance)
            return (correctedState, ObstacleContactOutcome.Resting);

        // Wall contact: still resting, just not a "landing".
        return (correctedState, ObstacleContactOutcome.Resting);
    }
}
