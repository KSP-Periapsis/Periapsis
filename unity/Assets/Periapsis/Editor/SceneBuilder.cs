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
            BuildLoadingScene();
            BuildPartsViewerScene();
            BuildFreePlayScene();
            UpdateBuildSettings();
            OpenDefaultEditorScene();

            Debug.Log("[Periapsis] Scenes built successfully. See Assets/Periapsis/Scenes/");
        }

        internal const string DefaultEditorScenePath = "Assets/Periapsis/Scenes/LoadingScene.unity";

        /// <summary>
        /// Build Scenes ends on whichever NewScene ran last (FreePlay). Always leave
        /// the Editor on LoadingScene so a compile / domain reload does not drop you
        /// back into FreePlay. Play Mode is pinned to the same scene via
        /// <see cref="EditorStartScene"/>.
        /// </summary>
        static void OpenDefaultEditorScene()
        {
            if (!File.Exists(DefaultEditorScenePath))
                return;
            EditorSceneManager.OpenScene(DefaultEditorScenePath, OpenSceneMode.Single);
            EditorStartScene.Apply();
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
        /// PartsViewer: loads all engine parts from the install side by side for
        /// visual inspection. No simulation, no orbit stepping.
        /// </summary>
        private static void BuildPartsViewerScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "PartsViewer.unity");

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var registryGo = new GameObject("PartRegistry");
            registryGo.AddComponent<PartRegistry>();

            var viewerGo = new GameObject("EnginePartsViewer");
            var viewer = viewerGo.AddComponent<EnginePartsViewer>();
            viewer.spacing = 3f;
            viewer.cameraDistance = 10f;

            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 1000f;
                cam.gameObject.AddComponent<FreeCameraController>();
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
            host.bodyId = 2; // Earth
            host.altitudeMetres = 200_000;
            host.simDt = 1;
            // Default is real-time. Physics warp is 1–5×; 10–1000× is on-rails Kepler.
            host.timeScale = 1f;
            host.maxStepsPerFrame = 10;
            host.spawnOnPad = true;
            simHostGo.AddComponent<BodyRenderer>();
            simHostGo.AddComponent<OrbitLineRenderer>();

            // Default focus = Sun (id 1), not the vessel. The Sun is the root body: its true
            // inertial position is always exactly (0,0,0). BodyRenderer displays each body as
            // parent-relative-compressed-offset + parent's own display position, so whichever
            // body the camera follows renders at ~0 by construction (its own term cancels the
            // accumulated chain back to it) — following the vessel (which tracks Earth) pins
            // Earth to the origin and makes the Sun appear to swing around it instead. Focusing
            // the Sun anchors the one body that's actually fixed, so Earth and the Moon show
            // their real motion. distance widened to fit Earth's now-correctly-sized orbit
            // Start focused on the craft, not the sun
            var solarCam = simHostGo.AddComponent<SolarSystemCamera>();
            solarCam.focusBodyId = -1;
            solarCam.focusVesselIndex = 0; // Focus on primary vessel
            solarCam.distance = 20f;

            // Surface mode (plan 007): press G to stand a walking character on the focused body's
            // terrain, G again to return. Declared here AND guarded in
            // DemoFreePlayHost.EnsureRenderer(), which is exactly how BodyRenderer, OrbitLineRenderer
            // and SolarSystemCamera above are already handled — the runtime check is a no-op once this
            // scene has been rebuilt, and covers a scene that has not been.
            simHostGo.AddComponent<SurfaceModeController>();
            simHostGo.AddComponent<LaunchPad>();

            simHostGo.AddComponent<DebugOverlay>();

            // Without a real skybox, Unity's flat default background gives no visual feedback
            // when the free-look camera rotates — it looks the same wherever you point it.
            simHostGo.AddComponent<StarfieldSkybox>();

            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            // Default far clip (1000) is too short once DisplayScale compresses distant
            // bodies (Sun ≈1735 units from a near-Earth origin) — those would be culled
            // by the camera itself even though the geometry now renders fine.
            var cam = Camera.main;
            if (cam != null)
                cam.farClipPlane = 10000f;

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created FreePlay scene: {path}");
        }

        /// <summary>
        /// Loading: pre-loads textures on background threads while showing a progress bar,
        /// then transitions to FreePlay with assets already available.
        /// </summary>
        private static void BuildLoadingScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "LoadingScene.unity");

            EnsureEventSystem();

            // Create ContentRootService so it exists for LoadingSceneManager.
            // This ensures ContentRootService.Instance is never null when LoadingScene loads.
            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var managerGo = new GameObject("LoadingManager");
            managerGo.AddComponent<LoadingSceneManager>();

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created LoadingScene: {path}");
        }

        private static void UpdateBuildSettings()
        {
            var buildScenes = new[]
            {
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PathPicker.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "LoadingScene.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "FreePlay.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PartsViewer.unity"), true),
            };

            EditorBuildSettings.scenes = buildScenes;
            Debug.Log("[Periapsis] Build settings updated: PathPicker → LoadingScene → FreePlay → PartsViewer");
        }

        static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }
        }
    }

    /// <summary>
    /// After every domain reload, Play starts in LoadingScene when FreePlay is the
    /// active scene (otherwise a script compile while FreePlay is focused keeps you
    /// there). Other scenes (PartsViewer, etc.) play directly.
    /// </summary>
    [InitializeOnLoad]
    static class EditorStartScene
    {
        static EditorStartScene()
        {
            Apply();
        }

        public static void Apply()
        {
            var activeScene = EditorSceneManager.GetActiveScene();
            var activeSceneName = System.IO.Path.GetFileNameWithoutExtension(activeScene.path);

            // Only force LoadingScene when FreePlay is active — let other scenes
            // (like PartsViewer) play directly.
            if (activeSceneName != "FreePlay")
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(
                SceneBuilder.DefaultEditorScenePath);
            if (scene != null)
                EditorSceneManager.playModeStartScene = scene;
        }
    }
}
