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

                mat.name = data.Name ?? $"Material_{i}";
                result[i] = mat;
            }

            return result;
        }
    }
}
