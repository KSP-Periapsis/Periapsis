using UnityEngine;
using UnityEngine.ImageConversion;
using System.IO;

namespace Periapsis.UnityIntegration.Cache
{
    /// <summary>
    /// Handles serialization and deserialization of Texture2D objects to PNG cache files.
    /// </summary>
    public static class TextureCache
    {
        /// <summary>
        /// Saves a Texture2D to a PNG cache file.
        /// </summary>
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
        /// Loads a Texture2D from a PNG cache file.
        /// </summary>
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
                    Object.Destroy(texture);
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
