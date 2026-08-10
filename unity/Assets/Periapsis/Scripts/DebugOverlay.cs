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

            GUILayout.BeginArea(new Rect(10, 10, 300, 80));
            GUILayout.Label($"UT: {frame.UniversalTime:F1} s");
            GUILayout.Label($"Bodies: {frame.Bodies.Count}");
            GUILayout.Label($"Vessels: {frame.Vessels.Count}");
            GUILayout.EndArea();
        }
    }
}
