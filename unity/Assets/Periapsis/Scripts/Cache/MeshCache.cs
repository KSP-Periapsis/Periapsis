// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System.IO;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration.Cache
{
    /// <summary>
    /// Handles serialization and deserialization of Unity Mesh objects to binary cache files.
    /// </summary>
    public static class MeshCache
    {
        /// <summary>
        /// Saves a Unity Mesh to a binary cache file.
        /// </summary>
        public static bool SaveMesh(string cachePath, Mesh mesh)
        {
            if (mesh == null || string.IsNullOrEmpty(cachePath))
                return false;

            try
            {
                var dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                using var stream = new FileStream(cachePath, FileMode.Create);
                using var writer = new BinaryWriter(stream);

                // Write mesh name
                writer.Write(mesh.name ?? string.Empty);

                // Write vertices
                var vertices = mesh.vertices;
                writer.Write(vertices.Length);
                foreach (var v in vertices)
                {
                    writer.Write(v.x);
                    writer.Write(v.y);
                    writer.Write(v.z);
                }

                // Write normals
                var normals = mesh.normals;
                writer.Write(normals != null);
                if (normals != null)
                {
                    writer.Write(normals.Length);
                    foreach (var n in normals)
                    {
                        writer.Write(n.x);
                        writer.Write(n.y);
                        writer.Write(n.z);
                    }
                }

                // Write UVs
                var uvs = mesh.uv;
                writer.Write(uvs != null);
                if (uvs != null)
                {
                    writer.Write(uvs.Length);
                    foreach (var uv in uvs)
                    {
                        writer.Write(uv.x);
                        writer.Write(uv.y);
                    }
                }

                // Write triangles (all submeshes)
                writer.Write(mesh.subMeshCount);
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var tris = mesh.GetTriangles(i);
                    writer.Write(tris.Length);
                    foreach (var t in tris)
                        writer.Write(t);
                }

                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MeshCache] Failed to save mesh: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Loads a Unity Mesh from a binary cache file.
        /// </summary>
        public static Mesh LoadMesh(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return null;

            try
            {
                using var stream = new FileStream(cachePath, FileMode.Open);
                using var reader = new BinaryReader(stream);

                var mesh = new Mesh();

                // Read mesh name
                mesh.name = reader.ReadString();

                // Read vertices
                var vertexCount = reader.ReadInt32();
                var vertices = new Vector3[vertexCount];
                for (int i = 0; i < vertexCount; i++)
                {
                    vertices[i] = new Vector3(
                        reader.ReadSingle(),
                        reader.ReadSingle(),
                        reader.ReadSingle()
                    );
                }
                mesh.vertices = vertices;

                // Read normals
                var hasNormals = reader.ReadBoolean();
                if (hasNormals)
                {
                    var normalCount = reader.ReadInt32();
                    var normals = new Vector3[normalCount];
                    for (int i = 0; i < normalCount; i++)
                    {
                        normals[i] = new Vector3(
                            reader.ReadSingle(),
                            reader.ReadSingle(),
                            reader.ReadSingle()
                        );
                    }
                    mesh.normals = normals;
                }

                // Read UVs
                var hasUVs = reader.ReadBoolean();
                if (hasUVs)
                {
                    var uvCount = reader.ReadInt32();
                    var uvs = new Vector2[uvCount];
                    for (int i = 0; i < uvCount; i++)
                    {
                        uvs[i] = new Vector2(
                            reader.ReadSingle(),
                            reader.ReadSingle()
                        );
                    }
                    mesh.uv = uvs;
                }

                // Read triangles (all submeshes)
                var subMeshCount = reader.ReadInt32();
                mesh.subMeshCount = subMeshCount;
                for (int i = 0; i < subMeshCount; i++)
                {
                    var triCount = reader.ReadInt32();
                    var tris = new int[triCount];
                    for (int j = 0; j < triCount; j++)
                        tris[j] = reader.ReadInt32();
                    mesh.SetTriangles(tris, i);
                }

                // Plan 055: tangents are not cached; derive them as the uncached path does.
                if (mesh.uv != null && mesh.uv.Length > 0)
                    mesh.RecalculateTangents();

                mesh.RecalculateBounds();
                return mesh;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MeshCache] Failed to load mesh: {ex.Message}");
                return null;
            }
        }
    }
}
