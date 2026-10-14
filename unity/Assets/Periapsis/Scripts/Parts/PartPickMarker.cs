// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Marker on a rendered part GameObject holding its vessel index and part instance id
    /// (plan 072). Used by the part-pick raycast to identify which part was clicked.
    /// </summary>
    public class PartPickMarker : MonoBehaviour
    {
        public int VesselIndex;
        public string PartInstanceId;

        /// <summary>
        /// Dedicated layer for part-pick raycasts. Must match a layer defined in the Unity
        /// project's layer settings. [H] our choice, public.
        /// </summary>
        public const int PickLayer = 21;
    }
}
