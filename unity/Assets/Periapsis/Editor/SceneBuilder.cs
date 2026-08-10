using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using Periapsis.UnityIntegration;

namespace Periapsis.Editor
{
    /// <summary>
    /// Auto-generates the PathPicker and FreePlay scenes with all required components.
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

            // Force old Input Manager so StandaloneInputModule (UI input) works.
            PlayerSettings.activeInputHandling = ActiveInputHandling.InputManagerOld;

            BuildPathPickerScene();
            BuildFreePlayScene();
            UpdateBuildSettings();

            Debug.Log("[Periapsis] Scenes built successfully. See Assets/Periapsis/Scenes/");
        }

        private static void BuildPathPickerScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "PathPicker.unity");

            // EventSystem (required for UI input)
            EnsureEventSystem();

            // ContentRootService
            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            // PathPickerUI
            var pickerGo = new GameObject("PathPickerUI");
            pickerGo.AddComponent<PathPickerUI>();

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created PathPicker scene: {path}");
        }

        private static void BuildFreePlayScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "FreePlay.unity");

            // EventSystem (required for UI input)
            EnsureEventSystem();

            // ContentRootService
            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            // SimHost (holds sim + presentation)
            var simHostGo = new GameObject("SimHost");
            simHostGo.AddComponent<DemoFreePlayHost>();
            simHostGo.AddComponent<PlaceholderRenderer>();
            simHostGo.AddComponent<DebugOverlay>();

            // SettingsUI
            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            // Camera
            var cam = Camera.main;
            if (cam != null)
            {
                cam.gameObject.AddComponent<CameraFollow>();
                cam.transform.position = new Vector3(0, 10, -20);
                cam.transform.LookAt(Vector3.zero);
            }

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created FreePlay scene: {path}");
        }

        private static void UpdateBuildSettings()
        {
            var buildScenes = new[]
            {
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PathPicker.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "FreePlay.unity"), true),
            };

            EditorBuildSettings.scenes = buildScenes;
            Debug.Log("[Periapsis] Build settings updated: PathPicker → FreePlay");
        }

        /// <summary>
        /// Creates an EventSystem if one doesn't exist.
        /// Required for UI input (button clicks, etc.) to work.
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }
        }
    }
}
