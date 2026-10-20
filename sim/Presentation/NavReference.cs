// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Navball frame + marker directions for one instant (plan 023a, Block 1).
/// Pure functions of the vessel's relative state and the active <see cref="FlightViewMode"/>:
/// no Unity types, no mutable state, no I/O. This is the source both <c>Navball</c> (023a Block 7)
/// and any headless test read.
/// </summary>
public static class NavReference
{
    /// <summary>
    /// Below this <c>|r × v|</c>, the orbital normal is undefined (radial trajectory or v ≈ 0) and
    /// <see cref="OrbitalBasis.FromState"/> would throw. Reuses <see cref="OrbitalBasis.DegenerateAngularMomentumEpsilon"/>
    /// rather than an independently chosen threshold, so "degenerate" means the same thing here as it
    /// does inside <see cref="OrbitalBasis"/>.
    /// </summary>
    public static double DegenerateAngularMomentumEpsilon => OrbitalBasis.DegenerateAngularMomentumEpsilon;

    /// <summary>
    /// True when the orbital basis (r × v) is well-defined for the given state vectors.
    /// Returns false when <see cref="OrbitalBasis.FromState"/> would throw: zero velocity or
    /// a radial trajectory where <c>|r × v|</c> is below the degeneracy threshold.
    /// </summary>
    public static bool OrbitalBasisDefined(Vec3 positionRelative, Vec3 velocityRelative) =>
        !IsDegenerate(positionRelative, velocityRelative);

    /// <summary>
    /// Speed below which the velocity that <see cref="Compute"/> derives prograde from is treated as
    /// numerical noise rather than a direction. A craft parked on the deck co-rotates with the
    /// surface, so its speed-frame velocity is ~1e-12 m/s and its *direction* is meaningless.
    /// </summary>
    public const double MinimumProgradeSpeedMetresPerSecond = 0.1;

    /// <summary>
    /// True when the prograde/retrograde markers for this view mode are derived from a real velocity
    /// rather than from numerical noise.
    /// <para>
    /// <b>Why this exists as its own predicate.</b> The prograde vector on
    /// <see cref="NavReferenceFrame"/> is always normalised, so its magnitude carries no information
    /// and a caller cannot tell a genuine direction from a normalised 1e-12 m/s residue. The first
    /// implementation of the hold resolver tried to gate on <c>frame.Prograde.SqrMagnitude</c> and
    /// was therefore dead code that could never fire — a craft on the pad would have been slewed
    /// toward the normalised direction of its own rounding error. The speed has to be tested
    /// <i>before</i> normalisation, which means here, next to the branch that chooses which velocity
    /// prograde comes from.
    /// </para>
    /// <para>
    /// The view-mode branch deliberately mirrors <see cref="Compute"/>'s: a second, independently
    /// written copy of "which velocity does this view use" is exactly how the marker and the hold
    /// would come to disagree.
    /// </para>
    /// </summary>
    public static bool ProgradeDefined(
        Vec3 positionRelative,
        Vec3 velocityRelative,
        FlightViewMode viewMode,
        double? bodyRotationPeriodSeconds,
        double minimumSpeedMetresPerSecond = MinimumProgradeSpeedMetresPerSecond,
        Vec3? targetRelativeVelocity = null) =>
        ProgradeSourceVelocity(positionRelative, velocityRelative, viewMode, bodyRotationPeriodSeconds, targetRelativeVelocity)
            .Magnitude >= MinimumSpeedFor(viewMode, targetRelativeVelocity, minimumSpeedMetresPerSecond);

    /// <summary>
    /// Plan 416: the speed under which the target-relative velocity is noise. Closing on a docking port is a fraction of a metre per second, so the 0.1 m/s of the orbit and surface frames
    /// would hide the markers exactly when they matter.
    /// </summary>
    public const double MinimumTargetSpeedMetresPerSecond = 0.005;

    private static double MinimumSpeedFor(FlightViewMode viewMode, Vec3? targetRelativeVelocity, double fallback) =>
        viewMode == FlightViewMode.Docking && targetRelativeVelocity.HasValue
            ? System.Math.Min(fallback, MinimumTargetSpeedMetresPerSecond)
            : fallback;

    /// <summary>The speed (m/s) prograde is derived from in this view mode: surface-relative in the surface views, inertial in the orbit views (plan 386).</summary>
    public static double ProgradeSpeed(
        Vec3 positionRelative, Vec3 velocityRelative, FlightViewMode viewMode, double? bodyRotationPeriodSeconds, Vec3? targetRelativeVelocity = null) =>
        ProgradeSourceVelocity(positionRelative, velocityRelative, viewMode, bodyRotationPeriodSeconds, targetRelativeVelocity).Magnitude;

    /// <summary>
    /// The velocity that prograde is derived from for this view mode: surface-relative in the surface
    /// frame when a rotation period is known, inertial otherwise. Single source of truth for both
    /// <see cref="Compute"/> and <see cref="ProgradeDefined"/>.
    /// </summary>
    private static Vec3 ProgradeSourceVelocity(
        Vec3 positionRelative,
        Vec3 velocityRelative,
        FlightViewMode viewMode,
        double? bodyRotationPeriodSeconds,
        Vec3? targetRelativeVelocity = null)
    {
        // Plan 416: the target view's prograde is the vessel's velocity relative to the target (the target's own velocity subtracted); with no target it is the orbit view's.
        if (viewMode == FlightViewMode.Docking && targetRelativeVelocity is { } relative)
            return relative;
        var useOrbitFrame = viewMode == FlightViewMode.Orbit || viewMode == FlightViewMode.Docking;
        if (useOrbitFrame || bodyRotationPeriodSeconds is not { } period)
            return velocityRelative;

        return velocityRelative - BodyFixedFrame.SurfaceVelocity(positionRelative, period);
    }

    /// <summary>
    /// Build the navball frame and marker set for one instant.
    /// </summary>
    /// <param name="positionRelative">
    /// Vessel position relative to the body centre, in the same inertial (Z-up, Z-polar) frame as
    /// <see cref="OrbitalBasis"/> and <see cref="BodyFixedFrame"/> — i.e. <c>StateVector.Position</c>
    /// from <c>DemoFreePlaySession</c>, not a body-fixed/rotated frame.
    /// </param>
    /// <param name="velocityRelative">Vessel velocity relative to the body centre, same frame as <paramref name="positionRelative"/>.</param>
    /// <param name="vesselOrientation">
    /// Vessel attitude in the same inertial frame as <paramref name="positionRelative"/>. Combined with
    /// <c>FlightControls</c>' body-axis convention (+Z forward, +Y up, +X right — see
    /// <c>sim/Physics/FlightControls.cs</c>) to produce the vessel-forward marker.
    /// </param>
    /// <param name="viewMode">
    /// The view whose frame the ball should be drawn in. <see cref="FlightViewMode.Auto"/> is treated as
    /// <see cref="FlightViewMode.Surface"/> here — in normal use <c>DemoFreePlaySession.EffectiveViewMode</c>
    /// already resolves Auto to Surface or Orbit before this method is called, but this method must not
    /// throw if handed Auto directly (e.g. a test, or a caller that forgot to resolve it).
    /// </param>
    /// <param name="targetRelativeVelocity">Plan 416: the vessel's velocity relative to the target (its own minus the target's, same frame); the Docking (target) view's prograde. Null without a target.</param>
    /// <param name="bodyRotationPeriodSeconds">
    /// Optional body rotation period in seconds. When provided in Surface/Auto view, prograde and retrograde
    /// are calculated from speed-frame velocity (inertial velocity minus the body's surface rotation).
    /// In Orbit/Docking view, this parameter is unused and prograde is always orbital (inertial).
    /// Omit or pass null to use orbital prograde in both branches (unchanged from 023a).
    /// <b>Correction 2026-09-03:</b> during atmospheric flight the craft is held back by surface rotation
    /// while rising, so surface-relative prograde is the gravity turn as actually flown. Orbital prograde
    /// points east at liftoff and would pitch the rocket flat. This split fixes both the hold mode and
    /// the marker — they must agree or the nose and the ball disagree about which direction is up.
    /// </param>
    public static NavReferenceFrame Compute(
        Vec3 positionRelative,
        Vec3 velocityRelative,
        Quat vesselOrientation,
        FlightViewMode viewMode,
        double? bodyRotationPeriodSeconds = null,
        Vec3? targetRelativeVelocity = null)
    {
        var radialOut = SafeRadialOut(positionRelative);
        var vesselForward = vesselOrientation.Rotate(Vec3.UnitZ).Normalized;

        Vec3 right, up, forward;
        Vec3 prograde, normal;

        // THE BALL IS ALWAYS DRAWN IN THE LOCAL-HORIZON FRAME. The view mode selects which velocity
        // the prograde/retrograde markers point along, and nothing else.
        //
        // Corrected 2026-09-04, on the player's report: "when we orbit the axis of where prograde is
        // (and the others) should rotate, it does not — prograde should be along the orbit path".
        // Exactly right, and the cause was this method building a DIFFERENT TRIAD per view mode. In
        // Orbit view it set up = radial and forward = prograde, so prograde's frame-local coordinates
        // were the constant (0, 0, 1): the marker was nailed to one painted spot on the ball and could
        // not travel along the orbit path however far the craft flew. The same applied to normal and
        // radial, which are also frame axes there.
        //
        // The reference instrument does not switch frames either: its ball is a heading/pitch sphere
        // against the local horizon in every mode, and the mode toggle changes only the velocity the
        // markers are computed from. Keeping one frame therefore fixes the player's complaint and
        // matches the original at the same time — and it keeps HeadingPitchRoll meaningful in orbit,
        // where "heading" against a prograde-forward triad was not a heading at all.
        //
        // What each marker then does, which is the behaviour being restored: prograde walks around
        // the ball as the velocity direction rotates through the orbit; radial out sits at the ball's
        // up pole (it IS the frame's up); normal is fixed in inertial space, so it too travels across
        // the ball as the local horizon rotates underneath it.
        up = radialOut;
        forward = SurfaceNorthOnHorizon(positionRelative, radialOut);
        // Right = Forward x Up (east = north × up), then Forward re-derived as Up x Right,
        // so the triad is exactly orthonormal and right-handed with geographic east.
        // Plan 059: was Up x Forward (west), flipped so heading 90° is geographic east.
        right = Vec3.Cross(forward, up).Normalized;
        forward = Vec3.Cross(up, right).Normalized;

        {
            // Prograde and normal use the orbital definitions when they exist (a craft on the deck
            // still shows a prograde marker once it is moving), and fall back to the frame's own axes
            // when the orbital basis is undefined, so every marker stays a well-defined unit vector.
            if (!IsDegenerate(positionRelative, velocityRelative))
            {
                var basis = OrbitalBasis.FromState(positionRelative, velocityRelative);
                normal = basis.Normal;

                // Prograde follows the active speed frame: surface-relative below, inertial above.
                //
                // The speed is tested BEFORE normalising, against the same threshold ProgradeDefined
                // uses: a craft parked on the deck co-rotates with the surface, so its speed-frame
                // velocity is numerical noise whose normalised direction is arbitrary. Falling back to
                // orbital prograde there keeps the marker stable rather than letting it chase rounding
                // error around the ball.
                var speedFrameVel = ProgradeSourceVelocity(
                    positionRelative, velocityRelative, viewMode, bodyRotationPeriodSeconds, targetRelativeVelocity);

                prograde = speedFrameVel.Magnitude >= MinimumSpeedFor(viewMode, targetRelativeVelocity, MinimumProgradeSpeedMetresPerSecond)
                    ? speedFrameVel.Normalized
                    : basis.Prograde;
            }
            else
            {
                prograde = forward;
                normal = up;
            }
        }

        return new NavReferenceFrame(
            Right: right,
            Up: up,
            Forward: forward,
            Prograde: prograde,
            Retrograde: -prograde,
            RadialOut: radialOut,
            RadialIn: -radialOut,
            Normal: normal,
            AntiNormal: -normal,
            VesselForward: vesselForward,
            TargetDirection: null,
            ManoeuvreDirection: null);
    }



    /// <summary>
    /// Express a world-space direction in frame-local coordinates: <c>(x, y, z)</c> along
    /// <paramref name="frameRight"/> / <paramref name="frameUp"/> / <paramref name="frameForward"/>.
    /// Because that triad is orthonormal, this is just three dot products — the transpose of the
    /// frame basis, not a full inverse. A zero-length input returns zero rather than NaN.
    /// </summary>
    public static Vec3 ToFrameLocal(Vec3 worldDirection, Vec3 frameRight, Vec3 frameUp, Vec3 frameForward)
    {
        if (worldDirection.SqrMagnitude == 0)
            return Vec3.Zero;

        var d = worldDirection.Normalized;
        return new Vec3(
            Vec3.Dot(d, frameRight),
            Vec3.Dot(d, frameUp),
            Vec3.Dot(d, frameForward));
    }

    /// <summary>
    /// Vessel heading / pitch / roll in degrees against a navball frame, as the flight HUD shows them.
    /// Pure vector math, deliberately separate from the session so it can be tested directly: the first
    /// implementation of this lived inline in <c>DemoFreePlaySession</c> and shipped a roll that was
    /// always ±90° because the reference vector was projected into the plane it was then measured
    /// against, and no session-level test could see it.
    /// <para>
    /// <b>Sign convention</b> (a navball renderer must match this):
    /// heading 0° = <paramref name="frameForward"/>, +90° = <paramref name="frameRight"/>, wrapped to
    /// <c>[0, 360)</c>; pitch 0° = the frame's horizontal plane, +90° = <paramref name="frameUp"/>
    /// (nose up); roll 0° = vessel-up aligned with frame-up ("level"), +90° = rolled toward frame-right
    /// (right wing down), wrapped to <c>(-180, 180]</c>.
    /// </para>
    /// <para>
    /// Degenerate cases emit 0 for the affected angle rather than NaN: heading is undefined when the
    /// nose is parallel to <paramref name="frameUp"/> (pointing straight up or down), and roll is
    /// undefined on that same alignment, because the zero-roll reference vanishes there.
    /// </para>
    /// </summary>
    public static NavAttitudeAngles HeadingPitchRoll(
        Vec3 vesselForward,
        Vec3 vesselRight,
        Vec3 vesselUp,
        Vec3 frameForward,
        Vec3 frameRight,
        Vec3 frameUp)
    {
        // Pitch: elevation of the nose above the frame's horizontal plane (frameUp is its normal).
        var sinPitch = System.Math.Max(-1.0, System.Math.Min(1.0, Vec3.Dot(vesselForward, frameUp)));
        var pitch = System.Math.Asin(sinPitch) * 180.0 / System.Math.PI;

        var heading = 0.0;
        var roll = 0.0;

        // Heading: nose projected onto the horizontal plane, measured off frame-forward.
        var noseHorizontal = vesselForward - frameUp * Vec3.Dot(vesselForward, frameUp);
        if (noseHorizontal.Magnitude > DegenerateProjectionEpsilon)
        {
            noseHorizontal = noseHorizontal.Normalized;
            heading = System.Math.Atan2(
                Vec3.Dot(noseHorizontal, frameRight),
                Vec3.Dot(noseHorizontal, frameForward)) * 180.0 / System.Math.PI;
            if (heading < 0)
                heading += 360.0;
        }
        else
        {
            // Plan 330: a nose straight up or down has no heading of its own, and read 0. The pad rocket is exactly there. It now reads the compass heading of the pilot's
            // right (nose x up), the direction a yaw-right command tips the nose, so a pad rocket facing the right way reads 090 and D tips it east, as in the reference game.
            var pilotRight = -vesselRight; // the control frame's +X is the pilot's left (nose x up = -X, plan 278); a vector, so it does not depend on the frame's handedness
            var rightHorizontal = pilotRight - frameUp * Vec3.Dot(pilotRight, frameUp);
            if (rightHorizontal.Magnitude > DegenerateProjectionEpsilon)
            {
                rightHorizontal = rightHorizontal.Normalized;
                heading = System.Math.Atan2(
                    Vec3.Dot(rightHorizontal, frameRight),
                    Vec3.Dot(rightHorizontal, frameForward)) * 180.0 / System.Math.PI;
                if (heading < 0)
                    heading += 360.0;
            }
        }

        // Roll: rotation about the vessel's own forward axis. The zero-roll reference is frame-up
        // projected perpendicular to the nose — it must stay out of the plane it is measured in,
        // which is the mistake the inline version made.
        var referenceUp = frameUp - vesselForward * Vec3.Dot(frameUp, vesselForward);
        if (referenceUp.Magnitude > DegenerateProjectionEpsilon)
        {
            referenceUp = referenceUp.Normalized;
            roll = System.Math.Atan2(
                Vec3.Dot(vesselRight, referenceUp),
                Vec3.Dot(vesselUp, referenceUp)) * 180.0 / System.Math.PI;
        }

        if (double.IsNaN(heading) || double.IsInfinity(heading)) heading = 0;
        if (double.IsNaN(pitch) || double.IsInfinity(pitch)) pitch = 0;
        if (double.IsNaN(roll) || double.IsInfinity(roll)) roll = 0;

        return new NavAttitudeAngles(heading, pitch, roll);
    }

    /// <summary>
    /// Magnitude below which a projected reference vector is treated as vanished (nose parallel to the
    /// frame's up axis), so heading/roll fall back to 0 instead of dividing by ~0 into a NaN.
    /// </summary>
    private const double DegenerateProjectionEpsilon = 1e-10;

    /// <summary>
    /// True when <see cref="OrbitalBasis.FromState"/> would throw for this state: zero velocity or
    /// <c>|r × v|</c> below <see cref="DegenerateAngularMomentumEpsilon"/> (radial trajectory, or
    /// velocity exactly parallel/antiparallel to position).
    /// </summary>
    private static bool IsDegenerate(Vec3 positionRelative, Vec3 velocityRelative)
    {
        if (velocityRelative.Magnitude == 0)
            return true;

        var h = Vec3.Cross(positionRelative, velocityRelative);
        return h.Magnitude < DegenerateAngularMomentumEpsilon;
    }

    /// <summary>
    /// Radial-out unit vector, guarding the zero-position case (vessel exactly at the body centre,
    /// which should never happen in flight but must not divide by zero) by falling back to the
    /// body-fixed +Z pole (see <see cref="BodyFixedFrame"/>'s remarks on its own axis choice) as an
    /// arbitrary but stable "up".
    /// </summary>
    private static Vec3 SafeRadialOut(Vec3 positionRelative) =>
        positionRelative.SqrMagnitude == 0 ? Vec3.UnitZ : positionRelative.Normalized;

    /// <summary>
    /// North projected onto the local horizontal plane (the plane perpendicular to
    /// <paramref name="radialOut"/>), renormalized.
    /// <para>
    /// <b>North convention:</b> the body-fixed pole here is <see cref="BodyFixedFrame"/>'s own <c>+Z</c>
    /// axis (see that type's remarks — sim space is Z-up, and <c>+Z</c> is the polar axis so that
    /// orbital inclination, taken from <c>h.Z</c> elsewhere in <c>sim/</c>, and this navball frame agree
    /// on which axis is "up"). This deliberately does not follow the "+Y is the north pole, longitude
    /// <c>atan2(z, x)</c>" convention documented in <c>docs/17-ksc-facility-data.md</c> §3.2: that
    /// convention describes the *original game's* raw stored coordinates (Activity A, a different
    /// axis system entirely), not this project's own Z-up inertial/body-fixed frame that
    /// <see cref="BodyFixedFrame"/> and <see cref="OrbitalBasis"/> already use and that this method is
    /// told to build on. Reimplementing docs/17's convention here would silently disagree with
    /// <see cref="BodyFixedFrame.ToSpherical"/> on every call. (Judgement call — flagged for review.)
    /// </para>
    /// <para>
    /// North is computed as the pole direction projected onto the horizontal plane: <c>north = (pole -
    /// (pole·up) up)</c>, renormalized. At the poles themselves (<paramref name="radialOut"/> parallel to
    /// the polar axis) this is degenerate; the tie-break below falls back to the body-fixed <c>+X</c>
    /// axis (longitude-zero meridian) projected the same way, which is at least stable and continuous
    /// away from the poles.
    /// </para>
    /// </summary>
    private static Vec3 SurfaceNorthOnHorizon(Vec3 positionRelative, Vec3 radialOut)
    {
        var pole = Vec3.UnitZ;
        var poleHorizontal = pole - radialOut * Vec3.Dot(pole, radialOut);

        if (poleHorizontal.SqrMagnitude > 1e-18)
            return poleHorizontal.Normalized;

        // Sitting (numerically) on the pole: north is undefined, so pick a stable tie-break instead of
        // producing NaN. Project the longitude-zero meridian (+X) onto the horizontal plane; this is
        // never parallel to a polar radialOut, so it is always well-defined here.
        var meridian = Vec3.UnitX;
        var meridianHorizontal = meridian - radialOut * Vec3.Dot(meridian, radialOut);
        if (meridianHorizontal.SqrMagnitude > 1e-18)
            return meridianHorizontal.Normalized;

        // radialOut itself is degenerate (zero position, already substituted with +Z by SafeRadialOut)
        // and now aligned with +X too only if... it can't be, since SafeRadialOut returns +Z. This
        // branch is unreachable in practice but keeps the method total rather than partial.
        return Vec3.UnitY;
    }
}

/// <summary>
/// Immutable navball frame + marker directions for one instant (plan 023a, Block 1). Every vector is a
/// unit vector; <see cref="Right"/>/<see cref="Up"/>/<see cref="Forward"/> form a right-handed
/// orthonormal triad — the frame the ball is drawn in.
/// </summary>
/// <param name="TargetDirection">Reserved for 023c (target-relative navball marker). Always null in this block.</param>
/// <param name="ManoeuvreDirection">Reserved for 023d (manoeuvre-node marker). Always null in this block.</param>
public readonly record struct NavReferenceFrame(
    Vec3 Right,
    Vec3 Up,
    Vec3 Forward,
    Vec3 Prograde,
    Vec3 Retrograde,
    Vec3 RadialOut,
    Vec3 RadialIn,
    Vec3 Normal,
    Vec3 AntiNormal,
    Vec3 VesselForward,
    Vec3? TargetDirection,
    Vec3? ManoeuvreDirection);

/// <summary>
/// Vessel heading / pitch / roll in degrees against a navball frame. See
/// <see cref="NavReference.HeadingPitchRoll"/> for the sign convention, which a renderer must match.
/// </summary>
public readonly record struct NavAttitudeAngles(
    double HeadingDegrees,
    double PitchDegrees,
    double RollDegrees);
