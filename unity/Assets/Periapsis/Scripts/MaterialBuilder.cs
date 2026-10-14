// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Model;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds Unity Materials from extracted model material data and loaded textures.
    /// </summary>
    public static class MaterialBuilder
    {
        /// <summary>
        /// Plan 216: part materials built per path, for the harness census. Keys are
        /// <c>original:&lt;shader&gt;</c> or <c>standard:&lt;reason&gt;</c>.
        /// </summary>
        public static readonly Dictionary<string, int> Census = new Dictionary<string, int>();

        /// <summary>
        /// Create one Unity Material per model material, binding textures where available.
        /// Missing textures fall back to magenta so they are obvious in the scene.
        /// Plan 216: a material whose record names a shader the install ships (and the graphics API supports) is built on
        /// that original shader with every property from the record; anything else keeps the Standard mapping below.
        /// <paramref name="useOriginalShaders"/> false keeps every material on Standard (the navball's deliberately
        /// unlit ball).
        /// </summary>
        public static Material[] BuildMaterials(ModelExtract model, Dictionary<int, Texture2D> textures, bool useOriginalShaders = true)
        {
            if (model == null) throw new System.ArgumentNullException(nameof(model));
            if (textures == null) throw new System.ArgumentNullException(nameof(textures));

            Debug.Log($"[Periapsis] Building materials: {model.Materials.Count} materials, {textures.Count} textures available");

            var materials = model.Materials;
            var result = new Material[materials.Count];
            var fallbackUsed = 0;

            for (var i = 0; i < materials.Count; i++)
            {
                var data = materials[i];

                var original = useOriginalShaders ? TryBuildOriginal(data, textures) : null;
                if (original != null)
                {
                    original.name = data.Name ?? $"Material_{i}";
                    result[i] = original;
                    continue;
                }

                var mat = CreateMaterialForFamily(data);

                if (data.Family == MaterialFamily.DepthMask)
                {
                    // Plan 104: depth-only mask, no textures and no Standard setup.
                    mat.name = data.Name ?? $"Material_{i}";
                    result[i] = mat;
                    continue;
                }

                BindTextures(mat, data, textures, ref fallbackUsed);
                ApplyFamilyMode(mat, data);
                ApplyNormalMap(mat, data, textures);
                ApplyEmissive(mat, data, textures);

                mat.name = data.Name ?? $"Material_{i}";
                result[i] = mat;
            }

            if (fallbackUsed > 0)
                Debug.Log($"[Periapsis] {fallbackUsed} materials used first-texture fallback (no _MainTex slot at all)");

            return result;
        }

        /// <summary>
        /// Plan 216 (docs/27 §4.2–§4.3): the record's own shader from <see cref="PartShaderLibrary"/>, with every texture
        /// slot (and its scale/offset), colour and scalar the record names. Unbound slots would keep shader defaults, and
        /// those differ from what the models were authored against: an unbound <c>_SpecMap</c> washes a (Mapped) part out to
        /// white. Null when the material has no shader name (old format, v0–3), is a depth mask, or the shader is missing
        /// or unsupported; the caller then uses Standard.
        /// </summary>
        private static Material TryBuildOriginal(MaterialData data, Dictionary<int, Texture2D> textures)
        {
            string reason = null;
            if (data.Family == MaterialFamily.DepthMask) reason = "depth-mask";
            else if (string.IsNullOrEmpty(data.ShaderName)) reason = "old-format (no shader name)";
            Shader shader = null;
            if (reason == null && !PartShaderLibrary.TryGet(data.ShaderName, out shader))
                reason = PartShaderLibrary.IsLoaded ? "missing or unsupported: " + data.ShaderName : "library not loaded";
            if (reason != null)
            {
                Count("standard:" + reason);
                return null;
            }

            var mat = new Material(shader);
            foreach (var p in data.Properties)
            {
                var f = p.Floats;
                switch (p.Kind)
                {
                    case MaterialPropertyKind.Texture:
                        if (p.TextureIndex == null || p.TextureIndex.Value < 0)
                            break;
                        if (!textures.TryGetValue(p.TextureIndex.Value, out var tex) || tex == null)
                        {
                            Debug.LogWarning($"[Periapsis] Material {data.Name}: {p.Name} texture {p.TextureIndex.Value} not found; shader default kept");
                            break;
                        }
                        // The A/G-packed normal maps (62 of 65 with R = 0.5, docs/02 §7.2) get R = 1 and keep A, so both
                        // engine unpack conventions read x = A, y = G: x = R * A and x = A (the .wy form). Which one the
                        // compiled programs use is not inspected (docs/27 §7), so the texture satisfies either.
                        mat.SetTexture(p.Name, p.Name == "_BumpMap" ? RepackNormalMap(tex, keepAlpha: true) : tex);
                        if (f != null && f.Length >= 4)
                        {
                            mat.SetTextureScale(p.Name, new Vector2(f[0], f[1]));
                            mat.SetTextureOffset(p.Name, new Vector2(f[2], f[3]));
                        }
                        break;
                    case MaterialPropertyKind.Color:
                        if (f != null && f.Length >= 4)
                            mat.SetColor(p.Name, new Color(f[0], f[1], f[2], f[3]));
                        break;
                    case MaterialPropertyKind.Scalar:
                    case MaterialPropertyKind.ScalarEnum:
                        if (f != null && f.Length >= 1)
                            mat.SetFloat(p.Name, f[0]);
                        break;
                }
            }
            Count("original:" + data.ShaderName);
            return mat;
        }

        private static void Count(string key)
        {
            Census.TryGetValue(key, out var n);
            Census[key] = n + 1;
        }

        private static Material CreateMaterialForFamily(MaterialData data)
        {
            switch (data.Family)
            {
                case MaterialFamily.Unlit:
                    // Standard shader with lighting disabled. Supports both _MainTex and _Color,
                    // which no Unity built-in unlit shader provides together.
                    var unlit = new Material(Shader.Find("Standard"));
                    unlit.SetFloat("_Mode", 0f);
                    unlit.DisableKeyword("_ALPHATEST_ON");
                    unlit.DisableKeyword("_ALPHABLEND_ON");
                    unlit.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    return unlit;
                case MaterialFamily.Additive:
                    // Legacy Shaders/Particles/Additive honours _TintColor and blends additively.
                    return new Material(Shader.Find("Legacy Shaders/Particles/Additive"));
                case MaterialFamily.DepthMask:
                    // Plan 104: writes depth only, so the mask hides what is behind it without drawing itself.
                    return new Material(Shader.Find("Periapsis/DepthMask"));
                default:
                    return new Material(Shader.Find("Standard"));
            }
        }

        private static void BindTextures(
            Material mat, MaterialData data, Dictionary<int, Texture2D> textures, ref int fallbackUsed)
        {
            var hasMainTexSlot = false;
            var mainBound = false;

            foreach (var prop in data.Properties)
            {
                if (prop.Name != "_MainTex" || prop.Kind != MaterialPropertyKind.Texture)
                    continue;

                hasMainTexSlot = true;
                if (prop.TextureIndex == null)
                    continue;

                var texIndex = prop.TextureIndex.Value;
                if (texIndex < 0)
                    continue;

                if (textures.TryGetValue(texIndex, out var texture))
                {
                    mat.mainTexture = texture;
                    mainBound = true;
                }
                else
                {
                    Debug.LogWarning($"[Periapsis] Material {data.Name}: _MainTex index {texIndex} not found, using magenta");
                    mat.color = Color.magenta;
                }
            }

            if (!mainBound && !hasMainTexSlot && textures.Count > 0)
            {
                var firstTexture = textures.Values.First();
                mat.mainTexture = firstTexture;
                fallbackUsed++;
            }
        }

        private static void ApplyFamilyMode(Material mat, MaterialData data)
        {
            switch (data.Family)
            {
                case MaterialFamily.Cutout:
                    ApplyAlphaCutout(mat, data);
                    break;
                case MaterialFamily.Transparent:
                    ApplyTransparent(mat, data);
                    break;
                case MaterialFamily.Additive:
                    ApplyAdditive(mat, data);
                    break;
                case MaterialFamily.Unlit:
                    ApplyUnlit(mat, data);
                    break;
            }
        }

        /// <summary>
        /// Plan 054: alpha-tested materials render in Standard's cutout mode.
        /// </summary>
        private static void ApplyAlphaCutout(Material mat, MaterialData data)
        {
            var cutoff = 0.5f;
            foreach (var p in data.Properties)
                if (p.Name == "_Cutoff" && p.Floats != null && p.Floats.Length > 0)
                    cutoff = p.Floats[0];

            mat.SetFloat("_Mode", 1f);
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            mat.SetInt("_ZWrite", 1);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetFloat("_Cutoff", cutoff);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }

        /// <summary>
        /// Plan 055: transparent/fade materials (indices 10, 11 and named Transparent/Translucent shaders).
        /// </summary>
        private static void ApplyTransparent(Material mat, MaterialData data)
        {
            mat.SetFloat("_Mode", 2f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            foreach (var p in data.Properties)
            {
                if (p.Name == "_Color" && p.Floats != null && p.Floats.Length >= 4)
                    mat.color = new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]);
            }
        }

        /// <summary>
        /// Plan 055: additive materials (index 15, KSP/Particles/Additive).
        /// Uses Legacy Shaders/Particles/Additive which honours _TintColor and blends additively.
        /// </summary>
        private static void ApplyAdditive(Material mat, MaterialData data)
        {
            foreach (var p in data.Properties)
            {
                if (p.Name == "_TintColor" && p.Floats != null && p.Floats.Length >= 4)
                    mat.SetColor("_TintColor", new Color(
                        p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]));
            }
        }

        /// <summary>
        /// Plan 055: unlit tinted materials (indices 12, 13). Standard is lit, so the look is
        /// built from emission alone: black albedo, no specular/reflections, and the main
        /// texture times the tint as the emission. The texture is bound earlier by BindTextures.
        /// </summary>
        private static void ApplyUnlit(Material mat, MaterialData data)
        {
            var tint = Color.white;
            foreach (var p in data.Properties)
            {
                if ((p.Name == "_TintColor" || p.Name == "_EmissiveColor")
                    && p.Floats != null && p.Floats.Length >= 4)
                {
                    tint = new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]);
                }
            }

            if (mat.color == Color.magenta)
                return; // missing texture: keep the magenta marker visible

            mat.SetTexture("_EmissionMap", mat.mainTexture);
            mat.SetColor("_EmissionColor", tint);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            mat.color = Color.black;
            mat.SetFloat("_Glossiness", 0f);
            mat.SetFloat("_SpecularHighlights", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.SetFloat("_GlossyReflections", 0f);
            mat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
        }

        /// <summary>
        /// Plan 055: bind _BumpMap as a normal map when present.
        /// Convention, measured (OldFormatMaterialCorpusTests, docs/02 §7.2): all 65 distinct bump
        /// textures are alpha/green packed (X in A, Y in G). 62 of them carry R = 0.5, 3 carry
        /// R = 1. Unity's unpack computes x = R * A, which is only right when R = 1, so binding
        /// as-is would skew 62 of 65. Each bump texture is therefore repacked once to (A, G, B, 1),
        /// which Unity's unpack reads as x = A, y = G for every texture.
        /// </summary>
        private static void ApplyNormalMap(Material mat, MaterialData data, Dictionary<int, Texture2D> textures)
        {
            foreach (var prop in data.Properties)
            {
                if (prop.Name != "_BumpMap" || prop.Kind != MaterialPropertyKind.Texture || prop.TextureIndex == null)
                    continue;

                var texIndex = prop.TextureIndex.Value;
                if (texIndex < 0 || !textures.TryGetValue(texIndex, out var texture) || texture == null)
                    continue;

                mat.SetTexture("_BumpMap", RepackNormalMap(texture));
                mat.EnableKeyword("_NORMALMAP");
                break;
            }
        }

        private static readonly Dictionary<Texture2D, Texture2D> RepackedNormals =
            new Dictionary<Texture2D, Texture2D>();

        // Plan 216: the (1, G, B, A) layout used with the original shaders.
        private static readonly Dictionary<Texture2D, Texture2D> RepackedNormalsKeepAlpha =
            new Dictionary<Texture2D, Texture2D>();

        /// <summary>
        /// Copy an A/G-packed normal map into a linear RGBA32 texture laid out (A, G, B, 1), or with
        /// <paramref name="keepAlpha"/> (1, G, B, A).
        /// Source textures are uploaded non-readable, so the copy goes through a render target.
        /// </summary>
        private static Texture2D RepackNormalMap(Texture2D src, bool keepAlpha = false)
        {
            var cache = keepAlpha ? RepackedNormalsKeepAlpha : RepackedNormals;
            if (cache.TryGetValue(src, out var cached) && cached != null)
                return cached;

            var w = src.width;
            var h = src.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var dst = new Texture2D(w, h, TextureFormat.RGBA32, true, true);
            dst.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            var px = dst.GetPixels32();
            for (var i = 0; i < px.Length; i++)
                px[i] = keepAlpha
                    ? new Color32(255, px[i].g, px[i].b, px[i].a)
                    : new Color32(px[i].a, px[i].g, px[i].b, 255);
            dst.SetPixels32(px);
            dst.Apply(true, true);
            dst.name = src.name + "_normal";
            dst.wrapMode = src.wrapMode;
            dst.filterMode = src.filterMode;
            dst.anisoLevel = src.anisoLevel;

            cache[src] = dst;
            return dst;
        }

        /// <summary>
        /// Plan 055: bind emissive texture (_Emissive → _EmissionMap) and colour
        /// (_EmissiveColor → _EmissionColor) when present.
        /// </summary>
        private static void ApplyEmissive(Material mat, MaterialData data, Dictionary<int, Texture2D> textures)
        {
            Color emissiveColor = Color.black;
            var hasEmissiveColor = false;

            foreach (var p in data.Properties)
            {
                if (p.Name == "_EmissiveColor" && p.Floats != null && p.Floats.Length >= 4)
                {
                    emissiveColor = new Color(p.Floats[0], p.Floats[1], p.Floats[2], p.Floats[3]);
                    hasEmissiveColor = true;
                }
            }

            // Bind the emissive texture (_Emissive in .mu → _EmissionMap in Standard) when present.
            // Without the texture, only the colour would apply, making the whole mesh glow.
            var hasEmissiveTexture = false;
            foreach (var p in data.Properties)
            {
                if (p.Name != "_Emissive" || p.Kind != MaterialPropertyKind.Texture || p.TextureIndex == null)
                    continue;

                var texIndex = p.TextureIndex.Value;
                if (texIndex < 0 || !textures.TryGetValue(texIndex, out var texture))
                    continue;

                mat.SetTexture("_EmissionMap", texture);
                hasEmissiveTexture = true;
                break;
            }

            // Only enable emission when we have the masking texture. Without it, the colour
            // would make the entire mesh glow rather than just the masked areas.
            if (hasEmissiveTexture)
            {
                mat.EnableKeyword("_EMISSION");
                if (hasEmissiveColor)
                    mat.SetColor("_EmissionColor", emissiveColor);
            }
        }
    }
}
