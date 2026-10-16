// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Builds the node tree of one facility from its extracted object tree, one object at a time so the caller can stop at a frame
/// budget and carry on next frame (plan 262). The tree sits under a holder the caller has already placed, so every node is a
/// Unity-authored local TRS converted by <see cref="GodotFrames.ModelNodeTransform"/> and every mesh takes the one import
/// reflection (<see cref="ModelBuilder.AppendSurfaces"/>), the same chain a part model takes.
/// </summary>
/// <remarks>
/// <para>As in the Unity head: the root object's own transform is not applied (the holder is the placement); inactive objects and
/// the <c>*_occlusion</c> proxy copies are left out; collision-only meshes are not drawn; one object's visual meshes become one
/// mesh whose surface <c>k</c> takes the object's <c>k</c>-th material.</para>
/// <para>Materials map the install's shader properties onto <see cref="StandardMaterial3D"/>: <c>_MainTex</c> and <c>_Color</c>,
/// <c>_Cutoff</c> as alpha scissor, <c>_TintColor</c> as an additive unshaded glow, and the ground splat family
/// (<c>_BlendMaskTexture</c>) as its near-grass texture. Not mapped: normal maps, gloss, the splat blend. Those are visual polish.</para>
/// </remarks>
public sealed class FacilityTreeBuild
{
    private const float FallbackGrey = 0.62f;

    /// <summary>Metres per repeat guessed for the ground splat's grass texture when drawn planar.</summary>
    private const float GroundGrassScale = 0.08f;

    private readonly Queue<(Node3D Parent, ObjectNode Node, bool IsRoot)> _queue = new();
    private readonly FacilityModelResult _result;
    private readonly FacilityTextures _textures;
    private readonly Node3D _holder;
    private readonly bool _batchedInRootSpace;
    private readonly Dictionary<SceneMaterialEntry, StandardMaterial3D> _materials = new();

    /// <summary>Objects (nodes) built so far.</summary>
    public int Objects { get; private set; }

    /// <summary>True once every object is built.</summary>
    public bool Done => _queue.Count == 0;

    /// <param name="holder">The node the tree hangs from (the root object is this node itself).</param>
    /// <param name="result">The extraction.</param>
    /// <param name="textures">The texture source.</param>
    /// <param name="batchedInRootSpace">
    /// Plan 276: an interior scene's statically batched objects carry vertices already placed in the scene root's space, so such an object takes no transform of its own and hangs
    /// straight from <paramref name="holder"/> (its children continue from there), as the Unity editor builds them. Off for the space centre's facilities, whose prefabs have none.
    /// </param>
    public FacilityTreeBuild(Node3D holder, FacilityModelResult result, FacilityTextures textures, bool batchedInRootSpace = false)
    {
        _holder = holder;
        _batchedInRootSpace = batchedInRootSpace;
        _result = result;
        _textures = textures;
        if (result.RootNode is { } root)
            _queue.Enqueue((holder, root, true));
    }

    /// <summary>Builds objects until <paramref name="deadlineUsec"/> (Godot ticks, microseconds) passes or the tree is done. At least one object per call.</summary>
    public void Step(ulong deadlineUsec)
    {
        do
        {
            if (_queue.Count == 0)
                return;
            var (parent, node, isRoot) = _queue.Dequeue();
            BuildObject(parent, node, isRoot);
        }
        while (Time.GetTicksUsec() < deadlineUsec);
    }

    private void BuildObject(Node3D parent, ObjectNode node, bool isRoot)
    {
        if (!isRoot && (!node.IsActive || node.Name.Contains("_occlusion", StringComparison.OrdinalIgnoreCase)))
            return;

        Node3D holder;
        if (isRoot)
        {
            holder = parent;
        }
        else
        {
            holder = new Node3D { Name = string.IsNullOrEmpty(node.Name) ? "object" : node.Name };
            if (_batchedInRootSpace && node.StaticBatchWindow is not null)
            {
                parent = _holder; // identity: the vertices are already in the scene root's space
            }
            else
            {
                holder.Transform = GodotFrames.ModelNodeTransform(
                    new Vector3(node.Position[0], node.Position[1], node.Position[2]),
                    new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]),
                    new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]));
            }
            parent.AddChild(holder);
        }
        Objects++;

        _result.MaterialsByGoName.TryGetValue(node.Name, out var entries);
        var mesh = new ArrayMesh();
        var cursor = 0;
        foreach (var md in node.Meshes)
        {
            if (md.IsCollision || md.VertexCount == 0 || md.Submeshes.Count == 0)
                continue;
            var first = cursor;
            ModelBuilder.AppendSurfaces(mesh, md, flipV: true, k => MaterialFor(entries, first + k));
            cursor += md.Submeshes.Count;
        }
        if (mesh.GetSurfaceCount() > 0)
            holder.AddChild(new MeshInstance3D { Name = "mesh", Mesh = mesh });

        foreach (var child in node.Children)
            _queue.Enqueue((holder, child, false));
    }

    private Material MaterialFor(SceneMaterialEntry[]? entries, int index)
    {
        if (entries is null || index < 0 || index >= entries.Length)
            return new StandardMaterial3D { AlbedoColor = new Color(FallbackGrey, FallbackGrey, FallbackGrey), Roughness = 0.9f };
        var entry = entries[index];
        if (!_materials.TryGetValue(entry, out var material))
        {
            material = Build(entry);
            _materials[entry] = material;
        }
        return material;
    }

    private StandardMaterial3D Build(SceneMaterialEntry entry)
    {
        var material = new StandardMaterial3D { Roughness = 0.9f, ResourceName = entry.Material.Name };
        var color = new Color(FallbackGrey, FallbackGrey, FallbackGrey);
        var tint = (Color?)null;
        float? cutoff = null;
        var glow = false;
        var splat = false;
        foreach (var p in entry.Material.Properties)
        {
            switch (p.Kind)
            {
                case MaterialPropertyKind.Color when p.Floats is { Length: >= 4 } f:
                    if (p.Name == "_Color") tint = new Color(f[0], f[1], f[2], f[3]);
                    else if (p.Name == "_TintColor") glow = true;
                    break;
                case MaterialPropertyKind.Scalar when p.Floats is { Length: >= 1 } f && p.Name == "_Cutoff":
                    cutoff = f[0];
                    break;
                case MaterialPropertyKind.Texture when p.Name == "_BlendMaskTexture":
                    splat = true;
                    break;
            }
        }

        var texture = TextureOf(entry, splat ? "_NearGrassTexture" : "_MainTex");
        if (texture is not null)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = splat || tint is null ? Colors.White : tint.Value;
            if (splat)
            {
                material.Uv1Triplanar = true;
                material.Uv1Scale = new Vector3(GroundGrassScale, GroundGrassScale, GroundGrassScale);
            }
        }
        else
        {
            material.AlbedoColor = tint ?? color;
        }

        if (glow)
        {
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        else if (cutoff is { } threshold)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = threshold;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        return material;
    }

    private ImageTexture? TextureOf(SceneMaterialEntry entry, string propertyName)
    {
        foreach (var p in entry.Material.Properties)
        {
            if (p.Kind != MaterialPropertyKind.Texture || p.Name != propertyName || p.TextureIndex is not { } index)
                continue;
            if (index < 0 || index >= entry.TexturePPtrs.Count)
                return null;
            var (fileId, pathId) = entry.TexturePPtrs[index];
            if (fileId == 0 && pathId == 0)
                return null;
            return _result.TextureReferences.TryGetValue(FacilityModelExtractor.TextureRefKey.For(fileId, pathId), out var reference)
                ? _textures.Get(reference)
                : null;
        }
        return null;
    }
}
