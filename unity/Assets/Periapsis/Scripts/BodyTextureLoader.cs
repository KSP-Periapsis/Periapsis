// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads celestial body textures from the reference install's KSP_x64_Data/ scene assets
    /// (docs/14 §7). Builds a <see cref="BodyTextureCatalog"/> from the SerializedFile .assets
    /// files and converts decoded texture data into Unity Texture2D objects for BodyRenderer.
    /// Integrates with blob cache for worker-thread-safe preheating.
    /// </summary>
    public static class BodyTextureLoader
    {
        private static BodyTextureCatalog _catalog;
        private static readonly Dictionary<string, Texture2D> _cache = new();
        private static readonly Dictionary<string, Texture2D> _fileCache = new();

        /// <summary>Parallel dictionary: decoded byte[] stored during background loading.</summary>
        private static readonly ConcurrentDictionary<string, DecodedTexture> _preheatCache = new();

        /// <summary>Tracks cache hits during preheat phase. Access is thread-safe.</summary>
        private static int _cacheHits = 0;

        /// <summary>Tracks total textures processed during preheat phase. Access is thread-safe.</summary>
        private static int _cacheTotal = 0;

        /// <summary>
        /// Initialise the catalogue from a KSP_x64_Data directory. Safe to call multiple times;
        /// subsequent calls are no-ops if the catalogue is already loaded.
        /// </summary>
        public static void EnsureCatalog(string installRoot)
        {
            if (_catalog != null) return;
            if (string.IsNullOrEmpty(installRoot)) return;

            var kspDataDir = Path.Combine(installRoot, "KSP_x64_Data");
            if (!Directory.Exists(kspDataDir))
            {
                Debug.LogWarning($"[Periapsis] KSP_x64_Data not found at: {kspDataDir}");
                return;
            }

            try
            {
                _catalog = BodyTextureCatalog.Build(kspDataDir);
                Debug.Log($"[Periapsis] Body texture catalog: {_catalog.Count} textures indexed " +
                          $"from KSP_x64_Data");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to build body texture catalog: {ex.Message}");
            }
        }

        /// <summary>
        /// Try to load a body texture by name. Returns a cached Unity Texture2D if available.
        /// </summary>
        public static Texture2D TryLoad(string textureName)
        {
            if (_catalog == null || string.IsNullOrEmpty(textureName))
                return null;

            if (_cache.TryGetValue(textureName, out var cached))
                return cached;

            var entry = _catalog.FindFirst(textureName);
            if (entry == null)
                return null;

            var decoded = _catalog.ReadDecoded(entry);
            if (decoded == null)
                return null;

            var tex = CreateUnityTexture(decoded);
            if (tex != null)
            {
                tex.name = textureName;
                _cache[textureName] = tex;
                Debug.Log($"[Periapsis] Loaded body texture: \"{textureName}\" " +
                          $"{tex.width}×{tex.height} fmt={entry.TextureFormat}");
            }
            return tex;
        }

        /// <summary>
        /// Try to load a body texture by trying multiple name candidates in order.
        /// Returns the first successful match.
        /// </summary>
        public static Texture2D? TryLoadFirst(IEnumerable<string> candidateNames)
        {
            foreach (var name in candidateNames)
            {
                var tex = TryLoad(name);
                if (tex != null) return tex;
            }
            return null;
        }

        /// <summary>
        /// Preheat a single texture by name. Returns a Task that completes when the texture
        /// is decoded and cached (or determined to be missing). Thread-safe worker entry point
        /// for the rolling scheduler. No UnityEngine calls on the worker thread.
        /// Populates _preheatCache on hit or miss; caller must await completion before calling
        /// ApplyPreheatedTextures() on the main thread.
        /// </summary>
        /// <param name="textureName">Name of the body texture to preheat.</param>
        /// <param name="cacheManager">Cache manager (from ContentRootService) for blob cache access.</param>
        /// <returns>Task that completes after preheat (success or miss).</returns>
        public static Task PreheatTextureAsync(string textureName, CacheManager cacheManager)
        {
            return Task.Run(() => PreheatTextureWorker(textureName, cacheManager));
        }

        /// <summary>
        /// Worker-thread entry point for PreheatTextureAsync. Consults blob cache,
        /// reads from cache on hit, or decodes and writes blob on miss.
        /// No UnityEngine calls; all logging uses System.Diagnostics.Debug.
        /// </summary>
        private static void PreheatTextureWorker(string textureName, CacheManager cacheManager)
        {
            if (_catalog == null || string.IsNullOrEmpty(textureName))
            {
                System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat: catalog or name missing for '{textureName}'");
                return;
            }

            try
            {
                var entry = _catalog.FindFirst(textureName);
                if (entry == null)
                {
                    System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat: texture not found '{textureName}'");
                    return;
                }

                // Build full container path from entry's source directory and file name
                var containerPath = Path.Combine(entry.SourceDirectory, entry.SourceFile);

                // Check blob cache first
                DecodedTexture decoded = null;
                bool fromCache = false;

                if (cacheManager != null && cacheManager.IsBodyTextureBlobCached(containerPath, textureName, out var cachePath))
                {
                    // Cache hit: load blob from disk
                    decoded = DecodedTextureCache.LoadTexture(cachePath);
                    if (decoded != null)
                    {
                        fromCache = true;
                        System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat: cache hit for '{textureName}'");
                    }
                }

                // Cache miss: decode and write blob
                if (decoded == null)
                {
                    decoded = _catalog.ReadDecoded(entry);
                    if (decoded == null)
                    {
                        System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat: decode failed for '{textureName}'");
                        return;
                    }

                    // Write blob to cache
                    if (cacheManager != null)
                    {
                        var blobCachePath = cacheManager.GetBodyTextureBlobCachePath(
                            cacheManager.GenerateCacheKeyForNamedEntry(containerPath, textureName));
                        if (DecodedTextureCache.SaveTexture(blobCachePath, decoded))
                        {
                            cacheManager.RegisterBodyTextureBlob(containerPath, textureName, blobCachePath);
                        }
                    }

                    System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat: decoded and cached '{textureName}'");
                }

                // Store in preheat cache for main thread to apply
                _preheatCache[textureName] = decoded;

                // Track hit/miss (thread-safe increment)
                if (fromCache)
                    System.Threading.Interlocked.Increment(ref _cacheHits);
                System.Threading.Interlocked.Increment(ref _cacheTotal);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BodyTextureLoader] Preheat exception for '{textureName}': {ex.Message}");
            }
        }

        /// <summary>
        /// Preheat textures for background loading. Reads .assets files, decodes block data,
        /// and stores raw pixel byte arrays in _preheatCache — no Texture2D creation.
        /// Safe to call on background threads; each texture name is processed independently.
        /// Wrapper over PreheatTextureAsync for collection-based loading. Block 5's scheduler
        /// uses PreheatTextureAsync directly for per-name granularity.
        /// Must be followed by ApplyPreheatedTextures() on the main thread after all tasks complete.
        /// </summary>
        public static IEnumerable<Task> PreheatTextures(IEnumerable<string> textureNames)
        {
            if (_catalog == null) return System.Array.Empty<Task>();

            // Get CacheManager from ContentRootService if available
            var cacheManager = ContentRootService.Instance?.CacheManager;

            var tasks = new List<Task>();
            foreach (var name in textureNames)
            {
                // Capture the name in the closure
                var texName = name;
                tasks.Add(PreheatTextureAsync(texName, cacheManager));
            }
            return tasks;
        }

        /// <summary>
        /// Get the number of cache hits during the current preheat session.
        /// Must be called after all preheat tasks complete.
        /// </summary>
        public static int GetCacheHits() => _cacheHits;

        /// <summary>
        /// Get the total number of textures processed in the current preheat session.
        /// Must be called after all preheat tasks complete.
        /// </summary>
        public static int GetCacheTotal() => _cacheTotal;

        /// <summary>
        /// Reset cache hit/miss counters. Called at the start of a new preheat session.
        /// </summary>
        public static void ResetCacheStats()
        {
            _cacheHits = 0;
            _cacheTotal = 0;
        }

        /// <summary>
        /// Apply preheated textures on the main thread. Creates Unity Texture2D objects
        /// from the decoded byte arrays stored during PreheatTextures, populates _cache,
        /// and clears _preheatCache. Must be called AFTER all PreheatTextures tasks complete.
        /// </summary>
        public static void ApplyPreheatedTextures()
        {
            foreach (var kvp in _preheatCache)
            {
                // Skip if already cached (e.g. TryLoad ran in the meantime).
                if (_cache.ContainsKey(kvp.Key)) continue;

                var tex = CreateUnityTexture(kvp.Value);
                if (tex != null)
                {
                    tex.name = kvp.Key;
                    _cache[kvp.Key] = tex;
                    Debug.Log($"[Periapsis] Applied preheat texture: \"{kvp.Key}\" " +
                              $"{tex.width}×{tex.height} fmt={kvp.Value.SourceFormat}");
                }
            }
            _preheatCache.Clear();
        }

        /// <summary>Clear the catalogue and texture cache (e.g. when install path changes).</summary>
        public static void Reset()
        {
            foreach (var tex in _cache.Values)
            {
                if (tex != null)
                    UnityEngine.Object.Destroy(tex);
            }
            _cache.Clear();
            foreach (var tex in _fileCache.Values)
            {
                if (tex != null)
                    UnityEngine.Object.Destroy(tex);
            }
            _fileCache.Clear();
            _preheatCache.Clear();
            _catalog = null;
            StageIconAtlas.Reset();
        }

        /// <summary>
        /// Get the underlying texture catalogue, or null if not yet initialised.
        /// Used by <see cref="StageIconAtlas"/> to look up textures by file.
        /// </summary>
        public static BodyTextureCatalog GetCatalog() => _catalog;

        /// <summary>
        /// Create a Unity Texture2D from a specific catalogue entry (not cached by name).
        /// Used by <see cref="StageIconAtlas"/> for atlas/glyph textures that need file-restricted lookup.
        /// </summary>
        public static Texture2D TryLoadFromCatalog(TextureEntry entry)
        {
            if (entry == null || _catalog == null)
                return null;

            // Keyed by file + name, not the shared name cache: a same-named texture from another
            // .assets file must not satisfy a file-restricted lookup.
            var key = entry.SourceFile + "/" + entry.Name;
            if (_fileCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var decoded = _catalog.ReadDecoded(entry);
            if (decoded == null)
                return null;

            var tex = CreateUnityTexture(decoded);
            if (tex != null)
            {
                tex.name = entry.Name;
                _fileCache[key] = tex;
            }
            return tex;
        }

        /// <summary>List all texture names containing a substring (for discovery/debugging).</summary>
        public static IReadOnlyList<string> FindNamesContaining(string substring)
        {
            if (_catalog == null) return System.Array.Empty<string>();
            var names = new HashSet<string>();
            foreach (var entry in _catalog.FindContaining(substring))
                names.Add(entry.Name);
            var result = new List<string>(names);
            result.Sort();
            return result;
        }

        private static Texture2D CreateUnityTexture(DecodedTexture decoded)
        {
            try
            {
                TextureFormat unityFormat;
                int blockSize;

                switch (decoded.SourceFormat)
                {
                    case UnityTextureFormat.DXT1:
                        unityFormat = TextureFormat.DXT1;
                        blockSize = 8;
                        break;
                    case UnityTextureFormat.DXT5:
                        unityFormat = TextureFormat.DXT5;
                        blockSize = 16;
                        break;
                    case UnityTextureFormat.DXT1Crunched:
                        unityFormat = TextureFormat.DXT1Crunched;
                        blockSize = 8;
                        break;
                    case UnityTextureFormat.DXT5Crunched:
                        unityFormat = TextureFormat.DXT5Crunched;
                        blockSize = 16;
                        break;
                    case UnityTextureFormat.BC4:
                    case UnityTextureFormat.BC7:
                        // Already decoded to RGBA32 by BlockDecoders
                        unityFormat = TextureFormat.RGBA32;
                        blockSize = 0;
                        break;
                    case UnityTextureFormat.RGB24:
                        unityFormat = TextureFormat.RGB24;
                        blockSize = 0;
                        break;
                    case UnityTextureFormat.RGBA32:
                    case UnityTextureFormat.BGRA32:
                        unityFormat = TextureFormat.RGBA32;
                        blockSize = 0;
                        break;
                    default:
                        Debug.LogWarning($"[Periapsis] Unsupported texture format: " +
                                         $"{UnityTextureFormat.FormatName(decoded.SourceFormat)}");
                        return null;
                }

                if (decoded.Format == DecodedFormat.RGBA32)
                {
                    // Software-decoded (e.g. BC4/BC7) — upload as RGBA32
                    var tex = new Texture2D(decoded.Width, decoded.Height, TextureFormat.RGBA32, false);
                    tex.LoadRawTextureData(decoded.PixelData);
                    tex.Apply(false, true);
                    return tex;
                }

                // Uncompressed formats — extract base level only (stream may contain mip chain)
                if (blockSize == 0)
                {
                    int bpp = unityFormat == TextureFormat.RGB24 ? 3 : 4;
                    int baseSize = decoded.Width * decoded.Height * bpp;
                    if (decoded.PixelData.Length < baseSize)
                    {
                        Debug.LogWarning($"[Periapsis] Texture data too small: expected {baseSize} bytes " +
                                         $"for {decoded.Width}×{decoded.Height} {unityFormat}, got {decoded.PixelData.Length}");
                        return null;
                    }
                    var tex = new Texture2D(decoded.Width, decoded.Height, unityFormat, false);
                    if (decoded.PixelData.Length == baseSize)
                    {
                        tex.LoadRawTextureData(decoded.PixelData);
                    }
                    else
                    {
                        var baseData = new byte[baseSize];
                        System.Array.Copy(decoded.PixelData, baseData, baseSize);
                        tex.LoadRawTextureData(baseData);
                    }
                    tex.Apply(false, true);
                    return tex;
                }

                // Raw block-compressed data — upload directly
                bool hasMips = decoded.PixelData.Length > blockSize *
                    ((decoded.Width + 3) / 4) * ((decoded.Height + 3) / 4);
                var blockTex = new Texture2D(decoded.Width, decoded.Height, unityFormat, hasMips);
                blockTex.LoadRawTextureData(decoded.PixelData);
                blockTex.Apply(false, true);
                return blockTex;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to create Unity texture: {ex.Message}");
                return null;
            }
        }
    }
}
