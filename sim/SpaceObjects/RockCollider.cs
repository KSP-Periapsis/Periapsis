// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 711 (docs/41 §8): what a craft touches of a free asteroid. The convex hull of the drawn mesh (<see cref="RockShape"/>, turned as the head draws it, <see cref="RockShape.Turn"/>), at unit scale
/// about the rock's centre, built once per seed and kept. A craft part's box is tested against its face planes (separating axes: the hull's face normals and the box's three axes; the edge-edge axes are
/// left out, where the hull's neighbouring faces differ by a few degrees they add nothing a face normal does not give). Replaces the sphere of the class's radius (plan 697), which stood the craft off a
/// flattened rock by up to a third of its radius.
/// </summary>
public sealed class RockCollider
{
    private static readonly ConcurrentDictionary<int, RockCollider> Cache = new();

    /// <summary>Outward unit normals of the hull's faces (unit-scale rock).</summary>
    public Vec3[] Normals { get; }

    /// <summary>Plane offsets: <c>Normals[i] . x &lt;= Offsets[i]</c> inside, at unit scale.</summary>
    public double[] Offsets { get; }

    /// <summary>The hull's vertices at unit scale.</summary>
    public Vec3[] Vertices { get; }

    private RockCollider(Vec3[] normals, double[] offsets, Vec3[] vertices)
    {
        Normals = normals;
        Offsets = offsets;
        Vertices = vertices;
    }

    /// <summary>The collider of the rock whose shape is made from <paramref name="seed"/>; built on first use.</summary>
    public static RockCollider For(int seed) => Cache.GetOrAdd(seed, Build);

    /// <summary>The hull of the turned mesh of <paramref name="seed"/>.</summary>
    public static RockCollider Build(int seed)
    {
        var mesh = RockShape.Build(seed);
        var turn = RockShape.Turn(seed);
        var points = new Vec3[mesh.Positions.Length];
        for (var i = 0; i < points.Length; i++)
            points[i] = turn.Rotate(mesh.Positions[i]);
        return FromPoints(points);
    }

    /// <summary>The convex hull of <paramref name="points"/> (about the origin, which must lie inside it).</summary>
    public static RockCollider FromPoints(Vec3[] points)
    {
        var faces = Hull(points);
        var normals = new List<Vec3>();
        var offsets = new List<double>();
        var used = new SortedSet<int>();
        foreach (var f in faces)
        {
            // Faces of one plane (the hull of a sphere-like mesh has few) keep one entry each; near-duplicates are dropped.
            var dup = false;
            for (var k = 0; k < normals.Count && !dup; k++)
                dup = Vec3.Dot(normals[k], f.Normal) > 1.0 - 1e-9 && System.Math.Abs(offsets[k] - f.Offset) < 1e-9;
            if (dup)
                continue;
            normals.Add(f.Normal);
            offsets.Add(f.Offset);
            used.Add(f.A);
            used.Add(f.B);
            used.Add(f.C);
        }
        var vertices = new Vec3[used.Count];
        var n = 0;
        foreach (var i in used)
            vertices[n++] = points[i];
        return new RockCollider(normals.ToArray(), offsets.ToArray(), vertices);
    }

    /// <summary>The hull's radius along unit direction <paramref name="u"/> (about the rock's centre, unit scale).</summary>
    public double RadiusAlong(Vec3 u)
    {
        var best = double.MaxValue;
        for (var i = 0; i < Normals.Length; i++)
        {
            var c = Vec3.Dot(Normals[i], u);
            if (c > 1e-12)
                best = System.Math.Min(best, Offsets[i] / c);
        }
        return best;
    }

    /// <summary>
    /// A box (<paramref name="box"/>, centre relative to the rock's centre) against the rock scaled by <paramref name="scale"/> metres. True with the depth and the unit normal from the rock to the box:
    /// moving the box by <c>normal * depth</c> separates them.
    /// </summary>
    public bool TryBox(in OrientedBox box, double scale, out double depth, out Vec3 normal)
    {
        depth = 0;
        normal = Vec3.Zero;
        var c = box.Centre;
        var ax = box.AxisX;
        var ay = box.AxisY;
        var az = box.AxisZ;
        var hx = box.HalfExtents.X;
        var hy = box.HalfExtents.Y;
        var hz = box.HalfExtents.Z;
        var best = double.MaxValue;
        var bestNormal = Vec3.Zero;
        for (var i = 0; i < Normals.Length; i++)
        {
            var n = Normals[i];
            var r = hx * System.Math.Abs(Vec3.Dot(ax, n)) + hy * System.Math.Abs(Vec3.Dot(ay, n)) + hz * System.Math.Abs(Vec3.Dot(az, n));
            var pen = Offsets[i] * scale - (Vec3.Dot(c, n) - r);
            if (pen <= 0)
                return false;
            if (pen < best)
            {
                best = pen;
                bestNormal = n;
            }
        }
        for (var k = 0; k < 3; k++)
        {
            var axis = k == 0 ? ax : k == 1 ? ay : az;
            var half = k == 0 ? hx : k == 1 ? hy : hz;
            var lo = double.MaxValue;
            var hi = double.MinValue;
            for (var v = 0; v < Vertices.Length; v++)
            {
                var s = Vec3.Dot(Vertices[v], axis);
                if (s < lo)
                    lo = s;
                if (s > hi)
                    hi = s;
            }
            var centre = Vec3.Dot(c, axis);
            var up = hi * scale - (centre - half); // the rock reaches past the box's lower face by this
            var down = centre + half - lo * scale;
            if (up <= 0 || down <= 0)
                return false;
            if (up < best)
            {
                best = up;
                bestNormal = axis;
            }
            if (down < best)
            {
                best = down;
                bestNormal = axis * -1.0;
            }
        }
        depth = best;
        normal = bestNormal;
        return true;
    }

    // ---- incremental convex hull ----

    private readonly record struct HullFace(int A, int B, int C, Vec3 Normal, double Offset);

    private static List<HullFace> Hull(Vec3[] p)
    {
        const double eps = 1e-10;
        // A tetrahedron from extreme points.
        int i0 = 0, i1 = 0;
        for (var i = 1; i < p.Length; i++)
        {
            if (p[i].X < p[i0].X)
                i0 = i;
            if (p[i].X > p[i1].X)
                i1 = i;
        }
        var i2 = -1;
        var far = -1.0;
        for (var i = 0; i < p.Length; i++)
        {
            var d = Vec3.Cross(p[i1] - p[i0], p[i] - p[i0]).Magnitude;
            if (d > far)
            {
                far = d;
                i2 = i;
            }
        }
        var i3 = -1;
        far = -1.0;
        var nrm = Vec3.Cross(p[i1] - p[i0], p[i2] - p[i0]).Normalized;
        for (var i = 0; i < p.Length; i++)
        {
            var d = System.Math.Abs(Vec3.Dot(p[i] - p[i0], nrm));
            if (d > far)
            {
                far = d;
                i3 = i;
            }
        }
        var inside = (p[i0] + p[i1] + p[i2] + p[i3]) * 0.25;
        var faces = new List<HullFace>();
        HullFace Make(int a, int b, int c)
        {
            var n = Vec3.Cross(p[b] - p[a], p[c] - p[a]).Normalized;
            var o = Vec3.Dot(n, p[a]);
            if (Vec3.Dot(n, inside) - o > 0)
                return new HullFace(a, c, b, n * -1.0, -o);
            return new HullFace(a, b, c, n, o);
        }
        faces.Add(Make(i0, i1, i2));
        faces.Add(Make(i0, i1, i3));
        faces.Add(Make(i0, i2, i3));
        faces.Add(Make(i1, i2, i3));
        for (var i = 0; i < p.Length; i++)
        {
            if (i == i0 || i == i1 || i == i2 || i == i3)
                continue;
            var visible = new List<int>();
            for (var f = 0; f < faces.Count; f++)
                if (Vec3.Dot(faces[f].Normal, p[i]) - faces[f].Offset > eps)
                    visible.Add(f);
            if (visible.Count == 0)
                continue;
            var edges = new Dictionary<(int, int), int>();
            foreach (var f in visible)
            {
                var face = faces[f];
                Count(edges, face.A, face.B);
                Count(edges, face.B, face.C);
                Count(edges, face.C, face.A);
            }
            var keep = new List<HullFace>(faces.Count);
            var gone = new HashSet<int>(visible);
            for (var f = 0; f < faces.Count; f++)
                if (!gone.Contains(f))
                    keep.Add(faces[f]);
            foreach (var (edge, _) in edges)
            {
                // A horizon edge is one whose reverse is not also in a visible face.
                if (edges.ContainsKey((edge.Item2, edge.Item1)))
                    continue;
                var a = edge.Item1;
                var b = edge.Item2;
                var n = Vec3.Cross(p[b] - p[a], p[i] - p[a]);
                if (n.SqrMagnitude < 1e-24)
                    continue;
                n = n.Normalized;
                var o = Vec3.Dot(n, p[a]);
                keep.Add(new HullFace(a, b, i, n, o));
            }
            faces = keep;
        }
        return faces;
    }

    private static void Count(Dictionary<(int, int), int> edges, int a, int b) => edges[(a, b)] = 1;
}
