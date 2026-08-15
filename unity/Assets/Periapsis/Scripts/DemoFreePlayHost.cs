// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;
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

        [Tooltip("Time scale multiplier (1 = real-time, >1 accelerates sim).")]
        public float timeScale = 1f;

        [Header("Demo")]
        [Tooltip("Body id for the primary orbit (default 5 = the home body in stock, 2 = demo planet).")]
        public int bodyId = DefaultBodyId;

        [Tooltip("Altitude above surface in metres.")]
        public double altitudeMetres = DemoFreePlaySession.DefaultAltitudeMetres;

        [Tooltip("Bodies config file name (e.g. demo-bodies.cfg or solar-system.cfg). " +
                 "Ignored when stock bodies are loaded from install.")]
        public string bodiesFileName = "demo-bodies.cfg";

        [Tooltip("Load real part models for the vessel (PartVesselRenderer) instead of a " +
                 "plain placeholder cube (PlaceholderRenderer). Off for FreePlay for now — " +
                 "real part loading in this scene is deferred, not removed.")]
        public bool loadRealParts = false;

        /// <summary>Default body id: 5 for stock (the home body), 2 for demo.</summary>
        public static int DefaultBodyId => 5;

        public DemoFreePlaySession Session { get; private set; }
        public RenderFrameSnapshot LastFrame { get; private set; }

        /// <summary>Stock body catalogue, built from install when available.</summary>
        public BodyCatalogue? StockBodies { get; private set; }

        void Start()
        {
            EnsureServices();
            EnsureRenderer();

            // Try to build stock body catalogue from install
            string? stockConfigText = null;
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService?.Roots?.InstallRoot != null)
            {
                try
                {
                    var kspDataDir = System.IO.Path.Combine(contentService.Roots.InstallRoot, "KSP_x64_Data");
                    StockBodies = BodyCatalogue.BuildFromInstall(kspDataDir);
                    stockConfigText = StockBodyConfigGenerator.Generate(StockBodies);
                    Debug.Log($"[Periapsis] Stock body catalogue: {StockBodies.Count} bodies loaded from install");

                    // Count how many orbit components were found
                    int orbitCount = 0;
                    foreach (var body in StockBodies.AllBodies)
                    {
                        if (body.Orbit != null)
                            orbitCount++;
                    }
                    Debug.Log($"[Periapsis] Orbit components found: {orbitCount}");

                    // Log orbital distances to diagnose spacing issues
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

                    // Adjust default bodyId for stock system if still at demo default
                    if (bodyId == 2)
                        bodyId = DefaultBodyId; // the home body
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Periapsis] Failed to load stock bodies: {ex.Message}");
                }
            }

            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres,
                bodiesFileName: string.IsNullOrEmpty(bodiesFileName) ? null : bodiesFileName,
                bodiesConfigText: stockConfigText);
            Debug.Log($"[Periapsis] Demo session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}, bodies={Session.BodiesSource}");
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

            // Capture pre-step UT + body positions for interpolation.
            var prevUt = Session.UniversalTime;
            var prevPosData = new float[Session.World.Bodies.Count * 3];
            var idx = 0;
            foreach (var kv in Session.World.BodyPositions)
            {
                prevPosData[idx++] = (float)kv.Value.X;
                prevPosData[idx++] = (float)kv.Value.Y;
                prevPosData[idx++] = (float)kv.Value.Z;
            }

            // deltaTime is already frame-rate independent. Advance sim by real elapsed time.
            Session.Step(Time.deltaTime * timeScale);
            var stepDt = Session.UniversalTime - prevUt;

            // Use SolarSystemCamera origin if available, else default (primary vessel).
            // COMPUTED AFTER STEP so it matches the time of the interpolated positions.
            var solarCam = GetComponent<SolarSystemCamera>();
            var origin = solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null;
            LastFrame = Session.CaptureFrame(origin);

            // Build previous-frame position dictionary using float precision.
            var prevDict = new Dictionary<int, Periapsis.Sim.Math.Vec3>(Session.World.Bodies.Count);
            idx = 0;
            var bodies = Session.World.Bodies;
            for (var i = 0; i < bodies.Count; i++)
            {
                var id = bodies[i].Id;
                if (prevPosData.Length > idx && id >= 0)
                    prevDict[id] = new Periapsis.Sim.Math.Vec3(
                        prevPosData[idx],
                        prevPosData[idx + 1],
                        prevPosData[idx + 2]);
                idx += 3;
            }

            // Initialize interpolation for smooth motion between steps.
            // Pass focusBodyId so DisplayScale can resolve InterpolatedOrigin
            // from the same interpolated snapshot, preventing origin/body drift.
            var focusBodyId = solarCam != null ? solarCam.focusBodyId : -1;
            DisplayScale.InitInterpolation(prevUt, Session.UniversalTime, stepDt,
                prevDict,
                Session.World.BodyPositions,
                focusBodyId);
        }
    }
}
