using UnityEngine;
using System.Collections.Generic;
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

            var materials = model.Materials;
            var result = new Material[materials.Count];

            for (var i = 0; i < materials.Count; i++)
            {
                var data = materials[i];
                var mat = new Material(Shader.Find("Standard"));

                if (data.MainTexIndex is int texIndex && textures.TryGetValue(texIndex, out var texture))
                {
                    mat.mainTexture = texture;
                }
                else
                {
                    mat.color = Color.magenta;
                }

                mat.name = data.Name ?? $"Material_{i}";
                result[i] = mat;
            }

            return result;
        }
    }
}
