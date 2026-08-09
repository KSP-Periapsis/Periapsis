using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// On-rails time step: two-body propagate about current dominant, then SOI re-select
/// (docs/09 §2.3–§2.4). Physics integration is out of scope.
/// </summary>
public static class RailsPropagator
{
    /// <summary>
    /// Advance <paramref name="vessel"/> by <paramref name="deltaTime"/> seconds.
    /// Frame: shared inertial; body positions/velocities provided by caller
    /// (tests may hold the child at a fixed offset with zero velocity).
    /// </summary>
    public static RailsVessel Step(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double deltaTime,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        ArgumentNullException.ThrowIfNull(vessel);
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(bodyPositionsInertial);

        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Δt must be ≥ 0.");

        var byId = IndexBodies(bodies);
        if (!byId.TryGetValue(vessel.DominantBodyId, out var currentBody))
            throw new InvalidOperationException($"Unknown dominant body id {vessel.DominantBodyId}.");

        var ut1 = vessel.UniversalTime + deltaTime;

        var bodyPos = RequirePos(bodyPositionsInertial, currentBody.Id);
        var bodyVel = GetVel(bodyVelocitiesInertial, currentBody.Id);

        // 1–2. Propagate about current dominant; form inertial state.
        var rel = TwoBody.StateFromElements(currentBody.Mu, vessel.Elements, ut1);
        var inertial = new StateVector(rel.Position + bodyPos, rel.Velocity + bodyVel);

        // 3. SOI select
        var newDominantId = SphereOfInfluence.SelectDominant(bodies, inertial.Position, bodyPositionsInertial);
        if (!byId.TryGetValue(newDominantId, out var newBody))
            throw new InvalidOperationException($"SelectDominant returned unknown id {newDominantId}.");

        // 4–5. Re-elementise about (possibly new) body; epoch = ut1 so M is "now".
        var newCentre = RequirePos(bodyPositionsInertial, newBody.Id);
        var newVel = GetVel(bodyVelocitiesInertial, newBody.Id);
        var (relative, elements) = SphereOfInfluence.TransitionToBody(
            newBody,
            inertial,
            newCentre,
            newVel,
            epoch: ut1);

        // Guarantees relative matches inertial shift (continuity of inertial r,v).
        _ = relative;

        return new RailsVessel(newDominantId, elements, ut1, vessel.Name);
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
