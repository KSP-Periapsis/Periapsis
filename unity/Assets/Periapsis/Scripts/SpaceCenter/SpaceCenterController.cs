// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Periapsis.Sim.Math;
using Periapsis.Data.Scene;
using Periapsis.Data.Model;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Owner of the Space Center hub site (plan 036d): data-driven facility structures, each
    /// carrying its own ground mesh from the corpus (no separate procedural apron — the facility
    /// geometry itself provides the ground it sits on). The site is positioned so the data-derived
    /// LaunchPad_spawn marker lands on the session pad. Does not re-implement mode entry —
    /// <see cref="DemoFreePlayHost.EnterSpaceCenterMode"/> already pins Factor to ceiling, freezes
    /// the session, and starts HubCameraOrbit. This controller attaches its contents to
    /// <see cref="DemoFreePlayHost.KscTransform"/> once that anchor exists.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class SpaceCenterController : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private SpaceCenterUI _ui;
        private Transform _siteRoot;
        private readonly List<InteractiveMarker> _markers = new List<InteractiveMarker>();
        private bool _markersInteractive;

        /// <summary>
        /// Site yaw rotation in degrees (the free parameter absorbing the compass question,
        /// docs/00 item 25 / docs/17 §7.3). Set to 90 from direct visual observation in the
        /// Editor (036d in-Editor verification) — the site was rotated 90° from the correct
        /// compass orientation; positive values here are clockwise about the local vertical,
        /// matching Unity's own +Y rotation convention (rotates local +Z toward +X).
        /// </summary>
        [SerializeField]
        private float siteYawDegrees = 90f;

        /// <summary>Whether to show occlusion geometry by default (false = hidden).</summary>
        [SerializeField]
        private bool showOcclusionGeometry = false;

        /// <summary>When true, the hub camera retargets to the FlagPole structure once it exists (plan 037).</summary>
        [SerializeField]
        private bool focusCameraOnFlagPole = true;

        /// <summary>Look-at height above the flag-pole base, in metres (plan 037).</summary>
        [SerializeField]
        private float flagPoleLookHeight = 10f;

        /// <summary>True when the site's structures exist in the scene.</summary>
        public bool HasVisibleSite => _siteRoot != null && _structureGo.Count > 0;

        /// <summary>Outcome of trying to build the priority landing surface — see <see cref="LaunchSurfaceReadiness"/>.</summary>
        private enum PrioritySurfaceOutcome { Pending, Built, Failed, NothingToBuild }

        private PrioritySurfaceOutcome _prioritySurfaceOutcome = PrioritySurfaceOutcome.Pending;

        /// <summary>
        /// Roster node name to build first and unthrottled — the facility the active vessel is
        /// actually sitting on ("LaunchPad" or "Runway"), set once by <see cref="RequestPrioritySurface"/>
        /// before the anchor exists. Null means "no particular surface" (hub entry, resume): the
        /// roster still builds pad-first as before, just without an early unthrottled node.
        /// </summary>
        private string _prioritySurfaceNodeName;

        /// <summary>
        /// Tell this controller which facility to build first, unthrottled, once the site exists.
        /// Called by <see cref="DemoFreePlayHost"/> right after resolving <see
        /// cref="Periapsis.UnityIntegration.WorldState.LastLaunchSite"/> for this flight, before
        /// the anchor (and therefore the site) has necessarily been placed yet — so this only
        /// records the request; <see cref="LaunchSurfaceReadiness"/> reports what happened once
        /// building actually runs. Safe to call before Awake has attached this component's own
        /// state (it only writes a field).
        /// </summary>
        public void RequestPrioritySurface(string facilityNodeName)
        {
            _prioritySurfaceNodeName = facilityNodeName;
        }

        /// <summary>
        /// Whether the requested priority surface (<see cref="RequestPrioritySurface"/>) is
        /// resolved one way or another: built, failed, or there was nothing to build (no request,
        /// no catalogue, or the node does not exist in this roster). A caller polling this should
        /// treat every outcome as "stop waiting" — <c>Failed</c>/<c>NothingToBuild</c> are not
        /// reasons to hold the vessel hidden forever, only <c>Pending</c> is.
        /// </summary>
        public bool IsLaunchSurfaceResolved => _prioritySurfaceOutcome != PrioritySurfaceOutcome.Pending;

        /// <summary>Whether the priority surface actually got built (only meaningful once <see cref="IsLaunchSurfaceResolved"/> is true).</summary>
        public bool LaunchSurfaceBuilt => _prioritySurfaceOutcome == PrioritySurfaceOutcome.Built;

        /// <summary>Disable pad/VAB hover immediately on hub → flight (same frame as the click).</summary>
        public void SetFlightMode()
        {
            SetMarkersInteractive(false);
        }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _ui = GetComponent<SpaceCenterUI>();
            if (_ui == null)
                _ui = gameObject.AddComponent<SpaceCenterUI>();
        }

        void Update()
        {
            // Site root is placed a few frames after hub entry (BodyRenderer builds transforms
            // in LateUpdate at -10, we have no ordering guarantee). Poll until the anchor exists.
            TryAttachSiteRoot();
            SetMarkersInteractive(WorldState.CurrentMode == WorldMode.SpaceCenter);
            RetargetFlagPole();
        }

        /// <summary>
        /// Point the hub camera at the flag pole whenever one exists. Self-healing, not
        /// build-once: <see cref="DemoFreePlayHost.EnterSpaceCenterMode"/> re-initialises the
        /// hub orbit to the anchor on every hub entry (boot and return-to-hub), so the retarget
        /// must be re-applied rather than done once when the structure first builds. Harmless
        /// every frame — the no-op check exits the moment the pole already is the target.
        /// </summary>
        private void RetargetFlagPole()
        {
            if (!focusCameraOnFlagPole)
                return;
            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
                return;
            if (_host == null || _host.KscTransform == null)
                return;
            if (!_structureGo.TryGetValue("FlagPole", out var pole) || pole == null)
                return;

            var hubOrbit = _host.KscTransform.GetComponent<HubCameraOrbit>();
            if (hubOrbit == null || !hubOrbit.enabled)
                return;
            if (hubOrbit.Target == pole.transform)
                return;
            hubOrbit.Initialize(pole.transform, flagPoleLookHeight);
        }

        /// <summary>Entry point — build terrain and structures once the anchor exists.</summary>
        private void OnAnchorReady()
        {
            try
            {
                // Resolve pad body by id (not indexing — bodies list is not keyed).
                var world = _host.Session.World;
                var padBodyId = _host.Session.PadBodyId;
                Periapsis.Sim.Bodies.BodyRecord? body = null;
                double radiusMetres = 0;
                foreach (var b in world.Bodies)
                {
                    if (b.Id != padBodyId) continue;
                    body = b;
                    radiusMetres = b.EquatorialRadius ?? 0;
                    break;
                }

                if (body == null || radiusMetres <= 0)
                {
                    Debug.LogWarning($"[Periapsis] SC: padBodyId={padBodyId} not found or has no radius");
                    return;
                }
                var rec = body.Value;

                StartCoroutine(BuildStructuresCoroutine(rec, radiusMetres));
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] SC: failed during initialization: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void TryAttachSiteRoot()
        {
            if (_siteRoot != null || _host?.KscTransform == null)
                return;

            // Wait until the anchor has been placed. Gate on the host's placed flag, NOT on the
            // anchor's world position being non-zero: the anchor is camera-relative now, so in hub
            // mode (origin pinned to the pad) and in flight mode with a craft parked at the pad it
            // legitimately sits at ≈0, and a magnitude test would spin here forever.
            if (!_host.KscAnchorPlaced)
                return;

            // Plan 252: the game's tier first. The pad-marker anchoring below and the build in OnAnchorReady must use
            // the same tier, or the site sits at one tier's marker height while showing another tier's pad.
            facilityTier = ActiveGameFacilityTier(facilityTier);

            var contentService = FindFirstObjectByType<ContentRootService>();
            var installRoot = contentService?.Roots?.InstallRoot;
            if (installRoot != null)
                FacilityDataLoader.EnsureCatalog(installRoot);

            _siteRoot = new GameObject("KSC_Site").transform;
            _siteRoot.SetParent(_host.KscTransform, false);

            // Fit _siteRoot's own scale immediately, synchronously — not only in LateUpdate.
            // MetresToSiteLocal (used below and by every child position this frame) divides by
            // _siteRoot.lossyScale; if that scale changed *after* those positions were computed
            // (as it would on the first LateUpdate otherwise), every already-placed child's world
            // position would silently shift once the site root's scale caught up. LateUpdate's own
            // call keeps this correct as WorldScale.Factor changes later; this one makes today's
            // build correct too.
            FitWorldScale(_siteRoot, Vector3.one * Mathf.Max(WorldScale.Factor, 1e-12f));

            // siteYawDegrees is the one free parameter absorbing docs/00 item 25's unresolved
            // compass question (docs/17 §7.3). Applied once, to the whole site, before any
            // facility is placed under it.
            _siteRoot.localRotation = Math.Abs(siteYawDegrees) > 1e-6f
                ? Quaternion.AngleAxis(siteYawDegrees, Vector3.up)
                : Quaternion.identity;

            // Anchor the site by its pad marker, not by its centre (036d's load-bearing decision).
            // PlaceKscAnchor already put the anchor exactly at the session pad. So instead of
            // computing where the pad "should" be from the site, we position the site so that its
            // own data-derived LaunchPad_spawn marker lands back on the anchor's own origin —
            // i.e. _siteRoot.localPosition = -(siteRoot.localRotation * markerOffsetInSiteFrame),
            // converted from metres into the ANCHOR's local units. This is deliberately NOT
            // MetresToSiteLocal: that helper divides by _siteRoot's own lossyScale, which is
            // correct for a *child* of _siteRoot (a building) but wrong here — _siteRoot.localPosition
            // is relative to its parent, KscTransform, whose lossyScale is the body mesh's huge
            // ~2×radius×Factor value (was 1,200,000 in the run that first exposed this), not
            // _siteRoot's own (~1). Dividing by the wrong scale left a few-hundred-metre offset
            // un-shrunk, so Unity multiplied it back up by 1.2 million composing to world space —
            // the exact ~509,000,000-unit site position that made every building's geometry
            // vanish (visible in the hierarchy, nothing on screen: precisely the symptom of a
            // float32 world position too large for its vertices to survive transformation).
            _siteRoot.localPosition = Vector3.zero;
            if (FacilityDataLoader.IsLoaded)
            {
                var markerOffsetMetres = FindLaunchPadSpawnOffsetMetres();
                if (markerOffsetMetres.HasValue)
                {
                    var rotated = _siteRoot.localRotation * markerOffsetMetres.Value;
                    var anchorLossy = _host.KscTransform.lossyScale;
                    _siteRoot.localPosition = new Vector3(
                        -rotated.x / Mathf.Max(Mathf.Abs(anchorLossy.x), 1e-12f),
                        -rotated.y / Mathf.Max(Mathf.Abs(anchorLossy.y), 1e-12f),
                        -rotated.z / Mathf.Max(Mathf.Abs(anchorLossy.z), 1e-12f));
                    Debug.Log($"[Periapsis] SC: pad-marker anchoring applied, offset={markerOffsetMetres.Value}, "
                              + $"anchorLossyScale={anchorLossy}, siteRoot.localPosition={_siteRoot.localPosition}");
                }
                else
                {
                    Debug.LogWarning("[Periapsis] SC: LaunchPad_spawn marker not found — site root "
                                      + "left at the anchor's own position (uncorrected).");
                }
            }
            else
            {
                Debug.LogWarning("[Periapsis] SC: facility catalogue not loaded — site root left "
                                  + "at the anchor's own position (uncorrected).");
            }

            // Build terrain and structures now that the anchor exists.
            OnAnchorReady();
        }

        /// <summary>
        /// The LaunchPad_spawn marker's position in the site's own (un-yawed) local frame, in
        /// metres: the LaunchPad facility node's own placement composed with the marker's offset
        /// within its <see cref="facilityTier"/> prefab (docs/17 §5.1's "every Facility child is at
        /// the origin with identity rotation, so the frame composes trivially"). Different tiers'
        /// markers sit at genuinely different offsets (docs/17 §7.1's own table shows
        /// LaunchPadLevel1 and LaunchPadLevel2 disagreeing), so this must track the same tier
        /// BuildStructures actually built, not always tier 1. Null if the roster, tier prefab or
        /// marker cannot be found — the caller falls back to leaving the site uncorrected rather
        /// than guessing.
        /// </summary>
        private Vector3? FindLaunchPadSpawnOffsetMetres()
        {
            return FacilityDataLoader.TryGetSpawnMarkerSiteOffsetMetres(
                "LaunchPad", facilityTier, "LaunchPad_spawn", null, out var offset)
                ? offset
                : (Vector3?)null;
        }

        /// <summary>
        /// The tier this site is built at. Flight needs it to place a runway launch at the same
        /// height as the runway it actually draws.
        /// </summary>
        public int FacilityTier => facilityTier;

        // -----------------------------------------------------------------------
        // Structures (data-driven from facility catalogue)
        // -----------------------------------------------------------------------

        // No separate procedural ground: every facility carries its own ground mesh from the
        // corpus (e.g. "AC_lev1_groundplane", "RnD_lev1_groundPlane", "SPH_1_ground" — visible in
        // the hierarchy dumps that verified this milestone), so a flat apron disc under the whole
        // site was both redundant and a visible mismatch against the real ground meshes' own
        // shading. Removed rather than kept "just in case" — nothing in this file assumes it
        // still exists once it's gone (checked DestroySite, LateUpdate below; the camera's ground clamp is HubCameraOrbit's).

        private readonly Dictionary<string, GameObject> _structureGo = new();

        /// <summary>What clicking a facility's marker does (plan 037).</summary>
        private enum FacilityAction
        {
            None,            // built, but not a click target
            LaunchPad,       // resume flight, or open the craft picker if nothing is flying
            VesselEditor,    // VAB / SPH → the editor scene
            TrackingStation, // map view over the active vessel
            Notice,          // built; click shows a "not implemented yet" notice
        }

        // Facility roster name -> click behaviour (plan 037), replacing 036d's two-entry
        // MarkerIdByFacilityName (marker id) table. Every other facility node is built but
        // carries no InteractiveMarker. FlagPole, Crawlerway and the connector pieces are
        // deliberately not click targets. The action switch lives in this controller, not
        // in the marker.
        private static readonly Dictionary<string, FacilityAction> FacilityActionByName = new()
        {
            { "VehicleAssemblyBuilding", FacilityAction.VesselEditor },
            { "SpaceplaneHangar", FacilityAction.VesselEditor },
            { "LaunchPad", FacilityAction.LaunchPad },
            { "TrackingStation", FacilityAction.TrackingStation },
            { "MissionControl", FacilityAction.Notice },
            { "ResearchAndDevelopment", FacilityAction.Notice },
            { "Administration", FacilityAction.Notice },
            { "AstronautComplex", FacilityAction.Notice },
            { "Runway", FacilityAction.Notice },
        };

        /// <summary>
        /// Which upgrade tier to build (1-3). Plan 252: read from the active game's <c>game.json</c>
        /// (<see cref="Periapsis.Sim.Save.GameInfo.FacilityTier"/>) when the site is built; this serialized value is only
        /// the fallback when no game is active.
        /// </summary>
        [SerializeField]
        [Range(1, 3)]
        private int facilityTier = 3;

        /// <summary>Result of one <see cref="BuildStructuresCoroutine"/> run (plan 183): how many roster nodes came from a prewarmed template (warm) versus the cold extract path, and the wall-clock cost.</summary>
        public readonly struct SiteBuildResult
        {
            public readonly int WarmNodes;
            public readonly int ColdNodes;
            public readonly double Milliseconds;
            public readonly int Frames;
            public readonly int ObjectsBuilt;

            public SiteBuildResult(int warmNodes, int coldNodes, double milliseconds, int frames, int objectsBuilt)
            {
                WarmNodes = warmNodes;
                ColdNodes = coldNodes;
                Milliseconds = milliseconds;
                Frames = frames;
                ObjectsBuilt = objectsBuilt;
            }
        }

        /// <summary>The last finished site build this session, or null if none has finished yet. Survives scene loads.</summary>
        public static SiteBuildResult? LastSiteBuild { get; private set; }

        /// <summary>Per-frame time budget for progressive structure building (docs/plans/036d block 9/10).</summary>
        private const float StructureBuildMillisecondsPerFrame = 8f;

        /// <summary>
        /// Build one GameObject per facility roster node, at <see cref="facilityTier"/>, from the data.
        /// Progressive: spreads the roster's extraction+build cost across frames with a millisecond
        /// budget (same pattern as `LoadingSceneManager.RunPartConstructionPhase`) so a cold hub entry
        /// without a prewarm fills the site in rather than freezing for one long frame. The pad is
        /// built first — 036c's own extraction ordering, and what the player is actually looking at —
        /// then the rest of the roster in catalogue order.
        /// </summary>
        private IEnumerator BuildStructuresCoroutine(Periapsis.Sim.Bodies.BodyRecord body, double radiusMetres)
        {
            Debug.Log("[Periapsis] SC: BuildStructures starting (progressive).");
            var buildClock = System.Diagnostics.Stopwatch.StartNew();
            var startFrame = Time.frameCount;
            var warmNodes = 0;
            var coldNodes = 0;

            if (!FacilityDataLoader.IsLoaded)
            {
                Debug.LogWarning("[Periapsis] SC: facility catalogue not loaded — no structures built.");
                _prioritySurfaceOutcome = PrioritySurfaceOutcome.NothingToBuild;
                yield break;
            }

            var catalogue = FacilityDataLoader.Catalogue;
            var built = 0;
            var connectorsBuilt = 0;
            var occlusionNodeCount = 0;

            // Build the surface the player is actually landing ON first, and — unlike everything
            // else below — WITHOUT the per-frame time budget: on a cold entry (no prewarm; see
            // FacilityDataLoader._structureTemplates' remarks on templates) a launch
            // straight from the VAB/SPH used to build all 19 roster nodes at 8 ms/frame in
            // catalogue order, so the runway itself could take several seconds to appear — the
            // player's own vessel sat there with no supporting geometry the whole time. One node,
            // built in one go, is a small, bounded cost; spreading only the REST of the roster
            // (which the player is not standing on) keeps the frame-rate protection this budget
            // exists for.
            var priorityNodeName = _prioritySurfaceNodeName;
            FacilityNode priorityNode = null;
            if (!string.IsNullOrEmpty(priorityNodeName))
            {
                foreach (var n in catalogue.Nodes)
                {
                    if (n.Name == priorityNodeName) { priorityNode = n; break; }
                }
            }

            if (priorityNode != null)
            {
                if (TryBuildFromTemplate(priorityNode, ref built, ref connectorsBuilt, ref occlusionNodeCount))
                {
                    warmNodes++;
                }
                else
                {
                    coldNodes++;
                    // Same split as the main loop below, for the same reason: `yield return`
                    // cannot sit inside a try/catch, so only the synchronous halves are guarded.
                    PendingFacility priorityPending = null;
                    try
                    {
                        priorityPending = PrepareFacility(priorityNode);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[Periapsis] SC: failed to prepare priority surface "
                                       + $"'{priorityNode.Name}': {ex.Message}\n{ex.StackTrace}");
                    }

                    if (priorityPending != null)
                    {
                        yield return PreheatFacilityTextures(priorityPending);

                        try
                        {
                            BuildFacilityNode(priorityNode, priorityPending.Parseds, ref built,
                                ref connectorsBuilt, ref occlusionNodeCount);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogError($"[Periapsis] SC: failed to build priority surface "
                                           + $"'{priorityNode.Name}': {ex.Message}\n{ex.StackTrace}");
                        }
                    }
                }

                _prioritySurfaceOutcome = _structureGo.ContainsKey(priorityNode.Name)
                    ? PrioritySurfaceOutcome.Built
                    : PrioritySurfaceOutcome.Failed;
                Debug.Log($"[Periapsis] SC: priority surface '{priorityNode.Name}' "
                         + $"{(_prioritySurfaceOutcome == PrioritySurfaceOutcome.Built ? "built" : "FAILED to build")} "
                         + "first, unthrottled.");
            }
            else
            {
                // No priority requested (hub entry, resume, or a body with no roster match) — or
                // the requested node genuinely does not exist in this catalogue. Either way there
                // is nothing to wait for, so say so rather than leaving a caller polling forever.
                _prioritySurfaceOutcome = PrioritySurfaceOutcome.NothingToBuild;
                if (!string.IsNullOrEmpty(priorityNodeName))
                {
                    Debug.LogWarning($"[Periapsis] SC: priority surface '{priorityNodeName}' not found "
                                     + "in the facility roster — nothing to prioritise.");
                }
            }

            var frameStopwatch = System.Diagnostics.Stopwatch.StartNew();

            foreach (var node in PadFirstOrder(catalogue.Nodes))
            {
                if (ReferenceEquals(node, priorityNode))
                    continue; // already built above, unthrottled


                if (frameStopwatch.ElapsedMilliseconds > StructureBuildMillisecondsPerFrame)
                {
                    frameStopwatch.Restart();
                    yield return null;
                }

                // Prewarmed fast path: attach the inert template built during the LoadingScene.
                // On a miss (no prewarm — e.g. F5 straight into flight — or a tier other than the
                // default), fall through to the unchanged progressive extract+build below.
                if (TryBuildFromTemplate(node, ref built, ref connectorsBuilt, ref occlusionNodeCount))
                {
                    warmNodes++;
                    continue;
                }
                coldNodes++;

                // Split so no `yield return` sits inside a try: the preheat iterator guards its
                // own synchronous sections, and only the synchronous build is caught here.
                PendingFacility pending;
                try
                {
                    pending = PrepareFacility(node);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Periapsis] SC: failed to prepare '{node.Name}': {ex.Message}\n{ex.StackTrace}");
                    continue;
                }
                if (pending == null) continue;

                // Plan 036e Block 5: decode this node's textures on worker threads while the
                // build stays within the budget, apply (upload) on the main thread, then build.
                // Subsequent runs hit textures/facilities/ blobs, so this is a no-op then.
                yield return PreheatFacilityTextures(pending);

                try
                {
                    BuildFacilityNode(node, pending.Parseds, ref built, ref connectorsBuilt, ref occlusionNodeCount);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Periapsis] SC: failed to build '{node.Name}': {ex.Message}\n{ex.StackTrace}");
                }
            }

            // Plan 042: collision tree is now complete — the probe can start sweeping.
            if (_host != null && _host.Session != null)
                _host.Session.FacilityCollisionReady = true;

            buildClock.Stop();
            LastSiteBuild = new SiteBuildResult(warmNodes, coldNodes, buildClock.Elapsed.TotalMilliseconds,
                Time.frameCount - startFrame, built);
            Debug.Log($"[Periapsis] SC: BuildStructures done — {built} objects built ({connectorsBuilt} paved "
                      + $"connector pieces among them) across {catalogue.Nodes.Count} roster nodes. "
                      + $"{occlusionNodeCount} occlusion nodes found, showOcclusionGeometry={showOcclusionGeometry}. "
                      + $"warm {warmNodes}, cold {coldNodes}, {buildClock.Elapsed.TotalMilliseconds:F0} ms, {Time.frameCount - startFrame} frames.");
        }

        /// <summary>
        /// Yields the roster in build order: the <c>LaunchPad</c> node first (if present), then every
        /// other node in the catalogue's own order. Building the pad first means the player sees their
        /// own vessel's surroundings appear before anything else, even on a cold, unprewarmed entry.
        /// Public static: LoadingSceneManager's Facilities phase iterates the same order so a
        /// prewarmed site assigns the same per-structure tint sequence as this progressive build.
        /// </summary>
        public static IEnumerable<FacilityNode> PadFirstOrder(IReadOnlyList<FacilityNode> nodes)
        {
            FacilityNode pad = null;
            foreach (var node in nodes)
            {
                if (node.Name == "LaunchPad") { pad = node; break; }
            }
            if (pad != null) yield return pad;
            foreach (var node in nodes)
            {
                if (!ReferenceEquals(node, pad)) yield return node;
            }
        }

        /// <summary>
        /// The per-structure tint colour, keyed by the running unit index in build order (facilities
        /// and connector pieces each count once, in <see cref="PadFirstOrder"/> order). Shared by the
        /// progressive BuildFacilityNode and LoadingSceneManager's template prewarm so a prewarmed
        /// site, a progressive one, and any mix of the two are visually identical.
        /// </summary>
        public static Color StructureTint(int index, bool connector)
        {
            var s = connector ? 0.15f : 0.25f;
            var v = connector ? 0.6f : 0.75f;
            return Color.HSVToRGB((index * 0.13f) % 1f, s, v);
        }

        /// <summary>The single tier prefab reference this site will build for a tiered facility node.</summary>
        private (int FileId, long PathId) ChosenTierRef(FacilityNode node)
        {
            return facilityTier switch
            {
                1 => node.Tiers.Tier1,
                2 => node.Tiers.Tier2,
                _ => node.Tiers.Tier3,
            };
        }

        /// <summary>
        /// One roster node's parsed prefabs, ready for texture preheat and synchronous build.
        /// A tiered facility carries its single chosen tier prefab; a connector carries one entry
        /// per referenced ground piece.
        /// </summary>
        private sealed class PendingFacility
        {
            public List<ParsedTierPrefab> Parseds = new List<ParsedTierPrefab>();
        }

        /// <summary>
        /// Extract the prefabs a roster node will build (the chosen tier, or every connector
        /// piece). Data-only — no scene objects are created here, so the coroutine can interleave
        /// texture preheat between preparation and construction.
        /// </summary>
        private PendingFacility PrepareFacility(FacilityNode node)
        {
            var pending = new PendingFacility();

            if (node.Tiers == null)
            {
                if (node.PlacedConnectorRef == null)
                {
                    Debug.LogWarning($"[Periapsis] SC: '{node.Name}' has no tier array — skipped.");
                    return null;
                }

                // Plan 223: one piece per connector, placed by the node (see FacilityNode.PlacedConnectorRef).
                foreach (var pieceRef in new[] { node.PlacedConnectorRef.Value })
                {
                    var piece = FacilityDataLoader.ExtractTierPrefab(pieceRef);
                    if (piece.RootNode == null)
                    {
                        Debug.LogWarning($"[Periapsis] SC: connector '{node.Name}' piece did not resolve — skipped.");
                        continue;
                    }
                    pending.Parseds.Add(piece);
                }

                return pending.Parseds.Count > 0 ? pending : null;
            }

            var tierRef = ChosenTierRef(node);
            var tierPrefab = FacilityDataLoader.ExtractTierPrefab(tierRef);
            if (tierPrefab.RootNode == null)
            {
                Debug.LogWarning($"[Periapsis] SC: '{node.Name}' tier-{facilityTier} prefab did not resolve — skipped.");
                return null;
            }

            pending.Parseds.Add(tierPrefab);
            return pending;
        }

        /// <summary>
        /// Decode and apply the pending facility's textures: each unique texture reference runs on
        /// a thread-pool worker (blob-cache-checked, decode+persist on miss), and once every task
        /// completes the results are uploaded on the main thread. Yields one frame per miss while
        /// workers run, so the frame budget is preserved.
        /// </summary>
        private IEnumerator PreheatFacilityTextures(PendingFacility pending)
        {
            var texRefs = new List<FacilityModelExtractor.TextureReference>();
            foreach (var p in pending.Parseds)
            {
                if (p.TextureReferences == null) continue;
                foreach (var texRef in p.TextureReferences.Values)
                    texRefs.Add(texRef);
            }

            if (texRefs.Count == 0)
                yield break;

            IReadOnlyList<Task> tasks;
            try
            {
                tasks = FacilityTextureLoader.Preheat(
                    texRefs, FacilityDataLoader.DataDirectory, ContentRootService.Instance?.CacheManager);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Periapsis] SC: texture preheat failed for '{pending.Parseds[0].RootNode.Name}': "
                               + $"{ex.Message}\n{ex.StackTrace}");
                yield break;
            }

            bool done = false;
            while (!done)
            {
                done = true;
                foreach (var task in tasks)
                {
                    if (!task.IsCompleted)
                    {
                        done = false;
                        break;
                    }
                }
                if (!done)
                    yield return null;
            }

            try
            {
                FacilityTextureLoader.ApplyPreheated();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Periapsis] SC: applying preheated facility textures failed: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>Build a single roster node (facility tier or paved connector) into the scene.</summary>
        private void BuildFacilityNode(FacilityNode node, IReadOnlyList<ParsedTierPrefab> parseds,
            ref int built, ref int connectorsBuilt, ref int occlusionNodeCount)
        {
            if (node.Tiers == null)
            {
                // Connector (plan 223): the node's own site placement positions its one drawn piece;
                // the prefab root's transform is shared by all 8 connectors and is not a placement.
                foreach (var parsed in parseds)
                {
                    var pieceGo = new GameObject($"{node.Name}_{parsed.RootNode.Name}");
                    pieceGo.transform.SetParent(_siteRoot, false);
                    ApplyConnectorPlacement(pieceGo.transform, node);

                    var pieceTint = StructureTint(built, connector: true);
                    FacilityModelBuilder.BuildHierarchy(pieceGo.transform, parsed.RootNode, pieceTint, parsed.MaterialsByGoName);

                    // Plan 042: collision for connector pieces too.
                    FacilityCollisionBuilder.BuildCollisionHierarchy(pieceGo.transform, parsed.RootNode);

                    _structureGo[pieceGo.name] = pieceGo;
                    built++;
                    connectorsBuilt++;
                }
                return;
            }

            var tierPrefab = parseds[0];

            var go = new GameObject(node.Name);
            go.transform.SetParent(_siteRoot, false);
            go.transform.localPosition = MetresToSiteLocal(
                new Vector3(node.LocalPosition.X, node.LocalPosition.Y, node.LocalPosition.Z));
            go.transform.localRotation = new Quaternion(
                node.LocalRotation.X, node.LocalRotation.Y, node.LocalRotation.Z, node.LocalRotation.W);
            go.transform.localScale = new Vector3(
                node.LocalScale.X, node.LocalScale.Y, node.LocalScale.Z);

            // Plan 036e: MaterialsByGoName drives real materials (decoded by FacilityTextureLoader
            // in the preheat step above); materials without a main texture fall back to the tint.
            var tint = StructureTint(built, connector: false);
            FacilityModelBuilder.BuildHierarchy(go.transform, tierPrefab.RootNode, tint, tierPrefab.MaterialsByGoName);
            occlusionNodeCount += ApplyOcclusionToggle(go.transform);

            // Plan 042: build collision geometry on the FacilityCollision layer.
            var (authored, fallback) = FacilityCollisionBuilder.BuildCollisionHierarchy(
                go.transform, tierPrefab.RootNode);
            if (authored + fallback > 0)
                Debug.Log($"[Periapsis] SC: collision for '{node.Name}' — " +
                          $"{authored} authored, {fallback} fallback");

            MarkFacility(go, node.Name, built);
            _structureGo[node.Name] = go;
            built++;

            WireFacilityMarkers(go, node, tint);
        }

        /// <summary>
        /// Attach one built facility's marker + behaviour wiring (plan 037 roster). Shared by the
        /// cold BuildFacilityNode path and the prewarmed-template attach path so both produce the
        /// same click targets, label and interactivity.
        /// </summary>
        private void WireFacilityMarkers(GameObject go, FacilityNode node, Color tint)
        {
            if (!FacilityActionByName.TryGetValue(node.Name, out var action))
                return;

            var marker = go.AddComponent<InteractiveMarker>();
            marker.colour = tint;
            marker.labelText = FacilityDataLoader.DisplayNameFor(node.Name) ?? node.Name;
            marker.BindLabelRoot(transform);
            switch (action)
            {
                case FacilityAction.VesselEditor:
                    var facilityName = node.Name;
                    marker.onClick.AddListener(() => OnAssemblyClicked(facilityName));
                    break;
                case FacilityAction.LaunchPad:
                    marker.onClick.AddListener(OnPadClicked);
                    break;
                case FacilityAction.TrackingStation:
                    marker.onClick.AddListener(OnTrackingStationClicked);
                    break;
                case FacilityAction.Notice:
                    var displayName = marker.labelText;
                    marker.onClick.AddListener(() => OnNotImplementedClicked(displayName));
                    break;
            }
            marker.SetInteractive(WorldState.CurrentMode == WorldMode.SpaceCenter);
            _markers.Add(marker);
        }

        /// <summary>
        /// Fast path for a prewarmed roster node: reparent and configure the inert template(s)
        /// built during the LoadingScene's Facilities phase instead of extracting them from
        /// sharedassets9 here. Each template is instantiated (the stored original is never
        /// attached), so the build repeats on every scene load. Returns true when every unit of
        /// the node had a prewarmed template (the facility's chosen tier prefab, or every
        /// connector piece). On a miss nothing is instantiated and the caller falls back to the unchanged progressive
        /// <see cref="PrepareFacility"/> + <see cref="BuildFacilityNode"/> path. Produces the same
        /// scene result as BuildFacilityNode: same GO names, transforms, tints, marker wiring and
        /// occlusion handling — so a mixed warm/cold site is indistinguishable.
        /// </summary>
        private bool TryBuildFromTemplate(FacilityNode node, ref int built, ref int connectorsBuilt,
            ref int occlusionNodeCount)
        {
            if (node.Tiers == null)
            {
                if (node.PlacedConnectorRef == null) return false;
                var pieceRef = node.PlacedConnectorRef.Value;
                if (!FacilityDataLoader.HasStructureTemplate(pieceRef.PathId)) return false;

                var templ = FacilityDataLoader.InstantiateStructureTemplate(pieceRef.PathId);
                if (templ == null) return false;
                AttachConnectorPiece(node, templ, ref built, ref connectorsBuilt);
                return true;
            }

            var tierRef = ChosenTierRef(node);
            if (!FacilityDataLoader.HasStructureTemplate(tierRef.PathId)) return false;

            var facility = FacilityDataLoader.InstantiateStructureTemplate(tierRef.PathId);
            if (facility == null) return false;
            AttachFacilityTemplate(node, facility, ref built, ref occlusionNodeCount);
            return true;
        }

        /// <summary>Attach a prewarmed tiered-facility template under the site root, exactly like the cold path's facility branch.</summary>
        private void AttachFacilityTemplate(FacilityNode node, StructureTemplate templ,
            ref int built, ref int occlusionNodeCount)
        {
            var go = templ.Root;
            go.name = node.Name;
            go.transform.SetParent(_siteRoot, false);
            go.transform.localPosition = MetresToSiteLocal(new Vector3(
                node.LocalPosition.X, node.LocalPosition.Y, node.LocalPosition.Z));
            go.transform.localRotation = new Quaternion(
                node.LocalRotation.X, node.LocalRotation.Y, node.LocalRotation.Z, node.LocalRotation.W);
            go.transform.localScale = new Vector3(
                node.LocalScale.X, node.LocalScale.Y, node.LocalScale.Z);

            // The template was built inactive; activate before adding components so the marker's
            // Awake runs (the same trap BuildHierarchy's own comment warns about).
            go.SetActive(true);

            // Plan 042: build collision geometry for prewarmed templates.
            if (templ.RootNode != null)
            {
                var (authored, fallback) = FacilityCollisionBuilder.BuildCollisionHierarchy(
                    go.transform, templ.RootNode);
                if (authored + fallback > 0)
                    Debug.Log($"[Periapsis] SC: collision for '{node.Name}' (template) — " +
                              $"{authored} authored, {fallback} fallback");
            }

            occlusionNodeCount += ApplyOcclusionToggle(go.transform);
            WireFacilityMarkers(go, node, templ.Tint);

            MarkFacility(go, node.Name, built);
            _structureGo[node.Name] = go;
            built++;
        }

        /// <summary>Plan 213: tag a tiered facility root so the vessel probe can name the building a collider belongs to.</summary>
        private static void MarkFacility(GameObject go, string facilityName, int rosterIndex)
        {
            var identity = go.GetComponent<FacilityIdentity>();
            if (identity == null)
                identity = go.AddComponent<FacilityIdentity>();
            identity.FacilityName = facilityName;
            identity.RosterIndex = rosterIndex;
        }

        /// <summary>Plan 223: a connector piece sits at its roster node's site placement (never the shared prefab root's).</summary>
        private void ApplyConnectorPlacement(Transform t, FacilityNode node)
        {
            t.localPosition = MetresToSiteLocal(new Vector3(node.SitePosition.X, node.SitePosition.Y, node.SitePosition.Z));
            t.localRotation = new Quaternion(node.SiteRotation.X, node.SiteRotation.Y, node.SiteRotation.Z, node.SiteRotation.W);
            t.localScale = Vector3.one;
        }

        /// <summary>Attach a prewarmed connector piece template under the site root, exactly like the cold path's connector branch.</summary>
        private void AttachConnectorPiece(FacilityNode node, StructureTemplate templ,
            ref int built, ref int connectorsBuilt)
        {
            var go = templ.Root;
            go.name = $"{node.Name}_{templ.PieceName}";
            go.transform.SetParent(_siteRoot, false);
            ApplyConnectorPlacement(go.transform, node);
            go.SetActive(true);

            // Plan 042: build collision geometry for prewarmed connector pieces.
            if (templ.RootNode != null)
                FacilityCollisionBuilder.BuildCollisionHierarchy(go.transform, templ.RootNode);

            _structureGo[go.name] = go;
            built++;
            connectorsBuilt++;
        }

        /// <summary>
        /// Hide (or show) every <c>*_occlusion</c> node under a built facility (docs/17 §8.4:
        /// occlusion/proxy geometry under its own Animator, not distance LOD — no facility prefab
        /// can carry a LODGroup at all). Hidden by default so simplified occlusion copies don't
        /// double-draw inside the real building; the toggle exists because the only way to be
        /// sure which is which is to look, per the plan's own note. Returns the count found, so
        /// hiding them is a visible, logged decision rather than a silent omission.
        /// </summary>
        private int ApplyOcclusionToggle(Transform root)
        {
            int count = 0;
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (t != root && t.name.IndexOf("_occlusion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    count++;
                    t.gameObject.SetActive(showOcclusionGeometry);
                    continue; // its children go dark/light with it; no need to recurse further
                }
                foreach (Transform child in t) stack.Push(child);
            }
            return count;
        }

        // -----------------------------------------------------------------------
        // LOD culling and per-frame scale fit
        // -----------------------------------------------------------------------

        // Plan 224: the ground shader maps its detail textures in the site's own metre frame. Published per camera
        // just before it culls, so the matrix matches the transforms that camera renders.
        private static readonly int SiteWorldToLocalId = Shader.PropertyToID("_PeriapsisSiteWorldToLocal");

        private void OnEnable() => Camera.onPreCull += PublishSiteFrame;

        private void OnDisable()
        {
            Camera.onPreCull -= PublishSiteFrame;
            Shader.SetGlobalMatrix(SiteWorldToLocalId, Matrix4x4.identity);
        }

        private void PublishSiteFrame(Camera cam)
        {
            Shader.SetGlobalMatrix(SiteWorldToLocalId,
                _siteRoot != null ? _siteRoot.worldToLocalMatrix : Matrix4x4.identity);
        }

        private void LateUpdate()
        {
            if (_siteRoot == null) return;

            // Per-frame scale fit on the site root only (Block 4).
            // All children inherit the world scale automatically.
            var factor = Mathf.Max(WorldScale.Factor, 1e-12f);
            FitWorldScale(_siteRoot, Vector3.one * factor);

            // Do not use solar-system LOD (bodyRadius 0 → System → hide). Show the
            // site whenever the camera is within 80 km.
            var visible = _host != null && _host.Session != null && _host.Session.SpawnedOnPad;
            var cam = Camera.main;
            if (!visible && cam != null)
            {
                var metres = Vector3.Distance(cam.transform.position, _siteRoot.position) / factor;
                visible = metres < 80000f;
            }

            if (_siteRoot != null)
                _siteRoot.gameObject.SetActive(true);
            foreach (var kv in _structureGo)
                if (kv.Value != null) kv.Value.SetActive(visible);
        }

        /// <summary>
        /// Set localScale so world scale equals <paramref name="worldMetres"/> despite the
        /// body-mesh parent (scale ~ 2 × radius × Factor).
        /// </summary>
        private static void FitWorldScale(Transform t, Vector3 worldMetres)
        {
            var parent = t.parent;
            var pl = parent != null ? parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(
                worldMetres.x / Mathf.Max(Mathf.Abs(pl.x), 1e-12f),
                worldMetres.y / Mathf.Max(Mathf.Abs(pl.y), 1e-12f),
                worldMetres.z / Mathf.Max(Mathf.Abs(pl.z), 1e-12f));
        }

        /// <summary>
        /// Convert metres in the site's surface frame into parent-local units. The body mesh
        /// (and therefore <see cref="_siteRoot"/>) carries a huge lossy scale, so a raw
        /// <c>localPosition</c> of 1 is not 1 metre.
        /// </summary>
        private Vector3 MetresToSiteLocal(Vector3 metres)
        {
            if (_siteRoot == null)
                return metres;
            var parentLossy = _siteRoot.lossyScale;
            if (parentLossy.sqrMagnitude <= 1e-10f)
                return metres;
            return new Vector3(
                metres.x / parentLossy.x,
                metres.y / parentLossy.y,
                metres.z / parentLossy.z);
        }

        // -----------------------------------------------------------------------
        // Marker interaction
        // -----------------------------------------------------------------------

        private void SetMarkersInteractive(bool enabled)
        {
            _markersInteractive = enabled;
            for (var i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null)
                    _markers[i].SetInteractive(enabled);
            }
        }

        private void OnAssemblyClicked(string facilityName)
        {
            _ui?.HideNoCraftMessage();
            var sceneName = facilityName == "SpaceplaneHangar" ? "VesselEditorSPH" : "VesselEditorVAB";
            SceneManager.LoadScene(sceneName);
        }

        private void OnPadClicked()
        {
            _ui?.HideNoCraftMessage();
            if (_host != null && _host.Session != null && _host.Session.VesselCount > 0)
            {
                _host.ResumeFlightFromHub();
                return;
            }

            var picker = GetComponent<CraftPickerUI>();
            if (picker != null)
                picker.Show();
        }

        /// <summary>
        /// Tracking station: leave the hub for map view over the primary vessel, the same way
        /// M does in flight. With nothing in orbit there is no craft to focus, so surface a
        /// notice instead of leaving the hub into an empty map.
        /// </summary>
        private void OnTrackingStationClicked()
        {
            _ui?.HideNoCraftMessage();
            if (_host == null || !_host.EnterTrackingStation())
                _ui?.ShowNotice("No vessels in flight. Launch one from the pad or build one in the assembly building.");
        }

        /// <summary>Facilities whose click targets are not built yet — an honest "coming soon".</summary>
        private void OnNotImplementedClicked(string displayName)
        {
            _ui?.ShowNotice(displayName + " is not implemented yet.");
        }

        /// <summary>Plan 252: the active game's facility tier, or <paramref name="fallback"/> when no game can be read.</summary>
        public static int ActiveGameFacilityTier(int fallback)
        {
            try
            {
                var slug = WorldState.ActiveGameSlug;
                if (string.IsNullOrEmpty(slug)) return fallback;
                var game = GameSaveService.GetGameFolder().TryGetGame(slug);
                return game != null ? game.Info.ClampedFacilityTier : fallback;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Periapsis] SC: could not read the game's facility tier: " + ex.Message);
                return fallback;
            }
        }

        /// <summary>
        /// Plan 252: sets the active game's facility tier, saves it to <c>game.json</c>, and rebuilds the site at that tier.
        /// Returns null, or why not.
        /// </summary>
        public string SetFacilityTier(int tier)
        {
            if (tier < Periapsis.Sim.Save.GameInfo.MinFacilityTier || tier > Periapsis.Sim.Save.GameInfo.MaxFacilityTier)
                return "tier must be 1-3";
            var slug = GameSaveService.EnsureActiveGame();
            var folder = GameSaveService.GetGameFolder();
            var game = folder.TryGetGame(slug);
            if (game == null) return "no active game";
            game.Info.FacilityTier = tier;
            folder.WriteGameInfo(slug, game.Info);
            facilityTier = tier;
            DestroySite(); // TryAttachSiteRoot rebuilds on the next Update
            return null;
        }

        /// <summary>Destroy all site children and release references.</summary>
        public void DestroySite()
        {
            foreach (var kv in _structureGo)
            {
                if (kv.Value != null)
                    UnityEngine.Object.Destroy(kv.Value);
            }
            _structureGo.Clear();
            _markers.Clear();
            _markersInteractive = false;

            if (_siteRoot != null)
            {
                foreach (Transform child in _siteRoot)
                    UnityEngine.Object.Destroy(child.gameObject);
                UnityEngine.Object.Destroy(_siteRoot.gameObject);
                _siteRoot = null;
            }
            Shader.SetGlobalMatrix(SiteWorldToLocalId, Matrix4x4.identity);

            Debug.Log("[Periapsis] SC: Space Center site destroyed.");
        }
    }
}
