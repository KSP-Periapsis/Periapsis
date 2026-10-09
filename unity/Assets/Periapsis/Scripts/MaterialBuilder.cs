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
        /// Create one Unity Material per model material, binding textures where available.
        /// Missing textures fall back to magenta so they are obvious in the scene.
        /// </summary>
        public static Material[] BuildMaterials(ModelExtract model, Dictionary<int, Texture2D> textures)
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

        /// <summary>
        /// Copy an A/G-packed normal map into a linear RGBA32 texture laid out (A, G, B, 1).
        /// Source textures are uploaded non-readable, so the copy goes through a render target.
        /// </summary>
        private static Texture2D RepackNormalMap(Texture2D src)
        {
            if (RepackedNormals.TryGetValue(src, out var cached) && cached != null)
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
                px[i] = new Color32(px[i].a, px[i].g, px[i].b, 255);
            dst.SetPixels32(px);
            dst.Apply(true, true);
            dst.name = src.name + "_normal";
            dst.wrapMode = src.wrapMode;
            dst.filterMode = src.filterMode;
            dst.anisoLevel = src.anisoLevel;

            RepackedNormals[src] = dst;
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
