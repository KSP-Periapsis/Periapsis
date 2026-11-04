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
/// <param name="SpecularColor">RGBA of <c>_SpecColor</c> for a lit surface that names one (plan 400), else null.</param>
/// <param name="Shininess">The <c>_Shininess</c> of a lit surface that names one (the shader's 0.03 to 1 range), else null.</param>
public sealed record PartSurface(PartSurfaceMode Mode, float Cutoff, float[] BaseColor, float[] Tint, float[]? EmissiveColor,
    float[]? SpecularColor = null, float? Shininess = null)
{
    /// <summary>The specular exponent of the legacy lit shaders for a <c>_Shininess</c> value (the shader multiplies it by 128).</summary>
    public const float ShininessExponentScale = 128f;

    /// <summary>
    /// Plan 400: the roughness a physically based head draws the highlight with: the Blinn-Phong exponent <c>128 s</c> as the equivalent GGX alpha
    /// <c>sqrt(2 / (n + 2))</c>, or null when the surface names no shininess.
    /// </summary>
    public float? Roughness => Shininess is { } s ? MathF.Sqrt(2f / (MathF.Max(s, 0.01f) * ShininessExponentScale + 2f)) : null;

    /// <summary>Plan 400: the strength of the highlight in 0..1, the brightness of <see cref="SpecularColor"/> (null when the surface names none).</summary>
    public float? SpecularStrength => SpecularColor is { Length: >= 3 } c ? Math.Clamp((c[0] + c[1] + c[2]) / 3f, 0f, 1f) : null;
}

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

    /// <summary>
    /// Plan 325: the material-table index of submesh <paramref name="k"/> of <paramref name="mesh"/>. The object's renderer list (tag 8) wins; a skinned mesh
    /// (tag 9) carries its own list instead and its object has none, so it was drawn with material 0 (MiniDrill: the dust particle material, a see-through
    /// drill). The Unity head's part loader reads the mesh's own list the same way.
    /// </summary>
    /// <param name="nodeIndices">The object's renderer list, or null.</param>
    /// <param name="mesh">The mesh.</param>
    /// <param name="cursor">The ordinal of the mesh's first submesh within the object's meshes.</param>
    /// <param name="k">The submesh ordinal within the mesh.</param>
    public static int SubmeshMaterial(System.Collections.Generic.IReadOnlyList<int>? nodeIndices, MeshData mesh, int cursor, int k)
    {
        if (nodeIndices is not null)
            return cursor + k < nodeIndices.Count ? nodeIndices[cursor + k] : 0;
        var own = mesh.MaterialIndices;
        if (own is { Length: > 0 })
            return k < own.Length ? own[k] : own[own.Length - 1];
        return 0;
    }

    /// <summary>
    /// Plan 330: whether a mesh is drawn. A collider object (<c>COL_Bell</c>, <c>WingCOL</c>, <c>ColDoor 3</c>, <c>COLL</c> ...) carries a mesh for
    /// its collider but no renderer, so it has no material list and the game never draws it; drawing it with material 0 put a grey low-poly hull
    /// round the Terrier's bell (and round 770 more meshes: wings, intakes, cargo bays). A mesh with no material list of its own, on an object with
    /// none either, is skipped when the object also carries a collision mesh or its name says collider. The interior helper boxes (<c>Anchor</c>, <c>Seat_*</c>, <c>focus_W*</c>, <c>collisionEnhancer</c>) go the same way; the one other renderer-less mesh in the install (<c>DrillBody</c>) kept the old behaviour.
    /// Plan 664: a non-skinned mesh with no material list on an object that also carries a skinned mesh is not drawn either (docs/02 section 8.8.2: a skinned mesh is its own
    /// renderer, a plain mesh needs the object's renderer, and <c>DrillBody</c> has only the first): the large drill drew a second, offset housing from it.
    /// </summary>
    public static bool IsRendered(string? objectName, System.Collections.Generic.IReadOnlyList<int>? nodeIndices,
        System.Collections.Generic.IReadOnlyList<MeshData> objectMeshes, MeshData mesh)
    {
        if (mesh.IsCollision)
            return false;
        if (mesh.IsSkinned || (nodeIndices is { Count: > 0 }) || mesh.MaterialIndices is { Length: > 0 })
            return true;
        // Plan 1472: a mesh on an object with no renderer (no material list, tag 8) is a mesh filter alone, which the original draws nothing for. Third-party models keep helper
        // meshes this way (a landing gear's `Cube` and `Bounds` boxes, the ring of boxes round a service bay: 179 meshes in the modded test copy, none in the stock install, where the
        // collider-name rule below already hid every one). A flat mesh list with no object (objectName null) has no object to ask and keeps the rule below.
        if (objectName is not null)
            return false;
        foreach (var other in objectMeshes)
            if (other.IsCollision || other.IsSkinned)
                return false;
        return !LooksLikeCollider(objectName);
    }

    private static readonly System.Text.RegularExpressions.Regex ColliderName = new(
        @"collider|collisionEnhancer|^(anchor|seat_|focus_)|^col(l|door|walls)?([ _\d]|$)|col(l)?[\d _]*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Whether an object name is a collider's (see <see cref="IsRendered"/>).</summary>
    public static bool LooksLikeCollider(string? name) => !string.IsNullOrEmpty(name) && ColliderName.IsMatch(name);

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
        float[]? specColor = null;
        float? shininess = null;
        var hasEmissiveTexture = false;
        var hasBaseColor = false;
        foreach (var p in material.Properties)
        {
            var f = p.Floats;
            switch (p.Kind)
            {
                case MaterialPropertyKind.Scalar when p.Name == "_Cutoff" && f is { Length: >= 1 }:
                    cutoff = f[0];
                    break;
                case MaterialPropertyKind.Scalar when p.Name == "_Shininess" && f is { Length: >= 1 }:
                    shininess = f[0];
                    break;
                case MaterialPropertyKind.Color when f is { Length: >= 4 }:
                    var rgba = new[] { f[0], f[1], f[2], f[3] };
                    if (p.Name == "_Color") { baseColor = rgba; hasBaseColor = true; }
                    else if (p.Name == "_TintColor") tint = rgba;
                    else if (p.Name == "_EmissiveColor") emissiveColor = rgba;
                    else if (p.Name == "_SpecColor") specColor = rgba;
                    break;
                case MaterialPropertyKind.Texture when p.Name == EmissiveTextureProperty && p.TextureIndex is >= 0:
                    hasEmissiveTexture = true;
                    break;
            }
        }

        // An unlit surface takes any of the colour names (_TintColor, _Color, or _EmissiveColor for some named shaders).
        var surfaceTint = mode switch
        {
            PartSurfaceMode.Additive => tint ?? AdditiveDefaultTint,
            PartSurfaceMode.Unlit => tint ?? (hasBaseColor ? baseColor : null) ?? emissiveColor ?? White,
            _ => tint ?? White,
        };
        var lit = mode is PartSurfaceMode.Opaque or PartSurfaceMode.AlphaScissor or PartSurfaceMode.AlphaBlend;
        return new PartSurface(mode, cutoff, baseColor, surfaceTint, hasEmissiveTexture ? emissiveColor : null,
            lit ? specColor : null, lit && specColor is not null ? shininess : null);
    }
}
