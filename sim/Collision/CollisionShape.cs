// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Collision;

/// <summary>What a collision shape was authored as.</summary>
public enum CollisionShapeKind
{
    /// <summary>A triangle mesh (single-sided: the front face is the one its normal points out of).</summary>
    Mesh,

    /// <summary>An oriented box (twelve triangles with outward normals).</summary>
    Box,

    /// <summary>A capsule, tessellated into triangles (an approximation: see <see cref="FacilityCollisionWorld.AddCapsule"/>).</summary>
    Capsule,
}

/// <summary>
/// One collider of the facility collision world (plan 263): a name (what a hit reports as its source), whether it is ground
/// (a slab the surface hold owns rather than a structure a craft can strike), and the facility it belongs to.
/// </summary>
/// <param name="Index">Position in <see cref="FacilityCollisionWorld.Shapes"/>.</param>
/// <param name="Name">The collider's name, e.g. <c>col_End09_Mesh</c>.</param>
/// <param name="Kind">Mesh, box or capsule.</param>
/// <param name="IsGround">A ground slab (pad, runway, filler), as <c>FacilityCollisionClassification</c> decided.</param>
/// <param name="FacilityRosterIndex">Build-order index of the tiered facility it belongs to; -1 for a connector piece (it names no facility).</param>
/// <param name="FacilityName">The facility's roster name; null for a connector piece.</param>
/// <param name="StructureName">Plan 443: the sub-structure of the facility it belongs to (<see cref="Bodies.FacilityStructures"/>); null when the facility has none.</param>
public sealed record CollisionShape(
    int Index, string Name, CollisionShapeKind Kind, bool IsGround, int FacilityRosterIndex, string? FacilityName, string? StructureName = null);

/// <summary>A cast result: how far along the ray or sweep, where, which way the surface faces, and which shape.</summary>
/// <param name="Distance">Distance along the cast direction (for a sphere sweep, the centre's travel to the contact).</param>
/// <param name="Point">The contact point on the geometry (body-fixed metres).</param>
/// <param name="Normal">Unit surface normal at the contact (for a sphere sweep, from the contact point to the sphere centre).</param>
/// <param name="ShapeIndex">Index into <see cref="FacilityCollisionWorld.Shapes"/>.</param>
public readonly record struct CollisionHit(double Distance, Vec3 Point, Vec3 Normal, int ShapeIndex);

/// <summary>How a triangle's vertex order relates to its front face when the world is given its triangles.</summary>
public enum TriangleWinding
{
    /// <summary>The normal is cross(b - a, c - a), the usual right-handed counter-clockwise front.</summary>
    CounterClockwise,

    /// <summary>The normal is -cross(b - a, c - a): clockwise front, what Unity's left-handed meshes become after a reflection into a right-handed frame.</summary>
    Clockwise,
}
