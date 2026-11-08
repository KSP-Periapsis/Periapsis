// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// On-rails time advance and impulsive Δv (docs/09 §2.3–§2.4, §2.10).
/// Physics integration is out of scope. Frame: shared inertial (parent-inertial in tests).
/// </summary>
public static class RailsPropagator
{
    /// <summary>Default max step (seconds) for rails propagation and manoeuvre preview/execute.</summary>
    public const double DefaultMaxStep = 60.0;

    /// <summary>
    /// Advance <paramref name="vessel"/> by <paramref name="deltaTime"/> seconds.
    /// Body positions/velocities provided by caller (fixed maps are enough for tests).
    /// </summary>
    public static RailsVessel Step(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double deltaTime,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);

        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Δt must be ≥ 0.");

        var byId = IndexBodies(bodies);
        if (!byId.TryGetValue(vessel.DominantBodyId, out var currentBody))
            throw new InvalidOperationException($"Unknown dominant body id {vessel.DominantBodyId}.");

        var ut1 = vessel.UniversalTime + deltaTime;

        var bodyPos = RequirePos(bodyPositionsInertial, currentBody.Id);
        var bodyVel = GetVel(bodyVelocitiesInertial, currentBody.Id);

        var rel = TwoBody.StateFromElements(currentBody.Mu, vessel.Elements, ut1);
        var inertial = new StateVector(rel.Position + bodyPos, rel.Velocity + bodyVel);

        var newDominantId = SphereOfInfluence.SelectDominant(bodies, inertial.Position, bodyPositionsInertial);
        if (newDominantId == vessel.DominantBodyId)
            return new RailsVessel(vessel.DominantBodyId, vessel.Elements, ut1, vessel.Name);

        return RebindAtInertial(
            vessel.Name,
            ut1,
            inertial,
            bodies,
            byId,
            bodyPositionsInertial,
            bodyVelocitiesInertial);
    }

    /// <summary>
    /// Multi-step rails propagation from current UT to <paramref name="timeEnd"/>.
    /// Sub-steps are at most <paramref name="maxStep"/> seconds (last step may be shorter).
    /// Each sub-step uses the same semantics as <see cref="Step"/>.
    /// </summary>
    /// <remarks>
    /// Policy: <c>timeEnd == vessel.UniversalTime</c> is a no-op (returns same logical state).
    /// <c>timeEnd &lt; UT</c> or <c>maxStep ≤ 0</c> throw.
    /// Body positions are a fixed map for the whole interval (no ephemeris callback required).
    /// </remarks>
    public static RailsVessel Propagate(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double timeEnd,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);

        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep), "maxStep must be positive.");
        if (timeEnd < vessel.UniversalTime)
            throw new ArgumentOutOfRangeException(nameof(timeEnd), "timeEnd must be ≥ vessel UniversalTime.");

        if (timeEnd == vessel.UniversalTime)
            return vessel;

        var current = vessel;
        while (current.UniversalTime < timeEnd)
        {
            var remaining = timeEnd - current.UniversalTime;
            var dt = remaining < maxStep ? remaining : maxStep;
            current = Step(current, bodies, bodyPositionsInertial, dt, bodyVelocitiesInertial);
        }

        return current;
    }

    /// <summary>
    /// Impulsive burn in the **shared inertial frame** (docs/09 §2.10):
    /// <c>v⁺ = v⁻ + Δv</c>, <c>r⁺ = r⁻</c>, then re-elementise about the current dominant μ
    /// and re-run SOI select. Universal time is **unchanged**.
    /// </summary>
    public static RailsVessel ApplyImpulsiveDeltaV(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        Vec3 deltaVInertial,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);

        var byId = IndexBodies(bodies);
        if (!byId.TryGetValue(vessel.DominantBodyId, out var currentBody))
            throw new InvalidOperationException($"Unknown dominant body id {vessel.DominantBodyId}.");

        var bodyPos = RequirePos(bodyPositionsInertial, currentBody.Id);
        var bodyVel = GetVel(bodyVelocitiesInertial, currentBody.Id);
        var before = vessel.InertialState(currentBody.Mu, bodyPos, bodyVel);

        var after = new StateVector(before.Position, before.Velocity + deltaVInertial);

        return RebindAtInertial(
            vessel.Name,
            vessel.UniversalTime,
            after,
            bodies,
            byId,
            bodyPositionsInertial,
            bodyVelocitiesInertial);
    }

    /// <summary>
    /// Impulsive burn in the orbital local frame at the current vessel state.
    /// Builds <see cref="OrbitalBasis"/> from relative (r,v), maps components to inertial,
    /// then delegates to <see cref="ApplyImpulsiveDeltaV"/>. UT unchanged; r continuous.
    /// </summary>
    public static RailsVessel ApplyImpulsiveDeltaVLocal(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double deltaVPrograde,
        double deltaVNormal,
        double deltaVRadial,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);

        var byId = IndexBodies(bodies);
        if (!byId.TryGetValue(vessel.DominantBodyId, out var currentBody))
            throw new InvalidOperationException($"Unknown dominant body id {vessel.DominantBodyId}.");

        var relative = vessel.RelativeState(currentBody.Mu);
        var basis = OrbitalBasis.FromState(relative);
        var dvInertial = basis.ToInertial(deltaVPrograde, deltaVNormal, deltaVRadial);
        return ApplyImpulsiveDeltaV(vessel, bodies, bodyPositionsInertial, dvInertial, bodyVelocitiesInertial);
    }

    /// <summary>
    /// Same physics as <see cref="ExecuteManoeuvre"/>: propagate to node UT, apply local burn.
    /// Does not mutate <paramref name="vessel"/> (returns a new <see cref="RailsVessel"/>).
    /// </summary>
    public static RailsVessel PreviewManoeuvre(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        ManoeuvreNode node,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null) =>
        ApplyManoeuvreCore(vessel, bodies, bodyPositionsInertial, node, maxStep, bodyVelocitiesInertial);

    /// <summary>
    /// Rails-propagate to the manoeuvre epoch, then apply the node's local-frame impulsive burn.
    /// Shares one code path with <see cref="PreviewManoeuvre"/> (input vessel is never mutated).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// When <c>node.UniversalTime &lt; vessel.UniversalTime</c> or <paramref name="maxStep"/> ≤ 0.
    /// </exception>
    public static RailsVessel ExecuteManoeuvre(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        ManoeuvreNode node,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null) =>
        ApplyManoeuvreCore(vessel, bodies, bodyPositionsInertial, node, maxStep, bodyVelocitiesInertial);

    private static RailsVessel ApplyManoeuvreCore(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        ManoeuvreNode node,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(bodyPositionsInertial);

        if (node.UniversalTime < vessel.UniversalTime)
            throw new ArgumentOutOfRangeException(
                nameof(node),
                "Manoeuvre UT is in the past relative to vessel UniversalTime.");

        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep), "maxStep must be positive.");

        // Plan 1562: the walk goes from one sphere change to the next, with the bodies where their ephemerides put them then (the 60 s step took 300 ms for a quarter of a star orbit, and
        // took a node on an encounter patch or after an escape to the present's frozen places, where the encounter is not).
        var atBurn = PatchedPropagation.Propagate(
            vessel,
            bodies,
            bodyPositionsInertial,
            bodyVelocitiesInertial,
            node.UniversalTime);

        var positions = new Dictionary<int, Vec3>(bodies.Count);
        var velocities = new Dictionary<int, Vec3>(bodies.Count);
        Periapsis.Sim.Orbit.ForwardOrbitPath.PositionsAt(bodies, node.UniversalTime, bodyPositionsInertial, bodyVelocitiesInertial, positions, velocities);
        return ApplyImpulsiveDeltaVLocal(
            atBurn,
            bodies,
            positions,
            node.DeltaVPrograde,
            node.DeltaVNormal,
            node.DeltaVRadial,
            velocities);
    }

    private static RailsVessel RebindAtInertial(
        string? name,
        double universalTime,
        StateVector inertial,
        IReadOnlyList<BodyRecord> bodies,
        Dictionary<int, BodyRecord> byId,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial)
    {
        var newDominantId = SphereOfInfluence.SelectDominant(bodies, inertial.Position, bodyPositionsInertial);
        if (!byId.TryGetValue(newDominantId, out var newBody))
            throw new InvalidOperationException($"SelectDominant returned unknown id {newDominantId}.");

        var newCentre = RequirePos(bodyPositionsInertial, newBody.Id);
        var newVel = GetVel(bodyVelocitiesInertial, newBody.Id);
        var (_, elements) = SphereOfInfluence.TransitionToBody(
            newBody,
            inertial,
            newCentre,
            newVel,
            epoch: universalTime);

        return new RailsVessel(newDominantId, elements, universalTime, name);
    }

    private static Dictionary<int, BodyRecord> IndexBodies(IReadOnlyList<BodyRecord> bodies)
    {
        var byId = new Dictionary<int, BodyRecord>(bodies.Count);
        foreach (var b in bodies)
            byId[b.Id] = b;
        return byId;
    }

    private static Vec3 RequirePos(IReadOnlyDictionary<int, Vec3> positions, int id)
    {
        if (!positions.TryGetValue(id, out var p))
            throw new ArgumentException($"Missing inertial position for body id {id}.", nameof(positions));
        return p;
    }

    private static Vec3 GetVel(IReadOnlyDictionary<int, Vec3>? velocities, int id)
    {
        if (velocities is not null && velocities.TryGetValue(id, out var v))
            return v;
        return Vec3.Zero;
    }
}
