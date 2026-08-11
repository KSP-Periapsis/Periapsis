using UnityEngine;
using Periapsis.Sim.Presentation;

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
        [Tooltip("Body id for the primary orbit (default 2 = demo planet).")]
        public int bodyId = DemoFreePlaySession.DefaultBodyId;

        [Tooltip("Altitude above surface in metres.")]
        public double altitudeMetres = DemoFreePlaySession.DefaultAltitudeMetres;

        [Tooltip("Bodies config file name (e.g. demo-bodies.cfg or solar-system.cfg).")]
        public string bodiesFileName = "demo-bodies.cfg";

        [Tooltip("Load real part models for the vessel (PartVesselRenderer) instead of a " +
                 "plain placeholder cube (PlaceholderRenderer). Off for FreePlay for now — " +
                 "real part loading in this scene is deferred, not removed.")]
        public bool loadRealParts = false;

        public DemoFreePlaySession Session { get; private set; }
        public RenderFrameSnapshot LastFrame { get; private set; }

        void Start()
        {
            EnsureServices();
            EnsureRenderer();

            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres,
                bodiesFileName: string.IsNullOrEmpty(bodiesFileName) ? null : bodiesFileName);
            Debug.Log($"[Periapsis] Demo session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}");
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

            // deltaTime is already frame-rate independent. Advance sim by real elapsed time.
            Session.Step(Time.deltaTime * timeScale);

            // Use SolarSystemCamera origin if available, else default (primary vessel).
            var solarCam = GetComponent<SolarSystemCamera>();
            var origin = solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null;
            LastFrame = Session.CaptureFrame(origin);
        }
    }
}
