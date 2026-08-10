using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Bootstrap MonoBehaviour: creates a demo free-play session, steps the sim
    /// each frame, and drives placeholder transforms via the presentation adapter.
    /// Attach to an empty GameObject in the FreePlay scene.
    /// </summary>
    public class DemoFreePlayHost : MonoBehaviour
    {
        [Header("Sim")]
        [Tooltip("Fixed time step for the sim (seconds).")]
        public double simDt = 1.0;

        [Tooltip("Max sim steps per frame (prevents spiral of death).")]
        public int maxStepsPerFrame = 10;

        [Header("Demo")]
        [Tooltip("Body id for the primary orbit (default 2 = demo planet).")]
        public int bodyId = DemoFreePlaySession.DefaultBodyId;

        [Tooltip("Altitude above surface in metres.")]
        public double altitudeMetres = DemoFreePlaySession.DefaultAltitudeMetres;

        [Header("Scale")]
        [Tooltip("Log-scale factor for body radii display (raw metres are huge).")]
        public float bodyRadiusDisplayScale = 0.001f;

        [Tooltip("Minimum displayed body radius (prevents invisible spheres).")]
        public float minBodyDisplayRadius = 0.5f;

        public DemoFreePlaySession Session { get; private set; }
        public RenderFrameSnapshot LastFrame { get; private set; }

        void Start()
        {
            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres);
            Debug.Log($"[Periapsis] Demo session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}");
        }

        void Update()
        {
            if (Session == null) return;

            var steps = Mathf.Min(maxStepsPerFrame, Mathf.Max(1, Mathf.CeilToInt((float)(Time.deltaTime / simDt))));
            for (var i = 0; i < steps; i++)
                Session.Step(simDt);

            LastFrame = Session.CaptureFrame();
        }
    }
}
