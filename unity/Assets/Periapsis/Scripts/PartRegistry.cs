using UnityEngine;
using System.Collections.Generic;
using System.Linq;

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
        private List<string> _availableParts;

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

        /// <summary>
        /// Scan GameData for available parts and cache the list.
        /// Returns the count of available parts found.
        /// </summary>
        public int ScanAvailableParts()
        {
            if (string.IsNullOrEmpty(_gameDataPath))
            {
                Debug.LogWarning("[Periapsis] GameData path not set. Call SetGameDataPath first.");
                return 0;
            }

            if (_availableParts != null)
                return _availableParts.Count;

            _availableParts = new List<string>();

            if (!System.IO.Directory.Exists(_gameDataPath))
                return 0;

            foreach (var cfgPath in System.IO.Directory.EnumerateFiles(_gameDataPath, "*.cfg", System.IO.SearchOption.AllDirectories))
            {
                try
                {
                    var result = Periapsis.Data.Config.ConfigParser.ParseFile(cfgPath);
                    if (!result.Success || result.File == null)
                        continue;

                    var catalogue = Periapsis.Data.Parts.PartCatalogue.FromConfigFile(result.File);
                    foreach (var kvp in catalogue.ByName)
                    {
                        var partName = kvp.Key;
                        if (_availableParts.Contains(partName))
                            continue;

                        // Check if this part has a model key in its PART node
                        // (some parts are internal/structural with no model)
                        if (!PartHasModel(result.File, partName))
                            continue;

                        _availableParts.Add(partName);
                    }
                }
                catch
                {
                    // Skip bad files
                }
            }

            Debug.Log($"[Periapsis] Scanned {_availableParts.Count} available parts from install");
            return _availableParts.Count;
        }

        /// <summary>
        /// Get a random part name from the available parts in the install.
        /// Scans if not already scanned. Returns null if no parts available.
        /// </summary>
        public string GetRandomPartName()
        {
            if (_availableParts == null)
                ScanAvailableParts();

            if (_availableParts == null || _availableParts.Count == 0)
                return null;

            var index = Random.Range(0, _availableParts.Count);
            return _availableParts[index];
        }

        /// <summary>
        /// Check if a part has a "model" key in its PART node.
        /// Parts without models (internal/structural) can't be rendered.
        /// </summary>
        private static bool PartHasModel(Periapsis.Data.Config.ConfigFile configFile, string partName)
        {
            foreach (var node in configFile.Nodes)
            {
                if (node.Name != "PART")
                    continue;

                // Check if this PART node's name matches
                var nameVals = node.GetValues("name");
                if (nameVals.Count > 0 && nameVals[0] == partName)
                {
                    var modelVals = node.GetValues("model");
                    return modelVals.Count > 0 && !string.IsNullOrEmpty(modelVals[0]);
                }
            }
            return false;
        }
    }
}
