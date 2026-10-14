// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Data.Content;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Demo bootstrap: loads a test part on Start and positions camera to view it.
    /// Press N to cycle to a random other part from the install.
    /// Attach to an empty GameObject in a scene with a camera and light.
    /// </summary>
    public class PartDemoBootstrap : MonoBehaviour
    {
        [Header("Part")]
        [Tooltip("Part name to load (e.g., 'liquidEngine2_v2')")]
        public string partName = "liquidEngine2_v2";

        [Header("Camera")]
        [Tooltip("Camera distance from part")]
        public float cameraDistance = 5f;

        private PartRegistry _registry;
        private PartInstance _loadedPart;
        private bool _servicesReady;

        void Start()
        {
            // Setup camera
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0, 1, -cameraDistance);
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
                Debug.LogWarning("[Periapsis] PartDemo: ContentRootService not found. Add it to the scene.");
                return;
            }

            // ContentRootService.Start() may not have run yet (Start order across
            // objects is unspecified) — Roots would still be null even though the
            // service itself exists. Force the load rather than treating this as
            // "service missing".
            if (contentService.Roots == null)
            {
                contentService.Reload();
            }

            var installRoot = contentService.Roots?.InstallRoot;
            if (!string.IsNullOrEmpty(installRoot))
            {
                var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
                _registry.SetGameDataPath(gameDataPath);
                Debug.Log($"[Periapsis] PartDemo: GameData path = {gameDataPath}");
            }
            else
            {
                Debug.LogWarning("[Periapsis] PartDemo: No install path configured. Use PathPicker to set one.");
                return;
            }

            _servicesReady = true;
            LoadPart(partName);
        }

        void Update()
        {
            if (!_servicesReady) return;
            if (Keyboard.current != null && Keyboard.current[InputBindings.DebugToggles.LoadRandomPart].wasPressedThisFrame)
            {
                var nextName = _registry.GetRandomPartName();
                if (!string.IsNullOrEmpty(nextName))
                {
                    LoadPart(nextName);
                }
            }
        }

        /// <summary>
        /// Hides the currently displayed part (if any) and shows/loads the named one at the origin.
        /// </summary>
        private void LoadPart(string name)
        {
            if (_loadedPart != null)
            {
                _loadedPart.Hide();
            }

            var instance = _registry.LoadPart(name);
            if (instance != null)
            {
                instance.Show();
                instance.GameObject.transform.position = Vector3.zero;
                partName = name;
                _loadedPart = instance;
                Debug.Log($"[Periapsis] PartDemo: Loaded part '{name}'");
            }
            else
            {
                Debug.LogWarning($"[Periapsis] PartDemo: Failed to load part '{name}'");
            }
        }

        void OnDestroy()
        {
            if (_loadedPart != null)
            {
                _loadedPart.Destroy();
            }
        }
    }
}
