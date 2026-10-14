// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Names the space-centre building a facility GameObject is (plan 213), so a collider found by the vessel probe can be
    /// traced to its facility: <c>GetComponentInParent</c> from the collider reaches the building's root. Put on each
    /// tiered facility root only (<c>LaunchPad</c>, <c>Runway</c>, <c>VehicleAssemblyBuilding</c>, ...); connector pieces
    /// (<c>*_grounds_*</c>, paths between buildings) never carry it, so touching one names no facility.
    /// </summary>
    [DisallowMultipleComponent]
    public class FacilityIdentity : MonoBehaviour
    {
        /// <summary>The roster node name, a data literal.</summary>
        public string FacilityName;

        /// <summary>Build order within the site, the order a tie between two touched facilities is broken in.</summary>
        public int RosterIndex;
    }
}
