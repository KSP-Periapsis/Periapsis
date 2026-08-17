using UnityEngine;
using System.Collections.Generic;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Flight-debug HUD (plan 010). LOD / catalogue dumps live in the console helpers if needed.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class DebugOverlay : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void OnGUI()
        {
            var frame = _host?.LastFrame;
            var session = _host?.Session;
            if (frame == null || session == null) return;

            var cam = GetComponent<SolarSystemCamera>();
            var camM = cam != null && WorldScale.Factor > 0f
                ? cam.distance / WorldScale.Factor
                : 0f;

            GUILayout.BeginArea(new Rect(10, 10, 420, 110));
            GUILayout.Label($"UT {frame.UniversalTime:F1}s   focus {GetFocusLabel()}");
            GUILayout.Label($"Cam {camM:F2} m");

            var c = session.CurrentControls;
            var inv = session.PrimaryInventory;
            double altM, speedMs;
            TryCraftState(session, cam, out altM, out speedMs);
            GUILayout.Label(
                $"{session.FlightMode}  throttle {c.Throttle:P0}  warp {_host.timeScale:F0}x" +
                (TimeWarp.AllowsPhysics(_host.timeScale) ? "" : " rails") +
                " (, . /)  " +
                $"alt {altM:F2} m  v {speedMs:F2} m/s");
            if (inv != null)
                GUILayout.Label(
                    (session.UnlimitedPropellant ? "fuel inf  " : "") +
                    $"wet {inv.TotalMass:F1} kg  stage {inv.CurrentStage}");
            GUILayout.EndArea();
        }

        internal void UpdateBodyLodStats(IReadOnlyDictionary<int, (string name, float trueR, float extR, float lodBlend)> stats)
        {
        }

        public void UpdateLodDebug(float cameraDistance, float bodyDisplayRadius,
            float closeThreshold, float soiThreshold)
        {
        }

        private static void TryCraftState(Periapsis.Sim.Presentation.DemoFreePlaySession session,
            SolarSystemCamera cam, out double altM, out double speedMs)
        {
            altM = 0;
            speedMs = 0;
            var world = session.World;
            var idx = cam != null && cam.focusVesselIndex >= 0
                ? cam.focusVesselIndex
                : DemoFreePlaySession.PrimaryVesselIndex;
            if (idx < 0 || idx >= world.Vessels.Count) return;

            var vessel = world.Vessels[idx].Vessel;
            Periapsis.Sim.Bodies.BodyRecord body = default;
            var found = false;
            foreach (var b in world.Bodies)
            {
                if (b.Id != vessel.DominantBodyId) continue;
                body = b;
                found = true;
                break;
            }
            if (!found) return;

            var rel = vessel.RelativeState(body.Mu);
            speedMs = rel.Velocity.Magnitude;
            var r = rel.Position.Magnitude;
            if (body.EquatorialRadius is double R)
                altM = r - R;
            else
                altM = r;
        }

        private string GetFocusLabel()
        {
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam == null) return "n/a";

            if (solarCam.focusVesselIndex >= 0)
                return "craft " + solarCam.focusVesselIndex;
            if (solarCam.focusBodyId < 0)
                return "none";

            var world = _host.Session?.World;
            if (world != null)
            {
                foreach (var body in world.Bodies)
                {
                    if (body.Id == solarCam.focusBodyId)
                        return !string.IsNullOrEmpty(body.Name) ? body.Name : ("body " + body.Id);
                }
            }

            return "body " + solarCam.focusBodyId;
        }
    }
}
