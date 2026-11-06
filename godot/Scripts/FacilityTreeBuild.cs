// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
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
/// (<c>_BlendMaskTexture</c>, plan 280) as the blend of tarmac and grass in <see cref="GroundSplatShader"/> by the shared <see cref="GroundSplatRules"/>.
/// Not mapped: normal maps and gloss. Those are visual polish.</para>
/// </remarks>
public sealed class FacilityTreeBuild
{
    private const float FallbackGrey = 0.62f;

    /// <summary>Plan 354 diagnostic: <c>PERIAPSIS_SCENERY_HIDE=a,b</c> leaves out every material whose shader or name contains one of the words (to see which layer makes a picture).</summary>
    private static readonly string[] HideTokens = System.Environment.GetEnvironmentVariable("PERIAPSIS_SCENERY_HIDE") is { Length: > 0 } hide ? hide.Split(',') : Array.Empty<string>();

    private readonly Queue<(Node3D Parent, ObjectNode Node, bool IsRoot, Transform3D ParentToSite)> _queue = new();
    private readonly FacilityModelResult _result;
    private readonly FacilityTextures _textures;
    private readonly Node3D _holder;
    private readonly bool _batchedInRootSpace;
    private readonly Transform3D _rootToSite;
    private readonly Dictionary<SceneMaterialEntry, Material> _materials = new();
    private readonly List<SkinNodes.Pending> _skinned = new();
    private readonly Dictionary<ObjectNode, Node3D> _built = new();
    private readonly List<FacilityAnimator> _animators = new();
    private bool _finished;
    private readonly bool _generateLods;

    /// <summary>The skinned meshes of this tree (plan 398: a flag's cloth and rope), or null when it has none. Available once <see cref="Done"/>.</summary>
    public SkinNodes? Skin { get; private set; }

    /// <summary>The animators of the scene objects that play a clip on their own (plan 398). Available once <see cref="Done"/>.</summary>
    public IReadOnlyList<FacilityAnimator> Animators => _animators;

    /// <summary>Plan 287: when set (env <c>PERIAPSIS_FACILITY_CENSUS</c>), one tab-separated line per object: facility, path, state, visual meshes, vertices, submeshes, materials, surfaces drawn.</summary>
    public static Action<string>? Census { get; set; }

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
    public FacilityTreeBuild(Node3D holder, FacilityModelResult result, FacilityTextures textures, bool batchedInRootSpace = false, bool generateLods = false)
    {
        _generateLods = generateLods;
        _holder = holder;
        _batchedInRootSpace = batchedInRootSpace;
        _result = result;
        _textures = textures;
        // Plan 280: the ground shader tiles in the space the holder's parent is (the site node for the space centre), so every mesh knows its transform to it.
        _rootToSite = holder.Transform;
        if (result.RootNode is { } root)
            _queue.Enqueue((holder, root, true, _rootToSite));
    }

    /// <summary>Builds objects until <paramref name="deadlineUsec"/> (Godot ticks, microseconds) passes or the tree is done. At least one object per call.</summary>
    public void Step(ulong deadlineUsec)
    {
        do
        {
            if (_queue.Count == 0)
                return;
            var (parent, node, isRoot, parentToSite) = _queue.Dequeue();
            BuildObject(parent, node, isRoot, parentToSite);
            if (_queue.Count == 0)
                Finish();
        }
        while (Time.GetTicksUsec() < deadlineUsec);
    }

    /// <summary>
    /// Plan 398: once every object exists, the skinned meshes find their bones (by object name) and start drawing from them, and each object whose <c>Animation</c> component plays on its
    /// own gets its animator. The animator re-skins in the frame it poses, so the skin's own per-frame refresh is turned off when there is one.
    /// </summary>
    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        if (_skinned.Count > 0)
            Skin = SkinNodes.Attach(_holder, _skinned);
        if (_result.RootNode is not { } root)
            return;
        void Visit(ObjectNode node)
        {
            if (_built.ContainsKey(node) && FacilityAnimator.Create(node, _built, () => Skin) is { } animator)
            {
                _holder.AddChild(animator);
                _animators.Add(animator);
            }
            foreach (var child in node.Children)
                Visit(child);
        }
        Visit(root);
        if (_animators.Count > 0)
            Skin?.SetProcess(false);
    }

    private void BuildObject(Node3D parent, ObjectNode node, bool isRoot, Transform3D parentToSite)
    {
        if (!isRoot && (!node.IsActive || node.Name.Contains("_occlusion", StringComparison.OrdinalIgnoreCase)))
        {
            Census?.Invoke($"{_holder.Name}	{PathOf(parent)}/{node.Name}	{(node.IsActive ? "occlusion" : "inactive")}	{node.Meshes.Count}	{node.Meshes.Sum(m => m.VertexCount)}	{node.Meshes.Sum(m => m.Submeshes.Count)}	0	0");
            return;
        }

        Node3D holder;
        var toSite = parentToSite;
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
                toSite = _rootToSite;
            }
            else
            {
                holder.Transform = GodotFrames.ModelNodeTransform(
                    new Vector3(node.Position[0], node.Position[1], node.Position[2]),
                    new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]),
                    new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]));
                toSite = parentToSite * holder.Transform;
            }
            parent.AddChild(holder);
        }
        // Plan 398: the object's name in the data, for a skinned mesh to find its bones and a clip its targets by (the flag library finds the cloth by it too).
        holder.SetMeta(ModelBuilder.ModelNodeNameMeta, node.Name ?? "");
        _built[node] = holder;
        Objects++;

        // Plan 559: the object's own materials; the by-name map merges the objects that share a name (a route guide called Mesh1 took the first Mesh1's materials).
        SceneMaterialEntry[]? entries = node.MaterialEntries is { Count: > 0 } own ? own.ToArray() : null;
        if (entries is null && node.Name is not null)
            _result.MaterialsByGoName.TryGetValue(node.Name, out entries);
        var mesh = new ArrayMesh();
        var cursor = 0;
        foreach (var md in node.Meshes)
        {
            if (md.IsCollision || md.VertexCount == 0 || md.Submeshes.Count == 0)
                continue;
            var first = cursor;
            cursor += md.Submeshes.Count;
            if (md.Skin is not null)
            {
                // Plan 398: a skinned mesh is drawn by its bones, not by the transform of the object that carries it (a flag's cloth and its rope), so it is a mesh of its own that the skin
                // re-derives when a bone moves.
                var skinMesh = new ArrayMesh();
                ModelBuilder.AppendSurfaces(skinMesh, md, k => MaterialFor(entries, first + k), toSite);
                if (skinMesh.GetSurfaceCount() > 0)
                {
                    var instance = new MeshInstance3D { Name = "skin_" + (md.Name ?? "mesh"), Mesh = skinMesh };
                    holder.AddChild(instance);
                    _skinned.Add(new SkinNodes.Pending { Instance = instance, Data = md, Carrier = holder });
                }
                continue;
            }
            ModelBuilder.AppendSurfaces(mesh, md, k => MaterialFor(entries, first + k), toSite);
        }
        if (mesh.GetSurfaceCount() > 0)
            holder.AddChild(new MeshInstance3D { Name = "mesh", Mesh = _generateLods ? MeshLod.Apply(mesh) : mesh });
        if (Census is not null)
        {
            var visual = node.Meshes.Where(m => !m.IsCollision).ToList();
            foreach (var m in visual.Where(m => m.Uv1 is not { Length: > 0 } && entries is { Length: > 0 } && entries.Any(e => GroundSplatRules.IsSplat(e.Material.Properties))))
                Census($"{_holder.Name}\tnouv1\t{PathOf(holder)}\tverts={m.VertexCount}\tuv0={(m.Uv0 is null ? "none" : m.Uv0.Length.ToString())}\tuv0range={(m.Uv0 is { Length: >= 2 } a ? $"u {Enumerable.Range(0, a.Length / 2).Min(i => a[i * 2]):F3}..{Enumerable.Range(0, a.Length / 2).Max(i => a[i * 2]):F3} v {Enumerable.Range(0, a.Length / 2).Min(i => a[i * 2 + 1]):F3}..{Enumerable.Range(0, a.Length / 2).Max(i => a[i * 2 + 1]):F3}" : "-")}\tcolors={(m.Colors is null ? "none" : m.Colors.Length.ToString())}\tname={m.Name}");
            foreach (var m in visual.Where(m => m.Uv1 is { Length: > 0 }))
            {
                var u = m.Uv1!;
                float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                for (var i = 0; i + 1 < u.Length; i += 2)
                {
                    minU = Math.Min(minU, u[i]); maxU = Math.Max(maxU, u[i]);
                    minV = Math.Min(minV, u[i + 1]); maxV = Math.Max(maxV, u[i + 1]);
                }
                Census($"{_holder.Name}\tuv1\t{PathOf(holder)}\tverts={m.VertexCount}\tuv1len={u.Length}\tu={minU:F3}..{maxU:F3}\tv={minV:F3}..{maxV:F3}");
            }
            Census($"{_holder.Name}	{PathOf(holder)}	built{visual.Count}	{visual.Sum(m => m.VertexCount)}	{visual.Sum(m => m.Submeshes.Count)}	{entries?.Length ?? 0}	{mesh.GetSurfaceCount()}");
        }

        foreach (var child in node.Children)
            _queue.Enqueue((holder, child, false, toSite));
    }

    private string PathOf(Node n)
    {
        var parts = new List<string>();
        for (Node? c = n; c is not null && c != _holder.GetParent(); c = c.GetParent())
            parts.Add(c.Name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    private Material MaterialFor(SceneMaterialEntry[]? entries, int index)
    {
        // Plan 280: a mesh with more submeshes than materials draws the extra ones with the last material, as the Unity head's renderer does. The launch pad's
        // ground has six submeshes and four materials; its grass cells are the fifth and sixth, and read flat grey before this.
        if (entries is { Length: > 0 } && index >= entries.Length)
            index = entries.Length - 1;
        if (entries is null || entries.Length == 0 || index < 0)
            return new StandardMaterial3D { AlbedoColor = new Color(FallbackGrey, FallbackGrey, FallbackGrey), Roughness = 0.9f };
        var entry = entries[index];
        if (HideTokens.Length > 0 && HideTokens.Any(t => entry.Material.ShaderName?.Contains(t, StringComparison.OrdinalIgnoreCase) == true || entry.Material.Name?.Contains(t, StringComparison.OrdinalIgnoreCase) == true))
            return new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0f, 0f, 0f, 0f) };
        if (!_materials.TryGetValue(entry, out var material))
        {
            material = Build(entry);
            _materials[entry] = material;
        }
        return material;
    }

    private Material Build(SceneMaterialEntry entry)
    {
        if (GroundSplatRules.IsSplat(entry.Material.Properties))
            return BuildGround(entry);
        var material = new StandardMaterial3D { Roughness = 0.9f, ResourceName = entry.Material.Name };
        // Plan 354: the shader decides how the surface is composited (SceneryMaterialRules), not the presence of a value or a name.
        var draw = SceneryMaterialRules.DrawOf(entry.Material);
        var opacity = 1f;
        var color = new Color(FallbackGrey, FallbackGrey, FallbackGrey);
        var tint = (Color?)null;
        float? cutoff = null;
        var glow = false;
        Color? glowTint = null;
        Color? emissive = null;
        var emission = 1f;
        foreach (var p in entry.Material.Properties)
        {
            switch (p.Kind)
            {
                case MaterialPropertyKind.Color when p.Floats is { Length: >= 4 } f:
                    if (p.Name == "_Color") tint = new Color(f[0], f[1], f[2], f[3]);
                    else if (p.Name == "_TintColor") { glow = true; glowTint = new Color(f[0], f[1], f[2], f[3]); }
                    else if (p.Name == "_EmissiveColor") emissive = new Color(f[0], f[1], f[2], 1f);
                    break;
                case MaterialPropertyKind.Scalar when p.Floats is { Length: >= 1 } f && p.Name == "_Cutoff":
                    cutoff = f[0];
                    break;
                case MaterialPropertyKind.Scalar when p.Floats is { Length: >= 1 } f && p.Name == "_Emission":
                    emission = f[0];
                    break;
                case MaterialPropertyKind.Scalar when p.Floats is { Length: >= 1 } f && p.Name == "_Opacity":
                    opacity = f[0];
                    break;
            }
        }

        var texture = TextureOf(entry, "_MainTex");
        var tiling = SceneryMaterialRules.TilingOf(entry.Material, "_MainTex");
        // Plan 480 diagnostic: every material built, with how it is drawn (with PERIAPSIS_FACILITY_CENSUS: a decal's tint and opacity decide whether it is a faint shadow or a black square).
        Census?.Invoke($"{_holder.Name}\tmaterial\t{entry.Material.Name}\t{entry.Material.ShaderName}\t{draw}\ttint={(tint is { } t0 ? t0.ToHtml() : "none")}\tglowTint={(glowTint is { } g0 ? g0.ToHtml() : "none")}\topacity={opacity}\ttexture={(texture is null ? "none" : texture.ResourceName)}");
        if (texture is not null)
        {
            material.AlbedoTexture = texture;
            material.AlbedoColor = tint is null ? Colors.White : tint.Value;
        }
        else
        {
            material.AlbedoColor = tint ?? color;
        }

        // Plan 318: an emissive scenery shader (the interiors' lamp and window panes) glows by its emissive colour, through the main texture, at the shared rule's energy.
        if (emissive is { } glowColour && entry.Material.ShaderName?.Contains("Emissive", StringComparison.OrdinalIgnoreCase) == true)
        {
            material.EmissionEnabled = true;
            material.Emission = glowColour;
            material.EmissionEnergyMultiplier = (float)EditorLightRules.EmissiveEnergy(emission);
            if (texture is not null)
            {
                material.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
                material.EmissionTexture = texture;
            }
        }

        if (draw is SceneryDraw.DecalBlend or SceneryDraw.Multiply)
        {
            var colour = tint ?? Colors.White;
            if (draw == SceneryDraw.DecalBlend)
                colour.A *= Math.Clamp(opacity, 0f, 1f);
            return DecalShader.CreateMaterial(entry.Material.Name ?? "decal", texture, draw == SceneryDraw.Multiply, colour, tiling);
        }
        // Plan 222 in this head (plan 354): the material's texture scale and offset (the Unity head applies them; paving and walls tile instead of stretching once across the mesh).
        if (tiling != (1f, 1f, 0f, 0f))
        {
            material.Uv1Scale = new Vector3(tiling.ScaleX, tiling.ScaleY, 1f);
            material.Uv1Offset = new Vector3(tiling.OffsetX, tiling.OffsetY, 0f);
        }
        if (draw == SceneryDraw.AlphaBlend && entry.Material.ShaderName?.Contains("MaskedTexture", StringComparison.Ordinal) == true)
        {
            // A flare billboard (the tower's beacon, the mobile pads' lamps): the texture's own alpha is the glow, drawn unlit, in both faces, and kept out of the depth buffer.
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            material.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
            return material;
        }
        if (glow)
        {
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
            // Plan 574: the additive particle shader draws 2 * _TintColor * texture (alpha included); the tint was dropped, so every lamp cone and flare was drawn at full strength.
            if (glowTint is { } gt)
            {
                material.AlbedoColor = new Color(Math.Min(1f, 2f * gt.R), Math.Min(1f, 2f * gt.G), Math.Min(1f, 2f * gt.B), Math.Min(1f, 2f * gt.A));
            }
        }
        else if (cutoff is { } threshold && draw == SceneryDraw.Cutout)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = threshold;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        else if (draw == SceneryDraw.AlphaBlend)
        {
            // Plan 320: a shader that blends by alpha (the launch pad's service bars, window panes) is blended, not drawn opaque.
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else
        {
            // Plan 523: an opaque building surface takes the terrain's distance haze (a second pass blended over it).
            material.NextPass = HazeShader.Overlay();
        }
        return material;
    }

    /// <summary>The ground splat of the space centre (plan 280): the shared rule's parameters and the family's four textures in <see cref="GroundSplatShader"/>.</summary>
    private Material BuildGround(SceneMaterialEntry entry)
    {
        var parameters = GroundSplatRules.Read(entry.Material.Properties);
        var mask = TextureOf(entry, GroundSplatRules.BlendMaskProperty);
        var near = TextureOf(entry, GroundSplatRules.NearGrassProperty);
        var far = TextureOf(entry, GroundSplatRules.FarGrassProperty);
        var tarmac = TextureOf(entry, GroundSplatRules.TarmacProperty);
        Census?.Invoke($"{_holder.Name}\tground\t{entry.Material.Name}\t{entry.Material.ShaderName}\tmask={mask?.ResourceName ?? "none"}\tnear={near?.ResourceName ?? "none"}\tfar={far?.ResourceName ?? "none"}\ttarmac={tarmac?.ResourceName ?? "none"}\tcutoff={parameters.Cutoff}\ttarmacTint={string.Join(",", parameters.TarmacColor)}");
        if (mask is null && near is null && far is null && tarmac is null)
        {
            // None of the four resolved: the flat terrain tint, as the Unity head falls back.
            var c = parameters.Color;
            return new StandardMaterial3D { AlbedoColor = new Color(c[0], c[1], c[2]), Roughness = 0.95f, ResourceName = entry.Material.Name };
        }
        var ground = GroundSplatShader.CreateMaterial(entry.Material.Name ?? "ground", parameters, mask, near, far, tarmac);
        ground.NextPass = HazeShader.Overlay(); // Plan 523: the space centre's ground is hazed like the terrain around it.
        return ground;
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
