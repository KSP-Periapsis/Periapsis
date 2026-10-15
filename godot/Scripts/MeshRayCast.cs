// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Ray casts straight through the triangles of drawn meshes (there is no physics world in this head yet; plan 263). What the
/// harness measures is what is on screen: the same triangles the renderer draws, in world space.
/// </summary>
public sealed class MeshRayCast
{
    private readonly Dictionary<Mesh, Vector3[]> _faces = new();

    /// <summary>
    /// Nearest hit of the ray (world space) against the meshes: the hit point and the mesh it is on. False when nothing is hit.
    /// </summary>
    public bool TryCast(IEnumerable<MeshInstance3D> meshes, Vector3 originWorld, Vector3 directionWorld, out Vector3 hitWorld,
        out MeshInstance3D? hitMesh) =>
        TryCast(meshes, originWorld, directionWorld, out hitWorld, out hitMesh, out _);

    /// <summary>
    /// As <see cref="TryCast(IEnumerable{MeshInstance3D}, Vector3, Vector3, out Vector3, out MeshInstance3D?)"/>, and the hit triangle's geometric normal in world space
    /// (the cross of two edges, turned by the mesh's basis, unit length, turned to face the ray's origin). The vessel editor's surface mounts lie on it (plan 274).
    /// </summary>
    public bool TryCast(IEnumerable<MeshInstance3D> meshes, Vector3 originWorld, Vector3 directionWorld, out Vector3 hitWorld,
        out MeshInstance3D? hitMesh, out Vector3 normalWorld)
    {
        var direction = directionWorld.Normalized();
        var best = double.PositiveInfinity;
        hitWorld = default;
        hitMesh = null;
        normalWorld = default;
        foreach (var instance in meshes)
        {
            if (instance.Mesh is not { } mesh || !instance.IsVisibleInTree())
                continue;
            var toWorld = instance.GlobalTransform;
            var toLocal = toWorld.AffineInverse();
            var box = toWorld * mesh.GetAabb();
            if (!RayHitsBox(originWorld, direction, box.Position, box.End))
                continue;
            if (!_faces.TryGetValue(mesh, out var faces))
            {
                faces = mesh.GetFaces();
                _faces[mesh] = faces;
            }
            var o = toLocal * originWorld;
            var d = toLocal.Basis * direction;
            for (var i = 0; i + 2 < faces.Length; i += 3)
            {
                if (Triangle(o, d, faces[i], faces[i + 1], faces[i + 2]) is not { } t)
                    continue;
                var world = toWorld * (o + d * t);
                var distance = (world - originWorld).Length();
                if (distance < best)
                {
                    var n = (faces[i + 1] - faces[i]).Cross(faces[i + 2] - faces[i]);
                    var worldNormal = toWorld.Basis * n;
                    if (worldNormal.LengthSquared() < 1e-24)
                        continue;
                    worldNormal = worldNormal.Normalized();
                    if (worldNormal.Dot(direction) > 0)
                        worldNormal = -worldNormal;
                    best = distance;
                    hitWorld = world;
                    hitMesh = instance;
                    normalWorld = worldNormal;
                }
            }
        }
        return !double.IsPositiveInfinity(best);
    }

    private static bool RayHitsBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max)
    {
        double tMin = 0, tMax = double.PositiveInfinity;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = origin[axis];
            var d = direction[axis];
            if (Math.Abs(d) < 1e-12)
            {
                if (o < min[axis] || o > max[axis])
                    return false;
                continue;
            }
            var t1 = (min[axis] - o) / d;
            var t2 = (max[axis] - o) / d;
            if (t1 > t2)
                (t1, t2) = (t2, t1);
            tMin = Math.Max(tMin, t1);
            tMax = Math.Min(tMax, t2);
            if (tMin > tMax)
                return false;
        }
        return true;
    }

    /// <summary>Moeller-Trumbore, both faces. Parameter along the (not necessarily unit) direction, or null.</summary>
    private static double? Triangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
    {
        var e1 = b - a;
        var e2 = c - a;
        var p = d.Cross(e2);
        var det = e1.Dot(p);
        if (Math.Abs(det) < 1e-14)
            return null;
        var inv = 1.0 / det;
        var s = o - a;
        var u = s.Dot(p) * inv;
        if (u < 0 || u > 1)
            return null;
        var q = s.Cross(e1);
        var v = d.Dot(q) * inv;
        if (v < 0 || u + v > 1)
            return null;
        var t = e2.Dot(q) * inv;
        return t > 0 ? t : null;
    }
}
