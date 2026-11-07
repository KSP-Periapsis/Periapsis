// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1527: the navball drawn by its own shader. The sky and ground, the horizon, the pitch ladder, the heading ticks, the north line, the pole ring and caps
/// are analytic lines whose edges are anti-aliased from the screen derivatives of the sphere's longitude and latitude (one pixel wide at any size, never a magnified
/// picture), and the numbers and cardinal letters are read from the stroke font's distance field (<see cref="NavballTextureGenerator.GenerateGlyphField"/>) and cut
/// at the field's own edge. The layout is the one <see cref="NavballTextureGenerator"/> draws into a map (the constants below repeat its own; its tests pin them),
/// with the same palette. The ball's local direction gives the map longitude and latitude by the texture-coordinate rule of plan 1490
/// (<see cref="NavballTextureGenerator.UvOfDirection"/>): longitude is <c>atan2(x, -z)</c>, heading is 180 minus it.
/// </summary>
public static class NavballShader
{
    private static Shader? _shader;

    /// <summary>The shader, made once.</summary>
    public static Shader Get() => _shader ??= new Shader { Code = Code, ResourceName = "Navball" };

    /// <summary>A material for the ball with the glyph field and the palette set.</summary>
    public static ShaderMaterial CreateMaterial(Texture2D glyphField, NavballTextureGenerator.NavballPalette p)
    {
        var material = new ShaderMaterial { Shader = Get(), ResourceName = "Navball" };
        material.SetShaderParameter("glyphs", glyphField);
        material.SetShaderParameter("sky_col", ToColor(p.Sky));
        material.SetShaderParameter("ground_col", ToColor(p.Ground));
        material.SetShaderParameter("ink_col", ToColor(p.Ink));
        material.SetShaderParameter("north_col", ToColor(p.North));
        material.SetShaderParameter("nadir_col", ToColor(p.NadirMark));
        return material;
    }

    /// <summary>Plan 1536: a material for a ball whose mesh is in other axes than the flight ball's: <paramref name="toFlight"/> carries a mesh-local direction to the flight ball's.</summary>
    public static ShaderMaterial CreateMaterial(Texture2D glyphField, NavballTextureGenerator.NavballPalette p, Basis toFlight)
    {
        var material = CreateMaterial(glyphField, p);
        material.SetShaderParameter("to_flight", toFlight);
        return material;
    }

    private static Color ToColor(NavballTextureGenerator.Rgb c) => new(c.R, c.G, c.B);

    private const string Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform sampler2D glyphs : filter_linear, repeat_disable;
uniform vec3 sky_col : source_color;
uniform vec3 ground_col : source_color;
uniform vec3 ink_col : source_color;
uniform vec3 north_col : source_color;
uniform vec3 nadir_col : source_color;
// Plan 1536: the map of a mesh's own axes onto the flight ball's (identity for the flight ball itself; the first-person room's ball mesh has the model axes).
uniform mat3 to_flight = mat3(1.0);

varying vec3 lp;

void vertex() {
    lp = VERTEX;
}

const float RAD = 57.29577951;
const float UNIT = 2.7;          // degrees one glyph unit spans (the map text is 5.4 degrees tall, 2 units)
const float ADVANCE = 1.35;      // glyph units from one character to the next
const float GLYPHS = 14.0;       // 0-9 N E S W
const float CELL_W = 1.8;        // glyph units a field cell spans across and down
const float CELL_H = 2.8;
const float MARGIN = 0.4;
const float RANGE = 0.35;

// Coverage of a line from its distance in pixels and its half width in pixels (never thinner than one pixel).
float line_cov(float dist_px, float half_px) {
    return clamp(max(half_px, 0.5) - dist_px + 0.5, 0.0, 1.0);
}

// Signed distance (glyph units, negative inside the stroke) of character idx at glyph coordinates g (x across, y down from the top).
float glyph_d(int idx, vec2 g) {
    vec2 c = vec2((g.x + MARGIN) / CELL_W, (g.y + MARGIN) / CELL_H);
    if (c.x <= 0.0 || c.x >= 1.0 || c.y <= 0.0 || c.y >= 1.0) {
        return 1.0;
    }
    float t = textureLod(glyphs, vec2((float(idx) + c.x) / GLYPHS, c.y), 0.0).r;
    return (0.5 - t) * 2.0 * RANGE;
}

// A string of n (1 to 3) characters centred on the heading cell, heading offset dlh degrees from its centre, its baseline at baseLat, widened along the
// heading by stretch. aa is one pixel in glyph units.
float text_cov(int c0, int c1, int c2, int n, float dlh, float baseLat, float latv, float stretch, float aa) {
    float gy = 2.0 - (latv - baseLat) / UNIT;
    if (gy < -MARGIN || gy > 2.0 + MARGIN) {
        return 0.0;
    }
    float total = ADVANCE * float(n - 1) + 1.0;
    float p = dlh / (UNIT * stretch) + total * 0.5;
    int i = int(floor(p / ADVANCE));
    float best = 1.0;
    for (int k = 0; k < 2; k++) {
        int j = i + k;
        if (j < 0 || j >= n) {
            continue;
        }
        int idx = j == 0 ? c0 : (j == 1 ? c1 : c2);
        best = min(best, glyph_d(idx, vec2(p - float(j) * ADVANCE, gy)));
    }
    return clamp(0.5 - best / aa, 0.0, 1.0);
}

void fragment() {
    vec3 d = normalize(to_flight * lp);
    vec3 ddx = dFdx(d);
    vec3 ddy = dFdy(d);
    float lon = degrees(atan(d.x, -d.z));
    float lat = degrees(asin(clamp(d.y, -1.0, 1.0)));
    // Degrees of longitude and latitude per screen pixel, from the direction's own derivatives (continuous across the map's seam).
    float h2 = max(d.x * d.x + d.z * d.z, 1e-4);
    vec2 glon = vec2((-d.z * ddx.x + d.x * ddx.z) / h2, (-d.z * ddy.x + d.x * ddy.z) / h2) * RAD;
    float cl = max(sqrt(max(1.0 - d.y * d.y, 0.0)), 1e-2);
    vec2 glat = vec2(ddx.y, ddy.y) / cl * RAD;
    float px_lon = max(length(glon), 1e-4);
    float px_lat = max(length(glat), 1e-4);

    // Heading, continuous across north (heading 0) and cut between two cells at 345.
    float hs = 180.0 - lon;
    hs = hs > 345.0 ? hs - 360.0 : hs;
    float hc30 = floor(hs / 30.0 + 0.5) * 30.0;
    float dl30 = hs - hc30;
    float hc10 = floor(hs / 10.0 + 0.5) * 10.0;
    float dl10 = hs - hc10;
    int hv = int(mod(hc30 + 360.0, 360.0) + 0.5);

    vec3 col = lat >= 0.0 ? sky_col : ground_col;

    // North: a line from the horizon up to the pole along heading 0.
    float north = line_cov(length(vec2(max(abs(lat - 44.0) - 44.0, 0.0) / px_lat, abs(hs) / px_lon)), 0.45 / px_lon);
    col = mix(col, north_col, abs(hs) < 15.0 ? north : 0.0);

    // The pitch ladder: a line every 10 degrees, longer and heavier every 30, the same length on the sphere at any latitude.
    float row = floor(lat / 10.0 + 0.5) * 10.0;
    float arow = abs(row);
    if (arow > 5.0 && arow < 85.0) {
        bool major = mod(arow, 30.0) < 1.0;
        float half_len = min((major ? 9.0 : 5.0) / cos(radians(arow)), 13.5);
        float hw = 0.3 * (major ? 1.5 : 1.0);
        float dist = length(vec2(max(abs(dl30) - half_len, 0.0) / px_lon, abs(lat - row) / px_lat));
        col = mix(col, ink_col, line_cov(dist, hw / px_lat));
    }
    // Numbers on the ladder, just above their line: every 30 degree line at every 30 degrees of heading (the 60 line at every 60), the others on the four cardinal meridians.
    float lrow = floor(lat / 10.0) * 10.0;
    float alrow = abs(lrow);
    if (alrow > 15.0 && alrow < 75.0) {
        bool major = mod(alrow, 30.0) < 1.0;
        bool wanted = (major || hv % 90 == 0) && (alrow < 55.0 || alrow > 65.0 || hv % 60 == 0);
        if (wanted) {
            float stretch = 1.0 / cos(radians(alrow));
            float aa = 0.5 * (length(glon) / (UNIT * stretch) + px_lat / UNIT);
            int tens = int(alrow / 10.0 + 0.5);
            col = mix(col, ink_col, text_cov(tens, 0, 0, 2, dl30, lrow + 0.9, lat, stretch, aa));
        }
    }

    // The horizon, its ticks every 10 degrees (longer every 30).
    col = mix(col, ink_col, line_cov(abs(lat) / px_lat, 0.55 / px_lat));
    bool major10 = mod(hc10 + 360.0, 30.0) < 1.0;
    float tick = major10 ? 3.4 : 1.8;
    float tick_dist = length(vec2(max(abs(lat) - tick, 0.0) / px_lat, abs(dl10) / px_lon));
    col = mix(col, ink_col, line_cov(tick_dist, (major10 ? 0.35 : 0.25) / px_lon));

    // The ribbon: the heading number under the horizon every 30 degrees, the cardinal letter above it.
    if (abs(lat) < 10.0) {
        float aa = 0.5 * (length(glon) / UNIT + px_lat / UNIT);
        col = mix(col, ink_col, text_cov(hv / 100, (hv / 10) % 10, hv % 10, 3, dl30, -9.2, lat, 1.0, aa));
        if (hv % 90 == 0) {
            col = mix(col, hv == 0 ? north_col : ink_col, text_cov(10 + hv / 90, 0, 0, 1, dl30, 3.8, lat, 1.0, aa));
        }
    }

    // The poles: a ring at 84 degrees and a filled cap over the last 2.
    float alat = abs(lat);
    col = mix(col, ink_col, line_cov(abs(alat - 84.0) / px_lat, 0.5 / px_lat));
    float cap = clamp((alat - 88.0) / px_lat + 0.5, 0.0, 1.0);
    col = mix(col, lat > 0.0 ? ink_col : nadir_col, cap);

    ALBEDO = col;
}
";
}
