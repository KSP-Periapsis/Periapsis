// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Player flight command for one step: throttle, kinematic attitude, body rates, stage pulse.
/// Immutable. Throttle is clamped to [0, 1] on construction.
/// </summary>
/// <remarks>
/// Body axes (right-handed):
/// <list type="bullet">
/// <item>forward (thruster axis) = <c>Attitude.Rotate(+Z)</c></item>
/// <item>up = <c>Attitude.Rotate(+Y)</c></item>
/// <item><c>Attitude.Rotate(+X)</c> = up × forward. In a right-handed frame that is the pilot's <b>left</b>: the craft file's numbers are the game's
/// left-handed ones read right-handed, so the vessel on screen is this frame with X mirrored (docs/23 §1.2) and the pilot's right is
/// forward × up = −X. The name <c>Right</c> below keeps the file's reading (the +X axis); never use it to mean the pilot's right.</item>
/// </list>
/// Rates are the player's commands, positive in the direction the key's name says (plan 278, measured against the physical right,
/// <c>TurnDirection278Tests</c>): <see cref="PitchRate"/> positive takes the nose down (a right-handed turn about +X, from identity forward (+Z) toward −Y);
/// <see cref="YawRate"/> positive turns the nose to the pilot's right, a clockwise turn seen from above, which is a right-handed turn about −Y (<see cref="BodyRate"/>
/// negates it, and the wheel steering reads the same sign: positive steers right); <see cref="RollRate"/> positive takes the right wing down, a right-handed turn about +Z.
/// </remarks>
public readonly record struct FlightControls(
    double Throttle,
    Quat Attitude,
    double PitchRate = 0,
    double YawRate = 0,
    double RollRate = 0,
    bool StageRequested = false,
    double TranslateRight = 0,
    double TranslateUp = 0,
    double TranslateForward = 0,
    double Brake = 0,
    double WheelSteer = 0)
{
    /// <summary>Commanded throttle, always in [0, 1].</summary>
    public double Throttle { get; init; } = Clamp01(Throttle);

    /// <summary>
    /// Plan 375: the A/D keys' axis in [-1, 1], positive to the pilot's right, whatever the layout. In the plane layout A and D roll (and Q and E yaw), but the wheels still steer
    /// from A and D, so this carries them; it is zero in the rocket layout, where <see cref="YawRate"/> already is that axis. Added to <see cref="YawRate"/> for steering.
    /// </summary>
    public double WheelSteer { get; init; } = ClampUnit(WheelSteer);

    /// <summary>Wheel braking command in [0, 1] (plan 039b).</summary>
    public double Brake { get; init; } = Clamp01(Brake);

    /// <summary>Translation toward the pilot's right in [−1, 1] (plan 023c), a push along body −X (plan 278). <c>L</c> is +1, <c>J</c> is −1.</summary>
    public double TranslateRight { get; init; } = ClampUnit(TranslateRight);

    /// <summary>Body +Y translation command in [−1, 1]. <c>I</c> is +1, <c>K</c> is −1.</summary>
    public double TranslateUp { get; init; } = ClampUnit(TranslateUp);

    /// <summary>Body +Z translation command in [−1, 1]. <c>H</c> is +1, <c>N</c> is −1.</summary>
    public double TranslateForward { get; init; } = ClampUnit(TranslateForward);

    /// <summary>Thruster / nose axis in the same frame as <see cref="Attitude"/>.</summary>
    public Vec3 Forward => Attitude.Rotate(Vec3.UnitZ);

    /// <summary>Body up in the same frame as <see cref="Attitude"/>.</summary>
    public Vec3 Up => Attitude.Rotate(Vec3.UnitY);

    /// <summary>Body right; equals <c>Up × Forward</c> for a right-handed basis.</summary>
    public Vec3 Right => Attitude.Rotate(Vec3.UnitX);

    /// <summary>
    /// The commanded body rate (rad/s, right-handed about the control axes): the player's pitch, yaw and roll commands. Yaw is negated, because a positive
    /// <see cref="YawRate"/> turns the nose to the pilot's right and a right-handed rotation about +Y turns it to the left (plan 278; the rates were applied
    /// as <c>(PitchRate, YawRate, RollRate)</c> before, which made the yaw-right key turn every craft left, on the ground and in space).
    /// </summary>
    public static Vec3 BodyRate(FlightControls controls) => new(controls.PitchRate, -controls.YawRate, controls.RollRate);

    /// <summary>
    /// A simple proportional (P-only, no I/D term) control torque: <c>gain * (commandedBodyRate −
    /// currentAngularVelocity)</c>, both in body frame. This is the idealized SAS/RCS stand-in
    /// docs/plans/020-vessel-attitude-dynamics.md names explicitly — <b>not</b> a full PID
    /// controller and <b>not</b> a per-thruster/RCS/gimbal torque model (see the plan's Future
    /// Enhancements). <paramref name="gain"/> has units of (moment of inertia)/(time), i.e. it
    /// converts a body-rate error (rad/s) directly into a torque (N·m) once multiplied by
    /// <see cref="MomentOfInertia"/>-scale physics elsewhere — this method itself is agnostic to
    /// that scaling and just returns <c>gain * error</c>, so the caller picks <paramref name="gain"/>
    /// to taste (e.g. tuned so a typical craft's <see cref="MomentOfInertia"/> yields a believable
    /// turn rate).
    /// </summary>
    /// <remarks>
    /// <paramref name="commanded"/>'s <see cref="AttitudeState.AngularVelocity"/> is body frame per
    /// that type's own remarks, and <see cref="PitchRate"/>/<see cref="YawRate"/>/<see cref="RollRate"/>
    /// are the same body-axis rates <see cref="Integrate"/> already treats as a body-frame rotation
    /// (<c>omega = (PitchRate, YawRate, RollRate)</c>) — so both operands of the subtraction below
    /// are already in the same frame with no conversion needed.
    /// </remarks>
    public static Vec3 ControlTorque(
        FlightControls controls, AttitudeState commanded, double gain, bool isGroundedAndWheeled = false)
    {
        // Same exclusion as the full overload below (plan 039c Block 4): while grounded and
        // wheeled, PitchRate/YawRate drive throttle/steering, not attitude rate. A bare-bones
        // rover with no reaction wheels, RCS or gimbal — the exact case that reaches this simpler
        // idealized-SAS overload rather than the full capacity-bounded one — would otherwise still
        // apply full attitude torque from the driving inputs.
        var commandedRate = isGroundedAndWheeled
            ? new Vec3(0, 0, controls.RollRate)
            : BodyRate(controls);
        return (commandedRate - commanded.AngularVelocity) * gain;
    }

    /// <summary>
    /// One RCS thruster nozzle reduced to what the force/torque model needs: where it sits relative
    /// to the vessel centre of mass, which way it pushes, how hard, and what it burns.
    /// </summary>
    /// <param name="ComRelativePosition">
    /// Part position in the body frame, measured <b>from the centre of mass</b> — the same frame and
    /// origin <see cref="MomentOfInertia"/> and <c>VesselAeroSampler</c> use for lever arms.
    /// </param>
    /// <param name="ThrustNewtons">Total thrust the part can produce, in newtons.</param>
    /// <param name="VacuumIspSeconds">Vacuum specific impulse, for the propellant mass flow.</param>
    /// <param name="ResourceName">Propellant resource drained when this thruster fires.</param>
    /// <param name="Direction">
    /// Body-frame unit vector indicating the direction this thruster PUSHES (force direction, not
    /// exhaust). Zero vector = omnidirectional fallback (pooled, as before plan 029).
    /// </param>
    public readonly record struct RcsThruster(
        Vec3 ComRelativePosition,
        double ThrustNewtons,
        double VacuumIspSeconds,
        string ResourceName,
        Vec3 Direction = default,
        string? PartName = null,
        string? PartInstanceId = null,
        int NozzleIndex = -1);

    /// <summary>
    /// RCS translation force for one step (plan 023c, extended by plan 029): directional thruster
    /// selection with off-CoM torque coupling. Reaction wheels never contribute.
    /// </summary>
    /// <param name="BodyForce">Net body-frame force from RCS translation, in newtons.</param>
    /// <param name="WorldForce">Net world-frame force from RCS translation, in newtons.</param>
    /// <param name="MassFlowKgPerSec">Propellant mass flow for the firing thrusters.</param>
    /// <param name="ResourceName">Propellant resource name, or null when nothing fired.</param>
    /// <param name="CoupledTorque">
    /// Torque from off-CoM translation thruster firing (τ = Σ r × F). Body frame, N·m.
    /// Zero when all firing thrusters pass through the CoM or no directional thrusters fire.
    /// </param>
    /// <param name="FiringThrusters">
    /// Per-thruster duty cycle (0.0 = not firing, 1.0 = full blast). Same length as the input
    /// thruster list. Null when no thrusters were provided.
    /// </param>
    public readonly record struct RcsTranslationResult(
        Vec3 BodyForce,
        Vec3 WorldForce,
        double MassFlowKgPerSec,
        string? ResourceName,
        Vec3 CoupledTorque = default,
        double[]? FiringThrusters = null);

    /// <summary>
    /// One gimballed engine mount: position relative to the vessel's centre of mass, cone half-angle,
    /// and its share of the vessel's total thrust (docs/plans/024 Block 2). Used to compute gimbal capacity
    /// in the torque blending policy.
    /// </summary>
    /// <param name="ComRelativePosition">
    /// Part position in the body frame, measured <b>from the centre of mass</b> — the same frame
    /// <see cref="MomentOfInertia"/> uses for lever arms.
    /// </param>
    /// <param name="ConeHalfAngleRadians">
    /// Gimbal deflection cone half-angle in radians. One axis (e.g. pitch) can rotate up to this angle
    /// from the part's thrust axis (docs/18 §5.1: a uniform cone, not per-axis).
    /// </param>
    /// <param name="ThrustShare">
    /// This mount's share of the vessel's total thrust in newtons. Apportioned by each engine part's
    /// parsed max thrust so that torque and force remain mutually consistent (docs/plans/024 Block 2 Risk).
    /// </param>
    public readonly record struct GimbalMount(
        Vec3 ComRelativePosition,
        double ConeHalfAngleRadians,
        double ThrustShare,
        /// <summary>Plan 2083: how fast the nozzle swings toward its commanded angle, rad/s (the config's <c>gimbalResponseSpeed</c>, read as degrees per second).
        /// Zero when the part has none, and the nozzle then answers at once.</summary>
        double ResponseSpeedRadPerSec = 0.0,
        /// <summary>Plan 2093: the index of the engine's part in the list the mounts were built from (the stress pass puts the nozzle's side force there), -1 when not known.</summary>
        int PartIndex = -1,
        /// <summary>Plan 2112: the pitch half-range in radians when it differs from the cone (a pitch-only nozzle, B9's F119: yaw 0); negative means the cone.</summary>
        double PitchConeRadians = -1.0,
        /// <summary>Plan 2112: the yaw half-range in radians when it differs from the cone; negative means the cone.</summary>
        double YawConeRadians = -1.0)
    {
        /// <summary>The half-range of the pitch swing, radians.</summary>
        public double PitchCone => PitchConeRadians >= 0 ? PitchConeRadians : ConeHalfAngleRadians;

        /// <summary>The half-range of the yaw swing, radians.</summary>
        public double YawCone => YawConeRadians >= 0 ? YawConeRadians : ConeHalfAngleRadians;
    }

    /// <summary>
    /// What <see cref="ControlTorque(FlightControls, AttitudeState, double, ReactionWheelData.TorquePerAxis, IReadOnlyList{RcsThruster}?, bool, double, IReadOnlyList{GimbalMount}?, double)"/>
    /// produced: the torque to apply (as separate components and as a sum), the RCS propellant mass flow that torque costs, and the gimbal
    /// deflection angles (pitch and yaw) that were implied by the gimbal capacity used.
    /// </summary>
    /// <param name="Torque">Body-frame control torque in N·m (sum of reaction-wheel, gimbal, and RCS components).</param>
    /// <param name="ReactionWheelTorque">Reaction-wheel torque component in N·m, body frame.</param>
    /// <param name="GimbalTorque">Engine gimbal torque component in N·m, body frame.</param>
    /// <param name="RcsTorque">RCS thruster torque component in N·m, body frame.</param>
    /// <param name="RcsPropellantMassFlowKgPerSec">
    /// Zero when RCS contributed nothing. The caller drains this over its own timestep.
    /// </param>
    /// <param name="RcsResourceName">Resource to drain; null when no RCS contributed.</param>
    /// <param name="GimbalPitchRadians">
    /// The pitch (nose-down/up) deflection angle (radians) from gimbal capacity. Zero when gimbal
    /// is not available or when wheels handled the pitch demand alone. The caller rotates the
    /// thrust vector by this angle about the body +X (right) axis.
    /// </param>
    /// <param name="GimbalYawRadians">
    /// The yaw (nose-left/right) deflection angle (radians) from gimbal capacity. Zero when gimbal
    /// is not available or when wheels handled the yaw demand alone. The caller rotates the
    /// thrust vector by this angle about the body +Y (up) axis.
    /// </param>
    public readonly record struct ControlTorqueResult(
        Vec3 Torque,
        double RcsPropellantMassFlowKgPerSec,
        string? RcsResourceName,
        double GimbalPitchRadians = 0.0,
        double GimbalYawRadians = 0.0,
        Vec3 ReactionWheelTorque = default,
        Vec3 GimbalTorque = default,
        Vec3 RcsTorque = default,
        /// <summary>
        /// Residual body-frame translation force from RCS thrusters that fired for torque (plan 029).
        /// Non-zero when torque thrusters are unbalanced around the CoM.
        /// </summary>
        Vec3 ResidualTranslationForce = default,
        /// <summary>
        /// Per-thruster duty cycle for RCS thrusters that fired for torque (plan 029).
        /// Same length as the input RCS thruster list. Null when no RCS thrusters provided.
        /// </summary>
        double[]? RcsFiringThrusters = null,
        /// <summary>
        /// The command the control law gave the aerodynamic control surfaces (plan 112 M2): pitch (X), yaw (Y), roll (Z),
        /// each in [-1, 1], in the same frame the law runs in (the control frame; <c>ControlFrames</c> does not rotate it).
        /// Zero when no surface authority was supplied.
        /// </summary>
        Vec3 SurfaceCommand = default,
        /// <summary>
        /// The part of the demanded torque the surfaces are expected to supply (plan 112 M2), N·m, same frame as
        /// <see cref="Torque"/>. <b>Not</b> part of <see cref="Torque"/>: the surfaces' torque comes out of the lift the
        /// aero sampler computes at the deflection this command produces, so adding it here would count it twice.
        /// It is credited against the demand so the wheels and RCS are not asked for the same torque.
        /// </summary>
        Vec3 SurfaceTorque = default,
        /// <summary>
        /// Plan 355: what the stability-assist trim integrator should accumulate this step, N·m per control axis: the
        /// proportional demand on each axis where the trim acts (aerodynamic-surface axes under assist, not commanded by hand,
        /// not on the ground) and where the demand is not already beyond what the actuators can supply. The caller integrates
        /// it (<see cref="AssistTrimIntegralSeconds"/>) and hands the sum back as <c>assistTrim</c>.
        /// </summary>
        Vec3 AssistIntegrand = default);

    /// <summary>
    /// Time constant of the stability-assist trim integrator (plan 355): the trim torque grows by the proportional demand
    /// divided by this each second. The proportional-only law has a steady error under a steady disturbance: an aerodynamic
    /// pitching moment M left the stock plane holding an attitude error of M · tau · responseTime / I (11 degrees at
    /// 300 m/s with the wheels' 0.25 s and the hold's 1 s) and so descending at 50 m/s with the stick centred. The
    /// integral takes that error out. 0.5 s keeps all three closed-loop poles stable and the pair well damped for the 0.25 s inner and 1 s
    /// outer loops (s^3 + 4 s^2 + (4 + 4/Ti) s + 4/Ti: at Ti = 0.5 a real root at -0.86 and a pair at -1.57 +/- 2.61 j, damping 0.51; at Ti = 1 the pair is damped 0.69 but the trim takes 4 s to build, which
    /// let the nose sag 6 degrees after a pull).
    /// </summary>
    public const double AssistTrimIntegralSeconds = 0.5;

    /// <summary>
    /// Default time constant for the rate controller: the time it would take to null a body-rate
    /// error if the vessel had unlimited torque. Real craft take longer whenever demand saturates
    /// the available capacity, which is the entire point of this method.
    /// </summary>
    /// <remarks>
    /// <para><b>Correction (docs/plans/026).</b> This was 2.0 s. At that value, demand is
    /// <c>I · ω_error / 2.0</c>, and for an ordinary light craft that number never reached the
    /// capacity clamp below — the saturation comparison that is supposed to make the controller
    /// mass-aware (see the <c>gain</c> remarks above) sat dead, and the integrator's own division by
    /// <c>I</c> left a flat 0.125 rad/s² angular-acceleration ceiling regardless of how much torque
    /// the craft actually carried. Measured: a 2,000 kg·m² pod with 5000 N·m of wheels at a 45°
    /// error demanded only 250 N·m — 5% of its own authority.</para>
    ///
    /// <para><b>Derivation of 0.25 s.</b> <c>tau</c> must stay comfortably longer than the
    /// integrator substep, or the demand oscillates instead of converging: too short a time constant
    /// asks the same substep to fully correct itself every step, which is a limit cycle, not
    /// control. The substep is <c>DemoFreePlaySession.PhysicsMaxStep</c> = 0.05 s, so 0.25 s is five
    /// substeps — stiff enough that an ordinary error saturates the capacity clamp (which is now the
    /// binding constraint, as intended) while remaining several substeps slower than the integrator
    /// that has to track it. <b>Do not tune below the 0.15 s floor (three substeps) without
    /// re-deriving it against <c>PhysicsMaxStep</c>.</b></para>
    /// </remarks>
    public const double DefaultResponseTimeSeconds = 0.25;

    /// <summary>
    /// Time constant of the stability hold's target lead (<c>StabilityHold.LeadTargetDirection</c>). It is no longer the
    /// attitude hold's gain: the hold is the stiffness-and-damping law of <see cref="AttitudeHoldNaturalFrequencyRadPerSec"/>.
    /// </summary>
    public const double AttitudeHoldTimeConstantSeconds = 0.5;

    /// <summary>
    /// Plan 2062: natural frequency of the attitude hold, rad/s. The hold on an uncommanded axis demands
    /// <c>I · (ωn² · θ − 2 ζ ωn · ω)</c>, θ the attitude error as a body-frame rotation vector and ω the body rate, so the
    /// stiffness is <c>ωn² · I</c> per radian for every craft (mass-normalised) and the demand reaches the craft's full
    /// capacity (wheels, gimbal, RCS, surfaces) at a small error: <c>capacity / (ωn² · I)</c>, about 2 to 5 degrees for a
    /// 2,000 kg·m² craft with 5 kN·m of wheels.
    /// </summary>
    /// <remarks>
    /// <para><b>Why the old cascade could not be raised.</b> The hold took the rate <c>θ / T</c> (T = 0.5 s) and nulled it
    /// through the rate loop at <see cref="DefaultResponseTimeSeconds"/>, so its stiffness was <c>I / (T · τ) = 8 I</c> per
    /// radian: a 4 degree error asked for about 0.56 I (about 950 N·m on the owner's 1,700 kg·m² craft) against 9.8 kN·m of
    /// gimbal and wheel. Shortening T below 2τ puts the outer loop faster than the inner one it commands, which rings, so the
    /// gain could not come from the cascade. A direct PD law has no such pair: its stiffness and damping are set independently.</para>
    ///
    /// <para><b>Stability.</b> The explicit update is stable while <c>ωn · h</c> is well below 2, and the physics step is at
    /// most <c>DemoFreePlaySession.PhysicsMaxStep</c> = 0.05 s (a longer tick is split), so <c>ωn · h</c> is at most 0.4.
    /// The damping ratio 0.7 keeps the response close to critical: an overshoot of a few per cent on a step error.</para>
    /// <para><b>How it is built.</b> The cascade is kept, with its 2:1 separation of outer and inner loop and its braking term (a PD law
    /// with no braking term overshot a weak craft by 86 degrees). Only the gains change: the outer time constant is
    /// <c>g / ωn²</c> and the inner one <c>1 / g</c>, where <c>g = 2 ζ ωn</c>.</para>
    /// </remarks>
    public const double AttitudeHoldNaturalFrequencyRadPerSec = 8.0;

    /// <summary>
    /// Plan 2103: the hold's natural frequency on an axis whose torque comes from aerodynamic surfaces, rad/s. Surfaces answer through the actuator
    /// lag (0.15 s) and the surface's own slew (a hosted aerodynamics mod's time constant), about 0.3 s in all; the rocket's 8 rad/s gives the PD a
    /// damping crossover near 11 rad/s, where that lag is more than 3 rad of phase: the loop is unstable and rings bang-bang. Measured on the stock plane
    /// under FAR at 350 m/s and 2 km, three pitch taps and then hands off: at 8 rad/s the pitch rate swung +-65 deg/s without decaying (with the press
    /// ramp, 18 s to die out without it); at 4 it still rang at 20 deg/s; at 2.5 it settles in 4 s. Axes with wheels, a gimbal or RCS keep the 8 in
    /// proportion to their share of the axis's capacity.
    /// </summary>
    public const double AttitudeHoldSurfaceNaturalFrequencyRadPerSec = 3.0;

    /// <summary>Plan 2062: damping ratio of the attitude hold (see <see cref="AttitudeHoldNaturalFrequencyRadPerSec"/>).</summary>
    public const double AttitudeHoldDampingRatio = 0.7;

    /// <summary>Plan 2062: the inner gain of the hold's rate loop, 1/s: <c>2 ζ ωn</c>, the damping of the hold per unit inertia.</summary>
    public const double AttitudeHoldRateGainPerSec = 2.0 * AttitudeHoldDampingRatio * AttitudeHoldNaturalFrequencyRadPerSec;

    /// <summary>Plan 436: the share of the craft's braking torque the hold counts on when it plans its stop (the rest absorbs lag, axis sharing and saturation).</summary>
    public const double AttitudeHoldBrakingMargin = 0.6;

    /// <summary>Plan 2062: the hold's inner (rate loop) time constant, seconds: <c>1 / g</c>. Its lag is the braking term's lag.</summary>
    public const double AttitudeHoldInnerTimeConstantSeconds = 1.0 / AttitudeHoldRateGainPerSec;

    /// <summary>Plan 2062: the hold's outer (angle to rate) time constant, seconds: <c>g / ωn²</c>, so the stiffness is <c>I ωn²</c> per radian.</summary>
    public const double AttitudeHoldOuterTimeConstantSeconds = AttitudeHoldRateGainPerSec / (AttitudeHoldNaturalFrequencyRadPerSec * AttitudeHoldNaturalFrequencyRadPerSec);

    /// <summary>
    /// Civility ceiling on the rate the attitude-hold loop will ask for: mirrors
    /// <c>DemoFreePlayHost.attitudeRateDegrees</c> (45 °/s, full stick) on the principle that assist
    /// should never slew the craft faster than the player can command it by hand. Expressed here as
    /// its own named constant, in radians per second, because <c>sim/</c> takes no dependency on the
    /// Unity-side host — see docs/plans/026-control-authority-saturation.md for the reasoning.
    /// </summary>
    /// <remarks>
    /// Plan 2062: the hold torque is no longer rate-limited (the stiffness law saturates at the craft's capacity instead), so this
    /// constant now scales the player's stick: full stick is this rate, and the surfaces and the key bindings read it that way.
    /// </remarks>
    public const double AttitudeHoldCivilityCeilingRadPerSec = 0.7854;

    /// <summary>
    /// Real-capacity control torque: converts the commanded body-rate error into the torque actually
    /// needed to null it, then bounds that by what the craft can physically produce — reaction wheels
    /// first (free, capacity-limited), gimbal second (free in propellant, available only while firing,
    /// scaling with throttle), RCS third (propellant-draining). A craft with no sources gets exactly
    /// zero torque, not a fallback gain: it cannot turn, which is the correct answer.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this is not the <c>gain</c> overload.</b> Demanded torque is
    /// <c>I · ω_error / responseTime</c>, so it carries the vessel's <paramref name="momentOfInertia"/>
    /// explicitly. That matters because the integrator then divides by <c>I</c> again to get angular
    /// acceleration: passing <c>gain = I</c> to the scalar overload (as the first cut of 021d did)
    /// cancels <c>I</c> exactly and reproduces the mass-independent, "on rails" rotation the whole
    /// 021 series set out to remove. Here <c>I</c> survives in the <i>saturation</i> comparison
    /// instead — a heavy craft demands more torque than its wheels can supply and therefore spins up
    /// slowly, while a light probe with the same wheels does not.</para>
    ///
    /// <para><b>Stability assist.</b> With <paramref name="stabilityAssist"/> off (the default, and
    /// the state a craft launches in), torque is produced only on axes the player is actively
    /// commanding; an axis at rest command produces none, whatever the vessel's current rate. With
    /// it on, the same rate-nulling law runs on every axis, which is what holds an attitude against
    /// aerodynamic disturbance. The distinction matters most exactly when the vessel is departing
    /// controlled flight: unconditional damping silently makes every craft immune to flipping.</para>
    ///
    /// <para><b>Blending policy.</b> Reaction wheels are applied first up to their per-axis capacity
    /// because they are free; gimbal covers the shortfall second, available only while the engine is
    /// firing (throttle &gt; 0) and scaling linearly with throttle; RCS covers any remaining gap
    /// because it costs propellant. This is a deliberate choice, documented here per 021d's
    /// Risk/Trade-offs: it makes both gimbal and RCS supplements that fire only when the previous
    /// stage saturates, rather than all three firing proportionally and wasting capacity. Gimbal's
    /// torque is computed from each mount's <c>thrust × throttle × arm × sin(cone)</c>, summed
    /// across all mounts, pitch and yaw only (roll capacity is zero — docs/plans/024 §Solution
    /// explains this is evidence-based from docs/18 §5.1: every active gimbal in the corpus is a
    /// uniform cone with no per-axis keys). The deflection angle that represents the gimbal's
    /// contribution to torque is carried in <see cref="ControlTorqueResult.GimbalDeflectionRadians"/>
    /// so the caller can rotate the thrust vector by it.</para>
    ///
    /// <para><b>Gimbal deflection and thrust vector rotation.</b> The gimbal's deflection is a
    /// rotation of the thrust vector, not a free torque. When deflected by angle θ, both the rotated
    /// force (with axial component <c>cos θ</c> and lateral component <c>sin θ</c>) and the torque
    /// that arm produces must be applied. Applying the torque without the force would manufacture
    /// angular momentum, making the gimbal a reaction wheel rather than a thrust-vectored engine.
    /// The <c>cos θ</c> reduction in axial thrust and the lateral translation are the honest price
    /// of steering with the engine (docs/plans/024 Block 4).</para>
    ///
    /// <para><b>RCS is idealised per part, not per nozzle.</b> Each part is treated as able to push
    /// in whatever direction best serves the commanded axis, so its contribution about an axis is
    /// <c>thrust × perpendicular distance</c> from that axis. Real per-nozzle firing directions live
    /// in each part's <c>.mu</c> transforms, not its <c>.cfg</c>; resolving them is 021d's named
    /// Future Enhancement, not this method's job. The consequence is that available RCS torque here
    /// is an upper bound on the real figure. Gimbal is similarly idealised: per-nozzle thrust
    /// directions from the <c>.mu</c> transforms are also future work.</para>
    ///
    /// <para><b>Propellant.</b> Mass flow is the aggregate duty cycle (torque used ÷ torque
    /// available, over all three axes) times the summed thrust of every thruster, divided by
    /// <c>Isp · g₀</c> — the same mass-flow relation <see cref="SimpleThruster"/> uses for main
    /// engines. The caller multiplies by its timestep and drains via
    /// <c>ResourceInventory.Drain</c>.</para>
    /// </remarks>
    /// <param name="momentOfInertia">
    /// Scalar moment of inertia about the centre of mass. Must be &gt; 0 — see
    /// <see cref="MomentOfInertia.Compute(IReadOnlyList{CraftAssemblyPart}, Vec3)"/>, whose
    /// <c>centreOfMass</c> argument must be the assembly-frame CoM and <b>not</b> the vessel's
    /// inertial world position.
    /// </param>
    /// <param name="rcsEnabled">
    /// Player-facing RCS toggle. When false, RCS contributes no torque and burns no propellant.
    /// </param>
    /// <param name="stabilityAssist">
    /// Player-facing SAS toggle. When false, an axis with no commanded rate produces no torque at
    /// all, so the vessel keeps whatever rotation it has and an aerodynamic flip is free to build.
    /// When true, torque is also spent nulling uncommanded rates. See the remarks.
    /// </param>
    public static ControlTorqueResult ControlTorque(
        FlightControls controls,
        AttitudeState current,
        double momentOfInertia,
        ReactionWheelData.TorquePerAxis reactionWheelTorque,
        IReadOnlyList<RcsThruster>? rcsThrusters,
        bool rcsEnabled,
        double responseTimeSeconds = DefaultResponseTimeSeconds,
        bool stabilityAssist = false,
        IReadOnlyList<GimbalMount>? gimbalMounts = null,
        double throttle = 1.0,
        Quat? holdAttitude = null,
        bool isGroundedAndWheeled = false,
        Vec3 surfaceAuthority = default,
        Vec3 assistTrim = default,
        ControlHandover? handover = null,
        double deltaTime = 0)
    {
        if (momentOfInertia <= 0)
            throw new ArgumentOutOfRangeException(nameof(momentOfInertia), "Moment of inertia must be > 0.");
        if (responseTimeSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(responseTimeSeconds), "Response time must be > 0.");
        if (throttle < 0 || throttle > 1)
            throw new ArgumentOutOfRangeException(nameof(throttle), "Throttle must be in [0, 1].");

        // Plan 2083: with a handover, the commanded rates ramp up from a key press (and down to zero on release) rather than stepping.
        if (handover is not null)
        {
            // The craft's measured rates in the controls' sign convention (the yaw command is the negated body yaw rate, as in the hold below).
            var spin = current.AngularVelocity;
            Vec3? releaseLimit = null;
            if (SteerExperiment.ReleaseShare > 0) // plan 2093 (experiment): a release brakes with a share of what the craft can make, not a fixed 0.3 rad/s^2
            {
                double gp = 0, gy = 0;
                if (throttle > 0 && gimbalMounts is { Count: > 0 })
                {
                    foreach (var mount in gimbalMounts)
                    {
                        if (mount.ThrustShare <= 0)
                            continue;
                        var arm = mount.ComRelativePosition;
                        gp += mount.ThrustShare * throttle * System.Math.Sqrt(arm.Y * arm.Y + arm.Z * arm.Z) * System.Math.Sin(mount.PitchCone);
                        gy += mount.ThrustShare * throttle * System.Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z) * System.Math.Sin(mount.YawCone);
                    }
                }
                releaseLimit = new Vec3(reactionWheelTorque.Pitch + gp, reactionWheelTorque.Yaw + gy, reactionWheelTorque.Roll) * (SteerExperiment.ReleaseShare / momentOfInertia);
            }
            var ramped = handover.Ramp(controls, new Vec3(spin.X, -spin.Y, spin.Z), deltaTime, releaseLimit);
            // Plan 2096: an axis an aerodynamic surface answers keeps the stick as it is. The ramp and the 0.3 rad/s^2 release exist to spare a stack's
            // joints; on a plane they put a second of lag into the pilot's loop (the capped-speed jet climb dove into the ground, a sharp elevator pulse
            // overshot its release attitude by 12 degrees).
            controls = ramped with
            {
                PitchRate = surfaceAuthority.X > 1e-9 ? controls.PitchRate : ramped.PitchRate,
                YawRate = surfaceAuthority.Y > 1e-9 ? controls.YawRate : ramped.YawRate,
                RollRate = surfaceAuthority.Z > 1e-9 ? controls.RollRate : ramped.RollRate,
            };
        }

        // When grounded and wheeled, PitchRate/YawRate drive throttle/steering (plan 039c Block 4),
        // not attitude rate. RollRate still works for attitude. Exclude the driving inputs from
        // the commanded attitude rate; only RollRate and SAS hold state remain.
        var commandedRate = isGroundedAndWheeled
            ? new Vec3(0, 0, controls.RollRate)
            : BodyRate(controls);

        // What the player is commanding by hand, before the hold loop below adds its own rates: the surfaces answer the
        // stick directly (plan 112 M2), not the hold's rate.
        var playerRate = commandedRate;

        // PER-AXIS CAPACITY (docs/plans/026 Block 1). Computed once, here, ahead of both the
        // attitude-hold block and the blend/saturation code below, so the two cannot disagree about
        // what the craft can actually produce. Reaction-wheel capacity already arrives as a
        // parameter (reactionWheelTorque); gimbal and RCS capacity are derived from the mount/
        // thruster lists exactly as the blend step used to derive them inline, just moved earlier.
        // This is the only place either is computed — the blend code below consumes these values
        // rather than recomputing them.

        // Gimbal capacity. Which way the mounts sit along the thrust axis, capacity-weighted: -1 for
        // the ordinary engines-aft craft, +1 for a tractor arrangement. Consumed by the deflection
        // sign in the blend step below.
        var gimbalCapacity = Vec3.Zero;
        var maxGimbalCone = 0.0;
        double maxPitchCone = 0.0, maxYawCone = 0.0;
        var armSign = -1.0;

        if (throttle > 0 && gimbalMounts is { Count: > 0 })
        {
            double capPitch = 0, capYaw = 0, weightedArmZ = 0;
            foreach (var mount in gimbalMounts)
            {
                if (mount.ThrustShare <= 0)
                    continue;
                var arm = mount.ComRelativePosition;

                // Capacity = thrust share × throttle × arm magnitude × sin(cone half-angle).
                // Pitch torque from offset in Y-Z plane; yaw torque from offset in X-Z plane.
                // Plan 2112: each axis has its own half-range (the same as the cone for every stock engine; a pitch-only nozzle has no yaw).
                capPitch += mount.ThrustShare * throttle * System.Math.Sqrt(arm.Y * arm.Y + arm.Z * arm.Z) * System.Math.Sin(mount.PitchCone);
                capYaw += mount.ThrustShare * throttle * System.Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z) * System.Math.Sin(mount.YawCone);
                maxGimbalCone = System.Math.Max(maxGimbalCone, System.Math.Max(mount.PitchCone, mount.YawCone));
                maxPitchCone = System.Math.Max(maxPitchCone, mount.PitchCone);
                maxYawCone = System.Math.Max(maxYawCone, mount.YawCone);
                weightedArmZ += mount.ThrustShare * arm.Z;
            }

            gimbalCapacity = new Vec3(capPitch, capYaw, 0);
            if (weightedArmZ > 0)
                armSign = 1.0;
        }

        // RCS capacity. Directional thrusters (plan 029): torque axis = cross(r, direction),
        // capacity per axis = |dot(torqueAxis, axis)| * thrust. Zero-direction thrusters
        // (fallback): use the omnidirectional perpendicular-distance formula.
        var rcsCapacity = Vec3.Zero;
        var totalRcsThrust = 0.0;
        var ispWeightedThrust = 0.0;
        string? resourceName = null;

        if (rcsEnabled && rcsThrusters is { Count: > 0 })
        {
            double capPitch = 0, capYaw = 0, capRoll = 0;
            foreach (var thruster in rcsThrusters)
            {
                var f = thruster.ThrustNewtons;
                if (f <= 0)
                    continue;
                var r = thruster.ComRelativePosition;

                if (thruster.Direction.SqrMagnitude > 0)
                {
                    // Directional: torque axis = cross(r, direction).
                    var torqueAxis = Vec3.Cross(r, thruster.Direction);
                    capPitch += f * System.Math.Abs(torqueAxis.X);
                    capYaw += f * System.Math.Abs(torqueAxis.Y);
                    capRoll += f * System.Math.Abs(torqueAxis.Z);
                }
                else
                {
                    // Fallback: perpendicular distance from each body axis (omnidirectional).
                    capPitch += f * System.Math.Sqrt(r.Y * r.Y + r.Z * r.Z);
                    capYaw += f * System.Math.Sqrt(r.X * r.X + r.Z * r.Z);
                    capRoll += f * System.Math.Sqrt(r.X * r.X + r.Y * r.Y);
                }

                totalRcsThrust += f;
                ispWeightedThrust += f * (thruster.VacuumIspSeconds > 0
                    ? thruster.VacuumIspSeconds
                    : RcsData.DefaultVacuumIspSeconds);
                resourceName ??= thruster.ResourceName;
            }

            rcsCapacity = new Vec3(capPitch, capYaw, capRoll);
        }

        // ATTITUDE HOLD (the outer loop). Rate-nulling alone damps rotation but has no memory of
        // where the craft was pointing: tip it once and assist stops the tumble and then leaves the
        // craft at its new attitude for good. Measured on a straight-up launch — a 0.585 degree
        // nose-over pulse left the craft frozen at 0.585 degrees off vertical with omega at zero and
        // the gimbal idle at 1e-33 N.m. Against a SUSTAINED disturbance (an aero moment off the
        // centre of mass) that is worse than it sounds: the craft settles at whatever rate the
        // authority cannot cancel and tips progressively until the trajectory arcs into the ground.
        //
        // So when assist is on and an axis is not being commanded, the commanded RATE for that axis
        // comes from the attitude error instead of being zero: error angle / time constant, clamped.
        // The existing controller then nulls to that rate, which is a standard cascade — outer loop
        // on angle, inner loop on rate. Plan 2062: the gains are those of AttitudeHoldNaturalFrequencyRadPerSec (a stiffness
        // that reaches the craft's capacity at a few degrees), not the 0.5 s / 0.25 s pair this loop used to have.
        //
        // This is the "hold current" mode 023's umbrella assigns to 023b, implemented early because
        // T is unusable without it. 023b extends the same seam with the other hold targets
        // (prograde, normal, radial, target) by supplying a different holdAttitude.
        // YAW DAMPER (plan 355). A craft with an aerodynamic yaw surface (a rudder) in air does not hold its heading on the yaw
        // axis: assist only nulls the yaw rate there, so the airframe's own weathervane turns the nose into the airflow. A held
        // heading made the stock plane fly sideways (a steady 3.6 degrees of sideslip eight seconds after a 0.5 s rudder tap),
        // because the rudder's authority outweighs the tail's restoring moment and the velocity turns toward the nose only as
        // fast as the side force can curve the path (about a 13 s time constant at 300 m/s). Pitch and roll keep the attitude
        // hold (level flight and a bank are what the pilot holds); a pilot's yaw command still works.
        var yawDamperOnly = stabilityAssist && !isGroundedAndWheeled && surfaceAuthority.Y > 1e-9;

        // Plan 2062: the hold's own torque demand (N m, body frame) on the axes the player does not command, when the hold is on.
        var holdActive = false;
        var holdTorque = Vec3.Zero;
        var holdGainY = 1.0 / responseTimeSeconds; // plan 2104: the rate gain of the yaw damper (1/s): the hold's own on a plane, see below

        // Plan 2088 (lag-aware loop): the actuator lag (plan 2083) leaves the torque of the last sub-step on its way. The rate the craft will have once that
        // torque has acted is the current rate plus its impulse, the lag times the delivered torque over the moment of inertia. The loops answer that
        // rate, so they stop pushing before the target instead of overshooting it. Without a handover there is no lag and nothing to predict.
        // Plan 2093 (B): the lag's input is limited to the capacity of each axis (below), so its state is the torque on its way. The surfaces' share of that
        // capacity is not a torque this method makes (it comes out of the deflected lift), so the prediction still takes at most what the wheels, the gimbal and
        // RCS can deliver; for a craft without surfaces the limit below changes nothing.
        var lagTime = handover is null ? 0.0 : ControlHandover.ActuatorLagSeconds;
        var predictive = handover is not null && momentOfInertia > 0;
        var omegaNow = current.AngularVelocity;
        if (predictive)
        {
            var axisCapacity = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, reactionWheelTorque.Roll) + gimbalCapacity + rcsCapacity;
            var lagged = handover!.Delivered;
            var predicted = new Vec3(
                System.Math.Clamp(lagged.X, -axisCapacity.X, axisCapacity.X),
                System.Math.Clamp(lagged.Y, -axisCapacity.Y, axisCapacity.Y),
                System.Math.Clamp(lagged.Z, -axisCapacity.Z, axisCapacity.Z));
            omegaNow = current.AngularVelocity + predicted * (lagTime / momentOfInertia);
        }

        if (stabilityAssist && holdAttitude is { } hold)
        {
            // Error expressed in BODY frame: the rotation that would take the craft from where it
            // points to where it should point, seen from the craft.
            var errorInBody = (current.Orientation.Inverse * hold).Normalized;

            // Axis-angle from the quaternion, taking the shorter way round: a negative W means the
            // error is more than 180 degrees the way it is written, and correcting the long way
            // round would spin the craft the wrong direction.
            var w = errorInBody.W;
            // Plan 2088 (lag-aware hold): the error the hold answers is the one the craft will have once the torque already on its way has acted,
            // that is the error less one lag of the current rate (the rate loop below predicts the same way).
            var axis = new Vec3(errorInBody.X, errorInBody.Y, errorInBody.Z) - (predictive ? current.AngularVelocity * lagTime : Vec3.Zero);
            if (w < 0)
            {
                w = -w;
                axis = axis * -1.0;
            }

            var sinHalf = axis.Magnitude;
            var holdRate = Vec3.Zero;
            // Plan 2103: per axis, the hold's natural frequency drops from the rocket's value toward the surface value by the share of that axis's capacity
            // that aerodynamic surfaces supply (see AttitudeHoldSurfaceNaturalFrequencyRadPerSec).
            var wnAxis = new Vec3(AttitudeHoldNaturalFrequencyRadPerSec, AttitudeHoldNaturalFrequencyRadPerSec, AttitudeHoldNaturalFrequencyRadPerSec);
            if (surfaceAuthority.SqrMagnitude > 0)
            {
                var capAll = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, reactionWheelTorque.Roll) + gimbalCapacity + rcsCapacity + surfaceAuthority;
                // Plan 2104: the guard watches an axis that surfaces fly (a quarter or more of its capacity) and the player is not commanding; its factor backs the
                // hold's gain off when the rate rings without decaying.
                var factor = new Vec3(1, 1, 1);
                if (handover is not null)
                {
                    bool Watch(double surface, double all, double playerRate) => !isGroundedAndWheeled && playerRate == 0 && all > 1e-9 && surface / all >= 0.25;
                    handover.ObserveHold(current.AngularVelocity,
                        Watch(surfaceAuthority.X, capAll.X, controls.PitchRate),
                        Watch(surfaceAuthority.Y, capAll.Y, controls.YawRate),
                        Watch(surfaceAuthority.Z, capAll.Z, controls.RollRate), deltaTime);
                    factor = handover.HoldFactor;
                }
                var wSurf = AttitudeHoldSurfaceNaturalFrequencyRadPerSec;
                wnAxis = new Vec3(
                    SurfaceBlend(surfaceAuthority.X, capAll.X, wSurf) * factor.X,
                    SurfaceBlend(surfaceAuthority.Y, capAll.Y, wSurf) * factor.Y,
                    SurfaceBlend(surfaceAuthority.Z, capAll.Z, wSurf) * factor.Z);
            }
            var gainAxis = wnAxis * (2.0 * AttitudeHoldDampingRatio);
            holdGainY = gainAxis.Y;
            if (sinHalf > 1e-9)
            {
                var angle = 2.0 * System.Math.Atan2(sinHalf, w);

                // Commanded rate is the smallest of three terms (docs/plans/026 Block 2):
                //
                //  1. angle / AttitudeHoldOuterTimeConstantSeconds — the proportional approach, which governs near the target.
                //  2. sqrt(2 * alphaMax * angle) — the braking-distance limit: the fastest slew from which the craft can still stop
                //     exactly on target, given how hard it can actually decelerate (plan 436: with AttitudeHoldBrakingMargin of the
                //     torque, and the rate loop's lag, AttitudeHoldInnerTimeConstantSeconds, in place of the old response time).
                //  3. AttitudeHoldCivilityCeilingRadPerSec — a civility cap so a huge error still commands something sane.
                //
                // alphaMax is the per-axis torque capacity of the sources enabled this step (wheels, gimbal already scaled by
                // throttle, RCS when enabled, surfaces), resolved onto the error axis by the square of each axis's component
                // (plan 026: conservative, and it never overstates capacity on an axis the craft lacks).
                var unitAxis = axis / sinHalf;
                var wheelCapacity = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, reactionWheelTorque.Roll);
                // Plan 355: aerodynamic surfaces are actuators too.
                var totalCapacity = wheelCapacity + gimbalCapacity + rcsCapacity + surfaceAuthority;
                var axisTorqueCapacity =
                    unitAxis.X * unitAxis.X * totalCapacity.X +
                    unitAxis.Y * unitAxis.Y * totalCapacity.Y +
                    unitAxis.Z * unitAxis.Z * totalCapacity.Z;

                // Guarded: momentOfInertia > 0 is validated at entry, so alphaMax is >= 0. A craft with zero capacity on this axis
                // gets alphaMax == 0: the braking term is zero, the commanded rate is zero, and the torque is zero.
                var alphaMax = axisTorqueCapacity / momentOfInertia;

                var gEff = unitAxis.X * unitAxis.X * gainAxis.X + unitAxis.Y * unitAxis.Y * gainAxis.Y + unitAxis.Z * unitAxis.Z * gainAxis.Z;
                var wnEff = unitAxis.X * unitAxis.X * wnAxis.X + unitAxis.Y * unitAxis.Y * wnAxis.Y + unitAxis.Z * unitAxis.Z * wnAxis.Z;
                var outerTau = gEff / (wnEff * wnEff);
                var innerTau = 1.0 / gEff;
                var rate = angle / outerTau;
                // Plan 436: the stopping distance of a rate v is v^2 / (2 a) plus the distance covered while the rate loop catches up
                // (v times its lag), with only AttitudeHoldBrakingMargin of the torque counted on. Solving v^2 / (2 a) + v * lag = angle
                // for v gives the fastest rate from which the craft still stops on the target.
                var usable = alphaMax * AttitudeHoldBrakingMargin;
                var lagDistance = usable * innerTau;
                var brakingRate = usable <= 0.0 ? 0.0 : -lagDistance + System.Math.Sqrt(lagDistance * lagDistance + 2.0 * usable * angle);
                if (brakingRate < rate)
                    rate = brakingRate;
                if (rate > AttitudeHoldCivilityCeilingRadPerSec)
                    rate = AttitudeHoldCivilityCeilingRadPerSec;
                holdRate = unitAxis * rate;
            }

            // Plan 2062: the hold's rate loop on the uncommanded axes runs at the hold's own inner gain (AttitudeHoldRateGainPerSec).
            // Demand = I · g · (rate − ω): with the outer loop's gain that is I ωn² per radian of error and I · g per rad/s of
            // damping, the PD law of AttitudeHoldNaturalFrequencyRadPerSec. Not clamped here; the blend below takes what the gimbal,
            // the wheels, RCS and the surfaces can make. A 4 degree error now asks for ~5 kN m on the owner's craft (~0.95 kN m before).
            var holdError = holdRate - omegaNow;
            holdTorque = new Vec3(holdError.X * gainAxis.X, holdError.Y * gainAxis.Y, holdError.Z * gainAxis.Z) * momentOfInertia;
            holdActive = true;

            // The player's own commands, as before; the hold axes ignore this rate (their demand is the hold torque above).
            commandedRate = new Vec3(
                controls.PitchRate,
                controls.YawRate == 0 ? 0.0 : -controls.YawRate,
                controls.RollRate);
        }

        var omegaError = commandedRate - omegaNow;

        // Torque that would null the rate error in responseTimeSeconds, if capacity were unlimited.
        var demand = omegaError * (momentOfInertia / responseTimeSeconds);

        // Plan 2062: on the axes the player is not commanding, the hold's PD torque replaces the rate-error demand. Yaw keeps the rate
        // loop when the yaw damper holds it (a craft with a rudder weathercocks; see plan 355 above).
        if (holdActive)
        {
            demand = new Vec3(
                controls.PitchRate == 0 ? holdTorque.X : demand.X,
                controls.YawRate == 0 && !yawDamperOnly ? holdTorque.Y : (yawDamperOnly ? demand.Y * (holdGainY * responseTimeSeconds) : demand.Y),
                controls.RollRate == 0 ? holdTorque.Z : demand.Z);
        }

        // Without stability assist, an uncommanded axis is simply left alone. Damping every axis
        // unconditionally makes the wheels a permanently-engaged SAS: release the controls mid-flip
        // and they immediately spend their full capacity opposing the rotation, so an aerodynamic
        // departure can never build even when aero torque dwarfs them. The player asks for torque;
        // holding attitude against disturbances is what the SAS toggle is for.
        if (!stabilityAssist)
        {
            demand = new Vec3(
                controls.PitchRate == 0 ? 0 : demand.X,
                controls.YawRate == 0 ? 0 : demand.Y,
                controls.RollRate == 0 ? 0 : demand.Z);
        }

        // Plan 2083: the actuators deliver the demand through a short lag (a stop of a spinning craft would otherwise saturate every actuator in one tick).
        // Plan 2093 (B): the lag's state is held inside what the craft can make on each axis (wheels, the gimbal at this throttle, RCS when on, the surfaces'
        // authority). A full key press or the hold's rate term asks for many times the capacity (63 MN m of a 3.3 MN m craft); a lag that followed that wound up,
        // and when the demand reversed the actuators stayed on their stop until the state had fallen back through the capacity (0.15 s times the logarithm of the
        // ratio, up to 0.4 s of full torque the wrong way), which the hold then answered with a swing stop to stop. With the state held the lag leaves the stop
        // the tick the demand reverses, and plan 2088's prediction from it is the rate that torque gives. The raw demand still goes into the lag, so a saturated
        // demand reaches the stop within a tick or two and the lag only shapes demands inside the capacity: a short key tap keeps its push (owner, 2026-11-28:
        // taps are how most players steer). Clamping the demand before the lag instead also ends the swing but shrank six 0.2 s taps on the owner's craft from
        // 2.8 to 0.27 degrees (the plan's Outcome).
        if (handover is not null)
        {
            var lagCapacity = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, reactionWheelTorque.Roll) + gimbalCapacity + rcsCapacity + surfaceAuthority;
            var rawDemand = demand;
            handover.Lag(demand, deltaTime);
            demand = handover.ClampLag(lagCapacity);
            // Plan 2105: the lag is the model of a wheel or a nozzle taking time to make torque. A surface has its own lag (our own surface actuator, or the aerodynamics
            // mod's time constant), so the share of an axis that surfaces supply is not lagged a second time: with it the plane's loop had 0.4 s of lag (0.15 of ours and
            // 0.25 of the mod's surface), which is 170 degrees of phase at the airframe's own short-period mode (1 to 2 Hz in thin air). The rate feedback then pushed that
            // mode instead of damping it, at any gain (the guard of plan 2104 cut the gain to its floor and the mode kept ringing), while with the assist off it died in two
            // seconds. A rocket has no surface share and is unchanged.
            if (surfaceAuthority.SqrMagnitude > 0)
            {
                double Unlagged(double surface, double all, double raw, double lagged)
                {
                    if (all <= 1e-9)
                        return lagged;
                    var share = System.Math.Clamp(surface / all, 0.0, 1.0);
                    return lagged + (System.Math.Clamp(raw, -all, all) - lagged) * share;
                }
                demand = new Vec3(
                    Unlagged(surfaceAuthority.X, lagCapacity.X, rawDemand.X, demand.X),
                    Unlagged(surfaceAuthority.Y, lagCapacity.Y, rawDemand.Y, demand.Y),
                    Unlagged(surfaceAuthority.Z, lagCapacity.Z, rawDemand.Z, demand.Z));
            }
        }

        // TRIM INTEGRATOR (plan 355). Under assist the demand is proportional in the rate error, so a steady disturbance
        // (an aerodynamic moment about the centre of mass) leaves a steady attitude error. On the axes whose actuator is
        // an aerodynamic surface the demand is offset by the accumulated trim torque, which the caller integrates from
        // AssistIntegrand. Not applied on an axis the player is commanding, on the ground (the wheels' contact moments are not a
        // trim), or on an axis with no surface authority (the gimbal and wheels of a rocket keep the old, exact behaviour).
        var assistIntegrand = Vec3.Zero;
        if (stabilityAssist && !isGroundedAndWheeled && surfaceAuthority.SqrMagnitude > 0)
        {
            var wheelCap = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, reactionWheelTorque.Roll);
            var capacity = wheelCap + gimbalCapacity + rcsCapacity + surfaceAuthority;
            assistIntegrand = new Vec3(
                TrimAxis(ref demand, 0, controls.PitchRate, surfaceAuthority.X, assistTrim.X, capacity.X),
                TrimAxis(ref demand, 1, controls.YawRate, yawDamperOnly ? 0.0 : surfaceAuthority.Y, assistTrim.Y, capacity.Y),
                TrimAxis(ref demand, 2, controls.RollRate, surfaceAuthority.Z, assistTrim.Z, capacity.Z));
        }

        // GIMBAL FIRST, then wheels, then RCS.
        //
        // 024 shipped the other order — wheels first "because they are free" — and that made the
        // gimbal unreachable in practice rather than merely second. A stock Mk1 pod carries
        // 5 kN.m of wheel authority; the demand on a small launcher is ~1.7 kN.m, so the wheels
        // absorbed all of it, the gimbal was handed zero, and the nozzle never moved however hard
        // the stick was pushed. The engine is the large authority while thrusting and it is the one
        // the player watches, so it gets the demand first and the wheels supplement it.
        //
        // The visible consequence, and the reason this is the right shape: because the gimbal is
        // clamped to its own capacity, a demand that exceeds what full deflection can produce
        // deflects the nozzle to its `gimbalRange` limit and leaves the rest to the wheels. Full
        // stick therefore puts the nozzle on the stop and eases it off as the craft spins up and
        // the rate error shrinks — the gimbal reads as a position actuator answering the stick,
        // which is both what the original does and what a real engine does, while remaining a
        // torque-limited term inside this rate controller.
        //
        // Stability assist rides the same path with no special case: assist produces demand on the
        // uncommanded axes, so the gimbal answers it exactly as it answers the stick.
        // Roll capacity is always zero (docs/plans/024 Solution, evidence-based from docs/18 §5.1).
        //
        // gimbalCapacity, maxGimbalCone and armSign were computed above (docs/plans/026 Block 1),
        // ahead of the attitude-hold block, so this step and that one read the same figures.
        var gimbalPitchRadians = 0.0;
        var gimbalYawRadians = 0.0;

        // Plan 2062: the gimbal and the wheels share the demand in proportion to their capacities on each axis, so both act from the
        // first step the demand asks for torque (the wheels take the remainder below). The gimbal-first order left the wheels idle until
        // the nozzle was on its stop, and a craft whose aerodynamic moment grows past the gimbal's stop then had only the lag of the
        // wheels to answer it. A demand within the combined capacity is met exactly; a larger one saturates both.
        var wheelCapacityPitchYaw = new Vec3(reactionWheelTorque.Pitch, reactionWheelTorque.Yaw, 0);
        var gimbal = new Vec3(
            SharedWithWheels(demand.X, gimbalCapacity.X, wheelCapacityPitchYaw.X),
            SharedWithWheels(demand.Y, gimbalCapacity.Y, wheelCapacityPitchYaw.Y),
            0);  // Roll is always zero

        // Plan 2083: a nozzle with a response speed swings toward the angle it is commanded to at that speed, not at once (the original's
        // ModuleGimbal with useGimbalResponseSpeed). Only the session path carries the state; a bare call answers at once, as before.
        var gimbalRate = GimbalSlewRate(gimbalMounts);
        if (handover is not null && gimbalRate > 0 && maxGimbalCone > 0)
        {
            var fractionX = gimbalCapacity.X > 0 ? gimbal.X / gimbalCapacity.X : 0.0;
            var fractionY = gimbalCapacity.Y > 0 ? gimbal.Y / gimbalCapacity.Y : 0.0;
            var step = gimbalRate * deltaTime / maxGimbalCone;
            var slewed = SteerExperiment.GimbalExponential // plan 2093 (experiment): the speed as a first-order rate, 1/s
                ? handover.EaseGimbal(fractionX, fractionY, 1.0 - System.Math.Exp(-gimbalRate * (180.0 / System.Math.PI) * deltaTime))
                : handover.SlewGimbal(fractionX, fractionY, step);
            gimbal = new Vec3(gimbalCapacity.X * slewed.X, gimbalCapacity.Y * slewed.Y, 0);
        }

        // Derive the deflection angles from the gimbal torques used: each axis gets its own angle,
        // the capacity utilisation scaled by the widest cone available.
        //
        // The SIGN is the part that must be got right, and it is not the sign of the torque. The
        // thrust runs along body +Z and the engines sit aft (arm along body -Z), so for a pitch
        // deflection θ about body +X the rotated thrust is (0, -T·sinθ, T·cosθ) and the torque it
        // makes about the arm is (r × F)ₓ = -r_z·F_y = -L·T·sinθ. A POSITIVE pitch torque therefore
        // needs a NEGATIVE deflection, and the same algebra inverts yaw about body +Y. Taking the
        // magnitude (as the first cut did) loses the sign entirely, so nose-up and nose-down
        // commands both tilted the thrust the same way: the torque pointed where the pilot asked
        // while the engine pushed the craft the other way, on one of the two directions. Guarded by
        // GimbalThrustRotationTests.CommandedTorqueAndThrustRotationAgreeInSign, which is a
        // two-sign test precisely because a single-sign test passes either way.
        //
        // `armSign` keeps that honest for a craft whose engines are NOT aft: a forward-mounted
        // (tractor) engine reverses the cross product, and with it the deflection that produces a
        // given torque. It is the capacity-weighted mean of the mounts' arm-Z sign, so the usual
        // all-aft craft gets -1 and the convention above.
        if (gimbalCapacity.X > 0)
            gimbalPitchRadians = armSign * (gimbal.X / gimbalCapacity.X) * maxPitchCone;
        if (gimbalCapacity.Y > 0)
            gimbalYawRadians = armSign * (gimbal.Y / gimbalCapacity.Y) * maxYawCone;

        // Blending after gimbal (plan 029): when RCS is enabled and has capacity, it takes
        // the remainder before wheels — matching the original game where RCS fires for player
        // input and wheels are reserved for SAS damping. When RCS is off or has no thrusters,
        // wheels take the remainder as before.
        var afterGimbal = demand - gimbal;

        // AERODYNAMIC CONTROL SURFACES, after the gimbal and before RCS and wheels (plan 112 M2).
        //
        // `surfaceAuthority` is what the surfaces can do right now: per control axis, the torque of full deflection
        // (N.m, >= 0), measured by ControlSurfaces from the lift the physics will apply. On an axis the player is
        // commanding, the command is the stick itself (full stick = full deflection, the rate error plays no part), as an
        // aircraft's stick works. On an axis the player is not commanding the command is the shortfall the gimbal did not
        // cover, divided by the authority, so with assist off (demand zeroed above) it is zero and with assist on the
        // surfaces take the load the engine could not.
        //
        // The torque a surface makes is NOT added to the result: it comes out of the deflected lift in the aero sampler.
        // What is done here is crediting it against the demand, in the demand's own direction and no more than the demand,
        // so the wheels and RCS behind it are not asked to supply the same torque (plan 024's no-double-counting rule).
        var surfaceCommand = Vec3.Zero;
        var surfaceCredit = Vec3.Zero;
        if (surfaceAuthority.SqrMagnitude > 0)
        {
            var (ux, cx) = SurfaceAxis(surfaceAuthority.X, playerRate.X, afterGimbal.X);
            var (uy, cy) = SurfaceAxis(surfaceAuthority.Y, playerRate.Y, afterGimbal.Y);
            var (uz, cz) = SurfaceAxis(surfaceAuthority.Z, playerRate.Z, afterGimbal.Z);
            surfaceCommand = new Vec3(ux, uy, uz);
            surfaceCredit = new Vec3(cx, cy, cz);
            afterGimbal -= surfaceCredit;
        }

        Vec3 rw;
        Vec3 rcs;

        if (rcsEnabled && rcsThrusters is { Count: > 0 } && rcsCapacity.SqrMagnitude > 0)
        {
            // RCS before wheels: RCS handles the post-gimbal shortfall, wheels idle.
            rcs = new Vec3(
                ClampSymmetric(afterGimbal.X, rcsCapacity.X),
                ClampSymmetric(afterGimbal.Y, rcsCapacity.Y),
                ClampSymmetric(afterGimbal.Z, rcsCapacity.Z));
            var afterRcs = afterGimbal - rcs;
            rw = new Vec3(
                ClampSymmetric(afterRcs.X, reactionWheelTorque.Pitch),
                ClampSymmetric(afterRcs.Y, reactionWheelTorque.Yaw),
                ClampSymmetric(afterRcs.Z, reactionWheelTorque.Roll));
        }
        else
        {
            // RCS off: wheels take the remainder, RCS idle.
            rw = new Vec3(
                ClampSymmetric(afterGimbal.X, reactionWheelTorque.Pitch),
                ClampSymmetric(afterGimbal.Y, reactionWheelTorque.Yaw),
                ClampSymmetric(afterGimbal.Z, reactionWheelTorque.Roll));
            rcs = Vec3.Zero;
        }

        // Per-nozzle allocation (plan 376): the RCS share of the torque, as a fraction of each axis's capacity, goes to the nozzles whose own torque helps it;
        // a nozzle whose torque opposes it stays off. Force, propellant and the jets drawn all come from these duties.
        var residualForce = Vec3.Zero;
        double[]? rcsFiringThrusters = null;
        double massFlow = 0;
        if (rcsEnabled && rcsThrusters is { Count: > 0 } && (System.Math.Abs(rcs.X) + System.Math.Abs(rcs.Y) + System.Math.Abs(rcs.Z)) > 0)
        {
            var fraction = new Vec3(
                rcsCapacity.X > 0 ? rcs.X / rcsCapacity.X : 0.0,
                rcsCapacity.Y > 0 ? rcs.Y / rcsCapacity.Y : 0.0,
                rcsCapacity.Z > 0 ? rcs.Z / rcsCapacity.Z : 0.0);
            var duties = RcsAllocation.Duties(rcsThrusters, Vec3.Zero, fraction);
            var fired = false;
            foreach (var d in duties)
                fired |= d > 0;
            if (fired)
            {
                rcsFiringThrusters = duties;
                residualForce = RcsAllocation.Force(rcsThrusters, duties);
                massFlow = RcsAllocation.MassFlow(rcsThrusters, duties);
            }
        }

        return new ControlTorqueResult(
            rw + gimbal + rcs,
            massFlow,
            massFlow > 0 ? resourceName : null,
            gimbalPitchRadians,
            gimbalYawRadians,
            rw,
            gimbal,
            rcs,
            residualForce,
            rcsFiringThrusters,
            surfaceCommand,
            surfaceCredit,
            assistIntegrand);
    }

    /// <summary>
    /// One axis of the trim integrator (plan 355): add the trim to <paramref name="demand"/> on this axis when it applies, and
    /// return the proportional demand the caller should integrate (zero when the axis is commanded, has no surface
    /// authority, or the total demand already exceeds the capacity in the direction of the error: anti-windup).
    /// </summary>
    private static double SurfaceBlend(double surface, double all, double wSurf)
    {
        var share = all <= 1e-9 ? 0.0 : System.Math.Clamp(surface / all, 0.0, 1.0);
        return AttitudeHoldNaturalFrequencyRadPerSec + (wSurf - AttitudeHoldNaturalFrequencyRadPerSec) * share;
    }

    private static double TrimAxis(ref Vec3 demand, int axis, double playerRate, double authority, double trim, double capacity)
    {
        if (playerRate != 0 || authority <= 1e-9)
            return 0.0;
        var p = axis == 0 ? demand.X : axis == 1 ? demand.Y : demand.Z;
        var total = p + trim;
        demand = axis == 0 ? new Vec3(total, demand.Y, demand.Z)
            : axis == 1 ? new Vec3(demand.X, total, demand.Z)
            : new Vec3(demand.X, demand.Y, total);
        return System.Math.Abs(total) > capacity && System.Math.Sign(total) == System.Math.Sign(p) ? 0.0 : p;
    }

    /// <summary>
    /// One control axis of the surface blend: the command in [-1, 1] and the torque credited against the demand.
    /// </summary>
    /// <param name="authority">Full-deflection torque on this axis, N.m.</param>
    /// <param name="playerRate">The player's commanded rate on this axis, rad/s (zero when not commanding).</param>
    /// <param name="remaining">Demand left after the gimbal, N.m (zero when assist is off and the axis uncommanded).</param>
    private static (double Command, double Credit) SurfaceAxis(double authority, double playerRate, double remaining)
    {
        if (authority <= 1e-9)
            return (0.0, 0.0);

        // Full stick is the civility ceiling's rate (45 deg/s, the host's attitudeRateDegrees).
        var stick = playerRate / AttitudeHoldCivilityCeilingRadPerSec;
        var command = System.Math.Abs(stick) > 1e-9
            ? System.Math.Clamp(stick, -1.0, 1.0)
            : System.Math.Clamp(remaining / authority, -1.0, 1.0);

        var supplied = command * authority;
        var credit = 0.0;
        if (remaining > 0)
            credit = System.Math.Clamp(supplied, 0.0, remaining);
        else if (remaining < 0)
            credit = System.Math.Clamp(supplied, remaining, 0.0);
        return (command, credit);
    }

    /// <summary>
    /// Plan 2083: the nozzles' response speed (rad/s) for the slew: the slowest of the mounts that have one, or zero when none has (they answer at once).
    /// </summary>
    public static double GimbalSlewRate(IReadOnlyList<GimbalMount>? mounts)
    {
        var rate = 0.0;
        if (mounts is null)
            return rate;
        foreach (var mount in mounts)
        {
            if (mount.ResponseSpeedRadPerSec > 0)
                rate = rate == 0.0 ? mount.ResponseSpeedRadPerSec : System.Math.Min(rate, mount.ResponseSpeedRadPerSec);
        }
        return rate;
    }

    /// <summary>
    /// Plan 2062: the gimbal's share of one axis's demand when it shares the axis with the wheels: the demand in proportion to the gimbal's capacity
    /// over the combined capacity, clamped to the gimbal's own capacity. The wheels take what is left (their share never exceeds their capacity).
    /// </summary>
    private static double SharedWithWheels(double demand, double gimbalCapacity, double wheelCapacity)
    {
        if (gimbalCapacity <= 0)
            return 0;
        var combined = gimbalCapacity + System.Math.Max(0.0, wheelCapacity);
        return ClampSymmetric(demand * gimbalCapacity / combined, gimbalCapacity);
    }

    /// <summary>Clamp <paramref name="value"/> into [−<paramref name="limit"/>, +<paramref name="limit"/>].</summary>
    private static double ClampSymmetric(double value, double limit)
    {
        if (limit <= 0)
            return 0;
        if (value > limit)
            return limit;
        if (value < -limit)
            return -limit;
        return value;
    }

    /// <summary>
    /// World-frame translation force from RCS thrusters (plan 023c, rewritten for plan 029).
    /// Directional thrusters fire only when their direction has a positive projection onto the
    /// commanded direction. Zero-direction thrusters (fallback) pool as before.
    /// Off-CoM firing produces a coupled torque (τ = Σ r × F).
    /// <c>RCS off</c>, no parts, empty command, or zero total thrust → zero force and no drain.
    /// </summary>
    public static RcsTranslationResult TranslationForce(
        FlightControls controls,
        IReadOnlyList<RcsThruster>? thrusters,
        bool rcsEnabled,
        Quat orientation)
    {
        if (!rcsEnabled || thrusters is not { Count: > 0 })
            return default;

        // Plan 278: translate right pushes toward the pilot's right, which is body -X (the body +X axis is the pilot's left in this right-handed frame, see the type remarks).
        var command = new Vec3(-controls.TranslateRight, controls.TranslateUp, controls.TranslateForward);
        var mag = command.Magnitude;
        if (mag < 1e-12)
            return default;

        var duty = mag > 1.0 ? 1.0 : mag;
        var unit = command / mag;

        // Per-thruster firing state output (plan 029).
        var firingState = new double[thrusters.Count];

        var bodyForce = Vec3.Zero;
        var coupledTorque = Vec3.Zero;
        var totalMassFlowThrust = 0.0; // thrust weighted for mass flow calculation
        var ispWeighted = 0.0;
        string? resource = null;

        for (var i = 0; i < thrusters.Count; i++)
        {
            var t = thrusters[i];
            if (t.ThrustNewtons <= 0 || t.VacuumIspSeconds <= 0)
                continue;

            resource ??= t.ResourceName;

            double thrusterDuty;
            Vec3 forceDir;

            if (t.Direction.SqrMagnitude > 0)
            {
                // Directional thruster: fire only if projection onto command is positive.
                var projection = Vec3.Dot(t.Direction, unit);
                if (projection < RcsAllocation.MinimumAlignment)
                    continue;
                thrusterDuty = projection * duty;
                forceDir = t.Direction;
            }
            else
            {
                // Zero-direction fallback: omnidirectional, contributes along command direction.
                thrusterDuty = duty;
                forceDir = unit;
            }

            firingState[i] = thrusterDuty;
            var force = forceDir * (t.ThrustNewtons * thrusterDuty);
            bodyForce = bodyForce + force;

            // Translation→torque coupling: τ = r × F for off-CoM thrusters.
            if (t.ComRelativePosition.SqrMagnitude > 0)
                coupledTorque = coupledTorque + Vec3.Cross(t.ComRelativePosition, force);

            // Mass flow contribution.
            ispWeighted += t.VacuumIspSeconds * t.ThrustNewtons * thrusterDuty;
            totalMassFlowThrust += t.ThrustNewtons * thrusterDuty;
        }

        if (bodyForce.SqrMagnitude == 0 || resource is null)
            return default;

        var worldForce = orientation.Rotate(bodyForce);
        var meanIsp = totalMassFlowThrust > 0 ? ispWeighted / totalMassFlowThrust : SimpleThruster.StandardGravity;
        var massFlow = totalMassFlowThrust / (meanIsp * SimpleThruster.StandardGravity);
        return new RcsTranslationResult(bodyForce, worldForce, massFlow, resource, coupledTorque, firingState);
    }

    /// <summary>
    /// Kinematic-only path: apply pitch/yaw/roll rates over <paramref name="deltaTime"/> directly to
    /// <see cref="Attitude"/> as a single body-frame rotation (<see cref="Quat.FromAxisAngle"/> ×
    /// current attitude, then normalize) — no mass, torque, or <see cref="AttitudeState"/> involved.
    /// </summary>
    /// <remarks>
    /// Kept working unchanged (docs/plans/020-vessel-attitude-dynamics-task.md Block 4, "additive,
    /// not a breaking change") for any caller that explicitly wants the old override behaviour with
    /// no attitude dynamics.
    ///
    /// <para><b>Correction.</b> An earlier revision of this remark named
    /// <c>Periapsis.Sim.Presentation.DemoFreePlaySession</c> as a legitimate example of such a
    /// caller. That was wrong, and the error outlived the change that should have removed it: 021d
    /// migrated that session onto real attitude dynamics but left this call in place beside it, so
    /// the kinematic attitude kept being integrated and kept being the one the presentation layer
    /// rendered — which made every part of 019–021 invisible in the live scene while the tests all
    /// passed. A caller running attitude dynamics must not also call this method.</para>
    ///
    /// A caller that wants real attitude dynamics should read
    /// <see cref="AttitudeState.Orientation"/> as the vessel's actual attitude and use
    /// <see cref="ControlTorque"/> instead of this method to turn <see cref="PitchRate"/>/
    /// <see cref="YawRate"/>/<see cref="RollRate"/> into a torque contribution.
    /// </remarks>
    /// <param name="controlFrame">
    /// Body-frame rotation <c>K</c> of the vessel's control frame (plan 089). The commanded pitch/yaw/roll are
    /// rates about the control axes, so the rate vector is rotated by <c>K</c> into the body frame before it is
    /// applied. Null is identity (the rate vector is already body frame, as before).
    /// </param>
    public static FlightControls Integrate(FlightControls controls, double deltaTime, Quat? controlFrame = null)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return controls;

        var omega = BodyRate(controls);
        if (controlFrame is { } k)
            omega = k.Rotate(omega);
        var angle = omega.Magnitude * deltaTime;
        if (angle == 0)
            return controls;

        var dq = Quat.FromAxisAngle(omega, angle);
        return controls with { Attitude = (controls.Attitude * dq).Normalized };
    }

    /// <summary>
    /// Unit quaternion that maps body +Z → <paramref name="worldForward"/> and body +Y
    /// as close as possible to <paramref name="worldUp"/>.
    /// </summary>
    public static Quat LookRotation(Vec3 worldForward, Vec3 worldUp)
    {
        var forward = worldForward.Normalized;
        if (forward.SqrMagnitude == 0)
            return Quat.Identity;

        var right = Vec3.Cross(worldUp, forward);
        if (right.SqrMagnitude < 1e-24)
        {
            var hint = System.Math.Abs(forward.Y) < 0.9 ? Vec3.UnitY : Vec3.UnitX;
            right = Vec3.Cross(hint, forward);
        }

        right = right.Normalized;
        var up = Vec3.Cross(forward, right);
        return FromBasis(right, up, forward);
    }

    /// <summary>
    /// Quaternion whose columns are the images of +X, +Y, +Z (right, up, forward).
    /// </summary>
    private static Quat FromBasis(Vec3 x, Vec3 y, Vec3 z)
    {
        var trace = x.X + y.Y + z.Z;
        if (trace > 0)
        {
            var s = System.Math.Sqrt(trace + 1.0) * 2.0;
            return new Quat((y.Z - z.Y) / s, (z.X - x.Z) / s, (x.Y - y.X) / s, 0.25 * s).Normalized;
        }

        if (x.X > y.Y && x.X > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + x.X - y.Y - z.Z) * 2.0;
            return new Quat(0.25 * s, (x.Y + y.X) / s, (z.X + x.Z) / s, (y.Z - z.Y) / s).Normalized;
        }

        if (y.Y > z.Z)
        {
            var s = System.Math.Sqrt(1.0 + y.Y - x.X - z.Z) * 2.0;
            return new Quat((x.Y + y.X) / s, 0.25 * s, (y.Z + z.Y) / s, (z.X - x.Z) / s).Normalized;
        }

        var sZ = System.Math.Sqrt(1.0 + z.Z - x.X - y.Y) * 2.0;
        return new Quat((z.X + x.Z) / sZ, (y.Z + z.Y) / sZ, 0.25 * sZ, (x.Y - y.X) / sZ).Normalized;
    }

    private static double Clamp01(double value) =>
        value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;

    private static double ClampUnit(double value) =>
        value < -1.0 ? -1.0 : value > 1.0 ? 1.0 : value;
}
