using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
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
    /// Auto-generates the PathPicker, LoadingScene, PartsViewer, WorldScene, and VesselEditor
    /// scenes with all required components. Run via: Periapsis → Build Scenes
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
            BuildStartMenuScene();
            BuildPartsViewerScene();
            BuildWorldScene();
            BuildVesselEditorScene();
            UpdateBuildSettings();
            OpenDefaultEditorScene();

            Debug.Log("[Periapsis] Scenes built successfully. See Assets/Periapsis/Scenes/");
        }

        internal const string DefaultEditorScenePath = "Assets/Periapsis/Scenes/LoadingScene.unity";

        /// <summary>
        /// Build Scenes ends on whichever NewScene ran last (VesselEditor). Always leave
        /// the Editor on LoadingScene so a compile / domain reload does not drop you
        /// back into WorldScene. Play Mode is pinned to the same scene via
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
        /// WorldScene: solar-system.cfg bodies, orbit lines, space-center hub, and flight.
        /// </summary>
        private static void BuildWorldScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "WorldScene.unity");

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
            // Hub hint / no-craft text (plan 022c) — add before SpaceCenterController
            // so Controller.Awake finds it instead of attaching a second copy.
            simHostGo.AddComponent<SpaceCenterUI>();
            simHostGo.AddComponent<SpaceCenterController>();
            // Craft picker — clicking the pad lists saved craft and loads one straight onto it,
            // skipping the editor round-trip. A testing affordance, not part of plan 023a.
            simHostGo.AddComponent<CraftPickerUI>();

            simHostGo.AddComponent<DebugOverlay>();

            // Player flight instruments (plan 023a). DebugOverlay above stays as the developer
            // dump — the duplicated numbers are accepted for now and a later polish pass strips
            // them. FlightHud owns the heading/pitch/roll text; Navball owns the ball and its
            // markers, on its own overlay camera and culling layer.
            simHostGo.AddComponent<FlightHud>();

            // Manoeuvre node editing (plan 033): map-side interaction plus the
            // fixed-orientation Δv panel. DemoFreePlayHost.EnsureRenderer also adds these
            // lazily, so a stale generated scene still gets them.
            simHostGo.AddComponent<ManoeuvreNodeInteraction>();
            simHostGo.AddComponent<ManoeuvreDeltaVPanel>();
            var navball = simHostGo.AddComponent<Navball>();

            // Set the navball's two corrected tuning fields EXPLICITLY (plan 023f).
            //
            // This is not belt-and-braces, it is the fix for how 023f's corrections failed to reach
            // the player at all. `AddComponent` serialises whatever the C# field initialiser happened
            // to be at the moment the component was added, and from then on the SCENE's copy is
            // authoritative: correcting the initialiser in code does nothing to a component that
            // already exists. WorldScene carried `ballLocalCorrectionEulerDegrees: {x: -90}` and
            // `showDirectionMarkers: 0` long after both defaults had been corrected in the source, so
            // the ball still rendered side-on and the markers stayed hidden while the source said
            // otherwise. Writing them here means a rebuilt scene states its values on purpose rather
            // than inheriting them silently.
            var navballFields = new UnityEditor.SerializedObject(navball);
            navballFields.FindProperty("ballLocalCorrectionEulerDegrees").vector3Value = Vector3.zero;
            navballFields.FindProperty("showDirectionMarkers").boolValue = true;
            navballFields.ApplyModifiedPropertiesWithoutUndo();

            // Force and torque vector overlay (plan 025). Toggle via F10; log-scaled arrow lengths.
            simHostGo.AddComponent<ForceVectorOverlay>();

            // RCS thruster firing visualizer (plan 029). Cyan puffs at firing thruster positions.
            simHostGo.AddComponent<RcsThrusterVisualizer>();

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
            Debug.Log($"[Periapsis] Created WorldScene: {path}");
        }

        /// <summary>
        /// VesselEditor: a craft-assembly scene — browse the part catalogue, place parts, and
        /// attach them onto a growing draft assembly (docs/plans/017-editor-catalogue-and-attach.md).
        /// No planet, no rails, no blend: <see cref="VesselEditorController"/> pins
        /// <c>WorldScale.Factor</c> to the plan 013 close-up ceiling (1) on entry, and
        /// <see cref="EditorOrbitCamera"/> orbits the design/craft-root origin independently of
        /// <c>SolarSystemCamera</c>.
        /// </summary>
        /// <summary>
        /// Build two vessel editor scenes (VAB and SPH) from one parameterised routine.
        /// Both scenes are identical except for the EditorFacility value serialized on the
        /// VesselEditorController, which supplies behaviour defaults (assembly orientation,
        /// default symmetry method, camera framing).
        /// This call ends on VesselEditorSPH (the last scene built), leaving the Editor
        /// on that scene — which is fine; OpenDefaultEditorScene will move us back to
        /// LoadingScene before a compile.
        /// </summary>
        private static void BuildVesselEditorScene()
        {
            BuildSingleVesselEditorScene(EditorFacility.VAB, "VesselEditorVAB.unity");
            BuildSingleVesselEditorScene(EditorFacility.SPH, "VesselEditorSPH.unity");
        }

        private static void BuildSingleVesselEditorScene(EditorFacility facility, string sceneName)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, sceneName);

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var registryGo = new GameObject("PartRegistry");
            registryGo.AddComponent<PartRegistry>();

            var controllerGo = new GameObject("VesselEditorController");
            var controller = controllerGo.AddComponent<VesselEditorController>();
            controller.Facility = facility;
            // PlacementController (Block 6) needs both VesselEditorController and
            // PartCatalogueUI present in the scene at runtime (it finds them via
            // FindFirstObjectByType) — colocating it on the same GameObject as the
            // controller it drives, matching how VesselEditorController itself lazily
            // attaches its own EditorPreviewRenderer.
            controllerGo.AddComponent<PlacementController>();
            controllerGo.AddComponent<SymmetryToolbar>();
            // Interior loader (038d): builds the real building geometry progressively.
            controllerGo.AddComponent<EditorInteriorLoader>();

            var catalogueGo = new GameObject("PartCatalogueUI");
            catalogueGo.AddComponent<PartCatalogueUI>();

            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 1000f;
                cam.gameObject.AddComponent<EditorOrbitCamera>();
            }

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created {facility} VesselEditor scene: {path}");
        }

        /// <summary>
        /// Loading: pre-loads textures on background threads while showing a progress bar,
        /// then transitions to StartMenu with assets already available.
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

        /// <summary>
        /// Start Menu: product name header, subtitle, five buttons (Resume, New Game, Load,
        /// Settings, Exit). The home-body globe rotates on the right via MenuBackdrop.
        /// Reached after LoadingScene completes and textures are warm.
        /// </summary>
        private static void BuildStartMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = Path.Combine(ScenesDir, "StartMenu.unity");

            EnsureEventSystem();

            var serviceGo = new GameObject("ContentRootService");
            serviceGo.AddComponent<ContentRootService>();

            var backdropGo = new GameObject("MenuBackdrop");
            var backdrop = backdropGo.AddComponent<MenuBackdrop>();

            // State the framing and lighting EXPLICITLY, for the same reason BuildWorldScene states
            // the navball's two fields (see its remarks). AddComponent serialises whatever the field
            // initialisers happen to be at the moment the component is added, and from then on the
            // SCENE's copy is authoritative — correcting a default in the source does nothing to a
            // scene that already exists. These values were tuned against a real capture of the menu
            // (globe filling the right side, bleeding off the right and bottom edges, terminator on
            // the upper-left limb); writing them here means a rebuilt scene adopts them on purpose
            // rather than inheriting whatever was current when it was first generated.
            var backdropFields = new UnityEditor.SerializedObject(backdrop);
            backdropFields.FindProperty("scale").floatValue = 7f;
            backdropFields.FindProperty("rotationRateDegPerSec").floatValue = 1f;
            backdropFields.FindProperty("axialTiltDegrees").floatValue = 15f;
            backdropFields.FindProperty("offset").vector3Value = new Vector3(2.9f, -1.5f, 0f);
            backdropFields.FindProperty("keyLightIntensity").floatValue = 2.7f;
            backdropFields.FindProperty("keyLightYawDegrees").floatValue = 230f;
            backdropFields.FindProperty("keyLightPitchDegrees").floatValue = -8f;
            backdropFields.FindProperty("fillLightIntensity").floatValue = 0.2f;
            backdropFields.FindProperty("ambientLevel").floatValue = 0.07f;
            backdropFields.FindProperty("saturation").floatValue = 1.1f;
            backdropFields.FindProperty("contrast").floatValue = 1.16f;
            backdropFields.FindProperty("albedoTint").colorValue = new Color(0.80f, 0.85f, 0.92f, 1f);
            backdropFields.ApplyModifiedPropertiesWithoutUndo();

            var menuGo = new GameObject("StartMenuUI");
            menuGo.AddComponent<StartMenuUI>();

            var settingsGo = new GameObject("SettingsUI");
            settingsGo.AddComponent<SettingsUI>();

            // Plan 032a: the start menu's Settings button opens this pane, not SettingsUI above.
            // StartMenuUI creates one at runtime if the scene predates this line, so a rebuild is
            // not required for the button to work — but a regenerated scene should carry it.
            var settingsPaneGo = new GameObject("SettingsPaneUI");
            settingsPaneGo.AddComponent<SettingsPaneUI>();

            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[Periapsis] Created StartMenu scene: {path}");
        }

        private static void UpdateBuildSettings()
        {
            var buildScenes = new[]
            {
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PathPicker.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "LoadingScene.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "StartMenu.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "WorldScene.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PartsViewer.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "VesselEditorVAB.unity"), true),
                new EditorBuildSettingsScene(Path.Combine(ScenesDir, "VesselEditorSPH.unity"), true),
            };

            EditorBuildSettings.scenes = buildScenes;
            Debug.Log("[Periapsis] Build settings updated: PathPicker → LoadingScene → StartMenu → WorldScene → PartsViewer → VesselEditorVAB → VesselEditorSPH");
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
    /// After every domain reload, Play starts in LoadingScene when WorldScene or StartMenu is the
    /// active scene (otherwise a script compile while either is focused keeps you there). This ensures
    /// the backdrop's textures are warm before the menu loads. Other scenes (PartsViewer, etc.)
    /// play directly.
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

            // Only force LoadingScene when WorldScene or StartMenu is active — let other scenes
            // (like PartsViewer) play directly.
            if (activeSceneName != "WorldScene" && activeSceneName != "StartMenu")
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
