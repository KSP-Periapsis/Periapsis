// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;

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
    /// <summary>The surface-array flags for the three custom arrays: <c>CUSTOM0</c> four floats, <c>CUSTOM1</c> three floats, <c>CUSTOM2</c> (plan 501, the vertex's place on its chunk's grid, 0 to 1) two floats.</summary>
    public static Mesh.ArrayFormat CustomFlags =>
        (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift)
        | (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift)
        | (Mesh.ArrayFormat)((ulong)Mesh.ArrayCustomFormat.RgFloat << (int)Mesh.ArrayFormat.FormatCustom2Shift);

    private static Shader? _shader;
    private static Shader? _bakedShader;

    /// <summary>The full terrain shader: every ground colour is computed per pixel.</summary>
    public static Shader Shader => _shader ??= MakeShader(FullCode, "TerrainShading");

    /// <summary>
    /// Plan 501: the same shader without the ground block and its noise, crater and body-look functions: a chunk whose home ground colour was baked (<see cref="TerrainGroundBake"/>) reads it from a layer of a
    /// texture array instead, and only the fine noise octaves, the detail textures, the lighting and the haze run per pixel. A smaller program than the full one with a branch around the ground
    /// block: the full shader's registers are those of its largest path whichever path a pixel takes, so the saving only comes with a program that does not contain the heavy path.
    /// </summary>
    public static Shader BakedShader => _bakedShader ??= MakeShader(BakedCode(false), "TerrainShadingBaked");

    private static Shader MakeShader(string code, string name)
    {
        HazeShader.EnsureGlobals();
        return new Shader { Code = code, ResourceName = name };
    }

    /// <summary>
    /// Plan 1524: the baked variant for a body whose colour map is the base (every body but the home one): the same program with the ground read from the airless bake (colour, tone, craters) instead of the
    /// home body's (colour, snow); a smaller program than either the full shader or the home variant, since neither path's ground block is in it.
    /// </summary>
    public static Shader BakedAirlessShader => _bakedAirlessShader ??= MakeShader(BakedCode(true), "TerrainShadingBakedAirless");

    private static Shader? _bakedAirlessShader;

    private static bool _bakedWarmed;
    public static bool BakedWarmed => _bakedWarmed;

    /// <summary>
    /// Plan 1550: makes both baked programs (and reads their uniform lists, which is what parses them) ahead of the first terrain that needs one: the airless variant took 212 ms in the frame the first map-based
    /// body's terrain came up (the home variant 75 ms, at load). Called at load and when a body's terrain assets are prefetched; idempotent. Main thread.
    /// </summary>
    public static void WarmBakedShaders()
    {
        if (_bakedWarmed)
            return;
        _bakedWarmed = true;
        foreach (var shader in new[] { BakedShader, BakedAirlessShader })
            if (!BakedUniformNames.ContainsKey(shader))
                BakedUniformNames[shader] = shader.GetShaderUniformList().Select(entry => entry.AsGodotDictionary()["name"].AsString()).Where(name => Array.IndexOf(BakedOnlyUniforms, name) < 0).ToArray();
    }

    private static string FullCode => Strip(Template, "BAKEDECL", "BAKEVERT", "BAKED");

    private static string BakedCode(bool airless) => Strip(Template, "HEAVY", "FULL", airless ? "BAKEHOME" : "BAKEAIR")
        .Replace("@@COLOUR_SCALE@@", F(TerrainGroundBake.ColourScale))
        .Replace("@@SNOW_SCALE@@", F(TerrainGroundBake.SnowColourScale))
        .Replace("@@AIR_SCALE@@", F(TerrainGroundBake.AirColourScale))
        .Replace("@@TONE_SCALE@@", F(TerrainGroundBake.AirToneScale))
        .Replace("@@CRATER_RANGE@@", F(TerrainGroundBake.CraterRange));

    private static string F(float value) => value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The text with every part between <c>//@@NAME_BEGIN</c> and <c>//@@NAME_END</c> (for each name given) removed.</summary>
    private static string Strip(string text, params string[] names)
    {
        foreach (var name in names)
        {
            var begin = text.IndexOf("//@@" + name + "_BEGIN", StringComparison.Ordinal);
            var endMarker = "//@@" + name + "_END";
            var end = text.IndexOf(endMarker, StringComparison.Ordinal);
            if (begin < 0 || end < begin)
                throw new InvalidOperationException("terrain shader marker " + name + " is missing");
            text = text.Remove(begin, end + endMarker.Length - begin);
        }
        return text;
    }

    private static readonly string[] BakedOnlyUniforms = { "bake_tex", "bake_size", "bake_layer", "bake_snow_tex", "bake_snow_size", "bake_snow" };
    private static readonly Dictionary<Shader, string[]> BakedUniformNames = new();

    /// <summary>Plan 501: a material of the baked variant for a full one: the same values for every uniform both programs have, and the layers of the baked ground. Plan 1524: <paramref name="airless"/> picks the variant for a body whose map is the base.</summary>
    public static ShaderMaterial CreateBakedMaterial(ShaderMaterial full, Texture layers, int size, Texture snowLayers, int snowSize, bool airless = false)
    {
        var baked = new ShaderMaterial { Shader = airless ? BakedAirlessShader : BakedShader, ResourceName = full.ResourceName + " baked" };
        baked.SetShaderParameter("bake_tex", layers);
        baked.SetShaderParameter("bake_size", (float)size);
        baked.SetShaderParameter("bake_snow_tex", snowLayers);
        baked.SetShaderParameter("bake_snow_size", (float)snowSize);
        SyncBaked(full, baked, null);
        return baked;
    }

    /// <summary>
    /// Plan 501: copies every uniform value the baked variant shares with its full material onto it (those that changed since the last call, when <paramref name="last"/> holds the values copied then).
    /// The terrain's code and the harness switches set the full material; the baked ones follow within a few frames.
    /// </summary>
    public static void SyncBaked(ShaderMaterial full, ShaderMaterial baked, Dictionary<string, Variant>? last)
    {
        var shader = baked.Shader;
        if (!BakedUniformNames.TryGetValue(shader, out var names))
            BakedUniformNames[shader] = names = shader.GetShaderUniformList().Select(entry => entry.AsGodotDictionary()["name"].AsString()).Where(name => Array.IndexOf(BakedOnlyUniforms, name) < 0).ToArray();
        foreach (var name in names)
        {
            var value = full.GetShaderParameter(name);
            if (last is not null)
            {
                if (last.TryGetValue(name, out var before) && before.Equals(value))
                    continue;
                last[name] = value;
            }
            baked.SetShaderParameter(name, value);
        }
    }

    /// <summary>A material for one body from its colour map and the four detail textures (a null one stays white: no modulation from that family).</summary>
    public static ShaderMaterial CreateMaterial(string name, Texture2D map, Texture2D?[] detail, float[] meanLuminance, int bodyId, double radiusMetres = 0.0, BiomeSurfaceImages? biome = null)
    {
        var material = new ShaderMaterial { Shader = Shader, ResourceName = name };
        material.SetShaderParameter("map_tex", map);
        var names = new[] { "grass_tex", "rock_tex", "sand_tex", "snow_tex" };
        for (var i = 0; i < 4 && i < detail.Length; i++)
            if (detail[i] is { } texture)
                material.SetShaderParameter(names[i], texture);
        for (var i = 0; i < 4; i++)
        {
            var c = TerrainShadingRules.FamilyColour[i];
            material.SetShaderParameter("fam_col" + i, new Vector3((float)c[0], (float)c[1], (float)c[2]));
        }
        material.SetShaderParameter("beach_a", new Vector3((float)TerrainShadingRules.ShoreSandFullMetres, (float)TerrainShadingRules.ShoreSandEndMetres, (float)TerrainShadingRules.ShoreSandWobbleMetres));
        material.SetShaderParameter("beach_cos", new Vector2(
            (float)Math.Cos(TerrainShadingRules.ShoreSandSteepDegrees * Math.PI / 180.0), (float)Math.Cos(TerrainShadingRules.ShoreSandFlatDegrees * Math.PI / 180.0)));
        var sandColour = TerrainShadingRules.ShoreSandColour;
        // PERIAPSIS_BEACH_VARY=0 draws the even band of plan 351 (the before picture of plan 411).
        var vary = System.Environment.GetEnvironmentVariable("PERIAPSIS_BEACH_VARY") != "0";
        material.SetShaderParameter("beach_var", vary
            ? new Vector3((float)TerrainShadingRules.ShoreSandWiderBy, (float)TerrainShadingRules.ShoreSandNarrowerBy, (float)TerrainShadingRules.ShoreSandSteepVariation)
            : new Vector3(0f, 0f, 1f));
        material.SetShaderParameter("beach_var_cos", new Vector2(
            (float)Math.Cos(TerrainShadingRules.ShoreSandSteepVaryDegrees * Math.PI / 180.0), (float)Math.Cos(TerrainShadingRules.ShoreSandFlatVaryDegrees * Math.PI / 180.0)));
        material.SetShaderParameter("beach_col", new Vector3((float)sandColour[0], (float)sandColour[1], (float)sandColour[2]));
        material.SetShaderParameter("map_base", TerrainShadingRules.UsesMapAsBase(bodyId) ? 1.0f : 0.0f);
        material.SetShaderParameter("weight_fix", System.Environment.GetEnvironmentVariable("PERIAPSIS_TERRAIN_WEIGHTFIX") == "0" ? 0.0f : 1.0f);
        if (biome is not null)
            SetBiome(material, biome);
        // Plan 339: the dressing of a body that is not the home one (macro noise, slope, highlands, craters), all from the shared rules.
        var look = TerrainShadingRules.BodyLook(bodyId);
        var macro = TerrainShadingRules.MacroCellMetres;
        var crater = TerrainShadingRules.CraterCellMetres;
        material.SetShaderParameter("body_radius", (float)Math.Max(radiusMetres, 1000.0));
        material.SetShaderParameter("look_a", new Vector4((float)look.Macro, (float)look.Highland, (float)look.SlopeDarken, System.Environment.GetEnvironmentVariable("PERIAPSIS_CRATER_EDGE") == "off" ? 0f : (float)look.Crater));
        material.SetShaderParameter("look_b", new Vector2((float)look.ElevationScaleMetres, (float)look.TintJitterMetres));
        material.SetShaderParameter("macro_cells_a", new Vector3((float)macro[0], (float)macro[1], (float)macro[2]));
        material.SetShaderParameter("macro_cells_b", new Vector4((float)macro[3], (float)macro[4], (float)macro[5], (float)macro[6]));
        material.SetShaderParameter("macro_persistence", (float)TerrainShadingRules.MacroPersistence);
        material.SetShaderParameter("crater_cells", new Vector4((float)crater[0], (float)crater[1], (float)crater[2], (float)crater[3]));
        var occ = TerrainShadingRules.CraterCellOccupancy;
        material.SetShaderParameter("crater_occupancy", new Vector4((float)occ[0], (float)occ[1], (float)occ[2], (float)occ[3]));
        material.SetShaderParameter("crater_fade", new Vector3((float)TerrainShadingRules.CraterFadeStartFootprint, (float)TerrainShadingRules.CraterFadeEndFootprint, (float)TerrainShadingRules.CraterStrengthScale));
        // Plan 381: craters by size (fresh and bright when small, sun-shaded walls when large, nothing under a few pixels) and the colour map's own craters softened (PERIAPSIS_CRATERS=old: as before).
        var oldCraters = System.Environment.GetEnvironmentVariable("PERIAPSIS_CRATERS") == "old";
        // PERIAPSIS_CRATER_EDGE=0 draws the crater cut at the cell face (the before picture of the moon's seam).
        material.SetShaderParameter("crater_edge", System.Environment.GetEnvironmentVariable("PERIAPSIS_CRATER_EDGE") == "0" ? 0.0f : 1.0f);
        material.SetShaderParameter("crater_new", new Vector4((float)TerrainShadingRules.CraterSmallRadiusMetres, (float)TerrainShadingRules.CraterLargeRadiusMetres, (float)TerrainShadingRules.FreshFloorBoost, (float)TerrainShadingRules.FreshHaloBoost));
        material.SetShaderParameter("crater_wall", new Vector3((float)TerrainShadingRules.WallShade, (float)TerrainShadingRules.CraterVisibleStartPixels, (float)TerrainShadingRules.CraterVisibleFullPixels));
        if (!oldCraters && TerrainShadingRules.UsesMapAsBase(bodyId))
        {
            material.SetShaderParameter("crater_soft", (float)TerrainShadingRules.MapCraterContrast(look.Crater));
            material.SetShaderParameter("crater_bump", (float)TerrainShadingRules.MapCraterBump(look.Crater));
        }
        material.SetShaderParameter("slope_cos", new Vector2(
            (float)Math.Cos(TerrainShadingRules.LookSlopeStartDegrees * Math.PI / 180.0), (float)Math.Cos(TerrainShadingRules.LookSlopeFullDegrees * Math.PI / 180.0)));
        material.SetShaderParameter("proc_fade", new Vector2((float)TerrainShadingRules.ProceduralFadeNear, (float)TerrainShadingRules.ProceduralFadeFar));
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

    /// <summary>Plan 343: the baked biome images as three textures on a terrain material (bilinear, longitude wraps), and the border-meander amplitude (1.2 texels in uv).</summary>
    public static void SetBiome(ShaderMaterial material, BiomeSurfaceImages biome)
    {
        material.SetShaderParameter("biome_soil", Texture(biome, biome.Soil));
        material.SetShaderParameter("biome_family", Texture(biome, biome.Family));
        material.SetShaderParameter("biome_look", Texture(biome, biome.Look));
        material.SetShaderParameter("biome_soil_scale", (float)biome.SoilScale);
        material.SetShaderParameter("biome_warp", 1.2f / biome.Width);
        material.SetShaderParameter("biome_on", 1.0f);
        material.SetMeta("has_biome", true);
    }

    private static ImageTexture Texture(BiomeSurfaceImages biome, byte[] rgba) =>
        ImageTexture.CreateFromImage(Image.CreateFromData(biome.Width, biome.Height, false, Image.Format.Rgba8, rgba));

    /// <summary>Plan 372: the body's relief maps on a terrain material (they carry the far terrain's slope and shadow), and the sun's direction (world space, toward the sun).</summary>
    public static void SetRelief(ShaderMaterial material, Texture2D slope, Texture2D horizonA, Texture2D horizonB)
    {
        material.SetShaderParameter("relief_tex", slope);
        material.SetShaderParameter("horizon_a", horizonA);
        material.SetShaderParameter("horizon_b", horizonB);
        material.SetShaderParameter("horizon_max", (float)ReliefMapRules.MaxHorizonRadians);
        material.SetShaderParameter("shadow_soft", (float)ReliefMapRules.ShadowSoftnessRadians);
    }

    public static void SetReliefAmount(ShaderMaterial material, float amount, Vector3 sunWorld)
    {
        material.SetShaderParameter("relief_on", amount);
        material.SetShaderParameter("relief_sun", sunWorld);
    }

    /// <summary>Harness switch (plan 343): the biome dressing on or off on a terrain material that has biome images (the before and after pictures).</summary>
    public static void SetBiomeEnabled(ShaderMaterial material, bool enabled) =>
        material.SetShaderParameter("biome_on", enabled && material.HasMeta("has_biome") ? 1.0f : 0.0f);

    /// <summary>The preset's shader levels on a terrain material (plan 345): the octave retirement bias and the detail lookups (see the shader's uniforms).</summary>
    public static void SetQuality(ShaderMaterial material, float lodBias, float detailQuality)
    {
        material.SetShaderParameter("lod_bias", lodBias);
        material.SetShaderParameter("detail_quality", detailQuality);
    }

    /// <summary>Harness switches: the colour alone as emission (no lighting), the detail layers and the colour-map smoothing.</summary>
    public static void SetModes(ShaderMaterial material, bool albedoOnly, bool detail, bool smoothing)
    {
        material.SetShaderParameter("debug_albedo", albedoOnly ? 1.0f : 0.0f);
        material.SetShaderParameter("detail_on", detail ? 1.0f : 0.0f);
        material.SetShaderParameter("smooth_on", smoothing ? 1.0f : 0.0f);
    }

    // The one text of the terrain shader. Marked parts: BAKEDECL, BAKEVERT and BAKED belong to the baked variant only (plan 501), HEAVY (the ground noise, crater and body-look functions) and FULL (the
    // full ground block) to the full one only; the markers are comments, so a text with them left in compiles too.
    private static readonly string Template = @"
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
// Plan 1502 harness: 0 leaves out the fine or the coarse detail lookups, or the whole procedural ground block (the cost split of the ground shader).
uniform float fine_on = 1.0;
uniform float coarse_on = 1.0;
uniform float ground_on = 1.0;
// Plan 1502: 1 = the cheaper detail lookups (a triplanar plane under plane_min weight is dropped, the fine layer turns its second lookup off past 400 m, the coarse layer has one); 0 = as before (plane_min 0.02).
uniform float opt_detail = 1.0;
uniform float plane_min = 0.08;
// Plan 501 harness: 0 reads the colour map even where the ground block replaces it (the shader as it was before the plan).
uniform float map_skip = 1.0;
uniform float smooth_on = 1.0;
uniform float debug_albedo = 0.0;
// Plan 345: the quality preset. lod_bias multiplies the pixel footprint that retires a noise octave or a crater layer (1.5: an octave goes when its cell is under one and a half pixels;
// a larger value drops the fine octaves sooner, so far ground is cheaper); detail_quality 2 = both detail lookups everywhere, 1 = the second (turned) lookup only within 1500 m, 0 = one lookup.
uniform float lod_bias = 1.5;
// Plan 345 harness: 0 draws the sheen the ground had before it was made matte (roughness 0.95, the default specular), for the before and after pictures.
uniform float matte_on = 1.0;
// Plan 354 harness: 0 draws the family shares as they were before they were made to sum to 1 (the dark smears on steep slopes), for the before and after pictures.
uniform float weight_fix = 1.0;
uniform float detail_quality = 2.0;

// Plan 351: the shoreline sand band, whatever the biome: x full below (m), y gone above (m), z the noise wobble of the edges (m); cosines of the steep and flat limits; the sand colour.
uniform vec3 beach_a = vec3(4.0, 8.0, 1.5);
uniform vec2 beach_cos = vec2(0.8988, 0.9848);
uniform vec3 beach_col = vec3(0.42, 0.36, 0.24);
// Plan 411: the band's width varies along the coast: x wider by (at the top of the noise), y narrower by (at the bottom), z the share of the variation left on a steep coast; the cosines of the steep and flat limits of the variation.
uniform vec3 beach_var = vec3(3.0, 1.0, 0.25);
uniform vec2 beach_var_cos = vec2(0.9063, 0.9945);
" + HazeShader.Chunk + GlobeShader.DeOutlineChunk + @"
" + GlobeShader.Chunk + GlobeShader.EclipseChunk + @"
uniform vec3 fam_col0 = vec3(0.1, 0.2, 0.04);
uniform vec3 fam_col1 = vec3(0.2, 0.19, 0.17);
uniform vec3 fam_col2 = vec3(0.35, 0.3, 0.2);
uniform vec3 fam_col3 = vec3(0.85, 0.87, 0.9);
uniform float map_base = 0.0;
uniform float body_radius = 600000.0;
uniform vec4 look_a = vec4(0.35, 0.1, 0.4, 0.5);
uniform vec2 look_b = vec2(4000.0, 9000.0);
uniform vec3 macro_cells_a = vec3(40000.0, 16000.0, 7000.0);
uniform vec4 macro_cells_b = vec4(3000.0, 1300.0, 560.0, 240.0);
uniform float macro_persistence = 0.78;
uniform vec4 crater_cells = vec4(6000.0, 1500.0, 400.0, 100.0);
uniform vec4 crater_occupancy = vec4(0.03, 0.07, 0.12, 0.18);
uniform vec3 crater_fade = vec3(3.0, 30.0, 0.6);
uniform vec4 crater_new = vec4(70.0, 260.0, 0.30, 0.15);
uniform vec3 crater_wall = vec3(0.45, 4.0, 18.0);
uniform float crater_edge = 1.0;
uniform float crater_soft = 1.0;
uniform float crater_bump = 0.0;
uniform vec2 slope_cos = vec2(0.9976, 0.9135);
uniform vec2 proc_fade = vec2(20000.0, 150000.0);
// Plan 343: the biome images (blurred, see BiomeSurfaceImages): soil colour and strength, family targets, tone / crater / slope multipliers. biome_on 0 draws the ground without them.
uniform sampler2D biome_soil : filter_linear, repeat_enable, hint_default_black;
uniform sampler2D biome_family : filter_linear, repeat_enable, hint_default_black;
uniform sampler2D biome_look : filter_linear, repeat_enable, hint_default_white;
uniform float biome_on = 0.0;
// Plan 372: the globe's relief maps carried onto the far terrain: past relief_fade (metres from the camera) the mesh's own coarse normal gives way to the map's slopes, and the sun is
// shut out by the stored horizons. relief_on 0 (no maps yet) leaves the mesh normal and light alone.
uniform sampler2D relief_tex : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform sampler2D horizon_a : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform sampler2D horizon_b : filter_linear_mipmap, repeat_enable, hint_default_black;
uniform float relief_on = 0.0;
uniform vec2 relief_fade = vec2(20000.0, 80000.0);
uniform vec3 relief_sun = vec3(0.0, 1.0, 0.0);
uniform float horizon_max = 0.7;
uniform float shadow_soft = 0.05;

uniform float biome_soil_scale = 1.0;
uniform float biome_warp = 0.0;

varying float elev;
varying vec4 fam;
varying vec3 tile_pos;
varying vec3 mnormal;
varying float cos_slope;
//@@BAKEDECL_BEGIN
// Plan 501 (the baked variant of this shader, see BakedCode): the home ground's colour of a mid or far chunk, baked on a background thread (TerrainGroundBake): one layer per chunk, the chunk's
// own layer in the instance uniform. rgb = the colour without the fine noise over the colour scale (sRGB code), a = the coarse noise value.
uniform sampler2DArray bake_tex : filter_linear_mipmap_anisotropic, repeat_disable;
uniform float bake_size = 256.0;
instance uniform int bake_layer = 0;
// Plan 1516: a chunk with snow in it also has the same layer of this second, smaller array: rgb = the ground colour at full snow cover over the snow colour scale (sRGB code), a = the snow cover's
// per-texel argument (coarse noise plus the family snow share) coded over -0.8 to 0.8. The fine noise's half is added per pixel, the cover made from it, and the two colours mixed by it.
uniform sampler2DArray bake_snow_tex : filter_linear_mipmap_anisotropic, repeat_disable;
uniform float bake_snow_size = 128.0;
instance uniform float bake_snow = 0.0;
varying vec2 chunk_t;
//@@BAKEDECL_END

void vertex() {
    fam = CUSTOM0;
//@@BAKEVERT_BEGIN
    chunk_t = CUSTOM2.xy;
//@@BAKEVERT_END
    tile_pos = CUSTOM1.xyz;
    mnormal = NORMAL;
    elev = UV2.x;
    cos_slope = UV2.y;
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

// Periodic 3D value noise: the tiling position repeats every 4096 m, so `cells` lattice cells span the period and the field is seamless across chunks.
float hash3(ivec3 p, int cells, uint seed) {
    // Plan 345: `cells` is a power of two, so the wrap is a mask (the same result for negatives in two's complement) instead of two integer modulos, which are slow on an integrated GPU.
    p = p & ivec3(cells - 1);
    uint h = uint(p.x) * 73856093u ^ uint(p.y) * 19349663u ^ uint(p.z) * 83492791u ^ seed;
    h ^= h >> 15u; h *= 0x2c1b3c6du; h ^= h >> 12u; h *= 0x297a2d39u; h ^= h >> 15u;
    return float(h & 0xffffffu) / 16777215.0;
}

float vnoise(vec3 x, int cells, uint seed) {
    vec3 q = x * (float(cells) / 4096.0);
    vec3 i = floor(q);
    vec3 f = q - i;
    f = f * f * (3.0 - 2.0 * f);
    ivec3 b = ivec3(i);
    float c000 = hash3(b, cells, seed);
    float c100 = hash3(b + ivec3(1, 0, 0), cells, seed);
    float c010 = hash3(b + ivec3(0, 1, 0), cells, seed);
    float c110 = hash3(b + ivec3(1, 1, 0), cells, seed);
    float c001 = hash3(b + ivec3(0, 0, 1), cells, seed);
    float c101 = hash3(b + ivec3(1, 0, 1), cells, seed);
    float c011 = hash3(b + ivec3(0, 1, 1), cells, seed);
    float c111 = hash3(b + ivec3(1, 1, 1), cells, seed);
    return mix(mix(mix(c000, c100, f.x), mix(c010, c110, f.x), f.y), mix(mix(c001, c101, f.x), mix(c011, c111, f.x), f.y), f.z);
}

// One triplanar lookup of a detail image (a high-pass luminance ratio, see BodyNodes): the coordinates are turned by `rot`, scaled and shifted first.
float detail_lookup(sampler2D t, vec3 p, vec3 dx, vec3 dy, vec3 w, float tile, mat2 rot, float scale, vec2 shift) {
    float d = 0.0;
    float used = 0.0;
    float k = scale / tile;
    if (w.x > plane_min) { used += w.x; d += w.x * textureGrad(t, rot * p.yz * k + shift, rot * dx.yz * k, rot * dy.yz * k).r; }
    if (w.y > plane_min) { used += w.y; d += w.y * textureGrad(t, rot * p.xz * k + shift, rot * dx.xz * k, rot * dy.xz * k).r; }
    if (w.z > plane_min) { used += w.z; d += w.z * textureGrad(t, rot * p.xy * k + shift, rot * dx.xy * k, rot * dy.xy * k).r; }
    return d / max(used, 0.001);
}

// One family's detail value at a tile size, over its mean so a patch averages 1. Plan 339: two lookups, the second turned 37 degrees and 1.37 times finer with an offset,
// combined as 1 + (a + b - 2) / sqrt(2): the mean stays 1 and the contrast stays, but the pattern no longer repeats at the tile size (the two periods do not line up).
float detail_value(sampler2D t, float mean_ratio, vec3 p, vec3 dx, vec3 dy, vec3 w, float tile, bool second) {
    float a = detail_lookup(t, p, dx, dy, w, tile, mat2(vec2(1.0, 0.0), vec2(0.0, 1.0)), 1.0, vec2(0.0)) / mean_ratio;
    if (!second) { return a; }
    float b = detail_lookup(t, p, dx, dy, w, tile, mat2(vec2(0.7986, 0.6018), vec2(-0.6018, 0.7986)), 1.37, vec2(0.317, 0.713)) / mean_ratio;
    return 1.0 + (a + b - 2.0) * 0.70711;
}

// Fixed turns of the body-fixed position, so a lattice's axes never line up with the surface (value noise on a cubic lattice shows streaks along its axes).
const mat3 ROT0 = mat3(vec3(0.64864, 0.68211, -0.33762), vec3(-0.57400, 0.72972, 0.37152), vec3(0.49979, -0.04719, 0.86486));
const mat3 ROT1 = mat3(vec3(0.59684, 0.28817, 0.74882), vec3(-0.77196, -0.04821, 0.63384), vec3(0.21876, -0.95636, 0.19368));
const mat3 ROT2 = mat3(vec3(-0.11965, 0.19459, -0.97356), vec3(-0.81233, -0.58296, -0.01668), vec3(-0.57079, 0.78886, 0.22783));

float hash_np(ivec3 p, uint seed) {
    uint h = uint(p.x) * 73856093u ^ uint(p.y) * 19349663u ^ uint(p.z) * 83492791u ^ seed;
    h ^= h >> 15u; h *= 0x2c1b3c6du; h ^= h >> 12u; h *= 0x297a2d39u; h ^= h >> 15u;
    return float(h & 0xffffffu) / 16777215.0;
}

// Non-periodic 3D value noise (plan 339): the body-fixed position in metres, `cell` metres per lattice cell.
float vnoise_np(vec3 x, float cell, uint seed) {
    vec3 q = x / cell;
    vec3 i = floor(q);
    vec3 f = q - i;
    f = f * f * (3.0 - 2.0 * f);
    ivec3 b = ivec3(i);
    float c000 = hash_np(b, seed);
    float c100 = hash_np(b + ivec3(1, 0, 0), seed);
    float c010 = hash_np(b + ivec3(0, 1, 0), seed);
    float c110 = hash_np(b + ivec3(1, 1, 0), seed);
    float c001 = hash_np(b + ivec3(0, 0, 1), seed);
    float c101 = hash_np(b + ivec3(1, 0, 1), seed);
    float c011 = hash_np(b + ivec3(0, 1, 1), seed);
    float c111 = hash_np(b + ivec3(1, 1, 1), seed);
    return mix(mix(mix(c000, c100, f.x), mix(c010, c110, f.x), f.y), mix(mix(c001, c101, f.x), mix(c011, c111, f.x), f.y), f.z);
}

//@@HEAVY_BEGIN
float macro_octave(vec3 p, float cell, uint seed, float footprint) {
    float vis = clamp(1.0 - (footprint * lod_bias) / cell, 0.0, 1.0);
    return vis > 0.0 ? vis * (vnoise_np(p, cell, seed) * 2.0 - 1.0) : 0.0;
}

// The non-repeating large-scale field: x and y are two independent fields in about [-1, 1] (brightness, and where the palette is looked up), z a third for the slope patches.
vec3 macro_noise(vec3 p, float footprint) {
    float a = 0.0, b = 0.0, c = 0.0, norm = 0.0, amp = 1.0;
    float cells[7] = float[7](macro_cells_a.x, macro_cells_a.y, macro_cells_a.z, macro_cells_b.x, macro_cells_b.y, macro_cells_b.z, macro_cells_b.w);
    for (int k = 0; k < 7; k++) {
        a += amp * macro_octave(ROT0 * p, cells[k], 101u + uint(k) * 31u, footprint);
        b += amp * macro_octave(ROT1 * p + vec3(7919.0, 104729.0, 1299709.0), cells[k] * 1.13, 211u + uint(k) * 37u, footprint);
        c += amp * macro_octave(ROT2 * p + vec3(15485863.0, 32452843.0, 49979687.0), cells[k] * 0.81, 307u + uint(k) * 41u, footprint);
        norm += amp;
        amp *= macro_persistence;
    }
    return vec3(a, b, c) / norm;
}

// Plan 351: the ground's multi-scale noise, x = the coarse octaves (patches of tens to thousands of metres), y = the fine ones (grain), z = the dry / lush colour patches, each about [-1, 1].
// The six coarse octaves (cells 6 km down to 128 m) are NOT periodic: they are lattices of the body-fixed position `np` (metres), each on its own turned and shifted copy so no two share an axis,
// so nothing repeats however far the camera looks (the periodic noise of plan 326 repeated every 4,096 m, which from the hub's height was a visible tiling). The four fine octaves (64 m to 8 m cells)
// stay periodic at 4,096 m, which is invisible at that grain, but their strength follows a slow non-periodic field so a repeat of the same grain is never at the same strength.
// An octave whose cell is under about one and a half pixels (footprint = metres per pixel) fades out: no aliasing.
vec3 ground_noise(vec3 p, vec3 np, float footprint) {
    float lo = 0.0, hi = 0.0, col = 0.0;
    float lo_n = 0.0, hi_n = 0.0, col_n = 0.0;
    float slow = 0.0;
    float cells_m[6] = float[6](6144.0, 2560.0, 1024.0, 512.0, 256.0, 128.0);
    float amps[6] = float[6](0.6, 0.8, 1.0, 0.7, 0.49, 0.343);
    for (int k = 0; k < 6; k++) {
        float cell_m = cells_m[k];
        float vis = clamp(1.0 - (footprint * lod_bias) / cell_m, 0.0, 1.0);
        bool is_patch = k < 4;
        if (is_patch && map_base > 0.5) { vis = 0.0; }
        if (vis > 0.0) {
            mat3 rot = (k % 3 == 0) ? ROT0 : ((k % 3 == 1) ? ROT1 : ROT2);
            float raw = vnoise_np(rot * np + vec3(float(k) * 7919.0 + 311.0, float(k) * 104729.0 + 17.0, float(k) * 1299709.0 + 523.0), cell_m * (1.0 + 0.037 * float(k)), 11u + uint(k) * 7919u) * 2.0 - 1.0;
            lo += amps[k] * vis * raw;
            if (is_patch) { col += amps[k] * vis * raw; }
            if (k == 1) { slow = raw * vis; }
        }
        lo_n += amps[k];
        if (is_patch) { col_n += amps[k]; }
    }
    float amp = 0.2401;
    int cells = 64;
    for (int k = 4; k < 8; k++) {
        float cell_m = 4096.0 / float(cells);
        float vis = clamp(1.0 - (footprint * lod_bias) / cell_m, 0.0, 1.0);
        if (vis > 0.0) { hi += amp * vis * (vnoise(p, cells, 11u + uint(k) * 7919u) * 2.0 - 1.0); }
        hi_n += amp;
        amp *= 0.7;
        cells *= 2;
    }
    return vec3(lo / lo_n, hi / hi_n * (1.0 + 0.5 * slow), col / col_n);
}

// One crater lattice: a crater sits inside its cell (centre kept in the middle 30 %, radius at most a quarter of the cell, so nothing crosses a cell edge). Plan 381: its effect fades out with its
// width on screen (nothing under a few pixels), and by size: a small crater is a fresh one, a brighter floor and a faint halo (never a dark dot); a large one has no tone of its own, its inner walls are lit or
// shaded by the sun (the wall facing the sun lit, the other in shade, stronger at a low sun, none overhead), with wide soft edges. Returns a brightness change. `up` and `sun` are in the lattice's own rotated frame.
float crater_layer(vec3 p, vec3 up, vec3 sun, float footprint, float cell, uint seed, float occupancy) {
    vec3 q = p / cell;
    vec3 ci = floor(q);
    vec3 f = q - ci;
    ivec3 b = ivec3(ci);
    if (hash_np(b, seed) > occupancy) { return 0.0; }
    vec3 c = vec3(hash_np(b, seed + 1u), hash_np(b, seed + 2u), hash_np(b, seed + 3u)) * 0.3 + 0.35;
    float age = hash_np(b, seed + 5u);
    float size = hash_np(b, seed + 4u);
    float r = mix(0.06, 0.25, size * size * size); // many small, very few large
    float width_px = 2.0 * r * cell / max(footprint * (lod_bias / 1.5), 0.0001);
    float seen = smoothstep(crater_wall.y, crater_wall.z, width_px);
    if (seen <= 0.0) { return 0.0; }
    float wobble = vnoise_np(p, cell * 0.12, seed + 9u) * 2.0 - 1.0;
    vec3 away = f - c;
    float d = length(away) / r * (1.0 + 0.16 * wobble);
    float small_share = 1.0 - smoothstep(crater_new.x, crater_new.y, r * cell);
    // Small and fresh: the floor and the halo are brighter than the ground, the youngest the most.
    float fresh = (crater_new.z * (1.0 - smoothstep(0.2, 1.0, d)) + crater_new.w * smoothstep(0.7, 1.0, d) * (1.0 - smoothstep(1.0, 2.2, d))) * (1.0 - 0.5 * age);
    // Large: the walls against the sun, along the ground (the sun's share of the ground direction), inner wall facing the sun lit, outer flank the other way round.
    vec3 flat_away = away - up * dot(away, up);
    vec3 flat_sun = sun - up * dot(sun, up);
    float side = dot(flat_away, flat_sun) / max(length(flat_away) * length(flat_sun), 0.0001);
    float inner = smoothstep(0.25, 0.95, d) * (1.0 - smoothstep(0.95, 1.15, d));
    float outer = smoothstep(0.95, 1.15, d) * (1.0 - smoothstep(1.15, 1.9, d));
    float sun_strength = length(flat_sun) / max(length(sun), 0.0001);
    float wall = crater_wall.x * sun_strength * (-side * inner + 0.5 * side * outer);
    float value = (fresh * small_share + wall * (1.0 - small_share)) * seen * mix(1.0, 0.5, age * (1.0 - small_share));
    // The rings reach up to 2.2 radii (a radius up to a quarter of the cell, the centre as near as 0.35 cells to a face), so a large crater was cut off straight at its cell's face: a seam on the ground.
    // The effect now fades to nothing toward every face (TerrainCraterLattice.EdgeFadeCells, its CPU twin), so it meets the next cell's at zero. crater_edge 0 draws the old cut (harness).
    vec3 to_face = min(f, 1.0 - f);
    return crater_edge > 0.5 ? value * smoothstep(0.0, 0.08, min(to_face.x, min(to_face.y, to_face.z))) : value;
}

// The dressing of a body that is not the home one (plan 339): the palette from its own colour map (low frequency, looked up in new places by the macro noise), brightness
// from the non-repeating macro field, high ground lighter, slopes darker and rockier, and crater rings. `pal` is the palette colour, `gn` the periodic ground noise.
vec3 body_look(vec3 pal, vec3 mac, vec3 gn, float footprint, float slope, vec3 body_pos, vec3 lk, vec3 sun_body) {
    float hl = 1.0 + look_a.y * (2.0 * smoothstep(-look_b.x, look_b.x, elev) - 1.0);
    float tone = 1.0 + look_a.x * (1.7 * mac.x + 0.7 * gn.x + 0.3 * gn.y);
    tone = max(tone, 0.12) * hl * lk.x;
    // Slopes: darker and greyer, in patches (the macro field's third component decides how much of a slope shows bare rock).
    float steep = 1.0 - smoothstep(slope_cos.y, slope_cos.x, slope);
    float lum = max(dot(pal, vec3(0.2126, 0.7152, 0.0722)), 0.002);
    vec3 rocky = mix(pal, vec3(lum), 0.45) * 0.62;
    float patch = clamp(0.65 + 0.7 * mac.z + 0.5 * gn.x, 0.0, 1.0);
    float slope_m = steep * look_a.z * lk.z * 2.0 * patch;
    vec3 col = mix(pal * tone, rocky * tone, clamp(slope_m, 0.0, 1.0));
    // Flat low ground collects dust: slightly brighter. Crater rings on top.
    float dust = (1.0 - steep) * smoothstep(0.0, 0.5, 0.5 - mac.z) * 0.08;
    col *= 1.0 + dust;
    if (look_a.w > 0.001) {
        vec3 up_b = normalize(body_pos);
        float c = crater_layer(ROT1 * body_pos, ROT1 * up_b, ROT1 * sun_body, footprint, crater_cells.x, 5003u, crater_occupancy.x)
            + crater_layer(ROT2 * body_pos + vec3(911.0, 313.0, 577.0), ROT2 * up_b, ROT2 * sun_body, footprint, crater_cells.y, 6007u, crater_occupancy.y)
            + crater_layer(ROT0 * body_pos + vec3(2711.0, 1931.0, 877.0), ROT0 * up_b, ROT0 * sun_body, footprint, crater_cells.z, 7019u, crater_occupancy.z)
            + crater_layer(ROT1 * body_pos + vec3(4241.0, 3331.0, 5167.0), ROT1 * up_b, ROT1 * sun_body, footprint, crater_cells.w, 8039u, crater_occupancy.w);
        float far_fade = 1.0 - smoothstep(crater_fade.x, crater_fade.y, footprint);
        col *= max(1.0 + look_a.w * lk.y * c * crater_fade.z * far_fade, 0.2);
    }
    return col;
}

//@@HEAVY_END
// Plan 501: the four fine octaves of ground_noise alone (cells 64 m down to 8 m, periodic), the part a baked chunk still needs per pixel.
float fine_noise(vec3 p, float footprint) {
    float hi = 0.0, hi_n = 0.0;
    float amp = 0.2401;
    int cells = 64;
    for (int k = 4; k < 8; k++) {
        float cell_m = 4096.0 / float(cells);
        float vis = clamp(1.0 - (footprint * lod_bias) / cell_m, 0.0, 1.0);
        if (vis > 0.0) { hi += amp * vis * (vnoise(p, cells, 11u + uint(k) * 7919u) * 2.0 - 1.0); }
        hi_n += amp;
        amp *= 0.7;
        cells *= 2;
    }
    return hi / hi_n;
}

void fragment() {
    // Plan 351: the body-fixed position in metres from the map's longitude and latitude (never repeats; sub-metre precision is plenty for cells of 128 m and up).
    float lon = (UV.x - 0.5) * 6.2831853;
    float lat = (0.5 - UV.y) * 3.14159265;
    vec3 body_pos = vec3(cos(lat) * sin(lon), sin(lat), -cos(lat) * cos(lon)) * body_radius;
    float proc_f = 1.0 - smoothstep(proc_fade.x, proc_fade.y, length(VERTEX));
    float dist = length(VERTEX);
    vec3 tdx = dFdx(tile_pos);
    vec3 tdy = dFdy(tile_pos);
    float smooth_f = (1.0 - smoothstep(smooth_fade.x, smooth_fade.y, dist)) * smooth_on;
    // Plan 501: on the home body inside the procedural fade (20 km) the ground block replaces the colour map's colour whole (proc_f is exactly 1 there), so the map is not read at all.
    // Plan 1524: the same on a body whose colour map is the base: the ground block's palette comes from its own map reads (body_look), and the relief maps that need the base's bump start 20 km out, past this.
    bool ground_covers = map_skip > 0.5 && proc_f > 0.9999 && detail_on > 0.5 && ground_on > 0.5;
    vec3 base = vec3(0.0);
    vec2 bump_slope = vec2(0.0);
    if (!ground_covers) {
    base = texture(map_tex, UV).rgb;
    if (map_base < 0.5 && proc_f < 0.999) { base = map_deoutline(map_tex, UV, base); }
    if (crater_soft < 0.999) {
        vec2 tsz = vec2(textureSize(map_tex, 0));
        moon_map(map_tex, UV, vec2(length(dFdx(UV * tsz)), length(dFdy(UV * tsz))), crater_soft, crater_bump, base, bump_slope);
    }
    if (smooth_f > 0.001 && crater_soft > 0.999) {
        base = mix(base, map_smooth(UV), smooth_f);
    }
    }

    float fine_f = (1.0 - smoothstep(fine_fade.x, fine_fade.y, dist)) * detail_on * fine_on;
    float coarse_f = (1.0 - smoothstep(coarse_fade.x, coarse_fade.y, dist)) * detail_on * coarse_on;
    float m = 1.0;
    if (fine_f > 0.001 || coarse_f > 0.001) {
        vec3 w = pow(abs(normalize(mnormal)), vec3(4.0));
        w /= (w.x + w.y + w.z);
        vec4 f = fam;
        float fine_sum = 0.0;
        float coarse_sum = 0.0;
        // Plan 345: a layer that has faded out is not looked up at all (the fine one is gone past ~700 m, the coarse one past ~6 km), and the turned second lookup is a quality option.
        bool two = detail_quality > 1.5 || (detail_quality > 0.5 && dist < 1500.0);
        // Plan 1502: the turned second lookup of the fine layer only within 400 m (its strength is under half there), none for the coarse layer (the slow strength noise breaks its repeat).
        bool two_c = two && opt_detail < 0.5;
        if (opt_detail > 0.5) { two = two && dist < 400.0; }
        if (fine_f > 0.001) {
            if (f.x > 0.01) { fine_sum += f.x * fine_strength.x * (detail_value(grass_tex, detail_mean.x, tile_pos, tdx, tdy, w, fine_tile.x, two) - 1.0); }
            if (f.y > 0.01) { fine_sum += f.y * fine_strength.y * (detail_value(rock_tex, detail_mean.y, tile_pos, tdx, tdy, w, fine_tile.y, two) - 1.0); }
            if (f.z > 0.01) { fine_sum += f.z * fine_strength.z * (detail_value(sand_tex, detail_mean.z, tile_pos, tdx, tdy, w, fine_tile.z, two) - 1.0); }
            if (f.w > 0.01) { fine_sum += f.w * fine_strength.w * (detail_value(snow_tex, detail_mean.w, tile_pos, tdx, tdy, w, fine_tile.w, two) - 1.0); }
        }
        if (coarse_f > 0.001) {
            if (f.x > 0.01) { coarse_sum += f.x * coarse_strength.x * (detail_value(grass_tex, detail_mean.x, tile_pos, tdx, tdy, w, fine_tile.x * coarse_factor, two_c) - 1.0); }
            if (f.y > 0.01) { coarse_sum += f.y * coarse_strength.y * (detail_value(rock_tex, detail_mean.y, tile_pos, tdx, tdy, w, fine_tile.y * coarse_factor, two_c) - 1.0); }
            if (f.z > 0.01) { coarse_sum += f.z * coarse_strength.z * (detail_value(sand_tex, detail_mean.z, tile_pos, tdx, tdy, w, fine_tile.z * coarse_factor, two_c) - 1.0); }
            if (f.w > 0.01) { coarse_sum += f.w * coarse_strength.w * (detail_value(snow_tex, detail_mean.w, tile_pos, tdx, tdy, w, fine_tile.w * coarse_factor, two_c) - 1.0); }
        }
        // Plan 351: the detail textures repeat (16 m and 256 m tiles); a slow non-periodic field varies how strongly each shows from place to place, so a repeat is never the same strength
        // as the last one (mean 1: the average look is unchanged).
        float dmod = vnoise_np(ROT1 * body_pos + vec3(4177.0, 9011.0, 1523.0), 700.0, 77u);
        m = (1.0 + fine_sum * fine_f * (0.7 + 0.6 * dmod)) * (1.0 + coarse_sum * coarse_f * (0.4 + 1.2 * dmod));
        // Plan 354: the rock detail (strength 0.8, two lookups that can both land in a dark crack) drove this factor below zero, so the pixel clamped to pure black; on a steep face the triplanar
        // projection stretches those cracks into black streaks. The detail never takes more than 65 % of the colour away.
        if (weight_fix > 0.5) { m = max(m, 0.35); }
    }

    vec3 colour = base * max(m, 0.0);
    if (proc_f > 0.001 && detail_on > 0.5 && ground_on > 0.5) {
        float footprint = max(length(tdx), length(tdy));
        vec3 ground = vec3(0.0);
//@@BAKED_BEGIN
//@@BAKEHOME_BEGIN
        {
            // Plan 501: the baked ground (everything but the fine octaves), the fine noise's effect on its brightness applied here. The baked colour already holds the factor of the coarse noise
            // alone, so the fine noise multiplies it by the ratio of the full factor to that one (the sea floor takes none, as in the full block, which mixes it in after the factor).
            vec2 bake_uv = (chunk_t * (bake_size - 1.0) + 0.5) / bake_size;
            vec4 bk = texture(bake_tex, vec3(bake_uv, float(bake_layer)));
            float n_mid_b = bk.a * 2.0 - 1.0;
            // The fine octaves' strength follows the second coarse octave (2.5 km cells, the one octave of the ground noise a baked chunk still makes per pixel), as in ground_noise.
            float vis_slow = clamp(1.0 - (footprint * lod_bias) / 2560.0, 0.0, 1.0);
            float slow_b = vis_slow > 0.0 ? (vnoise_np(ROT1 * body_pos + vec3(8230.0, 104746.0, 1300232.0), 2654.72, 7930u) * 2.0 - 1.0) * vis_slow : 0.0;
            float n_fine_b = fine_noise(tile_pos, footprint) * (1.0 + 0.5 * slow_b);
            float floor_m = weight_fix > 0.5 ? 0.3 : 0.1;
            float ratio = max(1.0 + 1.1 * n_mid_b + 0.8 * n_fine_b, floor_m) / max(1.0 + 1.1 * n_mid_b, floor_m);
            // The texture holds the sRGB code of the colour (a plain 8-bit array on the rendering device, no hardware decode): to linear here.
            vec3 bk_code = bk.rgb;
            vec3 bk_lin = mix(bk_code / 12.92, pow((bk_code + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), bk_code));
            vec3 bk_ground = bk_lin * @@COLOUR_SCALE@@;
            if (bake_snow > 0.5) {
                // Plan 1516: the snow cover of the full block, from the baked argument and this pixel's fine noise; the ground is linear in the cover (the baked colour is the cover at 0).
                vec2 snow_uv = (chunk_t * (bake_snow_size - 1.0) + 0.5) / bake_snow_size;
                vec4 bs = texture(bake_snow_tex, vec3(snow_uv, float(bake_layer)));
                float snow_cover_b = smoothstep(-0.15, 0.25, (bs.a * 1.6 - 0.8) + 0.5 * n_fine_b);
                vec3 bs_lin = mix(bs.rgb / 12.92, pow((bs.rgb + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), bs.rgb));
                bk_ground = mix(bk_ground, bs_lin * @@SNOW_SCALE@@, snow_cover_b);
            }
            ground = bk_ground * ratio;
            // Below the shore: sand under shallow water going to dark sea floor, by this pixel's own depth, the colour map's tint on it as on the land (the baked land colour has it already).
            float depth_b = clamp(-elev, 0.0, 200.0);
            float under_b = smoothstep(0.0, 1.5, depth_b);
            if (under_b > 0.0) {
                vec3 floor_b = mix(fam_col2 * 0.75, vec3(0.012, 0.035, 0.05), smoothstep(2.0, 40.0, depth_b));
                vec3 mid_b = textureLod(map_tex, UV, 5.0).rgb;
                vec3 broad_b = textureLod(map_tex, UV, 8.0).rgb;
                float l_mid_b = max(dot(mid_b, vec3(0.2126, 0.7152, 0.0722)), 0.002);
                float l_broad_b = max(dot(broad_b, vec3(0.2126, 0.7152, 0.0722)), 0.002);
                vec3 chroma_b = clamp((mid_b / l_mid_b) / max(broad_b / l_broad_b, vec3(0.02)), vec3(0.8), vec3(1.25));
                float lum_tint_b = clamp(l_mid_b / l_broad_b, 0.7, 1.4);
                vec3 tint_b = mix(vec3(1.0), chroma_b * lum_tint_b, 0.7);
                ground = mix(ground, floor_b * tint_b, under_b);
            }
        }
//@@BAKEHOME_END
//@@BAKEAIR_BEGIN
        {
            // Plan 1524: the ground of a body whose colour map is the base, baked (TerrainGroundBake.BakeAirlessChunk): rgb = the colour without the tone over the colour scale (sRGB code), a = the tone without the
            // fine noise over the tone scale; the second array holds the craters: r = the sun-independent change, g and b = the wall direction's east and north parts (coded over +-the crater range), whose dot
            // product with the live sun (in the body's frame) is the walls' shading. The fine noise takes its part of the tone here.
            vec2 bake_uv = (chunk_t * (bake_size - 1.0) + 0.5) / bake_size;
            vec4 bk = texture(bake_tex, vec3(bake_uv, float(bake_layer)));
            float n_fine_a = fine_noise(tile_pos, footprint);
            vec3 bk_lin = mix(bk.rgb / 12.92, pow((bk.rgb + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), bk.rgb));
            float tone_a = max(bk.a * @@TONE_SCALE@@ + 0.3 * look_a.x * n_fine_a, 0.12);
            float crater_k = 1.0;
            if (look_a.w > 0.001) {
                vec2 crater_uv = (chunk_t * (bake_snow_size - 1.0) + 0.5) / bake_snow_size;
                vec3 bc = texture(bake_snow_tex, vec3(crater_uv, float(bake_layer))).rgb * (2.0 * @@CRATER_RANGE@@) - @@CRATER_RANGE@@;
                vec3 sun_a = transpose(mat3(MODEL_MATRIX)) * relief_sun;
                vec3 east_a = vec3(cos(lon), 0.0, sin(lon));
                vec3 north_a = vec3(-sin(lat) * sin(lon), cos(lat), sin(lat) * cos(lon));
                crater_k = max(1.0 + bc.x + bc.y * dot(east_a, sun_a) + bc.z * dot(north_a, sun_a), 0.2);
            }
            ground = bk_lin * @@AIR_SCALE@@ * tone_a * crater_k;
        }
//@@BAKEAIR_END
//@@BAKED_END
//@@FULL_BEGIN
        vec3 gn = ground_noise(tile_pos, body_pos, footprint);
        float n_mid = gn.x;
        float n_fine = gn.y;
        float n_col = gn.z;
        vec4 f = fam;
        // Plan 343: the biome under this pixel. The lookup is moved by a low-frequency noise so a border meanders instead of following the image's texel grid; family shares move toward
        // the biome's (the slope rule's rock is kept), soil is its colour (home body) or a tint (others), lk = tone, crater and slope multipliers.
        float biome_k = 0.0;
        vec3 soil = vec3(1.0);
        vec3 lk = vec3(1.0);
        if (biome_on > 0.5) {
            float wy = vnoise(tile_pos + vec3(371.0, 1013.0, 17.0), 8, 4242u) * 2.0 - 1.0;
            vec2 buv = UV + vec2(gn.x, wy * 0.5) * biome_warp;
            vec4 sa = texture(biome_soil, buv);
            vec4 fa = texture(biome_family, buv);
            lk = texture(biome_look, buv).rgb * 2.0;
            biome_k = sa.a;
            soil = sa.rgb / max(sa.a, 0.02) * biome_soil_scale;
            vec4 t = f * (1.0 - biome_k) + fa;
            float keep_rock = max(t.y, f.y);
            float others = max(t.x + t.z + t.w, 0.0001);
            f = vec4(t.x, 0.0, t.z, t.w) * ((1.0 - keep_rock) / others);
            f.y = keep_rock;
        }
        float rock = f.y > 0.02 ? clamp(f.y + 0.6 * n_mid, 0.0, 1.0) : 0.0;
        float rest = max(1.0 - f.y, 0.0001);
        float scale = (1.0 - rock) / rest;
        float wg = f.x * scale;
        float ws = f.z * scale;
        float wn = f.w * scale;
        // Snow lies in patches with bare rock showing through, not as a smooth cream sheet.
        float snow_cover = smoothstep(-0.15, 0.25, n_mid + 0.5 * n_fine + (f.w - 0.5) * 0.8);
        wn *= snow_cover;
        rock = clamp(rock + f.w * (1.0 - snow_cover), 0.0, 1.0);
        // Plan 351: the shoreline sand, whatever the biome says (a space centre on grass still has a sand beach): low flat ground just above the sea, its upper edge moved by noise.
        float beach = 0.0;
        if (map_base < 0.5) {
            float shift = beach_a.z * clamp(gn.x * 2.0, -1.0, 1.0);
            float width_k = 1.0;
            if (elev < beach_a.y * (1.0 + beach_var.x) + 2.0) {
                // Plan 411: width noise of the coast, about 700 m and 200 m cells, stretched so some stretches reach none and some nearly double; less of it on a steep coast.
                float wide = 0.7 * (vnoise_np(ROT1 * body_pos + vec3(913.0, 2087.0, 311.0), 700.0, 5113u) * 2.0 - 1.0)
                           + 0.3 * (vnoise_np(ROT2 * body_pos + vec3(77.0, 1409.0, 4241.0), 200.0, 7019u) * 2.0 - 1.0);
                wide = clamp(wide * 2.6, -1.0, 1.0);
                float raw_k = wide >= 0.0 ? 1.0 + beach_var.x * wide : 1.0 + beach_var.y * wide;
                float vary = mix(beach_var.z, 1.0, smoothstep(beach_var_cos.x, beach_var_cos.y, cos_slope));
                width_k = max(0.02, 1.0 + (raw_k - 1.0) * vary);
            }
            shift *= min(width_k, 1.0);
            beach = (1.0 - smoothstep(beach_a.x * width_k + shift, beach_a.y * width_k + shift, elev)) * smoothstep(beach_cos.x, beach_cos.y, cos_slope);
            wg *= 1.0 - beach;
            rock *= 1.0 - beach;
            wn *= 1.0 - beach;
            ws = ws * (1.0 - beach) + beach;
        }
        // Plan 354: the family shares must sum to 1. On the steepest slopes the rock share is 1 (slope >= 38 degrees) and `rest` is clamped to 0.0001, so the noise that lowers `rock` (0.6 * n_mid, down
        // to 0.4) has no other family to hand the difference to (`scale` multiplies zero shares): the ground was drawn with 40 to 100 % of its colour, dark mottled smears on every steep face, on every body.
        // Whatever is missing goes back to rock.
        float share_sum = wg + rock + ws + wn;
        if (weight_fix > 0.5 && share_sum < 1.0) { rock += 1.0 - share_sum; }
        bool home_biome = biome_on > 0.5 && map_base < 0.5;
        vec3 grass_base = home_biome ? mix(fam_col0, soil, biome_k) : fam_col0;
        vec3 sand_base = home_biome ? mix(fam_col2, soil, biome_k) : fam_col2;
        vec3 grass = grass_base * mix(vec3(1.0), mix(vec3(1.9, 1.5, 0.6), vec3(1.3, 1.15, 0.85), biome_k), smoothstep(-0.05, 0.4, n_col));
        vec3 sand = mix(sand_base, beach_col, beach) * (1.0 + 0.5 * n_col);
        ground = grass * wg + fam_col1 * rock + sand * ws + fam_col3 * wn;
        ground *= max(1.0 + 1.1 * n_mid + 0.8 * n_fine, weight_fix > 0.5 ? 0.3 : 0.1); // plan 354: floor raised from 0.1 (near black) to 0.3
        if (home_biome) { ground *= lk.x; }
        // Below the shore: sand under shallow water going to dark sea floor.
        float depth = clamp(-elev, 0.0, 200.0) * (1.0 - map_base);
        ground = mix(ground, mix(fam_col2 * 0.75, vec3(0.012, 0.035, 0.05), smoothstep(2.0, 40.0, depth)), smoothstep(0.0, 1.5, depth));
        // The map at low frequency: the ground colour itself on other bodies; only a tint on the home body (its map is one flat land colour with a coast outline).
        vec3 mid = textureLod(map_tex, UV, 5.0).rgb;
        vec3 broad = textureLod(map_tex, UV, 8.0).rgb;
        float l_mid = max(dot(mid, vec3(0.2126, 0.7152, 0.0722)), 0.002);
        float l_broad = max(dot(broad, vec3(0.2126, 0.7152, 0.0722)), 0.002);
        vec3 chroma = clamp((mid / l_mid) / max(broad / l_broad, vec3(0.02)), vec3(0.8), vec3(1.25));
        float lum_tint = clamp(l_mid / l_broad, 0.7, 1.4);
        ground *= mix(vec3(1.0), chroma * lum_tint, 0.7 * (1.0 - map_base));
        float sea_f = smoothstep(0.0, 1.5, depth);
        if (map_base > 0.5) {
            // Plan 339: a body that is not the home one. The body-fixed position (from the map's longitude and latitude, so it never repeats) drives the macro field.
            vec3 mac = macro_noise(body_pos, footprint);
            vec2 jit = vec2(mac.x, mac.y * 0.5) * look_b.y / (6.2831853 * body_radius);
            vec3 pal = mix(textureLod(map_tex, UV, 6.0).rgb, textureLod(map_tex, UV + jit, 5.0).rgb, 0.7) * (wg * 1.0 + rock * 0.8 + ws * 1.1);
            // A mild warm / cool drift from the second macro field: the palette is the body's own, its patches are not all one colour.
            pal *= vec3(1.0 + 0.10 * mac.y, 1.0 + 0.02 * mac.y, 1.0 - 0.10 * mac.y);
            if (biome_on > 0.5) { pal *= mix(vec3(1.0), soil, biome_k); }
            ground = body_look(pal, mac, gn, footprint, cos_slope, body_pos, lk, transpose(mat3(MODEL_MATRIX)) * relief_sun) + fam_col3 * wn;
        }
//@@FULL_END
        ground *= max(m, 0.0);
        colour = mix(colour, ground, proc_f);
    }
    // Plan 372: far from the camera the globe's relief maps decide the slope and the shadow (the near ground keeps the mesh, bit for bit).
    float relief_f = relief_on * smoothstep(relief_fade.x, relief_fade.y, dist);
    if (relief_f > 0.001) {
        float r_lon = UV.x * 6.2831853;
        float r_lat = (UV.y - 0.5) * 3.14159265;
        vec3 r_up = vec3(cos(r_lat) * sin(r_lon), sin(r_lat), -cos(r_lat) * cos(r_lon));
        vec3 r_east;
        vec3 r_north;
        relief_frame(r_up, r_east, r_north);
        vec3 r_normal = relief_normal(texture(relief_tex, UV).rg + bump_slope, r_up, r_east, r_north);
        vec3 body_normal = normalize(mix(normalize(mnormal), r_normal, relief_f));
        mat3 to_view = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX);
        NORMAL = normalize(to_view * body_normal);
        // The sun in the body-local frame (the chunk's matrix is a rotation and a shift).
        vec3 sun_local = transpose(mat3(MODEL_MATRIX)) * relief_sun;
        float lit = relief_shadow(sun_local, r_up, r_east, r_north, texture(horizon_a, UV), texture(horizon_b, UV), horizon_max, shadow_soft);
        AO = mix(1.0, lit, relief_f);
        AO_LIGHT_AFFECT = 1.0;
    }
    // Plan 1141: another body between this one and the star (a moon in the planet's shadow): the ground's direct light takes the share of the star's disc that is left, as the globe's shader does.
    float e_floor = 0.0;
    if (eclipse_on > 0.5) {
        float e_lon = UV.x * 6.2831853;
        float e_lat = (UV.y - 0.5) * 3.14159265;
        vec3 e_up = vec3(cos(e_lat) * sin(e_lon), sin(e_lat), -cos(e_lat) * cos(e_lon));
        float e_share = eclipse_share(mat3(MODEL_MATRIX) * e_up * body_radius);
        AO = min(AO, e_share);
        AO_LIGHT_AFFECT = 1.0;
        // The ambient light the AO also takes away is given back as a small share of the ground's colour, so a shadowed moon is dim, not black (the globe keeps its ambient).
        e_floor = 0.12 * (1.0 - e_share);
    }
    // Plan 345: grass, soil and sand are matte (roughness 1, almost no specular: no sheen at a low sun); rock a little less rough, snow keeps some sheen.
    float rock_sheen = clamp(fam.y, 0.0, 1.0);
    float snow_sheen = clamp(fam.w, 0.0, 1.0);
    ROUGHNESS = matte_on > 0.5 ? 1.0 - 0.05 * rock_sheen - 0.2 * snow_sheen : 0.95;
    SPECULAR = matte_on > 0.5 ? 0.02 + 0.06 * rock_sheen + 0.28 * snow_sheen : 0.5;
    if (debug_albedo > 0.5) {
        ALBEDO = vec3(0.0);
        SPECULAR = 0.0;
        EMISSION = colour;
    } else {
        // Plan 351: distance haze, after lighting (the surface's colour thinned, the sky's colour toward the horizon added).
        float haze = haze_opacity(VERTEX, VIEW_MATRIX);
        ALBEDO = colour * (1.0 - haze);
        EMISSION = haze_colour(VERTEX, VIEW_MATRIX) * haze + colour * (1.0 - haze) * e_floor;
        SPECULAR *= 1.0 - haze;
    }
}
";
}
