using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Optional on-screen debug text: UT, vessel count, body count.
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
            var frame = _host.LastFrame;
            if (frame == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 380, 140));
            GUILayout.Label($"UT: {frame.UniversalTime:F1} s");
            GUILayout.Label($"Bodies: {frame.Bodies.Count}");
            GUILayout.Label($"Vessels: {frame.Vessels.Count}");
            GUILayout.Label($"Focus: {GetFocusLabel()}  [Tab/[/], or double-click a body/vessel]");
            GUILayout.Label("Aim: right-drag or WASD/arrows — Zoom: scroll or Q/E");
            GUILayout.EndArea();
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
