// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;

namespace Periapsis.GodotHead;

/// <summary>
/// The skinned meshes of one part model (plan 335, docs/02 section 8.12). A skinned mesh is drawn by its bones, never by the transform of the object that carries it:
/// each vertex goes to the sum over its four (bone, weight) pairs of weight x bone transform x that bone's bind pose x the vertex. Before this plan they were drawn as plain
/// meshes at the carrier object's transform, which is the same thing only when the carrier sits where the bind poses assume; the Advanced Grabbing Unit's cover
/// (<c>OuterSleeve1</c>, bound to <c>joint1</c>) sat 0.5 m off the claw, and the drill, the docking port shield and the seismic sensor were off too.
/// This node holds the skinned meshes under one clone root and re-skins a mesh on the frame any of its bones (or its carrier object) moved, so a clip that drives the bones
/// carries the mesh with it. A mesh whose bones cannot all be found keeps its plain pose.
/// </summary>
public sealed partial class SkinNodes : Node
{
    /// <summary>The name of the node under the clone root.</summary>
    public const string NodeName = "Skin";

    /// <summary>One skinned mesh waiting for the finished tree (bones are found by name once every object exists).</summary>
    public sealed class Pending
    {
        public required MeshInstance3D Instance { get; init; }
        public required MeshData Data { get; init; }
        public required Node3D Carrier { get; init; }
    }

    private sealed class Binding
    {
        public required MeshInstance3D Instance;
        public required MeshData Data;
        public required Node3D Carrier;
        public required Node3D[] Bones;
        public required Transform3D[] Bind;
        public required Material?[] Materials;
        public required Vector3[] Positions;
        public Vector3[]? Normals;
        public float[]? Tangents;
        public Vector2[]? Uvs;
        public Transform3D[] LastBones = Array.Empty<Transform3D>();
        public Transform3D LastCarrier;
        public bool Built;
    }

    private readonly List<Binding> _bindings = new();
    private Node3D? _clone;

    /// <summary>How many meshes this node skins.</summary>
    public int Count => _bindings.Count;

    /// <summary>
    /// Adds the node under <paramref name="clone"/> when any of <paramref name="pending"/> resolves all its bones, and skins them once. Returns null when nothing is skinned.
    /// </summary>
    public static SkinNodes? Attach(Node3D clone, IReadOnlyList<Pending> pending)
    {
        if (pending.Count == 0 || System.Environment.GetEnvironmentVariable("PERIAPSIS_NO_SKIN") == "1")
            return null;
        var skin = new SkinNodes { Name = NodeName };
        skin._clone = clone;
        var byName = new Dictionary<string, Node3D>(StringComparer.Ordinal);
        CollectByName(clone, byName);
        foreach (var p in pending)
        {
            if (p.Data.Skin is not { } data)
                continue;
            var bones = new Node3D[data.BoneNames.Length];
            var found = true;
            for (var i = 0; i < bones.Length && found; i++)
            {
                if (byName.TryGetValue(data.BoneNames[i], out var bone))
                    bones[i] = bone;
                else
                    found = false;
            }
            if (!found)
                continue;
            var bind = new Transform3D[bones.Length];
            for (var i = 0; i < bind.Length; i++)
                bind[i] = BindPose(data.BindPoses, i);
            var mesh = (ArrayMesh)p.Instance.Mesh;
            var materials = new Material?[mesh.GetSurfaceCount()];
            for (var s = 0; s < materials.Length; s++)
                materials[s] = mesh.SurfaceGetMaterial(s);
            var arrays = mesh.SurfaceGetArrays(0);
            skin._bindings.Add(new Binding
            {
                Instance = p.Instance, Data = p.Data, Carrier = p.Carrier, Bones = bones, Bind = bind, Materials = materials,
                Positions = ModelBuilder.ConvertPositions(p.Data), Normals = ModelBuilder.ConvertNormals(p.Data), Tangents = ModelBuilder.ConvertTangents(p.Data),
                Uvs = arrays.Count > (int)Mesh.ArrayType.TexUV && arrays[(int)Mesh.ArrayType.TexUV].VariantType != Variant.Type.Nil ? arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null,
            });
        }
        if (skin._bindings.Count == 0)
        {
            skin.Free();
            return null;
        }
        clone.AddChild(skin);
        skin.Refresh();
        return skin;
    }

    /// <summary>Skins every mesh whose bones or carrier moved since the last time (all of them the first time).</summary>
    public void Refresh()
    {
        if (_clone is null)
            return;
        foreach (var b in _bindings)
        {
            var carrier = RelativeTo(b.Carrier, _clone);
            var changed = !b.Built || carrier != b.LastCarrier;
            var bones = new Transform3D[b.Bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                bones[i] = RelativeTo(b.Bones[i], _clone);
                if (!changed && (b.LastBones.Length != bones.Length || bones[i] != b.LastBones[i]))
                    changed = true;
            }
            if (!changed)
                continue;
            b.Built = true;
            b.LastCarrier = carrier;
            b.LastBones = bones;
            Skin(b, carrier, bones);
        }
    }

    public override void _Process(double delta) => Refresh();

    private static void Skin(Binding b, Transform3D carrier, Transform3D[] bones)
    {
        var data = b.Data.Skin!;
        var count = b.Data.VertexCount;
        var matrices = new Transform3D[bones.Length];
        for (var i = 0; i < matrices.Length; i++)
            matrices[i] = bones[i] * b.Bind[i];
        var inverse = carrier.AffineInverse();
        var positions = new Vector3[count];
        var normals = b.Normals is null ? null : new Vector3[count];
        float[]? tangents = b.Tangents is null ? null : new float[b.Tangents.Length];
        for (var v = 0; v < count; v++)
        {
            var p = Vector3.Zero;
            var n = Vector3.Zero;
            var tx = Vector3.Zero;
            var total = 0f;
            for (var k = 0; k < 4; k++)
            {
                var w = data.Weights[v * 4 + k];
                var bi = data.BoneIndices[v * 4 + k];
                if (w <= 0f || bi < 0 || bi >= matrices.Length)
                    continue;
                var m = matrices[bi];
                p += w * (m * b.Positions[v]);
                if (normals is not null)
                    n += w * (m.Basis * b.Normals![v]);
                if (tangents is not null)
                    tx += w * (m.Basis * new Vector3(b.Tangents![v * 4], b.Tangents[v * 4 + 1], b.Tangents[v * 4 + 2]));
                total += w;
            }
            if (total <= 1e-6f)
            {
                // No bone claims this vertex: keep it where the carrier object puts it.
                positions[v] = b.Positions[v];
                if (normals is not null)
                    normals[v] = b.Normals![v];
                if (tangents is not null)
                    Array.Copy(b.Tangents!, v * 4, tangents, v * 4, 4);
                continue;
            }
            positions[v] = inverse * p;
            if (normals is not null)
                normals[v] = (inverse.Basis * n).Normalized();
            if (tangents is not null)
            {
                var t = (inverse.Basis * tx).Normalized();
                tangents[v * 4] = (float)t.X;
                tangents[v * 4 + 1] = (float)t.Y;
                tangents[v * 4 + 2] = (float)t.Z;
                tangents[v * 4 + 3] = b.Tangents![v * 4 + 3];
            }
        }

        var mesh = (ArrayMesh)b.Instance.Mesh;
        mesh.ClearSurfaces();
        var surface = 0;
        foreach (var submesh in b.Data.Submeshes)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = positions;
            if (normals is not null) arrays[(int)Mesh.ArrayType.Normal] = normals;
            if (tangents is not null) arrays[(int)Mesh.ArrayType.Tangent] = tangents;
            if (b.Uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = b.Uvs;
            arrays[(int)Mesh.ArrayType.Index] = ModelBuilder.ConvertIndices(submesh.Indices);
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(surface, surface < b.Materials.Length ? b.Materials[surface] : null);
            surface++;
        }
    }

    /// <summary>The bind pose of bone <paramref name="index"/> as a Godot transform: the stored row-major matrix of the model's axes, conjugated by the import reflection (F·B·F⁻¹).</summary>
    public static Transform3D BindPose(float[] stored, int index)
    {
        var o = index * 16;
        var basis = new Basis(
            new Vector3(stored[o + 0], stored[o + 4], stored[o + 8]),
            new Vector3(stored[o + 1], stored[o + 5], stored[o + 9]),
            new Vector3(stored[o + 2], stored[o + 6], stored[o + 10]));
        var origin = new Vector3(stored[o + 3], stored[o + 7], stored[o + 11]);
        var f = GodotFrames.ModelBasis;
        return new Transform3D(f * basis * f.Inverse(), f * origin);
    }

    /// <summary>The transform of <paramref name="node"/> in the space of <paramref name="clone"/> (the clone's own transform not included), from the local transforms up the chain.</summary>
    public static Transform3D RelativeTo(Node3D node, Node3D clone)
    {
        var result = Transform3D.Identity;
        Node? current = node;
        while (current is Node3D n && !ReferenceEquals(n, clone))
        {
            result = n.Transform * result;
            current = n.GetParent();
        }
        return result;
    }

    private static void CollectByName(Node3D node, Dictionary<string, Node3D> names)
    {
        if (node.HasMeta(ModelBuilder.ModelNodeNameMeta) && node.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() is { Length: > 0 } name)
            names.TryAdd(name, node);
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n)
                CollectByName(n, names);
        }
    }
}
