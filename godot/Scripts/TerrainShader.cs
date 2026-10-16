// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Geometry;

namespace Periapsis.GodotHead;

/// <summary>
/// The terrain surface shader (plan 316): the body's colour map (the scaled-space map seen from orbit) is the colour, smoothed with a cubic filter close up so
/// its coarse texels do not show, and tiling detail textures from the install modulate its brightness. The rules (which detail texture by slope and height, tile
/// sizes, strengths, fade distances) are <see cref="TerrainShadingRules"/>; this shader is the arithmetic. The family weights come per vertex in <c>CUSTOM0</c>
/// (rgba = grass, rock, sand, snow) and the tiling position in <c>CUSTOM1</c> (body-local metres modulo <see cref="TerrainShadingRules.TilePeriodMetres"/>), so no
/// rule is repeated in the shader and the tiling does not lose precision at planet scale.
/// </summary>
/// <remarks>
/// A detail texture contributes the ratio of its luminance to its own local (32 texel) average, precomputed on load into a one-channel image, divided by that image's mean, so its average is 1: the detail changes the brightness around the
/// map colour and never its average or its hue. Lit by the sun and environment like the body's sphere, so a view from orbit and one from the ground agree.
/// </remarks>
public static class TerrainShader
{
    /// <summary>The surface-array flags for the two custom arrays: <c>CUSTOM0</c> four floats, <c>CUSTOM1</c> three floats.</summary>
    public static Mesh.ArrayFormat CustomFlags =>
        (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift)
        | (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift);

    private static Shader? _shader;

    public static Shader Shader => _shader ??= new Shader { Code = Code, ResourceName = "TerrainShading" };

    /// <summary>A material for one body from its colour map and the four detail textures (a null one stays white: no modulation from that family).</summary>
    public static ShaderMaterial CreateMaterial(string name, Texture2D map, Texture2D?[] detail, float[] meanLuminance)
    {
        var material = new ShaderMaterial { Shader = Shader, ResourceName = name };
        material.SetShaderParameter("map_tex", map);
        var names = new[] { "grass_tex", "rock_tex", "sand_tex", "snow_tex" };
        for (var i = 0; i < 4 && i < detail.Length; i++)
            if (detail[i] is { } texture)
                material.SetShaderParameter(names[i], texture);
        material.SetShaderParameter("detail_mean", new Vector4(meanLuminance[0], meanLuminance[1], meanLuminance[2], meanLuminance[3]));
        material.SetShaderParameter("fine_tile", new Vector4(
            (float)TerrainShadingRules.FineTileMetres[0], (float)TerrainShadingRules.FineTileMetres[1],
            (float)TerrainShadingRules.FineTileMetres[2], (float)TerrainShadingRules.FineTileMetres[3]));
        material.SetShaderParameter("coarse_factor", (float)TerrainShadingRules.CoarseTileFactor);
        material.SetShaderParameter("fine_strength", new Vector4(
            (float)TerrainShadingRules.FineStrength[0], (float)TerrainShadingRules.FineStrength[1],
            (float)TerrainShadingRules.FineStrength[2], (float)TerrainShadingRules.FineStrength[3]));
        material.SetShaderParameter("coarse_strength", new Vector4(
            (float)TerrainShadingRules.CoarseStrength[0], (float)TerrainShadingRules.CoarseStrength[1],
            (float)TerrainShadingRules.CoarseStrength[2], (float)TerrainShadingRules.CoarseStrength[3]));
        material.SetShaderParameter("fine_fade", new Vector2((float)TerrainShadingRules.FineFadeNear, (float)TerrainShadingRules.FineFadeFar));
        material.SetShaderParameter("coarse_fade", new Vector2((float)TerrainShadingRules.CoarseFadeNear, (float)TerrainShadingRules.CoarseFadeFar));
        material.SetShaderParameter("smooth_fade", new Vector2((float)TerrainShadingRules.SmoothFadeNear, (float)TerrainShadingRules.SmoothFadeFar));
        return material;
    }

    /// <summary>Harness switches: the colour alone as emission (no lighting), the detail layers and the colour-map smoothing.</summary>
    public static void SetModes(ShaderMaterial material, bool albedoOnly, bool detail, bool smoothing)
    {
        material.SetShaderParameter("debug_albedo", albedoOnly ? 1.0f : 0.0f);
        material.SetShaderParameter("detail_on", detail ? 1.0f : 0.0f);
        material.SetShaderParameter("smooth_on", smoothing ? 1.0f : 0.0f);
    }

    private const string Code = @"
shader_type spatial;

uniform sampler2D map_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D rock_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D sand_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D snow_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform vec4 detail_mean = vec4(1.0);
uniform vec4 fine_tile = vec4(4.0, 8.0, 4.0, 8.0);
uniform float coarse_factor = 16.0;
uniform vec4 fine_strength = vec4(0.55, 0.75, 0.5, 0.4);
uniform vec4 coarse_strength = vec4(0.3, 0.4, 0.25, 0.2);
uniform vec2 fine_fade = vec2(60.0, 700.0);
uniform vec2 coarse_fade = vec2(500.0, 6000.0);
uniform vec2 smooth_fade = vec2(1500.0, 8000.0);
uniform float detail_on = 1.0;
uniform float smooth_on = 1.0;
uniform float debug_albedo = 0.0;

varying vec4 fam;
varying vec3 tile_pos;
varying vec3 mnormal;

void vertex() {
    fam = CUSTOM0;
    tile_pos = CUSTOM1.xyz;
    mnormal = NORMAL;
}

// Cubic B-spline filtering of the colour map with four bilinear taps: smooth, and it keeps the map's mean.
vec3 map_smooth(vec2 uv) {
    vec2 size = vec2(textureSize(map_tex, 0));
    vec2 coord = uv * size - 0.5;
    vec2 i = floor(coord);
    vec2 f = coord - i;
    vec2 f2 = f * f;
    vec2 f3 = f2 * f;
    vec2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0;
    vec2 w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
    vec2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0;
    vec2 w3 = f3 / 6.0;
    vec2 g0 = w0 + w1;
    vec2 g1 = w2 + w3;
    vec2 h0 = (i - 1.0 + 0.5 + w1 / g0) / size;
    vec2 h1 = (i + 1.0 + 0.5 + w3 / g1) / size;
    vec3 t00 = texture(map_tex, vec2(h0.x, h0.y)).rgb;
    vec3 t10 = texture(map_tex, vec2(h1.x, h0.y)).rgb;
    vec3 t01 = texture(map_tex, vec2(h0.x, h1.y)).rgb;
    vec3 t11 = texture(map_tex, vec2(h1.x, h1.y)).rgb;
    vec3 row0 = mix(t10, t00, g0.x / (g0.x + g1.x));
    vec3 row1 = mix(t11, t01, g0.x / (g0.x + g1.x));
    return mix(row1, row0, g0.y / (g0.y + g1.y));
}

// One family's detail value at a tile size: the triplanar lookup of the detail image (a high-pass luminance ratio, see BodyNodes), over its mean so a patch averages 1.
float detail_value(sampler2D t, float mean_ratio, vec3 p, vec3 dx, vec3 dy, vec3 w, float tile) {
    float d = 0.0;
    float used = 0.0;
    if (w.x > 0.02) { used += w.x; d += w.x * textureGrad(t, p.yz / tile, dx.yz / tile, dy.yz / tile).r; }
    if (w.y > 0.02) { used += w.y; d += w.y * textureGrad(t, p.xz / tile, dx.xz / tile, dy.xz / tile).r; }
    if (w.z > 0.02) { used += w.z; d += w.z * textureGrad(t, p.xy / tile, dx.xy / tile, dy.xy / tile).r; }
    return d / (max(used, 0.001) * mean_ratio);
}

void fragment() {
    float dist = length(VERTEX);
    vec3 tdx = dFdx(tile_pos);
    vec3 tdy = dFdy(tile_pos);
    float smooth_f = (1.0 - smoothstep(smooth_fade.x, smooth_fade.y, dist)) * smooth_on;
    vec3 base = texture(map_tex, UV).rgb;
    if (smooth_f > 0.001) {
        base = mix(base, map_smooth(UV), smooth_f);
    }

    float fine_f = (1.0 - smoothstep(fine_fade.x, fine_fade.y, dist)) * detail_on;
    float coarse_f = (1.0 - smoothstep(coarse_fade.x, coarse_fade.y, dist)) * detail_on;
    float m = 1.0;
    if (fine_f > 0.001 || coarse_f > 0.001) {
        vec3 w = pow(abs(normalize(mnormal)), vec3(4.0));
        w /= (w.x + w.y + w.z);
        vec4 f = fam;
        float fine_sum = 0.0;
        float coarse_sum = 0.0;
        if (f.x > 0.01) {
            fine_sum += f.x * fine_strength.x * (detail_value(grass_tex, detail_mean.x, tile_pos, tdx, tdy, w, fine_tile.x) - 1.0);
            coarse_sum += f.x * coarse_strength.x * (detail_value(grass_tex, detail_mean.x, tile_pos, tdx, tdy, w, fine_tile.x * coarse_factor) - 1.0);
        }
        if (f.y > 0.01) {
            fine_sum += f.y * fine_strength.y * (detail_value(rock_tex, detail_mean.y, tile_pos, tdx, tdy, w, fine_tile.y) - 1.0);
            coarse_sum += f.y * coarse_strength.y * (detail_value(rock_tex, detail_mean.y, tile_pos, tdx, tdy, w, fine_tile.y * coarse_factor) - 1.0);
        }
        if (f.z > 0.01) {
            fine_sum += f.z * fine_strength.z * (detail_value(sand_tex, detail_mean.z, tile_pos, tdx, tdy, w, fine_tile.z) - 1.0);
            coarse_sum += f.z * coarse_strength.z * (detail_value(sand_tex, detail_mean.z, tile_pos, tdx, tdy, w, fine_tile.z * coarse_factor) - 1.0);
        }
        if (f.w > 0.01) {
            fine_sum += f.w * fine_strength.w * (detail_value(snow_tex, detail_mean.w, tile_pos, tdx, tdy, w, fine_tile.w) - 1.0);
            coarse_sum += f.w * coarse_strength.w * (detail_value(snow_tex, detail_mean.w, tile_pos, tdx, tdy, w, fine_tile.w * coarse_factor) - 1.0);
        }
        m = (1.0 + fine_sum * fine_f) * (1.0 + coarse_sum * coarse_f);
    }

    vec3 colour = base * max(m, 0.0);
    ROUGHNESS = 0.95;
    if (debug_albedo > 0.5) {
        ALBEDO = vec3(0.0);
        SPECULAR = 0.0;
        EMISSION = colour;
    } else {
        ALBEDO = colour;
    }
}
";
}
