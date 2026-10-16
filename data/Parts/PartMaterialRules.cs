// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>How a part model surface is drawn, whatever the engine (plan 280).</summary>
public enum PartSurfaceMode
{
    /// <summary>Lit and opaque.</summary>
    Opaque,

    /// <summary>Lit, a pixel is dropped below <see cref="PartSurface.Cutoff"/> alpha.</summary>
    AlphaScissor,

    /// <summary>Lit, blended by alpha over what is behind it (alpha taken from <see cref="PartSurface.BaseColor"/> and the texture).</summary>
    AlphaBlend,

    /// <summary>Unlit and added to what is behind it (a light flare, a glow): black adds nothing, so the texture black background is invisible.</summary>
    Additive,

    /// <summary>Unlit and opaque, the texture times <see cref="PartSurface.Tint"/>.</summary>
    Unlit,

    /// <summary>Writes depth and no colour (an occlusion mask).</summary>
    DepthMask,
}

/// <summary>The rule reading of one material: <see cref="PartMaterialRules.Describe"/>.</summary>
/// <param name="Mode">How it is drawn.</param>
/// <param name="Cutoff">The alpha-test threshold (<c>_Cutoff</c>, default 0.5).</param>
/// <param name="BaseColor">RGBA of <c>_Color</c> (default white); used by <see cref="PartSurfaceMode.AlphaBlend"/>.</param>
/// <param name="Tint">RGBA that multiplies an additive or unlit surface (<c>_TintColor</c>, or <c>_EmissiveColor</c> for unlit).</param>
/// <param name="EmissiveColor">RGBA of <c>_EmissiveColor</c> when the material has an <c>_Emissive</c> texture to mask it by, else null.</param>
public sealed record PartSurface(PartSurfaceMode Mode, float Cutoff, float[] BaseColor, float[] Tint, float[]? EmissiveColor);

/// <summary>
/// The rule that turns a part model material record into a drawing mode and its colours (plan 280, the Unity head reading in engine-free form). The family
/// comes from the model loader (<see cref="MaterialData.Family"/>: the old shader index or the new shader name); this only reads the properties each family
/// needs. A head that ignored it drew a light flare (an additive quad on a black background) as an opaque black box.
/// </summary>
public static class PartMaterialRules
{
    /// <summary>The factor the legacy additive particle shader multiplies its tint by.</summary>
    public const float AdditiveGain = 2f;

    /// <summary>The texture property that masks the emissive colour.</summary>
    public const string EmissiveTextureProperty = "_Emissive";

    private static readonly float[] White = { 1f, 1f, 1f, 1f };
    private static readonly float[] AdditiveDefaultTint = { 0.5f, 0.5f, 0.5f, 0.5f };

    /// <summary>Reads a material record.</summary>
    public static PartSurface Describe(MaterialData material)
    {
        if (material is null)
            throw new ArgumentNullException(nameof(material));

        var mode = material.Family switch
        {
            MaterialFamily.Cutout => PartSurfaceMode.AlphaScissor,
            MaterialFamily.Transparent => PartSurfaceMode.AlphaBlend,
            MaterialFamily.Additive => PartSurfaceMode.Additive,
            MaterialFamily.Unlit => PartSurfaceMode.Unlit,
            MaterialFamily.DepthMask => PartSurfaceMode.DepthMask,
            _ => PartSurfaceMode.Opaque,
        };

        var cutoff = 0.5f;
        var baseColor = White;
        float[]? tint = null;
        float[]? emissiveColor = null;
        var hasEmissiveTexture = false;
        foreach (var p in material.Properties)
        {
            var f = p.Floats;
            switch (p.Kind)
            {
                case MaterialPropertyKind.Scalar when p.Name == "_Cutoff" && f is { Length: >= 1 }:
                    cutoff = f[0];
                    break;
                case MaterialPropertyKind.Color when f is { Length: >= 4 }:
                    var rgba = new[] { f[0], f[1], f[2], f[3] };
                    if (p.Name == "_Color") baseColor = rgba;
                    else if (p.Name == "_TintColor") tint = rgba;
                    else if (p.Name == "_EmissiveColor") emissiveColor = rgba;
                    break;
                case MaterialPropertyKind.Texture when p.Name == EmissiveTextureProperty && p.TextureIndex is >= 0:
                    hasEmissiveTexture = true;
                    break;
            }
        }

        // An unlit surface takes either colour name (the old indices 12 and 13 carry _TintColor, some named shaders _EmissiveColor).
        var surfaceTint = mode switch
        {
            PartSurfaceMode.Additive => tint ?? AdditiveDefaultTint,
            PartSurfaceMode.Unlit => tint ?? emissiveColor ?? White,
            _ => tint ?? White,
        };
        return new PartSurface(mode, cutoff, baseColor, surfaceTint, hasEmissiveTexture ? emissiveColor : null);
    }
}
