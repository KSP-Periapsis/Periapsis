// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;

// Plan 1621 (ADR-020): the asset bundle names 4 corpus DLLs bind to (modsigs: LoadFromFile, LoadAsset, LoadAsset<T>, LoadAllAssets<T>,
// LoadAssetWithSubAssets<T>, GetAllAssetNames, Unload). Plan 1622: the host reads the file (PeriapsisReader: the container, every object decoded through
// its type tree, prefabs built as asset objects) and the loads answer from its named assets. An asset's name is its container path ("assets/prefabs/
// dbstoolbar.prefab"); a load by name also matches the file name without folder or extension, case-insensitively [P: the script reference says names
// are matched "by name"; mods in the corpus pass both forms].
namespace UnityEngine
{
    public partial class AssetBundle : Object
    {
        /// <summary>Plan 1622 (not a loader literal): reads a bundle file into its named assets; set by the host. Without it every load returns nothing.</summary>
        public static Func<string, IReadOnlyList<KeyValuePair<string, Object>>> PeriapsisReader { get; set; }

        private IReadOnlyList<KeyValuePair<string, Object>> _assets = Array.Empty<KeyValuePair<string, Object>>();

        /// <summary>The file this bundle was opened from.</summary>
        public string PeriapsisPath { get; private set; }

        /// <summary>Opens a bundle file; null when it does not exist or cannot be read (script reference: LoadFromFile returns null on failure).</summary>
        public static AssetBundle LoadFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                // Plan 1800: the engine's failed load returns null with no line, so a mod that builds a bundle path wrongly stays blank and the log
                // says nothing (SCANsat's big map reads its prefab bundle this way). The path is named here.
                if (!string.IsNullOrEmpty(path))
                    Debug.LogWarning("Asset bundle not found: " + path);
                return null;
            }
            var bundle = new AssetBundle { name = Path.GetFileName(path), PeriapsisPath = path };
            if (PeriapsisReader != null)
            {
                try
                {
                    bundle._assets = PeriapsisReader(path);
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is IndexOutOfRangeException || e is ArgumentException)
                {
                    Debug.LogError("Failed to read asset bundle " + path + ": " + e.Message);
                    return null;
                }
            }
            return bundle;
        }

        public string[] GetAllAssetNames()
        {
            var names = new List<string>();
            foreach (var a in _assets)
                if (!names.Contains(a.Key))
                    names.Add(a.Key);
            return names.ToArray();
        }

        private static bool Matches(string assetName, string wanted)
        {
            if (string.IsNullOrEmpty(wanted))
                return false;
            if (string.Equals(assetName, wanted, StringComparison.OrdinalIgnoreCase))
                return true;
            return string.Equals(Path.GetFileNameWithoutExtension(assetName), Path.GetFileNameWithoutExtension(wanted), StringComparison.OrdinalIgnoreCase);
        }

        private Object Find(string name, Type type)
        {
            // The container's main asset first (a prefab's game object), then any named object of the type (a sprite of a sheet by its own name).
            foreach (var a in _assets)
                if (Matches(a.Key, name) && type.IsInstanceOfType(a.Value))
                    return a.Value;
            foreach (var a in _assets)
                if (type.IsInstanceOfType(a.Value) && string.Equals(a.Value.name, name, StringComparison.OrdinalIgnoreCase))
                    return a.Value;
            return null;
        }

        public Object LoadAsset(string name) => Reported(name, Find(name, typeof(GameObject)) ?? Find(name, typeof(Object)), typeof(Object));

        public T LoadAsset<T>(string name) where T : Object => (T)Reported(name, Find(name, typeof(T)), typeof(T));

        private readonly HashSet<string> _reportedMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Plan 1800: a named asset the bundle does not hold is logged once per name, with the names it does hold (the engine answers null, silently).</summary>
        private Object Reported(string name, Object found, Type type)
        {
            if (found is null && _assets.Count > 0 && !string.IsNullOrEmpty(name) && _reportedMissing.Add(name))
            {
                var names = new List<string>();
                foreach (var a in _assets)
                    if (names.Count < 12 && !names.Contains(a.Key))
                        names.Add(a.Key);
                Debug.LogWarning("Asset bundle " + (PeriapsisPath ?? this.name) + " has no " + type.Name + " named '" + name + "'; it holds: " + string.Join(", ", names));
            }
            return found;
        }

        public T[] LoadAllAssets<T>() where T : Object
        {
            var list = new List<T>();
            foreach (var a in _assets)
                if (a.Value is T t && !list.Contains(t))
                    list.Add(t);
            return list.ToArray();
        }

        public T[] LoadAssetWithSubAssets<T>(string name) where T : Object
        {
            var list = new List<T>();
            foreach (var a in _assets)
                if (Matches(a.Key, name) && a.Value is T t && !list.Contains(t))
                    list.Add(t);
            return list.ToArray();
        }

        public void Unload(bool unloadAllLoadedObjects)
        {
        }

        // Plan 1641 (the body-config and texture-loader mods): the asynchronous and in-memory loads. Every load finishes before it returns
        // (UnityEngine.AsyncOperation); a bundle from memory or a stream is read through a temporary file, removed after the read [H].
        public static AssetBundleCreateRequest LoadFromFileAsync(string path) => new AssetBundleCreateRequest(LoadFromFile(path));

        public static AssetBundle LoadFromMemory(byte[] binary)
        {
            if (binary == null || binary.Length == 0)
                return null;
            var temp = Path.Combine(Path.GetTempPath(), "periapsis-bundle-" + Guid.NewGuid().ToString("N") + ".bundle");
            try
            {
                File.WriteAllBytes(temp, binary);
                var bundle = LoadFromFile(temp);
                if (bundle != null)
                    bundle.PeriapsisPath = null;
                return bundle;
            }
            finally
            {
                File.Delete(temp);
            }
        }

        public static AssetBundleCreateRequest LoadFromMemoryAsync(byte[] binary) => new AssetBundleCreateRequest(LoadFromMemory(binary));

        public static AssetBundleCreateRequest LoadFromStreamAsync(Stream stream, uint crc, uint managedReadBufferSize)
        {
            if (stream == null)
                return new AssetBundleCreateRequest(null);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return new AssetBundleCreateRequest(LoadFromMemory(copy.ToArray()));
        }

        public bool Contains(string name)
        {
            foreach (var a in _assets)
                if (Matches(a.Key, name))
                    return true;
            return false;
        }

        public AssetBundleRequest LoadAssetAsync(string name) => new AssetBundleRequest(LoadAsset(name));

        public AssetBundleRequest LoadAssetAsync<T>(string name) where T : Object => new AssetBundleRequest(Find(name, typeof(T)));

        public AssetBundleRequest LoadAssetAsync(string name, Type type) => new AssetBundleRequest(type == null ? LoadAsset(name) : Find(name, type));

        /// <summary>Plan 1648 (the aerodynamics mod): every asset of the bundle, finished at once.</summary>
        /// <summary>Plan 1648: the bundle's scene paths (scene bundles are not read: none [H]).</summary>
        public string[] GetAllScenePaths() => Array.Empty<string>();

        public AssetBundleRequest LoadAllAssetsAsync() => new AssetBundleRequest(LoadAllAssets<Object>());

        /// <summary>Plan 1648: the same for the assets of a type (the generic form the aerodynamics mod calls: modsigs <c>LoadAllAssetsAsync&lt;1&gt;</c>).</summary>
        public AssetBundleRequest LoadAllAssetsAsync<T>() where T : Object => new AssetBundleRequest(Array.ConvertAll(LoadAllAssets<T>(), a => (Object)a));
    }

    /// <summary>Plan 1641: a bundle load that has finished (see <see cref="AsyncOperation"/>).</summary>
    public class AssetBundleCreateRequest : AsyncOperation
    {
        internal AssetBundleCreateRequest(AssetBundle bundle) => assetBundle = bundle;

        public AssetBundle assetBundle { get; }
    }

    /// <summary>Plan 1641: an asset load that has finished.</summary>
    public class AssetBundleRequest : AsyncOperation
    {
        internal AssetBundleRequest(Object asset) => this.asset = asset;

        internal AssetBundleRequest(Object[] assets)
        {
            _all = assets ?? Array.Empty<Object>();
            asset = _all.Length > 0 ? _all[0] : null;
        }

        private readonly Object[] _all;

        public Object asset { get; }

        public Object[] allAssets => _all ?? (asset == null ? Array.Empty<Object>() : new[] { asset });
    }
}
