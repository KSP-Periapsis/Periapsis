// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// The facility decals (the pad scorch, the building footprints; plan 287) as a shader with a depth bias (plan 312). A decal lies exactly in the
/// ground's plane, so with a plain depth test it fought the ground and flickered, worse the farther the camera. The original scenery decal shaders
/// carry an <c>Offset</c> (a depth bias) and a later render queue; Godot has no polygon offset, so the vertex stage here moves each vertex toward the
/// camera along its own view ray by a small distance plus a share of its distance. A move along the view ray leaves the vertex on the same pixel, so the
/// decal does not seem to rise off the ground; it only wins the depth test against it. Alpha blend, no depth write, drawn after the ground.
/// </summary>
public static class DecalShader
{
    /// <summary>Fixed part of the bias, metres.</summary>
    public static readonly float BiasMetres = Override("PERIAPSIS_DECAL_BIAS_METRES", 0.02f);

    /// <summary>The share of the view distance added to the bias.</summary>
    public static readonly float BiasPerMetre = Override("PERIAPSIS_DECAL_BIAS_PER_METRE", 0.0006f);

    /// <summary>A harness knob: the environment variable can zero the bias to measure the unbiased look (the <c>decalfight</c> scenario's "before").</summary>
    private static float Override(string variable, float fallback) =>
        float.TryParse(System.Environment.GetEnvironmentVariable(variable), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    // Plan 480: a multiply decal's picture is a dark colour where it is strong and white (or clear) where it is not, with its alpha as the strength: the launch pad's scorch (burn_marks, launchDirt) is
    // a near-black brown. Multiplied by its colour alone, ignoring the alpha, the level 1 pad's burn marks were solid black blobs with hard-edged ragged outlines; the alpha lerps the product toward none.
    private static string Code(string blend) => blend == "blend_mul" ? MultiplyCode : MixCode(blend);

    private const string MultiplyCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mul, skip_vertex_transform;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 tint = vec4(1.0);
uniform vec4 uv_tiling = vec4(1.0, 1.0, 0.0, 0.0);
uniform float bias_metres = 0.02;
uniform float bias_per_metre = 0.0006;
void vertex() {
    vec3 v = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float d = length(v);
    VERTEX = v - (v / max(d, 1e-4)) * (bias_metres + d * bias_per_metre);
}
void fragment() {
    // Plan 496: the strength is the picture's alpha alone; the material's colour tints the product but its alpha is not a factor (the building ambient-occlusion decals are black pictures with an alpha ramp under a material colour of alpha 0, and vanished with it).
    vec4 c = texture(albedo_tex, UV * uv_tiling.xy + uv_tiling.zw);
    ALBEDO = mix(vec3(1.0), c.rgb * tint.rgb, clamp(c.a, 0.0, 1.0));
    ALPHA = 1.0;
}
";

    private static string MixCode(string blend) => @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, " + blend + @", skip_vertex_transform;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 tint = vec4(1.0);
uniform vec4 uv_tiling = vec4(1.0, 1.0, 0.0, 0.0);
uniform float bias_metres = 0.02;
uniform float bias_per_metre = 0.0006;
void vertex() {
    vec3 v = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float d = length(v);
    VERTEX = v - (v / max(d, 1e-4)) * (bias_metres + d * bias_per_metre);
}
void fragment() {
    vec4 c = texture(albedo_tex, UV * uv_tiling.xy + uv_tiling.zw) * tint;
    ALBEDO = c.rgb;
    ALPHA = c.a;
}
";

    private static Shader? _mixShader;
    private static Shader? _mulShader;

    /// <summary>
    /// The overlay material for one texture (null draws a flat white one). <paramref name="multiply"/> darkens or tints what is behind by the colour (plan 354: the island's grass-shading layer)
    /// instead of blending by alpha; <paramref name="tint"/> is the material's colour and opacity, <paramref name="tiling"/> the texture's scale and offset.
    /// </summary>
    public static ShaderMaterial CreateMaterial(string name, Texture2D? texture, bool multiply = false, Color? tint = null, (float ScaleX, float ScaleY, float OffsetX, float OffsetY)? tiling = null)
    {
        Shader shader;
        if (multiply)
            shader = _mulShader ??= new Shader { Code = Code("blend_mul"), ResourceName = "DecalMultiply" };
        else
            shader = _mixShader ??= new Shader { Code = Code("blend_mix"), ResourceName = "Decal" };
        var material = new ShaderMaterial { Shader = shader, ResourceName = name, RenderPriority = 1 };
        material.SetShaderParameter("bias_metres", BiasMetres);
        material.SetShaderParameter("bias_per_metre", BiasPerMetre);
        material.SetShaderParameter("tint", tint ?? Colors.White);
        if (tiling is { } t)
            material.SetShaderParameter("uv_tiling", new Vector4(t.ScaleX, t.ScaleY, t.OffsetX, t.OffsetY));
        if (texture is not null)
            material.SetShaderParameter("albedo_tex", texture);
        return material;
    }
}
