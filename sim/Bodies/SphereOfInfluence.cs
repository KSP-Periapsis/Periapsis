using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Patched-conic gravitational domain selection (docs/09 §2.3).
/// At most one dominant body; deepest containing SOI wins. No hysteresis ([H] in docs).
/// </summary>
public static class SphereOfInfluence
{
    /// <summary>
    /// Select the dominant body for a vessel position in a shared inertial frame.
    /// Among bodies that contain the vessel (distance &lt; R_SOI), pick the deepest in the parent tree.
    /// The system root (<c>ParentId = null</c>) always contains the vessel (fallback domain).
    /// </summary>
    public static int SelectDominant(
        IReadOnlyList<BodyRecord> bodies,
        Vec3 vesselPositionInertial,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial)
    {
        if (bodies.Count == 0)
            throw new ArgumentException("Body catalogue is empty.", nameof(bodies));

        var byId = new Dictionary<int, BodyRecord>(bodies.Count);
        BodyRecord? root = null;
        foreach (var b in bodies)
        {
            byId[b.Id] = b;
            if (b.ParentId is null)
            {
                if (root is not null)
                    throw new ArgumentException("Catalogue has more than one root (ParentId null).", nameof(bodies));
                root = b;
            }
        }

        if (root is null)
            throw new ArgumentException("Catalogue has no root body (ParentId null).", nameof(bodies));

        var best = root.Value;
        var bestDepth = 0;

        foreach (var b in bodies)
        {
            if (!Contains(b, root.Value, vesselPositionInertial, bodyPositionsInertial))
                continue;

            var depth = Depth(b, byId);
            if (depth > bestDepth)
            {
                best = b;
                bestDepth = depth;
            }
        }

        return best.Id;
    }

    /// <summary>
    /// On SOI transition: keep inertial state continuous; re-elementise about the new body.
    /// Vessel and body state share one inertial frame; relative r,v feed the new μ.
    /// </summary>
    public static (StateVector RelativeState, OrbitalElements Elements) TransitionToBody(
        BodyRecord newBody,
        StateVector vesselInertial,
        Vec3 newBodyCentreInertial,
        Vec3 newBodyVelocityInertial,
        double epoch)
    {
        var relative = new StateVector(
            vesselInertial.Position - newBodyCentreInertial,
            vesselInertial.Velocity - newBodyVelocityInertial);

        // Inertial continuity: relative is a pure translation of coordinates; absolute
        // vesselInertial is unchanged by this call (caller retains it).
        var elements = TwoBody.ReelementiseAbout(newBody.Mu, relative, epoch, newBody.Id);
        return (relative, elements);
    }

    private static bool Contains(
        BodyRecord body,
        BodyRecord root,
        Vec3 vesselPositionInertial,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial)
    {
        if (body.Id == root.Id)
            return true;

        if (!bodyPositionsInertial.TryGetValue(body.Id, out var centre))
            throw new ArgumentException($"Missing inertial position for body id {body.Id}.", nameof(bodyPositionsInertial));

        return (vesselPositionInertial - centre).Magnitude < body.SphereOfInfluenceRadius;
    }

    private static int Depth(BodyRecord body, Dictionary<int, BodyRecord> byId)
    {
        var depth = 0;
        var current = body;
        var guard = 0;
        while (current.ParentId is int pid)
        {
            depth++;
            if (!byId.TryGetValue(pid, out current))
                throw new ArgumentException($"Body {body.Id} references missing parent {pid}.");
            if (++guard > byId.Count)
                throw new ArgumentException("Parent cycle detected in body catalogue.");
        }

        return depth;
    }
}
