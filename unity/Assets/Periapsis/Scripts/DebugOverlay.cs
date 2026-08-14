using UnityEngine;
using System.Collections.Generic;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Optional on-screen debug text: UT, vessel count, body count, LOD stats.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class DebugOverlay : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        // Cached body exaggeration data from BodyRenderer
        private readonly Dictionary<int, (string name, float trueR, float extR, float lodBlend)> _bodyLodStats = new();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        /// <summary>Receive per-body LOD stats from BodyRenderer each frame.</summary>
        internal void UpdateBodyLodStats(IReadOnlyDictionary<int, (string name, float trueR, float extR, float lodBlend)> stats)
        {
            lock (_bodyLodStats)
            {
                _bodyLodStats.Clear();
                foreach (var kv in stats)
                    _bodyLodStats[kv.Key] = kv.Value;
            }
        }

        void OnGUI()
        {
            var frame = _host?.LastFrame;
            if (frame == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 520, frame.Bodies.Count > 8 ? 380f : 200f));
            GUILayout.Label($"UT: {frame.UniversalTime:F1} s");
            GUILayout.Label($"Bodies: {frame.Bodies.Count}");
            GUILayout.Label($"Vessels: {frame.Vessels.Count}");
            GUILayout.Label($"Focus: {GetFocusLabel()}  [Tab/[/], or double-click a body/vessel]");
            GUILayout.Label("Aim: right-drag or WASD/arrows — Zoom: scroll or Q/E");
            GUILayout.Space(4);
            GUILayout.Label($"LOD Tier: {GetTierLabel()}");
            GUILayout.Label($"Camera dist: {_cameraDistance:F0}   Body radius: {_bodyDisplayRadius:F1}");
            GUILayout.Label($"Close ≤ {_closeThreshold:F0}   SOI ≤ {_soiThreshold:F0}");

            // Per-body exaggeration stats
            List<(string name, float trueR, float extR, float lodBlend)> statsSnapshot;
            lock (_bodyLodStats) statsSnapshot = new(_bodyLodStats.Values);

            if (statsSnapshot.Count > 0)
            {
                GUILayout.Space(4);
                GUILayout.Label("Body LOD Stats:");
                foreach (var (name, trueR, extR, lb) in statsSnapshot)
                {
                    GUILayout.Label($"  {name,-8} true={trueR,6:F2} ext={extR,6:F2} ratio={extR / Mathf.Max(trueR, 0.001f),5:F1}×  blend={lb:F2}");
                }
            }

            GUILayout.EndArea();
        }

        private float _cameraDistance;
        private float _bodyDisplayRadius;
        private float _closeThreshold;
        private float _soiThreshold;

        /// <summary>
        /// Cache LOD values from the camera and body renderer for the debug display.
        /// Called by BodyRenderer each frame so the overlay shows live data.
        /// </summary>
        public void UpdateLodDebug(float cameraDistance, float bodyDisplayRadius,
            float closeThreshold, float soiThreshold)
        {
            _cameraDistance = cameraDistance;
            _bodyDisplayRadius = bodyDisplayRadius;
            _closeThreshold = closeThreshold;
            _soiThreshold = soiThreshold;
        }

        /// <summary>Print body positions to Unity console for debugging.</summary>
        public void LogBodyPositions()
        {
            var world = _host?.Session?.World;
            if (world == null) return;

            Debug.Log($"=== WorldScale.Factor = {(double)WorldScale.Factor:E4} ===");
            
            foreach (var b in world.Bodies)
            {
                if (world.BodyPositions.TryGetValue(b.Id, out var pos))
                {
                    var r = b.EquatorialRadius.HasValue ? (float)b.EquatorialRadius.Value : 0f;
                    var d = DisplayScale.ComputeDisplayRadius(r);
                    var p = b.ParentId;
                    Debug.Log($"  {b.Name ?? "?":8} [#{b.Id}] eqr={r:12:E2} dispR={d:8:F2} parent={(p.HasValue ? $"ID:{p.Value}" : "ROOT")}");
                }
            }
        }

        private string GetTierLabel()
        {
            var bodyRenderer = GetComponent<BodyRenderer>();
            if (bodyRenderer == null) return "n/a";
            return bodyRenderer.CurrentLodTier.ToString();
        }

        /// <summary>
        /// Human-readable label for SolarSystemCamera.focusBodyId. Uses the body name from
        /// the world's body catalogue when available.
        /// </summary>
        private string GetFocusLabel()
        {
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam == null) return "n/a";

            if (solarCam.focusBodyId < 0)
                return "Vessel";

            // Try to get the body name from the world's body catalogue
            var world = _host.Session?.World;
            if (world != null)
            {
                foreach (var body in world.Bodies)
                {
                    if (body.Id == solarCam.focusBodyId)
                        return !string.IsNullOrEmpty(body.Name) ? body.Name : $"Body {body.Id}";
                }
            }

            return $"Body {solarCam.focusBodyId}";
        }
    }
}
