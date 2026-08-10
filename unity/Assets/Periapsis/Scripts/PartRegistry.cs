using UnityEngine;
using System.Collections.Generic;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// MonoBehaviour that manages loaded parts.
    /// Caches PartInstances by name, handles loading/unloading.
    /// </summary>
    public class PartRegistry : MonoBehaviour
    {
        public static PartRegistry Instance { get; private set; }

        private Dictionary<string, PartInstance> _cache = new Dictionary<string, PartInstance>();
        private string _gameDataPath;

        /// <summary>
        /// Set the GameData path for loading parts.
        /// </summary>
        public void SetGameDataPath(string gameDataPath)
        {
            _gameDataPath = gameDataPath;
        }

        /// <summary>
        /// Get the current GameData path.
        /// </summary>
        public string GameDataPath => _gameDataPath;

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

        void OnDestroy()
        {
            UnloadAll();
        }

        /// <summary>
        /// Load a part by name. Returns cached instance if already loaded.
        /// </summary>
        public PartInstance LoadPart(string partName)
        {
            if (string.IsNullOrEmpty(_gameDataPath))
            {
                Debug.LogWarning("[Periapsis] GameData path not set. Call SetGameDataPath first.");
                return null;
            }

            // Check cache
            if (_cache.TryGetValue(partName, out var cached))
            {
                return cached;
            }

            // Load new part
            var instance = PartLoader.LoadPart(partName, _gameDataPath);
            if (instance == null)
            {
                Debug.LogWarning($"[Periapsis] Failed to load part: {partName}");
                return null;
            }

            _cache[partName] = instance;
            return instance;
        }

        /// <summary>
        /// Unload a specific part by name.
        /// </summary>
        public void UnloadPart(string partName)
        {
            if (_cache.TryGetValue(partName, out var instance))
            {
                instance.Destroy();
                _cache.Remove(partName);
            }
        }

        /// <summary>
        /// Unload all cached parts.
        /// </summary>
        public void UnloadAll()
        {
            foreach (var kvp in _cache)
            {
                kvp.Value.Destroy();
            }
            _cache.Clear();
        }

        /// <summary>
        /// Check if a part is loaded.
        /// </summary>
        public bool IsLoaded(string partName)
        {
            return _cache.ContainsKey(partName);
        }

        /// <summary>
        /// Get all loaded part names.
        /// </summary>
        public IEnumerable<string> GetLoadedParts()
        {
            return _cache.Keys;
        }
    }
}
