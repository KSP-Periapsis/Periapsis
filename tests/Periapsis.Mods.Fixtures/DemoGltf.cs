// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Mods.Fixtures;

/// <summary>A glTF 2.0 file made in code (plan 288): a 1 m cube with flat normals and one material, the buffer embedded as base64. Nothing of the install.</summary>
public static class DemoGltf
{
    public const int VertexCount = 24;
    public const int IndexCount = 36;

    public static string CubeJson()
    {
        // Six faces, each 4 vertices (position + normal), two triangles.
        var normals = new (float X, float Y, float Z)[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        var positions = new List<float>();
        var norms = new List<float>();
        var indices = new List<ushort>();
        foreach (var (nx, ny, nz) in normals)
        {
            // Two axes spanning the face.
            var (ux, uy, uz) = nx != 0 ? (0f, 1f, 0f) : (1f, 0f, 0f);
            // v = n x u, so that u x v = n and the triangles wind counter-clockwise seen from outside.
            var (vx, vy, vz) = (ny * uz - nz * uy, nz * ux - nx * uz, nx * uy - ny * ux);
            var baseIndex = (ushort)(positions.Count / 3);
            foreach (var (a, b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                positions.Add(0.5f * (nx + a * ux + b * vx));
                positions.Add(0.5f * (ny + a * uy + b * vy));
                positions.Add(0.5f * (nz + a * uz + b * vz));
                norms.Add(nx);
                norms.Add(ny);
                norms.Add(nz);
            }
            indices.AddRange(new[] { baseIndex, (ushort)(baseIndex + 1), (ushort)(baseIndex + 2), baseIndex, (ushort)(baseIndex + 2), (ushort)(baseIndex + 3) });
        }

        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
        {
            foreach (var f in positions)
                w.Write(f);
            foreach (var f in norms)
                w.Write(f);
            foreach (var i in indices)
                w.Write(i);
        }
        var bytes = ms.ToArray();
        var posBytes = positions.Count * 4;
        var normBytes = norms.Count * 4;
        var idxBytes = indices.Count * 2;
        var uri = "data:application/octet-stream;base64," + Convert.ToBase64String(bytes);
        string Inv(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        return "{\n"
            + "\"asset\":{\"version\":\"2.0\",\"generator\":\"Periapsis.Mods.Fixtures\"},\n"
            + "\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\n"
            + "\"nodes\":[{\"mesh\":0,\"name\":\"DemoPart\"}],\n"
            + "\"meshes\":[{\"name\":\"DemoCube\",\"primitives\":[{\"attributes\":{\"POSITION\":0,\"NORMAL\":1},\"indices\":2,\"material\":0}]}],\n"
            + "\"materials\":[{\"name\":\"DemoMaterial\",\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.2,0.4,0.9,1.0],\"metallicFactor\":0.0}}],\n"
            + "\"accessors\":[\n"
            + "{\"bufferView\":0,\"componentType\":5126,\"count\":" + VertexCount + ",\"type\":\"VEC3\",\"min\":[" + Inv(-0.5f) + "," + Inv(-0.5f) + "," + Inv(-0.5f) + "],\"max\":[" + Inv(0.5f) + "," + Inv(0.5f) + "," + Inv(0.5f) + "]},\n"
            + "{\"bufferView\":1,\"componentType\":5126,\"count\":" + VertexCount + ",\"type\":\"VEC3\"},\n"
            + "{\"bufferView\":2,\"componentType\":5123,\"count\":" + IndexCount + ",\"type\":\"SCALAR\"}],\n"
            + "\"bufferViews\":[\n"
            + "{\"buffer\":0,\"byteOffset\":0,\"byteLength\":" + posBytes + ",\"target\":34962},\n"
            + "{\"buffer\":0,\"byteOffset\":" + posBytes + ",\"byteLength\":" + normBytes + ",\"target\":34962},\n"
            + "{\"buffer\":0,\"byteOffset\":" + (posBytes + normBytes) + ",\"byteLength\":" + idxBytes + ",\"target\":34963}],\n"
            + "\"buffers\":[{\"byteLength\":" + bytes.Length + ",\"uri\":\"" + uri + "\"}]\n"
            + "}\n";
    }
}
