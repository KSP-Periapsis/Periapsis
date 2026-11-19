// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
/// <param name="SteerSign">+1, −1 for a wheel that steers opposite to the command, or 0 for one that stays straight (plan 227: the wheel's mode, <c>Auto</c> by position).</param>
/// <param name="DriveFrictionCoefficient">μ available to the motor; null uses <see cref="GroundContactDynamics.DriveGripFraction"/> × μ.</param>
/// <param name="TyreAxleVesselFrame">Plan 1737: unit spin axle of the tyre (the wheel's part X, or Z when it spins about Z), vessel frame. Zero for a body with no tyre width.</param>
/// <param name="TyreLateralMinMetres">Plan 1737: the tyre's inner face along <paramref name="TyreAxleVesselFrame"/>, from the cast line (the part's origin on its axis), metres.</param>
/// <param name="TyreLateralMaxMetres">Plan 1737: the tyre's outer face along <paramref name="TyreAxleVesselFrame"/>, from the cast line, metres.</param>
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
    double SteerSign = 1.0,
    double SpringRatio = 0.0,
    double DamperRatio = 0.0,
    bool AntiLock = true,
    Vec3 TyreAxleVesselFrame = default,
    double TyreLateralMinMetres = 0.0,
    double TyreLateralMaxMetres = 0.0,
    Periapsis.Sim.Curves.HermiteCurve? SteerMaxAngleCurve = null)
{
    /// <summary>[H] Plan 802 (owner design choice): the share of a braked wheel's grip the anti-lock lets the brake use along the track (slip near the friction peak).</summary>
    public const double AntiLockGripShare = 0.95;

    /// <summary>[H] Plan 802: the most of its grip the anti-lock reserves for holding sideways (the brake keeps at least sqrt(1 - share^2) of it, 0.8 at 0.6).</summary>
    public const double AntiLockLateralShare = 0.6;

    /// <summary>[H] Tyre friction coefficient; no surface-dependent friction yet (plan 068 Future 6).</summary>
    public const double WheelFrictionCoefficient = 0.8;

    /// <summary>[H] Planted-foot friction coefficient for legs.</summary>
    public const double LegFrictionCoefficient = 1.0;

    /// <summary>[H] Plan 440 (owner design choice): the most damper force a leg gives, as a share of its rated load (<c>maximumLoad</c>).</summary>
    public const double LegDamperForceFraction = 0.3;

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
    public static double SteerRange(WheelSpec spec) =>
        spec.SteeringRangeDegreesOrZero > 0 ? spec.SteeringRangeDegreesOrZero
        : spec.SteeringCurve is { Count: > 0 } c ? new Periapsis.Sim.Curves.HermiteCurve(c).Evaluate(0) : 0.0;

    /// <summary>
    /// Steering angle limit in radians at <paramref name="groundSpeed"/>. Plan 1744: the stock <c>steeringMaxAngleCurve</c>, a fraction of
    /// <see cref="SteerRangeRadians"/> against ground speed, caps it further. The TR-2L's <c>steeringCurve</c> is a flat 20 degrees at every
    /// speed, so without the cap a rover steered 20 degrees at 10 m/s, a turn that needs about 1.3 g of sideways grip against 0.8 g.
    /// </summary>
    public double SteerLimitRadians(double groundSpeed)
    {
        var limit = SteerCurve is { } curve ? System.Math.Max(0.0, curve.Evaluate(groundSpeed)) * System.Math.PI / 180.0 : SteerRangeRadians;
        if (SteerMaxAngleCurve is { } maxCurve && SteerRangeRadians > 0)
            limit = System.Math.Min(limit, SteerRangeRadians * System.Math.Clamp(maxCurve.Evaluate(groundSpeed), 0.0, 1.0));
        return limit;
    }

    /// <summary>
    /// Longitudinal force a wheel's brake can hold at the contact (plan 357 [H]). Plan 068 read <c>maxBrakeTorque</c> as kN.m alone
    /// (<c>torque * 1000 / radius</c>); on the stock Aeris 4A (three small gear, 4 kN.m, 0.18 m) that is 22 kN a wheel, 0.36 g for the whole
    /// 19 t craft and 17 s from 60 m/s. A part that carries <c>maximumLoad</c> (10 t on the small gear) while its brake holds a quarter of that
    /// load's grip is not a plausible design, so the brake is taken to lock the wheel at least up to the grip of its rated load; the contact
    /// then limits it (grip at the load it really carries, <c>WheelFrictionCoefficient</c> times the normal force, as an anti-lock brake would).
    /// </summary>
    public static double BrakeForceLimit(WheelSpec spec, double radiusMetres) =>
        System.Math.Max(spec.MaxBrakeTorque * 1000.0 / radiusMetres, WheelFrictionCoefficient * spec.MaximumLoadNewtons);

    public static ContactElement FromSpec(
        string partId, WheelSpec spec, Vec3 anchorVesselFrame, Vec3 axisVesselFrame,
        Vec3 forwardVesselFrame, double massShareKg, bool steeringEnabled = true, bool steeringInvert = false,
        Vec3? noseVesselFrame = null,
        double steerReferenceAlongNose = 0.0,
        bool? autoSteeringAdjust = null)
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
            spec.HasBrakes ? BrakeForceLimit(spec, radius) : 0.0,
            spec.Kind == WheelKind.Leg ? 0.0 : SteerRange(spec) * System.Math.PI / 180.0,
            spec.Kind == WheelKind.Motorized ? spec.WheelSpeedMax : 0.0,
            spec.Kind == WheelKind.Leg ? LegFrictionCoefficient : WheelFrictionCoefficient,
            spec.MaximumLoadNewtons,
            spec.Kind == WheelKind.Motorized && spec.TorqueCurve is { Count: > 0 } curve
                ? new Periapsis.Sim.Curves.HermiteCurve(curve)
                : null,
            spec.Kind == WheelKind.Motorized ? spec.FrictionPeak ?? spec.FrictionAdherent : null,
            spec.Kind != WheelKind.Leg && spec.SteeringCurve is { Count: > 0 } steer
                ? new Periapsis.Sim.Curves.HermiteCurve(steer)
                : null,
            // Plan 228 [P]: the craft's steeringEnabled / steeringInvert, flipped once more behind the wheelbase midpoint with autoSteeringAdjust.
            // The foot (the anchor) is measured along the nose: the control frame's +Z, body -Y for an SPH plane; body +Z when the caller gives none.
            Periapsis.Sim.Craft.WheelSteering.Resolve(steeringEnabled, steeringInvert, Vec3.Dot(anchorVesselFrame, noseVesselFrame ?? Vec3.UnitZ),
                autoSteeringAdjust ?? spec.AutoSteeringAdjust, steerReferenceAlongNose),
            spec.SpringRatio,
            spec.DamperRatio)
        {
            // Plan 1744: the stock speed cap on the steering (see SteerLimitRadians).
            SteerMaxAngleCurve = spec.SteeringMaxAngleCurve is { Count: > 0 } maxAngle ? new Periapsis.Sim.Curves.HermiteCurve(maxAngle) : null,
        };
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
/// <param name="HullContactCount">Hull points carrying load at the end of the step (plan 105).</param>
/// <param name="PeakHullClosingSpeed">Largest closing speed (m/s) of any penetrating hull point in any substep
/// (plan 105); the session's trigger for the impact check.</param>
public readonly record struct ContactSummary(
    int LoadedContactCount,
    bool AnyBottomedOut,
    double PeakBottomOutClosingSpeed,
    int HullContactCount = 0,
    double PeakHullClosingSpeed = 0);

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
public readonly record struct DriveCommand(double Throttle, double Steer, bool Brake, ISet<string>? BrakeParts = null, bool AntiLockOff = false)
{
    /// <summary>No input.</summary>
    public static DriveCommand None => new(0, 0, false);

    /// <summary>Whether the wheel of <paramref name="partId"/> brakes: the listed parts alone when <see cref="BrakeParts"/> is set (plan 397, per-wheel action groups), else every wheel on <see cref="Brake"/>.</summary>
    public bool BrakesWheel(string partId) => BrakeParts is null ? Brake : BrakeParts.Contains(partId);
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

    /// <summary>[H] Plan 1743: the slip angle (degrees) at which a rolling tyre's sideways grip peaks. The owner's shape: 6 to 10 degrees, midpoint taken.</summary>
    public const double TyrePeakSlipDegrees = 8.0;

    /// <summary>[H] Plan 1743: the slip angle (degrees) at which the sideways grip has fallen to its floor, <see cref="TyreLimitShare"/> of the peak.</summary>
    public const double TyreLimitSlipDegrees = 20.0;

    /// <summary>
    /// [P] Plan 1743: the sideways grip's floor as a share of its peak. The install's stock rover wheel (roverWheelM1.cfg, <c>ModuleWheelBase</c>
    /// with <c>useNewFrictionModel</c>) declares frictionPeak 1.5 and frictionLimit 1.3; their ratio is taken. The slip axis of those
    /// keys is not documented in the install, so only the ratio is read from it, not the slip values.
    /// </summary>
    public const double TyreLimitShare = 1.3 / 1.5;

    /// <summary>[H] Plan 1743: the contact speed (m/s) below which a rolling tyre's sideways grip keeps the stuck-tyre cap (no slip-angle fall-off).</summary>
    public const double TyreSlipSpeedMetresPerSecond = 0.5;

    /// <summary>Plan 1743: standard gravity (m/s²), for a wheel's equal static share of the craft's weight.</summary>
    public const double TyreStandardGravity = 9.80665;

    /// <summary>[H] Plan 1743: grip per newton falls as load^-exponent against the wheel's rated load (tyre practice is roughly 0.1 to 0.2).</summary>
    public const double TyreLoadExponent = 0.15;

    /// <summary>[H] Plan 1743: the load factor's bounds, so a wheel far below its rated load does not gain unbounded grip.</summary>
    public const double TyreLoadFactorMin = 0.8;
    public const double TyreLoadFactorMax = 1.2;

    /// <summary>
    /// Plan 1743: the sideways grip of a rolling tyre as a multiple of its friction coefficient, at this load and slip angle. The slip
    /// term is 1 up to <see cref="TyrePeakSlipDegrees"/>, then falls linearly to <see cref="TyreLimitShare"/> at <see cref="TyreLimitSlipDegrees"/>.
    /// The load term is (load / reference)^-<see cref="TyreLoadExponent"/>, clamped, where the reference is the wheel's equal share of the craft
    /// (its rated load is not used: a stock rover's rating is far above what a wheel carries, which would clamp every stock rover alike).
    /// Stateless and allocation-free; called only for a rolling wheel's sideways force.
    /// </summary>
    public static double TyreSidewaysGripFactor(double normalForce, double referenceLoadNewtons, double slipAngleRadians)
    {
        var loadFactor = 1.0;
        if (referenceLoadNewtons > 0 && normalForce > 0)
            loadFactor = System.Math.Clamp(System.Math.Pow(normalForce / referenceLoadNewtons, -TyreLoadExponent), TyreLoadFactorMin, TyreLoadFactorMax);
        var slipDegrees = slipAngleRadians * (180.0 / System.Math.PI);
        var fall = System.Math.Clamp((slipDegrees - TyrePeakSlipDegrees) / (TyreLimitSlipDegrees - TyrePeakSlipDegrees), 0.0, 1.0);
        return loadFactor * (1.0 - (1.0 - TyreLimitShare) * fall);
    }

    /// <summary>
    /// Numerical ceiling on any one contact's natural frequency, as ω·dt. Springs and dampers stiffer
    /// than this for the element's mass share are clamped so the explicit integrator stays stable.
    /// </summary>
    public const double MaxOmegaDt = 1.0;

    /// <summary>Plan 105: a hull point's downward cast starts this far (m) above the point, so a point already
    /// below the ground still finds it.</summary>
    public const double HullCastLiftMetres = 0.5;

    /// <summary>Plan 105: slack (m) on whether a hull point can reach the ground this step; also the extra
    /// reach of its cast.</summary>
    public const double HullReachMarginMetres = 0.5;

    /// <summary>Plan 105: hull contact stiffness as a fraction of the stability limit for its mass share.
    /// Below 1 so several hull points and the lever arms of a rotating craft stay inside the limit.</summary>
    public const double HullStiffnessFraction = 0.25;

    /// <summary>[H] Plan 105: hull-on-ground friction coefficient (planted path, as a leg).</summary>
    public const double HullFrictionCoefficient = 1.2;

    /// <summary>[H] Plan 419 (owner observation, labelled): kinetic hull friction, slightly under the static value. A hard part on soil or rock holds on about 45 degrees and a slide brakes at about 1 g.</summary>
    public const double HullKineticFrictionCoefficient = 1.05;

    /// <summary>Plan 419: tangential speed (m/s) at and below which the static coefficient applies; kinetic from <see cref="HullKineticSpeedMetresPerSecond"/> up.</summary>
    public const double HullStaticSpeedMetresPerSecond = 0.02;

    /// <summary>Plan 419: tangential speed (m/s) from which the kinetic coefficient applies in full.</summary>
    public const double HullKineticSpeedMetresPerSecond = 0.1;

    /// <summary>Advance by <paramref name="deltaTime"/>, in equal substeps no longer than <see cref="SubstepSeconds"/>.</summary>
    /// <param name="gravityGroundFrame">Every non-contact acceleration (gravity, thrust, aero), ground frame.</param>
    /// <param name="elementStates">Per-element state, read (anchors) and replaced. Same length as <paramref name="elements"/>.</param>
    /// <param name="externalTorqueVesselFrame">Every non-contact torque (reaction wheels, RCS, aero), vessel frame.</param>
    /// <param name="elementProbes">Optional per-element probe that replaces <paramref name="probe"/> for that
    /// element (plan 069: the site collider under it, composed with the shared probe by the caller). Null
    /// entries use the shared probe.</param>
    /// <param name="hullPointsVesselFrame">Plan 105: the craft's hull points, vessel frame, relative to the CoM
    /// (<see cref="VesselCollisionShape.SupportPoints"/>). Each is a push-only contact against the shared probe's
    /// ground; null or empty for none.</param>
    /// <param name="hullStates">Per-hull-point state (friction anchor), read and replaced. Same length as
    /// <paramref name="hullPointsVesselFrame"/>; required when that is non-empty.</param>
    /// <param name="hullProbe">Plan 115: replaces <paramref name="probe"/> for the hull points (a roof plane
    /// preferred over the terrain). Null uses the shared probe.</param>
    /// <param name="hullProbes">Plan 149: optional per-hull-point probe, parallel to
    /// <paramref name="hullPointsVesselFrame"/>, that replaces <paramref name="hullProbe"/> (or the shared probe) for
    /// that point's own cast: a building top the point itself found. Null entries, or a null array, fall back.</param>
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
        IReadOnlyList<IGroundProbe?>? elementProbes = null,
        IReadOnlyList<Vec3>? hullPointsVesselFrame = null,
        ContactElementState[]? hullStates = null,
        IGroundProbe? hullProbe = null,
        IReadOnlyList<IGroundProbe?>? hullProbes = null,
        double springReferenceAcceleration = 0.0,
        HullPlaneCache? hullPlaneCache = null,
        int[]? hullOwners = null)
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
        var hullCount = hullPointsVesselFrame?.Count ?? 0;
        if (hullCount > 0 && (hullStates is null || hullStates.Length != hullCount))
            throw new ArgumentException("One state per hull point.", nameof(hullStates));
        if (deltaTime <= 0)
            return (state, Summarise(elementStates, false, 0, hullStates, hullCount, 0));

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
        // Plan 1737: a tyre with a width also has its two shoulders cast (index 2i: the low face, 2i+1: the high face), each on its own plane.
        var shoulderPlanes = new PlaneGroundProbe?[elements.Count * 2];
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
            // Plan 1742: the centre candidate is cast from the tyre's centre (the midpoint of its faces along the axle), not from the cast line on the
            // part's origin, which can sit a metre outside the tyre (TR-2L: origin 0.5 m beyond the outer face). The line keeps its direction.
            var centre = HasTyreWidth(e) ? anchor + state.Attitude.Rotate(e.TyreAxleVesselFrame) * TyreCentreMetres(e) : anchor;
            planes[i] = elementProbe.TryCast(centre, axis, reach, out var hit) ? new PlaneGroundProbe(hit.Point, hit.Normal) : null;
            if (HasTyreWidth(e))
            {
                var axleGround = state.Attitude.Rotate(e.TyreAxleVesselFrame);
                for (var face = 0; face < 2; face++)
                {
                    var shoulder = anchor + axleGround * (face == 0 ? e.TyreLateralMinMetres : e.TyreLateralMaxMetres);
                    shoulderPlanes[2 * i + face] = elementProbe.TryCast(shoulder, axis, reach, out var shoulderHit)
                        ? new PlaneGroundProbe(shoulderHit.Point, shoulderHit.Normal) : null;
                }
            }
        }

        // Plan 1742: a wheel's tyre body (a hull point owned by a wheel element, see hullOwners) takes part only while the wheel's own suspension is not
        // carrying it and the suspension points away from the ground (a leaning wheel). Upright, the spring carries the wheel as before, and its tyre
        // body is not cast at all (a point of weight 0 is never read by the force, so its plane is not needed).
        var hullWeight = hullCount > 0 && hullOwners is not null ? TyreBodyWeights(state, gravityGroundFrame, elements, elementStates, hullOwners, hullCount) : null;
        // Plan 105: hull planes, cached once per outer step like the element planes. Ground frame throughout.
        var castLap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        HullPlane[]? hullPlanes = null;
        if (hullCount > 0)
        {
            if (hullPlaneCache is not null && hullPlaneCache.TryReuse(state, hullPointsVesselFrame!, hullProbe ?? probe, hullProbes, hullWeight) is { } reused)
                hullPlanes = reused;
            else
            {
                hullPlanes = CastHullPlanes(state, hullPointsVesselFrame!, hullProbe ?? probe, deltaTime, hullProbes, hullWeight);
                hullPlaneCache?.Store(state, hullPointsVesselFrame!, hullProbe ?? probe, hullProbes, hullPlanes, hullWeight);
            }
        }
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("gc.cast-hull", ref castLap);
        var hullPenetration = hullCount > 0 ? new double[hullCount] : null;
        var peakHullClosing = 0.0;

        for (var s = 0; s < substeps; s++)
        {
            var force = gravityGroundFrame * massKg;
            var torqueGround = Vec3.Zero;
            var omegaGround = state.Attitude.Rotate(state.AngularVelocity);
            var driveThrottle = throttle * TractionLimit(elements, elementStates, throttle, SlopeCosine(elementStates, gravityGroundFrame));

            for (var i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var previous = elementStates[i];
                var anchor = state.Position + state.Attitude.Rotate(e.AnchorVesselFrame);
                var axis = state.Attitude.Rotate(e.AxisVesselFrame);
                var reach = e.TravelMetres + e.RadiusMetres;

                // Plan 1737: a tyre with a width is cast at its centre and at each shoulder (its two faces along the axle), and the wheel rests on the
                // deepest of the three: a leaning tyre touches on its low edge, and its contact point, normal and penetration are that edge's. Upright on
                // flat ground the shoulders tie with the centre (no tie-break to a shoulder), so the contact stays at the centre as before.
                // Plan 1742: the centre candidate is cast from the tyre's centre (see above), and the shoulders are cast from their faces. A continuous blend
                // of the candidates was tried and refuted (docs/plans/1742-solid-tyre-body.md): it moved the contact point on flat ground and broke the
                // moon driving and the braked slope, so the deepest candidate is taken whole, as in plan 1737.
                var found = false;
                var deepest = double.NegativeInfinity;
                GroundHit hit = default;
                var candidates = HasTyreWidth(e) ? 3 : 1;
                var axleGroundNow = HasTyreWidth(e) ? state.Attitude.Rotate(e.TyreAxleVesselFrame) : Vec3.Zero;
                for (var which = 0; which < candidates; which++)
                {
                    PlaneGroundProbe? candidatePlane;
                    var origin = HasTyreWidth(e) ? anchor + axleGroundNow * TyreCentreMetres(e) : anchor;
                    if (which == 0)
                        candidatePlane = planes[i];
                    else
                    {
                        candidatePlane = shoulderPlanes[2 * i + which - 1];
                        origin = anchor + axleGroundNow * (which == 1 ? e.TyreLateralMinMetres : e.TyreLateralMaxMetres);
                    }
                    if (candidatePlane is not { } cp || !cp.TryCast(origin, axis, reach, out var candidateHit))
                        continue;
                    var depth = reach - candidateHit.Distance;
                    if (!found || depth > deepest + (which == 0 ? ShoulderTieMetres : ShoulderSwitchMetres))
                    {
                        found = true;
                        deepest = depth;
                        hit = candidateHit;
                    }
                }
                if (!found)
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

                // Plan 341: the spring that carries this share of the weight at the local gravity sags by SagConstant / springRatio of its travel
                // (never stiffer than the rated-load spring), so a light rover keeps all its wheels on rough ground. The damper follows the same spring.
                var springN = e.SpringNPerMetre;
                var damperN = e.DamperNSecPerMetre;
                if (springReferenceAcceleration > 0 && e.SpringRatio > 0 && e.TravelMetres > 0 && e.Kind != WheelKind.Leg)
                {
                    var loaded = WheelSuspension.LoadSpringConstant(e.SpringRatio, massShare, springReferenceAcceleration, e.TravelMetres);
                    if (loaded < springN)
                    {
                        springN = loaded;
                        damperN = WheelSuspension.DamperCoefficient(e.DamperRatio, springN, massShare);
                    }
                }
                var k = System.Math.Min(springN, MaxStiffness(massShare, dt));
                var c = System.Math.Min(damperN, MaxDamping(massShare, dt));
                var damperForce = c * closing;
                // Plan 440 [H, owner design choice]: a leg's damper force is capped at a share of its rated load, as a strut's relief valve
                // would. A landing leg's damper ratio is 2.2 times the critical damping, so the first instant of a 2 m/s touchdown carried 184 kN
                // on a leg that breaks at 150 kN. Slow closing (resting, rocking) is far under the cap and keeps its full damping.
                if (e.Kind == WheelKind.Leg && e.MaximumLoadNewtons > 0)
                    damperForce = System.Math.Min(damperForce, ContactElement.LegDamperForceFraction * e.MaximumLoadNewtons);
                var normalForce = k * compression + damperForce;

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
                    e, previous, n, p, vTangent, normalForce, massShare, dt, driveThrottle, steer, command.BrakesWheel(e.PartId), state.Attitude, !command.AntiLockOff);

                var total = n * normalForce + friction;
                force += total;
                torqueGround += Vec3.Cross(r, total);

                elementStates[i] = new ContactElementState(
                    true, compression, e.TravelMetres, normalForce, vTangent.Magnitude, n, bottomed, hasAnchor, anchorPoint);
            }

            if (hullPlanes is not null)
                peakHullClosing = System.Math.Max(peakHullClosing, HullContacts(
                    state, massKg, momentOfInertia, dt, hullPointsVesselFrame!, hullStates!, hullPlanes, hullPenetration!, hullWeight,
                    omegaGround, ref force, ref torqueGround));

            var velocity = state.Velocity + force / massKg * dt;
            var position = state.Position + velocity * dt;
            var torqueVessel = state.Attitude.Inverse.Rotate(torqueGround) + externalTorqueVesselFrame;
            var attitude = AttitudeState.Integrate(
                new AttitudeState(state.Attitude, state.AngularVelocity), torqueVessel, momentOfInertia, dt);
            state = new GroundContactState(position, velocity, attitude.Orientation, attitude.AngularVelocity);
        }

        return (state, Summarise(elementStates, anyBottom, peakClosing, hullStates, hullCount, peakHullClosing));
    }

    /// <summary>
    /// Plan 1742: the cosine of the tilt (suspension axis against the ground's down) from which a wheel's tyre body starts to take part. 30 degrees:
    /// normal driving (a few degrees) never reaches it, so the springs carry every upright wheel as before.
    /// </summary>
    public const double TyreBodyTiltCos = 0.8660254037844386;

    /// <summary>Plan 1742: the cosine band over which the tyre body's weight rises from 0 (at <see cref="TyreBodyTiltCos"/>) to 1 (10 degrees further on).</summary>
    public const double TyreBodyTiltBandCos = 0.1;

    /// <summary>Plan 1742: a wheel's suspension compression over which its tyre body's weight falls from 1 to 0 (the body hands over to the spring).</summary>
    public const double TyreBodyHandoverMetres = 0.01;

    /// <summary>
    /// Plan 1742: for each hull point, the weight its contact force takes this outer step, 0 to 1. A point whose owner is a wheel element (<paramref name="hullOwners"/>
    /// at or above zero) weighs by how far the suspension points from the ground's down (0 upright, 1 from 40 degrees) and by how little its suspension
    /// carries the wheel (1 when airborne, 0 at <see cref="TyreBodyHandoverMetres"/> of compression). Both are continuous, so the force is continuous in the
    /// lean and in the compression: a boolean gate kicked the wheel when it switched. Every other point (owner -2 for the craft's hull, -1 for a broken
    /// wheel's tyre) weighs 1.
    /// </summary>
    private static double[] TyreBodyWeights(GroundContactState state, Vec3 gravityGroundFrame, IReadOnlyList<ContactElement> elements,
        ContactElementState[] elementStates, int[] hullOwners, int hullCount)
    {
        var weight = new double[hullCount];
        var gravityMagnitude = gravityGroundFrame.Magnitude;
        // Plan 1809 (roll test): the lean is measured against the local vertical, towards the body's centre (state.Position is body-fixed,
        // about the body's centre). gravityGroundFrame is every non-contact acceleration, lift and thrust included, so a plane taking off
        // read its level wheels as leaning (tilt 1.0), and the tyre bodies took the whole load as the springs unloaded: a drag and a
        // yaw step of 4.3 degrees of surface on the roll.
        var radial = state.Position.Magnitude;
        var down = radial > 0 ? state.Position * (-1.0 / radial)
            : gravityMagnitude > 0 ? gravityGroundFrame * (1.0 / gravityMagnitude) : Vec3.Zero;
        for (var j = 0; j < hullCount; j++)
        {
            weight[j] = 1.0;
            var owner = j < hullOwners.Length ? hullOwners[j] : -2;
            if (owner < 0 || owner >= elements.Count)
                continue;
            var tilt = 1.0;
            if (gravityMagnitude > 0)
            {
                var axisGround = state.Attitude.Rotate(elements[owner].AxisVesselFrame);
                tilt = System.Math.Clamp((TyreBodyTiltCos - Vec3.Dot(axisGround, down)) / TyreBodyTiltBandCos, 0.0, 1.0);
            }
            var suspension = elementStates[owner].InContact
                ? 1.0 - System.Math.Clamp(elementStates[owner].CompressionMetres / TyreBodyHandoverMetres, 0.0, 1.0)
                : 1.0;
            weight[j] = tilt * suspension;
        }
        return weight;
    }

    /// <summary>Plan 1737: a shoulder takes the contact from the centre only when it is deeper by more than this (a tie on flat ground keeps the centre).</summary>
    public const double ShoulderTieMetres = 1e-9;

    /// <summary>Plan 1809: a shoulder must be deeper than the contact found so far by this much to take it (metres).</summary>
    public const double ShoulderSwitchMetres = 0.001;

    /// <summary>Plan 1737: whether an element's tyre has a width (its faces along the axle differ), so it has shoulder casts.</summary>
    private static bool HasTyreWidth(in ContactElement e) => e.TyreLateralMaxMetres > e.TyreLateralMinMetres;

    /// <summary>Plan 1742: the tyre's centre along its axle from the cast line: the midpoint of its two faces (0 for a body with no tyre width).</summary>
    private static double TyreCentreMetres(in ContactElement e) => 0.5 * (e.TyreLateralMinMetres + e.TyreLateralMaxMetres);

    /// <summary>Plan 341: the leading wheels' share of the wheel load below which the drive starts to be cut (the front wheels are about to lift).</summary>
    public const double LeadLoadFullDriveShare = 0.16;

    /// <summary>Plan 341: the leading wheels' share of the wheel load at and below which the drive is cut completely.</summary>
    public const double LeadLoadNoDriveShare = 0.07;

    /// <summary>
    /// Plan 341, traction control [H]: a drive force below the centre of mass pitches the craft up, and on a low-gravity body the motors can
    /// outdo the grip (full throttle on the moon stood a rover on its tail with its front wheels in the air). The drive of a craft with driven
    /// wheels at two or more places along its heading is scaled by how much of the wheel load the leading wheels still carry: full above
    /// <see cref="LeadLoadFullDriveShare"/>, none at <see cref="LeadLoadNoDriveShare"/>. The load is last substep's.
    /// </summary>
    public static double TractionLimit(IReadOnlyList<ContactElement> elements, ContactElementState[] states, double throttle, double slopeCosine = 1.0)
    {
        if (System.Math.Abs(throttle) < 1e-6)
            return 1.0;
        var heading = Vec3.Zero;
        foreach (var e in elements)
            if (e.Kind == WheelKind.Motorized)
            {
                heading = e.ForwardVesselFrame;
                break;
            }
        if (heading.SqrMagnitude < 0.5)
            return 1.0;
        heading *= System.Math.Sign(throttle);
        double min = double.MaxValue, max = double.MinValue, total = 0;
        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i].Kind == WheelKind.Leg)
                continue;
            var along = Vec3.Dot(elements[i].AnchorVesselFrame, heading);
            min = System.Math.Min(min, along);
            max = System.Math.Max(max, along);
        }
        if (max - min < 0.3)
            return 1.0;
        var mid = 0.5 * (min + max);
        double lead = 0;
        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i].Kind == WheelKind.Leg || !states[i].InContact)
                continue;
            total += states[i].LoadNewtons;
            if (Vec3.Dot(elements[i].AnchorVesselFrame, heading) > mid)
                lead += states[i].LoadNewtons;
        }
        if (total <= 0)
            return 1.0;
        var share = lead / total;
        // On a slope the weight moves to the downhill wheels by itself (and a craft climbing it should not be held back for that), so the shares that count shrink to nothing between a 20 degree slope (cosine 0.94) and a 45 degree one (0.71).
        var slope = System.Math.Clamp((slopeCosine - 0.7) / 0.25, 0.0, 1.0);
        if (slope <= 1e-3)
            return 1.0;
        var full = LeadLoadFullDriveShare * slope;
        var none = LeadLoadNoDriveShare * slope;
        return System.Math.Clamp((share - none) / (full - none), 0.0, 1.0);
    }

    /// <summary>Cosine of the slope the craft stands on: the ground normal of a loaded wheel against the opposite of the non-contact acceleration (gravity). 1 when no wheel is down.</summary>
    private static double SlopeCosine(ContactElementState[] states, Vec3 gravityGroundFrame)
    {
        if (gravityGroundFrame.SqrMagnitude < 1e-12)
            return 1.0;
        var up = -gravityGroundFrame.Normalized;
        foreach (var st in states)
            if (st.InContact && st.NormalGroundFrame.SqrMagnitude > 0.5)
                return Vec3.Dot(st.NormalGroundFrame.Normalized, up);
        return 1.0;
    }

    /// <summary>A hull point's cached ground plane: a point on it and its unit normal, ground frame.</summary>
    internal readonly record struct HullPlane(bool Valid, Vec3 Point, Vec3 Normal);

    /// <summary>
    /// Plan 1481: the hull planes of a craft that is standing still are the planes of the step before (each is a cast against the terrain and the
    /// site's colliders, 50 to 60 microseconds, and a craft of 30 to 40 hull points made 1.2 to 1.7 ms of every frame of them). A step reuses them while the
    /// hull points are the same list, the craft has not moved more than <see cref="MaxMoveMetres"/> or turned more than <see cref="MinAttitudeDot"/> since
    /// they were cast, it is slower than <see cref="MaxSpeed"/> and no point's own probe changed, and casts again at least every
    /// <see cref="MaxAge"/> steps (the terrain under a craft can refine, a site collider can move).
    /// </summary>
    public sealed class HullPlaneCache
    {
        /// <summary>Metres the craft may drift from where the planes were cast (a plane is read as tangent over this distance).</summary>
        public const double MaxMoveMetres = 5e-4;
        /// <summary>Smallest dot of the quaternions of the cast and the step (1 - 1e-9 is a turn of 6e-5 rad, 0.2 mm at 3 m).</summary>
        public const double MinAttitudeDot = 1.0 - 1e-9;
        /// <summary>Fastest the craft's own and its points' speed may be (m/s).</summary>
        public const double MaxSpeed = 0.02;
        /// <summary>Most consecutive steps that reuse one cast.</summary>
        public const int MaxAge = 10;

        private HullPlane[]? _planes;
        private Vec3 _position;
        private Quat _attitude;
        private IReadOnlyList<Vec3>? _points;
        private IReadOnlyList<IGroundProbe?>? _pointProbes;
        private int _age;
        private bool[]? _active;

        /// <summary>Casts made and reused (for the tests and the profile).</summary>
        public int Casts { get; private set; }
        /// <summary>Steps that reused a cast.</summary>
        public int Reuses { get; private set; }

        internal HullPlane[]? TryReuse(in GroundContactState state, IReadOnlyList<Vec3> points, IGroundProbe probe, IReadOnlyList<IGroundProbe?>? pointProbes,
            double[]? weight = null)
        {
            if (_planes is null || _age >= MaxAge || !ReferenceEquals(points, _points) || _planes.Length != points.Count)
                return null;
            if (!SameProbes(probe, pointProbes) || !SameActive(weight))
                return null;
            if ((state.Position - _position).SqrMagnitude > MaxMoveMetres * MaxMoveMetres)
                return null;
            if (System.Math.Abs(state.Attitude.X * _attitude.X + state.Attitude.Y * _attitude.Y + state.Attitude.Z * _attitude.Z + state.Attitude.W * _attitude.W) < MinAttitudeDot)
                return null;
            if (state.Velocity.Magnitude > MaxSpeed || state.AngularVelocity.Magnitude * 10.0 > MaxSpeed)
                return null;
            ++_age;
            ++Reuses;
            return _planes;
        }

        internal void Store(in GroundContactState state, IReadOnlyList<Vec3> points, IGroundProbe probe, IReadOnlyList<IGroundProbe?>? pointProbes, HullPlane[] planes,
            double[]? weight = null)
        {
            _planes = planes;
            _position = state.Position;
            _attitude = state.Attitude;
            _points = points;
            _pointProbes = pointProbes;
            _active = weight is null ? null : System.Array.ConvertAll(weight, w => w > 0);
            _age = 0;
            ++Casts;
        }

        /// <summary>Plan 1742: whether the points that were cast are the points the step needs (a point of weight 0 is not cast).</summary>
        private bool SameActive(double[]? weight)
        {
            if (weight is null)
                return _active is null;
            if (_active is null || _active.Length != weight.Length)
                return false;
            for (var i = 0; i < weight.Length; i++)
                if (_active[i] != weight[i] > 0)
                    return false;
            return true;
        }

        private bool SameProbes(IGroundProbe probe, IReadOnlyList<IGroundProbe?>? pointProbes)
        {
            if (pointProbes is null != _pointProbes is null)
                return false;
            if (pointProbes is null)
                return true;
            // The probes a session makes are new objects every step; only the ones that look at a site's own surface (non-null) count as a change of what is under the craft,
            // and those are compared by reference.
            if (pointProbes.Count != _pointProbes!.Count)
                return false;
            for (var i = 0; i < pointProbes.Count; i++)
                if ((pointProbes[i] is null) != (_pointProbes[i] is null))
                    return false;
            return true;
        }
    }

    /// <summary>
    /// Plan 105: cast one plane per hull point that could reach the ground this outer step. All vectors are in
    /// the ground frame; <c>down</c> is radial (the ground frame is body-fixed and body-centred). A single cast
    /// from the CoM along down gives a local plane that gates the points (a point whose height above it exceeds
    /// what it can travel this step plus <see cref="HullReachMarginMetres"/> is skipped); each remaining point
    /// casts from <see cref="HullCastLiftMetres"/> above itself along down. [P] The gating plane is the ground
    /// under the CoM extended over the craft.
    /// </summary>
    private static HullPlane[] CastHullPlanes(
        in GroundContactState state, IReadOnlyList<Vec3> hullPoints, IGroundProbe probe, double deltaTime,
        IReadOnlyList<IGroundProbe?>? pointProbes = null, double[]? weight = null)
    {
        var planes = new HullPlane[hullPoints.Count];
        var down = state.Position.SqrMagnitude > 1e-12 ? -state.Position.Normalized : -Vec3.UnitY;
        var up = -down;
        var omega = state.Attitude.Rotate(state.AngularVelocity);

        var radius = 0.0;
        foreach (var hp in hullPoints)
            radius = System.Math.Max(radius, hp.Magnitude);
        var travel = (state.Velocity.Magnitude + omega.Magnitude * radius) * deltaTime;
        // Twice the hull radius: on a slope the surface can be nearer along its normal than along down.
        // The CoM itself may start underground (a spawn or teleport): when the plain cast finds nothing, one more
        // is made from HullDeepProbeLiftMetres above it.
        var haveCentre = CastFromAbove(probe, state.Position, up, down, 0.0, 2.0 * (radius + travel) + HullReachMarginMetres,
            HullDeepProbeLiftMetres, out var centreHit);
        // Plan 149: with no per-point probe a missing centre hit means nothing is in reach, as before.
        if (!haveCentre && pointProbes is null)
            return planes;

        for (var i = 0; i < hullPoints.Count; i++)
        {
            // Plan 1742: a point of weight 0 (an upright wheel's tyre body) is never read by the step, so it is not cast.
            if (weight is not null && i < weight.Length && weight[i] <= 0)
                continue;
            var r = state.Attitude.Rotate(hullPoints[i]);
            var point = state.Position + r;
            var travelled = (state.Velocity + Vec3.Cross(omega, r)).Magnitude * deltaTime;
            // Plan 149: a point's own probe (a building top it found itself) replaces the shared one for its cast and
            // is not gated by the plane under the CoM: that plane is the terrain, and the building top it stands on can
            // be metres above it (or the terrain metres out of the centre cast's reach).
            var ownProbe = pointProbes is { } pp && i < pp.Count ? pp[i] : null;
            var height = haveCentre ? Vec3.Dot(point - centreHit.Point, centreHit.Normal) : 0.0;
            if (ownProbe is null && height > travelled + HullReachMarginMetres)
                continue;
            if (ownProbe is null && !haveCentre)
                continue;

            // Cast from at least the point's own depth below the gating plane plus the lift, so a point that
            // starts underground still finds the surface above it instead of a bogus plane at its own origin.
            var lift = System.Math.Max(HullCastLiftMetres, HullCastLiftMetres - height);
            if (CastFromAbove(ownProbe ?? probe, point, up, down, lift, travelled + HullReachMarginMetres, 0.0, out var hit))
                planes[i] = new HullPlane(true, hit.Point, hit.Normal);
        }
        return planes;
    }

    /// <summary>Most times the cast origin's lift is doubled while the origin is still underground.</summary>
    private const int MaxHullLiftDoublings = 8;

    /// <summary>Plan 105: lift (m) of the one retry cast made when the CoM's own cast finds nothing.</summary>
    public const double HullDeepProbeLiftMetres = 8.0;

    /// <summary>
    /// Cast along <paramref name="down"/> from <paramref name="lift"/> above <paramref name="point"/> (ground
    /// frame, <paramref name="up"/> = -down), reaching <paramref name="below"/> past the point. A probe reports an
    /// origin that is already underground as a hit at distance 0 on the origin itself, which is no plane; when
    /// that happens the lift is doubled (a point that started 2 m under the ground needs a 4 m lift from the
    /// 0.5 m start: 0.5, 1, 2, 4) until the origin clears the surface or <see cref="MaxHullLiftDoublings"/> is
    /// spent. A spawn or teleport below the ground therefore still finds the real surface above it. A zero
    /// <paramref name="lift"/> starts at <see cref="HullCastLiftMetres"/> once the origin is found underground.
    /// A probe also finds nothing when the origin is underground by more than its reach, so with
    /// <paramref name="retryLift"/> above 0 a failed first cast is repeated once from that lift.
    /// </summary>
    private static bool CastFromAbove(
        IGroundProbe probe, Vec3 point, Vec3 up, Vec3 down, double lift, double below, double retryLift, out GroundHit hit)
    {
        hit = default;
        var current = lift;
        var retried = retryLift <= 0;
        for (var attempt = 0; attempt <= MaxHullLiftDoublings; attempt++)
        {
            if (!probe.TryCast(point + up * current, down, current + below, out hit))
            {
                if (retried)
                    return false;
                retried = true;
                current = retryLift;
                continue;
            }
            if (hit.Distance > 1e-9)
                return true;
            current = current > 0 ? current * 2.0 : HullCastLiftMetres;
        }
        return false;
    }

    /// <summary>
    /// Plan 105: one substep of hull contact. Adds the contact forces to <paramref name="force"/> (ground frame)
    /// and their moments about the CoM to <paramref name="torqueGround"/> (ground frame), replaces
    /// <paramref name="hullStates"/>, and returns the largest closing speed (m/s) among the penetrating points.
    /// Penetration is the depth below the cached plane measured along its normal. A point's force is push-only:
    /// a spring on the penetration plus critical damping, both capped by the stability limits for the mass share
    /// (the craft's mass over the number of points currently penetrating), and by
    /// <see cref="MaxDepenetrationSpeed"/>; friction is the planted (leg) rule at
    /// <see cref="HullFrictionCoefficient"/>.
    /// </summary>
    private static double HullContacts(
        in GroundContactState state, double massKg, double momentOfInertia, double dt, IReadOnlyList<Vec3> hullPoints,
        ContactElementState[] hullStates, HullPlane[] planes, double[] penetration, double[]? weight, Vec3 omegaGround,
        ref Vec3 force, ref Vec3 torqueGround)
    {
        var penetrating = 0;
        for (var i = 0; i < planes.Length; i++)
        {
            penetration[i] = 0;
            if (!planes[i].Valid || weight is not null && weight[i] <= 0)
                continue;
            var point = state.Position + state.Attitude.Rotate(hullPoints[i]);
            var pen = -Vec3.Dot(point - planes[i].Point, planes[i].Normal);
            if (pen > 0)
            {
                penetration[i] = pen;
                penetrating++;
            }
        }

        var share = massKg / System.Math.Max(1, penetrating);
        var peakClosing = 0.0;
        for (var i = 0; i < planes.Length; i++)
        {
            var previous = hullStates[i];
            var pen = penetration[i];
            if (pen <= 0)
            {
                hullStates[i] = new ContactElementState(false, 0, 0, 0, 0, Vec3.Zero, false, false, Vec3.Zero);
                continue;
            }

            var n = planes[i].Normal;
            var r = state.Attitude.Rotate(hullPoints[i]);
            var point = state.Position + r;
            var vPoint = state.Velocity + Vec3.Cross(omegaGround, r);
            var closing = -Vec3.Dot(vPoint, n);
            if (closing > 0)
                peakClosing = System.Math.Max(peakClosing, closing);

            // Effective mass at the point: the mass share in series with the rotational inertia seen through the
            // lever arm (|r|^2 / I bounds |r x d|^2 / I for any direction d). A contact at the end of a long
            // lever on a craft with a small moment of inertia is lighter than its mass share, and the
            // explicit damper and spring limits must be taken against that.
            var eff = 1.0 / (1.0 / share + r.SqrMagnitude / momentOfInertia);
            var k = MaxStiffness(eff, dt) * HullStiffnessFraction;
            var c = System.Math.Min(2.0 * System.Math.Sqrt(k * eff), MaxDamping(eff, dt));
            var normalForce = k * pen + c * closing;
            // Never push out faster than MaxDepenetrationSpeed beyond cancelling the closing speed.
            var cap = eff * (closing + MaxDepenetrationSpeed) / dt;
            normalForce = System.Math.Clamp(normalForce, 0.0, System.Math.Max(0.0, cap));
            if (weight is not null)
                normalForce *= weight[i];

            // Friction at the ground point under the hull point (projection along the normal).
            var ground = point + n * pen;
            var vTangent = vPoint - n * Vec3.Dot(vPoint, n);
            var hasAnchor = false;
            var anchorPoint = Vec3.Zero;
            var friction = Vec3.Zero;
            if (normalForce > 0)
            {
                var slideBlend = System.Math.Clamp((vTangent.Magnitude - HullStaticSpeedMetresPerSecond) / (HullKineticSpeedMetresPerSecond - HullStaticSpeedMetresPerSecond), 0.0, 1.0);
                var limit = (HullFrictionCoefficient + (HullKineticFrictionCoefficient - HullFrictionCoefficient) * slideBlend) * normalForce;
                var kStick = System.Math.Min(normalForce / StickLengthMetres, MaxStiffness(eff, dt));
                var cStick = System.Math.Min(2.0 * System.Math.Sqrt(kStick * eff), MaxDamping(eff, dt));
                var anchor = previous.HasAnchor ? previous.AnchorGroundFrame : ground;
                var offset = ground - anchor;
                offset -= n * Vec3.Dot(offset, n);
                (friction, hasAnchor, anchorPoint) = Saturate(
                    -offset * kStick - vTangent * cStick, limit, ground, anchor, kStick);
            }

            var total = n * normalForce + friction;
            force += total;
            torqueGround += Vec3.Cross(r, total);
            hullStates[i] = new ContactElementState(true, pen, 0, normalForce, vTangent.Magnitude, n, false, hasAnchor, anchorPoint);
        }
        return peakClosing;
    }

    /// <summary>Stiffness at which a mass share oscillates at <see cref="MaxOmegaDt"/> per substep.</summary>
    private static double MaxStiffness(double massShare, double dt) => massShare * (MaxOmegaDt / dt) * (MaxOmegaDt / dt);

    /// <summary>Damping at which the explicit damper term stays below its stability limit (c·dt/m ≤ 1).</summary>
    private static double MaxDamping(double massShare, double dt) => massShare / dt;

    private static (Vec3 Force, bool HasAnchor, Vec3 Anchor) Friction(
        in ContactElement e, in ContactElementState previous, Vec3 n, Vec3 p, Vec3 vTangent,
        double normalForce, double massShare, double dt, double throttle, double steer, bool brake, Quat attitude, bool antiLock)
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
                : SaturateBrake(e, n, p, f, offset, kStick, limit, attitude, steer, antiLock);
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
            // Plan 333: the motor's torque curve already runs to zero near the top speed, so tapering it again took the top speed
            // of a RoveMax M1 down to about 18 m/s. The linear taper stays only for a motor with no curve.
            var taper = e.DriveTorqueCurve is not null ? 1.0 : 1.0 - System.Math.Clamp(forwardSpeed / e.MaxSpeedMetresPerSecond, 0.0, 1.0);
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
        // Plan 1743: the sideways grip follows the tyre's slip angle (the contact's sideways speed over its forward speed) and the load it carries.
        // A stuck tyre has no slip, so its cap is the load term alone; the ellipse still takes the longitudinal force out of the same budget.
        // Below TyreSlipSpeedMetresPerSecond the contact is parked or creeping, and its angle is not a slip angle (a parked wheel's jitter reads as 90 degrees).
        var vLat = Vec3.Dot(vTangent, lat);
        var slipAngle = vTangent.Magnitude < TyreSlipSpeedMetresPerSecond ? 0.0 : System.Math.Atan2(System.Math.Abs(vLat), System.Math.Abs(vLong));
        var gripLimit = limit * TyreSidewaysGripFactor(normalForce, massShare * TyreStandardGravity, slipAngle);
        var lateralCap = System.Math.Sqrt(System.Math.Max(0.0, gripLimit * gripLimit - longitudinal * longitudinal));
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
        Quat attitude, double steer, bool antiLock)
    {
        // Braked wheel: longitudinal hold limited by the brake as well as by grip; lateral by grip.
        var (fwd, lat) = Heading(e, n, attitude, steer, 0.0);
        var fLong = Vec3.Dot(f, fwd);
        var fLat = Vec3.Dot(f, lat);
        var longCap = System.Math.Min(limit, e.BrakeForceLimitNewtons);
        if (e.AntiLock && antiLock)
        {
            // Plan 802 (owner design choice): anti-lock. A locked wheel spends all its grip along the track and has none left to
            // hold sideways, so the craft slides and swings round. The brake takes torque off instead: it stays short of the grip
            // peak (AntiLockGripShare) and gives the sideways demand its share of the friction circle first. It only lowers
            // the cap, so the brake setting stays the upper bound. Stateless and O(1) per braked wheel.
            // The sideways claim is bounded (AntiLockLateralShare) so a craft sliding sideways cannot starve the brake of all its grip.
            var latDemand = System.Math.Min(System.Math.Abs(fLat), ContactElement.AntiLockLateralShare * limit);
            var circleLeft = System.Math.Sqrt(System.Math.Max(0.0, limit * limit - latDemand * latDemand));
            longCap = System.Math.Min(longCap, System.Math.Min(ContactElement.AntiLockGripShare * limit, circleLeft));
        }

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

    // A positive steer command turns the craft to the pilot's right, a clockwise turn seen from above, which is a NEGATIVE right-handed rotation about the
    // ground normal in this right-handed frame (plan 278 corrected plan 227, which took the display's axis swap for a mirror that reverses turn sense; a swap
    // of axis labels reverses no rotation, so the positive rotation it used turned every craft left: the heading fell while the steer key said right).
    // Positive steer is also the sign of the wheel's posed angle (the hinge's +Y turn of PartPoseRules is a right turn), so wheel and craft agree.
    // The rotation is in the ground frame, so rover and SPH craft agree.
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

    private static ContactSummary Summarise(
        ContactElementState[] states, bool anyBottom, double peakClosing,
        ContactElementState[]? hullStates = null, int hullCount = 0, double peakHullClosing = 0)
    {
        var loaded = 0;
        foreach (var s in states)
            if (s.InContact && s.LoadNewtons > 0)
                loaded++;
        var hullLoaded = 0;
        for (var i = 0; i < hullCount; i++)
            if (hullStates![i].InContact && hullStates[i].LoadNewtons > 0)
                hullLoaded++;
        return new ContactSummary(loaded, anyBottom, peakClosing, hullLoaded, peakHullClosing);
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
    string SurfaceSource = "none",
    // Plan 1734: the rolling direction the drive and the spin use for this wheel (the element's ForwardVesselFrame), so a harness reads the same sense the sim does.
    Vec3 ForwardVesselFrame = default);
