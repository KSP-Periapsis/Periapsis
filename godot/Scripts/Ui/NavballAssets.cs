// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Model;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The navball ball from the player's own install (plan 266): the <c>NavSphere</c> geometry of <c>Squad/Props/NavBall/model.mu</c> and its
/// colour map, the 2:1 equirectangular texture among <c>model000..model003</c> (the model's old-format materials bind no texture, so the
/// aspect ratio picks it, as the Unity head's <c>NavballAssets</c> does). Not a part: loaded directly, not through the part catalogue.
/// The mesh is unit radius, in display-frame axes with the mesh-axis map applied (see <see cref="NavballView"/>).
/// </summary>
public sealed class NavballAssets
{
    private const string BallObjectName = "NavSphere";
    private static readonly string[] CandidateDirs = { "Squad/Props/NavBall", "Squad/Props/IVANavBall", "Squad/Props/IVANavBallNoBase" };

    /// <summary>The ball, unit radius, one surface per submesh, no material set (the view assigns one).</summary>
    public ArrayMesh BallMesh { get; }

    /// <summary>The 2:1 colour map, or null when the install has none (logged).</summary>
    public ImageTexture? Albedo { get; }

    /// <summary>
    /// The texture coordinate of the mesh vertex that the view puts at display +Y when the ball rotation is the identity (the painted zenith
    /// pole: mesh axis +Z in Unity-authored numbers). The harness reads the albedo there to know what the centre pixel should show on the pad.
    /// </summary>
    public Vector2 ZenithUv { get; }

    /// <summary>Plan 1490: the colour map the head draws itself (sharp at any size), generated in the background from the original's two base colours.</summary>
    public NavballSharpMap Sharp { get; }

    private NavballAssets(ArrayMesh mesh, ImageTexture? albedo, Vector2 zenithUv)
    {
        BallMesh = mesh;
        Albedo = albedo;
        ZenithUv = zenithUv;
        Sharp = new NavballSharpMap(albedo, zenithUv);
    }

    /// <summary>Loads the ball from <paramref name="installRoot"/>. Throws when the install has no navball model.</summary>
    public static NavballAssets Load(string installRoot, TextureCache textures, Action<string> log)
    {
        var gameData = Path.Combine(installRoot, "GameData");
        string? dir = null;
        foreach (var candidate in CandidateDirs)
        {
            var path = Path.Combine(gameData, candidate.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(Path.Combine(path, "model.mu")))
            {
                dir = path;
                break;
            }
        }
        if (dir is null)
            throw new FileNotFoundException("no navball model under " + gameData + " (looked for " + string.Join(", ", CandidateDirs) + ")");

        var model = MuMeshExtractor.ExtractFile(Path.Combine(dir, "model.mu"));
        var node = model.RootObject is { } root ? Find(root, BallObjectName) : null;
        var meshes = new List<MeshData>();
        if (node is not null)
            Collect(node, meshes);
        else
        {
            log($"[Periapsis.Godot] navball object '{BallObjectName}' not found; using the whole model");
            meshes.AddRange(model.Meshes);
        }
        if (meshes.Count == 0)
            throw new InvalidDataException("navball model has no geometry");

        float radius = 0f;
        foreach (var md in meshes)
        {
            for (var i = 0; i < md.Positions.Length; i++)
                radius = Mathf.Max(radius, Mathf.Abs(md.Positions[i]));
        }
        if (radius < 1e-6f)
            radius = 1f;

        var mesh = new ArrayMesh();
        var zenithUv = Vector2.Zero;
        var zenithZ = float.NegativeInfinity;
        foreach (var md in meshes)
        {
            var count = md.VertexCount;
            // Unity-authored (x, y, z) to display-frame axes (x, z, y): the swap the frame-local to Unity map makes. A reflection, so the
            // winding below is reversed; the ball material draws both sides anyway. Then a half turn about the pole (x and z negated):
            // measured with the harness, the painted heading ribbon read 270 under the reticle at heading 090 without it (plan 266).
            var positions = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var x = md.Positions[i * 3];
                var y = md.Positions[i * 3 + 1];
                var z = md.Positions[i * 3 + 2];
                positions[i] = new Vector3(-x, z, -y) / radius;
                if (md.Uv0 is { Length: >= 2 } uvs && uvs.Length >= count * 2 && z > zenithZ)
                {
                    zenithZ = z;
                    zenithUv = new Vector2(uvs[i * 2], uvs[i * 2 + 1]);
                }
            }
            Vector2[]? uv = null;
            if (md.Uv0 is { Length: >= 2 } u0 && u0.Length >= count * 2)
            {
                uv = new Vector2[count];
                // Not flipped: the install's DDS maps are read as the part models read them (see ModelBuilder).
                for (var i = 0; i < count; i++)
                    uv[i] = new Vector2(u0[i * 2], u0[i * 2 + 1]);
            }
            foreach (var submesh in md.Submeshes)
            {
                var src = submesh.Indices;
                var indices = new int[src.Length];
                for (var k = 0; k + 2 < src.Length; k += 3)
                {
                    indices[k] = src[k];
                    indices[k + 1] = src[k + 2];
                    indices[k + 2] = src[k + 1];
                }
                var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Mesh.ArrayType.Max);
                arrays[(int)Mesh.ArrayType.Vertex] = positions;
                if (uv is not null)
                    arrays[(int)Mesh.ArrayType.TexUV] = uv;
                arrays[(int)Mesh.ArrayType.Index] = indices;
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            }
        }

        // The colour map: the texture whose width is twice its height, the lowest-numbered one.
        ImageTexture? albedo = null;
        for (var i = 0; i < 4 && albedo is null; i++)
        {
            var file = Path.Combine(dir, $"model{i:000}.dds");
            if (!File.Exists(file))
                continue;
            var texture = textures.Load(file);
            if (texture is not null && texture.GetWidth() == texture.GetHeight() * 2)
                albedo = texture;
        }
        if (albedo is null)
            log("[Periapsis.Godot] navball: no 2:1 colour map among model000..003; the ball is drawn untextured");
        return new NavballAssets(mesh, albedo, zenithUv);
    }

    private static ObjectNode? Find(ObjectNode node, string name)
    {
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
            return node;
        foreach (var child in node.Children)
        {
            if (Find(child, name) is { } found)
                return found;
        }
        return null;
    }

    private static void Collect(ObjectNode node, List<MeshData> into)
    {
        into.AddRange(node.Meshes);
        foreach (var child in node.Children)
            Collect(child, into);
    }
}
