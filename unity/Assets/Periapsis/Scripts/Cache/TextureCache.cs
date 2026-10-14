// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System.IO;

namespace Periapsis.UnityIntegration.Cache
{
    /// <summary>
    /// DEPRECATED: Texture PNG cache. Retired in favor of DecodedTextureCache (Block 7).
    ///
    /// The PNG round-trip cache (EncodeToPNG + LoadImage) has been replaced with a raw-blob
    /// cache that stores decoded RGBA32 data. This eliminates the decode cost on cache hits
    /// and enables worker-thread reading of cached texture data.
    ///
    /// This class is kept for backward compatibility but should not be used for new code.
    /// All part texture caching now goes through DecodedTextureCache.SaveTexture() and
    /// DecodedTextureCache.LoadTexture() via TextureLoader.
    /// </summary>
    public static class TextureCache
    {
        /// <summary>
        /// DEPRECATED: Use DecodedTextureCache instead.
        /// Saves a Texture2D to a PNG cache file (no longer used).
        /// </summary>
        [System.Obsolete("Use DecodedTextureCache.SaveTexture instead")]
        public static bool SaveTexture(string cachePath, Texture2D texture)
        {
            if (texture == null || string.IsNullOrEmpty(cachePath))
                return false;

            try
            {
                var dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                // Encode to PNG
                var pngData = texture.EncodeToPNG();
                if (pngData == null || pngData.Length == 0)
                {
                    Debug.LogError("[TextureCache] Failed to encode texture to PNG");
                    return false;
                }

                File.WriteAllBytes(cachePath, pngData);
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[TextureCache] Failed to save texture: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// DEPRECATED: Use DecodedTextureCache instead.
        /// Loads a Texture2D from a PNG cache file (no longer used).
        /// </summary>
        [System.Obsolete("Use DecodedTextureCache.LoadTexture instead")]
        public static Texture2D LoadTexture(string cachePath)
        {
            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return null;

            try
            {
                var pngData = File.ReadAllBytes(cachePath);
                if (pngData == null || pngData.Length == 0)
                {
                    Debug.LogError("[TextureCache] Cache file is empty or unreadable");
                    return null;
                }

                var texture = new Texture2D(2, 2);
                if (!texture.LoadImage(pngData))
                {
                    Debug.LogError("[TextureCache] Failed to load PNG data");
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                return texture;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[TextureCache] Failed to load texture: {ex.Message}");
                return null;
            }
        }
    }
}
