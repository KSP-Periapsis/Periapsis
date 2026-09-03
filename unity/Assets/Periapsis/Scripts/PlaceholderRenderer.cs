using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and creates/updates placeholder cylinders for vessels (nose = craft forward).
    /// Body rendering is handled by <see cref="BodyRenderer"/>.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(10)]
    public class PlaceholderRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private readonly List<Transform> _vesselObjects = new List<Transform>();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            if (_host == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            UpdateVessels(frame);
        }

        private void UpdateVessels(RenderFrameSnapshot frame)
        {
            if (_host == null || frame == null || frame.Vessels == null) return;

            // Ensure we have enough vessel placeholders.
            while (_vesselObjects.Count < frame.Vessels.Count)
            {
                _vesselObjects.Add(VesselDisplay.CreatePlaceholder(
                    transform, _vesselObjects.Count));
            }

            // ...and no more than that. Vessels can be REMOVED as well as added (022a tears the
            // craft down on Space Center entry), and this list only ever grew: a removed
            // vessel's placeholder stayed in the scene forever, frozen at whatever position it
            // last held, because the update loop below only walks indices < Vessels.Count.
            // PartVesselRenderer already prunes its roots for exactly this reason; this is the
            // same rule for the placeholder path.
            while (_vesselObjects.Count > frame.Vessels.Count)
            {
                var surplus = _vesselObjects[_vesselObjects.Count - 1];
                _vesselObjects.RemoveAt(_vesselObjects.Count - 1);
                if (surplus != null)
                    Destroy(surplus.gameObject);
            }

            var cam = GetComponent<SolarSystemCamera>();
            var bodyRenderer = GetComponent<BodyRenderer>();
            var cameraDistance = cam != null ? cam.distance : float.MaxValue;
            var bodyRadius = cam != null ? cam.FocusedBodyDisplayRadius : 0f;
            var closeMul = bodyRenderer != null ? bodyRenderer.closeLodMultiplier : 15f;
            var soiMul = bodyRenderer != null ? bodyRenderer.soiLodMultiplier : 100f;
            var tier = BodyRenderer.ComputeTier(cameraDistance, bodyRadius, closeMul, soiMul);
            var world = _host.Session?.World;
            var origin = frame.CameraOriginInertial;
            var posCache = new Dictionary<int, UnityEngine.Vector3>(frame.Vessels.Count);

            var session = _host.Session;
            for (var i = 0; i < frame.Vessels.Count; i++)
            {
                var v = frame.Vessels[i];
                var t = _vesselObjects[i];
                var landed = session != null
                    && i == DemoFreePlaySession.PrimaryVesselIndex
                    && (session.IsLanded || session.IsCrashed)
                    && TryAttachLanded(session, bodyRenderer, t);
                if (!landed)
                {
                    t.localPosition = world != null
                        ? DisplayScale.GetVesselDisplayPosition(i, world, origin, posCache)
                        : CameraLocalToDisplay(v.CameraLocalPosition);
                }
                t.localRotation = Quaternion.LookRotation(
                    SimToUnityDir(v.CameraLocalForward),
                    SimToUnityDir(v.CameraLocalUp));
                var focused = cam != null && cam.focusVesselIndex == i;
                var inSolarOrbit = false;
                if (world != null && i < world.Vessels.Count)
                    inSolarOrbit = VesselDisplay.IsSolarOrbit(world.Vessels[i].Vessel.DominantBodyId);
                var sceneCam = cam != null ? cam.UnityCamera : Camera.main;
                VesselDisplay.ApplyVisual(
                    t, VesselDisplay.PlaceholderMetres, cameraDistance, focused, tier,
                    inSolarOrbit, sceneCam);
            }
        }

        static bool TryAttachLanded(DemoFreePlaySession session, BodyRenderer bodyRenderer, Transform target)
        {
            if (bodyRenderer == null)
                return false;
            if (session.IsRestingOnPad)
                // See PartVesselRenderer.TryAttachLanded: the root is the centre of mass, which is
                // AftClearance above the pad point.
                return bodyRenderer.TryPlaceOnSessionPad(
                    session, target, orientToSurface: false, restingCraft: true);
            if (!session.TryGetPrimaryRelativeState(out var rel, out var body))
                return false;
            if (body.EquatorialRadius is not double R || R <= 0)
                return false;
            var theta = body.RotationAngleAt(session.UniversalTime);
            var bodyFixed = BodyFixedFrame.FromInertial(rel.Position, theta);
            return bodyRenderer.TryPlaceOnBody(body.Id, bodyFixed, R, target, orientToSurface: false);
        }

        /// <summary>
        /// Camera-local metres → display position: Y↔Z (sim Z-up → Unity Y-up) then Factor.
        /// Same convention as <see cref="DisplayScale.GetBodyDisplayPosition"/> / orbit samples.
        /// </summary>
        private static Vector3 CameraLocalToDisplay(Periapsis.Sim.Math.Float3 f) =>
            DisplayScale.SimToDisplay(new Vector3(f.X, f.Z, f.Y));

        /// <summary>
        /// Direction only: Y↔Z swap and normalize. Do not scale by Factor.
        /// </summary>
        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Z, f.Y);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
