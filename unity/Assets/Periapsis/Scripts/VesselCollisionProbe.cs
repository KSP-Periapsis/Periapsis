// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Per-frame swept collision check of the active vessel's collision spheres against the facility
    /// collision layer (plan 044). Reports contacts to the session via
    /// <see cref="DemoFreePlaySession.ReportFacilityContacts"/> and a supporting-surface query via
    /// <see cref="DemoFreePlaySession.ReportSupportingSurface"/>.
    ///
    /// <para>Uses <c>Physics.SphereCast</c> from the vessel's last known-clear pose to the current
    /// pose — the craft never enters geometry, so there is no penetration to recover from. The
    /// previous overlap-and-recover approach (ComputePenetration + 1 mm filter + probe sphere) was
    /// the root cause of the roof-fall-through and resting-surface-not-recorded defects.</para>
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class VesselCollisionProbe : MonoBehaviour
    {
        [Header("Detection")]
        [Tooltip("Extra radius added to each sphere for skin-width tolerance (metres).")]
        public float skinWidthMetres = 0.05f;

        [Tooltip("Log diagnostic info every N frames (0 = disabled).")]
        public int diagnosticLogEveryNFrames = 0;

        [Header("Support query")]
        [Tooltip("How far below the lowest sphere centre the support cast extends (metres).")]
        public float supportCastExtraMetres = 5f;

        [Tooltip("Radius of the support-query cast sphere (metres). Small to avoid catching walls.")]
        public float supportCastRadiusMetres = 0.5f;

        [Tooltip("Minimum dot(hitNormal, localUp) for a support hit to count — rejects vertical faces.")]
        public float supportMinNormalDotUp = 0.5f;

        [Header("Teleport")]
        [Tooltip("If the vessel root moves more than this between clear frames, re-seed the last-clear pose (metres).")]
        public float teleportThresholdMetres = 50f;

        private DemoFreePlayHost _host;
        private int _frameCounter;
        private bool _loggedReady;

        // Last-clear pose: the vessel position and attitude (both body-fixed, sim metres / Quat) at
        // which every collision sphere last swept clear. Advanced only when all spheres are clear.
        // Body-fixed, not Unity world: the craft root is pinned at the floating origin, so its
        // transform.position never moves and a sweep between two root positions is always empty.
        private Vec3? _lastClearBodyFixed;
        private Quat? _lastClearAttitude;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        /// <summary>
        /// Measure the vessel's collision spheres against the facility collision layer and report the
        /// result to the session. **Driven explicitly by <see cref="DemoFreePlayHost"/> immediately
        /// after <c>Session.Step</c>**, not by Unity — the ordering relative to the step is this
        /// plan's correctness argument.
        /// </summary>
        public void MeasureAndReport()
        {
            var session = _host != null ? _host.Session : null;
            if (session == null)
                { LastSkipReason = "no session"; return; }

            if (Mathf.Abs(WorldScale.Factor - 1f) > 1e-4f)
                { LastSkipReason = "world scale"; return; }

            if (!session.FacilityCollisionReady)
            {
                if (!_loggedReady)
                {
                    Debug.Log("[Periapsis] Probe: FacilityCollisionReady=false, waiting...");
                    _loggedReady = true;
                }
                { LastSkipReason = "facility not ready"; return; }
            }

            // Plan 221: the site's colliders are posed by the frame the presentation last drew. Before the first frame of
            // this session they stand at their default pose, which agrees with the body-fixed frame only at rotation
            // angle 0 (UT 0). Measured: a world started at UT 11701 got roof and ground hits at bogus places on the
            // first step and every launch crashed (58 m/s). Measure only against a frame drawn for this session's clock.
            if (_host.LastFrame == null || System.Math.Abs(_host.LastFrame.UniversalTime - session.UniversalTime) > 2.0)
                { LastSkipReason = "site not posed for this clock yet"; return; }

            if (!_loggedReady)
            {
                Debug.Log("[Periapsis] Probe: FacilityCollisionReady=true, starting.");
                _loggedReady = true;
            }

            var spheres = session.GetFacilityCollisionSpheres(); // plan 068: wheels and legs use the contact probe
            if (spheres == null || spheres.Count == 0)
                { LastSkipReason = "no spheres"; return; }

            _frameCounter++;
            bool logThisFrame = diagnosticLogEveryNFrames > 0 &&
                                (_frameCounter % diagnosticLogEveryNFrames) == 1;

            if (!session.TryPrimaryPhys(out var phys, out var body))
                { LastSkipReason = "no primary physics"; return; }

            var theta = body.RotationAngleAt(session.UniversalTime);
            // Plan 221: the site's colliders are posed for the last RENDERED frame, so the Unity <-> body-fixed mapping
            // must use that frame's rotation angle, not the session's (one Step later). They differ by one frame of
            // rotation: ~175 m/s x dt at the equator. The first frame after a scene load is long (~0.5 s), which put the
            // facility surfaces ~90 m from where the sim thought they were and wrecked launches that start after UT 0.
            var frameTheta = _host.LastFrame != null ? body.RotationAngleAt(_host.LastFrame.UniversalTime) : theta;
            if (!TryBeginColliderFrame(session, frameTheta))
                { LastSkipReason = "no collider frame"; return; }

            // Plan 099: sphere offsets are rotated in the body-fixed frame (as QueryContactSurfaces does) and mapped
            // with BodyFixedDirectionToWorld. The inertial attitude swung every offset about the spin axis by theta
            // in surface view, and skipped the parent transform in inertial view; a jump in theta read as a sweep.
            var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
            var currentBodyFixed = BodyFixedFrame.FromInertial(phys.Position, theta);
            var referencePos = BodyFixedToWorld(currentBodyFixed);

            // Seed last-clear pose on first frame.
            if (_lastClearBodyFixed == null)
            {
                _lastClearBodyFixed = currentBodyFixed;
                _lastClearAttitude = attitude;
            }

            // Detect teleport (discontinuous jump) and re-seed.
            if ((currentBodyFixed - _lastClearBodyFixed.Value).Magnitude > teleportThresholdMetres)
            {
                _lastClearBodyFixed = currentBodyFixed;
                _lastClearAttitude = attitude;
            }

            var lastClearPos = BodyFixedToWorld(_lastClearBodyFixed.Value);
            var lastClearAtt = _lastClearAttitude.Value;

            if (logThisFrame)
                Debug.Log($"[Periapsis] Probe: checking {spheres.Count} spheres (swept), " +
                          $"vessel pos={referencePos}, layer mask={FacilityCollisionBuilder.CollisionLayerMask}");

            _touched.Clear();

            // Plan 115: the wheel rays go first, so the roofs they stand on are known before the sweep and the
            // support cast treat them as ground this frame.
            QueryContactSurfaces(session, phys, body);
            // Plan 149: then the hull points' own rays, which add the roofs they stand on to the same set.
            QueryHullSurfaces(session, phys, body);

            LastSweepHit = null;
            var contacts = new List<ObstacleContact>();
            var collisionMask = FacilityCollisionBuilder.CollisionLayerMask;
            bool allClear = true;

            foreach (var sphere in spheres)
            {
                // CentreBodyMetres is ASSEMBLY frame despite its name: convert before the attitude, as every sim reader
                // does. Rotating it raw put an SPH plane's fuselage spheres (along assembly Z) under the runway slab, and
                // the push-back flipped the plane onto its back in the live loop (plan 089).
                var sphereCentreBodyFixed = attitude.Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres));
                var sphereCentreUnity = BodyFixedDirectionToWorld(sphereCentreBodyFixed);
                var currentCentre = referencePos + sphereCentreUnity;

                var lastClearCentreBodyFixed = lastClearAtt.Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres));
                var lastClearCentreUnity = BodyFixedDirectionToWorld(lastClearCentreBodyFixed);
                var clearCentre = lastClearPos + lastClearCentreUnity;

                var radius = (float)sphere.RadiusMetres + skinWidthMetres;

                var delta = currentCentre - clearCentre;
                var sweepDistance = delta.magnitude;

                if (sweepDistance < 1e-6f)
                    continue;

                var sweepDir = delta / sweepDistance;

                if (Physics.SphereCast(clearCentre, radius, sweepDir, out var hit,
                    sweepDistance, collisionMask))
                {
                    if (FacilityCollisionBuilder.IsGroundSurface(hit.collider) || _roofColliders.Contains(hit.collider))
                        continue;

                    allClear = false;
                    NoteTouch(hit.collider);
                    LastSweepHit = $"{hit.collider.name} (part {sphere.PartInstanceId})";
                    LastSweepHitRecord = $"UT {session.UniversalTime:F1}: {hit.collider.name} (part {sphere.PartInstanceId}) sweep {sweepDistance:F3} m, pushBack {Vector3.Dot(clearCentre + sweepDir * hit.distance - currentCentre, hit.normal):F3} m, normal {hit.normal}";

                    var sphereCentreAtImpact = clearCentre + sweepDir * hit.distance;
                    var hitNormal = hit.normal;
                    // Depth the current pose sits past the impact pose, measured along the outward
                    // normal: positive when the craft has moved into the surface.
                    var pushBack = Vector3.Dot(sphereCentreAtImpact - currentCentre, hitNormal);

                    if (pushBack < 0)
                        pushBack = 0;

                    var contactPointBodyFixed = WorldToBodyFixed(hit.point);
                    var contactNormalBodyFixed = WorldDirectionToBodyFixed(hitNormal).Normalized;

                    contacts.Add(new ObstacleContact(
                        PointBodyFixed: contactPointBodyFixed,
                        NormalBodyFixed: contactNormalBodyFixed,
                        OverlapDepth: pushBack,
                        PartInstanceId: sphere.PartInstanceId));

                    if (logThisFrame)
                        Debug.Log($"[Periapsis] Probe: swept hit on '{hit.collider.name}' " +
                                  $"dist={hit.distance:F3} pushBack={pushBack:F3}");
                }
            }

            if (allClear)
            {
                _lastClearBodyFixed = currentBodyFixed;
                _lastClearAttitude = attitude;
            }

            if (logThisFrame && contacts.Count > 0)
                Debug.Log($"[Periapsis] Probe: reporting {contacts.Count} swept contacts to session.");
            session.ReportFacilityContacts(contacts, collisionReady: true);
            LastContacts = contacts;

            LastSkipReason = null;
            QuerySupportSurface(session, spheres, attitude, referencePos, logThisFrame);

            ReportTouchedFacilities(session);
        }

        [Header("Facility biome (plan 213)")]
        [Tooltip("A hull point or the lowest sphere counts as touching a facility surface within this distance of it (metres).")]
        public float touchToleranceMetres = 0.25f;

        // Plan 213: the facilities touched this frame, one entry per contact. A facility is touched when the sweep struck
        // one of its structures, a loaded wheel or leg stands on its slab or roof, a hull point is on it, or the support
        // cast finds it under the lowest sphere. Ground slabs count (the pad and runway are ground-tagged, which is why the
        // sweep skips them); connector pieces carry no FacilityIdentity and open terrain has no collider, so neither counts.
        private readonly List<FacilityIdentity> _touched = new List<FacilityIdentity>();
        private readonly List<string> _touchedNames = new List<string>();

        /// <summary>Plan 213 diagnostic: the facility names the last frame reported as touched (roster order).</summary>
        public IReadOnlyList<string> LastTouchedFacilities => _touchedNames;

        private void NoteTouch(Collider collider)
        {
            var identity = FacilityCollisionBuilder.FacilityOf(collider);
            if (identity != null)
                _touched.Add(identity);
        }

        private void ReportTouchedFacilities(DemoFreePlaySession session)
        {
            _touched.Sort((a, b) => a.RosterIndex.CompareTo(b.RosterIndex));
            _touchedNames.Clear();
            foreach (var identity in _touched)
                _touchedNames.Add(identity.FacilityName);
            session.ReportFacilityTouch(_touchedNames);
        }

        [Header("Contact surfaces (plan 069)")]
        [Tooltip("How far above each element's anchor its surface ray starts (metres), so an anchor already below a slab top still sees it.")]
        public float contactRayLiftMetres = 1f;

        [Tooltip("Extra length past travel + radius for each element's surface ray (metres).")]
        public float contactRayMarginMetres = 0.5f;

        private readonly RaycastHit[] _contactHits = new RaycastHit[16];

        // Plan 115: the non-ground facility colliders (building roofs) a wheel or leg ray stands on this frame. The
        // sweep and the support cast skip them, so the wheels hold the craft instead of the rigid rest.
        private readonly HashSet<Collider> _roofColliders = new HashSet<Collider>();

        /// <summary>
        /// Plan 116 diagnostic: why the last <see cref="MeasureAndReport"/> stopped before reporting, or null when it ran
        /// through. A skip reports nothing, and the session keeps its previous resting surface.
        /// </summary>
        public string LastSkipReason { get; private set; }

        /// <summary>Plan 116 diagnostic: what the last support cast found ("collider r=radius"), or "none", or a filter reason.</summary>
        public string LastSupport { get; private set; }

        /// <summary>The facility collider the last sweep struck, or null when it swept clear (plan 069 diagnostic).</summary>
        public string LastSweepHit { get; private set; }

        // Plan 263: what the last measurement reported to the session, kept so the shadow run can compare it with the engine-free probe's
        // result for the same frame (PeriapsisHarness). Diagnostics only; nothing reads them in the game.

        /// <summary>The site surface reported under each contact element on the last frame, or null when there were no elements.</summary>
        public ContactSurfaceHit?[] LastSiteHits { get; private set; }

        /// <summary>The roof plane reported on the last frame, or null.</summary>
        public ContactSurfaceHit? LastRoofPlane { get; private set; }

        /// <summary>The hull-point surfaces reported on the last frame, or null when there were no hull points.</summary>
        public ContactSurfaceHit?[] LastHullHits { get; private set; }

        /// <summary>The swept contacts reported on the last frame.</summary>
        public IReadOnlyList<ObstacleContact> LastContacts { get; private set; } = new List<ObstacleContact>();

        /// <summary>The supporting-surface radius reported on the last frame, or null.</summary>
        public double? LastSupportRadius { get; private set; }

        /// <summary>Plan 099 diagnostic: the last swept hit of the session, kept until the next one (not reset per frame).</summary>
        public string LastSweepHitRecord { get; private set; }

        /// <summary>Wall time of the last per-element surface raycasts, ms (plan 069 performance row).</summary>
        public double LastContactRaycastMilliseconds { get; private set; }

        /// <summary>
        /// Plan 069 §B/§D: for each wheel or leg, cast along its suspension axis against the
        /// ground-tagged site colliders only, from its anchor and from a point one frame of ground
        /// travel ahead (the lead ray, so a step up is seen before the wheel reaches its face), and
        /// report the higher hit in body-fixed coordinates. A null entry is "measured, nothing there".
        /// </summary>
        private void QueryContactSurfaces(DemoFreePlaySession session, PhysicsState phys, Periapsis.Sim.Bodies.BodyRecord body)
        {
            _roofColliders.Clear();
            var elements = session.ContactReadouts;
            if (elements.Count == 0)
            {
                session.ReportRoofPlane(null);
                LastSiteHits = null;
                LastRoofPlane = null;
                return;
            }
            var start = System.Diagnostics.Stopwatch.GetTimestamp();

            var theta = body.RotationAngleAt(session.UniversalTime);
            var comBodyFixed = BodyFixedFrame.FromInertial(phys.Position, theta);
            var up = comBodyFixed.Normalized;
            var attitudeBodyFixed = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
            var groundVelocity = BodyFixedFrame.FromInertial(
                phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
            var lead = (groundVelocity - up * Vec3.Dot(groundVelocity, up)) * System.Math.Max(Time.deltaTime, 0.02f);
            var mask = FacilityCollisionBuilder.CollisionLayerMask;

            var hits = new ContactSurfaceHit?[elements.Count];
            ContactSurfaceHit? roofPlane = null;
            var roofRadius = double.MinValue;
            for (var i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var anchor = comBodyFixed + attitudeBodyFixed.Rotate(e.AnchorVesselFrame);
                var axis = attitudeBodyFixed.Rotate(e.AxisVesselFrame).Normalized;
                var length = contactRayLiftMetres + (float)(e.TravelMetres + e.RadiusMetres) + contactRayMarginMetres;
                var direction = BodyFixedDirectionToWorld(axis).normalized;

                RaycastHit? best = null;
                foreach (var origin in new[] { anchor, anchor + lead })
                {
                    var from = BodyFixedToWorld(origin - axis * contactRayLiftMetres);
                    if (TryNearestGroundHit(from, direction, length, mask, out var hit)
                        && (best == null || hit.distance < best.Value.distance))
                        best = hit;
                }

                if (best is { } b)
                {
                    var point = WorldToBodyFixed(b.point);
                    hits[i] = new ContactSurfaceHit(point, WorldDirectionToBodyFixed(b.normal).Normalized, b.collider.name);
                    if (e.InContact)
                        NoteTouch(b.collider);
                    // Plan 115: a hit on a collider that is not ground-tagged is a roof. The highest one is the plane
                    // the session treats as ground for the hull points and the rigid-rest gate.
                    if (!FacilityCollisionBuilder.IsGroundSurface(b.collider))
                    {
                        _roofColliders.Add(b.collider);
                        if (point.Magnitude > roofRadius)
                        {
                            roofRadius = point.Magnitude;
                            roofPlane = hits[i];
                        }
                    }
                }
            }

            session.ReportContactSurfaceHits(hits);
            session.ReportRoofPlane(roofPlane);
            LastSiteHits = hits;
            LastRoofPlane = roofPlane;
            LastContactRaycastMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 /
                                             System.Diagnostics.Stopwatch.Frequency;
        }

        [Tooltip("Plan 149: how far below each hull point its downward surface ray reaches past the lift (metres).")]
        public float hullRayReachMetres = 3f;

        /// <summary>
        /// Plan 149: for each hull point, cast straight down (body-fixed radial) from <see cref="contactRayLiftMetres"/>
        /// above it and report the nearest upward-facing facility hit, so a craft's belly resting on a building top is
        /// seen by the hull contact path. A hit on a collider that is not ground-tagged is a roof: it joins
        /// <c>_roofColliders</c> (the sweep and the support cast skip it, as for plan 115 wheels). Null entry = measured,
        /// nothing. Runs after <see cref="QueryContactSurfaces"/>, which clears the roof set.
        /// </summary>
        private void QueryHullSurfaces(DemoFreePlaySession session, PhysicsState phys, Periapsis.Sim.Bodies.BodyRecord body)
        {
            var points = session.HullPointsVesselFrame;
            if (points.Count == 0)
            {
                LastHullHits = null;
                return;
            }
            var theta = body.RotationAngleAt(session.UniversalTime);
            var comBodyFixed = BodyFixedFrame.FromInertial(phys.Position, theta);
            if (comBodyFixed.Magnitude < 1e-9)
            {
                LastHullHits = null;
                return;
            }
            var up = comBodyFixed.Normalized;
            var attitudeBodyFixed = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            var direction = BodyFixedDirectionToWorld(-up).normalized;
            var length = contactRayLiftMetres + hullRayReachMetres;

            var hits = new ContactSurfaceHit?[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                var point = comBodyFixed + attitudeBodyFixed.Rotate(points[i]);
                var from = BodyFixedToWorld(point + up * contactRayLiftMetres);
                if (!TryNearestGroundHit(from, direction, length, mask, out var hit))
                    continue;
                if (hit.distance <= contactRayLiftMetres + touchToleranceMetres)
                    NoteTouch(hit.collider);
                var roof = !FacilityCollisionBuilder.IsGroundSurface(hit.collider);
                if (roof)
                    _roofColliders.Add(hit.collider);
                hits[i] = new ContactSurfaceHit(
                    WorldToBodyFixed(hit.point), WorldDirectionToBodyFixed(hit.normal).Normalized, hit.collider.name, roof);
            }
            session.ReportHullSurfaceHits(hits);
            LastHullHits = hits;
        }

        /// <summary>
        /// Nearest upward-facing facility hit along the ray (plan 115): a ground-tagged slab, or a roof. Walls are
        /// rejected by the normal test, not by the tag.
        /// </summary>
        private bool TryNearestGroundHit(Vector3 from, Vector3 direction, float length, int mask, out RaycastHit nearest)
        {
            nearest = default;
            var found = false;
            var n = Physics.RaycastNonAlloc(from, direction, _contactHits, length, mask);
            for (var k = 0; k < n; k++)
            {
                var h = _contactHits[k];
                if (Vector3.Dot(h.normal, -direction) < supportMinNormalDotUp)
                    continue;
                if (!found || h.distance < nearest.distance)
                {
                    nearest = h;
                    found = true;
                }
            }
            return found;
        }

        private void QuerySupportSurface(
            DemoFreePlaySession session,
            IReadOnlyList<CollisionSphere> spheres,
            Quat attitude, // body-fixed (plan 099)
            Vector3 referencePos,
            bool logThisFrame)
        {
            if (!session.TryPrimaryPhys(out var phys, out var body))
            {
                LastSupport = "null (path 1)";
                session.ReportSupportingSurface(null);
                LastSupportRadius = null;
                return;
            }

            var theta = body.RotationAngleAt(session.UniversalTime);
            var posBodyFixed = BodyFixedFrame.FromInertial(phys.Position, theta);
            if (posBodyFixed.Magnitude < 1e-9)
            {
                LastSupport = "null (path 2)";
                session.ReportSupportingSurface(null);
                LastSupportRadius = null;
                return;
            }

            var localUpSim = posBodyFixed.Normalized;
            var localUpUnity = BodyFixedDirectionToWorld(localUpSim).normalized;
            var collisionMask = FacilityCollisionBuilder.CollisionLayerMask;

            // Find the lowest sphere centre along local up.
            float lowestProjection = float.MaxValue;
            Vector3 lowestCentre = default;
            float lowestRadius = 0;

            foreach (var sphere in spheres)
            {
                var centreBodyFixed = attitude.Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres));
                var centreUnity = BodyFixedDirectionToWorld(centreBodyFixed);
                var worldCentre = referencePos + centreUnity;
                var proj = Vector3.Dot(worldCentre, localUpUnity);
                if (proj < lowestProjection)
                {
                    lowestProjection = proj;
                    lowestCentre = worldCentre;
                    lowestRadius = (float)sphere.RadiusMetres + skinWidthMetres;
                }
            }

            var castOrigin = lowestCentre;
            var castDistance = lowestRadius + supportCastExtraMetres;

            if (Physics.SphereCast(castOrigin, supportCastRadiusMetres, -localUpUnity,
                out var hit, castDistance, collisionMask))
            {
                // Plan 213: the hit is touching when the sphere's surface is within the tolerance of the lowest sphere's.
                if (hit.distance + supportCastRadiusMetres <= lowestRadius + touchToleranceMetres)
                    NoteTouch(hit.collider);
                if (FacilityCollisionBuilder.IsGroundSurface(hit.collider) || _roofColliders.Contains(hit.collider))
                {
                    LastSupport = "null (path 3)";
                    session.ReportSupportingSurface(null);
                LastSupportRadius = null;
                    return;
                }

                var normalDotUp = Vector3.Dot(hit.normal, localUpUnity);
                if (normalDotUp < supportMinNormalDotUp)
                {
                    LastSupport = "null (path 4)";
                    session.ReportSupportingSurface(null);
                LastSupportRadius = null;
                    return;
                }

                var supportRadius = WorldToBodyFixed(hit.point).Magnitude;

                if (logThisFrame)
                    Debug.Log($"[Periapsis] Probe: support hit on '{hit.collider.name}' " +
                              $"radius={supportRadius:F3} m");

                LastSupport = hit.collider.name + " r=" + supportRadius.ToString("F3");
                session.ReportSupportingSurface(supportRadius);
                LastSupportRadius = supportRadius;
            }
            else
            {
                LastSupport = "none";
                session.ReportSupportingSurface(null);
                LastSupportRadius = null;
            }
        }

        /// <summary>Reset diagnostic state (e.g. on respawn or scene change).</summary>
        public void ResetDiagnostics()
        {
            _loggedReady = false;
            _frameCounter = 0;
            _lastClearBodyFixed = null;
            _lastClearAttitude = null;
            _roofColliders.Clear();
        }

        // ---- Collider frame -------------------------------------------------------------------
        // Facility colliders live under the KSC anchor, which DemoFreePlayHost re-places every
        // LateUpdate to follow the floating origin, and Physics.autoSyncTransforms is off, so the
        // physics scene only sees those moves at the next simulation step. Sweep endpoints derived
        // from the vessel root (pinned at the origin) therefore disagreed with where the colliders
        // physically were by up to several frames of motion, and the craft tunnelled through roofs.
        // Instead: sync, then express body-fixed positions relative to the anchor, whose pose is by
        // construction the pad's body-fixed position in the same frame as its child colliders.

        private Transform _frameAnchor;
        private Vec3 _framePadBodyFixed;
        private double _frameTheta;
        private bool _frameInertial;

        private bool TryBeginColliderFrame(DemoFreePlaySession session, double theta)
        {
            _frameAnchor = _host.KscTransform;
            if (_frameAnchor == null)
                return false;
            Physics.SyncTransforms();
            _framePadBodyFixed = session.PadBodyFixedPosition;
            _frameTheta = theta;
            // Surface/rover views co-rotate with the body (plan 041); other views are inertial.
            _frameInertial = session.EffectiveViewMode is not (FlightViewMode.Surface or FlightViewMode.Rover);
            return true;
        }

        private Vector3 BodyFixedDirectionToWorld(Vec3 d)
        {
            if (_frameInertial)
                d = BodyFixedFrame.ToInertial(d, _frameTheta);
            var v = SimToUnity(d);
            var parent = _frameAnchor.parent;
            return parent != null ? parent.TransformVector(v) : v;
        }

        private Vec3 WorldDirectionToBodyFixed(Vector3 v)
        {
            var parent = _frameAnchor.parent;
            var d = UnityToSim(parent != null ? parent.InverseTransformVector(v) : v);
            return _frameInertial ? BodyFixedFrame.FromInertial(d, _frameTheta) : d;
        }

        private Vector3 BodyFixedToWorld(Vec3 bodyFixed) =>
            _frameAnchor.position + BodyFixedDirectionToWorld(bodyFixed - _framePadBodyFixed);

        private Vec3 WorldToBodyFixed(Vector3 world) =>
            _framePadBodyFixed + WorldDirectionToBodyFixed(world - _frameAnchor.position);

        private static Vector3 SimToUnity(Vec3 v) => new Vector3((float)v.X, (float)v.Z, (float)v.Y);
        private static Vec3 UnityToSim(Vector3 v) => new Vec3(v.x, v.z, v.y);
    }
}
