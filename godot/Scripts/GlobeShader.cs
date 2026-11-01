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

    /// <summary>
    /// Plan 389: GLSL for the home body's colour map, which has a thin cyan coast outline (min(g, b) high, where land and ocean colours both have a low one). From distance it is a bright turquoise rim along every
    /// coast. <c>map_deoutline</c> returns the least cyan of the pixel and its four neighbours one and a half footprints away, so the coast meets the ocean with no line. The terrain and the globe both use it.
    /// </summary>
    public const string DeOutlineChunk = @"
bool map_is_sea(vec3 c) { return c.b - max(c.r * 1.5, c.g) > 0.03; }

// Plan 726: a texel of the map with its outline taken out: the least cyan of the texel and its eight neighbours, but only when it is clearly more cyan than that (a plain coast is left as it is).
// p is a texel index (wrapped by the caller); the 4x4 block's texels are in blk[] (row major).
vec3 map_clean_texel(vec3 blk[16], int ix, int iy) {
    vec3 c = blk[iy * 4 + ix];
    vec3 best = c;
    float best_s = min(c.g, c.b);
    for (int dy = -1; dy <= 1; dy++) {
        for (int dx = -1; dx <= 1; dx++) {
            vec3 n = blk[(iy + dy) * 4 + (ix + dx)];
            float sc = min(n.g, n.b);
            if (sc < best_s) { best_s = sc; best = n; }
        }
    }
    if (min(c.g, c.b) - best_s > 0.08) { return best; }
    // Plan 726: one or two texels of sea in a ring of land (or of land in a ring of sea) are noise in the map, not a lake: the texel takes the mean of the other kind in its ring, so no pit or speck shows when the texel is magnified.
    bool c_sea = map_is_sea(c);
    int same = 0;
    vec3 ring_sum = vec3(0.0);
    for (int dy = -1; dy <= 1; dy++) {
        for (int dx = -1; dx <= 1; dx++) {
            if (dx == 0 && dy == 0) { continue; }
            vec3 n = blk[(iy + dy) * 4 + (ix + dx)];
            if (map_is_sea(n) == c_sea) { same++; } else { ring_sum += n; }
        }
    }
    return same <= 1 ? ring_sum / float(8 - same) : c;
}

vec3 map_deoutline(sampler2D t, vec2 uv, vec3 c) {
    ivec2 isz = textureSize(t, 0);
    vec2 tsz0 = vec2(isz);
    vec2 fp = vec2(length(dFdx(uv * tsz0)), length(dFdy(uv * tsz0)));
    float fpm = max(fp.x, fp.y);
    // Plan 726: magnified (a texel is more than a pixel), the outline is taken out of each of the four texels around the point and the four are blended as the texture filter would: no neighbour is picked by
    // position, so the coast has no cross-shaped dashes and no rows of rectangles.
    vec3 near_c = c;
    if (fpm < 1.6) {
        vec2 q = uv * tsz0 - 0.5;
        ivec2 p0 = ivec2(floor(q)) - 1;
        vec2 w = fract(q);
        vec3 blk[16];
        for (int j = 0; j < 4; j++) {
            for (int i = 0; i < 4; i++) {
                ivec2 pp = p0 + ivec2(i, j);
                pp = ((pp % isz) + isz) % isz;
                blk[j * 4 + i] = texelFetch(t, pp, 0).rgb;
            }
        }
        vec3 a = map_clean_texel(blk, 1, 1);
        vec3 b = map_clean_texel(blk, 2, 1);
        vec3 d = map_clean_texel(blk, 1, 2);
        vec3 e = map_clean_texel(blk, 2, 2);
        near_c = mix(mix(a, b, w.x), mix(d, e, w.x), w.y);
    }
    if (fpm < 0.8) { return near_c; }
    vec2 unit = max(fpm, 1.0) / tsz0;
    vec3 best = c;
    float best_s = min(c.g, c.b);
    for (int ring = 1; ring <= 2; ring++) {
        vec2 off = unit * (1.5 * float(ring));
        vec3 taps[4] = vec3[4](texture(t, uv + vec2(off.x, 0.0)).rgb, texture(t, uv - vec2(off.x, 0.0)).rgb,
                               texture(t, uv + vec2(0.0, off.y)).rgb, texture(t, uv - vec2(0.0, off.y)).rgb);
        for (int i = 0; i < 4; i++) {
            float sc = min(taps[i].g, taps[i].b);
            if (sc < best_s) { best_s = sc; best = taps[i]; }
        }
    }
    return fpm < 1.6 ? mix(near_c, best, smoothstep(0.8, 1.6, fpm)) : best;
}
";

    /// <summary>Plan 389: turns on the home body's colour-map clean-up (the coast outline) and the ocean's soft glint.</summary>
    public static void SetHomeLook(ShaderMaterial material, bool on) => material.SetShaderParameter("home_look", on ? 1f : 0f);

    /// <summary>Plan 381: the share of the colour map's own crater contrast kept (<see cref="TerrainShadingRules.MapCraterContrast"/>) and the bump from its shape, on a body with craters.</summary>
    public static void SetCraterLook(ShaderMaterial material, double craterStrength)
    {
        material.SetShaderParameter("crater_soft", (float)TerrainShadingRules.MapCraterContrast(craterStrength));
        material.SetShaderParameter("crater_bump", (float)TerrainShadingRules.MapCraterBump(craterStrength));
    }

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

// Plan 381: the colour map of an airless body with its painted craters softened and turned into shape. The map is read at a blurred level (a texel `blur_px` pixels wide, never finer than level 3: a crater a few
// pixels across is gone) and at a sharper one `edge_oct` octaves up; the band between is kept at the share `contrast` (the dark floor and light rim no longer clash, and the edges widen). The same band, read as a
// height (a rim is higher than a floor), gives the slope the light catches: slope.x is the height gain eastward, slope.y northward, unitless, so a crater's depth keeps to its diameter.
void moon_map(sampler2D tex, vec2 uv, vec2 texels_per_pixel, float contrast, float bump, out vec3 col, out vec2 slope) {
    vec2 size = vec2(textureSize(tex, 0));
    float fp = max(max(texels_per_pixel.x, texels_per_pixel.y), 1.0);
    float l_low = max(3.0, log2(fp) + 3.17);
    float l_mid = max(l_low - 1.3, 0.0);
    vec3 low = textureLod(tex, uv, l_low).rgb;
    vec3 mid = textureLod(tex, uv, l_mid).rgb;
    col = low + (mid - low) * contrast;
    slope = vec2(0.0);
    if (bump > 0.001) {
        vec2 st = vec2(exp2(l_mid + 0.5)) / size;
        vec3 lw = vec3(0.2126, 0.7152, 0.0722);
        float lref = max(dot(low, lw), 0.02);
        float e = dot(textureLod(tex, uv + vec2(st.x, 0.0), l_mid).rgb - textureLod(tex, uv - vec2(st.x, 0.0), l_mid).rgb, lw);
        float n = dot(textureLod(tex, uv + vec2(0.0, st.y), l_mid).rgb - textureLod(tex, uv - vec2(0.0, st.y), l_mid).rgb, lw);
        slope = vec2(e, n) * (bump / lref) * 0.5;
    }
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

    /// <summary>
    /// Plan 1140, 1141: the eclipse of a body by another, for the globe and the terrain shaders alike. Another body (occ_rel from this body's centre, radius occ_radius) blocks part of the star
    /// (sun_rel, sun_radius), all in metres; <c>eclipse_share(p)</c> is the share of the star's disc a point p (relative to the centre) sees: two discs on the sky, one minus their overlap over the star's.
    /// </summary>
    public const string EclipseChunk = @"
uniform float eclipse_on = 0.0;
uniform vec3 occ_rel = vec3(0.0);
uniform float occ_radius = 1.0;
uniform vec3 sun_rel = vec3(0.0, 0.0, 1.0e9);
uniform float sun_radius = 1.0;

float eclipse_share(vec3 p) {
    vec3 ts = sun_rel - p;
    float ds = length(ts);
    vec3 oc = occ_rel - p;
    float dist = length(oc);
    if (dist <= occ_radius) { return 0.0; }
    float rs = asin(min(1.0, sun_radius / ds));
    float rb = asin(min(1.0, occ_radius / dist));
    float d = acos(clamp(dot(oc, ts) / (dist * ds), -1.0, 1.0));
    if (d >= rs + rb) { return 1.0; }
    if (d <= abs(rb - rs)) { return rb >= rs ? 0.0 : 1.0 - rb * rb / (rs * rs); }
    float a = rs * rs * acos(clamp((d * d + rs * rs - rb * rb) / (2.0 * d * rs), -1.0, 1.0));
    float b = rb * rb * acos(clamp((d * d + rb * rb - rs * rs) / (2.0 * d * rb), -1.0, 1.0));
    float k = 0.5 * sqrt(max(0.0, (-d + rs + rb) * (d + rs - rb) * (d - rs + rb) * (d + rs + rb)));
    return clamp(1.0 - (a + b - k) / (3.14159265 * rs * rs), 0.0, 1.0);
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
// Plan 381: crater_soft is the share of the colour map's own crater contrast kept (1 = the map as it is), crater_bump how much its shape tilts the lit surface.
uniform float home_look = 0.0;
uniform float crater_soft = 1.0;
uniform float crater_bump = 0.0;
uniform float body_radius = 1.0;
varying float v_eclipse;
" + EclipseChunk + @"
" + Chunk + @"
" + HazeShader.GlobeChunk + @"
" + DeOutlineChunk + @"
varying float water_k;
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
    vec3 map_col = texture(albedo_tex, uv).rgb;
    vec2 bump_slope = vec2(0.0);
    if (crater_soft < 0.999) {
        vec2 tsz = vec2(textureSize(albedo_tex, 0));
        moon_map(albedo_tex, uv, vec2(length(dFdx(uv * tsz)), length(dFdy(uv * tsz))), crater_soft, crater_bump, map_col, bump_slope);
    }
    water_k = 0.0;
    if (home_look > 0.5) {
        map_col = map_deoutline(albedo_tex, uv, map_col);
        // Ocean: blue well over red and green. Plan 389: it gets the sun's glint, broad and soft (the water shader's far roughness).
        water_k = smoothstep(0.0, 0.08, map_col.b - max(map_col.r * 1.5, map_col.g));
    }
    ALBEDO = map_col;
    ROUGHNESS = 0.95;
    SPECULAR = 0.0;

    // The local frame of the point: up is the direction from the centre, east grows with the maps' longitude (atan2(x, -z) of the Godot-local position), north completes it.
    vec3 p = normalize(lp);
    vec3 east;
    vec3 north;
    relief_frame(p, east, north);
    mat3 to_view = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX);
    vec2 s = texture(relief_tex, uv).rg * relief_on + bump_slope;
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
    v_eclipse = 1.0;
    if (eclipse_on > 0.5) {
        // The point's offset from the centre in real metres, from its direction in the world (the same on the flight scene's real-size globe and the map's scaled one).
        vec3 wp = normalize(mat3(MODEL_MATRIX) * lp) * body_radius;
        v_eclipse = eclipse_share(wp);
    }

    // Plan 379: the same distance haze as the terrain and the water (HazeShader.Chunk, the same globals), after lighting, so the ground does not clear when this globe replaces the chunks.
    float haze = haze_opacity(VERTEX, VIEW_MATRIX);
    ALBEDO *= 1.0 - haze;
    water_k *= 1.0 - haze;
    EMISSION = haze_colour(VERTEX, VIEW_MATRIX) * haze;
}

void light() {
    float nl = max(dot(NORMAL, LIGHT), 0.0);
    float sh = 1.0;
    if (relief_on > 0.001) {
        float lit = relief_shadow(LIGHT, v_up, v_east, v_north, h_a, h_b, horizon_max, shadow_soft);
        sh = mix(1.0, lit, shadow_strength * relief_on);
    }
    sh *= v_eclipse;
    DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * nl * sh / PI;
    if (water_k > 0.001) {
        // Plan 389: Blinn-Phong with the exponent of roughness 0.42 (2 / r^4 - 2), a broad soft patch from orbit, normalised so its peak is not a hot disc.
        vec3 hv = normalize(LIGHT + VIEW);
        float shin = 2.0 / pow(0.42, 4.0) - 2.0;
        float spec = pow(max(dot(NORMAL, hv), 0.0), shin) * (shin + 2.0) / (8.0 * PI);
        SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * nl * sh * spec * 0.12 * water_k;
    }
}
";
}
