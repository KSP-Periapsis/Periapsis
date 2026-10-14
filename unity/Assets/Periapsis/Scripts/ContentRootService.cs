// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Periapsis.Data.Content;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// MonoBehaviour bridge to the engine-agnostic content root service.
    /// Loads settings on Start, exposes current roots to other scripts.
    /// Also manages the derived cache and invalidates it when install path changes.
    /// </summary>
    public class ContentRootService : MonoBehaviour
    {
        public static ContentRootService Instance { get; private set; }

        public ContentRootSettings Settings { get; private set; }
        public ContentRoots Roots { get; private set; }
        public CacheManager CacheManager { get; private set; }

        private bool _initialized;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Initialise here, not in Start(). Unity guarantees every Awake() runs before any
            // Start(), but does not order Start() between objects — so a consumer reading Roots
            // from its own Start() could win the race and see them unresolved. That is exactly
            // what happened: LoadingSceneManager bounced to PathPicker on a correctly-configured
            // install because its Start() ran before this one's.
            EnsureInitialized();
        }

        /// <summary>
        /// Resolve settings, roots and the cache manager if that has not happened yet.
        /// Idempotent, so a consumer that cannot rely on lifecycle ordering may call it
        /// defensively before reading <see cref="Roots"/>.
        /// </summary>
        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            // Initialize cache manager with Unity-specific path provider
            CacheManager = new CacheManager(new UnityCachePathProvider());
            Reload();
        }

        /// <summary>
        /// Reload settings from disk and resolve content roots.
        /// Invalidates cache if install path has changed.
        /// Clears in-memory texture caches when the install path changes.
        /// </summary>
        public void Reload()
        {
            var oldPath = Settings?.InstallPath;
            Settings = ContentRootSettingsStore.Load();
            Roots = ContentRootResolver.Resolve(Settings);

            Debug.Log($"[Periapsis] Content roots loaded: mode={Roots.Mode}, " +
                      $"install={Roots.InstallRoot ?? "(none)"}");

            // Check if install path changed and invalidate cache if needed.
            var newPath = Settings?.InstallPath;
            if (!string.IsNullOrEmpty(oldPath) && !string.IsNullOrEmpty(newPath) &&
                oldPath != newPath &&
                CacheManager != null)
            {
                Debug.Log($"[Periapsis] Install path changed, clearing cache");
                CacheManager.ClearCache();

                // Also clear in-memory texture caches so textures from the previous
                // install don't survive when the install path changes
                BodyTextureLoader.Reset();
                TextureLoader.ClearPool();
                PartShaderLibrary.Reset();
            }

            // Provide CacheManager to PartLoader
            PartLoader.CacheManager = CacheManager;
        }

        /// <summary>
        /// Save new settings and reload roots.
        /// </summary>
        public void SaveAndReload(ContentRootSettings newSettings)
        {
            ContentRootSettingsStore.Save(newSettings);
            Reload();
        }

        /// <summary>
        /// Clear settings (demo-only) and reload.
        /// </summary>
        public void ClearAndReload()
        {
            ContentRootSettingsStore.Clear();
            Reload();
        }

        /// <summary>
        /// Validate a path without saving.
        /// </summary>
        public InstallValidationResult ValidatePath(string path)
        {
            return InstallValidator.Validate(path);
        }

        /// <summary>
        /// Unity lifecycle hook: called before the application quits.
        /// Deterministically flushes and disposes the cache manager.
        /// This ensures the manifest is saved to disk before shutdown.
        /// Chosen for both Editor (when stopping play mode or closing) and Player.
        /// </summary>
        void OnApplicationQuit()
        {
            if (CacheManager != null)
            {
                CacheManager.Dispose();
            }
        }
    }

    /// <summary>
    /// Unity-specific implementation of ICachePathProvider.
    /// Composes the cache root from the platform's cache base plus the product name only,
    /// with no company segment. This keeps the cache path discoverable and independent of
    /// Unity's ProjectSettings.asset company placeholder.
    /// </summary>
    public class UnityCachePathProvider : ICachePathProvider
    {
        private const string ProductName = "Periapsis";

        public string GetCacheRootPath()
        {
            // Plan 198: the Editor runs on its host OS whatever the build target is, so its own define decides first.
#if UNITY_EDITOR_WIN || (!UNITY_EDITOR && UNITY_STANDALONE_WIN)
            var baseDir = System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.LocalApplicationData);
            return System.IO.Path.Combine(baseDir, ProductName, "Cache");
#elif UNITY_EDITOR_OSX || (!UNITY_EDITOR && UNITY_STANDALONE_OSX)
            var baseDir = System.IO.Path.Combine(System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.Personal), "Library", "Caches");
            return System.IO.Path.Combine(baseDir, ProductName);
#elif UNITY_EDITOR_LINUX || (!UNITY_EDITOR && UNITY_STANDALONE_LINUX)
            var xdgCacheHome = System.Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            var baseDir = string.IsNullOrEmpty(xdgCacheHome)
                ? System.IO.Path.Combine(System.Environment.GetFolderPath(
                    System.Environment.SpecialFolder.Personal), ".cache")
                : xdgCacheHome;
            return System.IO.Path.Combine(baseDir, ProductName);
#else
            // Only reached on a platform with no UNITY_STANDALONE_* define (e.g. a mobile or console build).
            // Follow the Linux rule (XDG_CACHE_HOME, else ~/.cache), the same table as the README's cache rows,
            // so the cache lands where a user of an XDG-style system expects it and apart from the saves.
            var xdgCacheHome = System.Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            var baseDir = string.IsNullOrEmpty(xdgCacheHome)
                ? System.IO.Path.Combine(System.Environment.GetFolderPath(
                    System.Environment.SpecialFolder.Personal), ".cache")
                : xdgCacheHome;
            return System.IO.Path.Combine(baseDir, ProductName);
#endif
        }
    }
}
