// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Per-frame overlap check of the active vessel's collision spheres against the facility
    /// collision layer (plan 042 Block 6). Reports contacts to the session via
    /// <see cref="DemoFreePlaySession.ReportFacilityContacts"/>, which stores them for the next step
    /// to consume ahead of its surface hold (plan 042b Block 2).
    ///
    /// <para>Uses <c>Physics.ComputePenetration</c> for each sphere — this works with non-convex
    /// MeshColliders (unlike <c>ClosestPoint</c>). The facility colliders are non-convex because
    /// they represent building geometry.</para>
    ///
    /// <para><b>Known deviation from plan 042 Decision 4, carried deliberately.</b> This is penetration
    /// recovery, not the swept query the plan specified: the vessel is allowed into the geometry and
    /// pushed back out. That is why a 1 mm noise threshold and a no-bounce special case are needed at
    /// all. Converting to sweeps is 042b Future Enhancement 1 and was kept out of this milestone so a
    /// regression in the resting-surface work stays attributable.</para>
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class VesselCollisionProbe : MonoBehaviour
    {
        [Header("Detection")]
        [Tooltip("Extra radius added to each sphere for skin-width tolerance (metres).")]
        public float skinWidthMetres = 0.05f;

        [Tooltip("Log diagnostic info every N frames (0 = disabled).")]
        public int diagnosticLogEveryNFrames = 120;

        private DemoFreePlayHost _host;
        private int _frameCounter;
        private bool _loggedReady;
        private bool _loggedFirstRun;

        // Temporary sphere collider for ComputePenetration (reused each frame).
        private SphereCollider _probeSphere;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();

            // Create a hidden sphere collider for penetration queries.
            var probeGo = new GameObject("_VesselCollisionProbe_Sphere");
            probeGo.transform.SetParent(transform, false);
            _probeSphere = probeGo.AddComponent<SphereCollider>();
            _probeSphere.radius = 1f;
            _probeSphere.isTrigger = true;
        }

        /// <summary>
        /// Measure the vessel's collision spheres against the facility collision layer and report the
        /// result to the session (plan 042b Block 2). **Driven explicitly by
        /// <see cref="DemoFreePlayHost"/> immediately after <c>Session.Step</c>**, not by Unity — the
        /// ordering relative to the step is this plan's correctness argument and belongs somewhere a
        /// reader can see it.
        /// </summary>
        public void MeasureAndReport()
        {
            var session = _host != null ? _host.Session : null;
            if (session == null)
                return;

            // Do not run in map view (WorldScale.Factor != 1).
            if (Mathf.Abs(WorldScale.Factor - 1f) > 1e-4f)
                return;

            // Do not run if the collision tree is not ready.
            if (!session.FacilityCollisionReady)
            {
                if (!_loggedReady)
                {
                    Debug.Log("[Periapsis] Probe: FacilityCollisionReady=false, waiting...");
                    _loggedReady = true;
                }
                return;
            }

            if (!_loggedReady)
            {
                Debug.Log("[Periapsis] Probe: FacilityCollisionReady=true, starting.");
                _loggedReady = true;
            }

            // Plan 042b Block 4: there is deliberately NO IsLanded guard here. A rover is landed by
            // definition (_isGroundedAndWheeled requires it), so guarding on it made rover collision
            // unreachable rather than merely weak — and a craft resting on a roof needs the contact
            // holding it there to keep being reported. The session decides what a contact does while
            // landed; the probe's job is only to measure. IsCrashed is handled there too, for the
            // same reason: one owner of that policy, not two.

            var spheres = session.GetVesselCollisionSpheres();
            if (spheres == null || spheres.Count == 0)
                return;

            _frameCounter++;
            bool logThisFrame = diagnosticLogEveryNFrames > 0 &&
                                (_frameCounter % diagnosticLogEveryNFrames) == 1;

            if (logThisFrame)
                Debug.Log($"[Periapsis] Probe: checking {spheres.Count} spheres, " +
                          $"vessel pos={transform.position}, layer mask={FacilityCollisionBuilder.CollisionLayerMask}");

            // Overlap + penetration check for each sphere.
            var contacts = new List<ObstacleContact>();
            var collisionMask = FacilityCollisionBuilder.CollisionLayerMask;

            // The vessel's Unity transform (SimHost/VesselRoot) is at the origin.
            // Parts are children positioned relative to the root in Unity world.
            // The facility colliders are at their world positions (pad at ~(-50, 597, 47),
            // VAB at ~(-50, -52, 48), etc.).
            // Use the vessel root position as the reference for sphere centres.
            // The sphere centres are in body-fixed sim metres relative to CoM.
            // The CoM is at the vessel root (DebugMarker_CoM is at (0,0,0)).
            // So sphere centres in Unity world = vesselRootPos + SimToUnity(sphereCentre).
            var referencePos = transform.position; // SimHost/vessel root position

            // Sphere centres are in vessel-body frame (relative to CoM). Rotate them by
            // the vessel's attitude to get body-fixed frame before converting to Unity world.
            var attitude = session.EffectiveAttitude;

            foreach (var sphere in spheres)
            {
                // Rotate sphere centre from vessel-body frame to body-fixed frame (by attitude),
                // then to Unity world (axis swap). Stay in body-fixed frame — facility colliders
                // are in the same rotating frame.
                var sphereCentreBodyFixed = attitude.Rotate(sphere.CentreBodyMetres);
                var sphereCentreUnity = SimToUnity(sphereCentreBodyFixed);
                var worldCentre = referencePos + sphereCentreUnity;
                var radius = (float)sphere.RadiusMetres + skinWidthMetres;

                // Position the probe sphere at this location.
                _probeSphere.transform.position = worldCentre;
                _probeSphere.radius = radius;

                // Check for overlaps with facility colliders.
                var hits = Physics.OverlapSphere(worldCentre, radius, collisionMask);
                if (hits.Length == 0)
                    continue;

                if (logThisFrame)
                    Debug.Log($"[Periapsis] Probe: sphere at ({worldCentre.x:F2},{worldCentre.y:F2}," +
                              $"{worldCentre.z:F2}) r={radius:F2} hit {hits.Length} colliders");

                // For each overlapping collider, compute penetration to get the contact normal.
                // Find the deepest penetration across all colliders for this sphere.
                float bestDistance = 0;
                Vector3 bestDirection = default;
                Collider bestCollider = null;

                foreach (var hitCollider in hits)
                {
                    // Plan 042b Block 6: no name matching. Ground surfaces are excluded at build time
                    // by FacilityCollisionBuilder, which knows what it is building; matching on
                    // "ground"/"pad"/"launch"/... also silently disabled contact with the launch pad's
                    // own structures, and it reintroduced the very heuristic 042 Block 1 removed from
                    // PartLoader.
                    if (FacilityCollisionBuilder.IsGroundSurface(hitCollider))
                        continue;

                    Vector3 direction;
                    float distance;

                    if (Physics.ComputePenetration(
                        _probeSphere, worldCentre, Quaternion.identity,
                        hitCollider, hitCollider.transform.position, hitCollider.transform.rotation,
                        out direction, out distance))
                    {
                        // Skip tiny penetrations — these are numerical noise.
                        // Use 1mm threshold, not a large deadband (which causes limit cycles).
                        if (distance < 0.001f)
                            continue;

                        if (distance > bestDistance)
                        {
                            bestDistance = distance;
                            bestDirection = direction;
                            bestCollider = hitCollider;
                        }
                    }
                }

                if (bestCollider != null)
                {
                    // Convert from Unity world to body-fixed sim.
                    // We stayed in body-fixed frame throughout, so just axis-swap (no rotation).
                    var contactPointBodyFixed = UnityToSim(worldCentre);
                    var contactNormalBodyFixed = UnityToSim(bestDirection);

                    contacts.Add(new ObstacleContact(
                        PointBodyFixed: contactPointBodyFixed,
                        NormalBodyFixed: contactNormalBodyFixed.Normalized,
                        OverlapDepth: bestDistance));

                    if (logThisFrame)
                        Debug.Log($"[Periapsis] Probe: deepest penetration on '{bestCollider.name}' " +
                                  $"dir=({bestDirection.x:F2},{bestDirection.y:F2},{bestDirection.z:F2}) " +
                                  $"depth={bestDistance:F3}");
                }
            }

            // One-shot diagnostic: log the sphere configuration and compare with old bounding sphere.
            if (!_loggedFirstRun && spheres.Count > 0)
            {
                _loggedFirstRun = true;
                var diagSb = new System.Text.StringBuilder();
                diagSb.AppendLine("[Periapsis] Probe FIRST RUN diagnostic:");
                diagSb.AppendLine($"  Spheres: {spheres.Count} (per-part mode)");
                diagSb.AppendLine($"  RefPos: ({referencePos.x:F2},{referencePos.y:F2},{referencePos.z:F2})");

                // Log each per-part sphere and what it hits
                int totalHits = 0;
                foreach (var s in spheres)
                {
                    var sc = attitude.Rotate(s.CentreBodyMetres);
                    var su = SimToUnity(sc);
                    var wc = referencePos + su;
                    var r = (float)s.RadiusMetres + skinWidthMetres;
                    var hits = Physics.OverlapSphere(wc, r, collisionMask);
                    totalHits += hits.Length;
                    var hitNames = "";
                    foreach (var h in hits) hitNames += h.name + " ";
                    diagSb.AppendLine(string.Format(
                        "  Sphere ctr({0:F2},{1:F2},{2:F2}) r={3:F2}: {4} hits{5}",
                        wc.x, wc.y, wc.z, r, hits.Length,
                        hits.Length > 0 ? " [" + hitNames.Trim() + "]" : " [clear]"));
                }
                diagSb.AppendLine($"  Total per-part hits: {totalHits}");

                // Compare: old single bounding sphere at CoM (what the old code would have used)
                float oldR = 0;
                foreach (var s in spheres)
                {
                    var d = SimToUnity(s.CentreBodyMetres).magnitude + (float)s.RadiusMetres;
                    if (d > oldR) oldR = d;
                }
                if (oldR > 0)
                {
                    var oldHits = Physics.OverlapSphere(referencePos, oldR + skinWidthMetres, collisionMask);
                    var oldNames = "";
                    foreach (var h in oldHits) oldNames += h.name + " ";
                    diagSb.AppendLine(string.Format(
                        "  OLD bounding sphere at CoM r={0:F2}: {1} hits [{2}]",
                        oldR + skinWidthMetres, oldHits.Length, oldNames.Trim()));
                }

                Debug.Log(diagSb.ToString());
            }

            // Plan 042b Block 2: hand the contacts over as pending state. The session applies them at
            // the head of its next Step, ahead of ApplySurfaceHold. Reporting an empty set matters as
            // much as a non-empty one — it is how the session learns the craft has left a surface it
            // was resting on — so this call is unconditional.
            if (logThisFrame && contacts.Count > 0)
                Debug.Log($"[Periapsis] Probe: reporting {contacts.Count} contacts to session.");
            session.ReportFacilityContacts(contacts, collisionReady: true);
        }

        /// <summary>Reset diagnostic state (e.g. on respawn or scene change).</summary>
        public void ResetDiagnostics()
        {
            _loggedReady = false;
            _frameCounter = 0;
            _loggedFirstRun = false;
        }

        /// <summary>
        /// Sim (Z-up) → Unity (Y-up). Duplicated from FlightGroundCollider — see that file's
        /// class remarks on why these two components must not share a converter.
        /// </summary>
        private static Vector3 SimToUnity(Vec3 v) => new Vector3((float)v.X, (float)v.Z, (float)v.Y);

        /// <summary>Unity (Y-up) → sim (Z-up).</summary>
        private static Vec3 UnityToSim(Vector3 v) => new Vec3(v.x, v.z, v.y);
    }
}
