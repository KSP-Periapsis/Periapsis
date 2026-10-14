// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads celestial body elevation maps (docs/14 §7.13/§7.14.5, plan 006 M1) from the reference
    /// install's sharedassets9.assets — the same file BodyCatalogue reads CelestialBody/PQS from
    /// (docs/14 §7.6). Resolves the `_Height` binding by PPtr via <see cref="BodyHeightMapCatalog"/>
    /// and uploads the elevation map as a single-channel Unity texture for BodyRenderer.
    /// </summary>
    public static class BodyHeightMapLoader
    {
        private static readonly object _catalogGate = new object();
        private static volatile IReadOnlyList<HeightBinding> _bindings;
        private static IReadOnlyList<LaunchSiteDecalBinding> _decals;
        private static readonly Dictionary<string, LoadedHeightMap> _cache = new();
        private static BodyElevationSampler _elevationSampler;
        private static BiomeCatalogue _biomes;

        /// <summary>
        /// Initialise the binding list from a reference install root. Safe to call multiple times;
        /// subsequent calls are no-ops once bindings are loaded.
        /// </summary>
        public static void EnsureCatalog(string installRoot, System.Action<string, BiomeMapData> onBiomeMapBound = null)
        {
            if (_bindings != null) return;
            if (string.IsNullOrEmpty(installRoot)) return;

            // Plan 211: the loading scene runs this on a background thread while the flight scene's host may call it
            // too, so one caller builds and the other waits, then finds the cache warm. No Unity API other than
            // Debug.Log is used inside the lock. _bindings is published last (and is volatile), so a reader that
            // sees it non-null sees the decals and biomes as well.
            lock (_catalogGate)
            {
                if (_bindings != null) return;

                var assetsPath = Path.Combine(installRoot, "KSP_x64_Data", "sharedassets9.assets");
                if (!File.Exists(assetsPath))
                {
                    Debug.LogWarning($"[Periapsis] sharedassets9.assets not found at: {assetsPath}");
                    return;
                }

                try
                {
                    var data = File.ReadAllBytes(assetsPath);
                    var sf = SerializedFile.Parse(data);
                    var bindings = BodyHeightMapCatalog.ReadAll(sf);
                    _decals = LaunchSiteDecalCatalog.ReadAll(sf);

                    // Plan 210: the per-body biome maps live in the same file, so they are built here, once, beside the
                    // elevation bindings, from the already-parsed container. The catalogue keeps each map as the packed
                    // RGB bytes read from the file (about 200 MB across 15 maps), never expanded per texel.
                    try
                    {
                        var biomeClock = System.Diagnostics.Stopwatch.StartNew();
                        var managedBefore = System.GC.GetTotalMemory(false);
                        _biomes = BiomeCatalogue.Build(sf, onBiomeMapBound);
                        biomeClock.Stop();
                        Debug.Log($"[Periapsis] Biome maps: {_biomes.Bindings.Count} of 15 bound to bodies in {biomeClock.ElapsedMilliseconds} ms, " +
                                  $"managed memory +{(System.GC.GetTotalMemory(false) - managedBefore) / (1024 * 1024)} MB");
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[Periapsis] Failed to build biome catalogue: {ex.Message}");
                    }

                    // docs/14 §7.14.5: 11 of 11 corpus instances should resolve. Report the count
                    // against that denominator rather than assume it silently (CLAUDE.md working
                    // agreements — numbers need a denominator).
                    Debug.Log($"[Periapsis] Elevation map bindings: {bindings.Count} of 11 expected resolved");
                    Debug.Log($"[Periapsis] Launch-site decal bindings: {_decals.Count} resolved");
                    _bindings = bindings;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Periapsis] Failed to build elevation map catalog: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Try to load an elevation map by its inner map name (docs/14 §7.13.2's `Name` column —
        /// e.g. "kerbin_height_new"), keyed via the `_Height` PPtr rather than by any body's own
        /// name. Returns null if no binding resolved to that map, or the map isn't single-channel
        /// (bpp 1 — 16-bit launch-site decals and colour maps are out of scope here).
        /// </summary>
        public static LoadedHeightMap TryLoad(string mapName)
        {
            if (_bindings == null || string.IsNullOrEmpty(mapName))
                return null;

            if (_cache.TryGetValue(mapName, out var cached))
                return cached;

            HeightBinding match = null;
            foreach (var binding in _bindings)
            {
                if (binding.Map.Name == mapName)
                {
                    match = binding;
                    break;
                }
            }
            if (match == null)
                return null;

            if (match.Map.BytesPerTexel != 1)
            {
                Debug.LogWarning($"[Periapsis] Elevation map \"{mapName}\" has bytesPerTexel=" +
                                  $"{match.Map.BytesPerTexel}, expected 1 — skipping (not an M1 elevation map)");
                return null;
            }

            var tex = CreateHeightTexture(match.Map);
            if (tex == null)
                return null;

            var result = new LoadedHeightMap(tex, match.A, match.B);
            _cache[mapName] = result;
            Debug.Log($"[Periapsis] Loaded elevation map: \"{mapName}\" {tex.width}×{tex.height} " +
                      $"A={match.A} B={match.B}");
            return result;
        }

        /// <summary>
        /// The CPU-side elevation query (plan 006 §5), built lazily from the same bindings
        /// <see cref="EnsureCatalog"/> already loaded — deliberately not by re-reading
        /// sharedassets9.assets, which is 552 MB (docs/14 §9) and would double both the parse cost
        /// and the retained payload for no gain.
        ///
        /// This is the same sampler <c>sim/</c> is meant to use for radar altitude and landed-state
        /// once vessels exist; the Milestone 2 mesh path is simply its first consumer. Returns null
        /// if <see cref="EnsureCatalog"/> has not yet succeeded — mirroring <see cref="TryLoad"/>'s
        /// null-on-no-catalogue contract, so callers must have a no-elevation fallback rather than
        /// assume this is non-null.
        /// </summary>
        public static BodyElevationSampler GetElevationSampler()
        {
            if (_elevationSampler == null && _bindings != null)
            {
                _elevationSampler = BodyElevationSampler.BuildFromBindings(_bindings, _decals);
                // Plan 059 interim: put the home body's sea level on its painted coastline
                // (measured; see BodyElevationSampler.SetSeaLevelCorrection). Set here, once, before
                // any caller samples, so the sampler stays read-only for the terrain workers.
                foreach (var binding in _bindings)
                {
                    if (binding.Map.Name == "kerbin_height_new")
                        _elevationSampler.SetSeaLevelCorrection(binding.Map.Name,
                            BodyElevationSampler.HomeSeaLevelByteShift / 255.0 * binding.A);
                }
            }
            return _elevationSampler;
        }

        /// <summary>
        /// The per-body biome maps (plan 210), built by <see cref="EnsureCatalog"/> from the same file as the
        /// bindings. Null until that has succeeded.
        /// </summary>
        public static BiomeCatalogue GetBiomeCatalogue() => _biomes;

        /// <summary>Clear the catalogue and texture cache (e.g. when install path changes).</summary>
        public static void Reset()
        {
            foreach (var loaded in _cache.Values)
            {
                if (loaded?.Texture != null)
                    Object.Destroy(loaded.Texture);
            }
            _cache.Clear();
            lock (_catalogGate)
            {
                _bindings = null;
                _decals = null;
                _elevationSampler = null;
                _biomes = null;
            }
        }

        private static Texture2D CreateHeightTexture(SceneMapAssetData map)
        {
            try
            {
                // linear: true — this is elevation data, not colour, and must never go through
                // sRGB gamma decoding on sample regardless of the project's colour space setting.
                // The default (false = sRGB) would silently distort every texel's meaning.
                var tex = new Texture2D(map.Width, map.Height, TextureFormat.R8, mipChain: false, linear: true)
                {
                    // Equirectangular: wraps in longitude (U), does not in latitude (V).
                    wrapModeU = TextureWrapMode.Repeat,
                    wrapModeV = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                tex.LoadRawTextureData(map.Payload);
                tex.Apply(false, true);
                return tex;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to create elevation texture \"{map.Name}\": {ex.Message}");
                return null;
            }
        }
    }

    /// <summary>
    /// A loaded elevation map, paired with the stored A/B scale doubles from its `_Height` binding
    /// (docs/14 §7.14.5). Combining these with a sampled texel into metres is an independently
    /// designed formula, not decoded data — see plan 006 §4.
    /// </summary>
    public sealed class LoadedHeightMap
    {
        public Texture2D Texture { get; }
        public double A { get; }
        public double B { get; }

        public LoadedHeightMap(Texture2D texture, double a, double b)
        {
            Texture = texture;
            A = a;
            B = b;
        }
    }
}
