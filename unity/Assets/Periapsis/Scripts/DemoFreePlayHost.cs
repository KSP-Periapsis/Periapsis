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
    /// Attach to an empty GameObject in the FreePlay scene.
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

            // Build stock body catalogue from install (required)
            string stockConfigText;
            try
            {
                var kspDataDir = System.IO.Path.Combine(contentService.Roots.InstallRoot, "KSP_x64_Data");
                StockBodies = BodyCatalogue.BuildFromInstall(kspDataDir);
                stockConfigText = StockBodyConfigGenerator.Generate(StockBodies);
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

            // Resolve craft path from install
            string? resolvedCraftPath = null;
            Periapsis.Data.Parts.PartCatalogue? partCatalogue = null;

            // Consume any pending launch handoff from the editor
            var pendingLaunchPath = EditorLaunchHandoff.ConsumePendingCraftPath();
            var effectiveCraftPath = pendingLaunchPath ?? craftPath;

            if (!string.IsNullOrEmpty(effectiveCraftPath))
            {
                if (effectiveCraftPath.EndsWith(".sfs", System.StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning($"[Periapsis] Craft path '{effectiveCraftPath}' is a .sfs file, ignoring");
                }
                else
                {
                    var absoluteCraftPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, effectiveCraftPath);
                    if (System.IO.File.Exists(absoluteCraftPath))
                    {
                        resolvedCraftPath = absoluteCraftPath;

                        var gameDataPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "GameData");
                        if (System.IO.Directory.Exists(gameDataPath))
                        {
                            var (catalogue, errors) = Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataPath);
                            partCatalogue = catalogue;
                            Debug.Log($"[Periapsis] Part catalogue: {catalogue.Parts.Count} parts from GameData");
                            if (errors.Count > 0)
                                Debug.LogWarning($"[Periapsis] Part catalogue errors: {errors.Count} files failed to parse");
                        }
                        else
                        {
                            Debug.LogWarning($"[Periapsis] GameData not found at {gameDataPath}");
                            resolvedCraftPath = null;
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"[Periapsis] Craft file not found: {absoluteCraftPath}");
                    }
                }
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
                    Debug.Log($"[Periapsis] Resource densities: {stockResourceDensities.Count} resources from GameData");
                }
            }

            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres,
                bodiesConfigText: stockConfigText,
                spawnOnPad: spawnOnPad,
                elevationSampler: BodyHeightMapLoader.GetElevationSampler(),
                externalCraftPath: resolvedCraftPath,
                externalPartCatalogue: partCatalogue,
                externalResourceDensities: stockResourceDensities);
            Session.UnlimitedPropellant = true;
            Debug.Log($"[Periapsis] Session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}, bodies={Session.BodiesSource}");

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

            // Auto-focus the primary vessel so the camera starts on the craft,
            // not the Sun (SolarSystemCamera defaults to _lastBodyId = 1).
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null && Session.VesselCount > 0)
            {
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                Debug.Log($"[Periapsis] WorldScale.Factor = {WorldScale.Factor}");
            }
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
                    Debug.Log($"[Periapsis] FreePlay: GameData path = {gameDataPath}");
                }
                else
                {
                    Debug.LogWarning("[Periapsis] FreePlay: No install path configured. " +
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
            if (Session == null) return;

            // Capture pre-step UT + body/vessel inertial positions for interpolation.
            // Doubles, not float32: solar-system metres (~1e10) lose kilometres in a float.
            var prevUt = Session.UniversalTime;
            var prevBodies = SnapshotBodyPositions(Session);
            var prevVessels = SnapshotVesselInertial(Session);

            var solarCam = GetComponent<SolarSystemCamera>();
            HandleWarpKeys();
            ApplyFlightInput(solarCam);

            // deltaTime is already frame-rate independent. Advance sim by real elapsed time.
            Session.Step(Time.deltaTime * timeScale, timeScale);
            var stepDt = Session.UniversalTime - prevUt;

            var currVessels = SnapshotVesselInertial(Session);

            // Pin InterpolatedOrigin to the focused entity from the SAME mixed snapshot.
            // Craft focus must not use LodFocusBodyId (that stacked the craft on Kerbin).
            // It also must not fall back to last LateUpdate's CameraOriginInertial — that
            // is one step behind, so the craft sat at (current − previous) while the
            // camera looked at Unity 0. Zoomed in, that is a visible jump even at 1×.
            var interpBodyId = (solarCam != null && !solarCam.HasCraftFocus)
                ? solarCam.LodFocusBodyId
                : -1;
            var interpVessel = (solarCam != null && solarCam.HasCraftFocus)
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
    }
}
