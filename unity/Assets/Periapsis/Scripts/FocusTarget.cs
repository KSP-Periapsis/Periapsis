using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Marks a GameObject as double-click-focusable by SolarSystemCamera. Found via a
    /// screen-space nearest search (see SolarSystemCamera.TryFocusAt), not a 3D physics
    /// raycast — a small or distant object (the Moon, from the default zoomed-out view, is
    /// only a handful of pixels across) is impractical to hit precisely against its true
    /// collider size, whereas comparing screen-projected positions scales correctly
    /// regardless of an object's real size or distance. No collider needed.
    /// <see cref="bodyId"/> matches SolarSystemCamera.focusBodyId's convention: &gt;= 0
    /// focuses that body, -1 focuses the primary vessel.
    /// </summary>
    public class FocusTarget : MonoBehaviour
    {
        public int bodyId = -1;

        /// <summary>Adds a FocusTarget if not already present. Safe to call every frame.</summary>
        public static void EnsureOn(GameObject go, int bodyId)
        {
            if (go.GetComponent<FocusTarget>() != null) return;
            go.AddComponent<FocusTarget>().bodyId = bodyId;
        }
    }
}
