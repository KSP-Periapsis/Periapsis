// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Geometry;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 372: the far globe's surface shader. The colour map is drawn as before (same UV transform as the old standard material: plan 349), and the relief maps baked by
/// <see cref="ReliefMapRules"/> tilt the surface normal (slopes east and north in the globe's local frame, so a ridge catches the light) and darken ground the sun is below the
/// horizon of (eight stored horizon angles, interpolated by the sun's compass direction). The shadow is applied to the direct light only, in <c>light()</c>; the ambient light takes
/// a little occlusion from the mean horizon. Until a body's maps are baked (<see cref="ReliefLibrary"/>) <c>relief_on</c> is 0 and the globe is lit as a plain diffuse sphere.
/// </summary>
public static class GlobeShader
{
    private static Shader? _shader;

    public static Shader Shader => _shader ??= MakeShader();

    private static Shader MakeShader()
    {
        HazeShader.EnsureGlobals();
        return new Shader { Code = Code, ResourceName = "GlobeRelief" };
    }

    public static ShaderMaterial CreateMaterial(string name, Texture2D colourMap, Vector3 uvScale, Vector3 uvOffset)
    {
        var material = new ShaderMaterial { Shader = Shader, ResourceName = name };
        material.SetShaderParameter("albedo_tex", colourMap);
        material.SetShaderParameter("uv_scale", new Vector2(uvScale.X, uvScale.Y));
        material.SetShaderParameter("uv_offset", new Vector2(uvOffset.X, uvOffset.Y));
        material.SetShaderParameter("horizon_max", (float)ReliefMapRules.MaxHorizonRadians);
        material.SetShaderParameter("shadow_soft", (float)ReliefMapRules.ShadowSoftnessRadians);
        return material;
    }

    /// <summary>The baked maps on a globe material; <c>relief_on</c> is set separately (it fades in).</summary>
    public static void SetRelief(ShaderMaterial material, Texture2D slope, Texture2D horizonA, Texture2D horizonB)
    {
        material.SetShaderParameter("relief_tex", slope);
        material.SetShaderParameter("horizon_a", horizonA);
        material.SetShaderParameter("horizon_b", horizonB);
    }

    /// <summary>Plan 379: 1 on the globe of the body whose air the haze globals describe (the camera's body), 0 on every other (the haze is that body's air, not theirs).</summary>
    public static void SetHaze(ShaderMaterial material, bool on) => material.SetShaderParameter("haze_on", on ? 1f : 0f);

    public static void SetAmount(ShaderMaterial material, float amount) => material.SetShaderParameter("relief_on", amount);

    /// <summary>
    /// The GLSL both the globe and the terrain shader include (plan 372): the local east/north frame of a unit up vector (east grows with the maps' longitude, atan2(x, -z) of the
    /// body-local position), and the sun's share of light from the stored horizons (<see cref="ReliefMapRules.ShadowFactor"/> and <see cref="ReliefMapRules.HorizonAt"/>'s twin).
    /// The sun, up, east and north must all be in the same frame (view space for the globe, body-local for the terrain).
    /// </summary>
    public const string Chunk = @"
void relief_frame(vec3 p, out vec3 east, out vec3 north) {
    float rho = max(length(p.xz), 0.0001);
    east = vec3(-p.z, 0.0, p.x) / rho;
    north = cross(east, p);
}

// The surface normal from the slopes east and north (metres per metre); a slope past 1.5 (56 degrees) is a map artefact (a cliff of one texel) and is limited.
vec3 relief_normal(vec2 s, vec3 p, vec3 east, vec3 north) {
    float len = length(s);
    if (len > 1.5) { s *= 1.5 / len; }
    return normalize(p - s.x * east - s.y * north);
}

float relief_shadow(vec3 sun, vec3 up, vec3 east, vec3 north, vec4 ha, vec4 hb, float hmax, float soft_w) {
    float elev = asin(clamp(dot(sun, up), -1.0, 1.0));
    float az = atan(dot(sun, east), dot(sun, north));
    float f = (az < 0.0 ? az + 6.2831853 : az) * (8.0 / 6.2831853);
    float fi = floor(f);
    float t = f - fi;
    float hz[8] = float[8](ha.x, ha.y, ha.z, ha.w, hb.x, hb.y, hb.z, hb.w);
    int i0 = int(fi) % 8;
    int i1 = (i0 + 1) % 8;
    float hor = mix(hz[i0], hz[i1], t) * hmax;
    return smoothstep(hor - soft_w, hor + soft_w, elev);
}
";

    private const string Code = @"
shader_type spatial;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D relief_tex : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform sampler2D horizon_a : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform sampler2D horizon_b : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform vec2 uv_scale = vec2(-1.0, -1.0);
uniform vec2 uv_offset = vec2(0.5, 1.0);
uniform float relief_on = 0.0;
uniform float horizon_max = 0.7;
uniform float shadow_soft = 0.05;
uniform float shadow_strength = 1.0;
uniform float ao_strength = 0.6;
uniform float haze_on = 0.0;

" + Chunk + @"
" + HazeShader.Chunk + @"
varying vec3 lp;
varying vec3 v_east;
varying vec3 v_north;
varying vec3 v_up;
varying vec4 h_a;
varying vec4 h_b;

void vertex() {
    lp = VERTEX;
}

void fragment() {
    // The colour map's layout (plan 349), the standard material's UV transform: u' = 0.5 - u, v' = 1 - v of the sphere UV.
    vec2 uv = UV * uv_scale + uv_offset;
    ALBEDO = texture(albedo_tex, uv).rgb;
    ROUGHNESS = 0.95;
    SPECULAR = 0.0;

    // The local frame of the point: up is the direction from the centre, east grows with the maps' longitude (atan2(x, -z) of the Godot-local position), north completes it.
    vec3 p = normalize(lp);
    vec3 east;
    vec3 north;
    relief_frame(p, east, north);
    mat3 to_view = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX);
    vec2 s = texture(relief_tex, uv).rg * relief_on;
    vec3 n = relief_normal(s, p, east, north);
    NORMAL = normalize(to_view * n);
    v_east = normalize(to_view * east);
    v_north = normalize(to_view * north);
    v_up = normalize(to_view * p);
    h_a = texture(horizon_a, uv);
    h_b = texture(horizon_b, uv);
    float mean_h = (h_a.x + h_a.y + h_a.z + h_a.w + h_b.x + h_b.y + h_b.z + h_b.w) * 0.125 * horizon_max;
    AO = 1.0 - ao_strength * relief_on * clamp(sin(mean_h), 0.0, 1.0) * 2.0;
    AO_LIGHT_AFFECT = 0.0;

    // Plan 379: the same distance haze as the terrain and the water (HazeShader.Chunk, the same globals), after lighting, so the ground does not clear when this globe replaces the chunks.
    float haze = haze_on * haze_opacity(VERTEX, VIEW_MATRIX);
    ALBEDO *= 1.0 - haze;
    EMISSION = haze_col * haze;
}

void light() {
    float nl = max(dot(NORMAL, LIGHT), 0.0);
    float sh = 1.0;
    if (relief_on > 0.001) {
        float lit = relief_shadow(LIGHT, v_up, v_east, v_north, h_a, h_b, horizon_max, shadow_soft);
        sh = mix(1.0, lit, shadow_strength * relief_on);
    }
    DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * nl * sh / PI;
}
";
}
