// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 351: distance haze on the ground and the sea. The rules are <see cref="Periapsis.Sim.Presentation.AerialPerspectiveRules"/>; this file holds the global shader parameters the terrain and water
/// shaders read, and the GLSL they and the far globe include. A surface's lit colour is multiplied by one minus the haze and the haze colour added as emission, so the haze is applied after lighting
/// without Godot's scene fog (one value for the whole frame, which cannot follow the camera's height over the ground). Plan 523: the space centre's opaque buildings and ground take the same haze through <see cref="Overlay"/>, a second pass; craft are not hazed (within a few kilometres, the haze is a few per cent).
/// Plan 389: the optical depth is the air density integrated along the view ray, clipped to the air shell, so the planet keeps its haze seen from space; the globe of any body takes its own body's numbers.
/// </summary>
public static class HazeShader
{
    private static bool _added;

    /// <summary>
    /// One body's haze, as the shaders read it. <c>A</c> = (sea-level extinction, scale height, camera altitude, raw-opacity ceiling); <c>B</c> = (body radius, air depth, space fraction for the colour, strength).
    /// </summary>
    public readonly record struct Params(Vector4 A, Vector4 B, Vector3 UpWorld, Vector3 SunWorld, Vector3 Colour)
    {
        public static Params None => new(new Vector4(0f, 8400f, 0f, 0.7f), new Vector4(600000f, 70000f, 0f, 0f), Vector3.Up, Vector3.Up, Vector3.Zero);
    }

    /// <summary>Registers the global parameters (once). Must run before a shader that declares them is compiled.</summary>
    public static void EnsureGlobals()
    {
        if (_added)
            return;
        _added = true;
        var n = Params.None;
        RenderingServer.GlobalShaderParameterAdd("haze_a", RenderingServer.GlobalShaderParameterType.Vec4, n.A);
        RenderingServer.GlobalShaderParameterAdd("haze_b", RenderingServer.GlobalShaderParameterType.Vec4, n.B);
        RenderingServer.GlobalShaderParameterAdd("haze_up", RenderingServer.GlobalShaderParameterType.Vec3, n.UpWorld);
        RenderingServer.GlobalShaderParameterAdd("haze_sun", RenderingServer.GlobalShaderParameterType.Vec3, n.SunWorld);
        RenderingServer.GlobalShaderParameterAdd("haze_col", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0.5f, 0.6f, 0.8f));
    }

    private const string OverlayCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never;
uniform float overlay_on = 1.0;
" + Chunk + @"
void fragment() {
    float h = haze_opacity(VERTEX, VIEW_MATRIX);
    if (h < 0.002 || overlay_on < 0.5) { discard; }
    ALBEDO = haze_colour(VERTEX, VIEW_MATRIX);
    ALPHA = h;
}
";

    private static ShaderMaterial? _overlay;

    /// <summary>
    /// Plan 523: the terrain's haze as a second pass (<c>Material.NextPass</c>) for a surface whose own material is a StandardMaterial3D, which cannot carry shader code. The pass blends the haze colour over
    /// the lit surface by the haze opacity: the lit colour times one minus the haze plus the haze colour times the haze, the terrain's own result, with the same functions and globals. One shared material.
    /// </summary>
    public static ShaderMaterial? Overlay()
    {
        if (_overlay is not null)
            return _overlay;
        // A measurement knob (plan 523): PERIAPSIS_HAZE_OVERLAY=0 builds the buildings without the pass, the "before" of a frame-time comparison.
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_HAZE_OVERLAY") == "0")
            return null;
        EnsureGlobals();
        _overlay = new ShaderMaterial { Shader = new Shader { Code = OverlayCode, ResourceName = "HazeOverlay" }, ResourceName = "HazeOverlay" };
        return _overlay;
    }

    /// <summary>A harness knob: draws the second pass or not (the buildings' haze), to take a picture of the building with and without it.</summary>
    public static void SetOverlayEnabled(bool on) => Overlay()?.SetShaderParameter("overlay_on", on ? 1f : 0f);

    /// <summary>Sets this frame's haze for the camera's own body (the terrain and the water read it; extinction 0 = none).</summary>
    public static void Set(Params p)
    {
        EnsureGlobals();
        RenderingServer.GlobalShaderParameterSet("haze_a", p.A);
        RenderingServer.GlobalShaderParameterSet("haze_b", p.B);
        RenderingServer.GlobalShaderParameterSet("haze_up", p.UpWorld);
        RenderingServer.GlobalShaderParameterSet("haze_sun", p.SunWorld);
        RenderingServer.GlobalShaderParameterSet("haze_col", p.Colour);
    }

    /// <summary>Sets one far globe's own haze (its body's air; the globe shader declares the <c>hz_*</c> uniforms that <see cref="GlobeChunk"/> reads).</summary>
    public static void SetOnMaterial(ShaderMaterial material, Params p)
    {
        material.SetShaderParameter("hz_a", p.A);
        material.SetShaderParameter("hz_b", p.B);
        material.SetShaderParameter("hz_up", p.UpWorld);
        material.SetShaderParameter("hz_sun", p.SunWorld);
        material.SetShaderParameter("hz_col", p.Colour);
    }

    /// <summary>
    /// The GLSL functions, parameterised by one body's numbers. <c>haze_tau_for</c> integrates the air density along the view ray from the camera to the surface point, clipped to the air shell
    /// (<see cref="Periapsis.Sim.Presentation.AerialPerspectiveRules.AirPathOpticalDepth"/> is the CPU twin; keep them in step). <c>p</c> is the surface's position relative to the camera, in view space.
    /// </summary>
    private const string Functions = @"
float haze_height(float alt, float rc, float b, float t) {
    float d2 = 2.0 * t * b + t * t;
    float r = sqrt(max(rc * rc + d2, 0.0));
    return alt + d2 / (r + rc);
}

float haze_tau_for(vec3 p, mat4 view_matrix, vec4 a, vec4 hb, vec3 up_world) {
    if (a.x <= 0.0) { return 0.0; }
    float s = length(p);
    if (s < 1.0) { return 0.0; }
    vec3 up_v = normalize((view_matrix * vec4(up_world, 0.0)).xyz);
    float rc = hb.x + a.z;
    float b = rc * dot(up_v, p / s);
    float x = (hb.y - a.z) * (2.0 * hb.x + hb.y + a.z);
    float disc = b * b + x;
    if (disc <= 0.0) { return 0.0; }
    float sq = sqrt(disc);
    float t0 = 0.0;
    float t1 = b >= 0.0 ? x / (b + sq) : sq - b;
    if (x < 0.0) {
        if (b >= 0.0) { return 0.0; }
        t0 = -x / (sq - b);
    }
    float e = min(t1, s);
    if (e <= t0) { return 0.0; }
    float step_len = (e - t0) / 8.0;
    float t = t0;
    float h0 = haze_height(a.z, rc, b, t);
    float e0 = exp(-h0 / a.y);
    float sum = 0.0;
    for (int i = 0; i < 8; i++) {
        t += step_len;
        float h1 = haze_height(a.z, rc, b, t);
        float e1 = exp(-h1 / a.y);
        float dh = (h1 - h0) / a.y;
        sum += abs(dh) < 0.001 ? 0.5 * (e0 + e1) * step_len : step_len * (e0 - e1) / dh;
        h0 = h1;
        e0 = e1;
    }
    return a.x * sum;
}

// The raw opacity (capped) times the strength: AerialPerspectiveRules.Drawn.
float haze_opacity_for(vec3 p, mat4 view_matrix, vec4 a, vec4 hb, vec3 up_world) {
    return min(1.0 - exp(-haze_tau_for(p, view_matrix, a, hb, up_world)), a.w) * hb.w;
}

// The haze colour at a surface point: on the ground the sky colour toward the horizon (already lit by the sun where the camera is); from space (hb.z toward 1) the noon colour, darkened by the sun's
// side of the surface point, so the night side of a planet does not glow.
vec3 haze_colour_for(vec3 p, mat4 view_matrix, vec4 a, vec4 hb, vec3 up_world, vec3 sun_world, vec3 col) {
    vec3 up_v = normalize((view_matrix * vec4(up_world, 0.0)).xyz);
    vec3 sun_v = normalize((view_matrix * vec4(sun_world, 0.0)).xyz);
    vec3 up_p = normalize(up_v * (hb.x + a.z) + p);
    return col * mix(1.0, smoothstep(-0.12, 0.2, dot(up_p, sun_v)), hb.z);
}
";

    /// <summary>The GLSL for the terrain and the water: the camera's own body, from the global parameters. <c>haze_opacity(view-space position, view matrix)</c> and <c>haze_colour(...)</c>.</summary>
    public const string Chunk = @"
global uniform vec4 haze_a;
global uniform vec4 haze_b;
global uniform vec3 haze_up;
global uniform vec3 haze_sun;
global uniform vec3 haze_col;
" + Functions + @"
float haze_opacity(vec3 p, mat4 view_matrix) { return haze_opacity_for(p, view_matrix, haze_a, haze_b, haze_up); }
vec3 haze_colour(vec3 p, mat4 view_matrix) { return haze_colour_for(p, view_matrix, haze_a, haze_b, haze_up, haze_sun, haze_col); }
";

    /// <summary>The GLSL for a far globe: the same functions on the globe's own uniforms (its body's air, seen from wherever the camera is).</summary>
    public const string GlobeChunk = @"
uniform vec4 hz_a = vec4(0.0, 8400.0, 0.0, 0.7);
uniform vec4 hz_b = vec4(600000.0, 70000.0, 0.0, 0.0);
uniform vec3 hz_up = vec3(0.0, 1.0, 0.0);
uniform vec3 hz_sun = vec3(0.0, 1.0, 0.0);
uniform vec3 hz_col = vec3(0.0);
" + Functions + @"
float haze_opacity(vec3 p, mat4 view_matrix) { return haze_opacity_for(p, view_matrix, hz_a, hz_b, hz_up); }
vec3 haze_colour(vec3 p, mat4 view_matrix) { return haze_colour_for(p, view_matrix, hz_a, hz_b, hz_up, hz_sun, hz_col); }
";
}
