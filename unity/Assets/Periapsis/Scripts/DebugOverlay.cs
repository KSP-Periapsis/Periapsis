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
            GUILayout.Label($"Focus: {GetFocusLabel()}  [1/2/3/0, or double-click a body/vessel]");
            GUILayout.Label("Aim: right-drag or WASD/arrows — Zoom: scroll or Q/E");
            GUILayout.EndArea();
        }

        /// <summary>
        /// Human-readable label for SolarSystemCamera.focusBodyId. Body-id-to-name mapping is
        /// hardcoded to this demo's 3-body catalogue (Sun=1/Earth=2/Moon=3), matching how
        /// BodyRenderer already hardcodes ids 2/3 for texturing — BodyRecord itself carries no
        /// name field, naming is presentation-only.
        /// </summary>
        private string GetFocusLabel()
        {
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam == null) return "n/a";

            return solarCam.focusBodyId switch
            {
                < 0 => "Vessel",
                1 => "Sun",
                2 => "Earth",
                3 => "Moon",
                var id => $"Body {id}",
            };
        }
    }
}
