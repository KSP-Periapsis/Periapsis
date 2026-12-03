// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace UnityEngine
{
    /// <summary>
    /// Plan 2119 (slice 3): what a collider holds in the world. The shapes a part model carries (box, sphere, capsule, mesh) are kept with their numbers (plan 1665), so
    /// their world bounds and a ray against them are real, which is what KIS's hover, reach test and placement pointer ask of a part. Nothing collides through them.
    /// </summary>
    public partial class Collider
    {
        /// <summary>The world box round the collider (plan 2119: real for the box, sphere, capsule and mesh shapes; a collider with no shape is a point at its object [H]).</summary>
        public Bounds bounds
        {
            get
            {
                if (transform == null)
                    return new Bounds(Vector3.zero, Vector3.zero);
                if (LocalBox() is not { } local)
                    return new Bounds(transform.position, Vector3.zero);
                return WorldBox(transform.localToWorldMatrix, local.Min, local.Max);
            }
        }

        /// <summary>The nearest point of the world bounds to <paramref name="position"/> (the position itself when inside; with no shape, the object's position [H]).</summary>
        public Vector3 ClosestPointOnBounds(Vector3 position)
        {
            if (transform == null)
                return position;
            if (LocalBox() is null)
                return transform.position;
            var b = bounds;
            return Vector3.Max(b.min, Vector3.Min(b.max, position));
        }

        /// <summary>
        /// A ray against this collider (the engine's member): the nearest entry in front of the origin within <paramref name="maxDistance"/>. A start inside a box,
        /// sphere or capsule is not a hit; a mesh answers its triangles from either side. A disabled collider, one on an inactive object, a trigger and a
        /// shapeless one miss.
        /// </summary>
        public bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance)
        {
            hitInfo = default;
            if (!enabled || isTrigger || gameObject == null || !gameObject.activeInHierarchy || transform == null)
                return false;
            var toLocal = transform.worldToLocalMatrix;
            var origin = toLocal.MultiplyPoint3x4(ray.origin);
            // Not normalised: the parameter along the local ray is the distance along the world one (the map is affine).
            var direction = toLocal.MultiplyVector(ray.direction);
            if (!LocalHit(origin, direction, out var t, out var localNormal) || t < 0f || t > maxDistance)
                return false;
            var normal = transform.localToWorldMatrix.MultiplyVector(localNormal);
            normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : -ray.direction;
            hitInfo = new RaycastHit { point = ray.origin + ray.direction * t, distance = t, collider = this, normal = normal };
            return true;
        }

        /// <summary>The shape's box in the object's own frame, or null for none.</summary>
        private (Vector3 Min, Vector3 Max)? LocalBox()
        {
            switch (this)
            {
                case BoxCollider box:
                    return (box.center - box.size * 0.5f, box.center + box.size * 0.5f);
                case SphereCollider sphere:
                    return (sphere.center - Vector3.one * sphere.radius, sphere.center + Vector3.one * sphere.radius);
                case CapsuleCollider capsule:
                {
                    var half = Vector3.one * capsule.radius;
                    var along = AxisOf(capsule.direction) * (System.Math.Max(capsule.height, capsule.radius * 2f) * 0.5f - capsule.radius);
                    return (Vector3.Min(capsule.center - along, capsule.center + along) - half, Vector3.Max(capsule.center - along, capsule.center + along) + half);
                }
                case MeshCollider { sharedMesh: { vertices: { Length: > 0 } } mesh }:
                    return MeshBox(mesh);
                default:
                    return null;
            }
        }

        private static Vector3 AxisOf(int direction) => direction == 0 ? Vector3.right : direction == 2 ? Vector3.forward : Vector3.up;

        private static (Vector3 Min, Vector3 Max) MeshBox(Mesh mesh)
        {
            var b = mesh.bounds;
            if (b.size.sqrMagnitude > 0f)
                return (b.min, b.max);
            var lo = mesh.vertices[0];
            var hi = lo;
            foreach (var v in mesh.vertices)
            {
                lo = Vector3.Min(lo, v);
                hi = Vector3.Max(hi, v);
            }
            return (lo, hi);
        }

        /// <summary>The axis-aligned box in the world of the local box <paramref name="min"/> to <paramref name="max"/> carried by <paramref name="toWorld"/>.</summary>
        internal static Bounds WorldBox(Matrix4x4 toWorld, Vector3 min, Vector3 max)
        {
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (var i = 0; i < 8; i++)
            {
                var corner = toWorld.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
                lo = Vector3.Min(lo, corner);
                hi = Vector3.Max(hi, corner);
            }
            var box = new Bounds(Vector3.zero, Vector3.zero);
            box.SetMinMax(lo, hi);
            return box;
        }

        private bool LocalHit(Vector3 o, Vector3 d, out float t, out Vector3 normal)
        {
            t = 0f;
            normal = Vector3.up;
            switch (this)
            {
                case BoxCollider box:
                    return HitBox(o, d, box.center - box.size * 0.5f, box.center + box.size * 0.5f, out t, out normal);
                case SphereCollider sphere:
                    return HitSphere(o, d, sphere.center, sphere.radius, out t, out normal);
                case CapsuleCollider capsule:
                    return HitCapsule(o, d, capsule, out t, out normal);
                case MeshCollider { sharedMesh: { vertices: { Length: > 0 } } mesh }:
                    return HitMesh(o, d, mesh, out t, out normal);
                default:
                    return false;
            }
        }

        private static bool HitBox(Vector3 o, Vector3 d, Vector3 min, Vector3 max, out float t, out Vector3 normal)
        {
            t = 0f;
            normal = Vector3.up;
            var tmin = float.NegativeInfinity;
            var tmax = float.PositiveInfinity;
            var axis = -1;
            var sign = 1f;
            for (var i = 0; i < 3; i++)
            {
                var oi = i == 0 ? o.x : i == 1 ? o.y : o.z;
                var di = i == 0 ? d.x : i == 1 ? d.y : d.z;
                var lo = i == 0 ? min.x : i == 1 ? min.y : min.z;
                var hi = i == 0 ? max.x : i == 1 ? max.y : max.z;
                if (System.Math.Abs(di) < 1e-12f)
                {
                    if (oi < lo || oi > hi)
                        return false;
                    continue;
                }
                var t1 = (lo - oi) / di;
                var t2 = (hi - oi) / di;
                var enterSign = -1f;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                    enterSign = 1f;
                }
                if (t1 > tmin)
                {
                    tmin = t1;
                    axis = i;
                    sign = enterSign;
                }
                tmax = System.Math.Min(tmax, t2);
                if (tmin > tmax)
                    return false;
            }
            // A start inside the box is no hit (the engine's solid colliders), and a box wholly behind the origin is none.
            if (axis < 0 || tmin < 0f)
                return false;
            t = tmin;
            normal = axis == 0 ? new Vector3(sign, 0f, 0f) : axis == 1 ? new Vector3(0f, sign, 0f) : new Vector3(0f, 0f, sign);
            return true;
        }

        private static bool HitSphere(Vector3 o, Vector3 d, Vector3 c, float r, out float t, out Vector3 normal)
        {
            t = 0f;
            normal = Vector3.up;
            var m = o - c;
            var a = Vector3.Dot(d, d);
            if (a < 1e-18f)
                return false;
            var b = Vector3.Dot(m, d);
            var k = Vector3.Dot(m, m) - r * r;
            var disc = b * b - a * k;
            if (disc < 0f || k < 0f)
                return false;
            var root = (-b - (float)System.Math.Sqrt(disc)) / a;
            if (root < 0f)
                return false;
            t = root;
            normal = (o + d * t - c).normalized;
            return true;
        }

        private static bool HitCapsule(Vector3 o, Vector3 d, CapsuleCollider capsule, out float t, out Vector3 normal)
        {
            t = float.MaxValue;
            normal = Vector3.up;
            var r = capsule.radius;
            var axis = AxisOf(capsule.direction);
            var half = System.Math.Max(0f, System.Math.Max(capsule.height, r * 2f) * 0.5f - r);
            var p0 = capsule.center - axis * half;
            var p1 = capsule.center + axis * half;
            var best = float.MaxValue;
            var bestNormal = Vector3.up;
            // The two end spheres, each for its own half only (the rest of the surface is the cylinder's).
            for (var end = 0; end < 2; end++)
            {
                var centre = end == 0 ? p0 : p1;
                if (!HitSphere(o, d, centre, r, out var ts, out var ns) || ts >= best)
                    continue;
                var along = Vector3.Dot(o + d * ts - capsule.center, axis);
                if (half <= 0f || (end == 1 && along >= half) || (end == 0 && along <= -half))
                {
                    best = ts;
                    bestNormal = ns;
                }
            }
            // The cylinder between them.
            var m = o - p0;
            var dPerp = d - axis * Vector3.Dot(d, axis);
            var mPerp = m - axis * Vector3.Dot(m, axis);
            var a = Vector3.Dot(dPerp, dPerp);
            if (a > 1e-18f && half > 0f)
            {
                var b = Vector3.Dot(mPerp, dPerp);
                var k = Vector3.Dot(mPerp, mPerp) - r * r;
                var disc = b * b - a * k;
                if (disc >= 0f && k >= 0f)
                {
                    var root = (-b - (float)System.Math.Sqrt(disc)) / a;
                    if (root >= 0f && root < best)
                    {
                        var along = Vector3.Dot(m + d * root, axis);
                        if (along >= 0f && along <= 2f * half)
                        {
                            best = root;
                            var q = m + d * root;
                            bestNormal = (q - axis * Vector3.Dot(q, axis)).normalized;
                        }
                    }
                }
            }
            if (best == float.MaxValue)
                return false;
            t = best;
            normal = bestNormal;
            return true;
        }

        private static bool HitMesh(Vector3 o, Vector3 d, Mesh mesh, out float t, out Vector3 normal)
        {
            t = 0f;
            normal = Vector3.up;
            var (min, max) = MeshBox(mesh);
            // The box first: a ray that misses the mesh's box misses the mesh (a start inside it is not a miss).
            var inside = o.x >= min.x && o.x <= max.x && o.y >= min.y && o.y <= max.y && o.z >= min.z && o.z <= max.z;
            if (!inside && !HitBox(o, d, min, max, out _, out _))
                return false;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var best = float.MaxValue;
            var bestNormal = Vector3.up;
            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]];
                var e1 = vertices[triangles[i + 1]] - a;
                var e2 = vertices[triangles[i + 2]] - a;
                var p = Vector3.Cross(d, e2);
                var det = Vector3.Dot(e1, p);
                if (System.Math.Abs(det) < 1e-12f)
                    continue;
                var inv = 1f / det;
                var s = o - a;
                var u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f)
                    continue;
                var q = Vector3.Cross(s, e1);
                var v = Vector3.Dot(d, q) * inv;
                if (v < 0f || u + v > 1f)
                    continue;
                var hit = Vector3.Dot(e2, q) * inv;
                if (hit >= 0f && hit < best)
                {
                    best = hit;
                    bestNormal = Vector3.Cross(e1, e2);
                    if (Vector3.Dot(bestNormal, d) > 0f)
                        bestNormal = -bestNormal;
                }
            }
            if (best == float.MaxValue)
                return false;
            t = best;
            normal = bestNormal.normalized;
            return true;
        }
    }
}
