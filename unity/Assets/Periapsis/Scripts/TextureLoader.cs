// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System.IO;
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Data.Texture;
using Periapsis.Data.Cache;
using Periapsis.Data.Scene;
using Periapsis.UnityIntegration.Cache;
using Debug = UnityEngine.Debug;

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
        /// Resolve and load all textures for a model, using the blob cache when available.
        /// For PNG files, the first conversion uses main-thread ImageConversion.LoadImage
        /// and is cached to a raw blob; subsequent conversions read the blob on worker threads.
        /// DDS and MBM files are not cached (already block-compressed or moot).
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

                // Check shared pool first (fastest path).
                // Many parts share identical texture files (e.g. model.dds used across 50+ part models).
                // The pool ensures each unique file path decodes into exactly ONE Texture2D instance.
                if (_pool.TryGetValue(path, out texture))
                {
                    Debug.Log($"[Periapsis] Texture pool hit: {entry.Reference} ({texture.width}x{texture.height})");
                    result[i] = texture;
                    continue;
                }

                // Check blob cache for part textures (PNG only, not DDS/MBM).
                // Blob cache stores raw RGBA32 or block-compressed data, readable on worker threads
                // if the blob read happens off-main-thread. Texture2D construction is main-thread.
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (cacheManager != null && ext != ".dds" && ext != ".mbm" &&
                    cacheManager.IsPartTextureBlobCached(path, out var blobCachePath))
                {
                    var decodedTexture = DecodedTextureCache.LoadTexture(blobCachePath);
                    if (decodedTexture != null)
                    {
                        texture = CreateTextureFromDecodedTexture(decodedTexture);
                        if (texture != null)
                        {
                            _pool[path] = texture;
                            Debug.Log($"[Periapsis] Blob cache hit: {entry.Reference} ({texture.width}x{texture.height})");
                            result[i] = texture;
                            continue;
                        }
                    }
                }

                // Cache miss (or no cache) — load from disk.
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

                // Save to blob cache when a cache manager is available.
                // Skip caching for DDS (already block-compressed) and MBM (moot: 2 files in install).
                // PNG is cached as raw RGBA32 after the main-thread ImageConversion.LoadImage call.
                if (cacheManager != null && ext != ".dds" && ext != ".mbm")
                {
                    var decodedTexture = ExtractDecodedTextureFromUnityTexture(texture);
                    if (decodedTexture != null)
                    {
                        var savePath = cacheManager.GetPartTextureBlobCachePath(cacheManager.GenerateCacheKey(path));
                        if (DecodedTextureCache.SaveTexture(savePath, decodedTexture))
                            cacheManager.RegisterPartTextureBlob(path, savePath);
                    }
                }

                result[i] = texture;
                Debug.Log($"[Periapsis] Pooled texture at index {i}: {texture.name} ({texture.width}x{texture.height})");
            }

            return result;
        }

        /// <summary>
        /// Calculate the exact payload size for RGBA32 texture data with given dimensions and mip count.
        /// Each mip level is 1/4 the area of the previous (halved in each dimension).
        /// </summary>
        private static int CalculateRGBA32PayloadSize(int width, int height, int mipCount)
        {
            int totalBytes = 0;
            int currentWidth = width;
            int currentHeight = height;

            for (int i = 0; i < mipCount; i++)
            {
                if (currentWidth <= 0 || currentHeight <= 0)
                    return -1; // Invalid mip configuration
                totalBytes += currentWidth * currentHeight * 4; // RGBA32 = 4 bytes per pixel
                currentWidth = System.Math.Max(1, currentWidth / 2);
                currentHeight = System.Math.Max(1, currentHeight / 2);
            }

            return totalBytes;
        }

        /// <summary>
        /// Infer mip count from payload size for RGBA32 texture with given dimensions.
        /// Returns 0 on mismatch (no valid mip chain), or the calculated mip count (>= 1).
        /// </summary>
        private static int CalculateMipCountFromPayload(int width, int height, int payloadBytes)
        {
            int baseBytes = width * height * 4;
            if (payloadBytes < baseBytes)
                return 0; // Payload too small

            if (payloadBytes == baseBytes)
                return 1; // No mipmaps

            // Try each possible mip count
            for (int mipCount = 2; mipCount <= 32; mipCount++)
            {
                int expected = CalculateRGBA32PayloadSize(width, height, mipCount);
                if (expected == payloadBytes)
                    return mipCount;
                if (expected > payloadBytes)
                    break; // Payload smaller than what full mip chain needs
            }

            return 0; // No valid mip configuration matches the payload size
        }

        /// <summary>
        /// Creates a Texture2D from a DecodedTexture, loading raw data and applying it.
        /// This constructs a new Texture2D instance (main thread only) from cached decoded bytes.
        /// Validates payload size for RGBA32 to detect corruption or mismatched mip counts.
        /// </summary>
        private static Texture2D CreateTextureFromDecodedTexture(DecodedTexture decodedTexture)
        {
            try
            {
                if (decodedTexture == null || decodedTexture.PixelData == null || decodedTexture.PixelData.Length == 0)
                    return null;

                // Only RGBA32 is supported for PNG cache blobs (other formats are block-compressed and not cached).
                if (decodedTexture.Format != DecodedFormat.RGBA32)
                    return null;

                // Validate payload size for RGBA32 with the stored mip count
                int expectedSize = CalculateRGBA32PayloadSize(decodedTexture.Width, decodedTexture.Height, decodedTexture.MipCount);
                if (expectedSize != decodedTexture.PixelData.Length)
                {
                    Debug.LogWarning($"[Periapsis] Payload size mismatch for {decodedTexture.Width}x{decodedTexture.Height} RGBA32 " +
                                     $"with {decodedTexture.MipCount} mips: expected {expectedSize} bytes, got {decodedTexture.PixelData.Length}. " +
                                     $"Treating as cache miss.");
                    return null;
                }

                // Create with exact mip count to match the cold-path behavior
                // 5-arg overload: (width, height, format, mipCount, linear). The 4-arg form with an
                // int binds to Texture2D(int, int, DefaultFormat, TextureCreationFlags) instead, which
                // is a silent wrong-overload trap. linear:false matches the cold path, since
                // ImageConversion.LoadImage produces an sRGB texture.
                var texture = new Texture2D(decodedTexture.Width, decodedTexture.Height,
                    TextureFormat.RGBA32, decodedTexture.MipCount, false);
                texture.LoadRawTextureData(decodedTexture.PixelData);
                texture.Apply(false, true);

                return texture;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to create texture from decoded data: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Extracts a DecodedTexture from a Texture2D after it has been loaded with LoadImage.
        /// Returns a DecodedTexture with RGBA32 format containing the raw pixel data.
        /// This is called only for PNG files after main-thread ImageConversion.LoadImage,
        /// so the Texture2D is guaranteed to contain valid RGBA32 data with full mip chain.
        /// Calculates mip count from the payload size to preserve mip state for warm-path reconstruction.
        /// </summary>
        private static DecodedTexture ExtractDecodedTextureFromUnityTexture(Texture2D texture)
        {
            try
            {
                if (texture == null)
                    return null;

                // Only RGBA32 textures (from PNG via LoadImage) are cached as blobs.
                // DDS/MBM are excluded at the call site.
                // A PNG with no alpha channel loads as RGB24, not RGBA32, so it lands here and is
                // skipped. That is accepted rather than handled: the runtime mix in the reference
                // install is ~82 DDS to 2 PNG, so widening the blob format (and invalidating every
                // existing blob via a revision bump) buys almost nothing. It is logged rather than
                // skipped silently, because a cache that quietly never stores anything is
                // indistinguishable from one that is merely slow.
                if (texture.format != TextureFormat.RGBA32)
                {
                    Debug.Log($"[Periapsis] Not blob-caching texture '{texture.name}': format is " +
                              $"{texture.format}, only RGBA32 is cached.");
                    return null;
                }

                var rawData = texture.GetRawTextureData();
                if (rawData == null || rawData.Length == 0)
                    return null;

                // Calculate mip count from payload size
                // GetRawTextureData() returns all mip levels concatenated if mipmaps exist
                int mipCount = CalculateMipCountFromPayload(texture.width, texture.height, rawData.Length);
                if (mipCount <= 0)
                {
                    Debug.LogWarning($"[Periapsis] Failed to calculate mip count for {texture.width}x{texture.height} RGBA32 " +
                                     $"with payload {rawData.Length} bytes");
                    return null;
                }

                return new DecodedTexture(rawData, texture.width, texture.height, DecodedFormat.RGBA32, 0, mipCount);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to extract decoded texture data: {ex.Message}");
                return null;
            }
        }
    }
}
