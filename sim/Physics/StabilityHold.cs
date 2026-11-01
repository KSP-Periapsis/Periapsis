// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Pure mode-to-quaternion resolver for stability assist hold targets.
/// Given a mode, a NavReferenceFrame, and the vessel's current orientation, either produce
/// a world-frame hold quaternion or decline (return null).
/// No state, no side effects.
/// </summary>
public static class StabilityHold
{
    // The prograde/retrograde speed gate is NOT a constant here, and that is deliberate. The first
    // implementation tested `frame.Prograde.SqrMagnitude` against a 0.1 m/s threshold — dead code,
    // because every vector on NavReferenceFrame is normalised, so that magnitude is always exactly
    // 1 and the branch could never fire. A craft on the pad would have been slewed toward the
    // normalised direction of its own rounding error. The speed has to be tested before
    // normalisation, which is upstream of this type, so it arrives as a parameter:
    // NavReference.ProgradeDefined.

    /// <summary>
    /// Try to resolve a hold quaternion from the current mode, frame, and vessel orientation.
    /// Declines (returns null) for:
    /// - <see cref="StabilityHoldMode.Current"/> (position-based, not directional)
    /// - Reserved modes without a supplied vector (
    ///   <see cref="StabilityHoldMode.Target"/> / <see cref="StabilityHoldMode.AntiTarget"/> when
    ///   <paramref name="targetWorldDirection"/> is null, or
    ///   <see cref="StabilityHoldMode.Manoeuvre"/> when
    ///   <paramref name="manoeuvreBurnDirection"/> is null)
    /// - Any orbital mode when <paramref name="orbitalBasisDefined"/> is false (undefined basis)
    /// - Prograde/Retrograde when the speed frame is degenerate (velocity near zero)
    /// </summary>
    /// <param name="mode">The requested hold mode.</param>
    /// <param name="frame">The navball frame containing marker vectors.</param>
    /// <param name="orbitalBasisDefined">True when the orbital basis (r × v) is well-defined; false on a radial trajectory or at zero velocity. From <see cref="NavReference.OrbitalBasisDefined"/>.</param>
    /// <param name="progradeDefined">
    /// True when the velocity prograde is derived from is a real speed rather than numerical noise.
    /// From <see cref="NavReference.ProgradeDefined"/>, which must be evaluated before the vector is
    /// normalised — see the note above on why this cannot be recovered from <paramref name="frame"/>.
    /// </param>
    /// <param name="vesselOrientation">The vessel's current attitude in the same inertial frame as <paramref name="frame"/>'s vectors.</param>
    /// <param name="targetWorldDirection">Inertial direction to a target vessel (for Target/AntiTarget modes).</param>
    /// <param name="manoeuvreBurnDirection">
    /// Inertial direction of the manoeuvre burn (for <see cref="StabilityHoldMode.Manoeuvre"/>).
    /// Supplied by the session from <c>BurnExecution.RemainingInertial</c> during an active burn,
    /// or from the node's local-frame Δv converted via <c>OrbitalBasis</c> when no burn is active.
    /// </param>
    /// <returns>A world-frame hold quaternion, or null if the mode cannot be resolved this frame.</returns>
    public static Quat? TryResolve(
        StabilityHoldMode mode,
        NavReferenceFrame frame,
        bool orbitalBasisDefined,
        bool progradeDefined,
        Quat vesselOrientation,
        Vec3? targetWorldDirection = null,
        Vec3? manoeuvreBurnDirection = null,
        double surfaceSpeed = double.NaN,
        bool landingBlend = false)
    {
        // Modes that never produce a hold.
        if (mode == StabilityHoldMode.Current)
            return null;  // Positional hold is handled by the session's own bookkeeping

        if (mode == StabilityHoldMode.Manoeuvre)
        {
            if (manoeuvreBurnDirection is not { } burnDir || burnDir.SqrMagnitude < 1e-18)
                return null;
            // Move the nose only. A burn direction fixes pitch and yaw, not roll, so take the
            // shortest arc from where the nose points now and leave roll alone; building a full
            // look-rotation against radial-out forced the craft to roll round to a specific up
            // direction as well, which is rotation with no purpose for a burn.
            return PointNoseAt(burnDir, vesselOrientation);
        }

        if (mode == StabilityHoldMode.Target || mode == StabilityHoldMode.AntiTarget)
        {
            if (targetWorldDirection is not { } targetDir || targetDir.SqrMagnitude < 1e-18)
                return null;
            var targetForward = mode == StabilityHoldMode.AntiTarget ? targetDir * -1.0 : targetDir;
            return PointNoseAt(targetForward, vesselOrientation);
        }

        // Plan 386: the local vertical needs only a position.
        if (mode == StabilityHoldMode.Up)
            return PointNoseAt(frame.RadialOut, vesselOrientation);

        // Plan 386: a surface retrograde hold swings to the local vertical as the speed falls toward touchdown (the retrograde of a near-zero velocity is noise).
        if (mode == StabilityHoldMode.Retrograde && landingBlend && !double.IsNaN(surfaceSpeed))
        {
            var toUp = LandingUpBlend(surfaceSpeed);
            if (toUp >= 1.0 || !progradeDefined)
                return PointNoseAt(frame.RadialOut, vesselOrientation);
            if (toUp > 0.0)
                return PointNoseAt(BlendDirections(frame.Retrograde, frame.RadialOut, toUp), vesselOrientation);
        }

        // Orbital modes require a defined orbital basis.
        var isOrbitalMode = mode == StabilityHoldMode.Normal || mode == StabilityHoldMode.AntiNormal ||
                            mode == StabilityHoldMode.RadialOut || mode == StabilityHoldMode.RadialIn;

        if (isOrbitalMode && !orbitalBasisDefined)
            return null;  // Orbital basis undefined (on pad, radial trajectory, or zero velocity)

        // Prograde and retrograde need a real speed to point along.
        if ((mode == StabilityHoldMode.Prograde || mode == StabilityHoldMode.Retrograde) && !progradeDefined)
            return null;  // Parked, or drifting at rounding-error speed; there is no "forward" yet

        // Build the quaternion using the forward/up-hint table from the plan.
        Vec3 forward;

        switch (mode)
        {
            case StabilityHoldMode.Prograde:
                forward = frame.Prograde;
                break;

            case StabilityHoldMode.Retrograde:
                forward = frame.Retrograde;
                break;

            case StabilityHoldMode.Normal:
                forward = frame.Normal;
                break;

            case StabilityHoldMode.AntiNormal:
                forward = frame.AntiNormal;
                break;

            case StabilityHoldMode.RadialOut:
                forward = frame.RadialOut;
                break;

            case StabilityHoldMode.RadialIn:
                forward = frame.RadialIn;
                break;

            default:
                return null;  // Should not reach here
        }

        // Plan 386: every direction mode moves the nose only. The roll about the nose stays where it is (damped, and the player's roll keys still turn it), so a
        // hold never turns the solar panels away from the sun.
        return PointNoseAt(forward, vesselOrientation);
    }

    /// <summary>The most a target hold leads the line of sight (degrees), so a target a few metres away does not swing the aim wildly.</summary>
    public const double MaxTargetLeadDegrees = 30.0;

    /// <summary>
    /// The unit direction to a target <paramref name="leadSeconds"/> ahead along its relative motion: the position <paramref name="relativePosition"/>
    /// plus the tangential part of <paramref name="relativeVelocity"/> times the lead, turned by at most <see cref="MaxTargetLeadDegrees"/>.
    /// Only the sideways motion is used; closing speed moves no line of sight.
    /// </summary>
    public static Vec3 LeadTargetDirection(Vec3 relativePosition, Vec3 relativeVelocity, double leadSeconds)
    {
        var direction = relativePosition.Normalized;
        var tangential = relativeVelocity - direction * Vec3.Dot(relativeVelocity, direction);
        var lead = tangential * leadSeconds;
        var distance = relativePosition.Magnitude;
        var maxLead = distance * System.Math.Tan(MaxTargetLeadDegrees * System.Math.PI / 180.0);
        if (lead.Magnitude > maxLead)
            lead = lead.Normalized * maxLead;
        return (relativePosition + lead).Normalized;
    }

    /// <summary>Surface speed (m/s) under which a surface retrograde hold is fully the local vertical (plan 386).</summary>
    public const double LandingUpFullSpeed = 1.0;

    /// <summary>Surface speed (m/s) above which a surface retrograde hold is fully retrograde (plan 386).</summary>
    public const double LandingUpFreeSpeed = 3.0;

    /// <summary>How much of the local vertical a surface retrograde hold takes at this speed: 1 at or under <see cref="LandingUpFullSpeed"/>, 0 at or over <see cref="LandingUpFreeSpeed"/>, smooth between.</summary>
    public static double LandingUpBlend(double surfaceSpeed)
    {
        var t = System.Math.Clamp((LandingUpFreeSpeed - surfaceSpeed) / (LandingUpFreeSpeed - LandingUpFullSpeed), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>The unit direction a fraction <paramref name="weight"/> of the way from <paramref name="from"/> to <paramref name="to"/> (spherical; <paramref name="to"/> when they are opposite).</summary>
    internal static Vec3 BlendDirections(Vec3 from, Vec3 to, double weight)
    {
        var a = from.Normalized;
        var b = to.Normalized;
        var dot = System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0);
        if (dot < -1.0 + 1e-9)
            return b;
        var angle = System.Math.Acos(dot);
        if (angle < 1e-9)
            return b;
        var s = System.Math.Sin(angle);
        return (a * (System.Math.Sin((1.0 - weight) * angle) / s) + b * (System.Math.Sin(weight * angle) / s)).Normalized;
    }

    /// <summary>
    /// Orientation that points the nose (body +Z) along <paramref name="direction"/> by the shortest
    /// rotation from <paramref name="vesselOrientation"/>, so the roll about the nose is unchanged.
    /// </summary>
    public static Quat PointNoseAt(Vec3 direction, Quat vesselOrientation)
    {
        var target = direction.Normalized;
        var nose = vesselOrientation.Rotate(Vec3.UnitZ).Normalized;
        var dot = System.Math.Clamp(Vec3.Dot(nose, target), -1.0, 1.0);
        if (dot > 1.0 - 1e-12)
            return vesselOrientation;

        Vec3 axis;
        double angle;
        if (dot < -1.0 + 1e-12)
        {
            // Nose points exactly away: any axis perpendicular to it will do; use the craft's own up.
            axis = vesselOrientation.Rotate(Vec3.UnitY);
            angle = System.Math.PI;
        }
        else
        {
            axis = Vec3.Cross(nose, target).Normalized;
            angle = System.Math.Acos(dot);
        }

        return (Quat.FromAxisAngle(axis, angle) * vesselOrientation).Normalized;
    }
}
