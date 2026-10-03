using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// One wheel or landing leg as a ground-contact element (plan 068 §C). Geometry is in the
/// <b>vessel frame</b> (the frame <see cref="GroundContactState.Attitude"/> rotates out of),
/// relative to the centre of mass.
/// </summary>
/// <param name="PartId">Diagnostic identifier (readout only).</param>
/// <param name="Kind">Motorized, Free or Leg.</param>
/// <param name="AnchorVesselFrame">Top of the suspension travel, relative to the CoM.</param>
/// <param name="AxisVesselFrame">Unit vector the suspension extends along (towards the ground).
/// [H] stock parts mount their suspension along the part's own local down axis.</param>
/// <param name="ForwardVesselFrame">Unit rolling direction of the unsteered wheel. Ignored for legs.</param>
/// <param name="TravelMetres">Suspension travel (<c>suspensionDistance</c>).</param>
/// <param name="RadiusMetres">Wheel or foot radius; the cast reaches travel + radius.</param>
/// <param name="SpringNPerMetre">Spring constant (plan 068 §D, <see cref="WheelSuspension.SpringConstant"/>).</param>
/// <param name="DamperNSecPerMetre">Damper constant (<see cref="WheelSuspension.DamperCoefficient"/>).</param>
/// <param name="HasBrakes">A brake module is present.</param>
/// <param name="BrakeForceLimitNewtons">Longitudinal force the brake can hold at the contact.</param>
/// <param name="SteerRangeRadians">Half-range of steering; zero for a fixed wheel.</param>
/// <param name="MaxSpeedMetresPerSecond">Ground speed at which drive falls to zero (Motorized).</param>
/// <param name="FrictionCoefficient">μ: tangential force is limited to μ × this contact's own load.</param>
/// <param name="MaximumLoadNewtons">Rated load, for readout and the §D rule.</param>
/// <param name="DriveTorqueCurve">Motor torque (kN·m, [H]) against ground speed (m/s); null drives at the grip limit.</param>
/// <param name="SteerCurve">Steering angle limit (degrees) against ground speed (m/s); overrides <paramref name="SteerRangeRadians"/> when present.</param>
/// <param name="SteerSign">+1, or −1 for a wheel that steers opposite to the command (behind the CoM with <c>autoSteeringAdjust</c>).</param>
/// <param name="DriveFrictionCoefficient">μ available to the motor; null uses <see cref="GroundContactDynamics.DriveGripFraction"/> × μ.</param>
public readonly record struct ContactElement(
    string PartId,
    WheelKind Kind,
    Vec3 AnchorVesselFrame,
    Vec3 AxisVesselFrame,
    Vec3 ForwardVesselFrame,
    double TravelMetres,
    double RadiusMetres,
    double SpringNPerMetre,
    double DamperNSecPerMetre,
    bool HasBrakes,
    double BrakeForceLimitNewtons,
    double SteerRangeRadians,
    double MaxSpeedMetresPerSecond,
    double FrictionCoefficient,
    double MaximumLoadNewtons,
    Periapsis.Sim.Curves.HermiteCurve? DriveTorqueCurve = null,
    double? DriveFrictionCoefficient = null,
    Periapsis.Sim.Curves.HermiteCurve? SteerCurve = null,
    double SteerSign = 1.0)
{
    /// <summary>[H] Tyre friction coefficient; no surface-dependent friction yet (plan 068 Future 6).</summary>
    public const double WheelFrictionCoefficient = 0.8;

    /// <summary>[H] Planted-foot friction coefficient for legs.</summary>
    public const double LegFrictionCoefficient = 1.0;

    /// <summary>
    /// Build an element from parsed wheel data. <paramref name="massShareKg"/> is the vessel's mass
    /// divided by its element count, which the damper rule needs (plan 068 §D).
    /// </summary>
    /// <remarks>
    /// [H] <c>wheelSpeedMax</c> is a ground speed in m/s: each stock motor's <c>torqueCurve</c>
    /// reaches zero torque near it (34/42, 12/11, 58/59), and one config comments 59 as "208 kph".
    /// <para><b>Correction (Editor acceptance, 2026-10-03).</b> First read as rad/s (limit =
    /// <c>wheelSpeedMax × radius</c>), which put the small wheel's limit at 1.7 m/s; the curve
    /// end-points refute that.</para>
    /// [H] <c>torqueCurve</c> values are kN·m, so the motor force at the contact is
    /// <c>torque × 1000 / radius</c>, still capped by grip. [H] <c>maxBrakeTorque</c> is read as
    /// kN·m, so the brake force at the contact is <c>maxBrakeTorque × 1000 / radius</c>. None of these
    /// units is established by a spec (<c>docs/observations/QUEUE.md</c> Q-09-wheel-suspension).
    /// </remarks>
    /// <summary>Static steering range in degrees: <c>steeringRange</c>, else the <c>steeringCurve</c> at rest.</summary>
    private static double SteerRange(WheelSpec spec) =>
        spec.SteeringRangeDegreesOrZero > 0 ? spec.SteeringRangeDegreesOrZero
        : spec.SteeringCurve is { Count: > 0 } c ? new Periapsis.Sim.Curves.HermiteCurve(c).Evaluate(0) : 0.0;

    /// <summary>Steering angle limit in radians at <paramref name="groundSpeed"/>.</summary>
    public double SteerLimitRadians(double groundSpeed) =>
        SteerCurve is { } curve ? System.Math.Max(0.0, curve.Evaluate(groundSpeed)) * System.Math.PI / 180.0 : SteerRangeRadians;

    public static ContactElement FromSpec(
        string partId, WheelSpec spec, Vec3 anchorVesselFrame, Vec3 axisVesselFrame,
        Vec3 forwardVesselFrame, double massShareKg)
    {
        Guard.ThrowIfNull(spec);
        var k = WheelSuspension.SpringConstant(spec);
        var c = WheelSuspension.DamperCoefficient(spec.DamperRatio, k, massShareKg);
        var radius = spec.RadiusMetres > 0 ? spec.RadiusMetres : 0.1;
        return new ContactElement(
            partId,
            spec.Kind,
            anchorVesselFrame,
            axisVesselFrame.Normalized,
            forwardVesselFrame.Normalized,
            spec.SuspensionDistanceMetres,
            radius,
            k,
            c,
            spec.HasBrakes,
            spec.HasBrakes ? spec.MaxBrakeTorque * 1000.0 / radius : 0.0,
            spec.Kind == WheelKind.Leg ? 0.0 : SteerRange(spec) * System.Math.PI / 180.0,
            spec.Kind == WheelKind.Motorized ? spec.WheelSpeedMax : 0.0,
            spec.Kind == WheelKind.Leg ? LegFrictionCoefficient : WheelFrictionCoefficient,
            spec.MaximumLoadNewtons,
            spec.Kind == WheelKind.Motorized && spec.TorqueCurve is { Count: > 0 } curve
                ? new Periapsis.Sim.Curves.HermiteCurve(curve)
                : null,
            spec.Kind == WheelKind.Motorized ? spec.FrictionAdherent : null,
            spec.Kind != WheelKind.Leg && spec.SteeringCurve is { Count: > 0 } steer
                ? new Periapsis.Sim.Curves.HermiteCurve(steer)
                : null,
            // [H] autoSteeringAdjust: a wheel behind the CoM steers the other way, so a four-wheel
            // steering rover turns about its centre instead of crabbing sideways.
            spec.AutoSteeringAdjust && Vec3.Dot(anchorVesselFrame, forwardVesselFrame) < 0 ? -1.0 : 1.0);
    }
}

/// <summary>
/// Per-element contact state, carried from one step to the next (the friction anchor) and read out
/// for the overlay and harness.
/// </summary>
/// <param name="InContact">The probe found ground within travel + radius.</param>
/// <param name="CompressionMetres">Penetration into the travel, clamped to [0, travel].</param>
/// <param name="TravelMetres">The element's travel, for compression/travel readouts.</param>
/// <param name="LoadNewtons">Normal force at the contact.</param>
/// <param name="SlipSpeedMetresPerSecond">Contact-point speed in the ground plane.</param>
/// <param name="NormalGroundFrame">Hit normal, ground frame.</param>
/// <param name="BottomedOut">Compression reached the travel this step.</param>
/// <param name="HasAnchor">Whether <see cref="AnchorGroundFrame"/> holds a stick point.</param>
/// <param name="AnchorGroundFrame">Ground point the static-friction spring pulls the contact towards.</param>
public readonly record struct ContactElementState(
    bool InContact,
    double CompressionMetres,
    double TravelMetres,
    double LoadNewtons,
    double SlipSpeedMetresPerSecond,
    Vec3 NormalGroundFrame,
    bool BottomedOut,
    bool HasAnchor,
    Vec3 AnchorGroundFrame);

/// <summary>Result of one outer step across all elements.</summary>
/// <param name="LoadedContactCount">Elements carrying load at the end of the step.</param>
/// <param name="AnyBottomedOut">An element reached full travel during any substep.</param>
/// <param name="PeakBottomOutClosingSpeed">Largest closing speed (m/s) at which an element hit the stop.</param>
public readonly record struct ContactSummary(
    int LoadedContactCount,
    bool AnyBottomedOut,
    double PeakBottomOutClosingSpeed);

/// <summary>
/// Rigid-body state for the contact solver. Position, velocity and the probe share one
/// <b>ground frame</b>: any frame in which the ground is at rest (the session uses the body-fixed
/// frame). <see cref="Attitude"/> maps vessel-frame vectors into the ground frame;
/// <see cref="AngularVelocity"/> is in the vessel frame, the <see cref="AttitudeState"/> convention.
/// </summary>
public readonly record struct GroundContactState(
    Vec3 Position,
    Vec3 Velocity,
    Quat Attitude,
    Vec3 AngularVelocity);

/// <summary>Driver commands. Throttle and steer are in [-1, 1].</summary>
public readonly record struct DriveCommand(double Throttle, double Steer, bool Brake)
{
    /// <summary>No input.</summary>
    public static DriveCommand None => new(0, 0, false);
}

/// <summary>
/// A rigid body supported by wheel and leg contacts, integrated at a fixed internal substep
/// (plan 068 §C).
/// </summary>
/// <remarks>
/// <para>Each substep, every element casts a probe ray from its anchor along its axis. A hit gives
/// compression, and a push-only spring plus damper acts along the <i>hit normal</i> at the
/// contact point. Past full travel, a much stiffer stop with critical damping takes over and the
/// closing speed is reported, so plan 062's cascade can decide whether the part breaks. No hit
/// means no force: the wheel has lifted.</para>
/// <para>Tangential force at each contact is limited by μ × that contact's own load. Static
/// friction is a spring towards a remembered ground anchor (both axes for legs and braked
/// wheels, lateral only for rolling wheels), which is what lets a craft hold on a slope with no
/// drift. Rolling wheels add drive (Motorized) and rolling resistance along their steered
/// heading. This load dependence is what makes a real vehicle self-righting below its tip angle;
/// <b>no stabilising torque is added anywhere</b>.</para>
/// <para>Gravity and contact forces are integrated with semi-implicit Euler. Rotation uses
/// <see cref="AttitudeState.Integrate"/> with the scalar moment of inertia ([P] adequate for static
/// tip-over, which is geometry, not inertia).</para>
/// </remarks>
public static class GroundContactDynamics
{
    /// <summary>Extra cast length (m) when probing once per outer step for the substeps' plane.</summary>
    public const double PlaneCacheMarginMetres = 0.1;

    /// <summary>Fixed internal substep, seconds.</summary>
    public const double SubstepSeconds = 0.002;

    /// <summary>Bottom-out stop stiffness as a multiple of the element's spring.</summary>
    public const double BottomOutStiffnessFactor = 30.0;

    /// <summary>
    /// Fastest separation speed (m/s) the bottom-out stop may produce. Bounds the response to a
    /// contact that starts deep past the stop (spawn placement, a hard landing in one step).
    /// </summary>
    public const double MaxDepenetrationSpeed = 1.0;

    /// <summary>
    /// [H] Static-friction spring: displacement at which the stick force reaches the contact's own
    /// load. Scaling with load keeps the stick spring's frequency the same for every craft.
    /// </summary>
    public const double StickLengthMetres = 0.01;

    /// <summary>
    /// [H] Share of a driven wheel's grip the motor can use at full throttle. Below 1 so a steered
    /// wheel keeps lateral grip while accelerating (the friction circle is shared).
    /// </summary>
    public const double DriveGripFraction = 0.7;

    /// <summary>[H] Rolling resistance as a fraction of load.</summary>
    public const double RollingResistanceCoefficient = 0.02;

    /// <summary>
    /// Numerical ceiling on any one contact's natural frequency, as ω·dt. Springs and dampers stiffer
    /// than this for the element's mass share are clamped so the explicit integrator stays stable.
    /// </summary>
    public const double MaxOmegaDt = 1.0;

    /// <summary>Advance by <paramref name="deltaTime"/>, in equal substeps no longer than <see cref="SubstepSeconds"/>.</summary>
    /// <param name="gravityGroundFrame">Every non-contact acceleration (gravity, thrust, aero), ground frame.</param>
    /// <param name="elementStates">Per-element state, read (anchors) and replaced. Same length as <paramref name="elements"/>.</param>
    /// <param name="externalTorqueVesselFrame">Every non-contact torque (reaction wheels, RCS, aero), vessel frame.</param>
    /// <param name="elementProbes">Optional per-element probe that replaces <paramref name="probe"/> for that
    /// element (plan 069: the site collider under it, composed with the shared probe by the caller). Null
    /// entries use the shared probe.</param>
    public static (GroundContactState State, ContactSummary Summary) Step(
        GroundContactState state,
        double massKg,
        double momentOfInertia,
        Vec3 gravityGroundFrame,
        IReadOnlyList<ContactElement> elements,
        ContactElementState[] elementStates,
        IGroundProbe probe,
        DriveCommand command,
        double deltaTime,
        Vec3 externalTorqueVesselFrame = default,
        IReadOnlyList<IGroundProbe?>? elementProbes = null)
    {
        Guard.ThrowIfNull(elements);
        Guard.ThrowIfNull(elementStates);
        Guard.ThrowIfNull(probe);
        if (massKg <= 0)
            throw new ArgumentOutOfRangeException(nameof(massKg));
        if (momentOfInertia <= 0)
            throw new ArgumentOutOfRangeException(nameof(momentOfInertia));
        if (elementStates.Length != elements.Count)
            throw new ArgumentException("One state per element.", nameof(elementStates));
        if (deltaTime <= 0)
            return (state, Summarise(elementStates, false, 0));

        var substeps = (int)System.Math.Ceiling(deltaTime / SubstepSeconds - 1e-9);
        var dt = deltaTime / substeps;
        var massShare = massKg / System.Math.Max(1, elements.Count);
        var throttle = System.Math.Clamp(command.Throttle, -1.0, 1.0);
        var steer = System.Math.Clamp(command.Steer, -1.0, 1.0);

        var anyBottom = false;
        var peakClosing = 0.0;

        // One real probe per element per outer step, cached as the local tangent plane for the
        // substeps. [P] The ground is locally planar over the distance a contact moves in one outer
        // step: the elevation data is far coarser than 0.5 m (25 m/s x 0.02 s). Probing every
        // substep cost 1.29 ms a step for four wheels in the Editor against a 0.5 ms budget (plan
        // 068 performance row). The cast is lengthened by how far the contact can travel in the
        // step, so a fast descent still finds the ground it will reach.
        var planes = new PlaneGroundProbe?[elements.Count];
        var omega0 = state.Attitude.Rotate(state.AngularVelocity);
        for (var i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            var anchor = state.Position + state.Attitude.Rotate(e.AnchorVesselFrame);
            var axis = state.Attitude.Rotate(e.AxisVesselFrame);
            var pointSpeed = (state.Velocity + Vec3.Cross(omega0, anchor - state.Position)).Magnitude;
            var reach = e.TravelMetres + e.RadiusMetres + pointSpeed * deltaTime + PlaneCacheMarginMetres;
            // Plan 069: an element's own probe (the caller composes it with the shared one, e.g. a site
            // collider preferred over the terrain) replaces the shared probe for that element.
            var elementProbe = elementProbes is { } ep && i < ep.Count && ep[i] is { } own ? own : probe;
            planes[i] = elementProbe.TryCast(anchor, axis, reach, out var hit) ? new PlaneGroundProbe(hit.Point, hit.Normal) : null;
        }

        for (var s = 0; s < substeps; s++)
        {
            var force = gravityGroundFrame * massKg;
            var torqueGround = Vec3.Zero;
            var omegaGround = state.Attitude.Rotate(state.AngularVelocity);

            for (var i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var previous = elementStates[i];
                var anchor = state.Position + state.Attitude.Rotate(e.AnchorVesselFrame);
                var axis = state.Attitude.Rotate(e.AxisVesselFrame);
                var reach = e.TravelMetres + e.RadiusMetres;

                if (planes[i] is not { } plane || !plane.TryCast(anchor, axis, reach, out var hit))
                {
                    elementStates[i] = new ContactElementState(false, 0, e.TravelMetres, 0, 0, Vec3.Zero, false, false, Vec3.Zero);
                    continue;
                }

                var n = hit.Normal;
                var p = hit.Point;
                var r = p - state.Position;
                var vPoint = state.Velocity + Vec3.Cross(omegaGround, r);
                var closing = -Vec3.Dot(vPoint, n);

                var penetration = reach - hit.Distance;
                var compression = System.Math.Clamp(penetration, 0.0, e.TravelMetres);

                var k = System.Math.Min(e.SpringNPerMetre, MaxStiffness(massShare, dt));
                var c = System.Math.Min(e.DamperNSecPerMetre, MaxDamping(massShare, dt));
                var normalForce = k * compression + c * closing;

                var bottomed = penetration >= e.TravelMetres;
                if (bottomed)
                {
                    var kStop = System.Math.Min(e.SpringNPerMetre * BottomOutStiffnessFactor, MaxStiffness(massShare, dt));
                    var cStop = System.Math.Min(2.0 * System.Math.Sqrt(kStop * massShare), MaxDamping(massShare, dt));
                    var stop = kStop * (penetration - e.TravelMetres) + cStop * System.Math.Max(0.0, closing);
                    // Never push out faster than MaxDepenetrationSpeed: a craft placed (or pushed)
                    // deep past the stop is lifted out, not launched.
                    var stopCap = massShare * (closing + MaxDepenetrationSpeed) / dt;
                    normalForce += System.Math.Clamp(stop, 0.0, System.Math.Max(0.0, stopCap));
                    anyBottom = true;
                    peakClosing = System.Math.Max(peakClosing, closing);
                }

                normalForce = System.Math.Max(0.0, normalForce);

                var vTangent = vPoint - n * Vec3.Dot(vPoint, n);
                var (friction, hasAnchor, anchorPoint) = Friction(
                    e, previous, n, p, vTangent, normalForce, massShare, dt, throttle, steer, command.Brake, state.Attitude);

                var total = n * normalForce + friction;
                force += total;
                torqueGround += Vec3.Cross(r, total);

                elementStates[i] = new ContactElementState(
                    true, compression, e.TravelMetres, normalForce, vTangent.Magnitude, n, bottomed, hasAnchor, anchorPoint);
            }

            var velocity = state.Velocity + force / massKg * dt;
            var position = state.Position + velocity * dt;
            var torqueVessel = state.Attitude.Inverse.Rotate(torqueGround) + externalTorqueVesselFrame;
            var attitude = AttitudeState.Integrate(
                new AttitudeState(state.Attitude, state.AngularVelocity), torqueVessel, momentOfInertia, dt);
            state = new GroundContactState(position, velocity, attitude.Orientation, attitude.AngularVelocity);
        }

        return (state, Summarise(elementStates, anyBottom, peakClosing));
    }

    /// <summary>Stiffness at which a mass share oscillates at <see cref="MaxOmegaDt"/> per substep.</summary>
    private static double MaxStiffness(double massShare, double dt) => massShare * (MaxOmegaDt / dt) * (MaxOmegaDt / dt);

    /// <summary>Damping at which the explicit damper term stays below its stability limit (c·dt/m ≤ 1).</summary>
    private static double MaxDamping(double massShare, double dt) => massShare / dt;

    private static (Vec3 Force, bool HasAnchor, Vec3 Anchor) Friction(
        in ContactElement e, in ContactElementState previous, Vec3 n, Vec3 p, Vec3 vTangent,
        double normalForce, double massShare, double dt, double throttle, double steer, bool brake, Quat attitude)
    {
        if (normalForce <= 0)
            return (Vec3.Zero, false, Vec3.Zero);

        var limit = e.FrictionCoefficient * normalForce;
        var kStick = System.Math.Min(normalForce / StickLengthMetres, MaxStiffness(massShare, dt));
        var cStick = System.Math.Min(2.0 * System.Math.Sqrt(kStick * massShare), MaxDamping(massShare, dt));
        var anchor = previous.HasAnchor ? previous.AnchorGroundFrame : p;
        var offset = p - anchor;
        offset -= n * Vec3.Dot(offset, n);

        // Legs and braked wheels: full planted contact in the ground plane.
        var planted = e.Kind == WheelKind.Leg || (brake && e.HasBrakes);
        if (planted)
        {
            var f = -offset * kStick - vTangent * cStick;
            return e.Kind == WheelKind.Leg
                ? Saturate(f, limit, p, anchor, kStick)
                : SaturateBrake(e, n, p, f, offset, kStick, limit, attitude, steer);
        }

        // Rolling wheel: heading in the ground plane, steered about the hit normal.
        var (fwd, lat) = Heading(e, n, attitude, steer, vTangent.Magnitude);

        // Longitudinal. Under drive: the motor force, and the anchor follows the contact along the
        // heading. Coasting: rolling resistance acts like static friction capped at Crr x load, so
        // a free wheel holds on a slope shallower than atan(Crr) instead of creeping, and rolls
        // with a constant Crr x load drag above it.
        var vLong = Vec3.Dot(vTangent, fwd);
        var longitudinalOffset = Vec3.Dot(offset, fwd);
        double longitudinal;
        if (e.Kind == WheelKind.Motorized && System.Math.Abs(throttle) > 1e-6 && e.MaxSpeedMetresPerSecond > 0)
        {
            var forwardSpeed = vLong * System.Math.Sign(throttle);
            var taper = 1.0 - System.Math.Clamp(forwardSpeed / e.MaxSpeedMetresPerSecond, 0.0, 1.0);
            // [H] No wheel-spin model: a driven wheel works in the low-slip regime, so its traction is
            // the part's low-slip ("adherent") friction when it declares one. On the stock rover this
            // caps a standing start near 0.3 g, under its 0.42 g wheelie threshold; at 0.7 x 0.8 it
            // flipped backwards (plan 068 Editor acceptance).
            var grip = e.DriveFrictionCoefficient is double mu ? mu * normalForce : limit * DriveGripFraction;
            var motor = e.DriveTorqueCurve is { } curve
                ? System.Math.Max(0.0, curve.Evaluate(System.Math.Max(0.0, forwardSpeed))) * 1000.0 / e.RadiusMetres
                : grip;
            longitudinal = throttle * System.Math.Min(motor, grip) * taper;
            longitudinalOffset = 0.0;
        }
        else
        {
            var rollingCap = RollingResistanceCoefficient * normalForce;
            longitudinal = -longitudinalOffset * kStick - vLong * cStick;
            if (System.Math.Abs(longitudinal) > rollingCap)
            {
                longitudinal = System.Math.Sign(longitudinal) * rollingCap;
                longitudinalOffset = -longitudinal / kStick;
            }
        }

        // Lateral: static spring towards the anchor's lateral offset, saturating at what grip remains.
        var lateralOffset = Vec3.Dot(offset, lat);
        var lateral = -lateralOffset * kStick - Vec3.Dot(vTangent, lat) * cStick;
        var lateralCap = System.Math.Sqrt(System.Math.Max(0.0, limit * limit - longitudinal * longitudinal));
        var newLateralOffset = lateralOffset;
        if (System.Math.Abs(lateral) > lateralCap)
        {
            lateral = System.Math.Sign(lateral) * lateralCap;
            // Slipping: drag the anchor so the spring alone would just hold the cap.
            newLateralOffset = -lateral / kStick;
        }

        var newAnchor = p - lat * newLateralOffset - fwd * longitudinalOffset;
        return (fwd * longitudinal + lat * lateral, true, newAnchor);
    }

    private static (Vec3 Force, bool HasAnchor, Vec3 Anchor) SaturateBrake(
        in ContactElement e, Vec3 n, Vec3 p, Vec3 f, Vec3 offset, double kStick, double limit,
        Quat attitude, double steer)
    {
        // Braked wheel: longitudinal hold limited by the brake as well as by grip; lateral by grip.
        var (fwd, lat) = Heading(e, n, attitude, steer, 0.0);
        var fLong = Vec3.Dot(f, fwd);
        var fLat = Vec3.Dot(f, lat);
        var longCap = System.Math.Min(limit, e.BrakeForceLimitNewtons);
        var oLong = Vec3.Dot(offset, fwd);
        var oLat = Vec3.Dot(offset, lat);
        if (System.Math.Abs(fLong) > longCap)
        {
            fLong = System.Math.Sign(fLong) * longCap;
            oLong = -fLong / kStick;
        }

        var latCap = System.Math.Sqrt(System.Math.Max(0.0, limit * limit - fLong * fLong));
        if (System.Math.Abs(fLat) > latCap)
        {
            fLat = System.Math.Sign(fLat) * latCap;
            oLat = -fLat / kStick;
        }

        return (fwd * fLong + lat * fLat, true, p - fwd * oLong - lat * oLat);
    }

    private static (Vec3 Force, bool HasAnchor, Vec3 Anchor) Saturate(
        Vec3 f, double cap, Vec3 p, Vec3 anchor, double kStick)
    {
        var magnitude = f.Magnitude;
        if (magnitude <= cap || magnitude <= 0)
            return (f, true, anchor);

        var held = f * (cap / magnitude);
        // Slipping: move the anchor so the spring alone would just hold the cap.
        return (held, true, p + held / kStick);
    }

    private static (Vec3 Forward, Vec3 Lateral) Heading(in ContactElement e, Vec3 n, Quat attitude, double steer, double groundSpeed)
    {
        var forward = attitude.Rotate(e.ForwardVesselFrame);
        var range = e.SteerLimitRadians(groundSpeed);
        if (range > 0 && System.Math.Abs(steer) > 1e-9)
            forward = Quat.FromAxisAngle(n, -steer * e.SteerSign * range).Rotate(forward);
        forward -= n * Vec3.Dot(forward, n);
        if (forward.SqrMagnitude < 1e-12)
            forward = Vec3.Cross(n, Vec3.UnitX).SqrMagnitude > 1e-12 ? Vec3.Cross(n, Vec3.UnitX) : Vec3.Cross(n, Vec3.UnitY);
        forward = forward.Normalized;
        return (forward, Vec3.Cross(n, forward).Normalized);
    }

    private static ContactSummary Summarise(ContactElementState[] states, bool anyBottom, double peakClosing)
    {
        var loaded = 0;
        foreach (var s in states)
            if (s.InContact && s.LoadNewtons > 0)
                loaded++;
        return new ContactSummary(loaded, anyBottom, peakClosing);
    }
}

/// <summary>One element's contact, as the session reports it to the overlay and harness (plan 068 Block 4).</summary>
public readonly record struct ContactReadout(
    string PartId,
    WheelKind Kind,
    bool InContact,
    double CompressionMetres,
    double TravelMetres,
    double LoadNewtons,
    double SlipSpeedMetresPerSecond,
    Vec3 NormalGroundFrame,
    bool BottomedOut,
    Vec3 AxisVesselFrame,
    Vec3 AnchorVesselFrame,
    double RadiusMetres,
    string SurfaceSource = "none");
