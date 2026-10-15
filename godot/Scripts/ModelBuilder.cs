// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead;

/// <summary>
/// Turns an extracted <c>.mu</c> model into a Godot node tree. Mirrors the Unity <c>PartLoader</c> composition: a clone root
/// carries the model's root rotation and <c>RootScale × ModelScale</c>, the root object's meshes hang from it, and every
/// child object keeps its own local TRS. All of it goes through <see cref="GodotFrames"/> (see the frame chain in
/// <see cref="VesselNodes"/>). One surface per submesh, with the material its material-table index names.
/// </summary>
public sealed class ModelBuilder
{
    private readonly TextureCache _textures;

    public ModelBuilder(TextureCache textures) => _textures = textures;

    /// <summary>Builds the clone root for one part model. Not yet in a scene tree.</summary>
    /// <param name="model">The extracted model.</param>
    /// <param name="modelDirectory">Directory holding the model's textures.</param>
    /// <param name="modelScale">The part definition's model scale (Unity <c>partDef.ModelScale</c>).</param>
    /// <param name="rootObject">The object tree to build instead of <c>model.RootObject</c> (the part's tree after <see cref="WheelColliderPose.Neutralise"/>).</param>
    public Node3D Build(ModelExtract model, string modelDirectory, double modelScale, ObjectNode? rootObject = null)
    {
        var materials = new Dictionary<int, StandardMaterial3D>();
        var clone = new Node3D { Name = "clone" };

        var scale = model.RootScale is { Length: >= 3 } rs ? new Vector3(rs[0], rs[1], rs[2]) : Vector3.One;
        scale *= modelScale;
        var rotation = model.RootRotation is { Length: >= 4 } rr
            ? new Quaternion(rr[0], rr[1], rr[2], rr[3])
            : Quaternion.Identity;
        clone.Transform = GodotFrames.ModelNodeTransform(Vector3.Zero, rotation, scale);

        if ((rootObject ?? model.RootObject) is { } root)
        {
            AddMeshes(clone, root.Meshes, root.MaterialIndices, model, modelDirectory, materials);
            foreach (var child in root.Children)
                AddNode(clone, child, model, modelDirectory, materials);
        }
        else
        {
            AddMeshes(clone, model.Meshes, null, model, modelDirectory, materials);
        }
        return clone;
    }

    private void AddNode(Node3D parent, ObjectNode node, ModelExtract model, string dir,
        Dictionary<int, StandardMaterial3D> materials)
    {
        if (!node.IsActive)
            return;

        var n = new Node3D { Name = string.IsNullOrEmpty(node.Name) ? "object" : node.Name };
        n.Transform = GodotFrames.ModelNodeTransform(
            new Vector3(node.Position[0], node.Position[1], node.Position[2]),
            new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]),
            new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]));
        parent.AddChild(n);

        AddMeshes(n, node.Meshes, node.MaterialIndices, model, dir, materials);
        foreach (var child in node.Children)
            AddNode(n, child, model, dir, materials);
    }

    private void AddMeshes(Node3D parent, IReadOnlyList<MeshData> meshes, IReadOnlyList<int>? materialIndices,
        ModelExtract model, string dir, Dictionary<int, StandardMaterial3D> materials)
    {
        var submeshCursor = 0;
        foreach (var md in meshes)
        {
            if (md.IsCollision)
            {
                submeshCursor += md.Submeshes.Count;
                continue;
            }
            var mesh = BuildMesh(md, materialIndices, ref submeshCursor, model, dir, materials);
            if (mesh is null)
                continue;
            parent.AddChild(new MeshInstance3D { Name = string.IsNullOrEmpty(md.Name) ? "mesh" : md.Name, Mesh = mesh });
        }
    }

    private StandardMaterial3D MaterialFor(int index, ModelExtract model, string dir, Dictionary<int, StandardMaterial3D> cache)
    {
        if (cache.TryGetValue(index, out var existing))
            return existing;

        var material = new StandardMaterial3D { Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Back };
        ImageTexture? texture = null;
        if (index >= 0 && index < model.Materials.Count)
        {
            var reference = model.MainTextureRef(model.Materials[index]);
            if (reference is not null)
                texture = _textures.Get(dir, reference);
        }

        if (texture is not null)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = Colors.White;
        }
        else
        {
            material.AlbedoColor = new Color(0.62f, 0.62f, 0.64f);
        }

        cache[index] = material;
        return material;
    }

    private ArrayMesh? BuildMesh(MeshData md, IReadOnlyList<int>? materialIndices, ref int submeshCursor,
        ModelExtract model, string dir, Dictionary<int, StandardMaterial3D> materials)
    {
        if (md.VertexCount == 0 || md.Submeshes.Count == 0)
            return null;

        var mesh = new ArrayMesh();
        var first = submeshCursor;
        AppendSurfaces(mesh, md, flipV: false, k =>
        {
            var cursor = first + k;
            var materialIndex = materialIndices is not null && cursor < materialIndices.Count ? materialIndices[cursor] : 0;
            return MaterialFor(materialIndex, model, dir, materials);
        });
        submeshCursor += md.Submeshes.Count;
        return mesh;
    }

    /// <summary>
    /// Adds one surface per submesh of <paramref name="md"/> to <paramref name="mesh"/>, converted from Unity-authored numbers
    /// (one reflection, reversed winding; see <see cref="GodotFrames"/>). Shared with the facility builder (plan 262).
    /// </summary>
    /// <param name="mesh">The mesh to append to.</param>
    /// <param name="md">The decoded mesh.</param>
    /// <param name="flipV">True to flip texture coordinates (v becomes 1 − v), for textures stored bottom row first (Unity asset textures).</param>
    /// <param name="materialForSubmesh">The material for the submesh with this ordinal within <paramref name="md"/>.</param>
    internal static void AppendSurfaces(ArrayMesh mesh, MeshData md, bool flipV, Func<int, Material> materialForSubmesh)
    {
        var vertexCount = md.VertexCount;
        if (vertexCount == 0 || md.Submeshes.Count == 0)
            return;

        var positions = new Vector3[vertexCount];
        for (var i = 0; i < vertexCount; i++)
            positions[i] = GodotFrames.ModelPoint(new Vector3(md.Positions[i * 3], md.Positions[i * 3 + 1], md.Positions[i * 3 + 2]));

        Vector3[]? normals = null;
        if (md.Normals is { Length: >= 3 } n && n.Length >= vertexCount * 3)
        {
            normals = new Vector3[vertexCount];
            for (var i = 0; i < vertexCount; i++)
                normals[i] = GodotFrames.ModelNormal(new Vector3(n[i * 3], n[i * 3 + 1], n[i * 3 + 2]));
        }

        float[]? tangents = null;
        if (md.Tangents is { Length: >= 4 } t && t.Length >= vertexCount * 4)
        {
            tangents = new float[vertexCount * 4];
            Array.Copy(t, tangents, vertexCount * 4);
            for (var i = 0; i < vertexCount; i++)
                GodotFrames.ModelTangentInPlace(tangents, i * 4);
        }

        Vector2[]? uvs = null;
        if (md.Uv0 is { Length: >= 2 } uv && uv.Length >= vertexCount * 2)
        {
            uvs = new Vector2[vertexCount];
            for (var i = 0; i < vertexCount; i++)
                uvs[i] = new Vector2(uv[i * 2], flipV ? 1f - uv[i * 2 + 1] : uv[i * 2 + 1]);
        }

        var ordinal = 0;
        foreach (var submesh in md.Submeshes)
        {
            var source = submesh.Indices;
            var indices = new int[source.Length];
            for (var k = 0; k + 2 < source.Length; k += 3)
            {
                // The reflection reverses winding: (a, b, c) → (a, c, b). See GodotFrames.MeshTriangle.
                var (a, b, c) = GodotFrames.MeshTriangle(source[k], source[k + 1], source[k + 2]);
                indices[k] = a;
                indices[k + 1] = b;
                indices[k + 2] = c;
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = positions;
            if (normals is not null) arrays[(int)Mesh.ArrayType.Normal] = normals;
            if (tangents is not null) arrays[(int)Mesh.ArrayType.Tangent] = tangents;
            if (uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, materialForSubmesh(ordinal));
            ordinal++;
        }
    }
}
