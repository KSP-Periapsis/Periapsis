using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Dual-mode vessel façade: on-rails Kepler or point-mass RK4 physics with documented handoff
/// (docs/09 §2.4). Immutable updates — methods return a new session.
/// </summary>
public sealed class FlightSession
{
    private FlightSession(
        FlightMode mode,
        RailsVessel? rails,
        PhysicsState? physicsState,
        HandoffPolicy policy,
        int consecutiveCoastSteps,
        string? name,
        AttitudeState? attitude = null,
        double lastGimbalPitchRadians = 0.0,
        double lastGimbalYawRadians = 0.0)
    {
        Mode = mode;
        Rails = rails;
        ActivePhysics = physicsState;
        Policy = policy;
        ConsecutiveCoastSteps = consecutiveCoastSteps;
        Name = name;
        Attitude = attitude;
        LastGimbalPitchRadians = lastGimbalPitchRadians;
        LastGimbalYawRadians = lastGimbalYawRadians;
    }

    public FlightMode Mode { get; }
    public RailsVessel? Rails { get; }
    /// <summary>Non-null when <see cref="Mode"/> is <see cref="FlightMode.Physics"/>.</summary>
    public PhysicsState? ActivePhysics { get; }
    public HandoffPolicy Policy { get; }
    public int ConsecutiveCoastSteps { get; }
    public string? Name { get; }

    /// <summary>
    /// Rotational state (docs/plans/020-vessel-attitude-dynamics-task.md Block 4), threaded through
    /// the session's step API the same way <see cref="ActivePhysics"/> already is: null for a
    /// session that never opted into attitude dynamics (every pre-020 caller), carried forward
    /// unchanged across mode transitions (rails↔physics) that don't themselves evolve it, and only
    /// advanced by the <c>AdvancePowered</c> overload that also takes a full attitude context
    /// (parts, drag cubes, physics config, moment of inertia).
    /// </summary>
    public AttitudeState? Attitude { get; }

    /// <summary>
    /// Last-applied gimbal deflection pitch, in radians, from the most recent <c>AdvancePowered</c>
    /// substep (Block 5 of docs/plans/024-engine-gimbal-thrust-vectoring-task.md).
    /// Zero when attitude dynamics are not active or gimbal mounts are not supplied.
    /// </summary>
    public double LastGimbalPitchRadians { get; }

    /// <summary>
    /// Last-applied gimbal deflection yaw, in radians, from the most recent <c>AdvancePowered</c>
    /// substep. Zero when attitude dynamics are not active or gimbal mounts are not supplied.
    /// </summary>
    public double LastGimbalYawRadians { get; }

    /// <summary>
    /// This session with <paramref name="attitude"/> substituted and everything else carried over.
    /// Used to seed rotational state onto a session created before an attitude was known, and to
    /// re-attach it across the surface-pinning rebuilds that would otherwise drop it.
    /// </summary>
    public FlightSession WithAttitude(AttitudeState? attitude) =>
        new(Mode, Rails, ActivePhysics, Policy, ConsecutiveCoastSteps, Name, attitude,
            LastGimbalPitchRadians, LastGimbalYawRadians);

    public double UniversalTime => Mode == FlightMode.Rails
        ? Rails!.UniversalTime
        : ActivePhysics!.Value.UniversalTime;

    public int DominantBodyId => Mode == FlightMode.Rails
        ? Rails!.DominantBodyId
        : ActivePhysics!.Value.DominantBodyId;

    public static FlightSession FromRails(
        RailsVessel vessel,
        HandoffPolicy? policy = null,
        AttitudeState? attitude = null)
    {
        Guard.ThrowIfNull(vessel);
        return new FlightSession(
            FlightMode.Rails,
            vessel,
            physicsState: null,
            policy ?? HandoffPolicy.Default,
            consecutiveCoastSteps: 0,
            vessel.Name,
            attitude,
            lastGimbalPitchRadians: 0.0,
            lastGimbalYawRadians: 0.0);
    }

    /// <summary>
    /// Start already in physics with a continuous (r,v) state (e.g. free-play pad: v ≈ 0).
    /// </summary>
    public static FlightSession FromPhysics(
        PhysicsState physics,
        HandoffPolicy? policy = null,
        string? name = null,
        AttitudeState? attitude = null)
    {
        if (physics.Mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(physics), "Mass must be positive.");
        return new FlightSession(
            FlightMode.Physics,
            rails: null,
            physics,
            policy ?? HandoffPolicy.Default,
            consecutiveCoastSteps: 0,
            name,
            attitude,
            lastGimbalPitchRadians: 0.0,
            lastGimbalYawRadians: 0.0);
    }

    /// <summary>
    /// Rails → Physics: sample continuous (r,v) at current UT. Call before continuous thrust.
    /// </summary>
    public FlightSession EnterPhysics(
        IReadOnlyList<BodyRecord> bodies,
        double mass = 1.0)
    {
        if (Mode == FlightMode.Physics)
            return this;

        var body = FindBody(bodies, Rails!.DominantBodyId);
        var phys = PhysicsState.FromRails(Rails, body.Mu, mass);
        return new FlightSession(
            FlightMode.Physics,
            rails: null,
            phys,
            Policy,
            consecutiveCoastSteps: 0,
            Name,
            Attitude,
            LastGimbalPitchRadians,
            LastGimbalYawRadians);
    }

    /// <summary>
    /// Physics → Rails when policy allows (coasting long enough and above min altitude).
    /// Returns same session if handoff denied.
    /// </summary>
    public FlightSession TryHandoffToRails(
        IReadOnlyList<BodyRecord> bodies,
        Vec3 extraAcceleration)
    {
        if (Mode != FlightMode.Physics)
            return this;

        if (!CanHandoffToRails(bodies, extraAcceleration))
            return this;

        var phys = ActivePhysics!.Value;
        var body = FindBody(bodies, phys.DominantBodyId);
        RailsVessel rails;
        try
        {
            rails = phys.ToRails(body.Mu, Name);
        }
        catch (ArgumentException)
        {
            // Radial / near-parabolic pad loft — stay in physics.
            return this;
        }

        return new FlightSession(
            FlightMode.Rails,
            rails,
            physicsState: null,
            Policy,
            consecutiveCoastSteps: 0,
            Name,
            Attitude,
            LastGimbalPitchRadians,
            LastGimbalYawRadians);
    }

    /// <summary>Force rails mode by re-elementising (ignores coast counters; still checks altitude if R set).</summary>
    public FlightSession ForceToRails(IReadOnlyList<BodyRecord> bodies)
    {
        if (Mode == FlightMode.Rails)
            return this;

        var phys = ActivePhysics!.Value;
        var body = FindBody(bodies, phys.DominantBodyId);
        if (!AltitudeOk(body, phys.Position))
            throw new InvalidOperationException("Cannot hand off to rails below MinAltitudeForRails.");

        var rails = phys.ToRails(body.Mu, Name);
        return new FlightSession(FlightMode.Rails, rails, null, Policy, 0, Name, Attitude,
            LastGimbalPitchRadians, LastGimbalYawRadians);
    }

    public bool CanHandoffToRails(IReadOnlyList<BodyRecord> bodies, Vec3 extraAcceleration)
    {
        if (Mode != FlightMode.Physics || ActivePhysics is null)
            return false;

        if (!Policy.IsCoasting(extraAcceleration.Magnitude))
            return false;

        if (ConsecutiveCoastSteps < Policy.CoastStepsRequired)
            return false;

        var phys = ActivePhysics.Value;
        // v = 0 or purely radial: ElementsFromState rejects h = 0.
        if (phys.Velocity.SqrMagnitude == 0 ||
            Vec3.Cross(phys.Position, phys.Velocity).SqrMagnitude == 0)
            return false;

        var body = FindBody(bodies, phys.DominantBodyId);
        return AltitudeOk(body, phys.Position);
    }

    /// <summary>
    /// Advance by <paramref name="deltaTime"/> seconds, dispatching on mode.
    /// Rails uses <see cref="RailsPropagator.Propagate"/>; physics uses fixed RK4 sub-steps ≤ maxStep.
    /// When <paramref name="extraAcceleration"/> is non-zero and mode is Rails, auto-enters physics first.
    /// When atmosphere + aero profile yield positive density at the current state, auto-enters physics.
    /// Per sub-step: <c>a_extra,total = a_user + a_drag</c> (drag re-evaluated each RK4 stage).
    /// SOI re-select runs each physics sub-step (fixed child bodies supported).
    /// </summary>
    public FlightSession Advance(
        double deltaTime,
        double maxStep,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        Vec3? extraAcceleration = null,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null,
        bool tryRailsHandoffWhenCoasting = true,
        AtmosphereSource? atmosphere = null,
        AeroProfile? aeroProfile = null)
    {
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));
        PoweredPhysics.ValidateAeroPair(atmosphere, aeroProfile);

        var aUser = extraAcceleration ?? Vec3.Zero;
        var session = this;

        if (session.Mode == FlightMode.Rails)
        {
            var needPhysics = aUser.SqrMagnitude > 0;
            if (!needPhysics && atmosphere is not null && aeroProfile is not null)
            {
                var body = FindBody(bodies, session.Rails!.DominantBodyId);
                var rel = session.Rails.RelativeState(body.Mu);
                var rho = atmosphere.Value.SampleRadialDistance(rel.Position.Magnitude).Density;
                needPhysics = rho > 0;
            }

            if (needPhysics)
                session = session.EnterPhysics(bodies);
        }

        if (session.Mode == FlightMode.Rails)
        {
            var rails = RailsPropagator.Propagate(
                session.Rails!,
                bodies,
                bodyPositionsInertial,
                session.UniversalTime + deltaTime,
                maxStep,
                bodyVelocitiesInertial);
            return new FlightSession(
                FlightMode.Rails, rails, null, session.Policy, 0, session.Name, session.Attitude,
                session.LastGimbalPitchRadians, session.LastGimbalYawRadians);
        }

        var remaining = deltaTime;
        var phys = session.ActivePhysics!.Value;
        var coastSteps = session.ConsecutiveCoastSteps;
        var lastAExtra = aUser;

        while (remaining > 0)
        {
            var dt = remaining < maxStep ? remaining : maxStep;
            var body = FindBody(bodies, phys.DominantBodyId);
            var mass = phys.Mass > 0 ? phys.Mass : 1.0;
            lastAExtra = PoweredPhysics.SampleExtra(
                phys.Position, phys.Velocity, mass, aUser, atmosphere, aeroProfile, body.RotationPeriod);
            phys = PhysicsIntegrator.StepWithAero(
                phys, body.Mu, dt, mass, aUser, atmosphere, aeroProfile, body.RotationPeriod);
            phys = RebindSoi(phys, bodies, bodyPositionsInertial, bodyVelocitiesInertial);

            if (session.Policy.IsCoasting(lastAExtra.Magnitude))
                coastSteps++;
            else
                coastSteps = 0;

            remaining -= dt;
        }

        session = new FlightSession(
            FlightMode.Physics,
            rails: null,
            phys,
            session.Policy,
            coastSteps,
            session.Name,
            session.Attitude);

        if (tryRailsHandoffWhenCoasting && session.Policy.IsCoasting(lastAExtra.Magnitude))
            session = session.TryHandoffToRails(bodies, lastAExtra);

        return session;
    }

    /// <summary>
    /// Physics advance with optional local-tank thruster and optional synthetic drag.
    /// Returns updated inventory. When firing or density &gt; 0 under aero, auto-enters physics.
    /// Handoff coasting uses total extra acceleration <c>a_thrust + a_drag</c>.
    /// </summary>
    public (FlightSession Session, ResourceInventory Inventory) AdvancePowered(
        double deltaTime,
        double maxStep,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        ResourceInventory inventory,
        SimpleThruster thruster,
        bool firing,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null,
        bool tryRailsHandoffWhenCoasting = true,
        AtmosphereSource? atmosphere = null,
        AeroProfile? aeroProfile = null,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel)
        => AdvancePowered(
            deltaTime,
            maxStep,
            bodies,
            bodyPositionsInertial,
            inventory,
            thruster,
            firing ? 1.0 : 0.0,
            bodyVelocitiesInertial,
            tryRailsHandoffWhenCoasting,
            atmosphere,
            aeroProfile,
            flowMode);

    /// <summary>
    /// Physics advance with a throttle fraction in [0, 1]. <c>throttle == 0</c> is identical to
    /// <c>firing: false</c>. Optional <paramref name="thrustDirectionOverride"/> replaces the
    /// thruster's configured aim (prograde / radial-out / fixed-inertial) when set.
    /// </summary>
    /// <remarks>
    /// <b>Attitude dynamics (docs/plans/020-vessel-attitude-dynamics-task.md Block 4) are opt-in and
    /// additive.</b> When <paramref name="attitude"/>, <paramref name="bodyFrameParts"/>,
    /// <paramref name="dragCubesByPartName"/>, <paramref name="vesselPhysics"/> and
    /// <paramref name="momentOfInertia"/> are <b>all</b> supplied, each physics sub-step calls
    /// <see cref="PoweredPhysics.StepWithAttitude"/> instead of <see cref="PoweredPhysics.Step"/>:
    /// <see cref="Attitude"/> is advanced by real per-part aerodynamic torque plus a control-torque
    /// contribution from <paramref name="controls"/> (omit <paramref name="controls"/> for zero
    /// commanded rate, i.e. torque from aerodynamics/damping alone), and <paramref name="aeroProfile"/> must be
    /// null (the flat drag path and this per-part one are mutually exclusive — see
    /// <see cref="PoweredPhysics"/>'s own remarks). Omitting any one of the five attitude-context
    /// parameters falls back to the pre-020 <see cref="PoweredPhysics.Step"/> path unchanged, and
    /// <see cref="Attitude"/> is carried forward from this session without modification — every
    /// pre-020 caller (none of which passes these) is unaffected.
    ///
    /// <para><b>Control authority (021d/021e).</b> Supply <paramref name="reactionWheelTorque"/>
    /// and/or <paramref name="rcsThrusters"/> to use
    /// <see cref="FlightControls.ControlTorque(FlightControls, AttitudeState, double, Data.Parts.ReactionWheelData.TorquePerAxis, IReadOnlyList{FlightControls.RcsThruster}?, bool, double)"/>
    /// — real, capacity-bounded torque recomputed on every sub-step against that sub-step's own
    /// angular velocity, with RCS propellant drained from <paramref name="inventory"/> as it fires.
    /// Without them the legacy scalar <paramref name="controlGain"/> path is used instead. Note that
    /// passing <c>controlGain: momentOfInertia</c> on that legacy path cancels the vessel's inertia
    /// exactly and yields mass-independent rotation — see
    /// <see cref="FlightControls.ControlTorque(FlightControls, AttitudeState, double, Data.Parts.ReactionWheelData.TorquePerAxis, IReadOnlyList{FlightControls.RcsThruster}?, bool, double)"/>'s
    /// remarks.</para>
    /// </remarks>
    public (FlightSession Session, ResourceInventory Inventory) AdvancePowered(
        double deltaTime,
        double maxStep,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        ResourceInventory inventory,
        SimpleThruster thruster,
        double throttle,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null,
        bool tryRailsHandoffWhenCoasting = true,
        AtmosphereSource? atmosphere = null,
        AeroProfile? aeroProfile = null,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
        Vec3? thrustDirectionOverride = null,
        AttitudeState? attitude = null,
        IReadOnlyList<CraftAssemblyPart>? bodyFrameParts = null,
        IReadOnlyDictionary<string, PartDragCubes>? dragCubesByPartName = null,
        PhysicsConfig? vesselPhysics = null,
        double? momentOfInertia = null,
        FlightControls? controls = null,
        double controlGain = 1.0,
        IReadOnlyDictionary<string, Data.Parts.LiftingSurfaceEntry>? liftingSurfacesByPartName = null,
        Data.Parts.ReactionWheelData.TorquePerAxis? reactionWheelTorque = null,
        IReadOnlyList<FlightControls.RcsThruster>? rcsThrusters = null,
        bool rcsEnabled = false,
        double controlResponseTimeSeconds = FlightControls.DefaultResponseTimeSeconds,
        bool stabilityAssist = false,
        IReadOnlyList<FlightControls.GimbalMount>? gimbalMounts = null)
    {
        Guard.ThrowIfNull(inventory);
        Guard.ThrowIfNull(thruster);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));
        if (throttle < 0 || throttle > 1)
            throw new ArgumentOutOfRangeException(nameof(throttle), "Throttle must be in [0, 1].");

        // Build fallback drag cubes when none provided — enables attitude dynamics even without
        // per-part drag cube data (drag cubes live in PartDatabase.cfg inside sharedassets9.assets).
        var effectiveDragCubes = dragCubesByPartName;
        if (effectiveDragCubes is null && bodyFrameParts is not null && bodyFrameParts.Count > 0)
        {
            var fallback = new Dictionary<string, PartDragCubes>();
            foreach (var part in bodyFrameParts)
            {
                // Create a default drag cube with unit extent (1m cube) and neutral drag coefficients.
                var defaultCube = new PartDragCubes("fallback", new[] {
                    new Data.Parts.DragCube("Default", new[] {
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // +X
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // -X
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // +Y
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // -Y
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // +Z
                        new Data.Parts.DragCubeFace(0.5, 0.5, 0.5),  // -Z
                    }, new Data.Geometry.Vec3d(0, 0, 0), new Data.Geometry.Vec3d(1, 1, 1))
                });
                fallback[part.PartName] = defaultCube;
            }
            effectiveDragCubes = fallback;
        }

        var attitudeDynamicsActive = attitude is not null && bodyFrameParts is not null
            && effectiveDragCubes is not null && vesselPhysics is not null && momentOfInertia is not null;
        if (!attitudeDynamicsActive)
            PoweredPhysics.ValidateAeroPair(atmosphere, aeroProfile);
        else if (aeroProfile is not null)
            throw new ArgumentException(
                "aeroProfile must be null when attitude-dynamics parameters are supplied — the flat " +
                "AeroProfile path and the per-part VesselAeroSampler path are mutually exclusive " +
                "(see PoweredPhysics's remarks on double-counting).",
                nameof(aeroProfile));

        var firing = throttle > 0;
        var session = this;
        if (session.Mode == FlightMode.Rails)
        {
            var needPhysics = firing;
            if (!needPhysics && atmosphere is not null && aeroProfile is not null)
            {
                var body = FindBody(bodies, session.Rails!.DominantBodyId);
                var rel = session.Rails.RelativeState(body.Mu);
                var rho = atmosphere.Value.SampleRadialDistance(rel.Position.Magnitude).Density;
                needPhysics = rho > 0;
            }

            if (needPhysics)
                session = session.EnterPhysics(bodies, inventory.TotalMass);
        }

        if (session.Mode == FlightMode.Rails)
        {
            var advanced = session.Advance(
                deltaTime, maxStep, bodies, bodyPositionsInertial,
                extraAcceleration: Vec3.Zero, bodyVelocitiesInertial, tryRailsHandoffWhenCoasting,
                atmosphere, aeroProfile);
            return (advanced, inventory);
        }

        var remaining = deltaTime;
        var phys = session.ActivePhysics!.Value with { Mass = inventory.TotalMass };
        var inv = inventory;
        var coastSteps = session.ConsecutiveCoastSteps;
        var lastAExtra = Vec3.Zero;
        var currentAttitude = attitude ?? session.Attitude ?? default;
        var lastGimbalPitch = 0.0;
        var lastGimbalYaw = 0.0;

        while (remaining > 0)
        {
            var dt = remaining < maxStep ? remaining : maxStep;
            var body = FindBody(bodies, phys.DominantBodyId);
            if (attitudeDynamicsActive)
            {
                var controlTorque = Vec3.Zero;
                var gimbalPitch = 0.0;
                var gimbalYaw = 0.0;
                if (controls is { } c)
                {
                    var useRealCapacity = reactionWheelTorque is not null || rcsThrusters is { Count: > 0 } || gimbalMounts is { Count: > 0 };
                    if (useRealCapacity)
                    {
                        // Recomputed per sub-step: the rate error shrinks as the vessel spins up, so
                        // a torque computed once for the whole frame would overshoot the commanded rate.
                        var result = FlightControls.ControlTorque(
                            c,
                            currentAttitude,
                            momentOfInertia!.Value,
                            reactionWheelTorque ?? default,
                            rcsThrusters,
                            rcsEnabled,
                            controlResponseTimeSeconds,
                            stabilityAssist,
                            gimbalMounts,
                            throttle);

                        controlTorque = result.Torque;
                        gimbalPitch = result.GimbalPitchRadians;
                        gimbalYaw = result.GimbalYawRadians;
                        lastGimbalPitch = gimbalPitch;
                        lastGimbalYaw = gimbalYaw;

                        // RCS burns monopropellant for the torque it just produced. If the tank is
                        // dry the drain returns nothing and, with no wheels, so does the torque —
                        // the vessel simply stops responding, which is the intended behaviour.
                        if (result.RcsPropellantMassFlowKgPerSec > 0 && result.RcsResourceName is { } resource)
                        {
                            var (drained, torqueScale) = DrainRcsPropellant(
                                inv, resource, result.RcsPropellantMassFlowKgPerSec * dt, flowMode);
                            inv = drained;
                            if (torqueScale < 1.0)
                                controlTorque *= torqueScale;
                        }
                    }
                    else
                    {
                        controlTorque = FlightControls.ControlTorque(c, currentAttitude, controlGain);
                    }
                }

                (phys, inv, lastAExtra, currentAttitude) = PoweredPhysics.StepWithAttitude(
                    phys, inv, body.Mu, dt, currentAttitude, bodyFrameParts!, effectiveDragCubes!,
                    vesselPhysics!, momentOfInertia!.Value, controlTorque, thruster, firing, atmosphere,
                    flowMode, throttle, thrustDirectionOverride, body.RotationPeriod, liftingSurfacesByPartName,
                    gimbalPitch, gimbalYaw);
            }
            else
            {
                (phys, inv, lastAExtra) = PoweredPhysics.Step(
                    phys, inv, body.Mu, dt, thruster, firing, atmosphere, aeroProfile, flowMode,
                    throttle, thrustDirectionOverride, null, body.RotationPeriod);
            }

            phys = RebindSoi(phys, bodies, bodyPositionsInertial, bodyVelocitiesInertial);
            phys = phys with { Mass = inv.TotalMass };

            if (session.Policy.IsCoasting(lastAExtra.Magnitude))
                coastSteps++;
            else
                coastSteps = 0;

            remaining -= dt;
        }

        session = new FlightSession(
            FlightMode.Physics,
            rails: null,
            phys,
            session.Policy,
            coastSteps,
            session.Name,
            attitudeDynamicsActive ? currentAttitude : session.Attitude,
            lastGimbalPitch,
            lastGimbalYaw);

        if (tryRailsHandoffWhenCoasting && session.Policy.IsCoasting(lastAExtra.Magnitude))
            session = session.TryHandoffToRails(bodies, lastAExtra);

        return (session, inv);
    }

    /// <summary>
    /// Drain <paramref name="requestedMassKg"/> of RCS propellant, returning the updated inventory and
    /// the fraction of the request that was actually met — the factor the caller scales its RCS torque
    /// by, so a nearly-empty tank produces proportionally reduced authority and an empty one produces
    /// none. Mirrors <see cref="PoweredPhysics"/>'s existing mass-flow → resource-units conversion
    /// (mass ÷ tank density) rather than inventing a second one.
    /// </summary>
    /// <remarks>
    /// A vessel with no tank for <paramref name="resourceName"/> at all is not an error here (unlike
    /// the main-engine path, which throws): a craft can legitimately carry RCS thrusters and no
    /// monopropellant. It gets zero authority from RCS, silently, per 021d's plan.
    /// </remarks>
    private static (ResourceInventory Inventory, double SatisfiedFraction) DrainRcsPropellant(
        ResourceInventory inventory,
        string resourceName,
        double requestedMassKg,
        ResourceFlowMode flowMode)
    {
        if (requestedMassKg <= 0)
            return (inventory, 1.0);

        var tankIdx = inventory.IndexOf(resourceName);
        if (tankIdx < 0)
            return (inventory, 0.0);

        var density = inventory.Tanks[tankIdx].Definition.Density;
        if (density <= 0)
            return (inventory, 0.0);

        var requestedUnits = requestedMassKg / density;
        var (after, drainedUnits) = inventory.Drain(resourceName, requestedUnits, flowMode);
        if (drainedUnits <= 0)
            return (inventory, 0.0);

        return (after, System.Math.Min(1.0, drainedUnits / requestedUnits));
    }

    private static PhysicsState RebindSoi(
        PhysicsState phys,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial)
    {
        if (!bodyPositionsInertial.TryGetValue(phys.DominantBodyId, out var oldCentre))
            oldCentre = Vec3.Zero;
        var oldVel = GetVel(bodyVelocitiesInertial, phys.DominantBodyId);

        var inertialPos = phys.Position + oldCentre;
        var inertialVel = phys.Velocity + oldVel;

        var newId = SphereOfInfluence.SelectDominant(bodies, inertialPos, bodyPositionsInertial);
        if (newId == phys.DominantBodyId)
            return phys;

        if (!bodyPositionsInertial.TryGetValue(newId, out var newCentre))
            throw new ArgumentException($"Missing position for body {newId}.");
        var newVel = GetVel(bodyVelocitiesInertial, newId);

        return phys with
        {
            DominantBodyId = newId,
            Position = inertialPos - newCentre,
            Velocity = inertialVel - newVel,
        };
    }

    private bool AltitudeOk(BodyRecord body, Vec3 positionRelative)
    {
        if (body.EquatorialRadius is not double R)
            return true;
        var altitude = positionRelative.Magnitude - R;
        return altitude > Policy.MinAltitudeForRails;
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var b in bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }

    private static Vec3 GetVel(IReadOnlyDictionary<int, Vec3>? velocities, int id)
    {
        if (velocities is not null && velocities.TryGetValue(id, out var v))
            return v;
        return Vec3.Zero;
    }
}
