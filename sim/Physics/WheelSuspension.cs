// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Per-wheel state for suspension and rotation (plan 039b Block 1).
/// Compression, spin angle, and steering angle that persist across frames.
/// </summary>
public readonly record struct WheelState(
    double CompressionMetres,
    double SpinAngleRadians,
    double SteeringAngleRadians,
    double SpinRateRadiansPerSecond = 0.0)
{
    /// <summary>Plan 341: the wheel's own spin rate (rad/s, the sign the renderer's spin angle advances with); it follows the ground while in contact and coasts down in the air.</summary>
    public double SpinRateRadiansPerSecond { get; init; } = SpinRateRadiansPerSecond;

    /// <summary>Suspension compression in metres (≥ 0, clamped to suspension distance).</summary>
    public double CompressionMetres { get; init; } = CompressionMetres;

    /// <summary>Wheel spin angle in radians (wraps naturally via physics).</summary>
    public double SpinAngleRadians { get; init; } = SpinAngleRadians;

    /// <summary>Steering deflection in radians, clamped to steering range.</summary>
    public double SteeringAngleRadians { get; init; } = SteeringAngleRadians;
}

/// <summary>
/// Plan 341: each wheel's visual spin, with inertia. In contact the wheel is brought to the rate that matches the ground speed
/// (time constant <see cref="GripSeconds"/>); in the air it keeps what it had and loses it slowly (<see cref="CoastSeconds"/>).
/// </summary>
public static class WheelSpin
{
    /// <summary>[H] Time constant (s) with which a wheel in contact comes up to the rate of the ground.</summary>
    public const double GripSeconds = 0.12;

    /// <summary>[H] Time constant (s) of the bearing and air drag that slows a wheel off the ground.</summary>
    public const double CoastSeconds = 4.0;

    /// <summary>The wheel's spin rate after <paramref name="dt"/>, given the rate the ground would turn it at.</summary>
    public static double Advance(double rate, double groundRate, bool inContact, double dt)
    {
        if (dt <= 0)
            return rate;
        return inContact
            ? groundRate + (rate - groundRate) * System.Math.Exp(-dt / GripSeconds)
            : rate * System.Math.Exp(-dt / CoastSeconds);
    }
}

/// <summary>
/// Contact point and normal at a wheel location (plan 039b Block 2).
/// </summary>
public readonly record struct WheelContactPoint(
    Vec3 PositionBodyFrame,
    Vec3 SurfaceNormalBodyFrame,
    double PenetrationDepthMetres);

/// <summary>
/// Force and torque at a wheel contact point (plan 039b Block 2).
/// </summary>
public readonly record struct WheelForceResult(
    Vec3 ForceBodyFrame,
    Vec3 TorqueAboutCoMBodyFrame);

/// <summary>
/// Wheel suspension and tire model (plan 039b Block 2, extended in plan 068 Block 3).
/// Per-wheel spring-damper suspension, slip-based tire friction, and rolling resistance.
/// Each wheel resolved independently; no cross-wheel coupling in this milestone.
/// </summary>
/// <remarks>
/// Model assumptions:
/// - Spring and damper act along the surface normal (simplification: wheels always stay upright).
/// - Tire friction uses a simple slip-ratio model: grip depends on the magnitude of slip
///   between wheel surface velocity and ground contact velocity.
/// - Rolling resistance opposes motion in the ground plane when not under throttle.
/// - No load transfer or load-dependent friction variations (single-wheel, local model).
/// - Wheel always stays in contact (no wheel-lift check; this milestone assumes level terrain).
///
/// Plan 068: the ground path no longer uses <see cref="ComputeWheelForce"/>; it uses
/// <see cref="GroundContactDynamics"/> with <see cref="SpringConstant"/> and
/// <see cref="DamperCoefficient"/>, per contact, with load-limited friction. The remarks above
/// describe this legacy single-normal model only.
/// </remarks>
public static class WheelSuspension
{
    /// <summary>
    /// [H] Plan 068 §D normalising constant. With
    /// <c>k = springRatio × maximumLoad(N) / travel / C</c>, a part at its rated load compresses by
    /// <c>C / springRatio</c> of its travel. The 13 stock parts span <c>springRatio</c> 24–144, so
    /// "never bottomed out, never under 10 %" admits only 14.4 &lt; C &lt; 24; 18 sits near the
    /// geometric middle (0.75 and 0.125 at the extremes). See the plan's settle-sweep table.
    /// </summary>
    public const double SpringNormalisingConstant = 18.0;

    /// <summary>Standard gravity used to turn <c>maximumLoad</c> into newtons.</summary>
    public const double StandardGravity = 9.81;

    /// <summary>
    /// Spring constant in N/m by the plan 068 §D rule ([H]: the meaning of <c>springRatio</c> is not
    /// established by any spec; see <c>docs/observations/QUEUE.md</c>).
    /// </summary>
    public static double SpringConstant(WheelSpec spec)
    {
        Guard.ThrowIfNull(spec);
        if (spec.SuspensionDistanceMetres <= 0 || spec.MaximumLoadNewtons <= 0 || spec.SpringRatio <= 0)
            return 0.0;
        return spec.SpringRatio * spec.MaximumLoadNewtons / spec.SuspensionDistanceMetres / SpringNormalisingConstant;
    }

    /// <summary>
    /// [H] Plan 341: at the weight it actually carries, a wheel sags by <c>SagConstant / springRatio</c> of its travel (the M1, ratio 28: 29 %;
    /// a ratio-144 free wheel: 6 %). The rated-load rule above gave a 1 t rover on four 10 t wheels a 3 mm sag, a spring that is rigid on any
    /// ground that is not flat to the millimetre (two wheels of four hung in the air on the moon).
    /// </summary>
    public const double SagConstant = 8.0;

    /// <summary>Spring constant in N/m for a wheel that carries <paramref name="massShareKg"/> at <paramref name="accelerationMetresPerSecondSquared"/> and sags by <see cref="SagConstant"/> / springRatio of its travel.</summary>
    public static double LoadSpringConstant(double springRatio, double massShareKg, double accelerationMetresPerSecondSquared, double travelMetres)
    {
        if (springRatio <= 0 || massShareKg <= 0 || accelerationMetresPerSecondSquared <= 0 || travelMetres <= 0)
            return 0.0;
        return springRatio * massShareKg * accelerationMetresPerSecondSquared / travelMetres / SagConstant;
    }

    /// <summary>
    /// Damper constant in N·s/m: <c>damperRatio</c> × the critical damping of this element's share of
    /// the vessel's mass ([H]). Uses the vessel's actual mass share rather than the rated load: rated
    /// load on a light craft gives a damper the 2 ms explicit substep cannot integrate stably.
    /// </summary>
    public static double DamperCoefficient(double damperRatio, double springNPerMetre, double massShareKg)
    {
        if (springNPerMetre <= 0 || massShareKg <= 0 || damperRatio <= 0)
            return 0.0;
        return damperRatio * 2.0 * System.Math.Sqrt(springNPerMetre * massShareKg);
    }

    /// <summary>Static compression as a fraction of travel when the part carries its rated load.</summary>
    public static double RatedLoadCompressionFraction(WheelSpec spec)
    {
        var k = SpringConstant(spec);
        return k > 0 ? spec.MaximumLoadNewtons / k / spec.SuspensionDistanceMetres : double.NaN;
    }

    /// <summary>
    /// Compute force and torque at one wheel contact point for one physics substep.
    /// </summary>
    /// <param name="wheelSpec">Wheel module data (spring/damper ratios, suspension distance, radius, etc.).</param>
    /// <param name="wheelState">Current wheel compression, spin, and steering angles.</param>
    /// <param name="contact">Contact point location and normal in body frame.</param>
    /// <param name="vesselVelocityBodyFrame">Vessel's linear velocity at the wheel contact point, in body frame (m/s).</param>
    /// <param name="vesselAngularVelocityBodyFrame">Vessel's angular velocity in body frame (rad/s).</param>
    /// <param name="throttleInput">Throttle command in [0, 1] (applied to wheel motor if present).</param>
    /// <param name="brakeInput">Brake command in [0, 1].</param>
    /// <param name="deltaTime">Substep duration (s).</param>
    /// <param name="gravity">Magnitude of surface gravity (m/s²), used to estimate normal load.</param>
    /// <returns>Force and torque in body frame, ready to integrate into vessel dynamics.</returns>
    /// <remarks>
    /// The normal load is estimated from suspension compression and wheel mass (approximation):
    /// <c>load = wheel_mass * g + spring_force</c>. The wheel mass itself is not tracked in this
    /// milestone (wheels are attached to parts whose mass is in the assembly) — the spring constant
    /// is used as a proxy, tuned empirically to give reasonable grip.
    ///
    /// Friction breakdown:
    /// - <b>Longitudinal (drive/brake):</b> slip ratio = (wheel surface velocity - ground velocity) / max(ground speed, wheel speed).
    ///   Grip decreases with slip ratio in a simple linear-then-saturation model.
    /// - <b>Lateral (steering):</b> slip angle between wheel heading and velocity direction.
    ///   Lateral grip similarly degrades with slip.
    /// - <b>Rolling resistance:</b> a small fixed fraction of the normal load, opposing ground-plane motion.
    /// </remarks>
    public static WheelForceResult ComputeWheelForce(
        WheelSpec wheelSpec,
        WheelState wheelState,
        WheelContactPoint contact,
        Vec3 vesselVelocityBodyFrame,
        Vec3 vesselAngularVelocityBodyFrame,
        double throttleInput,
        double brakeInput,
        double deltaTime,
        double gravity)
    {
        Guard.ThrowIfNull(wheelSpec);
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (gravity < 0)
            throw new ArgumentOutOfRangeException(nameof(gravity), "Gravity must be ≥ 0.");

        var compression = System.Math.Clamp(
            wheelState.CompressionMetres,
            0.0,
            wheelSpec.SuspensionDistanceMetres);

        // --- SUSPENSION FORCE (along contact normal) ---
        // Spring: F_spring = -k * compression
        // Damper: F_damper = -c * dCompression/dt
        // Simplified model: use spring ratio as a spring-constant multiplier.
        // Typical: springRatio ~ 28.0, damperRatio ~ 2.0 (from WheelPartData defaults).

        // Spring constant: empirically scaled from the ratios (not a "true" spring constant
        // in N/m, but a tuned multiplier for the suspension model).
        var springConstant = wheelSpec.SpringRatio * 1000.0; // Example tuning: 28000 N/m
        var damperCoefficient = wheelSpec.DamperRatio * 500.0; // Example tuning: 1000 N·s/m

        // --- FRICTION MODEL (velocity decomposition happens first: the damper below needs the
        //     same normal-direction velocity component the friction model already needs) ---
        // Component along normal: the vessel's closing velocity toward the ground. Positive means
        // moving away from the ground (compression decreasing); negative means moving into it.
        var normalComponent = Vec3.Dot(vesselVelocityBodyFrame, contact.SurfaceNormalBodyFrame);

        // Ground-plane velocity (perpendicular to normal).
        var groundPlaneVelocity = vesselVelocityBodyFrame - contact.SurfaceNormalBodyFrame * normalComponent;

        // Spring force: positive compression (wheel pushed into ground) produces positive (upward) force.
        var springForce = springConstant * compression;
        // Compression increases as the vessel moves toward the ground, i.e. the negative of the
        // outward-normal velocity component computed above.
        var compressionRate = -normalComponent;
        // The damper opposes the RATE of compression change, in the same sense as the spring: while
        // compressing (rate > 0) it adds to the upward reaction force (resisting the wheel moving
        // further into the ground); while rebounding (rate < 0) it subtracts from the spring's own
        // push (bleeding energy on the way back out, rather than launching the vehicle). A `-` sign
        // here instead of `+` makes the damper add energy every cycle instead of removing it — an
        // unstable "anti-damper" that never lets the wheel settle, which is exactly what the first
        // draft's settle test would have caught had it actually run compression forward over time
        // instead of only checking single static force evaluations.
        var damperForce = damperCoefficient * compressionRate;

        var normalForce = springForce + damperForce;
        // Clamp: normal force cannot pull the ground (must stay ≥ 0).
        normalForce = System.Math.Max(0.0, normalForce);

        var totalNormalForce = normalForce;

        // Wheel surface velocity at contact point (from spin and steering).
        // Spin contributes tangential velocity; for simplicity, assume spin axis is aligned with
        // suspension (simplified assumption: spin contributes along a "forward" direction in the ground plane).
        var wheelSpinVelocity = wheelSpec.RadiusMetres * GetSpinRate(wheelState, throttleInput);

        // Longitudinal direction (along the wheel's heading in ground plane).
        var steeringAngle = System.Math.Clamp(
            wheelState.SteeringAngleRadians,
            -wheelSpec.SteeringRangeDegreesOrZero * System.Math.PI / 180.0,
            wheelSpec.SteeringRangeDegreesOrZero * System.Math.PI / 180.0);

        // Rotate the wheel's own forward/right axes by the steering angle, about body +Y (up) — the
        // same "wheel stays upright, level terrain" simplification already declared in the class
        // remarks. Without this, steering input has no effect on the computed force direction at
        // all, which was this function's first-draft bug.
        var cosSteer = System.Math.Cos(steeringAngle);
        var sinSteer = System.Math.Sin(steeringAngle);
        var longitudinalAxis = new Vec3(sinSteer, 0, cosSteer); // Body +Z (forward) rotated by steering
        var lateralAxis = new Vec3(cosSteer, 0, -sinSteer);     // Perpendicular, in the same plane

        var groundSpeed = groundPlaneVelocity.Magnitude;
        var longitudinalVelocity = Vec3.Dot(groundPlaneVelocity, longitudinalAxis);
        var lateralVelocity = Vec3.Dot(groundPlaneVelocity, lateralAxis);

        // Slip calculations.
        var slipDenom = System.Math.Max(System.Math.Abs(longitudinalVelocity), System.Math.Abs(wheelSpinVelocity));
        var longitudinalSlipRatio = slipDenom > 1e-6
            ? (wheelSpinVelocity - longitudinalVelocity) / slipDenom
            : 0.0;

        var lateralSlipAngle = groundSpeed > 1e-6
            ? System.Math.Atan2(lateralVelocity, System.Math.Max(System.Math.Abs(longitudinalVelocity), 0.1))
            : 0.0;

        // Friction coefficients (simplified; no load dependency in this milestone).
        const double frictionCoefficient = 0.8; // Typical tire friction.
        const double lateralFrictionCoefficient = 0.7;

        // Longitudinal grip: decreases with slip ratio.
        var longitudinalGrip = frictionCoefficient * (1.0 - System.Math.Abs(longitudinalSlipRatio) * 0.5);
        longitudinalGrip = System.Math.Clamp(longitudinalGrip, 0.0, frictionCoefficient);

        // Lateral grip: decreases with slip angle.
        var lateralGripFactor = System.Math.Cos(lateralSlipAngle); // Simpler model: cos falloff.
        lateralGripFactor = System.Math.Max(0.0, lateralGripFactor);
        var lateralGrip = lateralFrictionCoefficient * lateralGripFactor;

        // Friction forces (in ground plane). Kinetic friction on the vehicle opposes the contact
        // patch's velocity relative to the ground, which is (vehicle velocity) minus (wheel surface
        // velocity from spin) in the longitudinal direction — so the force ON THE VEHICLE carries
        // the OPPOSITE sign, i.e. Sign(wheelSpinVelocity - longitudinalVelocity), not
        // Sign(longitudinalVelocity - wheelSpinVelocity). Getting this backwards would mean pressing
        // the throttle decelerates the vehicle instead of driving it forward.
        var driveFriction = totalNormalForce * longitudinalGrip *
            System.Math.Sign(wheelSpinVelocity - longitudinalVelocity);

        // The wheel never spins laterally, so the contact patch's lateral velocity relative to the
        // ground is exactly the vehicle's own lateral velocity — friction on the vehicle opposes it
        // directly (unlike the longitudinal case, there is no wheel-surface term to subtract first).
        var lateralFrictionForce = -totalNormalForce * lateralGrip * System.Math.Sign(lateralVelocity);

        double longitudinalFrictionForce;
        if (brakeInput > 0)
        {
            // Braking overrides driving: it demands an additional retarding force opposing the
            // vehicle's current motion, capped by both the available tyre traction and the brake's
            // own torque capacity — not a clamp on whatever the drive/slip friction already computed
            // (clamping DOWN an existing large friction value, as the first draft did, would make
            // braking harder REDUCE the stopping force whenever coasting friction already exceeded
            // the brake's own cap).
            var maxBrakeFriction = System.Math.Min(
                totalNormalForce * frictionCoefficient,
                (wheelSpec.MaxBrakeTorque / wheelSpec.RadiusMetres) * brakeInput);
            longitudinalFrictionForce = -maxBrakeFriction * System.Math.Sign(longitudinalVelocity);
        }
        else
        {
            longitudinalFrictionForce = driveFriction;

            // Rolling resistance: oppose motion when not under throttle (and not braking — braking
            // already accounts for all retardation above).
            const double rollingResistanceCoefficient = 0.05; // Typical value.
            if (throttleInput < 1e-3 && System.Math.Abs(longitudinalVelocity) > 1e-6)
            {
                longitudinalFrictionForce -= rollingResistanceCoefficient * totalNormalForce * System.Math.Sign(longitudinalVelocity);
            }
        }

        // --- ASSEMBLE FORCE IN BODY FRAME ---
        var frictionForce = longitudinalAxis * longitudinalFrictionForce +
                            lateralAxis * lateralFrictionForce;

        // Total force: normal component + friction.
        var totalForce = contact.SurfaceNormalBodyFrame * totalNormalForce + frictionForce;

        // --- TORQUE ABOUT CENTRE OF MASS ---
        // The drive/brake force is already realised above as ground-plane friction reacting against
        // the commanded wheel spin rate (`driveFriction`, from the slip-ratio model) — there is no
        // separate motor torque to add here. A motor torque applied directly to the vessel body would
        // double-count the propulsive force this model already derives from tyre slip.
        var torque = Vec3.Cross(contact.PositionBodyFrame, totalForce);

        return new WheelForceResult(totalForce, torque);
    }

    /// <summary>
    /// Estimate wheel spin rate from throttle input and current spin angle.
    /// Returns the angular velocity (rad/s) at the contact patch.
    /// </summary>
    private static double GetSpinRate(WheelState wheelState, double throttleInput)
    {
        // Simplified: throttle input directly commands a target spin rate.
        // A real implementation would integrate spin angle over time with damping.
        // For this block's settle test, we just use a constant relationship.
        const double maxSpinRate = 50.0; // rad/s (reasonable for a rover wheel).
        return throttleInput * maxSpinRate;
    }
}
