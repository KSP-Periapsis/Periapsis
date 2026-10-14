// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Applies the solar-system camera rig after vessel pose (+10).
    /// <see cref="SolarSystemCamera"/> writes Factor at −100, before bodies;
    /// one DefaultExecutionOrder cannot do both.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public class SolarSystemCameraLateRig : MonoBehaviour
    {
        SolarSystemCamera _owner;

        public void Bind(SolarSystemCamera owner)
        {
            _owner = owner;
        }

        void LateUpdate()
        {
            if (_owner != null)
                _owner.ApplyRigLate();
        }
    }
}
