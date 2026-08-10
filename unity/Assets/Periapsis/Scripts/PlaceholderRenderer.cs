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

                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);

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
        /// Sim camera-local (X=right, Y=up, Z=forward) → Unity left-hand (X=right, Y=up, Z=forward).
        /// Same handedness; direct mapping.
        /// </summary>
        private static Vector3 SimToUnity(Periapsis.Sim.Math.Float3 f) =>
            new Vector3(f.X, f.Y, f.Z);

        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Y, f.Z);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
