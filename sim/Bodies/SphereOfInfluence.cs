using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Bodies;

/// <summary>
/// Patched-conic gravitational domain selection (docs/09 §2.3).
/// At most one dominant body. Selection rule (documented):
/// <list type="number">
/// <item>Among bodies that contain the vessel (distance &lt; R_SOI; root always contains), pick the <b>deepest</b> parent-tree depth.</item>
/// <item>If multiple at the same depth (sibling overlap), pick the <b>closest centre</b>.</item>
/// <item>If still tied, pick the <b>smallest R_SOI</b>, then lowest body id.</item>
/// </list>
/// No hysteresis ([H] in docs).
/// </summary>
public static class SphereOfInfluence
{
    /// <summary>
    /// Select the dominant body for a vessel position in a shared inertial frame.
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

        BodyRecord? best = null;
        var bestDepth = -1;
        var bestDist = double.PositiveInfinity;
        var bestSoi = double.PositiveInfinity;

        foreach (var b in bodies)
        {
            if (!Contains(b, root.Value, vesselPositionInertial, bodyPositionsInertial))
                continue;

            var depth = Depth(b, byId);
            double dist;
            if (b.Id == root.Value.Id)
            {
                dist = vesselPositionInertial.Magnitude; // distance to root centre if known
                if (bodyPositionsInertial.TryGetValue(b.Id, out var rootCentre))
                    dist = (vesselPositionInertial - rootCentre).Magnitude;
            }
            else
            {
                if (!bodyPositionsInertial.TryGetValue(b.Id, out var centre))
                    throw new ArgumentException($"Missing inertial position for body id {b.Id}.", nameof(bodyPositionsInertial));
                dist = (vesselPositionInertial - centre).Magnitude;
            }

            var soi = b.SphereOfInfluenceRadius;
            var better = false;
            if (best is null || depth > bestDepth)
                better = true;
            else if (depth == bestDepth)
            {
                if (dist < bestDist - 1e-9)
                    better = true;
                else if (System.Math.Abs(dist - bestDist) <= 1e-9)
                {
                    if (soi < bestSoi - 1e-9)
                        better = true;
                    else if (System.Math.Abs(soi - bestSoi) <= 1e-9 && b.Id < best.Value.Id)
                        better = true;
                }
            }

            if (better)
            {
                best = b;
                bestDepth = depth;
                bestDist = dist;
                bestSoi = soi;
            }
        }

        return best!.Value.Id;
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

        var elements = TwoBody.ReelementiseAbout(newBody.Mu, relative, epoch, newBody.Id);
        return (relative, elements);
    }

    /// <summary>
    /// Update the LOD model based on distance from the vessel.
    /// </summary>
    public static void UpdateLOD(BodyRecord body, Vec3 vesselPositionInertial)
    {
        float distance = (vesselPositionInertial - body.Position).Length;

        if (distance < 1000) // Example threshold for original model
        {
            body.CurrentModel = body.PartDefinition.OriginalModel;
        }
        else if (distance < 10000) // Example threshold for planet model with exaggerated moons
        {
            body.CurrentModel = body.PartDefinition.PlanetModelWithExaggeratedMoons;
        }
        else // Example threshold for exaggerated everything, no moons
        {
            body.CurrentModel = body.PartDefinition.ExaggeratedEverythingNoMoons;
        }

        // Implement transition mechanisms here (e.g., morph targets or cross-fading)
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
