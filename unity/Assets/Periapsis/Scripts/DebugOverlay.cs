// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
                var weight = inv.TotalMassKg * localG;
                var twr = weight > 0 ? thrust / weight : 0;
                var initialTWR = session.InitialTWR;
                GUILayout.Label(
                    (session.UnlimitedPropellant ? "fuel inf  " : "") +
                    $"wet {inv.TotalMassKg:F1} kg  stage {inv.CurrentStage}  TWR {twr:F2}  (init {initialTWR:F2})");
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
            if (session.IsGroundContactVessel)
            {
                var contactSummary = session.LastContactSummary;
                GUILayout.Label($"contacts {contactSummary.LoadedContactCount}/{session.ContactReadouts.Count} drivable={(session.IsDrivable ? "yes" : "no")}");
                var elements = session.ContactReadouts;
                var elementCount = System.Math.Min(8, elements.Count);
                var elementLine = "";
                for (var i = 0; i < elementCount; i++)
                {
                    var e = elements[i];
                    var kind = e.Kind.ToString()[0];
                    var compPct = e.TravelMetres > 0 ? (int)(e.CompressionMetres / e.TravelMetres * 100) : 0;
                    var loadKN = e.LoadNewtons / 1000.0;
                    elementLine += $" {kind}{compPct}%@{loadKN:F1}kN slip={e.SlipSpeedMetresPerSecond:F2}";
                }
                if (elements.Count > 8)
                    elementLine += "...";
                if (!string.IsNullOrEmpty(elementLine))
                    GUILayout.Label(elementLine);
            }
            if (TryFocusedSpaceAltitude(session, cam, out var spaceAlt) && aslM >= spaceAlt)
                GUILayout.Label("reached space");
            // Plan 062: last impact summary.
            if (session.LastImpact is { } impact)
            {
                GUILayout.Label(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "impact {0:F1} m/s: {1}",
                    impact.Speed, impact.FormattedMessage));
            }
            // Plan 070: per-part temperature, limit and exposure, hottest first.
            var thermal = session.ThermalReadouts;
            for (var i = 0; i < System.Math.Min(6, thermal.Count); i++)
            {
                var r = thermal[i];
                GUILayout.Label(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "heat {0} {1:F0}/{2:F0} K ({3:P0}) exposed {4:P0}",
                    r.Title, r.Kelvin, r.LimitKelvin, r.Ratio, r.ExposedFraction));
            }
            if (!string.IsNullOrEmpty(TerrainPatchLine))
                GUILayout.Label(TerrainPatchLine);
            AppendControlAuthorityLines(session, frame);
            GUILayout.EndArea();
        }

        /// <summary>
        /// Control authority against aerodynamic disturbance, as raw numbers.
        /// <para>
        /// Added while diagnosing a report that a pod + FL-T100 + LV-T45 could not be brought back
        /// from about 10 degrees off prograde at 100-200 m/s, where the original game recovers. The
        /// controller was cleared by headless measurement — full stick reaches the craft's declared
        /// wheel torque, and a gimbal-only craft converges from 5, 10 and 30 degrees on this exact
        /// craft's figures (215 kN, 3 degree cone, 0.533 m arm = 5998 N.m). What no test can settle
        /// is whether the AERO MOMENT the sim applies in flight is the moment it should be, because
        /// nothing independent says what that number ought to be at a given speed and angle.
        /// </para>
        /// <para>
        /// So the numbers go on screen instead, where they can be read against the same craft in the
        /// original. Authority is what the craft can produce; aero moment is <c>r x F</c> for drag
        /// and lift about the centre of mass, from the same application points the 025 overlay draws
        /// its arrows at. If the ratio is well under 1 the craft genuinely cannot win and the aero
        /// figure is the thing to check; if it is comfortably above 1 and the craft still will not
        /// respond, the fault is downstream of both.
        /// </para>
        /// </summary>
        private static void AppendControlAuthorityLines(
            Periapsis.Sim.Presentation.DemoFreePlaySession session,
            Periapsis.Sim.Presentation.RenderFrameSnapshot frame)
        {
            var inertia = session.MomentOfInertiaAboutCom;
            if (inertia <= 0)
                return;

            // ForceSnapshot hangs off the PER-VESSEL snapshot, not off the frame — the frame carries
            // a list of vessels and each one owns its own forces. Find the primary by its Index, the
            // same way ForceVectorOverlay walks frame.Vessels.
            Periapsis.Sim.Presentation.VesselForceSnapshot? found = null;
            foreach (var vessel in frame.Vessels)
            {
                if (vessel.Index != DemoFreePlaySession.PrimaryVesselIndex)
                    continue;
                found = vessel.ForceSnapshot;
                break;
            }

            if (found is not { } f)
            {
                GUILayout.Label($"I {inertia:F0} kg.m2   (no force snapshot this frame)");
                return;
            }

            // Aero moment about the centre of mass. Application points are already body-frame and
            // CoM-relative (025), so this is a direct cross product, no re-basing.
            var dragMoment = Periapsis.Sim.Math.Vec3.Cross(f.DragApplicationPointBodyFrame, f.DragForce);
            var liftMoment = Periapsis.Sim.Math.Vec3.Cross(f.LiftApplicationPointBodyFrame, f.LiftForce);
            var aero = (dragMoment + liftMoment).Magnitude;

            var wheels = f.ReactionWheelTorque.Magnitude;
            var gimbal = f.GimbalTorque.Magnitude;
            var rcs = f.RcsTorque.Magnitude;
            var authority = wheels + gimbal + rcs;

            GUILayout.Label(
                $"I {inertia:F0} kg.m2   aero moment {aero:F0} N.m   " +
                $"control {authority:F0} (wheel {wheels:F0} + gimbal {gimbal:F0} + rcs {rcs:F0})");
            GUILayout.Label(
                $"authority/aero {(aero > 1e-6 ? (authority / aero).ToString("F2") : "inf")}   " +
                $"alpha {(authority / inertia):F2} rad/s2   drag {f.DragMagnitudeNewtons:F0} N   " +
                $"lift {f.LiftMagnitudeNewtons:F0} N");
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
                case FlightViewMode.Rover: return "rover";
                default: return "auto";
            }
        }

        static string SpeedTag(FlightViewMode mode)
        {
            switch (mode)
            {
                case FlightViewMode.Surface:
                case FlightViewMode.Rover: return "srf";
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
