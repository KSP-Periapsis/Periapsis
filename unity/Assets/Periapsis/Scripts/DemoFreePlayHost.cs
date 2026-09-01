// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Bootstrap MonoBehaviour: creates a demo free-play session, steps the sim
    /// each frame, and drives placeholder transforms via the presentation adapter.
    /// Attach to an empty GameObject in WorldScene.
    ///
    /// Also ensures the required services (<see cref="ContentRootService"/> and
    /// <see cref="PartRegistry"/>) exist and are wired up, so the scene does not
    /// need manual GameObject setup for textured-part loading.
    ///
    /// When a reference install is configured, builds a stock body catalogue from
    /// the install's scene data (docs/15) and uses real orbital elements instead of
    /// the 3-body demo config.
    /// </summary>
    public class DemoFreePlayHost : MonoBehaviour
    {
        // #region 022a Deferred spawn — space center entry support
        // Fields populated from EditorLaunchHandoff at Start().
        private WorldEntryIntent _entryIntent;
        private bool _kscAnchorPlaced;
        private int _kscAnchorAttempts;
        private bool _vesselSpawned;
        private Periapsis.Data.Parts.PartCatalogue _partCatalogue;
        private IReadOnlyDictionary<string, double> _resourceDensities;
        // #endregion

        // #region 022a KSC hub visual anchor — persists for 022b+ to add building meshes
        /// <summary>
        /// Empty GameObject placed on the Kerbin surface at the launch pad, parented under
        /// the body mesh. Children added here (buildings, markers, text labels) ride the
        /// body rotation natively without frame-to-frame jitter from display-space math.
        /// </summary>
        [Header("Hub")]
        [SerializeField]
        private GameObject kscAnchor;

        /// <summary>The root transform used for all Surface Center structures.</summary>
        public Transform KscTransform
        {
            get
            {
                // Serialized "None" is a Unity fake-null: C# `?.` still dereferences it and
                // throws UnassignedReferenceException. Use Unity's overloaded `==`.
                if (kscAnchor == null)
                    return null;
                return kscAnchor.transform;
            }
        }
        // #endregion

        [Header("Sim")]
        [Tooltip("Fixed time step for the sim (seconds).")]
        public double simDt = 1.0;

        [Tooltip("Max sim steps per frame (prevents spiral of death).")]
        public int maxStepsPerFrame = 10;

        [Tooltip("1 = real-time. 1–5× may run physics; 10–1000× is on-rails Kepler only.")]
        public float timeScale = 1f;

        [Tooltip("Throttle ramp per second (Shift / Ctrl).")]
        public float throttleRampPerSecond = 1f;

        [Tooltip("Pitch / yaw / roll rate while a key is held, degrees per second.")]
        public float attitudeRateDegrees = 45f;

        [Header("Demo")]
        [Tooltip("Body id for the primary orbit (default 5 = the home body in stock, 2 = demo planet).")]
        public int bodyId = DefaultBodyId;

        [Tooltip("Altitude above surface in metres.")]
        public double altitudeMetres = DemoFreePlaySession.DefaultAltitudeMetres;

        [Tooltip("Load real part models for the vessel (PartVesselRenderer) instead of a " +
                 "plain placeholder cube (PlaceholderRenderer).")]
        public bool loadRealParts = true;

        [Header("Craft")]
        [Tooltip("Craft file path relative to install root (e.g. saves/default/Ships/VAB/MyRocket.craft). Empty = probe fallback.")]
        [SerializeField]
        private string craftPath = "saves/test/Ships/VAB/demo.craft";

        [Tooltip("Start parked on the launch pad instead of in a circular orbit.")]
        public bool spawnOnPad = true;

        /// <summary>Default body id: 5 for stock (the home body), 2 for demo.</summary>
        public static int DefaultBodyId => 5;

        /// <summary>Craft file path relative to install root. Empty = demo craft.</summary>
        public string CraftPath => craftPath;

        public DemoFreePlaySession Session { get; private set; }
        public RenderFrameSnapshot LastFrame { get; private set; }

        /// <summary>Stock body catalogue, built from install when available.</summary>
        public BodyCatalogue? StockBodies { get; private set; }

        void Start()
        {
            EnsureServices();
            EnsureRenderer();

            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService?.Roots?.InstallRoot == null)
            {
                Debug.LogError("[Periapsis] No KSP install root configured. " +
                               "Set the install path in SettingsUI or PathPicker.");
                return;
            }

            // Make install root visible to DemoFreePlaySession physics config loader.
            System.Environment.SetEnvironmentVariable("PERIAPSIS_KSP_INSTALL", contentService.Roots.InstallRoot);

            // #region 022a Consume world-entry intent
            _entryIntent = EditorLaunchHandoff.ConsumePendingRequest();
            var isSpaceCenter = _entryIntent.Mode == WorldMode.SpaceCenter;
            // #endregion

            // Build stock body catalogue from install (required)
            string stockConfigText;
            try
            {
                var kspDataDir = System.IO.Path.Combine(contentService.Roots.InstallRoot, "KSP_x64_Data");
                StockBodies = BodyCatalogue.BuildFromInstall(kspDataDir);
                // Pass kspDataDir: without it Generate emits only atmTop (the space/camera line)
                // and no pressure/molar-mass/temperature keys, so BodyCatalogueConfig builds ZERO
                // AtmosphereSources and every physics step runs with atmosphere: null — no drag,
                // no lift, no aerodynamic torque anywhere in the game.
                stockConfigText = StockBodyConfigGenerator.Generate(StockBodies, kspDataDir);
                Debug.Log($"[Periapsis] Stock body catalogue: {StockBodies.Count} bodies loaded from install");

                int bodiesWithOrbits = 0;
                foreach (var body in StockBodies.AllBodies)
                {
                    if (body.Orbit != null)
                    {
                        bodiesWithOrbits++;
                        Debug.Log($"[Periapsis] {body.Name}: sma={body.Orbit.SemiMajorAxisMetres:E4}m");
                    }
                    else
                    {
                        Debug.Log($"[Periapsis] {body.Name}: NO ORBIT DATA");
                    }
                }
                Debug.Log($"[Periapsis] Bodies with orbital data: {bodiesWithOrbits}/{StockBodies.Count}");

                if (bodyId == 2)
                    bodyId = DefaultBodyId;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] Failed to load stock bodies: {ex.Message}");
                return;
            }

            BodyHeightMapLoader.EnsureCatalog(contentService.Roots.InstallRoot);

            // Resolve craft path. ConsumePendingRequest already ate the handoff — do not
            // call ConsumePendingCraftPath() again (that was dropping editor Launch onto
            // the inspector demo.craft / probe). Absolute paths (launch.craft in
            // persistentDataPath) must not be prefixed with the install root.
            string resolvedCraftPath = null;
            if (!isSpaceCenter)
            {
                var pending = _entryIntent.HasCraft ? _entryIntent.CraftPath : craftPath;
                resolvedCraftPath = ResolveExistingCraftPath(pending, contentService.Roots.InstallRoot);
            }

            Periapsis.Data.Parts.PartCatalogue partCatalogue = null;
            var gameDataForParts = System.IO.Path.Combine(contentService.Roots.InstallRoot, "GameData");
            if (System.IO.Directory.Exists(gameDataForParts))
            {
                var (catalogue, errors) = Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataForParts);
                partCatalogue = catalogue;
                _partCatalogue = catalogue;
                Debug.Log($"[Periapsis] Part catalogue: {catalogue.Parts.Count} parts from GameData");
                if (errors.Count > 0)
                    Debug.LogWarning($"[Periapsis] Part catalogue errors: {errors.Count} files failed to parse");
            }
            else
            {
                Debug.LogWarning($"[Periapsis] GameData not found at {gameDataForParts}");
            }

            // Scan GameData for RESOURCE_DEFINITION nodes (stock densities in tonnes/unit,
            // ×1000 → kg/unit for the sim).
            IReadOnlyDictionary<string, double>? stockResourceDensities = null;
            {
                var gameDataPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "GameData");
                if (System.IO.Directory.Exists(gameDataPath))
                {
                    stockResourceDensities = Periapsis.Sim.Config.ResourceDefinitionConfig
                        .DensitiesFromDirectory(gameDataPath, tonnesPerUnit: 1000.0);
                    _resourceDensities = stockResourceDensities;
                    Debug.Log($"[Periapsis] Resource densities: {stockResourceDensities.Count} resources from GameData");
                }
            }

            // Physics.cfg lives in the install root (not GameData). Attitude dynamics needs it, so
            // load it here and hand it to the session explicitly rather than relying on the
            // environment variable — a failure to find it is worth a warning, not silence.
            Periapsis.Data.Physics.PhysicsConfig physicsConfig = null;
            var physicsCfgPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "Physics.cfg");
            try
            {
                physicsConfig = Periapsis.Data.Physics.PhysicsConfig.ParseFile(physicsCfgPath);
                Debug.Log($"[Periapsis] Physics.cfg loaded from {physicsCfgPath}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Physics.cfg not loaded from {physicsCfgPath} " +
                                 $"({ex.GetType().Name}: {ex.Message}) — attitude dynamics will be " +
                                 "disabled and rotation falls back to the kinematic path.");
            }

            // Drag cubes live in PartDatabase.cfg in the install root, not in the part .cfg files
            // (only 33 of 358 stock parts carry an inline DRAG_CUBE node).
            Periapsis.Data.Parts.DragCubeSet dragCubes = null;
            var partDbPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "PartDatabase.cfg");
            try
            {
                dragCubes = Periapsis.Data.Parts.DragCubeSet.ParseFile(partDbPath);
                Debug.Log($"[Periapsis] Drag cubes: {dragCubes.Parts.Count} parts from {partDbPath}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] PartDatabase.cfg not loaded from {partDbPath} " +
                                 $"({ex.GetType().Name}: {ex.Message}) — most parts will have no drag data.");
            }

            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres,
                bodiesConfigText: stockConfigText,
                spawnOnPad: spawnOnPad,
                elevationSampler: BodyHeightMapLoader.GetElevationSampler(),
                externalCraftPath: isSpaceCenter ? null : resolvedCraftPath,
                externalPartCatalogue: partCatalogue,
                externalResourceDensities: stockResourceDensities,
                physicsConfig: physicsConfig,
                dragCubes: dragCubes,
                suppressProbeFallback: isSpaceCenter);
            Session.UnlimitedPropellant = true;
            Debug.Log($"[Periapsis] Session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}, bodies={Session.BodiesSource}");

            // #region 022a Track whether a vessel was actually spawned
            _vesselSpawned = Session.VesselCount > 0;
            WorldState.CurrentMode = isSpaceCenter ? WorldMode.SpaceCenter : WorldMode.Flight;
            // #endregion

            // Diagnostic: log craft mass/thrust/TWR to verify unit conversions
            if (Session.VesselCount > 0)
            {
                var inv = Session.PrimaryInventory;
                var thrust = Session.ThrustForceNewtons;
                var twr = Session.InitialTWR;
                var dryMass = inv?.DryMass ?? 0;
                var totalMass = inv?.TotalMass ?? 0;
                Debug.Log($"[Periapsis] Craft diag: dryMass={dryMass:F2}kg totalMass={totalMass:F2}kg " +
                          $"thrust={thrust:F1}N TWR={twr:F4} tanks={inv?.Tanks?.Count ?? 0}");
                if (inv != null)
                {
                    foreach (var tank in inv.Tanks)
                        Debug.Log($"[Periapsis]   tank: {tank.Definition.Name} amount={tank.Amount:F1} " +
                                  $"density={tank.Definition.Density:F4} mass={tank.ContentsMass:F2}kg");
                }
            }

            // #region 022a Only auto-focus when a vessel exists (Space Center has none).
            // Auto-focus the primary vessel so the camera starts on the craft,
            // not the Sun (SolarSystemCamera defaults to _lastBodyId = 1).
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null && Session.VesselCount > 0)
            {
                if (Session.SpawnedOnPad)
                {
                    solarCam.orbitMetres = SolarSystemCamera.PadLaunchOrbitMetres;
                    solarCam.distance = (float)SolarSystemCamera.PadLaunchOrbitMetres;
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
                }
                else
                {
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                }
                Debug.Log($"[Periapsis] WorldScale.Factor = {WorldScale.Factor}");
            }
            else if (isSpaceCenter)
            {
                // Booting straight into the hub. There is no vessel to focus, and an
                // unconfigured camera does not stay put — it falls through to the body branch
                // of UpdateOrigin with _lastBodyId = 1, the Sun, whose inertial position is
                // exactly (0,0,0). Hub mode must be entered HERE and not left to the Update
                // toggle, which cannot fire on this path: CurrentMode is already SpaceCenter
                // by the time Update first runs, so the toggle's own guard rejects it.
                EnterSpaceCenterMode();
            }
            // #endregion
        }

        /// <summary>
        /// Ensure ContentRootService and PartRegistry exist in the scene and
        /// wire the GameData path from the content roots into the registry.
        /// Both services are DontDestroyOnLoad singletons, so creating them
        /// here is safe even if another scene already spawned them.
        /// </summary>
        private void EnsureServices()
        {
            // ContentRootService
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService == null)
            {
                var go = new GameObject("ContentRootService");
                contentService = go.AddComponent<ContentRootService>();
                Debug.Log("[Periapsis] Created ContentRootService");
            }

            // Ensure ContentRootService has loaded its settings (Start() may not have run yet)
            if (contentService.Roots == null)
            {
                contentService.Reload();
            }

            // PartRegistry
            var registry = FindFirstObjectByType<PartRegistry>();
            if (registry == null)
            {
                var go = new GameObject("PartRegistry");
                registry = go.AddComponent<PartRegistry>();
                Debug.Log("[Periapsis] Created PartRegistry");
            }

            // Wire GameData path from content roots → registry
            if (contentService.Roots != null)
            {
                var installRoot = contentService.Roots.InstallRoot;
                if (!string.IsNullOrEmpty(installRoot))
                {
                    var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
                    registry.SetGameDataPath(gameDataPath);
                    Debug.Log($"[Periapsis] WorldScene: GameData path = {gameDataPath}");
                }
                else
                {
                    Debug.LogWarning("[Periapsis] WorldScene: No install path configured. " +
                                     "Use PathPicker or SettingsUI to set one.");
                }
            }
        }

        /// <summary>
        /// Ensure a vessel renderer (real parts or placeholder, per <see cref="loadRealParts"/>),
        /// BodyRenderer, OrbitLineRenderer, and SolarSystemCamera exist.
        /// </summary>
        private void EnsureRenderer()
        {
            if (loadRealParts)
            {
                if (GetComponent<PartVesselRenderer>() == null)
                {
                    gameObject.AddComponent<PartVesselRenderer>();
                    Debug.Log("[Periapsis] Added PartVesselRenderer");
                }
            }
            else if (GetComponent<PlaceholderRenderer>() == null)
            {
                gameObject.AddComponent<PlaceholderRenderer>();
                Debug.Log("[Periapsis] Added PlaceholderRenderer (loadRealParts is off)");
            }

            var bodyRenderer = GetComponent<BodyRenderer>();
            if (bodyRenderer == null)
            {
                gameObject.AddComponent<BodyRenderer>();
                Debug.Log("[Periapsis] Added BodyRenderer");
            }

            var orbitRenderer = GetComponent<OrbitLineRenderer>();
            if (orbitRenderer == null)
            {
                gameObject.AddComponent<OrbitLineRenderer>();
                Debug.Log("[Periapsis] Added OrbitLineRenderer");
            }

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam == null)
            {
                gameObject.AddComponent<SolarSystemCamera>();
                Debug.Log("[Periapsis] Added SolarSystemCamera");
            }

            // Surface mode (plan 007) — the G-key toggle that swaps the solar-system view for a
            // walking character on a body's terrain. SceneBuilder declares this at scene-build time
            // too; this is the same belt-and-braces the four components above already have, so the
            // toggle still works in a scene that has not been rebuilt since plan 007 landed.
            var surfaceMode = GetComponent<SurfaceModeController>();
            if (surfaceMode == null)
            {
                gameObject.AddComponent<SurfaceModeController>();
                Debug.Log("[Periapsis] Added SurfaceModeController");
            }

            if (GetComponent<LaunchPad>() == null)
            {
                gameObject.AddComponent<LaunchPad>();
                Debug.Log("[Periapsis] Added LaunchPad");
            }

            // Space Center site (plan 022b) — terrain and structures under the KSC anchor.
            if (GetComponent<SpaceCenterController>() == null)
            {
                gameObject.AddComponent<SpaceCenterController>();
                Debug.Log("[Periapsis] Added SpaceCenterController");
            }

            if (GetComponent<SpaceCenterUI>() == null)
            {
                gameObject.AddComponent<SpaceCenterUI>();
                Debug.Log("[Periapsis] Added SpaceCenterUI");
            }

            // Disable old CameraFollow if present (replaced by SolarSystemCamera).
            var oldCam = GetComponent<CameraFollow>();
            if (oldCam != null)
            {
                oldCam.enabled = false;
                Debug.Log("[Periapsis] Disabled CameraFollow (replaced by SolarSystemCamera)");
            }
        }

        void Update()
        {
            // Anchor placement needs BodyRenderer's body transform, which does not exist yet
            // when Start() enters hub mode. Retry until it does.
            TryPlaceKscAnchorIfPending();

            if (Session == null) return;

            var solarCam = GetComponent<SolarSystemCamera>();

            // Frozen hub: do not step (a leftover physics vessel can have UT ahead of
            // the world clock and AdvanceRails throws). Still publish a frame so
            // BodyRenderer is not stuck on a stale flight origin — that is the
            // "KSC visible, planet missing" return path.
            if (Session.Frozen)
            {
                DisplayScale.ClearInterpolation();
                if (solarCam != null)
                    solarCam.ApplyHubOrigin();
                var hubOrigin = solarCam != null
                    ? solarCam.CameraOriginInertial
                    : (Periapsis.Sim.Math.Vec3?)null;
                LastFrame = Session.CaptureFrame(hubOrigin);
                return;
            }

            // Capture pre-step UT + body/vessel inertial positions for interpolation.
            // Doubles, not float32: solar-system metres (~1e10) lose kilometres in a float.
            var prevUt = Session.UniversalTime;
            var prevBodies = SnapshotBodyPositions(Session);
            var prevVessels = SnapshotVesselInertial(Session);

            HandleWarpKeys();
            ApplyFlightInput(solarCam);

            // deltaTime is already frame-rate independent. Advance sim by real elapsed time.
            try
            {
                Session.Step(Time.deltaTime * timeScale, timeScale);
            }
            catch (System.ArgumentOutOfRangeException ex)
            {
                Debug.LogWarning("[Periapsis] Session.Step skipped this frame: " + ex.Message);
            }
            var stepDt = Session.UniversalTime - prevUt;

            var currVessels = SnapshotVesselInertial(Session);

            // Pin InterpolatedOrigin to the focused entity from the SAME mixed snapshot.
            // Craft focus must not use LodFocusBodyId (that stacked the craft on Kerbin).
            // It also must not fall back to last LateUpdate's CameraOriginInertial — that
            // is one step behind, so the craft sat at (current − previous) while the
            // camera looked at Unity 0. Zoomed in, that is a visible jump even at 1×.
            // Hub mode pins the render origin to the PAD (see SolarSystemCamera.UpdateOrigin),
            // and the sim is frozen, so there is nothing to interpolate. Pinning interpolation
            // to a focus body here is actively harmful: LodFocusBodyId is the pad BODY, so
            // InterpolatedOrigin would become that body's CENTRE, and the `origin` fallback
            // below prefers InterpolatedOrigin — silently discarding the pad origin and
            // re-centring the scene on the planet's core. At Factor 1 that leaves the ground a
            // full body radius (600 km) from the origin, which renders as empty space with the
            // planet visible only in the Scene view.
            var hubMode = solarCam != null && solarCam.HubMode;
            var interpBodyId = (!hubMode && solarCam != null && !solarCam.HasCraftFocus)
                ? solarCam.LodFocusBodyId
                : -1;
            var interpVessel = (!hubMode && solarCam != null && solarCam.HasCraftFocus)
                ? solarCam.focusVesselIndex
                : -1;
            DisplayScale.InitInterpolation(prevUt, Session.UniversalTime, stepDt,
                prevBodies,
                Session.World.BodyPositions,
                interpBodyId,
                prevVessels,
                currVessels,
                interpVessel);

            // Capture after interpolation so LastFrame shares InterpolatedOrigin.
            var origin = DisplayScale.InterpolatedOrigin
                ?? (solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null);
            LastFrame = Session.CaptureFrame(origin);
        }

        static Dictionary<int, Periapsis.Sim.Math.Vec3> SnapshotBodyPositions(DemoFreePlaySession session)
        {
            var src = session.World.BodyPositions;
            var copy = new Dictionary<int, Periapsis.Sim.Math.Vec3>(src.Count);
            foreach (var kv in src)
                copy[kv.Key] = kv.Value;
            return copy;
        }

        static Dictionary<int, Periapsis.Sim.Math.Vec3> SnapshotVesselInertial(DemoFreePlaySession session)
        {
            var world = session.World;
            var copy = new Dictionary<int, Periapsis.Sim.Math.Vec3>(world.Vessels.Count);
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                copy[i] = SimPresentationAdapter.VesselInertialPosition(
                    world, world.Vessels[i].Vessel);
            }
            return copy;
        }

        /// <summary>
        /// Plan 010 S7: original-game default flight keys, only while a craft is focused.
        /// Session primary is vessel 0 — burns apply only when that craft is focused.
        /// </summary>
        private void ApplyFlightInput(SolarSystemCamera solarCam)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || Session == null) return;

            var canBurn = solarCam != null && solarCam.focusVesselIndex == DemoFreePlaySession.PrimaryVesselIndex;
            var prev = Session.CurrentControls;
            if (!canBurn)
            {
                Session.SetControls(new FlightControls(0, prev.Attitude));
                return;
            }

            var throttle = prev.Throttle;
            var dt = Time.deltaTime;
            if (keyboard.leftShiftKey.isPressed)
                throttle += throttleRampPerSecond * dt;
            if (keyboard.leftCtrlKey.isPressed)
                throttle -= throttleRampPerSecond * dt;
            if (keyboard.zKey.wasPressedThisFrame)
                throttle = 1;
            if (keyboard.xKey.wasPressedThisFrame)
                throttle = 0;
            if (throttle < 0) throttle = 0;
            if (throttle > 1) throttle = 1;

            var rate = attitudeRateDegrees * Mathf.Deg2Rad;
            // W = nose down (positive pitch about +right), S = nose up.
            var pitch = 0.0;
            if (keyboard.wKey.isPressed) pitch += rate;
            if (keyboard.sKey.isPressed) pitch -= rate;
            var yaw = 0.0;
            if (keyboard.dKey.isPressed) yaw += rate;
            if (keyboard.aKey.isPressed) yaw -= rate;
            var roll = 0.0;
            if (keyboard.eKey.isPressed) roll += rate;
            if (keyboard.qKey.isPressed) roll -= rate;

            // R toggles RCS, T toggles stability assist — both mirroring the original's bindings,
            // and both off at spawn. Without SAS the wheels only act on axes you are commanding, so
            // a craft holds whatever rotation it has and an aerodynamic flip is free to build.
            if (keyboard.rKey.wasPressedThisFrame)
            {
                var enabled = Session.ToggleRcs();
                Debug.Log($"[Periapsis] RCS {(enabled ? "enabled" : "disabled")}");
            }

            if (keyboard.tKey.wasPressedThisFrame)
            {
                var enabled = Session.ToggleStabilityAssist();
                Debug.Log($"[Periapsis] Stability assist {(enabled ? "enabled" : "disabled")}");
            }

            Session.SetControls(new FlightControls(
                throttle,
                prev.Attitude,
                pitch,
                yaw,
                roll,
                StageRequested: keyboard.spaceKey.wasPressedThisFrame));
        }

        /// <summary>
        /// Original-game warp keys: . faster, , slower, / reset.
        /// Ladder is <see cref="TimeWarp.Steps"/> (1–5 physics, 10–1000 rails).
        /// Independent of craft focus.
        /// </summary>
        private void HandleWarpKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            var up = Pressed(keyboard, Key.Period) || Pressed(keyboard, Key.NumpadPeriod);
            var down = Pressed(keyboard, Key.Comma);
            var reset = Pressed(keyboard, Key.Slash) || Pressed(keyboard, Key.NumpadDivide);
            if (!up && !down && !reset) return;

            if (reset)
            {
                timeScale = 1f;
                return;
            }

            var i = TimeWarp.StepIndex(timeScale);
            if (up)
                i = Mathf.Min(TimeWarp.Steps.Length - 1, i + 1);
            if (down)
                i = Mathf.Max(0, i - 1);
            timeScale = (float)TimeWarp.Steps[i];
        }

        static bool Pressed(Keyboard keyboard, Key key)
        {
            var control = keyboard[key];
            return control != null && control.wasPressedThisFrame;
        }

        // #region 022a Deferred spawn entry points — stubs for later parts

        /// <summary>
        /// Spawn a craft from an absolute path onto the launch pad and switch the world
        /// into Flight mode. Called by <c>022c</c> (InteractiveMarkers — when the player
        /// clicks the pad marker from the hub). Reuses the existing CraftSpawn path via
        /// <see cref="Session"/> internals — do not duplicate the craft-loading logic here.
        /// </summary>
        public void SpawnVesselFromPath(string absoluteCraftPath)
        {
            if (string.IsNullOrEmpty(absoluteCraftPath))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: empty craft path");
                return;
            }

            var path = ResolveExistingCraftPath(absoluteCraftPath, null);
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: craft not found: " + absoluteCraftPath);
                return;
            }

            if (Session == null)
                return;

            if (_partCatalogue == null)
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: no part catalogue — cannot load craft");
                return;
            }

            if (!Session.TrySpawnCraftOnPad(path, _partCatalogue, _resourceDensities))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: CraftSpawn.ToSurface failed for " + path);
                return;
            }

            _vesselSpawned = true;
            Debug.Log($"[Periapsis] Spawned craft from {path} ({Session.VesselCount} vessel(s))");
            LeaveSpaceCenterForFlight();

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.orbitMetres = SolarSystemCamera.PadLaunchOrbitMetres;
                solarCam.distance = (float)SolarSystemCamera.PadLaunchOrbitMetres;
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
            }
        }

        /// <summary>
        /// Editor handoff writes an absolute path under persistentDataPath; the inspector
        /// default is relative to the install root. Do not Combine an already-rooted path.
        /// </summary>
        private static string ResolveExistingCraftPath(string path, string installRoot)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            if (path.EndsWith(".sfs", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning($"[Periapsis] Craft path '{path}' is a .sfs file, ignoring");
                return null;
            }

            if (System.IO.Path.IsPathRooted(path) && System.IO.File.Exists(path))
                return path;

            if (!string.IsNullOrEmpty(installRoot))
            {
                var combined = System.IO.Path.Combine(installRoot, path);
                if (System.IO.File.Exists(combined))
                    return combined;
                Debug.LogWarning("[Periapsis] Craft file not found: " + combined);
            }
            else
            {
                Debug.LogWarning("[Periapsis] Craft file not found: " + path);
            }

            return null;
        }

        /// <summary>
        /// Drop hub camera, unfreeze the session, and hand control back to the solar
        /// camera. Called from the pad-click path; does not spawn a vessel.
        /// </summary>
        public void LeaveSpaceCenterForFlight()
        {
            WorldState.CurrentMode = WorldMode.Flight;
            if (Session != null)
            {
                Session.Frozen = false;
                Session.SpawnedOnPad = true;
            }

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.HubMode = false;
                solarCam.CancelMapViewForFlight();
            }

            var site = GetComponent<SpaceCenterController>();
            if (site != null)
                site.SetFlightMode();

            if (kscAnchor != null)
            {
                var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
                if (hubOrbit != null)
                    hubOrbit.enabled = false;
            }

            Debug.Log("[Periapsis] Left Space Center hub mode for Flight");
        }

        /// <summary>
        /// Tear down the currently focused vessel (and any remaining vessels) and switch
        /// the world back to Space Center mode. Called by <c>022d</c> (HubRoundTrips —
        /// Return-to-Hub button on the navball / pause menu while in Flight mode).
        /// Reuses whatever teardown path the session provides — do not duplicate it here.
        /// </summary>
        public void TearDownVesselAndReturnToHub()
        {
            if (Session == null)
                return;

            // Freeze first so Host.Update cannot AdvanceRails a physics vessel whose UT
            // is ahead of the world clock (that throw skipped CaptureFrame and left
            // BodyRenderer on a stale origin).
            Session.Frozen = true;
            Session.SpawnedOnPad = false;
            _vesselSpawned = false;
            DisplayScale.ClearInterpolation();

            while (Session.VesselCount > 0)
                Session.World.RemoveVessel(Session.VesselCount - 1);

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
                solarCam.ClearFocus();

            EnterSpaceCenterMode();
            Debug.Log("[Periapsis] Torn down vessel and returned to Space Center");
        }

        /// <summary>
        /// Put world state and the camera into Space Center hub mode. Idempotent, and
        /// deliberately keyed off <see cref="SolarSystemCamera.HubMode"/> rather than
        /// <see cref="WorldState.CurrentMode"/>: the two answer different questions — "which mode
        /// is the game in" versus "has the camera actually been configured for it" — and
        /// conflating them is what left the camera parked on the Sun when booting into the hub.
        /// Does not remove vessels; the caller decides whether a craft needs tearing down.
        /// </summary>
        private void EnterSpaceCenterMode()
        {
            WorldState.CurrentMode = WorldMode.SpaceCenter;
            _vesselSpawned = false;

            // Freeze sim (no body propagation jitter).
            Session.Frozen = true;

            // Position the KSC hub anchor on the Kerbin mesh at PadBodyFixedPosition.
            // This call is EXPECTED to fail when EnterSpaceCenterMode runs from Start():
            // BodyRenderer creates the body transforms in its own LateUpdate (execution order
            // -10), and no LateUpdate has run yet at Start() time, so there is no body mesh to
            // parent to. It is retried from Update until it takes — see
            // TryPlaceKscAnchorIfPending. Until it succeeds the anchor has identity rotation,
            // whose "up" is world +Y, which is why HubCameraOrbit is deliberately NOT
            // initialised here: pointing it at an unplaced anchor is what pinned camera-up to
            // world +Y regardless of the site's latitude.
            TryPlaceKscAnchorIfPending();

            // Configure SolarSystemCamera for hub: seed focus body, point look-at target
            // at the KSC anchor, and lock factor at full-metre scale. When pressing 'M'
            // for map view while still in Space Center, the camera will frame KSC instead
            ///  of the raw body center — improving over pre-022a behaviour where map always
            ///  centered on the geometric origin.
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.ApplyHubOrigin();
                // 100 m above the pad — default hub framing (same as HubCameraOrbit).
                solarCam.distance = HubCameraOrbit.DefaultDistance;
                solarCam.orbitMetres = HubCameraOrbit.DefaultDistance;
                solarCam.pitch = 15f;       // slightly elevated angle looking down toward pad
                solarCam.yaw = 0f;          // default azimuth — hub orbit changes this via mouse
            }

            // Publish a pad-origin frame now so BodyRenderer does not spend a frame
            // at solar-system metres × Factor 1 (home body at 1.36e10, no visible globe).
            LastFrame = Session.CaptureFrame(
                solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null);

            // Same-scene return (flight → hub) disables HubCameraOrbit on the way out.
            // If the anchor is already placed, TryPlaceKscAnchorIfPending is a no-op and
            // would leave the orbit camera off — re-enable it here.
            if (kscAnchor != null)
            {
                var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
                if (hubOrbit == null && _kscAnchorPlaced)
                    hubOrbit = kscAnchor.AddComponent<HubCameraOrbit>();
                if (hubOrbit != null)
                {
                    hubOrbit.enabled = true;
                    hubOrbit.Initialize(kscAnchor.transform);
                }
            }

            Debug.Log("[Periapsis] Entered Space Center hub mode");
        }

        /// <summary>
        /// Place the KSC anchor, and wire the orbit camera to it, as soon as the body mesh
        /// exists. Safe and cheap to call every frame; does nothing once placement has
        /// succeeded. Exists because anchor placement depends on <see cref="BodyRenderer"/>
        /// having already built the body transform, which cannot be true during
        /// <see cref="Start"/>.
        /// </summary>
        private void TryPlaceKscAnchorIfPending()
        {
            if (_kscAnchorPlaced || Session == null)
                return;
            // Site is needed in Flight too (editor Launch / pad launch) so the
            // buildings exist around the craft. Hub camera is hub-only.
            var needSite = WorldState.CurrentMode == WorldMode.SpaceCenter || Session.SpawnedOnPad;
            if (!needSite)
                return;

            _kscAnchorAttempts++;
            if (!PlaceKscAnchor())
            {
                // ~2 seconds at 60 fps. Retrying forever in silence would hide a real failure
                // (body never rendered, bad pad body id) behind a camera that merely looks odd.
                if (_kscAnchorAttempts == 120)
                    Debug.LogWarning("[Periapsis] KSC anchor still unplaced after 120 frames — " +
                                     $"body {Session.PadBodyId} is not being rendered. Hub camera " +
                                     "orientation will stay at world +Y until it is.");
                return;
            }

            _kscAnchorPlaced = true;

            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
                return;

            // HubCameraOrbit drives Camera.main.transform directly in LateUpdate, reading the
            // anchor's surface frame. Wire it only now that that frame is real.
            var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
            if (hubOrbit == null)
                hubOrbit = kscAnchor.AddComponent<HubCameraOrbit>();
            hubOrbit.Initialize(kscAnchor.transform);
            hubOrbit.enabled = true;
        }

        /// <summary>
        /// Parent <see cref="kscAnchor"/> under the body mesh so it rotates natively
        /// with Kerbin and never jitters from display-space recomputation. Called once when
        /// entering hub mode (boot or toggle). If no anchor was provided in the inspector,
        /// creates one automatically.
        /// </summary>
        private bool PlaceKscAnchor()
        {
            if (kscAnchor == null)
                kscAnchor = new GameObject("KSC");
            kscAnchor.hideFlags = HideFlags.DontSave;

            // Find the body transform on the host's BodyRenderer.
            var bodyRenderer = GetComponent<BodyRenderer>();
            if (bodyRenderer == null || !bodyRenderer.TryGetBodyTransform(Session.PadBodyId, out var bodyT))
            {
                // Not an error on early frames — the caller retries. See
                // TryPlaceKscAnchorIfPending for the escalation if it never succeeds.
                return false;
            }

            // Convert PadBodyFixedPosition to the body-mesh local coordinate system, then set parent.
            var padPos = Session.PadBodyFixedPosition;

            // World.Bodies is an IReadOnlyList, NOT keyed by body id — Bodies[PadBodyId] indexes
            // by POSITION and silently returns the wrong body. It returned a 200 km body for a
            // pad body of 600 km, so BodyFixedToMeshLocal's 0.5 * (magnitude / radius) came out
            // at 1.5 instead of 0.5 and the anchor landed at 3x the body radius — the camera
            // ended up 1,200 km above the ground with a 20 km far clip, i.e. looking at nothing.
            // Search by id, which is what LaunchPad and TryPlaceOnSessionPad already do.
            double padBodyRadius = 0;
            foreach (var b in Session.World.Bodies)
            {
                if (b.Id != Session.PadBodyId) continue;
                padBodyRadius = b.EquatorialRadius ?? 0;
                break;
            }
            if (padBodyRadius <= 0)
            {
                Debug.LogWarning($"[Periapsis] PlaceKscAnchor: body {Session.PadBodyId} has no " +
                                 "equatorial radius — cannot place the anchor.");
                return false;
            }

            var localPos = BodyRenderer.BodyFixedToMeshLocal(padPos, padBodyRadius);

            if (localPos.sqrMagnitude < 1e-12f)
            {
                Debug.LogWarning("[Periapsis] PlaceKscAnchor: pad resolved to the body centre " +
                                 "— cannot derive a surface normal. Check the body's radius.");
                return false;
            }

            kscAnchor.transform.SetParent(bodyT, false);
            kscAnchor.transform.localPosition = localPos;
            Debug.Log($"[Periapsis] PlaceKscAnchor: bodyT.name={bodyT.name}, bodyT.lossyScale=({bodyT.lossyScale.x:F2}, {bodyT.lossyScale.y:F2}, {bodyT.lossyScale.z:F2}), localPos=({localPos.x:F6}, {localPos.y:F6}, {localPos.z:F6}), anchor.worldPos=({kscAnchor.transform.position.x:F2}, {kscAnchor.transform.position.y:F2}, {kscAnchor.transform.position.z:F2})");

            // Surface-align the anchor IN THE PARENT'S FRAME. Two traps here, both of which the
            // previous version hit, and which together tipped the horizon on its side:
            //
            // 1. Axis convention. BodyFixedToMeshLocal swaps sim Z-up → Unity Y-up
            //    (Vector3(X, Z, Y)), so localPos is in Unity axes. Taking the normal straight
            //    from the sim vector — Vector3(X, Y, Z) of padPos.Normalized — skips that swap
            //    and produces an "up" with Y and Z transposed. For a near-equatorial site like
            //    the pad, the sim radial is mostly equatorial (sim Z is polar), so the result
            //    lands roughly 90° from the true normal: the ground ends up beside the camera
            //    rather than beneath it. Deriving the normal from localPos instead keeps ONE
            //    source of truth, so the up vector cannot disagree with the position.
            // 2. Local vs world. Transform.up is a WORLD-space setter, but this vector is
            //    parent-local and bodyT carries the body's own spin and display scale. Setting
            //    localRotation is the parent-relative equivalent of what TryPlaceOnBody does
            //    with bodyT.TransformDirection, and it keeps the anchor riding the mesh
            //    rotation for free.
            //
            // The body mesh is a sphere centred on its own origin, so the outward radial in
            // mesh-local space is simply the normalized local position.
            var localUp = localPos.normalized;
            var localTangent = Vector3.Cross(localUp, Vector3.right);
            if (localTangent.sqrMagnitude < 1e-8f)
                localTangent = Vector3.Cross(localUp, Vector3.forward);
            kscAnchor.transform.localRotation =
                Quaternion.LookRotation(localTangent.normalized, localUp);

            Debug.Log($"[Periapsis] KSC anchor placed at local position {localPos} on body {Session.PadBodyId}");
            return true;
        }

        // #endregion
    }
}
