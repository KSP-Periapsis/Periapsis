// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>
/// The project-authored shaders of the effects (plan 277): the engine plume and the smoke puff. No textures; nothing from the install. The plume
/// is the Godot form of the Unity head's <c>Periapsis/EnginePlume</c> (plan 241): a flared tube along local -Y, additive, a bright core seen through
/// the middle, a hot zone at the nozzle, shock diamonds in dense air and two octaves of scrolling noise. Looks need not match the Unity head's
/// pixel for pixel; the regimes and sizes do (<see cref="Periapsis.Sim.Presentation.ExhaustRules"/>).
/// </summary>
public static class EffectShaders
{
    /// <summary>Plume: <c>UV.x</c> around the tube, <c>UV.y</c> along it (0 at the nozzle, 1 at the tail).</summary>
    public const string Plume = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec3 core_color = vec3(1.0, 0.9, 0.7);
uniform vec3 edge_color = vec3(1.0, 0.5, 0.1);
uniform float intensity = 1.0;
uniform float diamonds = 0.0;
uniform float diamond_count = 5.0;
uniform float noise_speed = 3.0;
uniform float spread = 1.5;
// Plan 414: how far the plume has over-expanded in thin air (0..1): the fan fades toward its rim and its tail, so a wide plume stays soft.
uniform float expand = 0.0;
// Plan 436 (owner, by eye): how fast the vacuum fan thins toward its rim, and the pale white its edges fade to.
const float FAN_RIM_EXPONENT = 4.2;
const vec3 FAN_EDGE_WHITE = vec3(0.92, 0.95, 1.0);
// Plan 566: a white-hot spot at the bell exit.
const vec3 NEAR_WHITE = vec3(1.0, 0.96, 0.88);
uniform float near_gain = 0.0;
uniform float near_len = 0.1;
// Plan 377: a plug nozzle's silhouette (AerospikeRules.RadiusFactor): eased in to a waist, then a column.
uniform float ring_shape = 0.0;
uniform float waist_t = 0.15;
uniform float k_waist = 0.3;
uniform float k_col = 0.3;
uniform float k_tail = 0.3;

varying float v_facing;
varying vec2 v_uv;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Plan 590: periodic in x (cells wrap every per), so the noise joins where UV.x runs from 1 back to 0 around the tube (no seam).
float tube_noise(vec2 p, float per) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float x0 = mod(i.x, per);
    float x1 = mod(i.x + 1.0, per);
    return mix(mix(hash(vec2(x0, i.y)), hash(vec2(x1, i.y)), u.x),
               mix(hash(vec2(x0, i.y + 1.0)), hash(vec2(x1, i.y + 1.0)), u.x), u.y);
}

void vertex() {
    float along = clamp(UV.y, 0.0, 1.0);
    float flare = mix(1.0, spread, sqrt(along));
    // Sea-level cells: the plume swells between the shock diamonds (the bulge peaks halfway between them) and is pinched at each one.
    float cell = sin(fract(along * diamond_count) * 3.14159265);
    float cell_fade = clamp(1.0 - along * 1.4, 0.0, 1.0);
    flare *= 1.0 + 0.08 * clamp(diamonds / 1.5, 0.0, 1.0) * cell * cell * cell_fade;
    if (ring_shape > 0.5) {
        float u = clamp(along / max(waist_t, 0.001), 0.0, 1.0);
        float e = u * u * (3.0 - 2.0 * u);
        float g = clamp((along - waist_t) / max(1.0 - waist_t, 0.001), 0.0, 1.0);
        float after = k_waist + (k_col - k_waist) * (1.0 - exp(-6.0 * g)) + (k_tail - k_col) * g;
        flare = along <= waist_t ? 1.0 + (k_waist - 1.0) * e : after;
    }
    VERTEX.xz *= flare;
    v_uv = UV;
    vec3 n = normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
    vec3 view_pos = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_facing = abs(dot(n, normalize(-view_pos)));
}

void fragment() {
    float along = clamp(v_uv.y, 0.0, 1.0);
    // Seen face-on the tube shows its middle (the core); seen edge-on its rim, thin and faint.
    float core = pow(clamp(v_facing, 0.0, 1.0), ring_shape > 0.5 ? 2.4 : 0.6);
    float fade = pow(clamp(1.0 - along, 0.0, 1.0), 1.6 + 0.9 * expand);
    // Plan 414: the over-expanded fan thins toward the rim (the core near the nozzle keeps its brightness).
    // Plan 436: the vacuum fan is fainter toward its rim and its edges go pale white.
    float rim = mix(1.0, pow(clamp(v_facing, 0.0, 1.0), FAN_RIM_EXPONENT), expand * smoothstep(0.0, 0.4, along));
    float hot = exp(-along * 10.0);
    vec2 p = vec2(v_uv.x * 6.0, along * 4.0 - TIME * noise_speed);
    // Plan 590: octave one has 6 cells around the tube, octave two 12 (a whole multiple), both periodic.
    float n = 0.65 + 0.35 * (0.6 * tube_noise(p, 6.0) + 0.4 * tube_noise(vec2(p.x * 2.0, p.y * 2.3) + vec2(7.1, 7.1), 12.0));
    float bands = 0.5 + 0.5 * cos(along * diamond_count * 6.2831853);
    float dia = 1.0 + diamonds * pow(clamp(bands, 0.0, 1.0), 6.0) * (1.0 - along);
    vec3 colour = mix(edge_color, core_color, clamp(core + hot, 0.0, 1.0));
    colour = mix(colour, FAN_EDGE_WHITE, expand * smoothstep(0.0, 0.4, along) * sqrt(1.0 - clamp(v_facing, 0.0, 1.0)) * (1.0 - hot));
    float edge = smoothstep(0.0, 0.45, clamp(v_facing, 0.0, 1.0));
    // Plan 566: the brightest part is the bell exit, white-hot, and it fades smoothly over about one to two bell widths (near_len, as a fraction of the length).
    float near = near_gain * exp(-along / max(near_len, 0.005));
    colour = mix(colour, NEAR_WHITE, clamp(near, 0.0, 1.0) * core);
    float brightness = intensity * edge * (fade * (0.35 + 0.65 * core) * rim * n * dia + hot * 1.5 * core + near * core * 2.2);
    ALBEDO = max(colour * brightness, vec3(0.0));
}
";

    /// <summary>
    /// Plan 570 (owner design choice, 2026-10-23, an improvement on the original): the kerosene plume. The same tube and brightness as <see cref="Plume"/>, but blended
    /// (not added) so it can be opaque and can carry dark streaks: alpha 1 and white at the bell exit, turning translucent and warm along the plume; sooty streaks,
    /// low-frequency noise scrolling downstream and drifting in and out, mostly in the outer layer, fewer in vacuum (the <c>expand</c> uniform). Built from the
    /// additive source so the shape and the brightness stay one code.
    /// </summary>
    public static readonly string PlumeLiquid = Plume
        .Replace("render_mode blend_add,", "render_mode blend_mix,")
        .Replace("float value_noise(vec2 p) {", @"float soot_noise(vec2 p) {
    // Periodic in x (8 cells around the tube) so the streaks have no seam.
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    vec2 a = vec2(mod(i.x, 8.0), i.y);
    vec2 b = vec2(mod(i.x + 1.0, 8.0), i.y);
    return mix(mix(hash(a), hash(b), u.x), mix(hash(a + vec2(0.0, 1.0)), hash(b + vec2(0.0, 1.0)), u.x), u.y);
}

float value_noise(vec2 p) {")
        .Replace("    ALBEDO = max(colour * brightness, vec3(0.0));", @"    // Warmer along the plume: white at the exit, yellow then orange downstream.
    colour = mix(colour, mix(edge_color, vec3(1.0, 0.62, 0.2), 0.6), smoothstep(0.02, 0.25, along) * 0.9);
    vec3 emit = max(colour * brightness * 0.8, vec3(0.0));
    float m = max(emit.r, max(emit.g, emit.b));
    float face = smoothstep(0.0, 0.35, clamp(v_facing, 0.0, 1.0));
    // Opaque and white at the exit, fading over the same one to two bell widths as the hot spot.
    // Plan 580: a full plateau over the first ~2 bell widths (near_len is 0.75 widths), across the whole width (only the very silhouette thins), then a smooth fade.
    float opaque = near_gain * (1.0 - smoothstep(1.6 * near_len, 3.6 * near_len, along)) * smoothstep(0.0, 0.06, clamp(v_facing, 0.0, 1.0));
    // Soot: two low-frequency fields, one scrolling downstream and one drifting, so streaks form and fade; mostly the outer layer, fewer in vacuum.
    float s1 = soot_noise(vec2(v_uv.x * 8.0, along * 7.0 - TIME * 16.0));
    float s2 = soot_noise(vec2(v_uv.x * 8.0 + 3.1, along * 4.0 - TIME * 7.0 + 5.3 + 0.8 * sin(TIME * 0.9)));
    float streak = smoothstep(0.38, 0.6, 0.55 * s1 + 0.45 * s2);
    float outer = 0.6 + 0.4 * (1.0 - clamp(v_facing, 0.0, 1.0));
    float zone = smoothstep(1.8 * near_len, 3.8 * near_len, along) *(1.0 - smoothstep(0.6, 0.97, along));
    float soot = streak * outer * zone * face * mix(1.0, 0.3, expand) * near_gain;
    float base_alpha = min(m * 0.85, 0.85);
    vec3 hue = colour * min(1.0, 0.7 + m);
    hue = mix(min(hue, vec3(1.0)), NEAR_WHITE, opaque);
    hue = mix(hue, vec3(0.03, 0.025, 0.02), clamp(soot * 1.8, 0.0, 0.92));
    float alpha = max(base_alpha, max(opaque, soot * 0.85));
    ALBEDO = hue;
    ALPHA = clamp(alpha, 0.0, 1.0);");

    /// <summary>
    /// Plan 597 (owner design choice, 2026-10-24, realism over the original): the hydrolox plume (the "Poodle", "Skiff", "Rhino" and "Vector"). The shape and the noise of <see cref="Plume"/>, blended:
    /// nearly transparent blue-violet haze, no soot, a small opaque white-blue core at the bell exit (a bit over one bell width), shock diamonds that stay bright against the haze, and in vacuum
    /// (the <c>expand</c> uniform) an almost invisible pale haze.
    /// </summary>
    public static readonly string PlumeHydrolox = Plume
        .Replace("render_mode blend_add,", "render_mode blend_mix,")
        .Replace("float near = near_gain * exp(-along / max(near_len, 0.005));", "float near = 0.0;")
        .Replace("    ALBEDO = max(colour * brightness, vec3(0.0));", @"    vec3 emit = max(colour * brightness, vec3(0.0));
    float m = max(emit.r, max(emit.g, emit.b));
    float facing = clamp(v_facing, 0.0, 1.0);
    // The small core: opaque, white-blue, from the exit to about one bell width (near_len is 1.5 widths), only the very silhouette thins.
    float tip = near_gain * (1.0 - smoothstep(0.15 * near_len, 0.55 * near_len, along)) * smoothstep(0.0, 0.08, facing);
    float haze_gain = 1.0 - 0.9 * clamp(expand, 0.0, 1.0);
    // Mach disks: bright pale rings along the first part of the plume, only at sea level (diamonds is 0 in thin air).
    float disk = pow(clamp(bands, 0.0, 1.0), 9.0) * (1.0 - 0.7 * along) * clamp(diamonds / 1.5, 0.0, 1.0) * (0.5 + 0.5 * core) * edge;
    vec3 hue = mix(edge_color, colour, 0.12) * vec3(0.9, 0.9, 1.0);
    hue = mix(hue, vec3(0.9, 0.95, 1.0), clamp(disk * 1.5, 0.0, 0.9));
    hue = mix(hue, vec3(0.9, 0.95, 1.0), tip);
    float haze = clamp(m * 0.26, 0.0, 0.26) * haze_gain;
    float alpha = max(max(haze, disk * 0.9), tip);
    ALBEDO = min(hue, vec3(1.0));
    ALPHA = clamp(alpha, 0.0, 1.0);");

    /// <summary>Smoke puff: a camera-facing quad per multimesh instance (size in the instance basis, rotation in custom data x, colour per instance).</summary>
    public const string Puff = @"
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec3 light_color = vec3(0.95, 0.93, 0.9);

varying vec2 v_uv;
varying vec4 v_color;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() {
    mat4 facing = mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    mat4 sized = mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0),
                      vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
    MODELVIEW_MATRIX = VIEW_MATRIX * facing * sized;
    MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
    float a = INSTANCE_CUSTOM.x;
    vec2 c = UV - vec2(0.5);
    v_uv = vec2(c.x * cos(a) - c.y * sin(a), c.x * sin(a) + c.y * cos(a)) + vec2(0.5);
    v_color = COLOR;
}

void fragment() {
    float d = length(v_uv - vec2(0.5)) * 2.0;
    float soft = clamp(1.0 - d, 0.0, 1.0);
    soft = soft * soft * (3.0 - 2.0 * soft);
    float lump = value_noise(v_uv * 5.0 + vec2(v_color.r * 7.0, v_color.g * 5.0));
    ALBEDO = v_color.rgb * light_color;
    ALPHA = clamp(soft * (0.55 + 0.45 * lump) * v_color.a, 0.0, 1.0);
}
";
    /// <summary>
    /// RCS jet (plan 370): a cone along local +Y (height 1, narrow at y = -0.5, the nozzle). Bright at the nozzle, fading with length, soft at the silhouette,
    /// whitish and lit by the sun (alpha blend, not additive: it does not glow). Per-instance opacity carries the thrust fraction.
    /// </summary>
    public const string RcsJet = @"
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec3 light_color = vec3(0.95, 0.93, 0.9);
instance uniform float opacity = 1.0;

varying float v_along;

void vertex() {
    v_along = clamp(VERTEX.y + 0.5, 0.0, 1.0);
}

void fragment() {
    float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
    float edge = smoothstep(0.0, 0.7, facing);
    float tail = pow(1.0 - v_along, 1.5);
    float point = exp(-v_along * 9.0);
    ALBEDO = vec3(0.92, 0.93, 0.95) * light_color;
    ALPHA = clamp(opacity * edge * (0.55 * tail + 0.9 * point) * smoothstep(0.0, 0.04, v_along + 0.02), 0.0, 1.0);
}
";

    /// <summary>
    /// Light glow sprite (plan 376): a soft additive point at a lit lamp, a camera-facing quad (a unit <c>QuadMesh</c> centred on the light) that grows with the camera's
    /// distance so a lamp still reads as a bright point from far away, nudged toward the camera so the lamp's own housing does not cut it. Per-instance level and colour.
    /// </summary>
    public const string LightGlow = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

instance uniform float level = 1.0;
instance uniform vec3 glow_color = vec3(1.0, 0.95, 0.85);
uniform float base_size = 0.05;
uniform float distance_gain = 0.008;
uniform float max_size = 5.0;

varying vec2 v_uv;

void vertex() {
    vec3 centre = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    vec3 to_camera = INV_VIEW_MATRIX[3].xyz - centre;
    float dist = length(to_camera);
    float size = min(base_size + dist * distance_gain, max_size);
    vec3 world = centre + normalize(to_camera) * 0.06 + (INV_VIEW_MATRIX[0].xyz * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * size;
    POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
    v_uv = VERTEX.xy * 2.0;
}

void fragment() {
    float r = length(v_uv);
    float core = exp(-r * r * 14.0);
    float halo = pow(clamp(1.0 - r, 0.0, 1.0), 2.5);
    ALBEDO = glow_color * (0.7 * core + 0.30 * halo) * level;
    ALPHA = 1.0;
}
";

    /// <summary>
    /// Jet vapour trail (plan 361): a camera-facing ribbon, vertex colour = grey-white vapour with its opacity in alpha, <c>UV.x</c> across (0 to 1) and <c>UV.y</c>
    /// the distance along the trail in noise cells (so the wisps stay fixed in the air). Soft at both edges, slightly lumpy, lit like the smoke.
    /// </summary>
    public const string JetTrail = @"
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec3 light_color = vec3(0.95, 0.93, 0.9);

varying vec4 v_color;

float hash(vec2 p) {
    // Wrapped so the long trail (large UV.y) and the running time keep the sine's precision: no blocky cells.
    p = mod(p, 61.0);
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() {
    v_color = COLOR;
}

void fragment() {
    float across = abs(UV.x * 2.0 - 1.0);
    float soft = 1.0 - across;
    soft = soft * soft * (3.0 - 2.0 * soft);
    float lump = 0.8 + 0.2 * value_noise(vec2(UV.x * 4.0, UV.y * 0.7));
    ALBEDO = v_color.rgb * light_color;
    ALPHA = clamp(soft * lump * v_color.a, 0.0, 1.0);
}
";

    /// <summary>
    /// Jet heat shimmer (plan 361): a flared translucent cone behind the nozzle (the plume's tube mesh) of faint wavering streaks that scroll away along the exhaust,
    /// strongest on the axis, none at the rim and at the tail. Pure transparency over whatever is behind (no screen read: the sky and the atmosphere are drawn in the
    /// transparent pass, after the point where the screen could be copied, so a refraction would bend only the terrain).
    /// </summary>
    public const string JetShimmer = @"
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec3 light_color = vec3(0.95, 0.93, 0.9);
uniform float strength = 0.5;
uniform float flare = 2.4;
uniform float scroll_speed = 5.0;

varying float v_facing;
varying vec2 v_uv;

float hash(vec2 p) {
    // Wrapped so the long trail (large UV.y) and the running time keep the sine's precision: no blocky cells.
    p = mod(p, 61.0);
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

float tube_noise(vec2 p, float per) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float x0 = mod(i.x, per);
    float x1 = mod(i.x + 1.0, per);
    return mix(mix(hash(vec2(x0, i.y)), hash(vec2(x1, i.y)), u.x),
               mix(hash(vec2(x0, i.y + 1.0)), hash(vec2(x1, i.y + 1.0)), u.x), u.y);
}

void vertex() {
    float along = clamp(UV.y, 0.0, 1.0);
    VERTEX.xz *= 1.0 + flare * sqrt(along);
    v_uv = UV;
    vec3 n = normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
    vec3 view_pos = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_facing = abs(dot(n, normalize(-view_pos)));
}

void fragment() {
    float along = clamp(v_uv.y, 0.0, 1.0);
    float mask = smoothstep(0.0, 0.55, clamp(v_facing, 0.0, 1.0));
    mask *= smoothstep(0.0, 0.05, along) * pow(1.0 - along, 1.4);
    // Streaks stretched along the exhaust, two octaves, scrolling away from the nozzle.
    vec2 p = vec2(v_uv.x * 5.0, along * 7.0 - TIME * scroll_speed);
    // Plan 590: periodic around the tube (5 and 10 cells), so the streaks have no seam.
    float n = 0.6 * tube_noise(p, 5.0) + 0.4 * tube_noise(p * vec2(2.0, 2.1) + vec2(7.1, 3.3), 10.0);
    float streak = smoothstep(0.35, 0.85, n);
    ALBEDO = light_color;
    ALPHA = clamp(mask * streak * strength * 0.40, 0.0, 1.0);
}
";
}
