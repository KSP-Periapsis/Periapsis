// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Periapsis.Data.Model;
using System.Collections.Generic;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Converts ModelExtract (from .mu files) to Unity Mesh.
    /// Handles vertex positions, normals, UVs, and multiple submeshes.
    /// </summary>
    public static class MeshConverter
    {
        /// <summary>
        /// Convert a ModelExtract to a Unity Mesh.
        /// Combines all meshes in the model into a single Unity mesh with multiple submeshes.
        /// </summary>
        public static Mesh ConvertToUnityMesh(ModelExtract model)
        {
            if (model == null || model.Meshes.Count == 0)
                return null;

            var mesh = new Mesh();
            mesh.name = model.ModelName ?? "PartModel";

            // Combine all meshes
            var allPositions = new List<Vector3>();
            var allNormals = new List<Vector3>();
            var allUvs = new List<Vector2>();
            var allSubmeshes = new List<int[]>();

            int vertexOffset = 0;

            foreach (var meshData in model.Meshes)
            {
                // Convert positions
                var positions = ConvertPositions(meshData.Positions);
                allPositions.AddRange(positions);

                // Convert normals (if present)
                if (meshData.Normals != null && meshData.Normals.Length > 0)
                {
                    var normals = ConvertNormals(meshData.Normals);
                    allNormals.AddRange(normals);
                }

                // Convert UVs (if present)
                if (meshData.Uv0 != null && meshData.Uv0.Length > 0)
                {
                    var uvs = ConvertUVs(meshData.Uv0);
                    allUvs.AddRange(uvs);
                }
                else
                {
                    // Add zero UVs for vertices without UVs to maintain array size match
                    for (int i = 0; i < meshData.VertexCount; i++)
                    {
                        allUvs.Add(Vector2.zero);
                    }
                }

                // Convert submeshes (adjust indices for vertex offset)
                foreach (var submesh in meshData.Submeshes)
                {
                    var indices = new int[submesh.Indices.Length];
                    for (int i = 0; i < submesh.Indices.Length; i++)
                    {
                        indices[i] = submesh.Indices[i] + vertexOffset;
                    }
                    allSubmeshes.Add(indices);
                }

                vertexOffset += meshData.VertexCount;
            }

            // Set mesh data
            mesh.SetVertices(allPositions);

            if (allNormals.Count > 0)
            {
                mesh.SetNormals(allNormals);
            }
            else
            {
                // Generate normals if not present
                mesh.RecalculateNormals();
            }

            if (allUvs.Count > 0)
            {
                mesh.SetUVs(0, allUvs);
            }

            // Set submeshes
            mesh.subMeshCount = allSubmeshes.Count;
            for (int i = 0; i < allSubmeshes.Count; i++)
            {
                mesh.SetTriangles(allSubmeshes[i], i);
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Convert float[] positions (xyz interleaved) to Vector3[].
        /// Note: .mu uses left-handed coordinates, Unity uses left-handed (no flip needed).
        /// </summary>
        private static Vector3[] ConvertPositions(float[] positions)
        {
            var count = positions.Length / 3;
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new Vector3(
                    positions[i * 3 + 0],
                    positions[i * 3 + 1],
                    positions[i * 3 + 2]
                );
            }
            return result;
        }

        /// <summary>
        /// Convert float[] normals (xyz interleaved) to Vector3[].
        /// </summary>
        private static Vector3[] ConvertNormals(float[] normals)
        {
            var count = normals.Length / 3;
            var result = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new Vector3(
                    normals[i * 3 + 0],
                    normals[i * 3 + 1],
                    normals[i * 3 + 2]
                ).normalized;
            }
            return result;
        }

        /// <summary>
        /// Convert float[] UVs (uv interleaved) to Vector2[].
        /// </summary>
        private static Vector2[] ConvertUVs(float[] uvs)
        {
            var count = uvs.Length / 2;
            var result = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new Vector2(
                    uvs[i * 2 + 0],
                    uvs[i * 2 + 1]
                );
            }
            return result;
        }
    }
}
