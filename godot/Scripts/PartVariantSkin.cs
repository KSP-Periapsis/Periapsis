// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead;

/// <summary>
/// The texture a part variant draws its model with (plan 380): the variant's <c>TEXTURE</c> node names a <c>mainTextureURL</c> (a GameData-rooted path, loaded at runtime
/// from the install), and the part's main texture is swapped for it. Without a <c>materialName</c> the swap is for the material that carries most of the model: the main
/// texture shared by the largest number of drawn vertices (a pod's body and its flag decal share one image and both change; a model with two unrelated textures keeps the
/// smaller one). With a <c>materialName</c> only the materials of that name change. The shared template's materials are never touched: each surface gets an instance
/// override, kept per source material and image so the parts of one craft share it. The implicit base and a variant with no <c>TEXTURE</c> leave the model as built.
/// <para>The normal map (<c>_BumpMap</c>) and the shader name are not used: this head draws the main texture only (docs/27).</para>
/// </summary>
public sealed class PartVariantSkin
{
    private readonly TextureCache _textures;
    private readonly string _gameData;
    private readonly Dictionary<(ulong Source, string Url), StandardMaterial3D> _materials = new();

    public PartVariantSkin(TextureCache textures, string gameDataDirectory)
    {
        _textures = textures;
        _gameData = gameDataDirectory;
    }

    /// <summary>Swaps the texture of a freshly built part model for the selected variant's (the saved name, else the default). Returns how many surfaces changed.</summary>
    public int Apply(Node3D clone, PartDefinition definition, string? variantName)
    {
        if (definition.Variants is not { } variants)
            return 0;
        var changed = 0;
        foreach (var node in variants.Active(variantName).TextureNodes)
        {
            if (node.MainTextureUrl is not { } url)
                continue;
            var full = Path.Combine(_gameData, url.Replace('/', Path.DirectorySeparatorChar));
            var texture = _textures.Get(Path.GetDirectoryName(full) ?? _gameData, Path.GetFileName(full));
            if (texture is null)
                continue;
            var surfaces = new List<(MeshInstance3D Instance, int Surface, StandardMaterial3D Material, int Vertices)>();
            Collect(clone, surfaces);
            if (surfaces.Count == 0)
                continue;

            Func<StandardMaterial3D, bool> wanted;
            if (node.MaterialName is { } materialName)
                wanted = m => string.Equals(m.ResourceName, materialName, StringComparison.Ordinal);
            else
            {
                var weight = new Dictionary<Texture2D, int>();
                foreach (var s in surfaces)
                    if (s.Material.AlbedoTexture is { } t)
                        weight[t] = weight.GetValueOrDefault(t) + s.Vertices;
                Texture2D? dominant = null;
                var best = -1;
                foreach (var pair in weight)
                {
                    if (pair.Value > best)
                    {
                        best = pair.Value;
                        dominant = pair.Key;
                    }
                }
                if (dominant is null)
                    continue;
                wanted = m => ReferenceEquals(m.AlbedoTexture, dominant);
            }

            foreach (var s in surfaces)
            {
                if (!wanted(s.Material))
                    continue;
                var key = (s.Material.GetInstanceId(), url);
                if (!_materials.TryGetValue(key, out var skinned))
                {
                    skinned = (StandardMaterial3D)s.Material.Duplicate();
                    skinned.AlbedoTexture = texture;
                    skinned.AlbedoColor = Colors.White;
                    _materials[key] = skinned;
                }
                s.Instance.SetSurfaceOverrideMaterial(s.Surface, skinned);
                changed++;
            }
        }
        return changed + ApplyFairingBase(clone, definition, variantName);
    }

    /// <summary>
    /// Plan 679 <b>[H]</b>: the texture and material edits of the part's bound B9 subtypes (<see cref="B9TextureEdit"/>, <see cref="B9MaterialEdit"/>), applied to a freshly built model after
    /// <see cref="PartVisibility"/> has hidden the objects the subtypes hide (hidden objects are not skinned). A texture edit without <c>transform</c> swaps the picture that carries most of the
    /// model, as a variant's does; with <c>transform</c>s every surface under those objects takes it. A material edit sets the colour of the surfaces under its objects (or all). The normal map and
    /// the shader are parsed, not drawn (this head draws the main picture only, docs/27). Returns how many surfaces changed.
    /// </summary>
    public int ApplyB9(Node3D clone, PartDefinition definition, IReadOnlyDictionary<string, string>? b9Choices)
    {
        if (definition.WithB9Choices(b9Choices).B9State is not { } state)
            return 0;
        var changed = 0;
        foreach (var edit in state.TextureList)
        {
            if (edit.MainUrl is not { } url)
                continue;
            var full = Path.Combine(_gameData, url.Replace('/', Path.DirectorySeparatorChar));
            if (_textures.Get(Path.GetDirectoryName(full) ?? _gameData, Path.GetFileName(full)) is not { } texture)
                continue;
            var surfaces = SurfacesUnder(clone, edit.Transforms);
            Texture2D? dominant = null;
            if (edit.Transforms.Count == 0)
            {
                var weight = new Dictionary<Texture2D, int>();
                foreach (var s in surfaces)
                    if (s.Material.AlbedoTexture is { } t)
                        weight[t] = weight.GetValueOrDefault(t) + s.Vertices;
                var best = -1;
                foreach (var pair in weight)
                    if (pair.Value > best)
                    {
                        best = pair.Value;
                        dominant = pair.Key;
                    }
                if (dominant is null)
                    continue;
            }
            foreach (var s in surfaces)
            {
                if (dominant is not null && !ReferenceEquals(s.Material.AlbedoTexture, dominant))
                    continue;
                var key = (s.Material.GetInstanceId(), url);
                if (!_materials.TryGetValue(key, out var skinned))
                {
                    skinned = (StandardMaterial3D)s.Material.Duplicate();
                    skinned.AlbedoTexture = texture;
                    skinned.AlbedoColor = Colors.White;
                    _materials[key] = skinned;
                }
                s.Instance.SetSurfaceOverrideMaterial(s.Surface, skinned);
                changed++;
            }
        }
        foreach (var edit in state.MaterialList)
        {
            if (ParseColour(edit.Colour) is not { } colour)
                continue;
            var tag = "#colour=" + colour.ToHtml();
            foreach (var s in SurfacesUnder(clone, edit.Transforms))
            {
                var key = (s.Material.GetInstanceId(), tag);
                if (!_materials.TryGetValue(key, out var tinted))
                {
                    tinted = (StandardMaterial3D)s.Material.Duplicate();
                    tinted.AlbedoColor = colour;
                    _materials[key] = tinted;
                }
                s.Instance.SetSurfaceOverrideMaterial(s.Surface, tinted);
                changed++;
            }
        }
        return changed;
    }

    private static List<(MeshInstance3D Instance, int Surface, StandardMaterial3D Material, int Vertices)> SurfacesUnder(Node3D clone, IReadOnlyList<string> transforms)
    {
        var surfaces = new List<(MeshInstance3D Instance, int Surface, StandardMaterial3D Material, int Vertices)>();
        if (transforms.Count == 0)
        {
            Collect(clone, surfaces);
            return surfaces;
        }
        foreach (var name in transforms)
            if (GodotClipTree.Find(clone, name) is { } root && root.Visible)
            {
                if (root is MeshInstance3D { Mesh: { } mesh } own)
                    for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                        if (own.GetActiveMaterial(i) is StandardMaterial3D material && mesh is ArrayMesh array)
                            surfaces.Add((own, i, material, array.SurfaceGetArrayLen(i)));
                Collect(root, surfaces);
            }
        return surfaces;
    }

    /// <summary>A <c>r, g, b[, a]</c> colour (components 0 to 1), or null when it does not read.</summary>
    public static Color? ParseColour(string? text)
    {
        var parts = text?.Split(',');
        if (parts is null || parts.Length < 3)
            return null;
        var v = new float[4] { 0f, 0f, 0f, 1f };
        for (var i = 0; i < parts.Length && i < 4; i++)
            if (!float.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]))
                return null;
        return new Color(v[0], v[1], v[2], v[3]);
    }

    /// <summary>
    /// Plan 485: a fairing base's variant also paints the base ring: the variant's <c>EXTRA_INFO</c> names the ring's picture (<c>BaseTextureName</c>) and its material
    /// (<c>BaseMaterialName</c>, the ring's own <c>FairingBase</c>); that material's picture is swapped. The shell's panels take the variant's <c>FairingsTextureURL</c>
    /// where they are built (<see cref="FairingShellNodes"/>).
    /// </summary>
    private int ApplyFairingBase(Node3D clone, PartDefinition definition, string? variantName)
    {
        if (definition.Variants is not { } variants || FairingSkin.For(definition, variantName) is not { BaseTextureUrl: { } url } skin)
            return 0;
        var named = false;
        foreach (var pair in variants.Active(variantName).ExtraInfo ?? Array.Empty<KeyValuePair<string, string>>())
            named |= pair.Key == "BaseTextureName";
        if (!named)
            return 0; // the part's own default look: leave the model as built
        var full = Path.Combine(_gameData, url.Replace('/', Path.DirectorySeparatorChar));
        if (_textures.Get(Path.GetDirectoryName(full) ?? _gameData, Path.GetFileName(full)) is not { } texture)
            return 0;
        var materialName = skin.BaseMaterialName ?? "FairingBase";
        var surfaces = new List<(MeshInstance3D Instance, int Surface, StandardMaterial3D Material, int Vertices)>();
        Collect(clone, surfaces);
        var changed = 0;
        foreach (var s in surfaces)
        {
            if (!string.Equals(s.Material.ResourceName, materialName, StringComparison.Ordinal))
                continue;
            var key = (s.Material.GetInstanceId(), url);
            if (!_materials.TryGetValue(key, out var skinned))
            {
                skinned = (StandardMaterial3D)s.Material.Duplicate();
                skinned.AlbedoTexture = texture;
                skinned.AlbedoColor = Colors.White;
                _materials[key] = skinned;
            }
            s.Instance.SetSurfaceOverrideMaterial(s.Surface, skinned);
            changed++;
        }
        return changed;
    }

    private static void Collect(Node node, List<(MeshInstance3D, int, StandardMaterial3D, int)> into)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D { Visible: false })
                continue;
            if (child is MeshInstance3D { Mesh: { } mesh } instance)
            {
                for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                {
                    if (instance.GetActiveMaterial(i) is StandardMaterial3D material && mesh is ArrayMesh array)
                        into.Add((instance, i, material, array.SurfaceGetArrayLen(i)));
                }
            }
            Collect(child, into);
        }
    }
}
