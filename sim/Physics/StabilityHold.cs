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
    /// <summary>
    /// Threshold for considering an up hint degenerate (parallel to the forward direction).
    /// When the hint is within this angle of forward, vertical ascent can result in arbitrary
    /// roll from LookRotation's own fallback hint. Substitute the vessel's current up instead
    /// to hold pitch and yaw only (plan 023b, "Two degenerate cases").
    /// </summary>
    private const double DegenerateHintAngleRadians = 0.1;  // roughly 5.7 degrees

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
        Vec3? manoeuvreBurnDirection = null)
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
            return LookAt(targetForward, frame.RadialOut, vesselOrientation);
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
        Vec3 upHint;

        switch (mode)
        {
            case StabilityHoldMode.Prograde:
                forward = frame.Prograde;
                upHint = frame.RadialOut;
                break;

            case StabilityHoldMode.Retrograde:
                forward = frame.Retrograde;
                upHint = frame.RadialOut;
                break;

            case StabilityHoldMode.Normal:
                forward = frame.Normal;
                upHint = frame.RadialOut;
                break;

            case StabilityHoldMode.AntiNormal:
                forward = frame.AntiNormal;
                upHint = frame.RadialOut;
                break;

            case StabilityHoldMode.RadialOut:
                forward = frame.RadialOut;
                upHint = frame.Normal;
                break;

            case StabilityHoldMode.RadialIn:
                forward = frame.RadialIn;
                upHint = frame.Normal;
                break;

            default:
                return null;  // Should not reach here
        }

        return LookAt(forward, upHint, vesselOrientation);
    }

    /// <summary>
    /// Orientation that points the nose (body +Z) along <paramref name="direction"/> by the shortest
    /// rotation from <paramref name="vesselOrientation"/>, so the roll about the nose is unchanged.
    /// </summary>
    internal static Quat PointNoseAt(Vec3 direction, Quat vesselOrientation)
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

    private static Quat LookAt(Vec3 forward, Vec3 upHint, Quat vesselOrientation)
    {
        // Check for degenerate up hint: if the hint is nearly parallel to forward,
        // LookRotation's fallback would pick an arbitrary axis and roll would jump.
        // Substitute the vessel's current up to hold pitch and yaw only.
        var unitForward = forward.Normalized;
        if (IsParallel(upHint, unitForward))
        {
            // Hint is degenerate; hold the roll the craft already has by using its own up axis.
            upHint = vesselOrientation.Rotate(Vec3.UnitY);

            // Vessel up is perpendicular to the vessel's NOSE, not to the target direction, so it
            // can itself be parallel to the target — a craft asked to hold radial-out while lying
            // on its side. Fall back to the vessel's right axis, which cannot also be parallel to
            // the same direction (the two are orthogonal to each other).
            if (IsParallel(upHint, unitForward))
                upHint = vesselOrientation.Rotate(Vec3.UnitX);
        }

        return FlightControls.LookRotation(forward, upHint);
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is within <see cref="DegenerateHintAngleRadians"/> of
    /// parallel <i>or</i> antiparallel to <paramref name="unitForward"/> — either case collapses the
    /// cross product <see cref="FlightControls.LookRotation"/> builds its basis from.
    /// </summary>
    private static bool IsParallel(Vec3 candidate, Vec3 unitForward)
    {
        if (candidate.SqrMagnitude == 0)
            return true;

        var cosAngle = Vec3.Dot(candidate.Normalized, unitForward);
        return System.Math.Abs(cosAngle) > System.Math.Cos(DegenerateHintAngleRadians);
    }
}
