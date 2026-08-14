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

        private string _lastInstallPath;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Start()
        {
            // Initialize cache manager with Unity-specific path provider
            CacheManager = new CacheManager(new UnityCachePathProvider());
            Reload();
        }

        /// <summary>
        /// Reload settings from disk and resolve content roots.
        /// Invalidates cache if install path has changed.
        /// </summary>
        public void Reload()
        {
            var oldPath = Settings?.InstallPath;
            Settings = ContentRootSettingsStore.Load();
            Roots = ContentRootResolver.Resolve(Settings);
            
            Debug.Log($"[Periapsis] Content roots loaded: mode={Roots.Mode}, " +
                      $"demo={Roots.DemoRoot ?? "(not found)"}, " +
                      $"install={Roots.InstallRoot ?? "(none)"}");

            // Check if install path changed and invalidate cache if needed.
            var newPath = Settings?.InstallPath;
            if (!string.IsNullOrEmpty(oldPath) && !string.IsNullOrEmpty(newPath) &&
                oldPath != newPath &&
                CacheManager != null)
            {
                Debug.Log($"[Periapsis] Install path changed, clearing cache");
                CacheManager.ClearCache();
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
    }

    /// <summary>
    /// Unity-specific implementation of ICachePathProvider.
    /// Uses Application.persistentDataPath for cache storage.
    /// </summary>
    public class UnityCachePathProvider : ICachePathProvider
    {
        public string GetCacheRootPath()
        {
            return System.IO.Path.Combine(Application.persistentDataPath, "PeriapsisCache");
        }
    }
}
