using UnityEngine;
using System.Collections.Generic;
using System.Linq;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// MonoBehaviour that manages loaded parts.
    /// Caches an inactive template per part type name.
    /// Use <see cref="LoadForSlot"/> to instantiate clones for vessel slots,
    /// and <see cref="ReleaseClone"/> to destroy them without touching the template.
    /// </summary>
    public class PartRegistry : MonoBehaviour
    {
        public static PartRegistry Instance { get; private set; }

        /// <summary>
        /// Template cache: part name → loaded PartInstance (template, kept inactive).
        /// Templates are never handed out directly; use <see cref="LoadForSlot"/> to
        /// instantiate clones.
        /// </summary>
        private Dictionary<string, PartInstance> _templates = new Dictionary<string, PartInstance>();
        private string _gameDataPath;
        private List<string> _availableParts;

        /// <summary>
        /// Set the GameData paths for loading parts.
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
        /// Ensure the template for <paramref name="partName"/> is loaded and return
        /// the <see cref="PartInstance"/>.  The template GameObject is kept inactive.
        /// Returns null when the part cannot be loaded.
        /// </summary>
        public PartInstance LoadPart(string partName)
        {
            if (string.IsNullOrEmpty(_gameDataPath))
            {
                Debug.LogWarning("[Periapsis] GameData path not set. Call SetGameDataPath first.");
                return null;
            }

            // Return cached template (reload if destroyed externally)
            if (_templates.TryGetValue(partName, out var cached) && cached?.GameObject != null)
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

            // Keep the template inactive — clones are instantiated from it on demand.
            instance.GameObject.SetActive(false);
            _templates[partName] = instance;
            return instance;
        }

        /// <summary>
        /// Instantiate a new clone from the template for <paramref name="partName"/>.
        /// The clone is active and parented to nothing (caller should reparent).
        /// Returns null when the part type is unknown or failed to load.
        /// Each call returns a distinct GameObject — the same GameObject is never
        /// handed to two slots.
        /// </summary>
        public GameObject LoadForSlot(string partName)
        {
            if (string.IsNullOrEmpty(_gameDataPath))
                return null;

            // Ensure template exists (reload if destroyed externally)
            if (!_templates.TryGetValue(partName, out var template) || template?.GameObject == null)
            {
                var loaded = PartLoader.LoadPart(partName, _gameDataPath);
                if (loaded?.GameObject == null)
                {
                    Debug.LogWarning($"[PartRegistry] PartLoader.LoadPart returned null for '{partName}'");
                    return null;
                }
                loaded.GameObject.SetActive(false);
                _templates[partName] = loaded;
                template = loaded;
                Debug.Log($"[PartRegistry] Loaded template for '{partName}'");
                
                // Debug: check template meshes
                var templateMeshFilters = template.GameObject.GetComponentsInChildren<MeshFilter>();
                Debug.Log($"[PartRegistry] Template for '{partName}' has {templateMeshFilters.Length} mesh filters");
                foreach (var mf in templateMeshFilters)
                {
                    if (mf.sharedMesh == null)
                        Debug.LogWarning($"[PartRegistry] Template mesh filter has null mesh!");
                    else
                        Debug.Log($"[PartRegistry] Template mesh: '{mf.sharedMesh.name}', {mf.sharedMesh.vertexCount} vertices");
                }
            }

            var clone = Instantiate(template.GameObject);
            clone.SetActive(true);
            
            // Debug: verify template wasn't modified
            var templateMeshFiltersAfter = template.GameObject.GetComponentsInChildren<MeshFilter>();
            Debug.Log($"[PartRegistry] Template for '{partName}' after clone: {templateMeshFiltersAfter.Length} mesh filters");
            for (int i = 0; i < templateMeshFiltersAfter.Length; i++)
            {
                var mesh = templateMeshFiltersAfter[i].sharedMesh;
                Debug.Log($"[PartRegistry] Template mesh {i}: '{mesh?.name ?? "null"}', {mesh?.vertexCount ?? 0} vertices, gameObject='{templateMeshFiltersAfter[i].gameObject.name}'");
            }
            
            // Debug: check if clone has mesh
            var cloneMeshFilters = clone.GetComponentsInChildren<MeshFilter>();
            Debug.Log($"[PartRegistry] Clone created for '{partName}': {cloneMeshFilters.Length} mesh filters");
            foreach (var mf in cloneMeshFilters)
            {
                if (mf.sharedMesh == null)
                    Debug.LogWarning($"[PartRegistry] Clone mesh filter has null mesh!");
                else
                    Debug.Log($"[PartRegistry] Clone mesh: {mf.sharedMesh.name}, {mf.sharedMesh.vertexCount} vertices");
            }
            
            return clone;
        }

        /// <summary>
        /// Destroy a clone previously created by <see cref="LoadForSlot"/>.
        /// Does NOT destroy the template.
        /// </summary>
        public void ReleaseClone(GameObject clone)
        {
            if (clone != null)
            {
                Debug.Log($"[PartRegistry] Releasing clone '{clone.name}' with {clone.GetComponentsInChildren<MeshFilter>().Length} mesh filters");
                Destroy(clone);
            }
        }

        /// <summary>
        /// Unload a specific part template by name.  Destroys the template GameObject.
        /// Existing clones are NOT affected (they are independent Instantiates).
        /// </summary>
        public void UnloadPart(string partName)
        {
            if (_templates.TryGetValue(partName, out var instance))
            {
                instance.Destroy();
                _templates.Remove(partName);
            }
        }

        /// <summary>
        /// Unload all cached part templates.
        /// </summary>
        public void UnloadAll()
        {
            foreach (var kvp in _templates)
            {
                kvp.Value.Destroy();
            }
            _templates.Clear();
        }

        /// <summary>
        /// Check if a part template is loaded.
        /// </summary>
        public bool IsLoaded(string partName)
        {
            return _templates.ContainsKey(partName);
        }

        /// <summary>
        /// Get all loaded part template names.
        /// </summary>
        public IEnumerable<string> GetLoadedParts()
        {
            return _templates.Keys;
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
                    foreach (var partName in catalogue.ByName.Keys)
                    {
                        if (!_availableParts.Contains(partName))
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

        /// <summary>Tries to get a cached template by part name. Returns true if found.</summary>
        public bool TryGetTemplate(string partName, out PartInstance? instance)
        {
            return _templates.TryGetValue(partName, out instance);
        }
    }
}
