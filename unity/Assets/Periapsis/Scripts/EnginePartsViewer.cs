// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Content;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads all engine parts from the install side by side for visual inspection.
    /// Replaces PartDemoBootstrap in the PartsViewer scene.
    /// </summary>
    public class EnginePartsViewer : MonoBehaviour
    {
        [Header("Layout")]
        [Tooltip("Horizontal spacing between parts")]
        public float spacing = 3f;

        [Header("Camera")]
        [Tooltip("Camera distance from parts")]
        public float cameraDistance = 10f;

        private PartRegistry _registry;
        private readonly List<PartInstance> _loadedParts = new List<PartInstance>();
        private readonly Dictionary<PartInstance, List<Transform>> _fairingTransforms = new Dictionary<PartInstance, List<Transform>>();
        private bool _fairingsVisible = true;
        private bool _shroudsVisible = true;

        void Update()
        {
            // Toggle fairing visibility with F key
            if (Keyboard.current != null && Keyboard.current[InputBindings.DebugToggles.ToggleFairings].wasPressedThisFrame)
            {
                _fairingsVisible = !_fairingsVisible;
                ToggleFairings(_fairingsVisible);
                Debug.Log($"[Periapsis] EnginePartsViewer: Fairings {( _fairingsVisible ? "visible" : "hidden")}");
            }

            // Toggle shroud visibility with G key
            if (Keyboard.current != null && Keyboard.current[InputBindings.DebugToggles.ToggleShrouds].wasPressedThisFrame)
            {
                _shroudsVisible = !_shroudsVisible;
                ToggleMeshVisibility("shroud", _shroudsVisible);
                Debug.Log($"[Periapsis] EnginePartsViewer: Shrouds {( _shroudsVisible ? "visible" : "hidden")}");
            }
        }

        /// <summary>
        /// Toggle fairing visibility using ModuleJettison data (reliable, not pattern-based).
        /// </summary>
        private void ToggleFairings(bool visible)
        {
            foreach (var kvp in _fairingTransforms)
            {
                foreach (var transform in kvp.Value)
                {
                    if (transform != null)
                        transform.gameObject.SetActive(visible);
                }
            }
        }

        /// <summary>
        /// Toggle visibility of meshes matching a pattern in all loaded parts.
        /// Excludes meshes that are identified as fairings (via ModuleJettison).
        /// </summary>
        private void ToggleMeshVisibility(string pattern, bool visible)
        {
            // Collect all fairing transforms to exclude them
            var fairingTransforms = new HashSet<Transform>();
            foreach (var kvp in _fairingTransforms)
            {
                foreach (var t in kvp.Value)
                {
                    if (t != null)
                        fairingTransforms.Add(t);
                }
            }

            foreach (var part in _loadedParts)
            {
                if (part?.GameObject == null) continue;
                SetMeshVisibilityRecursive(part.GameObject.transform, pattern, visible, fairingTransforms);
            }
        }

        private static void SetMeshVisibilityRecursive(Transform transform, string pattern, bool visible, HashSet<Transform> exclude)
        {
            // Skip if this transform is a fairing (excluded from shroud toggle)
            if (exclude.Contains(transform))
                return;

            var name = transform.name;
            if (name.IndexOf(pattern, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                transform.gameObject.SetActive(visible);
            }

            for (var i = 0; i < transform.childCount; i++)
            {
                SetMeshVisibilityRecursive(transform.GetChild(i), pattern, visible, exclude);
            }
        }

        void Start()
        {
            // Setup camera
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0, 2, -cameraDistance);
                cam.transform.LookAt(Vector3.zero);
            }

            // Setup light
            var light = FindFirstObjectByType<Light>();
            if (light == null)
            {
                var lightGo = new GameObject("Directional Light");
                light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.color = Color.white;
                light.intensity = 1f;
                lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            }

            // Setup registry
            _registry = FindFirstObjectByType<PartRegistry>();
            if (_registry == null)
            {
                var registryGo = new GameObject("PartRegistry");
                _registry = registryGo.AddComponent<PartRegistry>();
            }

            // Get GameData path from content root service
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService == null)
            {
                Debug.LogWarning("[Periapsis] EnginePartsViewer: ContentRootService not found.");
                return;
            }

            if (contentService.Roots == null)
                contentService.Reload();

            // ContentRootService.Start() may not have run yet — CacheManager is
            // created there. Ensure it exists before PartLoader tries to use it.
            if (contentService.CacheManager == null)
            {
                var cacheManager = new Periapsis.Data.Cache.CacheManager(
                    new UnityCachePathProvider());
                // Use reflection or just force Reload after setting it
                // Actually, just set PartLoader.CacheManager directly
                PartLoader.CacheManager = cacheManager;
            }

            var installRoot = contentService.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(installRoot))
            {
                Debug.LogWarning("[Periapsis] EnginePartsViewer: No install path configured.");
                return;
            }

            var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
            _registry.SetGameDataPath(gameDataPath);
            Debug.Log($"[Periapsis] EnginePartsViewer: GameData path = {gameDataPath}");

            LoadAllEngineParts();
        }

        /// <summary>
        /// Scan all parts from the install, filter to engine parts (those with
        /// ModuleEngines or ModuleEnginesFX), and load them side by side.
        /// </summary>
        private void LoadAllEngineParts()
        {
            // Scan all available parts
            _registry.ScanAvailableParts();

            // Get all part names by scanning GameData
            var enginePartNames = new List<string>();

            foreach (var cfgPath in System.IO.Directory.EnumerateFiles(
                _registry.GameDataPath, "*.cfg", System.IO.SearchOption.AllDirectories))
            {
                try
                {
                    var result = ConfigParser.ParseFile(cfgPath);
                    if (!result.Success || result.File == null)
                        continue;

                    var catalogue = PartCatalogue.FromConfigFile(result.File);
                    foreach (var kvp in catalogue.ByName)
                    {
                        var partName = kvp.Key;
                        var definition = kvp.Value;

                        // Check if this part has an engine module
                        if (HasEngineModule(definition) && !enginePartNames.Contains(partName))
                        {
                            enginePartNames.Add(partName);
                        }
                    }
                }
                catch
                {
                    // Skip bad files
                }
            }

            enginePartNames.Sort();

            // Filter out v1 parts when a v2 version exists
            var filteredNames = new List<string>();
            foreach (var name in enginePartNames)
            {
                // Skip if this is a v1 part and a v2 version exists
                if (!name.EndsWith("_v2") && enginePartNames.Contains(name + "_v2"))
                {
                    Debug.Log($"[Periapsis] EnginePartsViewer: Skipping '{name}' (v2 version exists)");
                    continue;
                }
                filteredNames.Add(name);
            }

            Debug.Log($"[Periapsis] EnginePartsViewer: Found {enginePartNames.Count} engine parts, showing {filteredNames.Count} after v1 filtering");

            // Load them side by side
            var totalWidth = (filteredNames.Count - 1) * spacing;
            var startX = -totalWidth / 2f;

            for (var i = 0; i < filteredNames.Count; i++)
            {
                var partName = filteredNames[i];
                var instance = _registry.LoadPart(partName);
                if (instance != null)
                {
                    instance.Show();
                    var xPos = startX + i * spacing;
                    instance.GameObject.transform.position = new Vector3(xPos, 0, 0);
                    _loadedParts.Add(instance);

                    // Extract fairing transforms from ModuleJettison data
                    var fairingTransforms = ExtractFairingTransforms(instance);
                    if (fairingTransforms.Count > 0)
                    {
                        _fairingTransforms[instance] = fairingTransforms;
                        Debug.Log($"[Periapsis] EnginePartsViewer: Part '{partName}' has {fairingTransforms.Count} fairing(s)");
                    }

                    CreateLabel(partName, new Vector3(xPos, 2.5f, 0));

                    Debug.Log($"[Periapsis] EnginePartsViewer: Loaded '{partName}' at x={xPos:F2}");
                }
                else
                {
                    Debug.LogWarning($"[Periapsis] EnginePartsViewer: Failed to load '{partName}'");
                }
            }

            // Position camera to see all parts
            var cam = Camera.main;
            if (cam != null)
            {
                var center = Vector3.zero;
                cam.transform.position = new Vector3(center.x, center.y + 2, -cameraDistance);
                cam.transform.LookAt(center);
            }
        }

        /// <summary>
        /// Extract fairing transforms from a part instance using ModuleJettison data.
        /// Returns a list of transforms that correspond to jettison names.
        /// </summary>
        private static List<Transform> ExtractFairingTransforms(PartInstance instance)
        {
            var result = new List<Transform>();
            if (instance?.GameObject == null)
                return result;

            var partDef = instance.GetPartDefinition();
            if (partDef == null)
                return result;

            // Parse ModuleJettison to get fairing names
            if (!Periapsis.Data.Parts.EnginePartData.TryParseJettison(partDef, out var jettisons))
                return result;

            // For each jettison, find the corresponding transform in the hierarchy
            foreach (var jettison in jettisons)
            {
                foreach (var jettisonName in jettison.JettisonNames)
                {
                    var transform = FindChildByName(instance.GameObject.transform, jettisonName);
                    if (transform != null && !result.Contains(transform))
                    {
                        result.Add(transform);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Find a child transform by name in the hierarchy (recursive search).
        /// </summary>
        private static Transform FindChildByName(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
                return null;

            // Direct child (fast path)
            var direct = parent.Find(name);
            if (direct != null)
                return direct;

            // Recursive search
            for (var i = 0; i < parent.childCount; i++)
            {
                var found = FindChildByName(parent.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }

        /// <summary>
        /// Check if a part definition has a ModuleEngines or ModuleEnginesFX module.
        /// </summary>
        private static bool HasEngineModule(PartDefinition definition)
        {
            if (definition?.SourceNode == null)
                return false;

            foreach (var child in definition.SourceNode.Nodes)
            {
                if (!string.Equals(child.Name, "MODULE", System.StringComparison.Ordinal))
                    continue;

                var names = child.GetValues("name");
                if (names.Count == 0)
                    continue;

                var moduleName = names[0].Trim();
                if (moduleName == "ModuleEngines" || moduleName == "ModuleEnginesFX")
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Create a world-space TextMeshPro label above a part.
        /// </summary>
        private static void CreateLabel(string text, Vector3 position)
        {
            var labelGo = new GameObject($"Label_{text}");
            labelGo.transform.position = position;

            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = 1.5f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;

            // Use the default TMP font asset
            if (TMP_Settings.defaultFontAsset != null)
                tmp.font = TMP_Settings.defaultFontAsset;
        }

        void OnDestroy()
        {
            foreach (var part in _loadedParts)
            {
                part?.Destroy();
            }
            _loadedParts.Clear();
        }
    }
}
