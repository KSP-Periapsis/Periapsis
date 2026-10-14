// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Data.Model;

/// <summary>
/// Wavefront OBJ export for neutral <see cref="MeshData"/> (engine-agnostic; no Unity).
/// Faces are 1-based indices. Triangle lists only.
/// </summary>
public static class MeshObjExport
{
    /// <summary>Write a single mesh as OBJ text. Positions required; vn/vt when present.</summary>
    public static void Write(MeshData mesh, TextWriter writer, string? objectName = null)
    {
        Guard.ThrowIfNull(mesh);
        Guard.ThrowIfNull(writer);

        if (!string.IsNullOrEmpty(objectName))
            writer.WriteLine($"o {objectName}");

        var inv = CultureInfo.InvariantCulture;
        var vc = mesh.VertexCount;
        for (var i = 0; i < vc; i++)
        {
            var o = i * 3;
            writer.WriteLine(string.Format(inv, "v {0} {1} {2}",
                mesh.Positions[o], mesh.Positions[o + 1], mesh.Positions[o + 2]));
        }

        var hasVn = mesh.Normals is { Length: > 0 } && mesh.Normals.Length >= vc * 3;
        if (hasVn)
        {
            for (var i = 0; i < vc; i++)
            {
                var o = i * 3;
                writer.WriteLine(string.Format(inv, "vn {0} {1} {2}",
                    mesh.Normals![o], mesh.Normals[o + 1], mesh.Normals[o + 2]));
            }
        }

        var hasVt = mesh.Uv0 is { Length: > 0 } && mesh.Uv0.Length >= vc * 2;
        if (hasVt)
        {
            for (var i = 0; i < vc; i++)
            {
                var o = i * 2;
                writer.WriteLine(string.Format(inv, "vt {0} {1}",
                    mesh.Uv0![o], mesh.Uv0[o + 1]));
            }
        }

        foreach (var sm in mesh.Submeshes)
        {
            var idx = sm.Indices;
            for (var t = 0; t + 2 < idx.Length; t += 3)
            {
                // OBJ is 1-based
                var a = idx[t] + 1;
                var b = idx[t + 1] + 1;
                var c = idx[t + 2] + 1;
                if (hasVt && hasVn)
                    writer.WriteLine($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}");
                else if (hasVt)
                    writer.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
                else if (hasVn)
                    writer.WriteLine($"f {a}//{a} {b}//{b} {c}//{c}");
                else
                    writer.WriteLine($"f {a} {b} {c}");
            }
        }
    }

    public static string ToString(MeshData mesh, string? objectName = null)
    {
        var sb = new StringBuilder();
        using var sw = new StringWriter(sb, CultureInfo.InvariantCulture);
        Write(mesh, sw, objectName);
        return sb.ToString();
    }

    /// <summary>
    /// Write each mesh in the extract as <c>mesh_N.obj</c> under <paramref name="directory"/>.
    /// </summary>
    public static IReadOnlyList<string> WriteModel(ModelExtract extract, string directory)
    {
        Guard.ThrowIfNull(extract);
        Guard.ThrowIfNullOrEmpty(directory);
        Directory.CreateDirectory(directory);
        var paths = new List<string>(extract.Meshes.Count);
        for (var i = 0; i < extract.Meshes.Count; i++)
        {
            var name = $"mesh_{i}";
            var path = Path.Combine(directory, name + ".obj");
            using var w = new StreamWriter(path, false, new UTF8Encoding(false));
            Write(extract.Meshes[i], w, objectName: name);
            paths.Add(path);
        }

        return paths;
    }

    /// <summary>Count <c>v</c> / <c>f</c> lines in OBJ text (for tests).</summary>
    public static (int Vertices, int Faces) CountElements(string objText)
    {
        var v = 0;
        var f = 0;
        using var sr = new StringReader(objText);
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            var t = line.TrimStart();
            if (t.StartsWith("v ", StringComparison.Ordinal))
                v++;
            else if (t.StartsWith("f ", StringComparison.Ordinal))
                f++;
        }

        return (v, f);
    }
}
