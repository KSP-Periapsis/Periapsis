// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads facility (KSC building) textures for plan 036e. Mirrors <see cref="BodyTextureLoader"/>'s
    /// worker-thread preheat → main-thread apply split, but keys by <see cref="FacilityModelExtractor.TextureRefKey"/>
    /// so the material builder can resolve a texenv PPtr to a Texture2D by the same portable key the
    /// data extractor emitted. Workers decode and consult the textures/facilities/ blob cache; the
    /// main thread applies (creates Unity Texture2D objects) during a <c>yield</c> in
    /// <see cref="SpaceCenterController.BuildStructuresCoroutine"/>.
    /// No UnityEngine calls on worker threads.
    /// </summary>
    public static class FacilityTextureLoader
    {
        private static readonly Dictionary<int, Texture2D> _cache = new();

        private static readonly ConcurrentDictionary<int, DecodedTexture> _preheatCache = new();

        /// <summary>Texture names collected on the worker (cosmetic; not present on blob cache hits).</summary>
        private static readonly ConcurrentDictionary<int, string> _preheatNames = new();

        /// <summary>
        /// Start decoding a set of texture references on thread-pool workers. Each worker consults
        /// the textures/facilities/ blob cache (keyed by container path + pathId), decodes on miss
        /// and persists the blob. No UnityEngine calls.
        /// Must be followed by <see cref="ApplyPreheated"/> on the main thread after all returned
        /// tasks complete.
        /// </summary>
        public static IReadOnlyList<Task> Preheat(
            IEnumerable<FacilityModelExtractor.TextureReference> texRefs,
            string dataDirectory,
            CacheManager cacheManager)
        {
            var tasks = new List<Task>();
            foreach (var texRef in texRefs)
            {
                if (texRef == null) continue;
                var captured = texRef;
                tasks.Add(Task.Run(() => PreheatWorker(captured, dataDirectory, cacheManager)));
            }
            return tasks;
        }

        private static void PreheatWorker(
            FacilityModelExtractor.TextureReference texRef,
            string dataDirectory,
            CacheManager cacheManager)
        {
            try
            {
                int key = FacilityModelExtractor.TextureRefKey.For(texRef.PPtr.FileId, texRef.PPtr.PathId);

                DecodedTexture decoded = null;
                if (cacheManager != null
                    && !string.IsNullOrEmpty(texRef.SourceFilePath)
                    && File.Exists(texRef.SourceFilePath))
                {
                    string pathIdString = texRef.PPtr.PathId.ToString(CultureInfo.InvariantCulture);
                    if (cacheManager.IsFacilityTextureBlobCached(texRef.SourceFilePath, pathIdString, out var cachePath))
                    {
                        decoded = DecodedTextureCache.LoadTexture(cachePath);
                    }

                    if (decoded == null)
                    {
                        decoded = FacilityTextureDecoder.Decode(texRef, dataDirectory);
                        if (decoded == null)
                        {
                            System.Diagnostics.Debug.WriteLine(
                                $"[FacilityTextureLoader] decode failed: fileId={texRef.PPtr.FileId} pathId={pathIdString}");
                            return;
                        }

                        var blobPath = cacheManager.GetFacilityTextureBlobCachePath(
                            cacheManager.GenerateCacheKeyForNamedEntry(texRef.SourceFilePath, pathIdString));
                        if (DecodedTextureCache.SaveTexture(blobPath, decoded))
                        {
                            cacheManager.RegisterFacilityTextureBlob(texRef.SourceFilePath, pathIdString, blobPath);
                        }
                    }
                }
                else
                {
                    decoded = FacilityTextureDecoder.Decode(texRef, dataDirectory);
                    if (decoded == null)
                        return;
                }

                _preheatCache[key] = decoded;
                _preheatNames[key] = FacilityTextureDecoder.TextureName(texRef);
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FacilityTextureLoader] preheat exception: {ex.Message}");
            }
        }

        /// <summary>
        /// Apply preheated decodes on the main thread: create Unity Texture2D objects and populate
        /// <c>_cache</c>, then clear the preheat state. Must be called after all preheat tasks complete.
        /// </summary>
        public static void ApplyPreheated()
        {
            foreach (var kvp in _preheatCache)
            {
                if (_cache.ContainsKey(kvp.Key)) continue;

                var tex = CreateUnityTexture(kvp.Value);
                if (tex != null)
                {
                    tex.name = _preheatNames.TryGetValue(kvp.Key, out var name) && !string.IsNullOrEmpty(name)
                        ? name
                        : $"facility_tex_{kvp.Key}";
                    _cache[kvp.Key] = tex;
                }
            }
            _preheatCache.Clear();
            _preheatNames.Clear();
        }

        /// <summary>Resolve a decoded Texture2D by the portable ref key, or null when unavailable.</summary>
        public static Texture2D GetTexture(int refKey)
        {
            return _cache.TryGetValue(refKey, out var tex) ? tex : null;
        }

        /// <summary>Number of decoded textures currently available for binding.</summary>
        public static int Count => _cache.Count;

        /// <summary>Clear the texture cache (e.g. when the install path changes).</summary>
        public static void Reset()
        {
            foreach (var tex in _cache.Values)
            {
                if (tex != null)
                    UnityEngine.Object.Destroy(tex);
            }
            _cache.Clear();
            _preheatCache.Clear();
            _preheatNames.Clear();
        }

        // Mirrors BodyTextureLoader.CreateUnityTexture: DXT/crunched blocks upload raw,
        // BC4/BC7 arrive software-decoded RGBA32, RGB/RGBA/BGRA upload directly.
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
                        Debug.LogWarning($"[Periapsis] Unsupported facility texture format: " +
                                         $"{UnityTextureFormat.FormatName(decoded.SourceFormat)}");
                        return null;
                }

                if (decoded.Format == DecodedFormat.RGBA32)
                {
                    var tex = new Texture2D(decoded.Width, decoded.Height, TextureFormat.RGBA32, false);
                    tex.LoadRawTextureData(decoded.PixelData);
                    tex.Apply(false, true);
                    return tex;
                }

                if (blockSize == 0)
                {
                    int bpp = unityFormat == TextureFormat.RGB24 ? 3 : 4;
                    int baseSize = decoded.Width * decoded.Height * bpp;
                    if (decoded.PixelData.Length < baseSize)
                    {
                        Debug.LogWarning($"[Periapsis] Facility texture data too small: expected {baseSize} bytes " +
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

                bool hasMips = decoded.PixelData.Length > blockSize *
                    ((decoded.Width + 3) / 4) * ((decoded.Height + 3) / 4);
                var blockTex = new Texture2D(decoded.Width, decoded.Height, unityFormat, hasMips);
                blockTex.LoadRawTextureData(decoded.PixelData);
                blockTex.Apply(false, true);
                return blockTex;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to create facility Unity texture: {ex.Message}");
                return null;
            }
        }
    }
}