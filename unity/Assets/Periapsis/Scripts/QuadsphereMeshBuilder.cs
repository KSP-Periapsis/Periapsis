// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Data.Geometry;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Adapter from <see cref="Quadsphere"/>'s engine-agnostic <see cref="Quadsphere.MeshData"/>
    /// (plan 006 Milestone 2) to a <see cref="Mesh"/>. The generator itself lives in
    /// <c>Periapsis.Data</c> and must not reference UnityEngine — dependency direction is
    /// unity/ → data/, never the reverse — so the double→float narrowing and the Unity-specific
    /// mesh setup both belong here rather than there.
    ///
    /// The narrowing is safe by construction: this is a *display* mesh in Unity's small local
    /// space (BodyRenderer calls Generate with baseRadius 0.5 and then uniformly scales the
    /// transform), not simulation state. The double-precision discipline the rest of this codebase
    /// keeps for positions and orbits does not apply to a unit-ish sphere's vertex coordinates.
    /// </summary>
    public static class QuadsphereMeshBuilder
    {
        /// <summary>
        /// Build a Unity mesh from generated quadsphere data. Returns null for null/empty input.
        /// </summary>
        public static Mesh Build(Quadsphere.MeshData data)
        {
            if (data.Positions == null || data.Uvs == null || data.Triangles == null || data.Positions.Length == 0)
                return null;
            return Build(data.Positions, data.Uvs, data.Triangles, data.ElevationsMetres, "Quadsphere");
        }

        /// <summary>
        /// Build a Unity mesh from <see cref="LatLongSphere"/> data (plan 059 Block A).
        /// Uses the pre-computed analytic normals and tangents rather than recalculating them.
        /// No axis swap: the data is already in Unity's Y-up axes, like every other body mesh here.
        /// </summary>
        public static Mesh Build(LatLongSphere.MeshData data)
        {
            if (data.Positions == null || data.Uvs == null || data.Triangles == null || data.Positions.Length == 0)
                return null;

            var vertexCount = data.Positions.Length;
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var tangents = new Vector4[vertexCount];
            var uvs = new Vector2[vertexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                var p = data.Positions[i];
                vertices[i] = new Vector3((float)p.X, (float)p.Y, (float)p.Z);

                var n = data.Normals[i];
                normals[i] = new Vector3((float)n.X, (float)n.Y, (float)n.Z);

                var t = data.Tangents[i];
                // Analytic east tangent, w = 1 (same as TerrainQuadtreeRenderer).
                tangents[i] = new Vector4((float)t.X, (float)t.Y, (float)t.Z, 1f);

                uvs[i] = new Vector2((float)data.Uvs[i].U, (float)data.Uvs[i].V);
            }

            var mesh = new Mesh { name = "LatLongSphere" };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = data.Triangles;
            mesh.RecalculateBounds();

            return mesh;
        }

        /// <summary>Upload a shared-vert surface patch (plan 014). Same channels as the globe.</summary>
        public static Mesh Build(SurfacePatch.MeshData data)
        {
            if (data.Positions == null || data.Uvs == null || data.Triangles == null || data.Positions.Length == 0)
                return null;
            return Build(data.Positions, data.Uvs, data.Triangles, data.ElevationsMetres, "SurfacePatch");
        }

        private static Mesh Build(Vec3d[] positions, (double U, double V)[] sourceUvs, int[] triangles,
            double[] elevationsMetres, string meshName)
        {
            if (positions == null || sourceUvs == null || triangles == null || positions.Length == 0)
                return null;

            var vertices = new Vector3[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var p = positions[i];
                vertices[i] = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
            }

            var uvs = new Vector2[sourceUvs.Length];
            for (int i = 0; i < sourceUvs.Length; i++)
            {
                var uv = sourceUvs[i];
                uvs[i] = new Vector2((float)uv.U, (float)uv.V);
            }

            // Plan 009 Block F: narrow elevations (double[]) to Vector2[] (elevation in .x, 0 in .y)
            // for the second UV channel. This carries the raw, un-exaggerated elevation value to the
            // shader so terrain-colour and water-surface shading can read it per-vertex.
            var uv2s = new Vector2[elevationsMetres.Length];
            for (int i = 0; i < elevationsMetres.Length; i++)
            {
                uv2s[i] = new Vector2((float)elevationsMetres[i], 0f);
            }

            // Radial (position-normalized) rather than Mesh.RecalculateNormals(). Quadsphere
            // shares no vertices at all (see its class remarks — every triangle carries its own
            // three, so the seam-wrapped equirectangular UVs stay correct), and normal-averaging
            // only ever averages across triangles that share a vertex *index* — with none shared,
            // RecalculateNormals() would give every triangle its own flat face normal, i.e.
            // visibly faceted shading rather than a smooth sphere, and no subdivision count fixes
            // that, only shrinks the facets. The radial direction is the correct smooth normal for
            // an undisplaced sphere and a good approximation for one with the small elevation
            // perturbations plan 006 §4 describes (a fraction of a percent of body radius) —
            // fine-grained slope shading is deliberately not this mesh's job: Milestone 1's
            // height-gradient normal perturbation in BodyLOD.shader already layers that on top, on
            // any mesh, which is exactly why it was built before real displacement existed at all.
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                normals[i] = vertices[i].normalized;

            var mesh = new Mesh { name = meshName };

            // Must be set BEFORE assigning vertices. Quadsphere's fully-unshared vertices put the
            // count at 6 × subdivisions² × 2 × 3: 36,864 at subdivisions=32, 147,456 at 64. Unity's
            // default 16-bit index format caps at 65,536 and would silently corrupt the mesh above
            // that.
            mesh.indexFormat = IndexFormat.UInt32;

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.normals = normals;
            mesh.triangles = triangles;

            // BodyLOD.shader's appdata declares a TANGENT channel, used to build the TBN matrix
            // for both the scaled-space normal map (plan 005) and the height-gradient normal
            // (plan 006 M1) — leaving tangents unset would leave that matrix degenerate and break
            // normal mapping on every body that gets this mesh. RecalculateTangents derives them
            // from positions/UVs consistent with the smooth normals set above, rather than from
            // flat per-triangle ones — the same faceting concern applies to tangents as to normals,
            // and this fixes both the same way.
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            return mesh;
        }
    }
}
