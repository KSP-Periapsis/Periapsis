using Periapsis.Sim.Bodies;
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
        string? name)
    {
        Mode = mode;
        Rails = rails;
        ActivePhysics = physicsState;
        Policy = policy;
        ConsecutiveCoastSteps = consecutiveCoastSteps;
        Name = name;
    }

    public FlightMode Mode { get; }
    public RailsVessel? Rails { get; }
    /// <summary>Non-null when <see cref="Mode"/> is <see cref="FlightMode.Physics"/>.</summary>
    public PhysicsState? ActivePhysics { get; }
    public HandoffPolicy Policy { get; }
    public int ConsecutiveCoastSteps { get; }
    public string? Name { get; }

    public double UniversalTime => Mode == FlightMode.Rails
        ? Rails!.UniversalTime
        : ActivePhysics!.Value.UniversalTime;

    public int DominantBodyId => Mode == FlightMode.Rails
        ? Rails!.DominantBodyId
        : ActivePhysics!.Value.DominantBodyId;

    public static FlightSession FromRails(
        RailsVessel vessel,
        HandoffPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(vessel);
        return new FlightSession(
            FlightMode.Rails,
            vessel,
            physicsState: null,
            policy ?? HandoffPolicy.Default,
            consecutiveCoastSteps: 0,
            vessel.Name);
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
            Name);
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
        var rails = phys.ToRails(body.Mu, Name);
        return new FlightSession(
            FlightMode.Rails,
            rails,
            physicsState: null,
            Policy,
            consecutiveCoastSteps: 0,
            Name);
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
        return new FlightSession(FlightMode.Rails, rails, null, Policy, 0, Name);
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
        var body = FindBody(bodies, phys.DominantBodyId);
        return AltitudeOk(body, phys.Position);
    }

    /// <summary>
    /// Advance by <paramref name="deltaTime"/> seconds, dispatching on mode.
    /// Rails uses <see cref="RailsPropagator.Propagate"/>; physics uses fixed RK4 sub-steps ≤ maxStep.
    /// When <paramref name="extraAcceleration"/> is non-zero and mode is Rails, auto-enters physics first.
    /// SOI re-select runs each physics sub-step (fixed child bodies supported).
    /// </summary>
    public FlightSession Advance(
        double deltaTime,
        double maxStep,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        Vec3? extraAcceleration = null,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null,
        bool tryRailsHandoffWhenCoasting = true)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(bodyPositionsInertial);
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));

        var aExtra = extraAcceleration ?? Vec3.Zero;
        var session = this;

        if (aExtra.SqrMagnitude > 0 && session.Mode == FlightMode.Rails)
            session = session.EnterPhysics(bodies);

        if (session.Mode == FlightMode.Rails)
        {
            var rails = RailsPropagator.Propagate(
                session.Rails!,
                bodies,
                bodyPositionsInertial,
                session.UniversalTime + deltaTime,
                maxStep,
                bodyVelocitiesInertial);
            return new FlightSession(FlightMode.Rails, rails, null, session.Policy, 0, session.Name);
        }

        var remaining = deltaTime;
        var phys = session.ActivePhysics!.Value;
        var coastSteps = session.ConsecutiveCoastSteps;

        while (remaining > 0)
        {
            var dt = remaining < maxStep ? remaining : maxStep;
            var body = FindBody(bodies, phys.DominantBodyId);
            phys = PhysicsIntegrator.Step(phys, body.Mu, dt, aExtra);
            phys = RebindSoi(phys, bodies, bodyPositionsInertial, bodyVelocitiesInertial);

            if (session.Policy.IsCoasting(aExtra.Magnitude))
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
            session.Name);

        if (tryRailsHandoffWhenCoasting && session.Policy.IsCoasting(aExtra.Magnitude))
            session = session.TryHandoffToRails(bodies, aExtra);

        return session;
    }

    /// <summary>
    /// Physics advance with optional local-tank thruster. Returns updated inventory.
    /// When <paramref name="firing"/>, auto-enters physics from rails; thrust acceleration
    /// is fed into handoff coasting checks when the thruster is off or propellant empty.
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
        bool tryRailsHandoffWhenCoasting = true)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(thruster);
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(bodyPositionsInertial);
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));

        var session = this;
        if (firing && session.Mode == FlightMode.Rails)
            session = session.EnterPhysics(bodies, inventory.TotalMass);

        if (session.Mode == FlightMode.Rails)
        {
            // Not firing: plain rails advance
            var advanced = session.Advance(
                deltaTime, maxStep, bodies, bodyPositionsInertial,
                extraAcceleration: Vec3.Zero, bodyVelocitiesInertial, tryRailsHandoffWhenCoasting);
            return (advanced, inventory);
        }

        var remaining = deltaTime;
        var phys = session.ActivePhysics!.Value with { Mass = inventory.TotalMass };
        var inv = inventory;
        var coastSteps = session.ConsecutiveCoastSteps;
        var lastAThrust = Vec3.Zero;

        while (remaining > 0)
        {
            var dt = remaining < maxStep ? remaining : maxStep;
            var body = FindBody(bodies, phys.DominantBodyId);
            (phys, inv, lastAThrust) = PoweredPhysics.Step(
                phys, inv, body.Mu, dt, thruster, firing);
            phys = RebindSoi(phys, bodies, bodyPositionsInertial, bodyVelocitiesInertial);
            phys = phys with { Mass = inv.TotalMass };

            if (session.Policy.IsCoasting(lastAThrust.Magnitude))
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
            session.Name);

        if (tryRailsHandoffWhenCoasting && session.Policy.IsCoasting(lastAThrust.Magnitude))
            session = session.TryHandoffToRails(bodies, lastAThrust);

        return (session, inv);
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
