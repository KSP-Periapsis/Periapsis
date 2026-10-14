// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Marks a facility collision object as a <em>ground plane</em> rather than a structure
    /// (plan 042b Block 6). Carries no data — its presence is the classification, the same shape as
    /// the zero-field marker component <c>17</c> §8.2 documents in the original's own scene data.
    ///
    /// <para><b>Why a component and not a name check.</b> The probe used to substring-match each
    /// collider's runtime name, every query, against <c>ground</c>, <c>pad</c>, <c>launch</c>,
    /// <c>crawlerway</c>, <c>ramp</c> and <c>shoulder</c>. That was wrong twice over: it excluded the
    /// launch pad's own structures, so a craft drove straight through the pad tower, and it put a
    /// string heuristic on the hot path where the decision could instead be made once from the source
    /// data. <see cref="FacilityCollisionBuilder"/> knows which node it is building and classifies it
    /// there; this component records the answer.</para>
    ///
    /// <para>Ground contact belongs to the surface hold in <c>sim/</c>, which has the elevation
    /// sampler and the landed/crashed rules. Facility contact is for what a craft can hit sideways.
    /// A collider carrying this marker is skipped by the probe for that reason alone — it is not
    /// "not collidable", it is "somebody else's job".</para>
    /// </summary>
    [DisallowMultipleComponent]
    public class FacilityGroundSurface : MonoBehaviour
    {
    }
}
