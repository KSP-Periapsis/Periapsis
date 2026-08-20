using UnityEngine;
using System.Collections.Generic;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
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
        /// <summary>
        /// Fallback space altitude when no body is available.
        /// Prefer <see cref="SpaceBoundary.AltitudeMetres"/> for a live body
        /// (70 km on planet-scale worlds, 20 km on small moons, or <c>atmTop</c>).
        /// </summary>
        public const double SpaceBoundaryAltitudeMetres = SpaceBoundary.DefaultAltitudeMetres;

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
            var camM = cam != null ? cam.orbitMetres : 0.0;
            var camLine = camM >= 10000.0
                ? string.Format("Cam {0:F1} km", camM / 1000.0)
                : string.Format("Cam {0:F2} m", camM);
            var scaleTag = cam != null && cam.IsMapView ? "map" : "flight";

            GUILayout.BeginArea(new Rect(10, 10, 480, 280));
            GUILayout.Label($"UT {frame.UniversalTime:F1}s   focus {GetFocusLabel()}");
            GUILayout.Label(camLine);

            var c = session.CurrentControls;
            var inv = session.PrimaryInventory;
            double aslM, radarM, speedMs, localG;
            TryCraftState(session, cam, out aslM, out radarM, out speedMs, out localG);
            var speedTag = SpeedTag(session.EffectiveViewMode);
            var altLine = System.Math.Abs(radarM - aslM) > 0.5
                ? $"alt {radarM:F0} m  asl {aslM:F0} m  v {speedMs:F1} {speedTag}"
                : $"alt {aslM:F2} m  v {speedMs:F1} {speedTag}";
            GUILayout.Label(
                $"{session.FlightMode}  throttle {c.Throttle:P0}  warp {_host.timeScale:F0}x" +
                (TimeWarp.AllowsPhysics(_host.timeScale) ? "" : " rails") +
                " (, . /)  " +
                altLine);
            GUILayout.Label(ViewModeLabel(session) + "  (V)  " + scaleTag + "  (M)");
            if (inv != null)
            {
                var thrust = session.ThrustForceNewtons * c.Throttle;
                var weight = inv.TotalMass * localG;
                var twr = weight > 0 ? thrust / weight : 0;
                var initialTWR = session.InitialTWR;
                GUILayout.Label(
                    (session.UnlimitedPropellant ? "fuel inf  " : "") +
                    $"wet {inv.TotalMass:F1} kg  stage {inv.CurrentStage}  TWR {twr:F2}  (init {initialTWR:F2})");
            }
            if (TryApsides(session, cam, out var peAlt, out var apAlt, out var escaping))
            {
                GUILayout.Label(escaping
                    ? $"Ap escape  Pe {peAlt:F0} m"
                    : $"Ap {apAlt:F0} m  Pe {peAlt:F0} m");
            }
            if (session.IsCrashed)
                GUILayout.Label("crashed");
            else if (session.IsLanded)
                GUILayout.Label(session.IsRestingOnPad ? "landed (pad)" : "landed");
            if (TryFocusedSpaceAltitude(session, cam, out var spaceAlt) && aslM >= spaceAlt)
                GUILayout.Label("reached space");
            if (!string.IsNullOrEmpty(TerrainPatchLine))
                GUILayout.Label(TerrainPatchLine);
            GUILayout.EndArea();
        }

        /// <summary>Optional one-line close-range terrain status from BodyRenderer (plan 014).</summary>
        public string TerrainPatchLine;

        internal void UpdateBodyLodStats(IReadOnlyDictionary<int, (string name, float trueR, float extR, float lodBlend)> stats)
        {
        }

        public void UpdateLodDebug(float cameraDistance, float bodyDisplayRadius,
            float closeThreshold, float soiThreshold)
        {
        }

        private static void TryCraftState(Periapsis.Sim.Presentation.DemoFreePlaySession session,
            SolarSystemCamera cam, out double aslM, out double radarM, out double speedMs, out double localG)
        {
            aslM = 0;
            radarM = 0;
            speedMs = 0;
            localG = 0;
            var world = session.World;
            var idx = cam != null && cam.focusVesselIndex >= 0
                ? cam.focusVesselIndex
                : DemoFreePlaySession.PrimaryVesselIndex;
            if (idx < 0 || idx >= world.Vessels.Count) return;

            Periapsis.Sim.Orbit.StateVector rel;
            Periapsis.Sim.Bodies.BodyRecord body;
            if (idx == DemoFreePlaySession.PrimaryVesselIndex &&
                session.TryGetPrimaryRelativeState(out rel, out body))
            {
                session.TryGetPrimaryAltitudes(out radarM, out aslM);
            }
            else
            {
                var vessel = world.Vessels[idx].Vessel;
                body = default;
                var found = false;
                foreach (var b in world.Bodies)
                {
                    if (b.Id != vessel.DominantBodyId) continue;
                    body = b;
                    found = true;
                    break;
                }
                if (!found) return;
                rel = vessel.RelativeState(body.Mu);
                var r = rel.Position.Magnitude;
                if (body.EquatorialRadius is double R)
                    aslM = radarM = r - R;
                else
                    aslM = radarM = r;
            }

            if (idx == DemoFreePlaySession.PrimaryVesselIndex &&
                session.TryGetPrimaryViewSpeed(out var viewSpeed, out _))
                speedMs = viewSpeed;
            else
                speedMs = rel.Velocity.Magnitude;
            var rm = rel.Position.Magnitude;
            if (rm > 0 && body.Mu > 0)
                localG = body.Mu / (rm * rm);
        }

        static string ViewModeLabel(DemoFreePlaySession session)
        {
            var effective = FrameName(session.EffectiveViewMode);
            if (session.ViewMode == FlightViewMode.Auto)
                return "view auto/" + effective;
            return "view " + effective;
        }

        static string FrameName(FlightViewMode mode)
        {
            switch (mode)
            {
                case FlightViewMode.Surface: return "surface";
                case FlightViewMode.Orbit: return "orbit";
                case FlightViewMode.Docking: return "docking";
                default: return "auto";
            }
        }

        static string SpeedTag(FlightViewMode mode)
        {
            switch (mode)
            {
                case FlightViewMode.Surface: return "srf";
                case FlightViewMode.Docking: return "tgt";
                default: return "obt";
            }
        }

        static bool TryFocusedSpaceAltitude(DemoFreePlaySession session, SolarSystemCamera cam,
            out double spaceAltitudeMetres)
        {
            spaceAltitudeMetres = SpaceBoundary.DefaultAltitudeMetres;
            Periapsis.Sim.Bodies.BodyRecord body;
            if (cam != null && cam.focusVesselIndex >= 0 &&
                cam.focusVesselIndex != DemoFreePlaySession.PrimaryVesselIndex)
            {
                var world = session.World;
                if (cam.focusVesselIndex >= world.Vessels.Count)
                    return false;
                var vessel = world.Vessels[cam.focusVesselIndex].Vessel;
                body = default;
                var found = false;
                foreach (var b in world.Bodies)
                {
                    if (b.Id != vessel.DominantBodyId) continue;
                    body = b;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            else if (!session.TryGetPrimaryRelativeState(out _, out body))
            {
                return false;
            }

            spaceAltitudeMetres = SpaceBoundary.AltitudeMetres(body);
            return true;
        }

        /// <summary>
        /// Periapsis / apoapsis altitudes above equatorial radius from the live
        /// (r, v) state. False when the state is degenerate (pad rest, radial loft)
        /// so we do not print the fictional circular bookkeeping ellipse.
        /// </summary>
        private static bool TryApsides(DemoFreePlaySession session, SolarSystemCamera cam,
            out double peAlt, out double apAlt, out bool escaping)
        {
            peAlt = 0;
            apAlt = 0;
            escaping = false;
            if (session.IsLanded || session.IsCrashed)
                return false;

            var idx = cam != null && cam.focusVesselIndex >= 0
                ? cam.focusVesselIndex
                : DemoFreePlaySession.PrimaryVesselIndex;
            if (idx != DemoFreePlaySession.PrimaryVesselIndex)
                return false;

            Periapsis.Sim.Orbit.StateVector rel;
            Periapsis.Sim.Bodies.BodyRecord body;
            if (!session.TryGetPrimaryRelativeState(out rel, out body))
                return false;
            if (body.Mu <= 0 || rel.Position.SqrMagnitude == 0 || rel.Velocity.SqrMagnitude == 0)
                return false;
            if (Vec3.Cross(rel.Position, rel.Velocity).SqrMagnitude == 0)
                return false;

            Periapsis.Sim.Orbit.OrbitalElements el;
            try
            {
                el = TwoBody.ElementsFromState(body.Mu, rel);
            }
            catch (System.ArgumentException)
            {
                return false;
            }

            var radius = body.EquatorialRadius ?? 0;
            peAlt = TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity) - radius;
            if (el.Eccentricity >= 1.0 || el.SemiMajorAxis <= 0)
            {
                escaping = true;
                return true;
            }

            apAlt = TwoBody.ApoapsisRadius(el.SemiMajorAxis, el.Eccentricity) - radius;
            return true;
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
