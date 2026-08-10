using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using Periapsis.UnityIntegration;

namespace Periapsis.Editor
{
    /// <summary>
    /// Auto-generates the PathPicker, PartsViewer, and FreePlay scenes with all required components.
    /// Run via: Periapsis → Build Scenes
    /// </summary>
    public static class SceneBuilder
    {
        private const string ScenesDir = "Assets/Periapsis/Scenes";

        [MenuItem("Periapsis/Build Scenes")]
        public static void BuildScenes()
        {
            if (!Directory.Exists(ScenesDir))
                Directory.CreateDirectory(ScenesDir);

            BuildPathPickerScene();
            BuildPartsViewerScene();
            BuildFreePlayScene();
            UpdateBuildSettings();

            Debug.Log("[Periapsis] Scenes built successfully. See Assets/Periapsis/Scenes/");
        }

        private static void BuildPathPickerScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "PathPicker.unity");

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var pickerGo = new GameObject("PathPickerUI");
            pickerGo.AddComponent<PathPickerUI>();

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created PathPicker scene: {path}");
        }

        /// <summary>
        /// PartsViewer: loads demo-bodies.cfg, shows textured parts with placeholder vessels.
        /// For inspecting individual part models from the KSP install.
        /// </summary>
        private static void BuildPartsViewerScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "PartsViewer.unity");

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var simHostGo = new GameObject("SimHost");
            var host = simHostGo.AddComponent<DemoFreePlayHost>();
            host.bodiesFileName = "demo-bodies.cfg";
            simHostGo.AddComponent<PlaceholderRenderer>();
            simHostGo.AddComponent<DebugOverlay>();

            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            var cam = Camera.main;
            if (cam != null)
            {
                cam.gameObject.AddComponent<CameraFollow>();
                cam.transform.position = new Vector3(0, 10, -20);
                cam.transform.LookAt(Vector3.zero);
            }

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created PartsViewer scene: {path}");
        }

        /// <summary>
        /// FreePlay: loads solar-system.cfg, shows orbiting bodies with textures, orbit lines,
        /// and a navigable solar system camera.
        /// </summary>
        private static void BuildFreePlayScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "FreePlay.unity");

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var simHostGo = new GameObject("SimHost");
            var host = simHostGo.AddComponent<DemoFreePlayHost>();
            host.bodiesFileName = "solar-system.cfg";
            host.bodyId = 2; // Earth
            host.altitudeMetres = 200_000;
            host.simDt = 1; // 1:1 real-time; Earth rotation = 7.6 hours, orbit = ~116 days
            host.timeScale = 1f;
            host.maxStepsPerFrame = 10;
            simHostGo.AddComponent<BodyRenderer>();
            simHostGo.AddComponent<OrbitLineRenderer>();
            simHostGo.AddComponent<SolarSystemCamera>();
            simHostGo.AddComponent<DebugOverlay>();

            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created FreePlay scene: {path}");
        }

        private static void UpdateBuildSettings()
        {
            var buildScenes = new[]
            {
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PathPicker.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "FreePlay.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PartsViewer.unity"), true),
            };

            EditorBuildSettings.scenes = buildScenes;
            Debug.Log("[Periapsis] Build settings updated: PathPicker → FreePlay, PartsViewer");
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }
        }
    }
}
