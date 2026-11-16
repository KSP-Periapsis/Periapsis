// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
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
/// <param name="Narrowable">
/// Plan 737: true when the sphere is the bounding sphere of the part's own box, so a facility sweep hit may be refined by the box's surface samples
/// (<c>DemoFreePlaySession.TryGetFacilitySweepSamples</c>). False for a deployable's cover sphere and the whole-craft sphere.
/// </param>
public readonly record struct CollisionSphere(Vec3 CentreBodyMetres, double RadiusMetres, string? PartInstanceId = null, bool Narrowable = false);

/// <summary>
/// Plan 737: sample spheres covering the surface of a part's oriented box, for the narrow phase of the facility sweep. Each sample sphere sits inside the
/// box with its far side on the box surface (no overhang on a face); the radius is the box's smallest half extent clamped to 0.1 to 0.3 m, and the spacing
/// grows with the box so a part gets about 100 samples at most.
/// </summary>
public static class PartSweepSamples
{
    public const double MinRadiusMetres = 0.1, MaxRadiusMetres = 0.3;

    public static (Vec3[] Points, double Radius) Build(Vec3 centre, Vec3 axisX, Vec3 axisY, Vec3 axisZ, Vec3 half)
    {
        var r = System.Math.Min(System.Math.Max(System.Math.Min(half.X, System.Math.Min(half.Y, half.Z)), MinRadiusMetres), MaxRadiusMetres);
        double ex = System.Math.Max(0, half.X - r), ey = System.Math.Max(0, half.Y - r), ez = System.Math.Max(0, half.Z - r);
        var area = 8 * (half.X * half.Y + half.Y * half.Z + half.Z * half.X);
        var s = System.Math.Max(1.6 * r, System.Math.Sqrt(area / 96.0));
        int nx = (int)System.Math.Ceiling(2 * ex / s), ny = (int)System.Math.Ceiling(2 * ey / s), nz = (int)System.Math.Ceiling(2 * ez / s);
        var list = new List<Vec3>();
        for (var i = 0; i <= nx; i++)
            for (var j = 0; j <= ny; j++)
                for (var k = 0; k <= nz; k++)
                {
                    if (i != 0 && i != nx && j != 0 && j != ny && k != 0 && k != nz)
                        continue;
                    var x = nx == 0 ? 0 : -ex + 2 * ex * i / nx;
                    var y = ny == 0 ? 0 : -ey + 2 * ey * j / ny;
                    var z = nz == 0 ? 0 : -ez + 2 * ez * k / nz;
                    list.Add(centre + axisX * x + axisY * y + axisZ * z);
                }
        return (list.ToArray(), r);
    }
}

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
                if (p.PartName is not { } name || !Data.Parts.PartExtentKey.TryGet(partExtentsByPartName, name, p.Variant, p.B9Key, out var cube))
                    continue;

                var extent = new Vec3(cube.Extent.X, cube.Extent.Y, cube.Extent.Z);
                var radius = extent.Magnitude * 0.5;
                if (radius <= 0)
                    continue;

                var offset = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
                spheres.Add(new CollisionSphere(p.LocalPose.Position + offset - com, radius, p.PartInstanceId, Narrowable: true));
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
    /// How far a part's box reaches from its centre against <paramref name="normal"/> (plan 1721): the half sides projected on
    /// the normal, <c>sum |axis . normal| * extent / 2</c>, with each axis taken through <paramref name="toFrame"/> (the
    /// rotation the normal is expressed in). The box's lowest point along the normal is its centre minus this reach; the same
    /// box rule <see cref="BoxClearanceBelowCentre"/> uses, for a single part.
    /// </summary>
    /// <param name="rotation">The part's rotation in the assembly frame.</param>
    /// <param name="cube">The part's box: centre and full extent in its own axes.</param>
    /// <param name="normal">Unit normal, in the frame <paramref name="toFrame"/> maps into.</param>
    /// <param name="toFrame">Maps an assembly-frame direction into the frame <paramref name="normal"/> is expressed in.</param>
    public static double BoxSupportAlong(Quat rotation, Data.Parts.DragCube cube, Vec3 normal, Func<Vec3, Vec3> toFrame)
    {
        var x = Vec3.Dot(toFrame(rotation.Rotate(Vec3.UnitX)), normal);
        var y = Vec3.Dot(toFrame(rotation.Rotate(Vec3.UnitY)), normal);
        var z = Vec3.Dot(toFrame(rotation.Rotate(Vec3.UnitZ)), normal);
        return System.Math.Abs(x) * cube.Extent.X * 0.5 + System.Math.Abs(y) * cube.Extent.Y * 0.5 + System.Math.Abs(z) * cube.Extent.Z * 0.5;
    }

    /// <summary>
    /// The lowest point of a part's box along <paramref name="normal"/> as a point (plan 1721): the box centre minus
    /// <see cref="BoxSupportAlong"/>, radius 0. The impact cascade uses it in place of the part's bounding sphere, whose
    /// lowest point along a normal can lie well below the box (a 13 m box's sphere reaches 4.6 m past its faces, and the
    /// pad rest, the hull and the ground contact all measure the box). The part's box centre is its position plus its
    /// cube centre turned by its rotation (flipped for a mirrored part), relative to <paramref name="centreOfMass"/>.
    /// </summary>
    /// <param name="part">The part, assembly frame.</param>
    /// <param name="cube">The part's box.</param>
    /// <param name="centreOfMass">The craft's centre of mass, assembly frame.</param>
    /// <param name="normal">Unit normal, in the frame <paramref name="toFrame"/> maps into.</param>
    /// <param name="toFrame">Maps an assembly-frame vector into the frame <paramref name="normal"/> is expressed in.</param>
    public static CollisionSphere BoxLowestPoint(CraftAssemblyPart part, Data.Parts.DragCube cube, Vec3 centreOfMass, Vec3 normal, Func<Vec3, Vec3> toFrame)
    {
        var rotation = part.LocalPose.Rotation;
        var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
        var centre = toFrame(part.LocalPose.Position + rotation.Rotate(part.Flipped(centreLocal)) - centreOfMass);
        var reach = BoxSupportAlong(rotation, cube, normal, toFrame);
        return new CollisionSphere(centre - normal * reach, 0.0, part.PartInstanceId);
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
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)] // AggressiveOptimization (not named in netstandard2.1)
    public static double? BoxClearanceBelowCentre(
        IReadOnlyList<CraftAssemblyPart>? parts,
        IReadOnlyDictionary<string, Data.Parts.DragCube>? partExtentsByPartName,
        Quat attitude,
        Vec3 up,
        ISet<string>? excludedPartNames = null,
        Vec3? centreOfMass = null)
    {
        if (parts is null || parts.Count == 0 || partExtentsByPartName is null || partExtentsByPartName.Count == 0)
            return null;

        var com = centreOfMass ?? CraftAssembly.ComputeCom(parts);
        Vec3 ToUp(Vec3 assemblyOffset) => attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(assemblyOffset));

        // Plan 476: the answer is the largest of the parts' exact terms (floored at 0), so a part whose term cannot reach the largest lower bound found is never measured. One cheap pass bounds every part by its
        // position alone (its box is within the cube centre's length and the half diagonal of it); the exact term (seven rotations) is taken only for the parts that could still be the lowest. The result is the same
        // double the all-parts scan gave: it is the maximum of the same exact terms, in any order.
        const double Slack = 1e-9;
        var upLength = up.Magnitude;
        var count = parts.Count;
        var upper = System.Buffers.ArrayPool<double>.Shared.Rent(count);
        try
        {
            var anyCube = false;
            var exact = 0.0;    // the largest exact term known (0, and the parts with no cube)
            var floor = 0.0;    // the largest bound a part's exact term is known to reach; a part whose upper bound is not above it cannot be the lowest
            for (var i = 0; i < count; i++)
            {
                var p = parts[i];
                if (excludedPartNames is not null && p.PartName is not null && excludedPartNames.Contains(p.PartName))
                {
                    upper[i] = double.NegativeInfinity;
                    continue;
                }

                var origin = Vec3.Dot(ToUp(p.LocalPose.Position - com), up);
                if (p.PartName is { } name && Data.Parts.PartExtentKey.TryGet(partExtentsByPartName, name, p.Variant, p.B9Key, out var cube))
                {
                    anyCube = true;
                    var centreReach = System.Math.Sqrt(cube.Centre.X * cube.Centre.X + cube.Centre.Y * cube.Centre.Y + cube.Centre.Z * cube.Centre.Z) * upLength;
                    var halfDiagonal = 0.5 * System.Math.Sqrt(cube.Extent.X * cube.Extent.X + cube.Extent.Y * cube.Extent.Y + cube.Extent.Z * cube.Extent.Z) * upLength;
                    upper[i] = -origin + centreReach + halfDiagonal + Slack;
                    var lower = -origin - centreReach - Slack;
                    if (lower > floor)
                        floor = lower;
                }
                else
                {
                    // No cube: a point at the part origin, whose term is exact already.
                    var below = -origin;
                    upper[i] = double.NegativeInfinity;
                    if (below > exact)
                        exact = below;
                    if (below > floor)
                        floor = below;
                }
            }

            if (!anyCube)
                return null;

            var clearance = exact;
            for (var i = 0; i < count; i++)
            {
                if (!(upper[i] > floor))
                    continue;
                var p = parts[i];
                var name = p.PartName!;
                Data.Parts.PartExtentKey.TryGet(partExtentsByPartName, name, p.Variant, p.B9Key, out var cube);
                var rot = p.LocalPose.Rotation;
                var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
                var centre = Vec3.Dot(ToUp(p.LocalPose.Position + rot.Rotate(p.Flipped(centreLocal)) - com), up);
                var reach = System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitX)), up)) * cube.Extent.X * 0.5
                    + System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitY)), up)) * cube.Extent.Y * 0.5
                    + System.Math.Abs(Vec3.Dot(ToUp(rot.Rotate(Vec3.UnitZ)), up)) * cube.Extent.Z * 0.5;
                var below = reach - centre;
                if (below > clearance)
                    clearance = below;
            }

            return clearance;
        }
        finally
        {
            System.Buffers.ArrayPool<double>.Shared.Return(upper);
        }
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

        // Plan 1538: sized once (a list that grows by doubling left 3 to 4 times its final size as garbage for a 600-part craft).
        var boxes = new List<PartBox>(parts.Count);
        foreach (var p in parts)
        {
            if (excludedPartInstanceIds is not null && excludedPartInstanceIds.Contains(p.PartInstanceId))
                continue;
            if (p.PartName is not { } name || !Data.Parts.PartExtentKey.TryGet(partExtentsByPartName, name, p.Variant, p.B9Key, out var cube))
                continue;

            var rot = p.LocalPose.Rotation;
            var centreLocal = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
            var half = new Vec3(cube.Extent.X * 0.5, cube.Extent.Y * 0.5, cube.Extent.Z * 0.5);
            boxes.Add(new PartBox(p.PartInstanceId, new OrientedBox(
                ToFrame(p.LocalPose.Position + rot.Rotate(p.Flipped(centreLocal)) - com),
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
        ISet<string>? excludedPartNames = null,
        IReadOnlyDictionary<string, Data.Geometry.Vec3d[]>? hullPointsByPartName = null)
    {
        if (parts is null || parts.Count == 0)
            return Array.Empty<Vec3>();

        // Plan 474: the corners, the winner of each direction (chosen before the centre of mass is taken off, which cannot change which corner is farthest) and the dedupe live in SupportPointCache,
        // which the session keeps between steps; this is the same answer from a cache built for the one call. A part with no cube counts as a point at its origin, as in BoxClearanceBelowCentre.
        return new SupportPointCache(parts, partExtentsByPartName, excludedPartNames, hullPointsByPartName).Points(CraftAssembly.ComputeCom(parts));
    }
}
