// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads celestial body textures from the reference install's KSP_x64_Data/ scene assets
    /// (docs/14 §7). Builds a <see cref="BodyTextureCatalog"/> from the SerializedFile .assets
    /// files and converts decoded texture data into Unity Texture2D objects for BodyRenderer.
    /// </summary>
    public static class BodyTextureLoader
    {
        private static BodyTextureCatalog _catalog;
        private static readonly Dictionary<string, Texture2D> _cache = new();

        /// <summary>Parallel dictionary: decoded byte[] stored during background loading.</summary>
        private static readonly ConcurrentDictionary<string, DecodedTexture> _preheatCache = new();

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
        public static Texture2D? TryLoadFirst(params string[] candidateNames)
        {
            foreach (var name in candidateNames)
            {
                var tex = TryLoad(name);
                if (tex != null) return tex;
            }
            return null;
        }

        /// <summary>
        /// Preheat textures for background loading. Reads .assets files, decodes block data,
        /// and stores raw pixel byte arrays in _preheatCache — no Texture2D creation.
        /// Safe to call on background threads; each texture name is processed independently.
        /// Must be followed by ApplyPreheatedTextures() on the main thread after all tasks complete.
        /// </summary>
        public static IEnumerable<Task> PreheatTextures(IEnumerable<string> textureNames)
        {
            if (_catalog == null) return System.Array.Empty<Task>();

            var tasks = new List<Task>();
            foreach (var name in textureNames)
            {
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        if (string.IsNullOrEmpty(name)) return;
                        var entry = _catalog.FindFirst(name);
                        if (entry == null) return;
                        var decoded = _catalog.ReadDecoded(entry);
                        if (decoded == null) return;
                        _preheatCache[name] = decoded;
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[Periapsis] Preheat failed for '{name}': {ex.Message}");
                    }
                }));
            }
            return tasks;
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
                    Object.Destroy(tex);
            }
            _cache.Clear();
            _preheatCache.Clear();
            _catalog = null;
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
