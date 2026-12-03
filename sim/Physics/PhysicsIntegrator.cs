// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Fixed-step RK4 integration of point-mass two-body gravity plus optional accelerations
/// (docs/09 §2.2): <c>a_g = −μ r / |r|³</c>, plus thrust and/or drag.
/// </summary>
public static class PhysicsIntegrator
{
    /// <summary>
    /// One RK4 step with constant extra acceleration (legacy / simple callers).
    /// </summary>
    public static PhysicsState Step(
        PhysicsState state,
        double mu,
        double deltaTime,
        Vec3? extraAcceleration = null)
    {
        var aExtra = extraAcceleration ?? Vec3.Zero;
        return Step(state, mu, deltaTime, (r, v) => aExtra);
    }

    /// <summary>
    /// One RK4 step. <paramref name="extraAcceleration"/> may depend on (r, v) — e.g. drag.
    /// Total <c>a = a_g(r) + a_extra(r,v)</c>. <paramref name="mu"/> may be 0 (no gravity).
    /// </summary>
    public static PhysicsState Step(
        PhysicsState state,
        double mu,
        double deltaTime,
        Func<Vec3, Vec3, Vec3> extraAcceleration)
    {
        Guard.ThrowIfNull(extraAcceleration);
        if (mu < 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "μ must be ≥ 0 (0 disables gravity).");
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Δt must be ≥ 0.");
        if (deltaTime == 0)
            return state;

        var r = state.Position;
        var v = state.Velocity;
        var dt = deltaTime;

        Vec3 Accel(Vec3 rr, Vec3 vv) => Acceleration(mu, rr, extraAcceleration(rr, vv));

        var k1v = Accel(r, v);
        var k1r = v;

        var r2 = r + k1r * (0.5 * dt);
        var v2 = v + k1v * (0.5 * dt);
        var k2v = Accel(r2, v2);
        var k2r = v2;

        var r3 = r + k2r * (0.5 * dt);
        var v3 = v + k2v * (0.5 * dt);
        var k3v = Accel(r3, v3);
        var k3r = v3;

        var r4 = r + k3r * dt;
        var v4 = v + k3v * dt;
        var k4v = Accel(r4, v4);
        var k4r = v4;

        var rNew = r + (k1r + k2r * 2.0 + k3r * 2.0 + k4r) * (dt / 6.0);
        var vNew = v + (k1v + k2v * 2.0 + k3v * 2.0 + k4v) * (dt / 6.0);

        return state with
        {
            Position = rNew,
            Velocity = vNew,
            UniversalTime = state.UniversalTime + dt,
        };
    }

    /// <summary>
    /// Convenience: gravity + constant thrust + optional drag (drag evaluated at each RK4 stage).
    /// </summary>
    public static PhysicsState StepWithAero(
        PhysicsState state,
        double mu,
        double deltaTime,
        double mass,
        Vec3 thrustAcceleration,
        AtmosphereSource? atmosphere = null,
        AeroProfile? aeroProfile = null,
        double? rotationPeriodSeconds = null)
    {
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));

        return Step(state, mu, deltaTime, (r, v) =>
        {
            var a = thrustAcceleration;
            if (atmosphere is AtmosphereSource atm && aeroProfile is AeroProfile profile)
            {
                // Atmosphere co-rotation correction (plan 021a): subtract the inertial surface
                // velocity of the rotating body so that vAtm is the velocity relative to the
                // co-rotating air mass, not a fictitious column of still air over the body centre.
                var vAtm = v - Frames.BodyFixedFrame.SurfaceVelocity(r, rotationPeriodSeconds);
                a += DragForce.Acceleration(r, vAtm, mass, atm, profile);
            }
            return a;
        }) with { Mass = mass };
    }

    /// <summary>Two-body gravity + extra. Gravity omitted when μ = 0.</summary>
    public static Vec3 Acceleration(double mu, Vec3 position, Vec3 extraAcceleration)
    {
        if (mu == 0)
            return extraAcceleration;

        var r2 = position.SqrMagnitude;
        if (r2 == 0)
            throw new ArgumentException("Position at attractor centre; gravity undefined.", nameof(position));
        var r = System.Math.Sqrt(r2);
        var invR3 = 1.0 / (r2 * r);
        return position * (-mu * invR3) + extraAcceleration;
    }

    /// <summary>
    /// One RK4 translational step (gravity + <paramref name="thrustAcceleration"/> + optional
    /// per-part aerodynamic force) advanced <b>together with</b> <paramref name="attitude"/>
    /// (docs/plans/020-vessel-attitude-dynamics-task.md Block 4) — the attitude-aware parallel to
    /// <see cref="StepWithAero"/>, named the same way for the same reason: a richer capability gets
    /// a new method, not a silent behaviour change to <see cref="Step"/>/<see cref="StepWithAero"/>,
    /// which remain byte-for-byte unchanged and keep working for every caller that doesn't pass an
    /// <see cref="Physics.AttitudeState"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Frame (the reconciliation this plan's Block 1/Block 3 both flagged as the top risk, worked
    /// out concretely here — read this before changing anything below).</b>
    /// <paramref name="attitude"/>.<c>Orientation</c> is a BODY-frame-to-WORLD orientation (forward =
    /// <c>Orientation.Rotate(+Z)</c>, per <see cref="FlightControls"/>'s convention that
    /// <see cref="Physics.AttitudeState"/> deliberately mirrors). <paramref name="bodyFrameParts"/>
    /// must be body-frame poses — i.e. the output of <c>CraftAssembly.RebaseToCentreOfMass</c> with
    /// <c>CraftAssembly.AssemblyToBodyPose</c> applied to each rebased part (the same conversion
    /// <c>SimPresentationAdapter</c> already does for rendering), <b>not</b> the raw assembly-frame
    /// list <c>RebaseToCentreOfMass</c> returns on its own.
    /// </para>
    /// <para>
    /// <see cref="VesselAeroSampler.Sample"/> itself is frame-agnostic and requires its own
    /// <c>orientation</c>, <c>velocityRelativeToAtmosphere</c>, and every part's <c>LocalPose</c> to
    /// share <i>one</i> frame throughout — including the lever-arm cross product, which uses each
    /// part's <c>LocalPose.Position</c> <b>raw</b> (no further rotation). Passing this method's own
    /// (body→world) <paramref name="attitude"/>.<c>Orientation</c> straight through as that
    /// <c>orientation</c> argument, alongside body-frame parts and WORLD-frame velocity (<c>r</c>,
    /// <c>v</c> — <see cref="PhysicsState"/>'s own convention), is exactly the silently-wrong mismatch
    /// both blocks warned about: it composes to a part→world transform for the force/torque, then
    /// crosses that world-frame force against a body-frame (un-rotated) lever arm — dimensionally
    /// inconsistent, and confirmed wrong empirically (a hand-built fore/aft fixture, run through this
    /// method, put the resulting torque on the wrong axis relative to the physically-expected
    /// weathervaning direction).
    /// </para>
    /// <para>
    /// <b>The fix, and why it satisfies <see cref="VesselAeroSampler.Sample"/>'s own contract:</b>
    /// rotate the WORLD-frame velocity into BODY frame first
    /// (<c>attitude.Orientation.Inverse.Rotate(v)</c>), and pass <see cref="Quat.Identity"/> as
    /// <see cref="VesselAeroSampler.Sample"/>'s own <c>orientation</c> parameter. With that, the three
    /// inputs <see cref="VesselAeroSampler.Sample"/> requires to share one frame — its <c>orientation</c>
    /// (now identity, contributing nothing), the rotated velocity, and <paramref name="bodyFrameParts"/>
    /// — all genuinely share BODY frame, with no composition needed at all (<c>partToVessel =
    /// Identity * part.LocalPose.Rotation = part.LocalPose.Rotation</c>, mapping part-local straight to
    /// body frame, matching where the lever arm already lives). This is also the convention
    /// <c>VesselAeroSamplerTests</c>' own <i>physically meaningful</i> fixtures already exercise
    /// (<c>Asymmetric_fore_aft_drag_produces_torque_toward_the_low_drag_side</c> and its symmetric
    /// counterpart both call <c>Sample</c> with <c>Quat.Identity</c>) — the one test with a non-identity
    /// orientation is checking the function's fidelity to its own documented composition formula, not
    /// asserting that a non-identity orientation is how a real caller should invoke it.
    /// The returned <see cref="VesselAeroResult.NetForce"/> is therefore BODY frame and is rotated back
    /// out (<c>attitude.Orientation.Rotate(...)</c>) before being added to the WORLD-frame acceleration;
    /// <see cref="VesselAeroResult.NetTorque"/> is already BODY frame, exactly what
    /// <see cref="Physics.AttitudeState.Integrate"/>'s <c>netTorque</c> parameter expects — no further
    /// conversion.
    /// </para>
    /// <para>
    /// <b>Per-RK4-stage aero, zero extra <see cref="VesselAeroSampler"/> evaluations for torque.</b>
    /// When <paramref name="atmosphere"/>, <paramref name="bodyFrameParts"/>,
    /// <paramref name="dragCubesByPartName"/> and <paramref name="physics"/> are all supplied, the
    /// per-part aero force is evaluated at each of the RK4 stage's (r, v) — the same pattern
    /// <see cref="StepWithAero"/> already uses for the flat <c>AeroProfile</c> drag. The very first
    /// stage evaluation (k1, at the state's actual (r, v) — "start of step") is captured and its
    /// <see cref="VesselAeroResult.NetTorque"/> reused as <i>the</i> aerodynamic torque for this
    /// step's attitude integration, rather than sampling a second time — <see cref="Physics.AttitudeState.Integrate"/>
    /// is itself a single per-step (non-RK4-staged) update, matching the precedent that
    /// <see cref="FlightControls.Integrate"/> is likewise not stage-integrated, so a start-of-step
    /// torque sample is the natural granularity, not a shortcut.
    /// </para>
    /// <para>
    /// <b>Damping.</b> <paramref name="angularDragMultiplier"/> (<c>Physics.cfg</c>'s
    /// <c>angularDragMultiplier</c>) is applied as <c>AngularVelocity *= max(0, 1 −
    /// angularDragMultiplier * deltaTime)</c> — a simple linear/multiplicative damping picked (per
    /// the task doc's explicit either/or) over an additive <c>netTorque −= angularDragMultiplier *
    /// AngularVelocity</c> term because it needs no assumption about <paramref name="angularDragMultiplier"/>'s
    /// absolute units beyond "a rate" and cannot itself destabilize the integration (the <c>max(0, …)</c>
    /// floor rules out an overshoot into a sign flip at a large <c>deltaTime</c>). The damping is
    /// applied to the angular velocity <i>after</i> <see cref="Physics.AttitudeState.Integrate"/> has
    /// already advanced <c>Orientation</c> using the undamped, torque-updated velocity for this step
    /// — i.e. damping affects next step's rotation, not this one's — a documented semi-implicit
    /// simplification that is negligible at the small <c>deltaTime</c> this project's fixed-step
    /// loops already use.
    /// </para>
    /// </remarks>
    /// <param name="controlTorque">
    /// The control contribution, e.g. from <see cref="FlightControls.ControlTorque"/> — added to the
    /// aerodynamic torque (if any) before <see cref="Physics.AttitudeState.Integrate"/>.
    /// </param>
    public static (PhysicsState State, AttitudeState Attitude, Aero.VesselAeroResult Aero) StepWithAttitude(
        PhysicsState state,
        AttitudeState attitude,
        double mu,
        double deltaTime,
        double mass,
        Vec3 thrustAcceleration,
        Vec3 controlTorque,
        double momentOfInertia,
        double angularDragMultiplier,
        AtmosphereSource? atmosphere = null,
        IReadOnlyList<CraftAssemblyPart>? bodyFrameParts = null,
        IReadOnlyDictionary<string, PartDragCubes>? dragCubesByPartName = null,
        PhysicsConfig? physics = null,
        double? rotationPeriodSeconds = null,
        IReadOnlyDictionary<string, Data.Parts.LiftingSurfaceEntry>? liftingSurfacesByPartName = null,
        Periapsis.Sim.Aero.VesselDragOcclusion? dragOcclusion = null)
    {
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));
        if (angularDragMultiplier < 0)
            throw new ArgumentOutOfRangeException(nameof(angularDragMultiplier));

        var netAeroTorque = Vec3.Zero;
        var torqueCaptured = false;
        // Plan 1794: a hosted mod's bodies' load (a DLL engine's thrust): applied in the air or not, as the thrust is.
        var partLoad = dragOcclusion?.PartLoad;

        // The drag/lift breakdown is captured from THE SAME sample whose NetTorque is applied below
        // (plan 027 Block 1). It must not be recomputed anywhere else: a second, independently
        // sampled figure can disagree with the force the craft actually felt, which is the failure
        // 025's Risk table names and the reason its overlay could have shown a plausible-looking
        // arrow that was not the applied force.
        var netAero = Aero.VesselAeroResult.Zero;
        var aeroReady = atmosphere is not null && bodyFrameParts is not null
            && dragCubesByPartName is not null && physics is not null;

        Vec3 ExtraAcceleration(Vec3 r, Vec3 v)
        {
            var a = thrustAcceleration;
            if (partLoad is { } load)
                a += attitude.Orientation.Rotate(load.ForceBody) / mass;
            if (!aeroReady)
                return a;

            // Frame reconciliation (see this method's remarks): the airflow is rotated from WORLD into BODY
            // frame first, then Quat.Identity is passed as VesselAeroSampler.Sample's own "orientation" —
            // bodyFrameParts and the rotated velocity now share one frame (body) with no further composition.
            if (!TryAirflowBody(r, v, attitude.Orientation, atmosphere!.Value, rotationPeriodSeconds,
                    out var velocityBody, out var mach, out var density, allowStill: dragOcclusion?.Rotors is not null))
                return a;
            var result = VesselAeroSampler.Sample(
                Quat.Identity, velocityBody, mach, density, bodyFrameParts!, dragCubesByPartName!, physics!,
                liftingSurfacesByPartName: liftingSurfacesByPartName,
                dragOcclusion: dragOcclusion, angularVelocityBody: attitude.AngularVelocity);
            a += attitude.Orientation.Rotate(result.NetForce) / mass;

            if (!torqueCaptured)
            {
                // Already body frame (orientation was Identity in the Sample call above) — exactly
                // what AttitudeState.Integrate's netTorque parameter expects.
                netAeroTorque = result.NetTorque;
                netAero = result;
                torqueCaptured = true;
            }

            return a;
        }

        var newState = Step(state, mu, deltaTime, ExtraAcceleration) with { Mass = mass };

        var totalTorque = netAeroTorque + controlTorque + (partLoad?.TorqueBody ?? Vec3.Zero);
        var afterTorque = AttitudeState.Integrate(attitude, totalTorque, momentOfInertia, deltaTime);

        if (deltaTime == 0)
            return (newState, afterTorque, netAero);

        // Angular drag scales with atmospheric density — no air, no drag.
        // In vacuum the damping factor is 1.0 (no effect); at sea level it matches
        // the configured angularDragMultiplier.
        var densityRatio = 1.0;
        if (atmosphere is not null)
        {
            var altitude = atmosphere.Value.Altitude(state.Position.Magnitude);
            var density = atmosphere.Value.SampleAltitude(altitude).Density;
            var seaLevelDensity = atmosphere.Value.SeaLevelDensity;
            densityRatio = seaLevelDensity > 0 ? density / seaLevelDensity : 0.0;
        }
        else
        {
            densityRatio = 0.0;
        }

        var dampingFactor = System.Math.Max(0.0, 1.0 - angularDragMultiplier * densityRatio * deltaTime);
        var damped = afterTorque with { AngularVelocity = afterTorque.AngularVelocity * dampingFactor };
        return (newState, damped, netAero);
    }

    /// <summary>
    /// The airflow past a vessel at world position <paramref name="r"/> and inertial velocity <paramref name="v"/>:
    /// velocity relative to the co-rotating air in the BODY frame, the Mach number and the air density. False (and
    /// zeros) when there is no air or no relative motion. The one place this is computed, shared by
    /// <see cref="StepWithAttitude"/>'s aero and the control-surface authority measurement (plan 112 M2).
    /// </summary>
    internal static bool TryAirflowBody(
        Vec3 r, Vec3 v, Quat orientation, AtmosphereSource atmosphere, double? rotationPeriodSeconds,
        out Vec3 velocityBody, out double mach, out double density, bool allowStill = false)
    {
        velocityBody = Vec3.Zero;
        mach = 0;
        var altitude = atmosphere.Altitude(r.Magnitude);
        density = atmosphere.SampleAltitude(altitude).Density;

        // Atmosphere co-rotation correction (plan 021a): subtract the inertial surface
        // velocity of the rotating body so that vAtm is the velocity relative to the
        // co-rotating air mass. Apply in WORLD frame first, then rotate into BODY frame.
        var vAtm = v - Frames.BodyFixedFrame.SurfaceVelocity(r, rotationPeriodSeconds);
        var speed = vAtm.Magnitude;
        // plan 458: a vessel with a spinning rotor has air to work in even at no airspeed (the blades move through it).
        if (density <= 0 || (speed == 0 && !allowStill))
            return false;

        mach = ComputeMach(atmosphere, altitude, speed);
        velocityBody = orientation.Inverse.Rotate(vAtm);
        return true;
    }

    /// <summary>
    /// Mach number from a <see cref="StockAtmosphere"/>'s decoded temperature curve
    /// (<c>c = √(γRT/M)</c>, per that type's own remarks on why <see cref="StockAtmosphere.Temperature"/>
    /// exists). A synthetic <see cref="ExponentialAtmosphere"/> carries no decoded temperature, so
    /// this returns 0 (incompressible/no-mach-curve-effect) for anything that isn't
    /// <see cref="AtmosphereSource.IsStock"/> — a documented simplification, not a claim that
    /// synthetic-atmosphere flight is literally at Mach 0.
    /// </summary>
    internal static double ComputeMach(AtmosphereSource atmosphere, double altitude, double speed)
    {
        if (speed <= 0)
            return 0;
        var stock = atmosphere.Stock;
        if (stock is null)
            return 0;

        var temperatureK = stock.Temperature(altitude);
        if (temperatureK <= 0)
            return 0;

        var speedOfSound = System.Math.Sqrt(
            stock.AdiabaticIndex * StockAtmosphere.UniversalGasConstant * temperatureK / stock.MeanMolarMass);
        return speedOfSound > 0 ? speed / speedOfSound : 0;
    }
}
