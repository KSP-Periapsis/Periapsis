// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 766: a parachute's shroud lines drawn so every antialiasing setting covers them. The model stores each line as a long quad a few hundredths of a unit wide, a
/// few hundredths of a pixel at a distance, and a triangle that thin covers no sample of a pixel centre (no antialiasing) or one or two samples of a pixel (MSAA), so the
/// lines drew as dashes. <see cref="Apply"/> takes those quads out of the canopy mesh and rebuilds each as a camera-facing ribbon (two vertices at each end: the end's centre,
/// the direction along the line in <c>NORMAL</c>, the side in <c>UV2.x</c>, the line's own half width as a model-space vector in <c>CUSTOM0</c>) that the shader widens to
/// at least <see cref="MinWidthPixels"/> with a soft alpha edge, so the line is a smooth one whatever the multisampling and the upscaler do. Built once per mesh (cached), no per-frame work beyond the
/// vertex shader.
/// </summary>
public static class ChuteCords
{
    /// <summary>A triangle whose area over its longest edge squared is under this is a line's half (the canopy's dome triangles are above 0.07, the lines under 0.006).</summary>
    public const double ThinAspect = 0.02;

    /// <summary>The narrowest a line is drawn, in pixels across.</summary>
    public const float MinWidthPixels = 1.0f;

    private static readonly ConditionalWeakTable<Mesh, Result> Cache = new();
    private static Shader? _shader;

    private sealed class Result
    {
        public ArrayMesh? Mesh;
    }

    /// <summary>The number of line quads the last <see cref="Apply"/> that built a mesh found (the harness and the test read it).</summary>
    public static int LastQuadCount { get; private set; }

    /// <summary>Replaces the mesh of every mesh node under <paramref name="root"/> that holds line quads with the same mesh with the lines as ribbons.</summary>
    /// <returns>The number of line quads now drawn as ribbons on this call's nodes.</returns>
    public static int Apply(Node root)
    {
        // PERIAPSIS_CHUTE_CORDS=off draws the lines as the model's own thin quads (the before pictures of plan 766).
        if (string.Equals(System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_CORDS"), "off", StringComparison.OrdinalIgnoreCase))
            return 0;
        var total = 0;
        foreach (var node in Descendants(root))
        {
            if (node is not MeshInstance3D instance || instance.Mesh is not ArrayMesh source)
                continue;
            var result = Cache.GetValue(source, s => new Result { Mesh = Rebuild((ArrayMesh)s) });
            if (result.Mesh is null)
                continue;
            instance.Mesh = result.Mesh;
            total += result.Mesh.GetSurfaceCount() > 1 ? CordCount(result.Mesh) : 0;
        }
        return total;
    }

    private static IEnumerable<Node> Descendants(Node root)
    {
        yield return root;
        foreach (var child in root.GetChildren())
            foreach (var node in Descendants(child))
                yield return node;
    }

    private static int CordCount(ArrayMesh mesh)
    {
        var count = 0;
        for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            if (mesh.SurfaceGetMaterial(s) is ShaderMaterial)
                count += mesh.SurfaceGetArrayLen(s) / 4;
        return count;
    }

    /// <summary>The mesh with its line quads rebuilt as ribbons, or null when it holds none.</summary>
    internal static ArrayMesh? Rebuild(ArrayMesh source)
    {
        var result = new ArrayMesh();
        var any = false;
        for (var s = 0; s < source.GetSurfaceCount(); s++)
        {
            var arrays = source.SurfaceGetArrays(s);
            var material = source.SurfaceGetMaterial(s);
            if (source.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles
                || arrays[(int)Mesh.ArrayType.Vertex].VariantType == Variant.Type.Nil
                || arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil)
            {
                AddAsIs(result, arrays, material);
                continue;
            }
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            var quads = FindQuads(positions, uvs, indices, out var keep);
            if (quads.Count == 0)
            {
                AddAsIs(result, arrays, material);
                continue;
            }
            any = true;
            LastQuadCount = quads.Count;
            // The surface without the line triangles.
            var rest = new Godot.Collections.Array();
            rest.Resize((int)Mesh.ArrayType.Max);
            for (var a = 0; a < (int)Mesh.ArrayType.Max; a++)
                rest[a] = arrays[a];
            rest[(int)Mesh.ArrayType.Index] = keep.ToArray();
            AddAsIs(result, rest, material);

            // The lines.
            var cordArrays = new Godot.Collections.Array();
            cordArrays.Resize((int)Mesh.ArrayType.Max);
            var vertex = new Vector3[quads.Count * 4];
            var direction = new Vector3[quads.Count * 4];
            var side = new Vector2[quads.Count * 4];
            var halfWidth = new float[quads.Count * 12];
            var uv = new Vector2[quads.Count * 4];
            var index = new int[quads.Count * 6];
            for (var q = 0; q < quads.Count; q++)
            {
                var quad = quads[q];
                var (c0, c1) = (quad.C0, quad.C1);
                var along = (c1 - c0).Normalized();
                var o = q * 4;
                vertex[o] = c0; vertex[o + 1] = c0; vertex[o + 2] = c1; vertex[o + 3] = c1;
                uv[o] = uv[o + 1] = quad.Uv0;
                uv[o + 2] = uv[o + 3] = quad.Uv1;
                for (var k = 0; k < 4; k++)
                {
                    direction[o + k] = along;
                    side[o + k] = new Vector2(k % 2 == 0 ? -1f : 1f, 0f);
                    // Tangent: the line's own half width as the model stores it (the offset from the end's centre to its first corner), for the shader to measure on screen.
                    var half = k < 2 ? quad.Half0 : quad.Half1;
                    half -= along * half.Dot(along);
                    halfWidth[(o + k) * 3] = (float)half.X;
                    halfWidth[(o + k) * 3 + 1] = (float)half.Y;
                    halfWidth[(o + k) * 3 + 2] = (float)half.Z;
                }
                var i = q * 6;
                index[i] = o; index[i + 1] = o + 1; index[i + 2] = o + 2;
                index[i + 3] = o + 1; index[i + 4] = o + 3; index[i + 5] = o + 2;
            }
            cordArrays[(int)Mesh.ArrayType.Vertex] = vertex;
            cordArrays[(int)Mesh.ArrayType.Normal] = direction;
            cordArrays[(int)Mesh.ArrayType.TexUV] = uv;
            cordArrays[(int)Mesh.ArrayType.Custom0] = halfWidth;
            cordArrays[(int)Mesh.ArrayType.TexUV2] = side;
            cordArrays[(int)Mesh.ArrayType.Index] = index;
            // CUSTOM0 holds the half width (three floats); NORMAL and TANGENT are stored as unit directions and would lose its length.
            var custom0 = (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, cordArrays, null, null, custom0);
            result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, MaterialFor(material as StandardMaterial3D));
        }
        if (!any)
            return null;
        // The vertex shader widens a line by a few pixels at most; the culling box needs no more than a little room.
        result.CustomAabb = result.GetAabb().Grow(0.5f);
        return result;
    }

    private static void AddAsIs(ArrayMesh target, Godot.Collections.Array arrays, Material? material)
    {
        target.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (material is not null)
            target.SurfaceSetMaterial(target.GetSurfaceCount() - 1, material);
    }

    private readonly record struct Quad(Vector3 C0, Vector3 C1, Vector3 Half0, Vector3 Half1, Vector2 Uv0, Vector2 Uv1);

    private static List<Quad> FindQuads(Vector3[] positions, Vector2[]? uvs, int[] indices, out List<int> keep)
    {
        keep = new List<int>(indices.Length);
        var triangleCount = indices.Length / 3;
        var thin = new bool[triangleCount];
        for (var t = 0; t < triangleCount; t++)
        {
            var a = positions[indices[t * 3]];
            var b = positions[indices[t * 3 + 1]];
            var c = positions[indices[t * 3 + 2]];
            var area = (b - a).Cross(c - a).Length() * 0.5f;
            var longest = Mathf.Max((b - a).LengthSquared(), Mathf.Max((c - b).LengthSquared(), (a - c).LengthSquared()));
            thin[t] = longest > 1e-12f && area / longest < ThinAspect;
        }

        // Two thin triangles that share an edge (two corners at the same place) are the two halves of one line.
        var byEdge = new Dictionary<(Vector3I, Vector3I), List<int>>();
        for (var t = 0; t < triangleCount; t++)
        {
            if (!thin[t])
                continue;
            for (var e = 0; e < 3; e++)
            {
                var p = Key(positions[indices[t * 3 + e]]);
                var q = Key(positions[indices[t * 3 + (e + 1) % 3]]);
                var edge = Less(p, q) ? (p, q) : (q, p);
                if (!byEdge.TryGetValue(edge, out var list))
                    byEdge[edge] = list = new List<int>(2);
                list.Add(t);
            }
        }

        var used = new bool[triangleCount];
        var quads = new List<Quad>();
        for (var t = 0; t < triangleCount; t++)
        {
            if (!thin[t] || used[t])
                continue;
            var partner = -1;
            for (var e = 0; e < 3 && partner < 0; e++)
            {
                var p = Key(positions[indices[t * 3 + e]]);
                var q = Key(positions[indices[t * 3 + (e + 1) % 3]]);
                var edge = Less(p, q) ? (p, q) : (q, p);
                foreach (var other in byEdge[edge])
                {
                    if (other != t && !used[other])
                    {
                        partner = other;
                        break;
                    }
                }
            }
            if (partner < 0)
                continue;
            if (TryQuad(positions, uvs, indices, t, partner) is { } quad)
            {
                used[t] = used[partner] = true;
                quads.Add(quad);
            }
        }

        for (var t = 0; t < triangleCount; t++)
        {
            if (used[t])
                continue;
            keep.Add(indices[t * 3]);
            keep.Add(indices[t * 3 + 1]);
            keep.Add(indices[t * 3 + 2]);
        }
        return quads;
    }

    /// <summary>The four corners of two triangles that share an edge, paired into the line's two end edges (the pairing with the shortest edges), or null.</summary>
    private static Quad? TryQuad(Vector3[] positions, Vector2[]? uvs, int[] indices, int first, int second)
    {
        var corners = new List<int>(4);
        foreach (var t in new[] { first, second })
        {
            for (var e = 0; e < 3; e++)
            {
                var i = indices[t * 3 + e];
                var found = false;
                foreach (var c in corners)
                    if (Key(positions[c]) == Key(positions[i]))
                        found = true;
                if (!found)
                    corners.Add(i);
            }
        }
        if (corners.Count != 4)
            return null;
        var p = new Vector3[4];
        for (var k = 0; k < 4; k++)
            p[k] = positions[corners[k]];

        // The three ways to pair four corners into two edges; the end edges are the pairing of the shortest total.
        var pairings = new[] { (0, 1, 2, 3), (0, 2, 1, 3), (0, 3, 1, 2) };
        var best = pairings[0];
        var bestLength = double.MaxValue;
        foreach (var pairing in pairings)
        {
            var length = (p[pairing.Item1] - p[pairing.Item2]).Length() + (p[pairing.Item3] - p[pairing.Item4]).Length();
            if (length < bestLength)
            {
                bestLength = length;
                best = pairing;
            }
        }
        var (a0, a1, b0, b1) = best;
        var centre0 = (p[a0] + p[a1]) * 0.5f;
        var centre1 = (p[b0] + p[b1]) * 0.5f;
        if ((centre1 - centre0).LengthSquared() < 1e-12f)
            return null;
        Vector2 Uv(int a, int b) => uvs is null ? Vector2.Zero : (uvs[corners[a]] + uvs[corners[b]]) * 0.5f;
        return new Quad(centre0, centre1, (p[a1] - p[a0]) * 0.5f, (p[b1] - p[b0]) * 0.5f, Uv(a0, a1), Uv(b0, b1));
    }

    private static Vector3I Key(Vector3 v) => new((int)Math.Round(v.X * 1000.0), (int)Math.Round(v.Y * 1000.0), (int)Math.Round(v.Z * 1000.0));

    private static bool Less(Vector3I a, Vector3I b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;

    private static ShaderMaterial MaterialFor(StandardMaterial3D? source)
    {
        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code, ResourceName = "ChuteCord" }, ResourceName = "ChuteCord" };
        material.SetShaderParameter("min_width_px", MinWidthPixels);
        if (source is null)
            return material;
        if (source.AlbedoTexture is { } texture)
            material.SetShaderParameter("albedo_tex", texture);
        material.SetShaderParameter("albedo", source.AlbedoColor);
        material.SetShaderParameter("roughness", source.Roughness);
        return material;
    }

    private const string Code = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, skip_vertex_transform;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, hint_default_white;
uniform vec4 albedo : source_color = vec4(1.0);
uniform float roughness = 0.8;
uniform float min_width_px = 1.0;

varying float across;
varying float cover_px;
varying float reach_px;

void vertex() {
    vec3 view_pos = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec3 along = (MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
    float depth = max(-view_pos.z, 0.01);
    // Metres across one pixel at this depth (the view's vertical field and the size of the 3D view).
    float pixel = depth * 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
    vec3 side = cross(along, view_pos);
    float side_length = length(side);
    side = side_length > 1e-6 ? side / side_length : vec3(1.0, 0.0, 0.0);
    // The line's own half width on screen: the stored half-width vector (model space) taken through the model's scale and measured across the line.
    float own = abs(dot((MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 0.0)).xyz, side));
    // The line keeps its own width where that is wider than the minimum; one more pixel each side carries the soft edge.
    float cover = max(own, 0.5 * min_width_px * pixel);
    float reach = cover + pixel;
    view_pos += side * UV2.x * reach;
    VERTEX = view_pos;
    NORMAL = -normalize(view_pos);
    across = UV2.x;
    cover_px = cover / pixel;
    reach_px = reach / pixel;
}

void fragment() {
    float distance_px = abs(across) * reach_px;
    float coverage = clamp(cover_px + 0.5 - distance_px, 0.0, 1.0);
    vec4 texel = texture(albedo_tex, UV);
    ALBEDO = albedo.rgb * texel.rgb;
    ALPHA = coverage * albedo.a;
    ROUGHNESS = roughness;
}
";
}
