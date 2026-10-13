// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Periapsis.Data.Shaders;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The install's own compiled part shaders (plan 216, docs/27 §4–§5). The bundle is built from the player's install
    /// into the per-user cache by <see cref="ShaderBundleCache"/> on a background task, loaded once, and looked up by
    /// name. Never through <c>Shader.Find</c> (docs/27 §4.4), so these need no entry in <c>m_AlwaysIncludedShaders</c>.
    /// <para>
    /// A shader that is missing or not supported on the running graphics API (the shipped programs are Direct3D 11 and
    /// OpenGL Core only, docs/27 §1.1: every one is unsupported on Metal and Vulkan) is refused by <see cref="TryGet"/>,
    /// and that material keeps the existing <c>Standard</c> mapping. That is the per-material fallback on those
    /// platforms (ADR-015), not a no-install mode.
    /// </para>
    /// </summary>
    public static class PartShaderLibrary
    {
        private static Task<ShaderBundleCacheResult> _prepare;
        private static string _preparedFor;
        private static long _prepareStartTicks;
        private static bool _attempted;
        private static AssetBundle _bundle;
        private static readonly Dictionary<string, Shader> ByKey = new Dictionary<string, Shader>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ShaderIndexEntry> BySource = new Dictionary<string, ShaderIndexEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> KeyByName = new Dictionary<string, string>(StringComparer.Ordinal);
        private static IReadOnlyList<ShaderIndexEntry> _index;
        private static readonly HashSet<string> MissLogged = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Shaders realised so far. Shaders load on demand by name (realising all 243 costs ~10 s in the Editor, and
        /// parts use about twenty); <see cref="LoadAll"/> realises every one (docs/27 §6.1: 243).
        /// </summary>
        public static int LoadedCount { get; private set; }

        /// <summary>Of those, how many report <c>isSupported</c> on this graphics API (docs/27 §6.1: 240 on Direct3D).</summary>
        public static int SupportedCount { get; private set; }

        /// <summary>Shaders in the bundle's index (docs/27 §1.1: 243).</summary>
        public static int IndexedCount => _index != null ? _index.Count : 0;

        /// <summary>True when this run built the bundle (cold); false on a cache hit (warm).</summary>
        public static bool CacheBuilt { get; private set; }

        /// <summary>Background cache step (key + build when cold), ms.</summary>
        public static long CacheMilliseconds { get; private set; }

        /// <summary>Main-thread time in <see cref="EnsureLoaded"/>: waiting for the cache step, then loading, ms.</summary>
        public static long WaitMilliseconds { get; private set; }

        public static long LoadMilliseconds { get; private set; }

        public static string BundlePath { get; private set; }

        /// <summary>Why the library is empty, or null.</summary>
        public static string LastError { get; private set; }

        public static bool IsLoaded => _bundle != null && IndexedCount > 0;

        /// <summary>True when no background step is running (none started, or it finished), so <see cref="EnsureLoaded"/> will not block.</summary>
        public static bool IsPrepareComplete => _prepare == null || _prepare.IsCompleted;

        /// <summary>
        /// Start building or finding the cached bundle on a background task. Touches no Unity API, so the loading scene
        /// can overlap it with its own phases. Idempotent for the same install.
        /// </summary>
        public static void Prepare(string installRoot, string cacheRoot)
        {
            if (string.IsNullOrEmpty(installRoot) || string.IsNullOrEmpty(cacheRoot)) return;
            if (_prepare != null && _preparedFor == installRoot) return;
            _preparedFor = installRoot;
            _prepareStartTicks = Stopwatch.GetTimestamp();
            _prepare = Task.Run(() => ShaderBundleCache.GetOrBuild(installRoot, cacheRoot));
        }

        /// <summary>
        /// Load the bundle and build the name dictionary, once. Prepares synchronously from <see cref="ContentRootService"/>
        /// when no one called <see cref="Prepare"/> (a scene started directly in the Editor). Main thread only.
        /// </summary>
        public static void EnsureLoaded()
        {
            if (_attempted) return;
            _attempted = true;
            var sw = Stopwatch.StartNew();
            try
            {
                if (_prepare == null)
                {
                    var svc = ContentRootService.Instance;
                    if (svc != null) svc.EnsureInitialized();
                    var root = svc != null && svc.Roots != null ? svc.Roots.InstallRoot : null;
                    var cacheRoot = svc != null && svc.CacheManager != null
                        ? svc.CacheManager.GetCacheRootPath()
                        : new UnityCachePathProvider().GetCacheRootPath();
                    if (string.IsNullOrEmpty(root))
                    {
                        LastError = "no install root configured";
                        Debug.LogWarning("[Shaders] No install root; part materials use Standard.");
                        return;
                    }
                    Prepare(root, cacheRoot);
                }

                var result = _prepare.GetAwaiter().GetResult();
                WaitMilliseconds = sw.ElapsedMilliseconds;
                TakeResult(result);

                var load = Stopwatch.StartNew();
                _bundle = AssetBundle.LoadFromFile(result.BundlePath) ?? FindAlreadyLoaded();
                if (_bundle == null)
                {
                    FailLoad(result.BundlePath);
                    return;
                }
                Finish(load.ElapsedMilliseconds, result);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        /// <summary>
        /// The loading scene's form of <see cref="EnsureLoaded"/>: waits for the background step and loads the bundle
        /// and its shaders with the asynchronous API, yielding frames meanwhile. Main thread (a coroutine).
        /// </summary>
        public static System.Collections.IEnumerator LoadAsync()
        {
            if (_attempted || _prepare == null)
            {
                EnsureLoaded();
                yield break;
            }
            _attempted = true;
            var sw = Stopwatch.StartNew();
            while (!_prepare.IsCompleted) yield return null;
            ShaderBundleCacheResult result;
            try
            {
                result = _prepare.GetAwaiter().GetResult();
                WaitMilliseconds = sw.ElapsedMilliseconds;
                TakeResult(result);
            }
            catch (Exception e)
            {
                Fail(e);
                yield break;
            }

            var load = Stopwatch.StartNew();
            var bundleRequest = AssetBundle.LoadFromFileAsync(result.BundlePath);
            while (!bundleRequest.isDone) yield return null;
            _bundle = bundleRequest.assetBundle ?? FindAlreadyLoaded();
            if (_bundle == null)
            {
                FailLoad(result.BundlePath);
                yield break;
            }
            try
            {
                Finish(load.ElapsedMilliseconds, result);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private static void TakeResult(ShaderBundleCacheResult result)
        {
            CacheMilliseconds = result.ElapsedMilliseconds;
            CacheBuilt = result.Built;
            BundlePath = result.BundlePath;
            _index = result.Index;
        }

        private static void FailLoad(string path)
        {
            LastError = "AssetBundle load returned null for " + path;
            Debug.LogWarning("[Shaders] " + LastError + "; part materials use Standard.");
        }

        private static void Fail(Exception e)
        {
            var inner = e is AggregateException ae && ae.InnerException != null ? ae.InnerException : e;
            LastError = inner.GetType().Name + ": " + inner.Message;
            Debug.LogWarning("[Shaders] Could not prepare the original shaders (" + LastError + "); part materials use Standard.");
        }

        private static void Finish(long loadMs, ShaderBundleCacheResult result)
        {
            KeyByName.Clear();
            BySource.Clear();
            foreach (var e in _index)
            {
                if (!KeyByName.ContainsKey(e.Name)) KeyByName[e.Name] = e.Key; // one name occurs twice (docs/27 §1.1); first wins
                BySource[SourceKey(e.SourceFile, e.SourcePathId)] = e;
            }
            LoadMilliseconds = loadMs;

            var build = result.Build;
            Debug.Log($"[Shaders] bundle of {IndexedCount} shaders open on {SystemInfo.graphicsDeviceType}; " +
                      (CacheBuilt
                          ? $"cache built (cold) in {CacheMilliseconds} ms from {build?.ShaderCount} shaders, template {build?.TemplatePath}"
                          : $"cache hit (warm) in {CacheMilliseconds} ms") +
                      $"; main-thread wait {WaitMilliseconds} ms, load {LoadMilliseconds} ms; {BundlePath}");
        }

        private static string SourceKey(string file, long pathId) => file.ToLowerInvariant() + "#" + pathId;

        /// <summary>Realise one shader by name from the bundle (cached). Null when the bundle has no such name.</summary>
        private static Shader Realise(string shaderName)
        {
            if (_bundle == null || !KeyByName.TryGetValue(shaderName, out var key)) return null;
            return RealiseKey(key, shaderName);
        }

        /// <summary>Realise one shader by its container key (cached by key, counted once).</summary>
        private static Shader RealiseKey(string key, string label)
        {
            if (ByKey.TryGetValue(key, out var cached)) return cached;
            Shader s = null;
            if (_bundle != null)
            {
                s = _bundle.LoadAsset<Shader>(key);
                if (s != null)
                {
                    LoadedCount++;
                    if (s.isSupported) SupportedCount++;
                    else if (SupportedCount == 0 && !_unsupportedWarned)
                    {
                        _unsupportedWarned = true;
                        Debug.LogWarning($"[Shaders] '{label}' does not run on {SystemInfo.graphicsDeviceType} (the install's shaders exist " +
                                         "for Direct3D 11 and OpenGL Core only); such part materials use Standard.");
                    }
                }
            }
            ByKey[key] = s;
            return s;
        }

        private static bool _unsupportedWarned;

        /// <summary>
        /// Realise every shader in the bundle (the docs/27 §6.1 count: 243 loaded / 240 supported on Direct3D) and return
        /// "loaded/supported". For the harness; the game itself loads on demand.
        /// </summary>
        public static string LoadAll()
        {
            EnsureLoaded();
            if (_bundle == null) return "0/0 (" + (LastError ?? "no bundle") + ")";
            var shaders = _bundle.LoadAllAssets<Shader>();
            var supported = 0;
            foreach (var s in shaders) if (s != null && s.isSupported) supported++;
            return shaders.Length + "/" + supported;
        }

        /// <summary>
        /// The supported original shader of this name. False when it is missing or unsupported; the miss is logged once
        /// per name and the caller keeps its <c>Standard</c> path for that material.
        /// </summary>
        public static bool TryGet(string shaderName, out Shader shader)
        {
            shader = null;
            if (string.IsNullOrEmpty(shaderName)) return false;
            EnsureLoaded();
            var s = Realise(shaderName);
            if (s != null && s.isSupported)
            {
                shader = s;
                return true;
            }
            if (IsLoaded && MissLogged.Add(shaderName))
                Debug.Log($"[Shaders] '{shaderName}' {(s == null ? "not in the install's shaders" : "not supported here")}; its materials use Standard.");
            return false;
        }

        /// <summary>
        /// The supported original shader a material's shader reference names: the player file (case-insensitive name) and
        /// path id it lives at in the install (plan 218). False when unknown or unsupported; the caller keeps its
        /// <c>Standard</c> path for that material. Misses are logged once per source.
        /// </summary>
        public static bool TryGetBySource(string fileName, long pathId, out Shader shader)
        {
            shader = null;
            if (string.IsNullOrEmpty(fileName) || pathId == 0) return false;
            EnsureLoaded();
            var sk = SourceKey(fileName, pathId);
            BySource.TryGetValue(sk, out var entry);
            var s = entry != null ? RealiseKey(entry.Key, entry.Name) : null;
            if (s != null && s.isSupported)
            {
                shader = s;
                return true;
            }
            if (IsLoaded && MissLogged.Add(sk))
                Debug.Log($"[Shaders] source {fileName}#{pathId} {(entry == null ? "not in the install's shaders" : "'" + entry.Name + "' not supported here")}; its materials use Standard.");
            return false;
        }

        /// <summary>Name of the shader at a source, or null when unknown. For the harness census.</summary>
        public static string NameBySource(string fileName, long pathId)
        {
            EnsureLoaded();
            return !string.IsNullOrEmpty(fileName) && BySource.TryGetValue(SourceKey(fileName, pathId), out var e) ? e.Name : null;
        }

        /// <summary>Forget the loaded set (install path changed). Materials already built keep their shaders.</summary>
        public static void Reset()
        {
            if (_bundle != null) _bundle.Unload(false);
            _bundle = null;
            _prepare = null;
            _preparedFor = null;
            _attempted = false;
            ByKey.Clear();
            BySource.Clear();
            KeyByName.Clear();
            _index = null;
            MissLogged.Clear();
            LoadedCount = 0;
            SupportedCount = 0;
            LastError = null;
        }

        /// <summary>One-line state for the harness and logs.</summary>
        public static string Report()
        {
            var sb = new StringBuilder();
            sb.Append($"indexed={IndexedCount} realised={LoadedCount} supported={SupportedCount} api={SystemInfo.graphicsDeviceType} ");
            sb.Append($"cache={(CacheBuilt ? "built" : "hit")} cacheMs={CacheMilliseconds} waitMs={WaitMilliseconds} loadMs={LoadMilliseconds} ");
            if (_prepareStartTicks != 0)
                sb.Append($"sincePrepareMs={(Stopwatch.GetTimestamp() - _prepareStartTicks) * 1000 / Stopwatch.Frequency} ");
            sb.Append($"bundle={BundlePath ?? "(none)"}");
            if (LastError != null) sb.Append(" error=").Append(LastError);
            return sb.ToString();
        }

        /// <summary>The bundle may survive a domain reload in the Editor; find it rather than fail on the duplicate load.</summary>
        private static AssetBundle FindAlreadyLoaded()
        {
            foreach (var b in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (b == null) continue;
                if (b.name == ShaderBundleBuilder.BundleName || (BundlePath != null && b.name == System.IO.Path.GetFileName(BundlePath)))
                    return b;
                if (Array.IndexOf(b.GetAllAssetNames(), ShaderBundleBuilder.ContainerKey(2)) >= 0) return b;
            }
            return null;
        }
    }
}
