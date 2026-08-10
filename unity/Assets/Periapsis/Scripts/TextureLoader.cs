using UnityEngine;
using System.IO;
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Data.Texture;
using Periapsis.Data.Cache;
using Periapsis.UnityIntegration.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads texture files (PNG/TGA) into Unity Texture2D objects.
    /// Integrates with CacheManager for derived-cache storage.
    /// </summary>
    public static class TextureLoader
    {
        /// <summary>
        /// Load a single texture from disk. Supports PNG and TGA via ImageConversion.
        /// </summary>
        /// <param name="path">Absolute path to a PNG or TGA file.</param>
        /// <returns>Loaded Texture2D, or null if the format is unsupported or the file is missing.</returns>
        public static Texture2D LoadTexture(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".dds")
            {
                Debug.LogWarning($"[Periapsis] DDS textures not supported: {path}");
                return null;
            }

            var bytes = File.ReadAllBytes(path);
            var texture = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(texture, bytes))
            {
                Debug.LogWarning($"[Periapsis] Failed to load texture: {path}");
                Object.Destroy(texture);
                return null;
            }

            texture.name = Path.GetFileNameWithoutExtension(path);
            return texture;
        }

        /// <summary>
        /// Resolve and load all textures for a model, using the cache when available.
        /// </summary>
        /// <param name="model">Extracted model with texture refs.</param>
        /// <param name="modelDirectory">Directory containing the model and sibling textures.</param>
        /// <param name="cacheManager">Cache manager for derived-cache lookups.</param>
        /// <returns>Index → Texture2D map for every successfully loaded texture.</returns>
        public static Dictionary<int, Texture2D> LoadTextures(ModelExtract model, string modelDirectory, CacheManager cacheManager)
        {
            if (model == null) throw new System.ArgumentNullException(nameof(model));
            if (cacheManager == null) throw new System.ArgumentNullException(nameof(cacheManager));

            var resolved = model.ResolveTextures(modelDirectory);
            var result = new Dictionary<int, Texture2D>(resolved.Count);

            for (var i = 0; i < resolved.Count; i++)
            {
                var entry = resolved[i];
                if (!entry.Success)
                    continue;

                var path = entry.ResolvedPath;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".dds")
                {
                    Debug.LogWarning($"[Periapsis] DDS textures not supported, skipping: {path}");
                    continue;
                }

                Texture2D texture;

                if (cacheManager.IsTextureCached(path, out var cachePath))
                {
                    texture = TextureCache.LoadTexture(cachePath);
                    if (texture != null)
                    {
                        Debug.Log($"[Periapsis] Texture cache hit: {entry.Reference}");
                        result[i] = texture;
                        continue;
                    }
                }

                // Cache miss — load from source
                texture = LoadTexture(path);
                if (texture == null)
                    continue;

                Debug.Log($"[Periapsis] Texture cache miss: {entry.Reference}");

                var newCachePath = cacheManager.GetTextureCachePath(cacheManager.GenerateCacheKey(path));
                if (TextureCache.SaveTexture(newCachePath, texture))
                    cacheManager.RegisterTexture(path, newCachePath);

                result[i] = texture;
            }

            return result;
        }
    }
}
