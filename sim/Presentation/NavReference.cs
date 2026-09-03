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
    public static NavReferenceFrame Compute(
        Vec3 positionRelative,
        Vec3 velocityRelative,
        Quat vesselOrientation,
        FlightViewMode viewMode)
    {
        var radialOut = SafeRadialOut(positionRelative);
        var vesselForward = vesselOrientation.Rotate(Vec3.UnitZ).Normalized;

        Vec3 right, up, forward;
        Vec3 prograde, normal;

        var useOrbitFrame = (viewMode == FlightViewMode.Orbit || viewMode == FlightViewMode.Docking)
            && !IsDegenerate(positionRelative, velocityRelative);

        if (useOrbitFrame)
        {
            // Orbit / Docking (Docking is identical to Orbit in this block — 023c adds the target
            // vector, which stays a reserved null slot below until then).
            var basis = OrbitalBasis.FromState(positionRelative, velocityRelative);
            prograde = basis.Prograde;
            normal = basis.Normal;

            up = basis.Radial;
            forward = basis.Prograde;
            right = Vec3.Cross(up, forward).Normalized;
            // Re-derive forward so the triad is exactly orthonormal even after the Cross/Normalized
            // above (Radial and Prograde are already orthonormal from OrbitalBasis, but this keeps
            // the invariant local rather than relying on that upstream guarantee). Right x Up == Forward
            // for this construction (Right = Up x Forward), matching the surface branch below.
            forward = Vec3.Cross(right, up).Normalized;
        }
        else
        {
            // Surface, Auto (treated as Surface — see the Compute doc comment), and any Orbit/Docking
            // request whose r × v is degenerate (sitting on the pad, radial trajectory, or v == 0):
            // fall back to the surface frame rather than throwing.
            up = radialOut;
            forward = SurfaceNorthOnHorizon(positionRelative, radialOut);
            // Same construction as the orbit branch above (Right = Up x Forward, then Forward
            // re-derived as Right x Up) so both branches agree on handedness: Cross(Right, Up) ==
            // Forward in either case.
            right = Vec3.Cross(up, forward).Normalized;
            forward = Vec3.Cross(right, up).Normalized;

            // Prograde/normal are still reported using the orbital definition when they exist (a
            // grounded vessel's navball still shows a prograde marker once it starts moving), but fall
            // back to the display frame's own axes when the orbital basis is undefined so every marker
            // stays a well-defined unit vector.
            if (!IsDegenerate(positionRelative, velocityRelative))
            {
                var basis = OrbitalBasis.FromState(positionRelative, velocityRelative);
                prograde = basis.Prograde;
                normal = basis.Normal;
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
