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

    private const string Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, skip_vertex_transform;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float bias_metres = 0.02;
uniform float bias_per_metre = 0.0006;
void vertex() {
    vec3 v = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float d = length(v);
    VERTEX = v - (v / max(d, 1e-4)) * (bias_metres + d * bias_per_metre);
}
void fragment() {
    vec4 c = texture(albedo_tex, UV);
    ALBEDO = c.rgb;
    ALPHA = c.a;
}
";

    private static Shader? _shader;

    /// <summary>The decal material for one texture (null draws a flat white decal, as before).</summary>
    public static ShaderMaterial CreateMaterial(string name, Texture2D? texture)
    {
        _shader ??= new Shader { Code = Code, ResourceName = "Decal" };
        var material = new ShaderMaterial { Shader = _shader, ResourceName = name, RenderPriority = 1 };
        material.SetShaderParameter("bias_metres", BiasMetres);
        material.SetShaderParameter("bias_per_metre", BiasPerMetre);
        if (texture is not null)
            material.SetShaderParameter("albedo_tex", texture);
        return material;
    }
}
