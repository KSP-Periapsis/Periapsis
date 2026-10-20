// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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

/// <summary>One part's oriented box (plan 114), centre relative to the vessel's centre of mass.</summary>
public readonly record struct PartBox(string PartInstanceId, OrientedBox Box);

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
    // Plan 401: compiled fully optimised on its first call (a method run a few times in a game stays unoptimised for 30 calls, which was 10 ms for this one).
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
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

    /// <summary>
    /// How far the lowest part box reaches below the centre of mass along <paramref name="up"/> at
    /// <paramref name="attitude"/> (plan 095): the one rule everything rests on. A part's box is its
    /// <c>DragCube</c> box, centred at the part position plus the cube centre turned by the part's rotation, with
    /// its three sides along the part's own axes. The box reaches <c>sum |axis . up| * extent / 2</c> below its
    /// centre. Every vector goes assembly frame -> body frame -> <paramref name="attitude"/>, as
    /// <see cref="LowestPointAlong"/> does. A part with no cube counts as a point at its origin. Floored at 0 like
    /// <see cref="ClearanceBelowCentre"/>.
    /// </summary>
    /// <param name="parts">The craft's parts, assembly frame. The centre of mass is taken over all of them.</param>
    /// <param name="partExtentsByPartName"><c>DragCube</c> per part name.</param>
    /// <param name="attitude">Carries the vessel body frame into the frame <paramref name="up"/> is in.</param>
    /// <param name="up">Local up, unit length.</param>
    /// <param name="excludedPartNames">
    /// Part names that do not count (launch clamps: their tower stretches to the ground, so they cannot lift
    /// the craft). They still count towards the centre of mass.
    /// </param>
    /// <returns>Null when no counted part has a cube, so the caller can pick its own fallback.</returns>
    public static double? BoxClearanceBelowCentre(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName,
        Quat attitude,
        Vec3 up,
        ISet<string>? excludedPartNames = null)
    {
        if (parts is null || parts.Count == 0 || partExtentsByPartName is null || partExtentsByPartName.Count == 0)
            return null;

        var com = CraftAssembly.ComputeCom(parts);
        Vec3 ToUp(Vec3 assemblyOffset) => attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(assemblyOffset));

        var anyCube = false;
        var clearance = 0.0;
        foreach (var p in parts)
        {
            if (excludedPartNames is not null && p.PartName is not null && excludedPartNames.Contains(p.PartName))
                continue;

            var centre = Vec3.Dot(ToUp(p.LocalPose.Position - com), up);
            var reach = 0.0;
            if (p.PartName is { } name && partExtentsByPartName.TryGetValue(name, out var cube))
            {
                anyCube = true;
                var rot = p.LocalPose.Rotation;
                var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
                centre = Vec3.Dot(ToUp(p.LocalPose.Position + rot.Rotate(centreLocal) - com), up);
                reach = System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitX)), up)) * cube.Extent.X * 0.5
                    + System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitY)), up)) * cube.Extent.Y * 0.5
                    + System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitZ)), up)) * cube.Extent.Z * 0.5;
            }

            var below = reach - centre;
            if (below > clearance)
                clearance = below;
        }
        return anyCube ? clearance : null;
    }

    /// <summary>
    /// Every counted part's <c>DragCube</c> box as an oriented box (plan 114), centre relative to the vessel's centre
    /// of mass, in the frame <paramref name="attitude"/> carries the vessel body frame into. The frame chain is the one
    /// <see cref="BoxClearanceBelowCentre"/> uses: assembly offsets go through
    /// <see cref="CraftAssembly.AssemblyToBodyPosition"/>, then <paramref name="attitude"/>. A part with no cube is
    /// left out; the caller falls back to the bounding sphere when the list is empty.
    /// </summary>
    /// <param name="parts">The craft's parts, assembly frame. The centre of mass is taken over all of them.</param>
    /// <param name="partExtentsByPartName"><c>DragCube</c> per part name.</param>
    /// <param name="attitude">Carries the vessel body frame into the frame the boxes are returned in.</param>
    /// <param name="excludedPartInstanceIds">Part instance ids whose boxes are left out. They still count towards the
    /// centre of mass.</param>
    public static IReadOnlyList<PartBox> PartBoxes(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName,
        Quat attitude,
        ISet<string>? excludedPartInstanceIds = null)
    {
        if (parts is null || parts.Count == 0 || partExtentsByPartName is null || partExtentsByPartName.Count == 0)
            return Array.Empty<PartBox>();

        var com = CraftAssembly.ComputeCom(parts);
        Vec3 ToFrame(Vec3 assemblyOffset) => attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(assemblyOffset));

        var boxes = new List<PartBox>();
        foreach (var p in parts)
        {
            if (excludedPartInstanceIds is not null && excludedPartInstanceIds.Contains(p.PartInstanceId))
                continue;
            if (p.PartName is not { } name || !partExtentsByPartName.TryGetValue(name, out var cube))
                continue;

            var rot = p.LocalPose.Rotation;
            var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
            var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
            boxes.Add(new PartBox(p.PartInstanceId, new OrientedBox(
                ToFrame(p.LocalPose.Position + rot.Rotate(centreLocal) - com),
                ToFrame(rot.Rotate(Vec3.UnitX)),
                ToFrame(rot.Rotate(Vec3.UnitY)),
                ToFrame(rot.Rotate(Vec3.UnitZ)),
                half)));
        }
        return boxes;
    }

    /// <summary>Spacing (m) under which two support points count as one.</summary>
    public const double SupportPointMergeMetres = 0.001;

    /// <summary>
    /// The craft's extreme box corners (plan 105): the hull the ground contact rests on. Every counted part's box
    /// is built by the plan 095 rule (<see cref="BoxClearanceBelowCentre"/>): the <c>DragCube</c> box centred at the
    /// part position plus the cube centre turned by the part's rotation, sides along the part's own axes. Its 8
    /// corners are the box centre plus <c>rot * (+-ex/2, +-ey/2, +-ez/2)</c>. For each of the 26 directions with
    /// components in {-1, 0, 1} (faces, edges, corners; not all zero), the corner of all parts with the largest dot
    /// product is kept, so the result has at most 26 points, de-duplicated within
    /// <see cref="SupportPointMergeMetres"/>.
    /// </summary>
    /// <param name="parts">The craft's parts, assembly frame. The centre of mass is taken over all of them.</param>
    /// <param name="partExtentsByPartName"><c>DragCube</c> per part name.</param>
    /// <param name="excludedPartNames">Parts that do not count (wheels, legs, launch clamps). They still count
    /// towards the centre of mass.</param>
    /// <returns>Points in the <b>vessel body frame</b>, relative to the centre of mass (assembly offsets go through
    /// <see cref="CraftAssembly.AssemblyToBodyPosition"/>, as everywhere else in this class). The directions are
    /// taken in that same body frame. Empty when no counted part has a cube and no counted part exists.</returns>
    // Plan 401: compiled fully optimised on its first call (a method run a few times in a game stays unoptimised for 30 calls, which was 10 ms for this one).
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public static IReadOnlyList<Vec3> SupportPoints(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName,
        ISet<string>? excludedPartNames = null)
    {
        if (parts is null || parts.Count == 0)
            return Array.Empty<Vec3>();

        var com = CraftAssembly.ComputeCom(parts);

        // Body-frame corners of every counted part. A part with no cube counts as a point at its origin,
        // as in BoxClearanceBelowCentre.
        var corners = new List<Vec3>();
        foreach (var p in parts)
        {
            if (excludedPartNames is not null && p.PartName is not null && excludedPartNames.Contains(p.PartName))
                continue;

            if (p.PartName is { } name && partExtentsByPartName is not null
                && partExtentsByPartName.TryGetValue(name, out var cube))
            {
                var rot = p.LocalPose.Rotation;
                var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
                var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
                for (var sx = -1; sx <= 1; sx += 2)
                    for (var sy = -1; sy <= 1; sy += 2)
                        for (var sz = -1; sz <= 1; sz += 2)
                        {
                            var local = centreLocal + new Vec3(sx * half.X, sy * half.Y, sz * half.Z);
                            corners.Add(CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position + rot.Rotate(local) - com));
                        }
            }
            else
            {
                corners.Add(CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position - com));
            }
        }

        var result = new List<Vec3>();
        if (corners.Count == 0)
            return result;

        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
                for (var dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0)
                        continue;
                    // Normalising does not change which corner wins, so the raw cube direction is used.
                    var dir = new Vec3(dx, dy, dz);
                    var best = corners[0];
                    var bestDot = Vec3.Dot(best, dir);
                    for (var i = 1; i < corners.Count; i++)
                    {
                        var d = Vec3.Dot(corners[i], dir);
                        if (d > bestDot)
                        {
                            bestDot = d;
                            best = corners[i];
                        }
                    }

                    var duplicate = false;
                    foreach (var existing in result)
                        if ((existing - best).Magnitude < SupportPointMergeMetres)
                        {
                            duplicate = true;
                            break;
                        }
                    if (!duplicate)
                        result.Add(best);
                }
        return result;
    }
}
