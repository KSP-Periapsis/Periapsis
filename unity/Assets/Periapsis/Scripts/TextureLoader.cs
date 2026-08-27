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
    /// Loads texture files (PNG/TGA/DDS) into Unity Texture2D objects.
    /// Integrates with CacheManager for derived-cache storage.
    /// </summary>
    public static class TextureLoader
    {
        /// <summary>
        /// Shared pool of loaded texture files keyed by absolute file path. Prevents the same
        /// physical texture (e.g. model.dds used across dozens of part models) from being decoded
        /// into separate Texture2D instances — saving massive amounts of GPU/system RAM.
        /// Key = fully-resolved absolute path; value = the single Texture2D instance.
        /// Static so it survives across all template loads within a session.
        /// </summary>
        private static readonly Dictionary<string, Texture2D> _pool = new Dictionary<string, Texture2D>();

        /// <summary>
        /// Release every pooled texture. Call on scene teardown / PartPreviewRenderer.ClearCache()
        /// so GPU memory is returned promptly rather than lingering until Unity restarts.
        /// </summary>
        public static void ClearPool()
        {
            foreach (var kv in _pool)
            {
                Object.DestroyImmediate(kv.Value);
            }
            _pool.Clear();
        }
        /// <summary>
        /// Load a single texture from disk. Supports PNG, TGA, DDS, and MBM.
        /// </summary>
        /// <param name="path">Absolute path to a texture file.</param>
        /// <returns>Loaded Texture2D, or null if the format is unsupported or the file is missing.</returns>
        public static Texture2D LoadTexture(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                Debug.LogWarning($"[Periapsis] Texture file not found: {path}");
                return null;
            }

            var ext = Path.GetExtension(path).ToLowerInvariant();

            Texture2D texture;
            if (ext == ".dds")
            {
                Debug.Log($"[Periapsis] Loading DDS: {path}");
                texture = LoadDDS(path);
            }
            else if (ext == ".mbm")
            {
                Debug.Log($"[Periapsis] Loading MBM: {path}");
                texture = LoadMBM(path);
            }
            else
            {
                Debug.Log($"[Periapsis] Loading image (PNG/TGA): {path}");
                // PNG, TGA, and other formats supported by ImageConversion
                var bytes = File.ReadAllBytes(path);
                texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes))
                {
                    Debug.LogWarning($"[Periapsis] Failed to load texture: {path}");
                    Object.Destroy(texture);
                    return null;
                }
            }

            if (texture != null)
                texture.name = Path.GetFileNameWithoutExtension(path);
            return texture;
        }

        /// <summary>
        /// Load a DDS texture file. Supports DXT1 (BC1) and DXT5 (BC3) formats.
        /// </summary>
        private static Texture2D LoadDDS(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length < 128)
                {
                    Debug.LogWarning($"[Periapsis] DDS file too small: {path}");
                    return null;
                }

                // Check magic number "DDS " (0x20534444)
                var magic = System.BitConverter.ToUInt32(bytes, 0);
                if (magic != 0x20534444)
                {
                    Debug.LogWarning($"[Periapsis] Invalid DDS magic: {path}");
                    return null;
                }

                // Parse header
                var height = System.BitConverter.ToInt32(bytes, 12);
                var width = System.BitConverter.ToInt32(bytes, 16);
                var mipmapCount = System.BitConverter.ToInt32(bytes, 28);
                var pfFlags = System.BitConverter.ToInt32(bytes, 80);
                var fourCC = System.Text.Encoding.ASCII.GetString(bytes, 84, 4);

                // Determine format
                TextureFormat format;
                if (fourCC == "DXT5")
                {
                    format = TextureFormat.DXT5;
                }
                else if (fourCC == "DXT1")
                {
                    format = TextureFormat.DXT1;
                }
                else
                {
                    Debug.LogWarning($"[Periapsis] Unsupported DDS format {fourCC}: {path}");
                    return null;
                }

                // Create texture
                var texture = new Texture2D(width, height, format, mipmapCount > 1);
                
                // Extract texture data (starts at offset 128)
                var dataOffset = 128;
                var dataSize = bytes.Length - dataOffset;
                var textureData = new byte[dataSize];
                System.Array.Copy(bytes, dataOffset, textureData, 0, dataSize);

                texture.LoadRawTextureData(textureData);
                texture.Apply(false, true);

                Debug.Log($"[Periapsis] DDS loaded: {width}x{height}, {fourCC}");
                return texture;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to load DDS {path}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Load an MBM texture file (KSP's simple uncompressed format).
        /// Format: 20-byte header (magic + width + height + format + bpp) followed by raw RGBA pixels.
        /// </summary>
        private static Texture2D LoadMBM(string path)
        {
            Debug.Log($"[Periapsis] LoadMBM called for: {path}");
            try
            {
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length < 20)
                {
                    Debug.LogWarning($"[Periapsis] MBM file too small: {path} ({bytes.Length} bytes)");
                    return null;
                }

                // Check magic: length-prefixed "KSP" (0x03, 'K', 'S', 'P')
                if (bytes[0] != 0x03 || bytes[1] != (byte)'K' || bytes[2] != (byte)'S' || bytes[3] != (byte)'P')
                {
                    Debug.LogWarning($"[Periapsis] Invalid MBM magic: {path} (got {bytes[0]:X2} {bytes[1]:X2} {bytes[2]:X2} {bytes[3]:X2})");
                    return null;
                }

                // Parse header
                var width = System.BitConverter.ToInt32(bytes, 4);
                var height = System.BitConverter.ToInt32(bytes, 8);
                var format = System.BitConverter.ToInt32(bytes, 12);
                var bpp = System.BitConverter.ToInt32(bytes, 16);

                if (width <= 0 || height <= 0 || bpp != 32)
                {
                    Debug.LogWarning($"[Periapsis] Unsupported MBM format: {width}x{height}, {bpp}bpp, format={format} in {path}");
                    return null;
                }

                // Pixel data starts at offset 20
                var dataOffset = 20;
                var expectedSize = width * height * 4; // 32 bpp = 4 bytes per pixel
                if (bytes.Length < dataOffset + expectedSize)
                {
                    Debug.LogWarning($"[Periapsis] MBM file truncated: expected {expectedSize} bytes, got {bytes.Length - dataOffset}");
                    return null;
                }

                // Create texture and load pixel data
                // MBM is RGBA with alpha last, top-to-bottom rows — matches Unity's RGBA32
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                var pixelData = new byte[expectedSize];
                System.Array.Copy(bytes, dataOffset, pixelData, 0, expectedSize);
                texture.LoadRawTextureData(pixelData);
                texture.Apply(false, true);

                Debug.Log($"[Periapsis] MBM loaded: {width}x{height}, {bpp}bpp");
                return texture;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to load MBM {path}: {ex.Message}");
                return null;
            }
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

            var resolved = model.ResolveTextures(modelDirectory);
            var result = new Dictionary<int, Texture2D>(resolved.Count);

            for (var i = 0; i < resolved.Count; i++)
            {
                var entry = resolved[i];
                if (!entry.Success)
                    continue;

                var path = entry.ResolvedPath;

                Texture2D texture;

                // Try cache lookup only when a cache manager is available
                if (cacheManager != null && cacheManager.IsTextureCached(path, out var cachePath))
                {
                    texture = TextureCache.LoadTexture(cachePath);
                    if (texture != null)
                    {
                        Debug.Log($"[Periapsis] Texture cache hit: {entry.Reference}");
                        result[i] = texture;
                        continue;
                    }
                }

                // Cache miss (or no cache) — check shared pool first, then load from disk.
                // Many parts share identical texture files (e.g. model.dds used across 50+ part models).
                // The pool ensures each unique file path decodes into exactly ONE Texture2D instance.
                if (_pool.TryGetValue(path, out texture))
                {
                    Debug.Log($"[Periapsis] Texture pool hit: {entry.Reference} ({texture.width}x{texture.height})");
                }
                else
                {
                    texture = LoadTexture(path);
                    if (texture == null)
                    {
                        Debug.LogWarning($"[Periapsis] Failed to load texture at index {i}: {path}");
                        continue;
                    }

                    // Store in shared pool so subsequent templates referencing the same file
                    // get a reference to the SAME Texture2D instead of a duplicate copy.
                    _pool[path] = texture;
                    Debug.Log($"[Periapsis] Loaded & pooled texture at index {i}: {entry.Reference} ({texture.width}x{texture.height})");

                    // Save to cache when a cache manager is available.
                    // Skip caching for DDS and MBM files — they're already compressed/uncompressed
                    // and not readable for PNG conversion.
                    if (cacheManager != null)
                    {
                        var ext = Path.GetExtension(path).ToLowerInvariant();
                        if (ext != ".dds" && ext != ".mbm")
                        {
                            var newCachePath = cacheManager.GetTextureCachePath(cacheManager.GenerateCacheKey(path));
                            if (TextureCache.SaveTexture(newCachePath, texture))
                                cacheManager.RegisterTexture(path, newCachePath);
                        }
                    }
                }

                result[i] = texture;
                Debug.Log($"[Periapsis] Pooled texture at index {i}: {texture.name} ({texture.width}x{texture.height})");
            }

            return result;
        }
    }
}
