// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Marks a GameObject as double-click-focusable by SolarSystemCamera. Found via a
    /// screen-space nearest search (see SolarSystemCamera.TryFocusAt), not a 3D physics
    /// raycast. No collider needed.
    /// bodyId >= 0 focuses that body. vesselIndex >= 0 focuses that craft (takes precedence).
    /// </summary>
    public class FocusTarget : MonoBehaviour
    {
        public int bodyId = -1;
        public int vesselIndex = -1;

        /// <summary>Adds a FocusTarget if not already present. Safe to call every frame.</summary>
        public static void EnsureOn(GameObject go, int bodyId, int vesselIndex = -1)
        {
            if (go.GetComponent<FocusTarget>() != null) return;
            var t = go.AddComponent<FocusTarget>();
            t.bodyId = bodyId;
            t.vesselIndex = vesselIndex;
        }
    }
}
