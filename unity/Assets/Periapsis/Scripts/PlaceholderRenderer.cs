using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and creates/updates placeholder cubes for vessels.
    /// Body rendering is handled by <see cref="BodyRenderer"/>.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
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
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Vessel_{_vesselObjects.Count}";
                go.transform.SetParent(transform, worldPositionStays: true);

                var renderer = go.GetComponent<Renderer>();
                if (renderer != null)
                    renderer.material.color = Color.cyan;

                // Marks this cube double-click-focusable (SolarSystemCamera finds it by
                // screen-space position, not a collider — see FocusTarget).
                FocusTarget.EnsureOn(go, bodyId: -1);

                go.transform.localScale = Vector3.one * 2f;
                _vesselObjects.Add(go.transform);
            }

            for (var i = 0; i < frame.Vessels.Count; i++)
            {
                var v = frame.Vessels[i];
                var t = _vesselObjects[i];
                t.localPosition = SimToUnity(v.CameraLocalPosition);
                t.localRotation = Quaternion.LookRotation(
                    SimToUnityDir(v.CameraLocalForward),
                    SimToUnityDir(v.CameraLocalUp));
            }
        }

        /// <summary>
        /// Sim camera-local vectors are inertial-frame (translated, not rotated): the orbital
        /// reference plane is X-Y and Z is the orbit normal (standard astrodynamics convention,
        /// see TwoBody.RotatePerifocalToInertial). Unity is Y-up, so Y and Z swap here — without
        /// this, a near-zero-inclination orbit that the sim keeps flat in its own X-Y plane
        /// stands up on edge in Unity instead of lying in the horizontal plane.
        /// </summary>
        private static Vector3 SimToUnity(Periapsis.Sim.Math.Float3 f) =>
            new Vector3(f.X, f.Z, f.Y);

        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Z, f.Y);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
