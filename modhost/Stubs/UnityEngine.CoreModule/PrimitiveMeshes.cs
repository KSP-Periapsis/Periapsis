// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

// Plan 1765: the geometry the engine's built-in primitives carry (GameObject.CreatePrimitive), so a mod that builds a shape from them (KAS's pipe and cable
// segments are cylinders scaled and turned by their transform) has a mesh a head can draw. Unity's shapes, as the public script reference gives them [P]:
// a cube of side 1 centred on the origin; a cylinder of diameter 1 and height 2 along Y, centred; a sphere of diameter 1. The vertex counts are this
// stand-in's own [H]: the shape is the engine's, the tessellation is not.
namespace UnityEngine
{
    /// <summary>Plan 1765: builds the mesh of a built-in primitive. Shapes without a stand-in (capsule, plane, quad) get an empty mesh [H].</summary>
    public static class PrimitiveMeshes
    {
        private const int CylinderSegments = 16;
        private const int SphereSegments = 12;
        private const int SphereRings = 8;

        /// <summary>A new mesh of the primitive <paramref name="type"/>; a new one each call, so a mod that edits its mesh does not edit another's.</summary>
        public static Mesh Build(PrimitiveType type)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            switch (type)
            {
                case PrimitiveType.Cube:
                    BuildCube(verts, tris);
                    break;
                case PrimitiveType.Cylinder:
                    BuildCylinder(verts, tris);
                    break;
                case PrimitiveType.Sphere:
                    BuildSphere(verts, tris);
                    break;
            }
            // Normals and texture coordinates per vertex, as the engine's primitives carry them (a mod's mesh code indexes both by vertex).
            var normals = new Vector3[verts.Count];
            var uvs = new Vector2[verts.Count];
            for (var i = 0; i < verts.Count; i++)
            {
                normals[i] = NormalOf(type, verts, i);
                uvs[i] = TextureCoordinate(type, verts, i);
            }
            return new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray(), normals = normals, uv = uvs };
        }

        /// <summary>
        /// Plan 1773: the texture coordinate of vertex <paramref name="i"/>, as the engine's primitives lay them out [P]: a cube face spans 0 to 1 across each of
        /// its four corners; a cylinder's side wraps once around (u) and runs once along its height (v), so a texture tiles along a cable's length; a sphere
        /// goes once around and once from pole to pole; a cap is its position in the square. The vertex order is this stand-in's own (see the builders).
        /// </summary>
        private static Vector2 TextureCoordinate(PrimitiveType type, List<Vector3> v, int i)
        {
            switch (type)
            {
                case PrimitiveType.Cube:
                    switch (i % 4)
                    {
                        case 0: return new Vector2(0f, 0f);
                        case 1: return new Vector2(1f, 0f);
                        case 2: return new Vector2(1f, 1f);
                        default: return new Vector2(0f, 1f);
                    }
                case PrimitiveType.Cylinder:
                    // The side is a bottom and a top vertex for each of CylinderSegments + 1 rings; the caps follow.
                    if (i < 2 * (CylinderSegments + 1))
                        return new Vector2((i / 2) / (float)CylinderSegments, i % 2);
                    return new Vector2(v[i].x + 0.5f, v[i].z + 0.5f);
                case PrimitiveType.Sphere:
                    return new Vector2((i % (SphereSegments + 1)) / (float)SphereSegments, (i / (SphereSegments + 1)) / (float)SphereRings);
                default:
                    return new Vector2(v[i].x + 0.5f, v[i].y + 0.5f);
            }
        }

        /// <summary>The unit normal of vertex <paramref name="i"/>: a cube's face (its four corners are consecutive), a cylinder's cap or side, a sphere's radius.</summary>
        private static Vector3 NormalOf(PrimitiveType type, List<Vector3> v, int i)
        {
            switch (type)
            {
                case PrimitiveType.Cube:
                {
                    var first = i / 4 * 4;
                    var centre = (v[first] + v[first + 1] + v[first + 2] + v[first + 3]) * 0.25f;
                    return Unit(centre);
                }
                case PrimitiveType.Cylinder:
                    if (MathF.Abs(v[i].y) > 0.99f)
                        return new Vector3(0f, MathF.Sign(v[i].y), 0f);
                    return Unit(new Vector3(v[i].x, 0f, v[i].z));
                case PrimitiveType.Sphere:
                    return Unit(v[i]);
                default:
                    return Vector3.up;
            }
        }

        private static Vector3 Unit(Vector3 v)
        {
            var length = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
            return length > 1e-9f ? new Vector3(v.x / length, v.y / length, v.z / length) : Vector3.up;
        }

        private static void BuildCube(List<Vector3> v, List<int> t)
        {
            // Six faces, four corners each; each face is two triangles.
            Vector3[][] faces =
            {
                new[] { new Vector3(-.5f, -.5f, .5f), new Vector3(.5f, -.5f, .5f), new Vector3(.5f, .5f, .5f), new Vector3(-.5f, .5f, .5f) },
                new[] { new Vector3(.5f, -.5f, -.5f), new Vector3(-.5f, -.5f, -.5f), new Vector3(-.5f, .5f, -.5f), new Vector3(.5f, .5f, -.5f) },
                new[] { new Vector3(-.5f, -.5f, -.5f), new Vector3(-.5f, -.5f, .5f), new Vector3(-.5f, .5f, .5f), new Vector3(-.5f, .5f, -.5f) },
                new[] { new Vector3(.5f, -.5f, .5f), new Vector3(.5f, -.5f, -.5f), new Vector3(.5f, .5f, -.5f), new Vector3(.5f, .5f, .5f) },
                new[] { new Vector3(-.5f, .5f, .5f), new Vector3(.5f, .5f, .5f), new Vector3(.5f, .5f, -.5f), new Vector3(-.5f, .5f, -.5f) },
                new[] { new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, -.5f, -.5f), new Vector3(.5f, -.5f, .5f), new Vector3(-.5f, -.5f, .5f) },
            };
            foreach (var face in faces)
            {
                var at = v.Count;
                v.AddRange(face);
                t.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            }
        }

        private static void BuildCylinder(List<Vector3> v, List<int> t)
        {
            const float radius = 0.5f, half = 1f;
            // Side: a bottom and a top ring, then the quads between them.
            var side = v.Count;
            for (var i = 0; i <= CylinderSegments; i++)
            {
                var a = i * 2 * MathF.PI / CylinderSegments;
                var x = radius * MathF.Cos(a);
                var z = radius * MathF.Sin(a);
                v.Add(new Vector3(x, -half, z));
                v.Add(new Vector3(x, half, z));
            }
            for (var i = 0; i < CylinderSegments; i++)
            {
                var b0 = side + 2 * i;
                var t0 = b0 + 1;
                var b1 = b0 + 2;
                var t1 = b0 + 3;
                t.AddRange(new[] { b0, t0, b1, b1, t0, t1 });
            }
            // Caps: a fan around a centre on each end.
            AddCap(v, t, -half, false);
            AddCap(v, t, half, true);

            void AddCap(List<Vector3> vs, List<int> ts, float y, bool up)
            {
                var centre = vs.Count;
                vs.Add(new Vector3(0f, y, 0f));
                var ring = vs.Count;
                for (var i = 0; i <= CylinderSegments; i++)
                {
                    var a = i * 2 * MathF.PI / CylinderSegments;
                    vs.Add(new Vector3(radius * MathF.Cos(a), y, radius * MathF.Sin(a)));
                }
                for (var i = 0; i < CylinderSegments; i++)
                {
                    if (up)
                        ts.AddRange(new[] { centre, ring + i, ring + i + 1 });
                    else
                        ts.AddRange(new[] { centre, ring + i + 1, ring + i });
                }
            }
        }

        private static void BuildSphere(List<Vector3> v, List<int> t)
        {
            const float radius = 0.5f;
            var first = v.Count;
            for (var r = 0; r <= SphereRings; r++)
            {
                var phi = MathF.PI * r / SphereRings;
                for (var s = 0; s <= SphereSegments; s++)
                {
                    var theta = 2 * MathF.PI * s / SphereSegments;
                    v.Add(new Vector3(radius * MathF.Sin(phi) * MathF.Cos(theta), radius * MathF.Cos(phi), radius * MathF.Sin(phi) * MathF.Sin(theta)));
                }
            }
            var row = SphereSegments + 1;
            for (var r = 0; r < SphereRings; r++)
                for (var s = 0; s < SphereSegments; s++)
                {
                    var a = first + r * row + s;
                    var b = a + row;
                    t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }
    }
}
