using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and creates/updates placeholder spheres for bodies and vessels.
    ///
    /// Scale policy (see unity/README.md):
    ///   - Vessels: 1:1 metre-to-Unity-unit (camera-local, near origin).
    ///   - Bodies: radius scaled by bodyRadiusDisplayScale with a log clamp so
    ///     planets are visible but don't fill the screen. Documented in README.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class PlaceholderRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private readonly Dictionary<int, Transform> _bodyObjects = new Dictionary<int, Transform>();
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

            UpdateBodies(frame);
            UpdateVessels(frame);
        }

        private void UpdateBodies(RenderFrameSnapshot frame)
        {
            if (_host == null || frame == null || frame.Bodies == null) return;

            var scale = _host.bodyRadiusDisplayScale;
            var minR = _host.minBodyDisplayRadius;

            var seen = new HashSet<int>();
            foreach (var body in frame.Bodies)
            {
                seen.Add(body.Id);
                if (!_bodyObjects.TryGetValue(body.Id, out var t) || t == null)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = $"Body_{body.Id}";
                    go.transform.SetParent(transform, worldPositionStays: true);

                    var renderer = go.GetComponent<Renderer>();
                    if (renderer != null)
                        renderer.material.color = new Color(0.6f, 0.5f, 0.3f);

                    // Remove default collider (not needed for visualisation).
                    var col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);

                    _bodyObjects[body.Id] = go.transform;
                    continue;
                }

                t = _bodyObjects[body.Id];
                if (t == null) continue;

                var pos = SimToUnity(body.CameraLocalPosition);
                t.localPosition = pos;

                var r = body.RadiusMetres;
                if (!float.IsFinite(r) || !float.IsFinite(scale)) continue;

                var displayRadius = Mathf.Max(minR, Mathf.Log10(1f + r * scale) * 10f);
                if (!float.IsFinite(displayRadius)) continue;
                t.localScale = Vector3.one * displayRadius * 2f;
            }

            // Remove stale bodies.
            var stale = new List<int>();
            foreach (var kv in _bodyObjects)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var id in stale)
            {
                if (_bodyObjects.TryGetValue(id, out var t) && t != null)
                {
                    Destroy(t.gameObject);
                }
                _bodyObjects.Remove(id);
            }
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
