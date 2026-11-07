// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Computes inertial positions and velocities for celestial bodies from their orbital elements.
/// Walks the parent chain: each body's state is relative to its parent, composed up to the root.
/// Uses the same Kepler solver as vessel on-rails propagation (docs/09 §1.2).
/// </summary>
public static class BodyPropagator
{
    /// <summary>
    /// Compute inertial positions for all bodies at the given universal time.
    /// Root bodies (no parent, or no ephemeris) sit at the origin.
    /// Bodies with ephemerides orbit their parent according to their Keplerian elements.
    /// </summary>
    public static Dictionary<int, Vec3> ComputePositions(
        IReadOnlyList<BodyRecord> bodies,
        double universalTime)
    {
        var positions = new Dictionary<int, Vec3>();
        foreach (var body in bodies)
            positions[body.Id] = PositionRecursive(body, bodies, universalTime, positions);
        return positions;
    }

    /// <summary>
    /// Compute inertial velocities for all bodies at the given universal time.
    /// Each body's velocity is its parent-relative velocity plus its parent's inertial velocity.
    /// </summary>
    public static Dictionary<int, Vec3> ComputeVelocities(
        IReadOnlyList<BodyRecord> bodies,
        double universalTime)
    {
        var velocities = new Dictionary<int, Vec3>();
        foreach (var body in bodies)
            velocities[body.Id] = VelocityRecursive(body, bodies, universalTime, velocities);
        return velocities;
    }

    /// <summary>
    /// Compute both positions and velocities in one pass (shared parent lookup).
    /// </summary>
    public static (Dictionary<int, Vec3> Positions, Dictionary<int, Vec3> Velocities) ComputeAll(
        IReadOnlyList<BodyRecord> bodies,
        double universalTime)
    {
        var positions = new Dictionary<int, Vec3>();
        var velocities = new Dictionary<int, Vec3>();
        foreach (var body in bodies)
        {
            positions[body.Id] = PositionRecursive(body, bodies, universalTime, positions);
            velocities[body.Id] = VelocityRecursive(body, bodies, universalTime, velocities);
        }
        return (positions, velocities);
    }

    /// <summary>
    /// <see cref="ComputeAll"/> into two dictionaries the caller owns and reuses (cleared first): the same entries in the same order, no allocation once they are sized.
    /// </summary>
    public static void ComputeAllInto(
        IReadOnlyList<BodyRecord> bodies,
        double universalTime,
        Dictionary<int, Vec3> positions,
        Dictionary<int, Vec3> velocities)
    {
        positions.Clear();
        velocities.Clear();
        for (var i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            positions[body.Id] = PositionRecursive(body, bodies, universalTime, positions);
            velocities[body.Id] = VelocityRecursive(body, bodies, universalTime, velocities);
        }
    }

    private static Vec3 PositionRecursive(
        BodyRecord body,
        IReadOnlyList<BodyRecord> allBodies,
        double ut,
        Dictionary<int, Vec3> cache)
    {
        if (body.ParentId is not int parentId || body.Ephemeris is not BodyEphemeris eph)
            return Vec3.Zero;

        var parentBody = FindBody(allBodies, parentId);
        var parentPos = cache.TryGetValue(parentId, out var pp)
            ? pp
            : PositionRecursive(parentBody, allBodies, ut, cache);

        var state = TwoBody.StateFromElements(parentBody.Mu, eph.Elements, ut);
        return parentPos + state.Position;
    }

    private static Vec3 VelocityRecursive(
        BodyRecord body,
        IReadOnlyList<BodyRecord> allBodies,
        double ut,
        Dictionary<int, Vec3> cache)
    {
        if (body.ParentId is not int parentId || body.Ephemeris is not BodyEphemeris eph)
            return Vec3.Zero;

        var parentBody = FindBody(allBodies, parentId);
        var parentVel = cache.TryGetValue(parentId, out var pv)
            ? pv
            : VelocityRecursive(parentBody, allBodies, ut, cache);

        var state = TwoBody.StateFromElements(parentBody.Mu, eph.Elements, ut);
        return parentVel + state.Velocity;
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }
        throw new InvalidOperationException($"Body id {id} not found in catalogue.");
    }
}
