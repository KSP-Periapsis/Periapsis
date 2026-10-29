// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Collision;

/// <summary>
/// The space-centre facility colliders as a static, body-fixed set of triangles, with the casts the facility contact probe needs
/// and no physics engine (plan 263). Meshes and oriented boxes go in; both end up as single-sided triangles with a front face, in
/// a bounding-volume hierarchy. Double precision throughout. The world is body-fixed, so it co-rotates with the body by
/// construction: no pose has to be refreshed per frame.
/// </summary>
/// <remarks>
/// <para><b>Cast semantics</b> (chosen to match the physics engine the Unity head uses, and measured against it by the shadow
/// run): a ray hits only front faces and ignores a shape it starts inside; a sphere sweep ignores a shape the sphere overlaps at
/// its start, and a triangle whose plane the sphere starts behind. A box is the surface of its twelve triangles, so a ray from
/// inside it finds nothing and a sweep from outside finds the face, edge or corner first touched.</para>
/// <para>Not thread safe: queries share scratch space. Add shapes, then query; adding a shape after a query rebuilds the hierarchy
/// on the next one.</para>
/// </remarks>
public sealed class FacilityCollisionWorld
{
    private const int LeafSize = 4;

    private readonly List<CollisionShape> _shapes = new();
    private readonly List<double> _tri = new(); // 9 per triangle: a, b, c
    private readonly List<double> _nrm = new(); // 3 per triangle
    private readonly List<int> _triShape = new();

    private double[] _t = Array.Empty<double>();
    private double[] _n = Array.Empty<double>();
    private int[] _s = Array.Empty<int>();
    private int[] _order = Array.Empty<int>(); // triangle ids in leaf order
    private double[] _box = Array.Empty<double>(); // 6 per node: min xyz, max xyz
    private int[] _left = Array.Empty<int>(); // child index, or -1 for a leaf
    private int[] _right = Array.Empty<int>(); // right child, or the leaf's triangle count
    private int[] _first = Array.Empty<int>(); // a leaf's first position in _order
    private int _nodeCount;
    private bool _dirty = true;
    private bool[] _overlapped = Array.Empty<bool>();
    private readonly List<int> _overlapList = new();

    /// <summary>Every shape, in the order added.</summary>
    public IReadOnlyList<CollisionShape> Shapes => _shapes;

    /// <summary>Triangles in the world (a box counts twelve).</summary>
    public int TriangleCount => _triShape.Count;

    /// <summary>
    /// The centre of the world's triangles' bounding box and the radius of the sphere about it that holds them all (plan 346: the session picks the
    /// world nearest the craft by it). Zero when the world is empty.
    /// </summary>
    public void GetBoundingSphere(out Vec3 centre, out double radius)
    {
        centre = Vec3.Zero;
        radius = 0;
        if (_tri.Count == 0)
            return;
        // Plan 391: the session asks every frame to pick the nearest world; the triangles are only ever appended, so the bounds of this many are the bounds.
        if (_boundsCount == _tri.Count)
        {
            centre = _boundsCentre;
            radius = _boundsRadius;
            return;
        }
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        for (var i = 0; i + 2 < _tri.Count; i += 3)
        {
            var x = _tri[i];
            var y = _tri[i + 1];
            var z = _tri[i + 2];
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
        }
        centre = new Vec3((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5);
        radius = new Vec3(maxX - minX, maxY - minY, maxZ - minZ).Magnitude * 0.5;
        _boundsCentre = centre;
        _boundsRadius = radius;
        _boundsCount = _tri.Count;
    }

    private Vec3 _boundsCentre;
    private double _boundsRadius;
    private int _boundsCount = -1;

    /// <summary>Bounding-volume nodes (after the hierarchy is built).</summary>
    public int NodeCount
    {
        get
        {
            Ensure();
            return _nodeCount;
        }
    }

    /// <summary>Adds a triangle mesh. Degenerate triangles are dropped. Returns the shape, or null for a mesh with no usable triangle.</summary>
    /// <param name="vertices">Body-fixed vertices.</param>
    /// <param name="indices">Triangle list, three indices per triangle.</param>
    public CollisionShape? AddMesh(
        string name, bool isGround, int facilityRosterIndex, string? facilityName,
        IReadOnlyList<Vec3> vertices, IReadOnlyList<int> indices, TriangleWinding winding = TriangleWinding.CounterClockwise,
        string? structureName = null)
    {
        var shape = new CollisionShape(_shapes.Count, name, CollisionShapeKind.Mesh, isGround, facilityRosterIndex, facilityName, structureName);
        var before = _triShape.Count;
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            var n = Vec3.Cross(b - a, c - a);
            var len = n.Magnitude;
            if (!(len > 1e-12))
                continue;
            n = n / len;
            if (winding == TriangleWinding.Clockwise)
                n = -n;
            AddTriangle(a, b, c, n, shape.Index);
        }
        if (_triShape.Count == before)
            return null;
        _shapes.Add(shape);
        _dirty = true;
        return shape;
    }

    /// <summary>Adds an oriented box: centre, three orthogonal unit axes (handedness does not matter) and half extents along them.</summary>
    public CollisionShape AddBox(
        string name, bool isGround, int facilityRosterIndex, string? facilityName,
        Vec3 centre, Vec3 axisX, Vec3 axisY, Vec3 axisZ, Vec3 halfExtents, string? structureName = null)
    {
        var shape = new CollisionShape(_shapes.Count, name, CollisionShapeKind.Box, isGround, facilityRosterIndex, facilityName, structureName);
        var axes = new[] { axisX.Normalized, axisY.Normalized, axisZ.Normalized };
        var half = new[] { halfExtents.X, halfExtents.Y, halfExtents.Z };
        for (var k = 0; k < 3; k++)
        {
            var u = (k + 1) % 3;
            var v = (k + 2) % 3;
            foreach (var sign in new[] { 1.0, -1.0 })
            {
                var n = axes[k] * sign;
                var c = centre + n * half[k];
                var du = axes[u] * half[u];
                var dv = axes[v] * half[v];
                var p00 = c - du - dv;
                var p10 = c + du - dv;
                var p11 = c + du + dv;
                var p01 = c - du + dv;
                AddTriangle(p00, p10, p11, n, shape.Index);
                AddTriangle(p00, p11, p01, n, shape.Index);
            }
        }
        _shapes.Add(shape);
        _dirty = true;
        return shape;
    }

    /// <summary>
    /// Adds a capsule as a tessellated surface (<see cref="CapsuleSegments"/> sides, <see cref="CapsuleRings"/> rings per cap): the
    /// world holds triangles only. The tessellation sits inside the true capsule, by at most 1 - cos(pi / segments) of the radius.
    /// </summary>
    /// <param name="axis">Unit direction of the capsule's long axis.</param>
    /// <param name="radius">Cap and body radius.</param>
    /// <param name="height">Tip to tip along the axis; below 2 * radius it is a sphere.</param>
    public CollisionShape AddCapsule(
        string name, bool isGround, int facilityRosterIndex, string? facilityName, Vec3 centre, Vec3 axis, double radius, double height,
        string? structureName = null)
    {
        var shape = new CollisionShape(_shapes.Count, name, CollisionShapeKind.Capsule, isGround, facilityRosterIndex, facilityName, structureName);
        var w = axis.Normalized;
        var seed = System.Math.Abs(w.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
        var u = Vec3.Cross(w, seed).Normalized;
        var v = Vec3.Cross(w, u);
        var half = System.Math.Max(height * 0.5 - radius, 0.0);

        // Rings from the +axis pole down to the -axis pole: each cap contributes CapsuleRings + 1 rings (pole at the first).
        var rings = new List<(double Along, double Radius)>();
        for (var k = 0; k <= CapsuleRings; k++)
        {
            var phi = k * System.Math.PI * 0.5 / CapsuleRings; // from the pole
            rings.Add((half + radius * System.Math.Cos(phi), radius * System.Math.Sin(phi)));
        }
        for (var k = CapsuleRings; k >= 0; k--)
        {
            var phi = k * System.Math.PI * 0.5 / CapsuleRings;
            rings.Add((-half - radius * System.Math.Cos(phi), radius * System.Math.Sin(phi)));
        }

        Vec3 P(int ring, int seg)
        {
            var a = seg * 2 * System.Math.PI / CapsuleSegments;
            return centre + w * rings[ring].Along + (u * System.Math.Cos(a) + v * System.Math.Sin(a)) * rings[ring].Radius;
        }

        void Add(Vec3 a, Vec3 b, Vec3 c)
        {
            var n = Vec3.Cross(b - a, c - a);
            var len = n.Magnitude;
            if (!(len > 1e-12))
                return;
            n = n / len;
            // Outward: away from the capsule's axis line.
            var m = (a + b + c) / 3.0;
            var onAxis = centre + w * Vec3.Dot(m - centre, w);
            if (Vec3.Dot(n, m - onAxis) < 0)
                n = -n;
            AddTriangle(a, b, c, n, shape.Index);
        }

        for (var r = 0; r + 1 < rings.Count; r++)
        {
            for (var s = 0; s < CapsuleSegments; s++)
            {
                var s1 = (s + 1) % CapsuleSegments;
                Add(P(r, s), P(r + 1, s), P(r + 1, s1));
                Add(P(r, s), P(r + 1, s1), P(r, s1));
            }
        }
        _shapes.Add(shape);
        _dirty = true;
        return shape;
    }

    /// <summary>Sides of a tessellated capsule.</summary>
    public const int CapsuleSegments = 16;

    /// <summary>Rings per hemispherical cap of a tessellated capsule.</summary>
    public const int CapsuleRings = 4;

    private void AddTriangle(Vec3 a, Vec3 b, Vec3 c, Vec3 n, int shape)
    {
        _tri.Add(a.X); _tri.Add(a.Y); _tri.Add(a.Z);
        _tri.Add(b.X); _tri.Add(b.Y); _tri.Add(b.Z);
        _tri.Add(c.X); _tri.Add(c.Y); _tri.Add(c.Z);
        _nrm.Add(n.X); _nrm.Add(n.Y); _nrm.Add(n.Z);
        _triShape.Add(shape);
    }

    // ---- Hierarchy ------------------------------------------------------------------------------

    /// <summary>Builds the hierarchy now. Queries build it on first use otherwise, which costs hundreds of milliseconds on the whole site.</summary>
    public void Build() => Ensure();

    private void Ensure()
    {
        if (!_dirty)
            return;
        _t = _tri.ToArray();
        _n = _nrm.ToArray();
        _s = _triShape.ToArray();
        _overlapped = new bool[_shapes.Count];
        var count = _s.Length;
        _order = new int[count];
        for (var i = 0; i < count; i++)
            _order[i] = i;
        var capacity = System.Math.Max(1, 2 * count + 1);
        _box = new double[capacity * 6];
        _left = new int[capacity];
        _right = new int[capacity];
        _first = new int[capacity];
        _nodeCount = 0;
        if (count > 0)
            BuildNode(0, count);
        _dirty = false;
    }

    private int BuildNode(int start, int end)
    {
        var node = _nodeCount++;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        double cMinX = double.MaxValue, cMinY = double.MaxValue, cMinZ = double.MaxValue;
        double cMaxX = double.MinValue, cMaxY = double.MinValue, cMaxZ = double.MinValue;
        for (var i = start; i < end; i++)
        {
            var t = _order[i] * 9;
            double tx0 = double.MaxValue, ty0 = double.MaxValue, tz0 = double.MaxValue;
            double tx1 = double.MinValue, ty1 = double.MinValue, tz1 = double.MinValue;
            for (var k = 0; k < 3; k++)
            {
                var x = _t[t + k * 3];
                var y = _t[t + k * 3 + 1];
                var z = _t[t + k * 3 + 2];
                tx0 = System.Math.Min(tx0, x); ty0 = System.Math.Min(ty0, y); tz0 = System.Math.Min(tz0, z);
                tx1 = System.Math.Max(tx1, x); ty1 = System.Math.Max(ty1, y); tz1 = System.Math.Max(tz1, z);
            }
            minX = System.Math.Min(minX, tx0); minY = System.Math.Min(minY, ty0); minZ = System.Math.Min(minZ, tz0);
            maxX = System.Math.Max(maxX, tx1); maxY = System.Math.Max(maxY, ty1); maxZ = System.Math.Max(maxZ, tz1);
            var cx = (tx0 + tx1) * 0.5; var cy = (ty0 + ty1) * 0.5; var cz = (tz0 + tz1) * 0.5;
            cMinX = System.Math.Min(cMinX, cx); cMinY = System.Math.Min(cMinY, cy); cMinZ = System.Math.Min(cMinZ, cz);
            cMaxX = System.Math.Max(cMaxX, cx); cMaxY = System.Math.Max(cMaxY, cy); cMaxZ = System.Math.Max(cMaxZ, cz);
        }
        var b = node * 6;
        _box[b] = minX; _box[b + 1] = minY; _box[b + 2] = minZ;
        _box[b + 3] = maxX; _box[b + 4] = maxY; _box[b + 5] = maxZ;

        var n = end - start;
        var ex = cMaxX - cMinX; var ey = cMaxY - cMinY; var ez = cMaxZ - cMinZ;
        if (n <= LeafSize || (ex <= 0 && ey <= 0 && ez <= 0))
        {
            _left[node] = -1;
            _first[node] = start;
            _right[node] = n;
            return node;
        }

        var axis = ex >= ey && ex >= ez ? 0 : ey >= ez ? 1 : 2;
        var mid = (axis == 0 ? cMinX + cMaxX : axis == 1 ? cMinY + cMaxY : cMinZ + cMaxZ) * 0.5;
        // Partition by centroid about the middle of the centroid box; fall back to a median split when one side is empty.
        var i0 = start;
        var i1 = end - 1;
        while (i0 <= i1)
        {
            if (Centroid(_order[i0], axis) < mid)
                i0++;
            else
            {
                (_order[i0], _order[i1]) = (_order[i1], _order[i0]);
                i1--;
            }
        }
        var split = i0;
        if (split == start || split == end)
        {
            Array.Sort(_order, start, n, Comparer<int>.Create((p, q) => Centroid(p, axis).CompareTo(Centroid(q, axis))));
            split = start + n / 2;
        }
        _left[node] = BuildNode(start, split);
        _right[node] = BuildNode(split, end);
        return node;
    }

    private double Centroid(int tri, int axis)
    {
        var t = tri * 9 + axis;
        return (_t[t] + _t[t + 3] + _t[t + 6]) / 3.0;
    }

    // ---- Rays -----------------------------------------------------------------------------------

    /// <summary>
    /// The nearest front-facing hit along a ray, from the BVH.
    /// </summary>
    /// <param name="origin">Ray start.</param>
    /// <param name="direction">Ray direction (need not be unit; it is normalised).</param>
    /// <param name="maxDistance">Longest distance considered.</param>
    /// <param name="hit">The hit.</param>
    /// <param name="minFacing">Smallest dot(surface normal, -direction) a hit may have; 0 accepts any front face. A value like 0.5 is the
    /// "upward-facing only" filter when the ray points down: it rejects walls.</param>
    public bool TryRaycast(Vec3 origin, Vec3 direction, double maxDistance, out CollisionHit hit, double minFacing = 0.0) =>
        Raycast(origin, direction, maxDistance, minFacing, bvh: true, out hit);

    /// <summary>The same query by testing every triangle (reference for tests).</summary>
    public bool TryRaycastBruteForce(Vec3 origin, Vec3 direction, double maxDistance, out CollisionHit hit, double minFacing = 0.0) =>
        Raycast(origin, direction, maxDistance, minFacing, bvh: false, out hit);

    private bool Raycast(Vec3 origin, Vec3 direction, double maxDistance, double minFacing, bool bvh, out CollisionHit hit)
    {
        hit = default;
        Ensure();
        var d = direction.Normalized;
        if (_s.Length == 0 || d.SqrMagnitude == 0)
            return false;
        var best = maxDistance;
        var bestTri = -1;
        if (bvh)
        {
            var stack = new int[64];
            var sp = 0;
            stack[sp++] = 0;
            while (sp > 0)
            {
                var node = stack[--sp];
                if (!RayBox(origin, d, best, node, 0.0))
                    continue;
                if (_left[node] < 0)
                {
                    for (var i = _first[node]; i < _first[node] + _right[node]; i++)
                        TestRay(_order[i], origin, d, minFacing, ref best, ref bestTri);
                }
                else
                {
                    stack[sp++] = _left[node];
                    stack[sp++] = _right[node];
                }
            }
        }
        else
        {
            for (var i = 0; i < _s.Length; i++)
                TestRay(i, origin, d, minFacing, ref best, ref bestTri);
        }
        if (bestTri < 0)
            return false;
        hit = new CollisionHit(best, origin + d * best, Normal(bestTri), _s[bestTri]);
        return true;
    }

    private void TestRay(int tri, Vec3 o, Vec3 d, double minFacing, ref double best, ref int bestTri)
    {
        var n = tri * 3;
        var facing = -(_n[n] * d.X + _n[n + 1] * d.Y + _n[n + 2] * d.Z);
        if (!(facing > 0) || facing < minFacing)
            return;
        var t = tri * 9;
        double ax = _t[t], ay = _t[t + 1], az = _t[t + 2];
        double e1x = _t[t + 3] - ax, e1y = _t[t + 4] - ay, e1z = _t[t + 5] - az;
        double e2x = _t[t + 6] - ax, e2y = _t[t + 7] - ay, e2z = _t[t + 8] - az;
        // Moller-Trumbore.
        double px = d.Y * e2z - d.Z * e2y, py = d.Z * e2x - d.X * e2z, pz = d.X * e2y - d.Y * e2x;
        var det = e1x * px + e1y * py + e1z * pz;
        if (System.Math.Abs(det) < 1e-14)
            return;
        var inv = 1.0 / det;
        double tx = o.X - ax, ty = o.Y - ay, tz = o.Z - az;
        var u = (tx * px + ty * py + tz * pz) * inv;
        if (u < 0 || u > 1)
            return;
        double qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
        var v = (d.X * qx + d.Y * qy + d.Z * qz) * inv;
        if (v < 0 || u + v > 1)
            return;
        var dist = (e2x * qx + e2y * qy + e2z * qz) * inv;
        if (dist < 0 || dist >= best)
            return;
        // A ray that starts inside a shape finds only its back faces, which the facing test already rejected.
        best = dist;
        bestTri = tri;
    }

    private bool RayBox(Vec3 o, Vec3 d, double maxT, int node, double inflate)
    {
        var b = node * 6;
        var t0 = 0.0;
        var t1 = maxT;
        for (var k = 0; k < 3; k++)
        {
            var origin = k == 0 ? o.X : k == 1 ? o.Y : o.Z;
            var dir = k == 0 ? d.X : k == 1 ? d.Y : d.Z;
            var lo = _box[b + k] - inflate;
            var hi = _box[b + 3 + k] + inflate;
            if (System.Math.Abs(dir) < 1e-15)
            {
                if (origin < lo || origin > hi)
                    return false;
                continue;
            }
            var a = (lo - origin) / dir;
            var c = (hi - origin) / dir;
            if (a > c)
                (a, c) = (c, a);
            t0 = System.Math.Max(t0, a);
            t1 = System.Math.Min(t1, c);
            if (t0 > t1)
                return false;
        }
        return true;
    }

    private Vec3 Normal(int tri) => new(_n[tri * 3], _n[tri * 3 + 1], _n[tri * 3 + 2]);

    private Vec3 Vertex(int tri, int k) => new(_t[tri * 9 + k * 3], _t[tri * 9 + k * 3 + 1], _t[tri * 9 + k * 3 + 2]);

    // ---- Sphere sweep ---------------------------------------------------------------------------

    /// <summary>
    /// Sweeps a sphere from <paramref name="centre"/> along <paramref name="direction"/> and returns the first contact. Shapes the
    /// sphere overlaps at its start are ignored, as are triangles whose plane it starts behind.
    /// </summary>
    public bool TrySphereCast(Vec3 centre, double radius, Vec3 direction, double maxDistance, out CollisionHit hit) =>
        SphereCast(centre, radius, direction, maxDistance, bvh: true, out hit);

    private readonly List<int> _lastCastOverlapped = new();

    /// <summary>
    /// Plan 737: the shapes (indices into <see cref="Shapes"/>) the last sphere cast's sphere already overlapped at its start; the cast ignores them. A craft that has already
    /// reached a wall with its bounding sphere is such a case, and a narrow phase that waits for a cast hit would never see it. Valid until the next cast.
    /// </summary>
    public IReadOnlyList<int> LastCastOverlapped => _lastCastOverlapped;

    /// <summary>The same query by testing every triangle (reference for tests).</summary>
    public bool TrySphereCastBruteForce(Vec3 centre, double radius, Vec3 direction, double maxDistance, out CollisionHit hit) =>
        SphereCast(centre, radius, direction, maxDistance, bvh: false, out hit);

    private bool SphereCast(Vec3 c, double r, Vec3 direction, double maxDistance, bool bvh, out CollisionHit hit)
    {
        hit = default;
        Ensure();
        var d = direction.Normalized;
        if (_s.Length == 0 || d.SqrMagnitude == 0)
            return false;
        FindOverlapped(c, r, bvh);

        var best = maxDistance;
        var bestTri = -1;
        Vec3 bestPoint = default, bestNormal = default;
        if (bvh)
        {
            var stack = new int[64];
            var sp = 0;
            stack[sp++] = 0;
            while (sp > 0)
            {
                var node = stack[--sp];
                if (!RayBox(c, d, best, node, r))
                    continue;
                if (_left[node] < 0)
                {
                    for (var i = _first[node]; i < _first[node] + _right[node]; i++)
                        TestSweep(_order[i], c, r, d, ref best, ref bestTri, ref bestPoint, ref bestNormal);
                }
                else
                {
                    stack[sp++] = _left[node];
                    stack[sp++] = _right[node];
                }
            }
        }
        else
        {
            // The reference path tests every triangle; it only skips those whose box cannot meet the swept sphere's box, an exact rejection.
            var reach = maxDistance;
            double x0 = System.Math.Min(c.X, c.X + d.X * reach) - r, x1 = System.Math.Max(c.X, c.X + d.X * reach) + r;
            double y0 = System.Math.Min(c.Y, c.Y + d.Y * reach) - r, y1 = System.Math.Max(c.Y, c.Y + d.Y * reach) + r;
            double z0 = System.Math.Min(c.Z, c.Z + d.Z * reach) - r, z1 = System.Math.Max(c.Z, c.Z + d.Z * reach) + r;
            for (var i = 0; i < _s.Length; i++)
            {
                if (TriangleOutside(i, x0, y0, z0, x1, y1, z1))
                    continue;
                TestSweep(i, c, r, d, ref best, ref bestTri, ref bestPoint, ref bestNormal);
            }
        }
        _lastCastOverlapped.Clear();
        foreach (var s in _overlapList)
        {
            _overlapped[s] = false;
            _lastCastOverlapped.Add(s);
        }
        _overlapList.Clear();
        if (bestTri < 0)
            return false;
        hit = new CollisionHit(best, bestPoint, bestNormal, _s[bestTri]);
        return true;
    }

    private void FindOverlapped(Vec3 c, double r, bool bvh)
    {
        _overlapList.Clear();
        if (bvh)
        {
            var stack = new int[64];
            var sp = 0;
            stack[sp++] = 0;
            while (sp > 0)
            {
                var node = stack[--sp];
                var b = node * 6;
                if (c.X < _box[b] - r || c.X > _box[b + 3] + r || c.Y < _box[b + 1] - r || c.Y > _box[b + 4] + r
                    || c.Z < _box[b + 2] - r || c.Z > _box[b + 5] + r)
                    continue;
                if (_left[node] < 0)
                {
                    for (var i = _first[node]; i < _first[node] + _right[node]; i++)
                        MarkIfOverlapping(_order[i], c, r);
                }
                else
                {
                    stack[sp++] = _left[node];
                    stack[sp++] = _right[node];
                }
            }
        }
        else
        {
            for (var i = 0; i < _s.Length; i++)
            {
                if (!TriangleOutside(i, c.X - r, c.Y - r, c.Z - r, c.X + r, c.Y + r, c.Z + r))
                    MarkIfOverlapping(i, c, r);
            }
        }
    }

    private bool TriangleOutside(int tri, double x0, double y0, double z0, double x1, double y1, double z1)
    {
        var t = tri * 9;
        return System.Math.Max(_t[t], System.Math.Max(_t[t + 3], _t[t + 6])) < x0 || System.Math.Min(_t[t], System.Math.Min(_t[t + 3], _t[t + 6])) > x1
            || System.Math.Max(_t[t + 1], System.Math.Max(_t[t + 4], _t[t + 7])) < y0 || System.Math.Min(_t[t + 1], System.Math.Min(_t[t + 4], _t[t + 7])) > y1
            || System.Math.Max(_t[t + 2], System.Math.Max(_t[t + 5], _t[t + 8])) < z0 || System.Math.Min(_t[t + 2], System.Math.Min(_t[t + 5], _t[t + 8])) > z1;
    }

    private void MarkIfOverlapping(int tri, Vec3 c, double r)
    {
        var shape = _s[tri];
        if (_overlapped[shape])
            return;
        var p = ClosestPointOnTriangle(c, Vertex(tri, 0), Vertex(tri, 1), Vertex(tri, 2));
        if ((p - c).SqrMagnitude < r * r)
        {
            _overlapped[shape] = true;
            _overlapList.Add(shape);
        }
    }

    private void TestSweep(
        int tri, Vec3 c, double r, Vec3 d, ref double best, ref int bestTri, ref Vec3 bestPoint, ref Vec3 bestNormal)
    {
        if (_overlapped[_s[tri]])
            return;
        var n = Normal(tri);
        var a = Vertex(tri, 0);
        var b = Vertex(tri, 1);
        var cc = Vertex(tri, 2);
        var side = Vec3.Dot(n, c - a);
        if (side < 0)
            return;

        var found = false;
        var bt = best;
        Vec3 bp = default, bn = default;

        // Face: the sphere centre reaches the plane offset by r along the normal, over the triangle.
        var denom = Vec3.Dot(n, d);
        if (denom < 0)
        {
            var t = (r - side) / denom;
            if (t >= 0 && t < bt)
            {
                var onPlane = c + d * t - n * r;
                if (InsideTriangle(onPlane, a, b, cc))
                {
                    bt = t; bp = onPlane; bn = n; found = true;
                }
            }
        }

        // Edges: the centre meets the cylinder of radius r around each edge.
        for (var e = 0; e < 3; e++)
        {
            var p = e == 0 ? a : e == 1 ? b : cc;
            var q = e == 0 ? b : e == 1 ? cc : a;
            if (SweepEdge(c, r, d, p, q, bt, out var t, out var point, out var normal))
            {
                bt = t; bp = point; bn = normal; found = true;
            }
        }

        // Vertices: the centre meets the sphere of radius r around each vertex.
        for (var k = 0; k < 3; k++)
        {
            var v = k == 0 ? a : k == 1 ? b : cc;
            var w = c - v;
            var bq = Vec3.Dot(w, d);
            var cq = w.SqrMagnitude - r * r;
            if (cq <= 0)
                continue;
            var disc = bq * bq - cq;
            if (disc < 0)
                continue;
            var t = -bq - System.Math.Sqrt(disc);
            if (t >= 0 && t < bt)
            {
                var centreAt = c + d * t;
                var normal = (centreAt - v) / r;
                if (Vec3.Dot(normal, d) < 0)
                {
                    bt = t; bp = v; bn = normal; found = true;
                }
            }
        }

        if (found)
        {
            best = bt;
            bestTri = tri;
            bestPoint = bp;
            bestNormal = bn;
        }
    }

    private static bool SweepEdge(Vec3 c, double r, Vec3 d, Vec3 p, Vec3 q, double bound, out double t, out Vec3 point, out Vec3 normal)
    {
        t = 0; point = default; normal = default;
        var e = q - p;
        var len = e.Magnitude;
        if (!(len > 1e-12))
            return false;
        var u = e / len;
        var w = c - p;
        var dp = d - u * Vec3.Dot(d, u);
        var wp = w - u * Vec3.Dot(w, u);
        var a = dp.SqrMagnitude;
        if (a < 1e-18)
            return false;
        var b = Vec3.Dot(wp, dp);
        var cq = wp.SqrMagnitude - r * r;
        if (cq <= 0)
            return false;
        var disc = b * b - a * cq;
        if (disc < 0)
            return false;
        var hitT = (-b - System.Math.Sqrt(disc)) / a;
        if (hitT < 0 || hitT >= bound)
            return false;
        var centreAt = c + d * hitT;
        var along = Vec3.Dot(centreAt - p, u);
        if (along < 0 || along > len)
            return false;
        var onEdge = p + u * along;
        var nrm = (centreAt - onEdge) / r;
        if (Vec3.Dot(nrm, d) >= 0)
            return false;
        t = hitT; point = onEdge; normal = nrm;
        return true;
    }

    private static bool InsideTriangle(Vec3 p, Vec3 a, Vec3 b, Vec3 c)
    {
        // p lies in the triangle's plane: on the inner side of all three edges, whichever way the vertices run about the front face.
        var g = Vec3.Cross(b - a, c - a);
        var eps = -1e-12 * g.SqrMagnitude;
        return Vec3.Dot(Vec3.Cross(b - a, p - a), g) >= eps
            && Vec3.Dot(Vec3.Cross(c - b, p - b), g) >= eps
            && Vec3.Dot(Vec3.Cross(a - c, p - c), g) >= eps;
    }

    // ---- Closest point --------------------------------------------------------------------------

    /// <summary>The point on any triangle nearest to <paramref name="point"/>, within <paramref name="maxDistance"/>.</summary>
    public bool TryClosestPoint(Vec3 point, double maxDistance, out CollisionHit hit)
    {
        hit = default;
        Ensure();
        if (_s.Length == 0)
            return false;
        var best = maxDistance * maxDistance;
        var bestTri = -1;
        Vec3 bestPoint = default;
        var stack = new int[64];
        var sp = 0;
        stack[sp++] = 0;
        while (sp > 0)
        {
            var node = stack[--sp];
            var b = node * 6;
            var dx = System.Math.Max(System.Math.Max(_box[b] - point.X, 0), point.X - _box[b + 3]);
            var dy = System.Math.Max(System.Math.Max(_box[b + 1] - point.Y, 0), point.Y - _box[b + 4]);
            var dz = System.Math.Max(System.Math.Max(_box[b + 2] - point.Z, 0), point.Z - _box[b + 5]);
            if (dx * dx + dy * dy + dz * dz > best)
                continue;
            if (_left[node] < 0)
            {
                for (var i = _first[node]; i < _first[node] + _right[node]; i++)
                {
                    var tri = _order[i];
                    var p = ClosestPointOnTriangle(point, Vertex(tri, 0), Vertex(tri, 1), Vertex(tri, 2));
                    var dd = (p - point).SqrMagnitude;
                    if (dd <= best)
                    {
                        best = dd; bestTri = tri; bestPoint = p;
                    }
                }
            }
            else
            {
                stack[sp++] = _left[node];
                stack[sp++] = _right[node];
            }
        }
        if (bestTri < 0)
            return false;
        hit = new CollisionHit(System.Math.Sqrt(best), bestPoint, Normal(bestTri), _s[bestTri]);
        return true;
    }

    /// <summary>The point of triangle <c>abc</c> nearest to <paramref name="p"/> (Ericson, Real-Time Collision Detection 5.1.5).</summary>
    public static Vec3 ClosestPointOnTriangle(Vec3 p, Vec3 a, Vec3 b, Vec3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vec3.Dot(ab, ap);
        var d2 = Vec3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
            return a;
        var bp = p - b;
        var d3 = Vec3.Dot(ab, bp);
        var d4 = Vec3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3)
            return b;
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
            return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        var d5 = Vec3.Dot(ab, cp);
        var d6 = Vec3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6)
            return c;
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
            return a + ac * (d2 / (d2 - d6));
        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        var denom = 1.0 / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }
}
