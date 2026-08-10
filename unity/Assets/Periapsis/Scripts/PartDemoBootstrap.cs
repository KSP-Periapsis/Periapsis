using UnityEngine;
using Periapsis.Data.Content;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Demo bootstrap: loads a test part on Start and positions camera to view it.
    /// Attach to an empty GameObject in a scene with a camera and light.
    /// </summary>
    public class PartDemoBootstrap : MonoBehaviour
    {
        [Header("Part")]
        [Tooltip("Part name to load (e.g., 'probe-stack-point')")]
        public string partName = "probe-stack-point";

        [Header("Camera")]
        [Tooltip("Camera distance from part")]
        public float cameraDistance = 5f;

        private PartRegistry _registry;
        private PartInstance _loadedPart;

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
            if (contentService != null && contentService.Roots != null)
            {
                var installRoot = contentService.Roots.InstallRoot;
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
            }
            else
            {
                Debug.LogWarning("[Periapsis] PartDemo: ContentRootService not found. Add it to the scene.");
                return;
            }

            // Load the part
            _loadedPart = _registry.LoadPart(partName);
            if (_loadedPart != null)
            {
                _loadedPart.GameObject.transform.position = Vector3.zero;
                Debug.Log($"[Periapsis] PartDemo: Loaded part '{partName}'");
            }
            else
            {
                Debug.LogWarning($"[Periapsis] PartDemo: Failed to load part '{partName}'");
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
