// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>How a placed-scenery material (a facility, the island airfield, an anomaly, a mobile pad) is composited onto what is behind it.</summary>
public enum SceneryDraw
{
    /// <summary>Drawn solid and lit.</summary>
    Opaque,

    /// <summary>Solid where the texture's alpha passes <c>_Cutoff</c>, discarded elsewhere (the shader really is a cutout).</summary>
    Cutout,

    /// <summary>Blended by the texture's alpha over what is behind (window panes, a light flare).</summary>
    AlphaBlend,

    /// <summary>Added to what is behind (a glow quad).</summary>
    Additive,

    /// <summary>A thin layer lying in another surface's plane that darkens or tints it (<c>Diffuse Multiply</c>: grass shading on a deck): the product of the layer and what is behind, by the tint's alpha.</summary>
    Multiply,

    /// <summary>A texture with an alpha channel lying in another surface's plane (paint, scorch, footprints): blended by its alpha and kept out of the ground's depth fight.</summary>
    DecalBlend,
}

/// <summary>
/// Which of the ways in <see cref="SceneryDraw"/> a scenery material is composited, decided by the shader it names (plan 354; the rule is shared by the heads). Plan 320 made the shader decide
/// the alpha cut; this extends the same principle to the other families the placed scenery uses: an overlay shader drawn as a solid covers the surface it is meant to tint (the island's
/// deck was one black slab, because its grass-shading layer lies over the whole deck), a flare billboard drawn as a solid is a red square, and a decal that is not named "decal" (the
/// island's, in a mesh of structures) is a solid white patch. Shader names are data literals the loader must match.
/// </summary>
public static class SceneryMaterialRules
{
    /// <summary>The draw mode of a material from its shader name and properties.</summary>
    public static SceneryDraw DrawOf(MaterialData material)
    {
        Guard.ThrowIfNull(material);
        var shader = material.ShaderName;
        if (shader is null)
        {
            // No shader name read: the material's name and family are all there is (as before plan 354).
            if (material.Name?.Contains("decal", StringComparison.OrdinalIgnoreCase) == true)
                return SceneryDraw.DecalBlend;
            return FromFamily(material.Family, hasCutoff: true);
        }
        if (material.Family == MaterialFamily.Additive)
            return SceneryDraw.Additive;
        // Only the shaders whose blend really is a product (Zero SrcColor, read from the shaders' own render state: `Decal/Multiply`, `Particles/Multiply`). The `Diffuse Multiply` family
        // names a colour multiplied into the texture and is a lit surface (SrcAlpha OneMinusSrcAlpha in the opaque queue, depth written, like `Diffuse`); drawn as a product it turned the
        // island's whole deck black.
        if (shader.Contains("Decal/Multiply", StringComparison.Ordinal) || shader.Contains("Particles/Multiply", StringComparison.Ordinal))
            return SceneryDraw.Multiply;
        if (shader.Contains("Decal", StringComparison.Ordinal))
            return SceneryDraw.DecalBlend;
        if (shader.Contains("MaskedTexture", StringComparison.Ordinal))
            return SceneryDraw.AlphaBlend;
        if (shader.StartsWith("Standard", StringComparison.Ordinal))
        {
            // The engine's Standard shader's rendering mode: 0 opaque, 1 cutout, 2 fade, 3 transparent.
            return Scalar(material, "_Mode") switch
            {
                1 => SceneryDraw.Cutout,
                2 or 3 => SceneryDraw.AlphaBlend,
                _ => SceneryDraw.Opaque,
            };
        }
        if (material.Name?.Contains("decal", StringComparison.OrdinalIgnoreCase) == true && material.Family == MaterialFamily.Opaque)
            return SceneryDraw.DecalBlend;
        return FromFamily(material.Family, hasCutoff: false);
    }

    private static SceneryDraw FromFamily(MaterialFamily family, bool hasCutoff) => family switch
    {
        MaterialFamily.Cutout => SceneryDraw.Cutout,
        MaterialFamily.Transparent => SceneryDraw.AlphaBlend,
        MaterialFamily.Additive => SceneryDraw.Additive,
        _ => hasCutoff ? SceneryDraw.Cutout : SceneryDraw.Opaque,
    };

    /// <summary>A material's scalar property, or 0 when it has none.</summary>
    public static float Scalar(MaterialData material, string name)
    {
        foreach (var p in material.Properties)
        {
            if (p.Kind == MaterialPropertyKind.Scalar && p.Name == name && p.Floats is { Length: >= 1 } f)
                return f[0];
        }
        return 0f;
    }

    /// <summary>
    /// The scale and offset of a texture property (<c>[scaleX, scaleY, offsetX, offsetY]</c>, plan 222), or the identity when the material has none. The texture images are stored
    /// first-row-first like the mesh's V, so these apply as they are.
    /// </summary>
    public static (float ScaleX, float ScaleY, float OffsetX, float OffsetY) TilingOf(MaterialData material, string textureProperty)
    {
        foreach (var p in material.Properties)
        {
            if (p.Kind == MaterialPropertyKind.Texture && p.Name == textureProperty && p.Floats is { Length: >= 4 } f)
                return (f[0], f[1], f[2], f[3]);
        }
        return (1f, 1f, 0f, 0f);
    }
}
