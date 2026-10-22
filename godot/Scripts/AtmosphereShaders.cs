// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>
/// The project-authored shaders of the sky (plan 283): the atmosphere shell and the starfield. No textures; nothing from the install. The shell is the
/// Godot form of the Unity head's <c>Periapsis/Atmosphere</c> and <c>AtmosphereScatter.cginc</c> (plan 240): the single-scattering integral of O'Neil,
/// "Accurate Atmospheric Scattering" (GPU Gems 2 ch. 16), line for line. Its constants come from <see cref="Periapsis.Sim.Presentation.AtmosphereRules"/>,
/// so the two heads cannot drift apart. The starfield is the Unity skybox's stars (a sparse field of grey dots, 0.2 to 0.5 bright) made per pixel from the
/// view direction instead of six generated textures.
/// </summary>
public static class AtmosphereShaders
{
    /// <summary>
    /// The shell: a sphere mesh of radius 0.5 scaled to the top of the air, back faces drawn, additive. Every position is in shell space (the surface is
    /// radius 0.5, the body centre the origin). The output is tone mapped like the Unity shader and then converted from the display values that shader writes
    /// (the Unity project renders in gamma space) to the linear values this renderer converts back on output.
    /// </summary>
    public const string Shell = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_front, depth_draw_never, fog_disabled;

uniform vec3 camera_pos_local = vec3(0.0, 0.0, 0.0);
uniform vec3 sun_dir_local = vec3(0.0, 1.0, 0.0);
uniform float inner_radius = 0.5;
uniform float outer_radius = 0.6;
uniform vec3 inv_wavelength4 = vec3(5.6, 9.48, 19.7);
uniform float kr_esun = 0.025;
uniform float km_esun = 0.01;
uniform float kr_4pi = 0.0314;
uniform float km_4pi = 0.01257;
uniform float scale_depth = 0.25;
uniform float mie_g = -0.95;
uniform int samples = 5;
uniform float absorption_g = 0.0;
uniform float view_extinction = 1.0;
uniform float view_extinction_low = 1.0;
uniform float halo_intensity = 0.0;
uniform float halo_sharpness = 2000.0;
// 0 until the first update: an unrefreshed shell draws nothing rather than another body's sky.
uniform float exposure = 0.0;

const float MESH_RADIUS = 0.5;
const int SUN_SAMPLES = 4;
const float VIEW_EXTINCTION_BLEND_SIN = 0.26;

varying vec3 body_pos;

void vertex() {
    // The mesh has radius 0.5; the shell node scales it to the top of the air. outer_radius is 0.5 * outer / inner.
    body_pos = VERTEX * (outer_radius / MESH_RADIUS);
}

bool ray_sphere(vec3 ro, vec3 rd, float radius, out float t0, out float t1) {
    float b = dot(ro, rd);
    float c = dot(ro, ro) - radius * radius;
    float disc = b * b - c;
    if (disc < 0.0) {
        t0 = 0.0;
        t1 = 0.0;
        return false;
    }
    float s = sqrt(disc);
    t0 = -b - s;
    t1 = -b + s;
    return true;
}

float density_at(float height) {
    float thickness = outer_radius - inner_radius;
    return exp(-(height - inner_radius) / (scale_depth * thickness));
}

float phase_rayleigh(float cos_theta) {
    return 0.75 * (1.0 + cos_theta * cos_theta);
}

float phase_mie(float cos_theta, float g) {
    float g2 = g * g;
    float denom = max(1.0 + g2 - 2.0 * g * cos_theta, 1e-4);
    return 1.5 * ((1.0 - g2) / (2.0 + g2)) * (1.0 + cos_theta * cos_theta) / pow(denom, 1.5);
}

// Optical depth, in shell thicknesses, from a point to the top of the air along the sun direction (a four-step march).
float sun_depth_at(vec3 pos, vec3 sun) {
    float t0;
    float t1;
    if (!ray_sphere(pos, sun, outer_radius, t0, t1) || t1 <= 0.0) {
        return 0.0;
    }
    float thickness = outer_radius - inner_radius;
    float step_length = t1 / float(SUN_SAMPLES);
    float depth = 0.0;
    for (int j = 0; j < SUN_SAMPLES; j++) {
        vec3 q = pos + sun * (step_length * (float(j) + 0.5));
        depth += density_at(length(q));
    }
    return depth * step_length / thickness;
}

// The sun's elevation is taken where the view segment starts, not at the camera: from orbit the camera can sit over the night side while the limb it looks at is lit.
float effective_view_extinction(vec3 segment_start, vec3 sun) {
    float sin_elevation = dot(normalize(segment_start), sun);
    return mix(view_extinction_low, view_extinction, smoothstep(0.0, VIEW_EXTINCTION_BLEND_SIN, sin_elevation));
}

vec3 in_scatter(vec3 origin, vec3 dir, float t_start, float t_end, vec3 sun) {
    int n = max(samples, 1);
    float step_length = (t_end - t_start) / float(n);
    float thickness = outer_radius - inner_radius;
    float scaled_step = step_length / thickness;
    vec3 extinction = inv_wavelength4 * kr_4pi + km_4pi + vec3(0.0, absorption_g, 0.0);
    float v_ext = effective_view_extinction(origin + dir * t_start, sun);

    vec3 sample_point = origin + dir * (t_start + step_length * 0.5);
    vec3 step_ray = dir * step_length;
    vec3 front_color = vec3(0.0);
    float view_depth = 0.0;

    for (int i = 0; i < n; i++) {
        float height = length(sample_point);
        float density = density_at(height);
        view_depth += density * scaled_step * 0.5;

        float s0;
        float s1;
        bool shadowed = ray_sphere(sample_point, sun, inner_radius, s0, s1) && s1 > 0.0;
        if (!shadowed) {
            float sun_depth = sun_depth_at(sample_point, sun);
            vec3 attenuate = exp(-(sun_depth + view_depth * v_ext) * extinction);
            front_color += attenuate * (density * scaled_step);
        }
        view_depth += density * scaled_step * 0.5;
        sample_point += step_ray;
    }

    float cos_theta = dot(sun, -dir);
    float rayleigh = phase_rayleigh(cos_theta);
    float mie = phase_mie(cos_theta, mie_g);
    return front_color * (inv_wavelength4 * kr_esun * rayleigh + km_esun * mie);
}

vec3 sky_radiance(vec3 cam, vec3 dir, float t_max, vec3 sun) {
    float outer_near;
    float outer_far;
    if (!ray_sphere(cam, dir, outer_radius, outer_near, outer_far)) {
        return vec3(0.0);
    }
    float t_start = max(outer_near, 0.0);
    float t_end = min(outer_far, t_max);
    float inner_near;
    float inner_far;
    if (ray_sphere(cam, dir, inner_radius, inner_near, inner_far) && inner_near > t_start) {
        t_end = min(t_end, inner_near);
    }
    if (t_end <= t_start) {
        return vec3(0.0);
    }
    return in_scatter(cam, dir, t_start, t_end, sun);
}

// A glow around the sun seen from inside the atmosphere: wide and white with the sun high, small, dim and orange near the horizon; gone when the planet hides the sun.
vec3 sun_halo(vec3 cam, vec3 dir, vec3 sun) {
    if (dot(cam, cam) >= outer_radius * outer_radius) {
        return vec3(0.0);
    }
    float s0;
    float s1;
    if (ray_sphere(cam, sun, inner_radius, s0, s1) && s1 > 0.0) {
        return vec3(0.0);
    }
    vec3 extinction = inv_wavelength4 * kr_4pi + km_4pi + vec3(0.0, absorption_g, 0.0);
    vec3 sunlight = exp(-sun_depth_at(cam, sun) * extinction);
    float c = clamp(dot(dir, sun), 0.0, 1.0);
    float lobes = pow(c, halo_sharpness) + 0.15 * pow(c, halo_sharpness * 0.05);
    return sunlight * (halo_intensity * lobes);
}

vec3 display_to_linear(vec3 c) {
    return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
}

void fragment() {
    vec3 cam = camera_pos_local;
    vec3 sun = normalize(sun_dir_local);
    vec3 to_fragment = body_pos - cam;
    float t_max = length(to_fragment);
    if (t_max < 1e-6) {
        ALBEDO = vec3(0.0);
    } else {
        vec3 dir = to_fragment / t_max;
        vec3 radiance = sky_radiance(cam, dir, t_max, sun);
        // The halo is drawn only where the view ray reaches the sky, not where it ends on the ground.
        float g0;
        float g1;
        bool hits_ground = ray_sphere(cam, dir, inner_radius, g0, g1) && g0 > 0.0;
        if (!hits_ground) {
            radiance += sun_halo(cam, dir, sun);
        }
        // Tone map: 1 - exp(-exposure * c) keeps bright limbs from clipping.
        vec3 colour = 1.0 - exp(-exposure * radiance);
        ALBEDO = display_to_linear(clamp(colour, 0.0, 1.0));
    }
}
";

    /// <summary>
    /// The starfield: a sky shader. The view direction picks a face of a cube and a cell on it (256 cells a side, as the Unity skybox's textures); a cell holds a
    /// star with probability <c>density</c>, grey between 0.2 and 0.5, drawn as a small soft disc. Same density and brightness range as the Unity skybox.
    /// </summary>
    public const string Stars = @"
shader_type sky;

uniform float cells = 256.0;
uniform float density = 0.0022;
uniform float sun_on = 0.0;
uniform vec3 sun_dir = vec3(1.0, 0.0, 0.0);
uniform float sun_radius = 0.019;
uniform vec3 sun_tint = vec3(1.0, 0.93, 0.7);
uniform float sun_glare = 0.14;

float hash21(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

vec3 display_to_linear(vec3 c) {
    return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045)));
}

float hash31(vec3 p) {
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float vnoise(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(mix(hash31(i), hash31(i + vec3(1, 0, 0)), f.x), mix(hash31(i + vec3(0, 1, 0)), hash31(i + vec3(1, 1, 0)), f.x), f.y),
        mix(mix(hash31(i + vec3(0, 0, 1)), hash31(i + vec3(1, 0, 1)), f.x), mix(hash31(i + vec3(0, 1, 1)), hash31(i + vec3(1, 1, 1)), f.x), f.y),
        f.z);
}

void sky() {
    vec3 d = EYEDIR;
    vec3 a = abs(d);
    float m = max(a.x, max(a.y, a.z));
    vec2 uv;
    float face;
    if (a.x >= m) {
        uv = d.yz / a.x;
        face = d.x > 0.0 ? 0.0 : 1.0;
    } else if (a.y >= m) {
        uv = d.xz / a.y;
        face = d.y > 0.0 ? 2.0 : 3.0;
    } else {
        uv = d.xy / a.z;
        face = d.z > 0.0 ? 4.0 : 5.0;
    }
    uv = uv * 0.5 + 0.5;
    vec2 scaled = uv * cells;
    vec2 cell = floor(scaled);
    vec2 local = fract(scaled) - 0.5;
    float h = hash21(cell + vec2(face * 311.7, face * 127.1));
    float star = h < density ? 1.0 : 0.0;
    // Plan 382: brightness falls off steeply (many dim stars, a few bright ones), and the stars crowd towards a faint galactic band (a great circle).
    float band = exp(-pow(dot(d, normalize(vec3(0.35, 0.82, 0.45))) * 6.0, 2.0));
    float rare = hash21(cell * 1.7 + vec2(face * 57.3, 91.1));
    float brightness = 0.12 + 0.55 * pow(rare, 5.0);
    float crowd = h < density * (1.0 + 2.5 * band) ? 1.0 : 0.0;
    float disc = clamp(1.0 - length(local) * 1.6, 0.0, 1.0);
    vec3 tint = mix(vec3(1.0, 0.92, 0.85), vec3(0.82, 0.9, 1.0), hash21(cell + 7.7));
    vec3 col = tint * brightness * crowd * disc * disc;
    // The band's glow: patchy, bluish white, at most a few percent of full white so orbit lines stay readable.
    float cloud = 0.55 * vnoise(d * 5.0) + 0.45 * vnoise(d * 13.0);
    col += vec3(0.60, 0.68, 0.85) * band * (0.012 + 0.03 * cloud);
    vec3 lin = display_to_linear(col);
    if (sun_on > 0.5) {
        // Plan 486: the star's disc at its true angular size (sun_radius is asin(R / d) from the body data), with a faint glare around it. The angle comes from the cross
        // product, which is exact at a degree; acos of a dot product that close to 1 is not. The glare is dim and wide and has no edge, so it never reads as the disc.
        vec3 s = normalize(sun_dir);
        float ang = atan(length(cross(d, s)), dot(d, s));
        float r = ang / max(sun_radius, 1e-5);
        float edge = 1.0 - smoothstep(0.97, 1.0, r);
        float glare = sun_glare * exp(-max(r - 1.0, 0.0) / 2.5) * (1.0 - smoothstep(8.0, 20.0, r));
        lin = lin * (1.0 - edge) + sun_tint * edge + sun_tint * glare * (1.0 - edge);
    }
    COLOR = lin;
}
";
}
