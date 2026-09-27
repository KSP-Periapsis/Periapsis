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
        /// <param name="model">Extracted model with material definitions.</param>
        /// <param name="textures">Index → Texture2D map from TextureLoader.</param>
        /// <returns>Array of Materials, one per model material.</returns>
        public static Material[] BuildMaterials(ModelExtract model, Dictionary<int, Texture2D> textures)
        {
            if (model == null) throw new System.ArgumentNullException(nameof(model));
            if (textures == null) throw new System.ArgumentNullException(nameof(textures));

            Debug.Log($"[Periapsis] Building materials: {model.Materials.Count} materials, {textures.Count} textures available");
            foreach (var kvp in textures)
            {
                Debug.Log($"[Periapsis]   Texture index {kvp.Key}: {kvp.Value?.name ?? "null"}");
            }

            var materials = model.Materials;
            var result = new Material[materials.Count];

            for (var i = 0; i < materials.Count; i++)
            {
                var data = materials[i];
                var mat = new Material(Shader.Find("Standard"));

                if (data.MainTexIndex is int texIndex && texIndex >= 0)
                {
                    Debug.Log($"[Periapsis] Material {i} ({data.Name}): MainTexIndex={texIndex}");
                    if (textures.TryGetValue(texIndex, out var texture))
                    {
                        mat.mainTexture = texture;
                        Debug.Log($"[Periapsis]   Assigned texture: {texture.name}");
                    }
                    else
                    {
                        Debug.LogWarning($"[Periapsis]   Texture index {texIndex} not found, using magenta");
                        mat.color = Color.magenta;
                    }
                }
                else if (data.MainTexIndex == null && textures.Count > 0)
                {
                    // No MainTexIndex specified (null), use first available texture
                    Debug.Log($"[Periapsis] Material {i} ({data.Name}): No MainTexIndex, using first texture");
                    var firstTexture = textures.Values.First();
                    mat.mainTexture = firstTexture;
                    Debug.Log($"[Periapsis]   Assigned first texture: {firstTexture.name}");
                }
                else
                {
                    // MainTexIndex is negative or no textures available - use transparent
                    Debug.Log($"[Periapsis] Material {i} ({data.Name}): Invalid MainTexIndex ({data.MainTexIndex}), using transparent");
                    mat.color = new Color(1, 1, 1, 0); // Transparent white
                }

                ApplyAlphaCutout(mat, data);

                mat.name = data.Name ?? $"Material_{i}";
                result[i] = mat;
            }

            return result;
        }

        /// <summary>
        /// Plan 054: alpha-tested materials (named <c>KSP/Alpha/Cutoff*</c> shaders, and old-format
        /// shader index 9, docs/02 §7.2) render in Standard's cutout mode at the file's own
        /// <c>_Cutoff</c> (0.5 when absent). Everything else stays opaque, as before.
        /// </summary>
        private static void ApplyAlphaCutout(Material mat, MaterialData data)
        {
            var named = data.ShaderName != null
                && data.ShaderName.StartsWith("KSP/Alpha/Cutoff", System.StringComparison.Ordinal);
            if (!named && data.ShaderIndex != 9)
                return;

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
    }
}
