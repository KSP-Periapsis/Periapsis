// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 124: switches the Unity lights of one <c>ModuleLight</c> part. The lights are built disabled with the part
    /// model (PartLoader); this component enables them while the session says the part's light is on. Parts with a
    /// model light but no <c>ModuleLight</c> never get one, so their lights stay off.
    /// </summary>
    public sealed class PartLightPresenter : MonoBehaviour
    {
        private Light[] _lights;

        public int VesselIndex { get; private set; }
        public string PartInstanceId { get; private set; }
        public string PartName { get; private set; }
        public bool IsOn { get; private set; }
        public Light[] Lights { get { return _lights; } }

        /// <summary>Attach to a part clone; null when the clone carries no Light.</summary>
        public static PartLightPresenter Attach(GameObject clone, int vesselIndex, string partInstanceId, string partName)
        {
            var lights = clone.GetComponentsInChildren<Light>(true);
            if (lights.Length == 0)
                return null;
            var p = clone.GetComponent<PartLightPresenter>();
            if (p == null)
                p = clone.AddComponent<PartLightPresenter>();
            p._lights = lights;
            p.VesselIndex = vesselIndex;
            p.PartInstanceId = partInstanceId;
            p.PartName = partName;
            p.Apply(false);
            return p;
        }

        /// <summary>Enable or disable every light of the part.</summary>
        public void Apply(bool on)
        {
            IsOn = on;
            for (var i = 0; i < _lights.Length; i++)
            {
                var l = _lights[i];
                if (l != null && l.enabled != on)
                    l.enabled = on;
            }
        }
    }
}
