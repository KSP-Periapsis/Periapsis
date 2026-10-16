// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// The space-centre ground splat in Godot (plan 280, the Godot form of the Unity head's <c>Periapsis/GroundSplat</c>): the shared
/// <see cref="GroundSplatRules"/> arithmetic in a spatial shader. The tarmac and both grass textures tile per metre in the site plane, which
/// the mesh builder bakes into <c>CUSTOM0.xy</c> (the Godot scene origin is camera-relative, so a world position in the shader is not the site's); the
/// blend mask is read at the mesh's second texture coordinate; the near grass fades into the far with the view distance. Lit by the sun and the
/// environment like every other surface, so the sun's shadows fall on it.
/// </summary>
public static class GroundSplatShader
{
    /// <summary>The surface-array index of the site-plane coordinates: <c>CUSTOM0</c>, two floats per vertex.</summary>
    public const Mesh.ArrayType SitePlaneArray = Mesh.ArrayType.Custom0;

    /// <summary>The surface flags that declare <see cref="SitePlaneArray"/> as two floats.</summary>
    public static Mesh.ArrayFormat SitePlaneFlags =>
        (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);

    private static Shader? _shader;

    /// <summary>The ground shader (one instance, shared by every ground material).</summary>
    public static Shader Shader => _shader ??= new Shader { Code = Code, ResourceName = "GroundSplat" };

    /// <summary>A material of the family from its parameters; textures are set by the caller (a missing one stays white).</summary>
    public static ShaderMaterial CreateMaterial(string name, GroundSplatParameters p, Texture2D? mask, Texture2D? near, Texture2D? far, Texture2D? tarmac)
    {
        var material = new ShaderMaterial { Shader = Shader, ResourceName = name };
        if (mask is not null) material.SetShaderParameter("mask_tex", mask);
        if (near is not null) material.SetShaderParameter("near_tex", near);
        if (far is not null) material.SetShaderParameter("far_tex", far);
        if (tarmac is not null) material.SetShaderParameter("tarmac_tex", tarmac);
        material.SetShaderParameter("tiling", p.Tiling);
        material.SetShaderParameter("near_tiling", p.NearGrassTiling);
        material.SetShaderParameter("far_tiling", p.FarGrassTiling);
        material.SetShaderParameter("cutoff", p.Cutoff);
        material.SetShaderParameter("soft_edge", GroundSplatRules.SoftEdge);
        material.SetShaderParameter("far_blend_distance", p.FarGrassBlendDistance);
        material.SetShaderParameter("terrain_tint", new Color(p.Color[0], p.Color[1], p.Color[2]));
        material.SetShaderParameter("grass_tint", new Color(p.GrassColor[0], p.GrassColor[1], p.GrassColor[2]));
        material.SetShaderParameter("tarmac_tint", new Color(p.TarmacColor[0], p.TarmacColor[1], p.TarmacColor[2]));
        return material;
    }

    private const string Code = @"
shader_type spatial;

uniform sampler2D mask_tex : filter_linear_mipmap, repeat_enable, hint_default_white;
uniform sampler2D near_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D far_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D tarmac_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform float tiling = 1.0;
uniform float near_tiling = 1.0;
uniform float far_tiling = 1.0;
uniform float cutoff = 0.5;
uniform float soft_edge = 0.05;
uniform float far_blend_distance = 125.0;
uniform vec3 terrain_tint : source_color = vec3(1.0);
uniform vec3 grass_tint : source_color = vec3(1.0);
uniform vec3 tarmac_tint : source_color = vec3(1.0);

varying vec2 site_pos;

void vertex() {
    site_pos = CUSTOM0.xy;
}

void fragment() {
    float mask = texture(mask_tex, UV2).r;
    float split = smoothstep(cutoff - soft_edge, cutoff + soft_edge, mask);
    vec3 tarmac = texture(tarmac_tex, site_pos * tiling).rgb;
    vec3 near_grass = texture(near_tex, site_pos * near_tiling).rgb;
    vec3 far_grass = texture(far_tex, site_pos * far_tiling).rgb;
    float far_weight = clamp(length(VERTEX) / max(far_blend_distance, 0.001), 0.0, 1.0);
    vec3 grass = mix(near_grass, far_grass, far_weight) * grass_tint * terrain_tint;
    ALBEDO = mix(grass, tarmac * tarmac_tint, split);
    ROUGHNESS = 0.95;
    SPECULAR = 0.0;
}
";
}
