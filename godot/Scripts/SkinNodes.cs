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
        // The rest vertices as floats (x, y, z interleaved; normals; tangents x, y, z, w) and the output arrays the skin writes each frame and hands to the mesh (plan 348: a person's
        // body is skinned every frame, so nothing is allocated or converted per frame).
        public required float[] Rest;
        public float[]? RestNormals;
        public float[]? RestTangents;
        public required Vector3[] OutPositions;
        public Vector3[]? OutNormals;
        public float[]? OutTangents;
        public Vector2[]? Uvs;
        public required int[][] Indices;
        public required float[] Matrices;
        public Transform3D[] LastBones = Array.Empty<Transform3D>();
        public Transform3D LastCarrier;
        public bool Built;
    }

    private readonly List<Binding> _bindings = new();
    private Node3D? _clone;

    /// <summary>How many meshes this node skins.</summary>
    public int Count => _bindings.Count;

    /// <summary>The meshes this node skins (the harness checks that no two placed parts share one).</summary>
    public IEnumerable<MeshInstance3D> SkinnedMeshes
    {
        get
        {
            foreach (var b in _bindings)
                yield return b.Instance;
        }
    }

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
            var positions = ModelBuilder.ConvertPositions(p.Data);
            var normals = ModelBuilder.ConvertNormals(p.Data);
            var tangents = ModelBuilder.ConvertTangents(p.Data);
            var rest = new float[positions.Length * 3];
            for (var v = 0; v < positions.Length; v++)
            {
                rest[v * 3] = (float)positions[v].X;
                rest[v * 3 + 1] = (float)positions[v].Y;
                rest[v * 3 + 2] = (float)positions[v].Z;
            }
            float[]? restNormals = null;
            if (normals is not null)
            {
                restNormals = new float[normals.Length * 3];
                for (var v = 0; v < normals.Length; v++)
                {
                    restNormals[v * 3] = (float)normals[v].X;
                    restNormals[v * 3 + 1] = (float)normals[v].Y;
                    restNormals[v * 3 + 2] = (float)normals[v].Z;
                }
            }
            var indices = new int[p.Data.Submeshes.Count][];
            for (var k = 0; k < indices.Length; k++)
                indices[k] = ModelBuilder.ConvertIndices(p.Data.Submeshes[k].Indices);
            skin._bindings.Add(new Binding
            {
                Instance = p.Instance, Data = p.Data, Carrier = p.Carrier, Bones = bones, Bind = bind, Materials = materials,
                Rest = rest, RestNormals = restNormals, RestTangents = tangents,
                OutPositions = new Vector3[positions.Length], OutNormals = normals is null ? null : new Vector3[normals.Length],
                OutTangents = tangents is null ? null : new float[tangents.Length],
                Uvs = arrays.Count > (int)Mesh.ArrayType.TexUV && arrays[(int)Mesh.ArrayType.TexUV].VariantType != Variant.Type.Nil ? arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null,
                Indices = indices, Matrices = new float[bones.Length * 12],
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

    /// <summary>
    /// Plan 664: gives <paramref name="copy"/>, a <c>Duplicate()</c> of <paramref name="template"/>, its own skin. A duplicate shares the template's mesh resources (a skin rewrites the mesh it draws in place)
    /// and carries an empty copy of this node, so every placed part of a model drew the template's rest pose whatever its clip did to the bones (the large drill's body at its extended rest pose beside
    /// its retracted housing). Each skinned mesh of the copy gets a fresh mesh, and its carrier and bones are the copy's own nodes, found by the same path from the root. Returns the copy's node, or
    /// null when the template skins nothing.
    /// </summary>
    public static SkinNodes? CopyFor(Node3D template, Node3D copy)
    {
        foreach (var stale in copy.GetChildren())
        {
            if (stale is SkinNodes)
            {
                copy.RemoveChild(stale);
                stale.Free();
            }
        }
        if (template.GetNodeOrNull<SkinNodes>(NodeName) is not { } source || source._bindings.Count == 0)
            return null;
        var skin = new SkinNodes { Name = NodeName };
        skin._clone = copy;
        foreach (var b in source._bindings)
        {
            if (copy.GetNodeOrNull<MeshInstance3D>(template.GetPathTo(b.Instance)) is not { } instance
                || copy.GetNodeOrNull<Node3D>(template.GetPathTo(b.Carrier)) is not { } carrier)
                continue;
            var bones = new Node3D[b.Bones.Length];
            var found = true;
            for (var i = 0; i < bones.Length && found; i++)
            {
                bones[i] = copy.GetNodeOrNull<Node3D>(template.GetPathTo(b.Bones[i]))!;
                found = bones[i] is not null;
            }
            if (!found)
                continue;
            instance.Mesh = new ArrayMesh();
            skin._bindings.Add(new Binding
            {
                Instance = instance, Data = b.Data, Carrier = carrier, Bones = bones, Bind = b.Bind, Materials = b.Materials,
                Rest = b.Rest, RestNormals = b.RestNormals, RestTangents = b.RestTangents,
                OutPositions = new Vector3[b.OutPositions.Length], OutNormals = b.OutNormals is null ? null : new Vector3[b.OutNormals.Length],
                OutTangents = b.OutTangents is null ? null : new float[b.OutTangents.Length],
                Uvs = b.Uvs, Indices = b.Indices, Matrices = new float[b.Matrices.Length],
            });
        }
        if (skin._bindings.Count == 0)
        {
            skin.Free();
            return null;
        }
        copy.AddChild(skin);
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
        var inverse = carrier.AffineInverse();
        // One matrix per bone, bone x bind pose, taken back into the carrier's space (the weights sum to 1, so the affine map commutes with the blend): 3x3 rows and the origin.
        var m = b.Matrices;
        for (var i = 0; i < bones.Length; i++)
        {
            var t = inverse * (bones[i] * b.Bind[i]);
            var o = i * 12;
            m[o] = (float)t.Basis.Row0.X; m[o + 1] = (float)t.Basis.Row0.Y; m[o + 2] = (float)t.Basis.Row0.Z; m[o + 3] = (float)t.Origin.X;
            m[o + 4] = (float)t.Basis.Row1.X; m[o + 5] = (float)t.Basis.Row1.Y; m[o + 6] = (float)t.Basis.Row1.Z; m[o + 7] = (float)t.Origin.Y;
            m[o + 8] = (float)t.Basis.Row2.X; m[o + 9] = (float)t.Basis.Row2.Y; m[o + 10] = (float)t.Basis.Row2.Z; m[o + 11] = (float)t.Origin.Z;
        }
        var rest = b.Rest;
        var restNormals = b.RestNormals;
        var restTangents = b.RestTangents;
        var positions = b.OutPositions;
        var normals = b.OutNormals;
        var tangents = b.OutTangents;
        var weights = data.Weights;
        var boneIndices = data.BoneIndices;
        for (var v = 0; v < count; v++)
        {
            float px = 0, py = 0, pz = 0, nx = 0, ny = 0, nz = 0, tx = 0, ty = 0, tz = 0, total = 0;
            float x = rest[v * 3], y = rest[v * 3 + 1], z = rest[v * 3 + 2];
            float ax = 0, ay = 0, az = 0;
            if (restNormals is not null)
            {
                ax = restNormals[v * 3]; ay = restNormals[v * 3 + 1]; az = restNormals[v * 3 + 2];
            }
            float bx = 0, by = 0, bz = 0;
            if (restTangents is not null)
            {
                bx = restTangents[v * 4]; by = restTangents[v * 4 + 1]; bz = restTangents[v * 4 + 2];
            }
            for (var k = 0; k < 4; k++)
            {
                var w = weights[v * 4 + k];
                var bi = boneIndices[v * 4 + k];
                if (w <= 0f || bi < 0 || bi >= bones.Length)
                    continue;
                var o = bi * 12;
                px += w * (m[o] * x + m[o + 1] * y + m[o + 2] * z + m[o + 3]);
                py += w * (m[o + 4] * x + m[o + 5] * y + m[o + 6] * z + m[o + 7]);
                pz += w * (m[o + 8] * x + m[o + 9] * y + m[o + 10] * z + m[o + 11]);
                if (restNormals is not null)
                {
                    nx += w * (m[o] * ax + m[o + 1] * ay + m[o + 2] * az);
                    ny += w * (m[o + 4] * ax + m[o + 5] * ay + m[o + 6] * az);
                    nz += w * (m[o + 8] * ax + m[o + 9] * ay + m[o + 10] * az);
                }
                if (restTangents is not null)
                {
                    tx += w * (m[o] * bx + m[o + 1] * by + m[o + 2] * bz);
                    ty += w * (m[o + 4] * bx + m[o + 5] * by + m[o + 6] * bz);
                    tz += w * (m[o + 8] * bx + m[o + 9] * by + m[o + 10] * bz);
                }
                total += w;
            }
            if (total <= 1e-6f)
            {
                // No bone claims this vertex: keep it where the carrier object puts it.
                positions[v] = new Vector3(x, y, z);
                if (normals is not null)
                    normals[v] = new Vector3(ax, ay, az);
                if (tangents is not null)
                    Array.Copy(restTangents!, v * 4, tangents, v * 4, 4);
                continue;
            }
            positions[v] = new Vector3(px, py, pz);
            if (normals is not null)
            {
                var len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len > 1e-12f)
                {
                    var inv = 1f / len;
                    normals[v] = new Vector3(nx * inv, ny * inv, nz * inv);
                }
                else
                {
                    normals[v] = new Vector3(ax, ay, az);
                }
            }
            if (tangents is not null)
            {
                var len = MathF.Sqrt(tx * tx + ty * ty + tz * tz);
                var inv = len > 1e-12f ? 1f / len : 0f;
                tangents[v * 4] = tx * inv;
                tangents[v * 4 + 1] = ty * inv;
                tangents[v * 4 + 2] = tz * inv;
                tangents[v * 4 + 3] = restTangents![v * 4 + 3];
            }
        }

        var mesh = (ArrayMesh)b.Instance.Mesh;
        // The material a surface has now (a variant's texture, plan 380) wins over the one the mesh was built with.
        var current = new Material?[b.Indices.Length];
        for (var surface = 0; surface < current.Length && surface < mesh.GetSurfaceCount(); surface++)
            current[surface] = mesh.SurfaceGetMaterial(surface);
        mesh.ClearSurfaces();
        for (var surface = 0; surface < b.Indices.Length; surface++)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = positions;
            if (normals is not null) arrays[(int)Mesh.ArrayType.Normal] = normals;
            if (tangents is not null) arrays[(int)Mesh.ArrayType.Tangent] = tangents;
            if (b.Uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = b.Uvs;
            arrays[(int)Mesh.ArrayType.Index] = b.Indices[surface];
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(surface, current[surface] ?? (surface < b.Materials.Length ? b.Materials[surface] : null));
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
