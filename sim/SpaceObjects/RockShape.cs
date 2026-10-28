// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 688: the shape of an asteroid, made from its seed. The install's procedural base shapes (<c>prefabBaseURL</c> <c>Procedural/PA_*</c>) are not files in <c>GameData</c> (docs/41 §3.3),
/// so the shape is ours [H]: an icosphere pushed into an ellipsoid and roughened with two octaves of value noise, scaled so its farthest point is at radius 1 (the caller scales by the
/// class's radius). Pure and deterministic: the same seed gives the same vertices on every machine, so a head caches one mesh per seed.
/// </summary>
public static class RockShape
{
    /// <summary>Subdivision levels of the icosphere: 3 gives 642 vertices and 1,280 triangles, enough for a boulder or a mountain at the distances a craft meets one.</summary>
    public const int Subdivisions = 3;

    /// <summary>Vertex positions (unit scale, the farthest one at radius 1), outward normals, and triangles (counter-clockwise seen from outside).</summary>
    public sealed record Mesh(Vec3[] Positions, Vec3[] Normals, int[] Triangles);

    /// <summary>
    /// Plan 711: how a free rock of <paramref name="seed"/> is turned in the sim frame (fixed: a rock does not tumble). The head draws the mesh through it and <see cref="RockCollider"/> bakes it into the hull,
    /// so what is drawn and what is touched are the same shape.
    /// </summary>
    public static Quat Turn(int seed)
    {
        var tau = System.Math.PI * 2.0;
        var x = Quat.FromAxisAngle(Vec3.UnitX, SpaceObjectRules.Unit(seed, 0xB1UL) * tau);
        var y = Quat.FromAxisAngle(Vec3.UnitY, SpaceObjectRules.Unit(seed, 0xB2UL) * tau);
        var z = Quat.FromAxisAngle(Vec3.UnitZ, SpaceObjectRules.Unit(seed, 0xB3UL) * tau);
        return (z * y * x).Normalized;
    }

    /// <summary>The mesh for <paramref name="seed"/>.</summary>
    public static Mesh Build(int seed)
    {
        var (positions, triangles) = Icosphere(Subdivisions);
        // An ellipsoid with axes 0.65 to 1.0 of the longest, in a seeded order [H].
        var ax = 0.65 + 0.35 * SpaceObjectRules.Unit(seed, 0xA1UL);
        var ay = 0.65 + 0.35 * SpaceObjectRules.Unit(seed, 0xA2UL);
        var az = 0.65 + 0.35 * SpaceObjectRules.Unit(seed, 0xA3UL);
        var longest = System.Math.Max(ax, System.Math.Max(ay, az));
        ax /= longest;
        ay /= longest;
        az /= longest;

        var max = 0.0;
        var shaped = new Vec3[positions.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            var d = positions[i];
            var roughness = 1.0 + 0.20 * (Noise(seed, d * 1.7) - 0.5) * 2.0 + 0.09 * (Noise(seed + 7919, d * 4.1) - 0.5) * 2.0;
            var p = new Vec3(d.X * ax, d.Y * ay, d.Z * az) * roughness;
            shaped[i] = p;
            max = System.Math.Max(max, p.Magnitude);
        }
        for (var i = 0; i < shaped.Length; i++)
            shaped[i] = shaped[i] * (1.0 / max);

        var normals = new Vec3[shaped.Length];
        for (var t = 0; t < triangles.Length; t += 3)
        {
            var a = shaped[triangles[t]];
            var b = shaped[triangles[t + 1]];
            var c = shaped[triangles[t + 2]];
            var n = Vec3.Cross(b - a, c - a); // the area weights it
            normals[triangles[t]] += n;
            normals[triangles[t + 1]] += n;
            normals[triangles[t + 2]] += n;
        }
        for (var i = 0; i < normals.Length; i++)
            normals[i] = normals[i].SqrMagnitude > 0 ? normals[i].Normalized : shaped[i].Normalized;
        return new Mesh(shaped, normals, triangles);
    }

    private static (Vec3[] Positions, int[] Triangles) Icosphere(int subdivisions)
    {
        var t = (1.0 + System.Math.Sqrt(5.0)) / 2.0;
        var verts = new List<Vec3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < verts.Count; i++)
            verts[i] = verts[i].Normalized;
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (var s = 0; s < subdivisions; s++)
        {
            var cache = new Dictionary<long, int>();
            var next = new List<int>(faces.Count * 4);
            int Mid(int a, int b)
            {
                var key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out var found))
                    return found;
                verts.Add(((verts[a] + verts[b]) * 0.5).Normalized);
                return cache[key] = verts.Count - 1;
            }
            for (var f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = next;
        }
        return (verts.ToArray(), faces.ToArray());
    }

    /// <summary>3D value noise in [0,1]: a smooth blend of seeded values at the corners of the unit cell around <paramref name="p"/>.</summary>
    private static double Noise(int seed, Vec3 p)
    {
        var x0 = (long)System.Math.Floor(p.X);
        var y0 = (long)System.Math.Floor(p.Y);
        var z0 = (long)System.Math.Floor(p.Z);
        var fx = Fade(p.X - x0);
        var fy = Fade(p.Y - y0);
        var fz = Fade(p.Z - z0);
        double Corner(long dx, long dy, long dz) =>
            SpaceObjectRules.Unit(seed, unchecked((ulong)((x0 + dx) * 73856093L ^ (y0 + dy) * 19349663L ^ (z0 + dz) * 83492791L)));
        var c00 = Lerp(Corner(0, 0, 0), Corner(1, 0, 0), fx);
        var c10 = Lerp(Corner(0, 1, 0), Corner(1, 1, 0), fx);
        var c01 = Lerp(Corner(0, 0, 1), Corner(1, 0, 1), fx);
        var c11 = Lerp(Corner(0, 1, 1), Corner(1, 1, 1), fx);
        return Lerp(Lerp(c00, c10, fy), Lerp(c01, c11, fy), fz);
    }

    private static double Fade(double t) => t * t * (3.0 - 2.0 * t);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
