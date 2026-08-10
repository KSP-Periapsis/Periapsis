using UnityEngine;
using Periapsis.Data.Content;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// MonoBehaviour bridge to the engine-agnostic content root service.
    /// Loads settings on Start, exposes current roots to other scripts.
    /// </summary>
    public class ContentRootService : MonoBehaviour
    {
        public static ContentRootService Instance { get; private set; }

        public ContentRootSettings Settings { get; private set; }
        public ContentRoots Roots { get; private set; }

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
            Reload();
        }

        /// <summary>
        /// Reload settings from disk and resolve content roots.
        /// </summary>
        public void Reload()
        {
            Settings = ContentRootSettingsStore.Load();
            Roots = ContentRootResolver.Resolve(Settings);
            Debug.Log($"[Periapsis] Content roots loaded: mode={Roots.Mode}, " +
                      $"demo={Roots.DemoRoot ?? "(not found)"}, " +
                      $"install={Roots.InstallRoot ?? "(none)"}");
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
}
