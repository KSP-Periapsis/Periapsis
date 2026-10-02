using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Which level of the precedence chain produced the vessel's collision spheres (plan 042 Decision 3).
/// </summary>
public enum VesselCollisionShapeLevel
{
    /// <summary>No part data at all — single sphere of <see cref="VesselActivationRanges.CollisionRadius"/>.</summary>
    BoundingSphere,

    /// <summary>Visual bounds from parts with no flagged collision meshes.</summary>
    VisualBounds,

    /// <summary>Authored collision-mesh bounds from flagged tag-25 meshes.</summary>
    CollisionMeshBounds,

    /// <summary>
    /// Per-part bounding spheres from <c>DragCube.Extent</c> — the part's real bounding-box side
    /// lengths (docs/09 §1.5.1 Result 1, e.g. fuelTank 1.250 x 1.949 x 1.250 m). The level that
    /// actually runs today, because it is the only one the session has data for.
    /// </summary>
    PartExtents,
}

/// <summary>
/// One sphere in the vessel's collision shape, in vessel-body metres.
/// Centre is relative to the vessel's centre of mass.
/// </summary>
/// <param name="CentreBodyMetres">Sphere centre in vessel-body frame (metres), relative to CoM.</param>
/// <param name="RadiusMetres">Sphere radius in metres.</param>
/// <param name="PartInstanceId">
/// Part instance id this sphere belongs to (plan 062). Null for the bounding-sphere level,
/// which has no per-part mapping.
/// </param>
public readonly record struct CollisionSphere(Vec3 CentreBodyMetres, double RadiusMetres, string? PartInstanceId = null);

/// <summary>
/// Derives the vessel's collision sphere list via plan 042 Decision 3's precedence chain:
/// authored collision-mesh bounds first, visual bounds second, single bounding sphere last.
/// No Unity references; the sphere list is what Unity sweeps.
/// </summary>
public static class VesselCollisionShape
{
    /// <summary>
    /// Derive the collision sphere list for a craft assembly.
    /// </summary>
    /// <param name="parts">The craft's parts, in vessel-body frame.</param>
    /// <param name="collisionMeshBounds">
    /// Per-part collision-mesh bounds in vessel-body metres (centre offset from CoM, half-extents).
    /// Key: part instance id. Only parts with flagged collision meshes should appear here.
    /// Null or empty for parts without collision meshes.
    /// </param>
    /// <param name="visualBounds">
    /// Per-part visual bounds in vessel-body metres (centre offset from CoM, half-extents).
    /// Key: part instance id. Used as fallback when no collision mesh is available.
    /// </param>
    /// <returns>The sphere list and the precedence level that produced it.</returns>
    /// <param name="partExtentsByPartName">
    /// <c>DragCube</c> per part NAME — the same map <see cref="MomentOfInertia.Compute"/> consumes.
    /// <c>Extent</c> is the full bounding-box side length, so the part's bounding-sphere radius is
    /// half its magnitude. Preferred over the two bounds dictionaries above because it is the data
    /// the session actually has.
    /// </param>
    public static (IReadOnlyList<CollisionSphere> Spheres, VesselCollisionShapeLevel Level) Derive(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, (Vec3 Centre, Vec3 HalfExtents)>? collisionMeshBounds = null,
        IReadOnlyDictionary<string, (Vec3 Centre, Vec3 HalfExtents)>? visualBounds = null,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName = null)
    {
        if (parts is null || parts.Count == 0)
        {
            // Degenerate: single bounding sphere at default radius.
            return (new[] { new CollisionSphere(Vec3.Zero, VesselActivationRanges.CollisionRadius(null)) },
                VesselCollisionShapeLevel.BoundingSphere);
        }

        var com = CraftAssembly.ComputeCom(parts);

        // Level 1: authored collision-mesh bounds.
        if (collisionMeshBounds is { Count: > 0 })
        {
            var spheres = new List<CollisionSphere>();
            foreach (var part in parts)
            {
                if (collisionMeshBounds.TryGetValue(part.PartInstanceId, out var bounds))
                {
                    var centre = bounds.Centre - com;
                    var radius = bounds.HalfExtents.Magnitude;
                    spheres.Add(new CollisionSphere(centre, radius, part.PartInstanceId));
                }
            }
            if (spheres.Count > 0)
                return (spheres, VesselCollisionShapeLevel.CollisionMeshBounds);
        }

        // Level 2: visual bounds.
        if (visualBounds is { Count: > 0 })
        {
            var spheres = new List<CollisionSphere>();
            foreach (var part in parts)
            {
                if (visualBounds.TryGetValue(part.PartInstanceId, out var bounds))
                {
                    var centre = bounds.Centre - com;
                    var radius = bounds.HalfExtents.Magnitude;
                    spheres.Add(new CollisionSphere(centre, radius, part.PartInstanceId));
                }
            }
            if (spheres.Count > 0)
                return (spheres, VesselCollisionShapeLevel.VisualBounds);
        }

        // Level 3: per-part bounding spheres from real part extents.
        //
        // This is the level that runs in the game — nothing supplies the two dictionaries above.
        // It previously invented a radius as `AftExtentBelowOrigin * 0.5` with a 0.25 m floor, which
        // is unrelated to how wide a part is. Measured in the editor on a rover: eight spheres of
        // radius 0.30-0.51 m on a craft whose own collision radius is 2.55 m, reporting ZERO hits
        // against a runway the bounding sphere hits. Facility collision could not fire at all, which
        // made every downstream behaviour in plan 042b untestable.
        //
        // DragCube.Extent is the full bounding-box side length (docs/09 §1.5.1 Result 1), so the
        // part's bounding-sphere radius is half its magnitude, and Centre is the box's offset from
        // the part origin.
        if (partExtentsByPartName is { Count: > 0 })
        {
            var spheres = new List<CollisionSphere>();
            foreach (var p in parts)
            {
                if (p.PartName is not { } name || !partExtentsByPartName.TryGetValue(name, out var cube))
                    continue;

                var extent = new Vec3(cube.Extent.X, cube.Extent.Y, cube.Extent.Z);
                var radius = extent.Magnitude * 0.5;
                if (radius <= 0)
                    continue;

                var offset = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
                spheres.Add(new CollisionSphere(p.LocalPose.Position + offset - com, radius, p.PartInstanceId));
            }
            if (spheres.Count > 0)
                return (spheres, VesselCollisionShapeLevel.PartExtents);
        }

        // Level 4: no per-part size data at all. A single sphere around the whole craft is coarse,
        // but it is the honest answer — it is the one radius that is known to cover the craft
        // (VesselActivationRanges.CollisionRadius measures it from the part positions themselves).
        // Better a shape that is too big and works than eight that are too small and never touch.
        return (new[] { new CollisionSphere(Vec3.Zero, VesselActivationRanges.CollisionRadius(parts)) },
            VesselCollisionShapeLevel.BoundingSphere);
    }

    /// <summary>
    /// Height of a sphere's lowest point above the vessel's centre of mass along <paramref name="up"/>
    /// (negative = below). The sphere centre is in assembly frame; <paramref name="attitude"/> carries
    /// the vessel body frame into the frame <paramref name="up"/> is expressed in — the same transform
    /// the impact cascade applies (plan 065).
    /// </summary>
    public static double LowestPointAlong(CollisionSphere sphere, Quat attitude, Vec3 up) =>
        Vec3.Dot(attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres)), up)
        - sphere.RadiusMetres;

    /// <summary>
    /// How far the lowest sphere reaches below the centre of mass along <paramref name="up"/>
    /// (plan 065): <c>max(-LowestPointAlong)</c> over the spheres, floored at 0. Null when there are
    /// no spheres, so the caller can pick its own fallback.
    /// </summary>
    public static double? ClearanceBelowCentre(IReadOnlyList<CollisionSphere> spheres, Quat attitude, Vec3 up)
    {
        if (spheres.Count == 0)
            return null;
        var clearance = 0.0;
        foreach (var s in spheres)
        {
            var below = -LowestPointAlong(s, attitude, up);
            if (below > clearance)
                clearance = below;
        }
        return clearance;
    }
}
