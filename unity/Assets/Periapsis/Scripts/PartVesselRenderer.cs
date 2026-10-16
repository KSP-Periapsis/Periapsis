// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Data.Parts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and renders multi-part vessels.  Each vessel gets one root (posed at the vessel
    /// camera-local position) with one child per <see cref="RenderPartSnapshot"/> from
    /// the sim.  Falls back to per-part placeholder cubes for unloadable types, and to
    /// the legacy single-placeholder root when neither parts nor names are available.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(10)]
    public class PartVesselRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        /// <summary>
        /// While true, the PRIMARY vessel's mesh is kept inactive and skipped by
        /// <see cref="UpdateVessels"/> — everything else (other vessels, camera, HUD, physics)
        /// runs completely normally. Set by <see cref="DemoFreePlayHost"/> for the few frames
        /// between a surface launch (pad or runway) and its landing facility finishing its build,
        /// so the player never sees the craft resting over bare or wrong-height ground while the
        /// facility streams in. See <c>DemoFreePlayHost.TryRevealLaunchSurfaceIfPending</c>.
        /// </summary>
        public bool HidePrimaryVessel;

        /// <summary>
        /// True while the primary vessel is a total wreck (the session's <c>IsCrashed</c>): its mesh
        /// is hidden the same way as <see cref="HidePrimaryVessel"/>, so a destroyed craft is no
        /// longer drawn whole on the ground (plan 064). Kept separate so the launch reveal clearing
        /// its flag cannot bring a wreck back.
        /// </summary>
        public bool HidePrimaryWreck;

        /// <summary>
        /// Vessel index → root GameObject.
        /// Non-placeholder: empty GO with MapIcon + FocusTarget.
        /// Placeholder: cylinder + nose from <see cref="VesselDisplay.CreatePlaceholder"/>.
        /// </summary>
        private readonly Dictionary<int, GameObject> _vesselRoots = new Dictionary<int, GameObject>();

        /// <summary>
        /// Vessel index → child GameObjects (clones from registry or per-part placeholders).
        /// Only populated for non-placeholder roots.
        /// </summary>
        private readonly Dictionary<int, List<GameObject>> _vesselChildren = new Dictionary<int, List<GameObject>>();

        /// <summary>
        /// Vessel index → part-layout signature (joined part names).
        /// When the signature changes, children are rebuilt.
        /// </summary>
        private readonly Dictionary<int, string> _vesselSignatures = new Dictionary<int, string>();

        /// <summary>
        /// Vessel indices that currently use a placeholder root (no parts, no names).
        /// </summary>
        private readonly HashSet<int> _placeholderVessels = new HashSet<int>();

        /// <summary>
        /// Part names that failed to load (don't retry every frame).
        /// </summary>
        private readonly HashSet<string> _failedParts = new HashSet<string>();

        /// <summary>
        /// Vessel index → part index → PartDefinition for engine/shroud/gimbal lookups.
        /// Populated during RebuildChildren, used during ReposeChildren.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, PartDefinition>> _vesselPartDefs =
            new Dictionary<int, Dictionary<int, PartDefinition>>();

        /// <summary>
        /// Block 14: vessel index → gimbal-transform-name → that transform's model-authored rest
        /// <c>localRotation</c>, captured once in <see cref="RebuildChildren"/> right after the
        /// clone is freshly instantiated (before <see cref="ApplyGimbalAnimation"/> has ever touched
        /// it). Keyed by part type and transform name (<see cref="RestKey"/>) rather than part index
        /// because a single part can carry more than one gimbal node ("the twin-nozzle engine has one
        /// per nozzle" — <c>EnginePartData.GimbalSpec</c>'s own doc comment), and two engine types can
        /// share a transform name while authoring different rest rotations (plan 100). Used by
        /// <see cref="ApplyGimbalAnimation"/> to COMPOSE the animated deflection onto the rest pose
        /// instead of replacing it outright (the bug this block fixes).
        /// </summary>
        private readonly Dictionary<int, Dictionary<string, Quaternion>> _gimbalRestRotations =
            new Dictionary<int, Dictionary<string, Quaternion>>();

        /// <summary>
        /// Plan 039e: vessel index → wheel-transform-name → that transform's model-authored rest
        /// <c>localRotation</c>, for the steering hinge and spin axle — the same capture-once,
        /// compose-onto-rest pattern <see cref="_gimbalRestRotations"/> already uses, and for the
        /// same reason (039e's task doc names this exact trap: replacing rather than composing
        /// produced a 90°-rotated gimbal the first time this pattern was written, plan 024).
        /// Reusing one rest rotation per part type and transform name (<see cref="RestKey"/>)
        /// rather than per part instance is correct here: every wheel of the same part type shares
        /// the identical authored rest pose in its own local space, regardless of where that
        /// instance is mounted. Different part types do not (plan 074 correction: keying by
        /// transform name alone broke the gear bay beside medium gear).
        /// </summary>
        private readonly Dictionary<int, Dictionary<string, Quaternion>> _wheelRestRotations =
            new Dictionary<int, Dictionary<string, Quaternion>>();

        /// <summary>
        /// Plan 039e: vessel index → wheel-transform-name → that transform's rest
        /// <c>localPosition</c>, for the suspension strut (translated along its own travel axis,
        /// not rotated).
        /// </summary>
        private readonly Dictionary<int, Dictionary<string, Vector3>> _wheelRestPositions =
            new Dictionary<int, Dictionary<string, Vector3>>();

        /// <summary>Plan 282: one control surface's deflecting transform, its rest rotation and the hinge the shared rule found.</summary>
        internal sealed class SurfaceRig
        {
            public Transform Transform;
            public Quaternion Rest;
            public Periapsis.Sim.Presentation.ControlSurfaceHinge Hinge;
        }

        /// <summary>
        /// Plan 282: vessel index → part index → gimbal transform name → the rotation from the part's model-root frame into that transform's frame
        /// (<see cref="ModelFrames"/>), so the shared gimbal rule can turn the nozzle about the vessel's own pitch and yaw axes.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, Dictionary<string, Periapsis.Sim.Math.Quat>>> _gimbalPartToNode =
            new Dictionary<int, Dictionary<int, Dictionary<string, Periapsis.Sim.Math.Quat>>>();

        /// <summary>Plan 282: vessel index → part index → the part's control-surface rig. Built in <see cref="RebuildChildren"/>, cleared with the other part state.</summary>
        private readonly Dictionary<int, Dictionary<int, SurfaceRig>> _surfaceRigs =
            new Dictionary<int, Dictionary<int, SurfaceRig>>();

        /// <summary>Plan 282 harness: pose the parts from <paramref name="frame"/> now, without waiting for the next Unity frame (the harness steps the session synchronously).</summary>
        internal void RefreshNow(RenderFrameSnapshot frame) => UpdateVessels(frame);

        /// <summary>Plan 282: the control-surface rigs of vessel <paramref name="i"/> by part index (harness readout); null when it has none.</summary>
        internal IReadOnlyDictionary<int, SurfaceRig> SurfaceRigsOf(int i) =>
            _surfaceRigs.TryGetValue(i, out var rigs) ? rigs : null;

        /// <summary>
        /// Vessel index → part index → exhaust effect component.
        /// </summary>
        /// <summary>
        /// Plan 054: vessel index → part index → the chute's canopy presenter. Built in
        /// <see cref="RebuildChildren"/> like <see cref="_exhaustEffects"/>, cleared with it.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, ChuteCanopyPresenter>> _chutePresenters =
            new Dictionary<int, Dictionary<int, ChuteCanopyPresenter>>();

        /// <summary>
        /// Plan 074: vessel index → part index → deploy animation presenter. Built in
        /// <see cref="RebuildChildren"/>, cleared with it.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, DeployAnimationPresenter>> _deployPresenters =
            new Dictionary<int, Dictionary<int, DeployAnimationPresenter>>();

        /// <summary>Plan 074: last world-space sun direction per vessel, for harness readouts.</summary>
        private readonly Dictionary<int, Vector3?> _lastSunWorld = new Dictionary<int, Vector3?>();

        /// <summary>Plan 074 harness: the deploy presenters of a vessel, by part index.</summary>
        public IReadOnlyDictionary<int, DeployAnimationPresenter> DeployPresentersOf(int vesselIndex) =>
            _deployPresenters.TryGetValue(vesselIndex, out var m) ? m : null;

        /// <summary>Plan 074 harness: the last world-space sun direction used for a vessel.</summary>
        public Vector3? LastSunWorld(int vesselIndex) =>
            _lastSunWorld.TryGetValue(vesselIndex, out var v) ? v : null;

        private readonly Dictionary<int, Dictionary<int, EngineExhaustEffect>> _exhaustEffects =
            new Dictionary<int, Dictionary<int, EngineExhaustEffect>>();

        /// <summary>
        /// Public accessor to get a vessel root's Transform by index (plan 025: force vector overlay).
        /// Returns null if the vessel is not currently rendered or is a placeholder.
        /// Used by overlay components that need to parent objects under the vessel root.
        /// </summary>
        public Transform GetVesselRootTransform(int vesselIndex)
        {
            if (_vesselRoots.TryGetValue(vesselIndex, out var go) && go != null)
                return go.transform;
            return null;
        }

        /// <summary>
        /// Harness accessor (plan 100): the authored rest <c>localRotation</c> of the named transform in a
        /// freshly loaded clone of <paramref name="partName"/> (same load path as the renderer; the clone is
        /// destroyed before returning). Null when the part or transform cannot be found.
        /// </summary>
        public Quaternion? FreshRestLocalRotation(string partName, string transformName, PartRegistry registry)
        {
            var clone = TryLoadPartClone(partName, registry);
            if (clone == null)
                return null;
            try
            {
                var t = FindChildInHierarchy(clone.transform, transformName);
                return t != null ? t.localRotation : (Quaternion?)null;
            }
            finally
            {
                registry.ReleaseCloneImmediate(clone);
            }
        }

        /// <summary>
        /// Harness accessor (plan 080): the part clones of a vessel, in the order of the vessel's render parts.
        /// Null when the vessel has no children.
        /// </summary>
        public IReadOnlyList<GameObject> GetVesselChildren(int vesselIndex)
        {
            return _vesselChildren.TryGetValue(vesselIndex, out var children) ? children : null;
        }

        // ------------------------------------------------------------------
        // Block 8: debug markers (centre of mass / centre of thrust)
        // ------------------------------------------------------------------

        /// <summary>
        /// Vessel index → centre-of-mass debug marker (a small sphere at the vessel root's own
        /// local origin — trivially the true CoM, since Block 1's <c>CraftAssembly.
        /// RebaseToCentreOfMass</c> already re-expresses every part relative to CoM). Created once
        /// in <see cref="EnsurePartRoot"/>; never repositioned.
        /// </summary>
        private readonly Dictionary<int, GameObject> _comMarkers = new Dictionary<int, GameObject>();

        /// <summary>
        /// Vessel index → centre-of-thrust debug marker: a thrust-weighted average of every active
        /// engine's thrust-application point. Repositioned in <see cref="UpdateCotMarker"/>, once per
        /// part-layout change (the same cadence <see cref="RebuildChildren"/> itself runs at).
        /// </summary>
        private readonly Dictionary<int, GameObject> _cotMarkers = new Dictionary<int, GameObject>();

        /// <summary>
        /// Vessel index → each engine part's thrust transform (shared with the exhaust effect; not
        /// re-derived) and its <c>maxThrust</c> weight, gathered in <see cref="RebuildChildren"/> and
        /// consumed by <see cref="UpdateCotMarker"/> once children have their real poses (i.e. after
        /// <see cref="ReposeChildren"/> has run for the frame the layout changed).
        /// </summary>
        private readonly Dictionary<int, List<(Transform Thrust, double MaxThrust)>> _vesselEngines =
            new Dictionary<int, List<(Transform Thrust, double MaxThrust)>>();

        /// <summary>
        /// Vessel indices whose <see cref="_cotMarkers"/> entry currently has a meaningful position
        /// (at least one engine with positive <c>maxThrust</c>). A vessel not in this set has its CoT
        /// marker hidden regardless of <see cref="_debugMarkersVisible"/> — "no engines" means "no
        /// point," not "the point is at the origin."
        /// </summary>
        private readonly HashSet<int> _cotAvailable = new HashSet<int>();

        /// <summary>
        /// Shared visibility flag for every vessel's CoM/CoT markers, toggled by
        /// <see cref="ToggleDebugMarkers"/> from the Debug section of the Esc menu (plan 056).
        /// Defaults to hidden — a debug overlay should not be on by default.
        /// </summary>
        private bool _debugMarkersVisible;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();

            // Disable PlaceholderRenderer if present — we handle vessel rendering
            var placeholder = GetComponent<PlaceholderRenderer>();
            if (placeholder != null)
            {
                placeholder.enabled = false;
            }
        }

        void LateUpdate()
        {
            if (_host == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            UpdateVessels(frame);
        }

        /// <summary>
        /// Toggle CoM/CoT marker visibility across every vessel. Called from the Debug section
        /// of the Esc menu (plan 056). Previously polled the F9 key directly.
        /// </summary>
        public void ToggleDebugMarkers()
        {
            _debugMarkersVisible = !_debugMarkersVisible;
            foreach (var kv in _comMarkers)
            {
                if (kv.Value != null)
                    kv.Value.SetActive(_debugMarkersVisible);
            }
            foreach (var kv in _cotMarkers)
            {
                if (kv.Value != null)
                    kv.Value.SetActive(_debugMarkersVisible && _cotAvailable.Contains(kv.Key));
            }
        }

        private void UpdateVessels(RenderFrameSnapshot frame)
        {
            if (frame?.Vessels == null) return;

            var registry = PartRegistry.Instance;
            var seen = new HashSet<int>();

            for (var i = 0; i < frame.Vessels.Count; i++)
            {
                var vessel = frame.Vessels[i];
                seen.Add(i);

                // Held back pending its landing facility (see HidePrimaryVessel's own doc). Marked
                // `seen` above so the stale-root cleanup below does not tear it down while hidden,
                // but otherwise skipped entirely — no pose, no rebuild, no reveal of a half-built
                // scene. Only the primary vessel is ever gated this way; a docked/spawned second
                // vessel (SpawnOrbitalDockingPair) ends up somewhere that was never subject to this
                // race and renders normally.
                if (i == DemoFreePlaySession.PrimaryVesselIndex)
                {
                    if (HidePrimaryVessel || HidePrimaryWreck)
                    {
                        if (_vesselRoots.TryGetValue(i, out var hiddenRoot) && hiddenRoot != null)
                            hiddenRoot.SetActive(false);
                        continue;
                    }

                    // Reveal: EnsurePartRoot/EnsurePlaceholderRoot below early-return once a root
                    // already exists, so nothing else would ever undo the SetActive(false) above —
                    // this is the one place that does.
                    if (_vesselRoots.TryGetValue(i, out var shownRoot) && shownRoot != null
                        && !shownRoot.activeSelf)
                    {
                        shownRoot.SetActive(true);
                    }
                }

                var hasParts = vessel.Parts != null && vessel.Parts.Count > 0;
                var hasNames = !hasParts && vessel.PartNames != null && vessel.PartNames.Count > 0;
                var isPlaceholder = !hasParts && !hasNames;

                if (isPlaceholder)
                {
                    // Probe fallback: no parts, no names → single placeholder root
                    EnsurePlaceholderRoot(i, vessel);
                    continue;
                }

                // Non-placeholder: ensure we have an empty root (not a placeholder)
                EnsurePartRoot(i, vessel);

                // Compute signature and rebuild children if layout changed
                var signature = hasParts
                    ? ComputePartsSignature(vessel.Parts)
                    : ComputeNamesSignature(vessel.PartNames);

                var layoutChanged = false;
                if (!_vesselSignatures.TryGetValue(i, out var prevSig) || prevSig != signature)
                {
                    RebuildChildren(i, vessel, registry, hasParts);
                    _vesselSignatures[i] = signature;
                    layoutChanged = true;
                }

                // Repose children every frame (positions/rotations from sim)
                if (hasParts)
                {
                    ReposeChildren(i, vessel);
                }

                // Block 8: CoT depends on engines' repose'd (post-ReposeChildren) transforms, so it
                // runs here rather than inside RebuildChildren itself — same per-layout-change
                // cadence, just after this frame's children have their real poses.
                if (layoutChanged)
                {
                    UpdateCotMarker(i);
                }

                // Pose root and apply visuals
                var assemblyExtent = hasParts
                    ? VesselDisplay.ComputeAssemblyExtent(vessel.Parts)
                    : 1f;
                PoseRoot(i, vessel, assemblyExtent, isNonPlaceholder: true);
            }

            // Remove stale vessels
            RemoveStaleVessels(seen, frame);
        }

        // ------------------------------------------------------------------
        // Root management
        // ------------------------------------------------------------------

        /// <summary>
        /// Ensures a non-placeholder root exists for vessel <paramref name="i"/>.
        /// If the current root is a placeholder, it is destroyed and replaced.
        /// </summary>
        private void EnsurePartRoot(int i, RenderVesselSnapshot vessel)
        {
            if (_vesselRoots.TryGetValue(i, out var existing) && existing != null
                && !_placeholderVessels.Contains(i))
            {
                return; // Already a non-placeholder root
            }

            // Destroy old root if it exists (might be a placeholder or stale)
            DestroyVesselRoot(i);

            var root = new GameObject("Vessel_" + i);
            root.transform.SetParent(transform, true);
            VesselDisplay.EnsureMapIcon(root.transform);
            FocusTarget.EnsureOn(root, bodyId: -1, vesselIndex: i);

            // Block 8: debug markers. CoM sits at the root's own local origin (trivial, see
            // _comMarkers' doc comment); CoT starts hidden until UpdateCotMarker positions it (or
            // leaves it hidden if the vessel has no engines). Colors are plain names, not the
            // original game's own marker terminology/iconography (format-docs/06-terminology.md).
            var comMarker = CreateDebugMarker(root.transform, "DebugMarker_CoM", Color.yellow);
            comMarker.transform.localPosition = Vector3.zero;
            comMarker.SetActive(_debugMarkersVisible);
            _comMarkers[i] = comMarker;

            var cotMarker = CreateDebugMarker(root.transform, "DebugMarker_CoT", Color.cyan);
            cotMarker.SetActive(false);
            _cotMarkers[i] = cotMarker;

            _vesselRoots[i] = root;
            _placeholderVessels.Remove(i);
        }

        /// <summary>
        /// A small, clearly-visible sphere primitive used for a debug marker — matches the sphere
        /// primitive + plain-color-material + stripped-collider pattern already used for placeholder
        /// visuals in <see cref="VesselDisplay"/> (<c>CreatePlaceholder</c>, <c>EnsureMapIcon</c>).
        /// </summary>
        private static GameObject CreateDebugMarker(Transform parent, string name, Color color)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = name;
            marker.transform.SetParent(parent, false);
            marker.transform.localScale = Vector3.one * 0.4f;
            var r = marker.GetComponent<Renderer>();
            if (r != null)
            {
                // Block 10: use the always-on-top debug-marker shader (ZTest Always) instead of
                // the sphere's default opaque material, so the marker stays visible when it sits
                // inside solid part geometry (e.g. a CoM inside a fuel tank's interior).
                var shader = Shader.Find("Periapsis/DebugMarker");
                var mat = new Material(shader != null ? shader : Shader.Find("Standard"));
                if (shader != null)
                    mat.SetColor("_Color", color);
                else
                    mat.color = color;
                r.material = mat;
            }
            var c = marker.GetComponent<Collider>();
            if (c != null)
                Destroy(c);
            return marker;
        }

        /// <summary>
        /// Ensures a placeholder root exists for vessel <paramref name="i"/>.
        /// If the current root is a non-placeholder, it is destroyed and replaced.
        /// </summary>
        private void EnsurePlaceholderRoot(int i, RenderVesselSnapshot vessel)
        {
            if (_vesselRoots.TryGetValue(i, out var existing) && existing != null
                && _placeholderVessels.Contains(i))
            {
                // Already a placeholder root — just repose it
                PoseRoot(i, vessel, VesselDisplay.PlaceholderMetres, isNonPlaceholder: false);
                return;
            }

            // Destroy old root if it exists
            DestroyVesselRoot(i);

            var t = VesselDisplay.CreatePlaceholder(
                transform, i, "Vessel_" + i + "_fallback");
            _vesselRoots[i] = t.gameObject;
            _placeholderVessels.Add(i);

            PoseRoot(i, vessel, VesselDisplay.PlaceholderMetres, isNonPlaceholder: false);
        }

        /// <summary>
        /// Destroys the root and all children for vessel <paramref name="i"/>.
        /// </summary>
        private void DestroyVesselRoot(int i)
        {
            // Destroy children first (clones from registry)
            if (_vesselChildren.TryGetValue(i, out var children))
            {
                for (var c = 0; c < children.Count; c++)
                {
                    if (children[c] != null)
                        Destroy(children[c]);
                }
                _vesselChildren.Remove(i);
            }

            // Destroy root (Unity destroys children too, but we already cleaned up
            // our tracking list)
            if (_vesselRoots.TryGetValue(i, out var root) && root != null)
            {
                Destroy(root);
            }
            _vesselRoots.Remove(i);
            _vesselSignatures.Remove(i);
            _placeholderVessels.Remove(i);

            // Clean up Block 6/7/8 tracking state
            _vesselPartDefs.Remove(i);
            _gimbalRestRotations.Remove(i);
            _surfaceRigs.Remove(i);
            _gimbalPartToNode.Remove(i);
            _exhaustEffects.Remove(i);
            _chutePresenters.Remove(i);
            _deployPresenters.Remove(i);
            _comMarkers.Remove(i);
            _cotMarkers.Remove(i);
            _vesselEngines.Remove(i);
            _cotAvailable.Remove(i);
        }

        // ------------------------------------------------------------------
        // Children management
        // ------------------------------------------------------------------

        /// <summary>
        /// Destroy old children and create new ones from the vessel's parts or names.
        /// </summary>
        private void RebuildChildren(int i, RenderVesselSnapshot vessel, PartRegistry registry, bool hasParts)
        {
            // Plan 295: a part that is still there after a layout change (staging) keeps its glow, not a cold start.
            var glowCarry = new Dictionary<string, double[]>();
            if (_vesselChildren.TryGetValue(i, out var carryChildren))
            {
                for (var c = 0; c < carryChildren.Count; c++)
                {
                    var oldGlow = carryChildren[c] != null ? carryChildren[c].GetComponent<PartGlowPresenter>() : null;
                    if (oldGlow != null && !string.IsNullOrEmpty(oldGlow.PartInstanceId))
                        glowCarry[oldGlow.PartInstanceId] = oldGlow.Glow.Positions;
                }
            }

            // Destroy old children
            if (_vesselChildren.TryGetValue(i, out var oldChildren))
            {
                for (var c = 0; c < oldChildren.Count; c++)
                {
                    if (oldChildren[c] != null)
                        Destroy(oldChildren[c]);
                }
                oldChildren.Clear();
            }
            else
            {
                oldChildren = new List<GameObject>();
                _vesselChildren[i] = oldChildren;
            }

            // Clear per-vessel tracking state (Block 6/7/8/14)
            _vesselPartDefs.Remove(i);
            _gimbalRestRotations.Remove(i);
            _wheelRestRotations.Remove(i);
            _wheelRestPositions.Remove(i);
            _surfaceRigs.Remove(i);
            _gimbalPartToNode.Remove(i);
            _exhaustEffects.Remove(i);
            _chutePresenters.Remove(i);
            _deployPresenters.Remove(i);
            _vesselEngines.Remove(i);

            var root = _vesselRoots.TryGetValue(i, out var r) ? r.transform : null;

            // Tracking dictionaries for this vessel's parts
            var partDefs = new Dictionary<int, PartDefinition>();
            var exhaustMap = new Dictionary<int, EngineExhaustEffect>();
            // Block 14: gimbal-transform-name → rest localRotation, captured fresh below.
            var gimbalRestRotations = new Dictionary<string, Quaternion>();
            // Plan 039e: wheel-transform-name → rest localRotation / localPosition, captured fresh
            // below, same shape as gimbalRestRotations.
            var wheelRestRotations = new Dictionary<string, Quaternion>();
            var wheelRestPositions = new Dictionary<string, Vector3>();
            // Block 8: (thrust transform, maxThrust) per engine part, for the CoT marker.
            var engines = new List<(Transform Thrust, double MaxThrust)>();
            // Plan 054: canopy presenters for chute parts.
            var chuteMap = new Dictionary<int, ChuteCanopyPresenter>();
            var deployMap = new Dictionary<int, DeployAnimationPresenter>();
            var surfaceRigs = new Dictionary<int, SurfaceRig>();
            var gimbalPartToNode = new Dictionary<int, Dictionary<string, Periapsis.Sim.Math.Quat>>();

            if (hasParts && vessel.Parts != null)
            {
                for (var p = 0; p < vessel.Parts.Count; p++)
                {
                    var partName = vessel.Parts[p].PartName;
                    var clone = TryLoadPartClone(partName, registry);
                    if (clone == null)
                        clone = IsCrewOrFlagPart(partName) ? BuildCrewOrFlagFigure(i, partName) : CreatePartPlaceholder(p);
                    clone.transform.SetParent(root, worldPositionStays: false);
                    oldChildren.Add(clone);

                    // Plan 237: a fuel line or strut reaches the point it was linked to (before the pick bounds below).
                    if (vessel.Parts[p].LinkedMesh != null)
                        LinkedMeshPresenter.TryApply(clone, GetPartDefinitionForName(partName, registry), vessel.Parts[p].LinkedMesh);

                    // Plan 072a: pick marker + box collider on the dedicated pick layer.
                    var partInstanceId = vessel.Parts != null && p < vessel.Parts.Count
                        ? vessel.Parts[p].PartInstanceId : null;
                    if (!string.IsNullOrEmpty(partInstanceId))
                    {
                        var marker = clone.GetComponent<PartPickMarker>();
                        if (marker == null)
                            marker = clone.AddComponent<PartPickMarker>();
                        marker.VesselIndex = i;
                        marker.PartInstanceId = partInstanceId;
                        clone.layer = PartPickMarker.PickLayer;

                        // Box collider from render bounds (cheap, not a mesh collider).
                        var collider = clone.GetComponent<BoxCollider>();
                        if (collider == null)
                            collider = clone.AddComponent<BoxCollider>();
                        var bounds = ComputePartLocalBounds(clone);
                        collider.center = bounds.center;
                        collider.size = bounds.size;
                    }

                    // Resolve PartDefinition for engine feature setup
                    var partDef = GetPartDefinitionForName(partName, registry);
                    if (partDef != null)
                        partDefs[p] = partDef;

                    // Block 6: shroud visibility
                    if (partDef != null)
                        ApplyShroudVisibility(clone, partDef, p, vessel.Parts);

                    // Plan 209: the part variant's GAMEOBJECTS switch named child objects on or off (after the shroud rule).
                    if (partDef != null && vessel.Parts[p].VariantName != null)
                        ApplyPartVariantObjects(clone, partDef, vessel.Parts[p].VariantName);

                    // Plan 054: chute cap/canopy from sim state.
                    if (partDef != null && ParachuteData.TryParseVisual(partDef, out var chuteSpec))
                    {
                        registry.TryGetTemplate(partName, out var template);
                        var presenter = ChuteCanopyPresenter.Attach(clone, chuteSpec, template?.Model);
                        if (presenter != null)
                            chuteMap[p] = presenter;
                    }

                    // Plan 074: deploy animation from sim state.
                    if (partDef != null && DeployAnimationData.TryParse(partDef, out var deploySpec) && deploySpec != null)
                    {
                        registry.TryGetTemplate(partName, out var template);
                        // Same launch default the sim applies when no state is stored.
                        var defaultFraction = WheelPartData.TryParseWheel(partDef, out var deployWheel)
                            && Periapsis.Sim.Craft.CraftDeployStates.IsDeployableWheel(deployWheel)
                            ? Periapsis.Sim.Craft.CraftDeployStates.LaunchDefault(deployWheel).FractionTowardExtended
                            : 0.0;
                        var presenter = DeployAnimationPresenter.Attach(clone, deploySpec.Value, template?.Model, partName, defaultFraction);
                        if (presenter != null)
                            deployMap[p] = presenter;
                    }

                    // Plan 124: a ModuleLight part's model light follows the session's light switch (set per frame).
                    if (partDef != null && ModuleLightSpec.TryRead(partDef).HasValue)
                        PartLightPresenter.Attach(clone, i, partInstanceId, partName);

                    // Plan 295: engines glow with throttle, cones and intakes with heat, as the part config's animations say.
                    if (partDef != null && registry.TryGetTemplate(partName, out var glowTemplate) && glowTemplate?.Model != null)
                    {
                        double[] carried = null;
                        if (partInstanceId != null) glowCarry.TryGetValue(partInstanceId, out carried);
                        PartGlowPresenter.Attach(clone, partDef, glowTemplate.Model, partInstanceId, carried);
                    }

                    // Plan 078 Block C: launch clamp tower and release, from the clamp module data.
                    if (partDef != null && Periapsis.Data.Parts.LaunchClampData.TryParse(partDef, out var clampEntry))
                    {
                        var clampTemplate = registry.LoadPart(partName);
                        if (clampTemplate?.Model == null
                            || LaunchClampPresenter.Attach(clone, clampEntry, clampTemplate.Model) == null)
                            Debug.LogWarning($"[LaunchClamp] '{partName}': no clamp presenter (model or clip or transforms missing)");
                    }

                    // Block 8: exhaust effect + CoT weight (same thrust transform, reused — not
                    // re-derived — for the centre-of-thrust debug marker).
                    if (partDef != null && HasEngineModule(partDef))
                    {
                        var thrustT = FindThrustTransform(clone, partDef);
                        if (thrustT != null)
                        {
                            var maxThrust = GetMaxThrust(partDef);
                            // Plan 241: project-authored plume, styled by propellant, sized by thrust.
                            // Plan 254: one plume per nozzle. A twin-nozzle engine names one thrust transform that occurs
                            // several times in its model; each takes its share of the thrust for sizing.
                            var nozzles = new List<Transform> { thrustT };
                            var thrustName = GetThrustVectorTransformName(partDef);
                            if (!string.IsNullOrEmpty(thrustName) && thrustT.name == thrustName)
                                foreach (var t in clone.GetComponentsInChildren<Transform>(true))
                                    if (t != thrustT && t.name == thrustName) nozzles.Add(t);
                            var style = EngineExhaustEffect.GetPlumeStyle(partDef);
                            var perNozzleNewtons = maxThrust * 1000.0 / nozzles.Count; // maxThrust is kN
                            var effect = EngineExhaustEffect.Create(thrustT, clone.transform, style, perNozzleNewtons);
                            if (effect != null)
                            {
                                for (var n = 1; n < nozzles.Count; n++)
                                {
                                    var sibling = EngineExhaustEffect.Create(nozzles[n], clone.transform, style, perNozzleNewtons);
                                    if (sibling != null) effect.Siblings.Add(sibling);
                                }
                                exhaustMap[p] = effect;
                            }

                            if (maxThrust > 0)
                                engines.Add((thrustT, maxThrust));
                        }

                        // Block 14: capture each gimbal transform's rest localRotation now, while
                        // the clone is still freshly instantiated and untouched by
                        // ApplyGimbalAnimation. A part can carry more than one gimbal node (e.g. a
                        // twin-nozzle engine), so key by part type and transform name (plan 100),
                        // not part index and not transform name alone.
                        if (EnginePartData.TryParseGimbal(partDef, out var gimbalSpecs))
                        {
                            foreach (var gimbalSpec in gimbalSpecs)
                            {
                                if (string.IsNullOrEmpty(gimbalSpec.GimbalTransformName))
                                    continue;
                                var gimbalKey = RestKey(partDef.Name, gimbalSpec.GimbalTransformName);
                                if (gimbalRestRotations.ContainsKey(gimbalKey))
                                    continue;

                                var gimbalT = FindChildInHierarchy(clone.transform, gimbalSpec.GimbalTransformName);
                                if (gimbalT != null)
                                    gimbalRestRotations[gimbalKey] = gimbalT.localRotation;
                            }

                            // Plan 282: where each gimbal transform's own axes lie in the part's model frame.
                            if (registry.TryGetTemplate(partName, out var gimbalTemplate) && gimbalTemplate?.Model != null)
                            {
                                var toNodes = new Dictionary<string, Periapsis.Sim.Math.Quat>();
                                foreach (var gimbalSpec in gimbalSpecs)
                                    if (!string.IsNullOrEmpty(gimbalSpec.GimbalTransformName)
                                        && ModelFrames.TryPartToNode(gimbalTemplate.Model, gimbalSpec.GimbalTransformName, out var toNode))
                                        toNodes[gimbalSpec.GimbalTransformName] = toNode;
                                if (toNodes.Count > 0)
                                    gimbalPartToNode[p] = toNodes;
                            }
                        }
                    }

                    // Plan 282: a control surface turns about the hinge the shared rule finds in its model; capture the rest pose now.
                    if (partDef != null && Periapsis.Data.Parts.LiftingSurfaceData.TryReadEntry(partDef, out var surfaceEntry)
                        && registry.TryGetTemplate(partName, out var surfaceTemplate) && surfaceTemplate?.Model != null
                        && ControlSurfaceHinges.TryResolve(surfaceEntry, surfaceTemplate.Model, out var surfaceHinge))
                    {
                        var surfaceT = FindChildInHierarchy(clone.transform, surfaceHinge.TransformName);
                        if (surfaceT != null)
                            surfaceRigs[p] = new SurfaceRig { Transform = surfaceT, Rest = surfaceT.localRotation, Hinge = surfaceHinge };
                    }

                    // Plan 039e: capture the wheel's steering hinge, spin axle, and suspension
                    // strut rest poses now, same reasoning as Block 14's gimbal capture above —
                    // before ApplyWheelAnimation has ever touched them.
                    if (partDef != null && WheelPartData.TryParseWheel(partDef, out var wheelSpec))
                    {
                        CaptureWheelRestPose(clone, partDef.Name, wheelSpec.SteeringTransformName, wheelRestRotations);
                        CaptureWheelRestPose(clone, partDef.Name, wheelSpec.WheelName, wheelRestRotations);
                        if (!string.IsNullOrEmpty(wheelSpec.SuspensionTransformName)
                            && !wheelRestPositions.ContainsKey(RestKey(partDef.Name, wheelSpec.SuspensionTransformName)))
                        {
                            var suspensionT = FindChildInHierarchy(clone.transform, wheelSpec.SuspensionTransformName);
                            if (suspensionT != null)
                                wheelRestPositions[RestKey(partDef.Name, wheelSpec.SuspensionTransformName)] = suspensionT.localPosition;
                        }
                    }
                }
            }
            else if (vessel.PartNames != null)
            {
                // Degrade path: names but no positions — children at origin
                for (var p = 0; p < vessel.PartNames.Count; p++)
                {
                    var partName = vessel.PartNames[p];
                    var clone = TryLoadPartClone(partName, registry);
                    if (clone == null)
                        clone = IsCrewOrFlagPart(partName) ? BuildCrewOrFlagFigure(i, partName) : CreatePartPlaceholder(p);
                    clone.transform.SetParent(root, worldPositionStays: false);
                    clone.transform.localPosition = Vector3.zero;
                    clone.transform.localRotation = Quaternion.identity;
                    oldChildren.Add(clone);

                    var partDef = GetPartDefinitionForName(partName, registry);
                    if (partDef != null)
                        partDefs[p] = partDef;
                }
            }

            // Block 8/10/12: the CoM marker sits at the root's own local origin — trivially the
            // true CoM, by construction of Block 1's rebase, now that nothing shifts the rendered
            // parts away from root (see the removed groundOffset above).
            if (_comMarkers.TryGetValue(i, out var comMarker) && comMarker != null)
                comMarker.transform.localPosition = Vector3.zero;

            // Create FocusTarget child at approximate centre of mass (average of part positions)
            // so the camera focuses on the craft centre rather than the root (pad surface).
            if (hasParts && vessel.Parts != null && vessel.Parts.Count > 0 && root != null)
            {
                var comLocal = Vector3.zero;
                for (var p = 0; p < vessel.Parts.Count; p++)
                {
                    comLocal += BodyToRootLocal(vessel.Parts[p].VesselBodyLocalPosition);
                }
                comLocal /= vessel.Parts.Count;

                // Remove FocusTarget from root (EnsurePartRoot placed one there) so
                // GetComponentInChildren finds the child CoM target instead.
                var rootFT = root.GetComponent<FocusTarget>();
                if (rootFT != null)
                    Destroy(rootFT);

                // Create or update FocusTarget child at CoM
                var focusTarget = root.GetComponentInChildren<FocusTarget>();
                if (focusTarget == null)
                {
                    var focusGo = new GameObject("FocusTarget");
                    focusGo.transform.SetParent(root, false);
                    focusTarget = focusGo.AddComponent<FocusTarget>();
                }
                focusTarget.vesselIndex = i;
                focusTarget.bodyId = -1;
                focusTarget.transform.localPosition = comLocal;
            }

            // Store tracking state
            if (partDefs.Count > 0) _vesselPartDefs[i] = partDefs;
            if (exhaustMap.Count > 0) _exhaustEffects[i] = exhaustMap;
            if (chuteMap.Count > 0) _chutePresenters[i] = chuteMap;
            if (deployMap.Count > 0) _deployPresenters[i] = deployMap;
            if (engines.Count > 0) _vesselEngines[i] = engines;
            if (surfaceRigs.Count > 0) _surfaceRigs[i] = surfaceRigs;
            if (gimbalPartToNode.Count > 0) _gimbalPartToNode[i] = gimbalPartToNode;
            if (gimbalRestRotations.Count > 0) _gimbalRestRotations[i] = gimbalRestRotations;
            if (wheelRestRotations.Count > 0) _wheelRestRotations[i] = wheelRestRotations;
            if (wheelRestPositions.Count > 0) _wheelRestPositions[i] = wheelRestPositions;
        }

        /// <summary>
        /// Block 8: reposition (or hide) vessel <paramref name="i"/>'s CoT marker from the engine
        /// thrust transforms gathered in <see cref="RebuildChildren"/>. Called once per part-layout
        /// change, after <see cref="ReposeChildren"/> has given this frame's children their real
        /// poses — the thrust transforms are still whatever prefab-default pose they had at the
        /// point <see cref="RebuildChildren"/> ran, so computing this any earlier would read stale
        /// positions.
        /// </summary>
        private void UpdateCotMarker(int i)
        {
            if (!_cotMarkers.TryGetValue(i, out var marker) || marker == null)
                return;
            if (!_vesselRoots.TryGetValue(i, out var rootGo) || rootGo == null)
                return;

            if (!_vesselEngines.TryGetValue(i, out var engines) || engines.Count == 0)
            {
                _cotAvailable.Remove(i);
                marker.SetActive(false);
                return;
            }

            var root = rootGo.transform;
            var weightedSum = Vector3.zero;
            double weightSum = 0;
            foreach (var (thrust, maxThrust) in engines)
            {
                if (thrust == null)
                    continue;
                var localPoint = root.InverseTransformPoint(thrust.position);
                weightedSum += localPoint * (float)maxThrust;
                weightSum += maxThrust;
            }

            if (weightSum <= 0)
            {
                _cotAvailable.Remove(i);
                marker.SetActive(false);
                return;
            }

            marker.transform.localPosition = weightedSum / (float)weightSum;
            _cotAvailable.Add(i);
            marker.SetActive(_debugMarkersVisible);
        }

        /// <summary>
        /// The <c>maxThrust</c> of the first <c>ModuleEngines</c>/<c>ModuleEnginesFX</c> module with a positive value, 0 when there is none: the shared
        /// <c>DemoEngineModule.TryReadStockEngineThrust</c> (plan 309; this method used to carry its own copy of the parse).
        /// </summary>
        private static double GetMaxThrust(PartDefinition partDef) =>
            partDef == null ? 0 : Periapsis.Sim.Craft.DemoEngineModule.TryReadStockEngineThrust(partDef);

        /// <summary>
        /// Update children localPosition and localRotation from the sim part snapshots.
        /// Vessel-body-local positions are +Z forward, +Y up (same as Unity) and hold the craft as built
        /// in the sim's right-handed frame (plan 281); the root's local frame is that frame with X mirrored
        /// (docs/23 §1.2), so a position is a cast with X negated.  Rotations go through
        /// <see cref="ToUnityPartRotation"/>, which takes the same mirror back and restores the model-frame
        /// composition the body-frame conjugation drops (see that method's note).
        /// </summary>
        private void ReposeChildren(int i, RenderVesselSnapshot vessel)
        {
            if (!_vesselChildren.TryGetValue(i, out var children))
                return;
            if (vessel.Parts == null)
                return;
            if (!_vesselRoots.TryGetValue(i, out var root) || root == null)
                return;

            var count = children.Count < vessel.Parts.Count
                ? children.Count
                : vessel.Parts.Count;

            // Read throttle from the session (Block 8)
            var throttle = 0f;
            if (_host != null && _host.Session != null)
            {
                throttle = (float)_host.Session.CurrentControls.Throttle;
            }

            _vesselPartDefs.TryGetValue(i, out var partDefs);
            _exhaustEffects.TryGetValue(i, out var exhaustMap);
            _chutePresenters.TryGetValue(i, out var chuteMap);
            _deployPresenters.TryGetValue(i, out var deployMap);
            _surfaceRigs.TryGetValue(i, out var surfaceRigMap);
            _gimbalPartToNode.TryGetValue(i, out var gimbalPartToNodeMap);
            Vector3? airflowWorld = null;
            if (chuteMap != null && vessel.CameraLocalAirflow is Periapsis.Sim.Math.Float3 flow)
            {
                // Camera-local → Unity via the same swap the root's own rotation uses, then into
                // world through the root's parent (the frame root.localRotation is expressed in).
                var d = DisplayScale.SimDirToDisplay(flow, SurfaceFrameTheta(_host.Session.World));
                airflowWorld = root.transform.parent != null ? root.transform.parent.TransformDirection(d) : d;
            }
            // Plan 074: sun direction for tracking, same camera-local → world conversion as airflow.
            Vector3? sunWorld = null;
            if (deployMap != null && vessel.CameraLocalSunDirection is Periapsis.Sim.Math.Float3 sunLocal)
            {
                var d = DisplayScale.SimDirToDisplay(sunLocal, SurfaceFrameTheta(_host.Session.World));
                sunWorld = root.transform.parent != null ? root.transform.parent.TransformDirection(d) : d;
            }
            _lastSunWorld[i] = sunWorld;
            _gimbalRestRotations.TryGetValue(i, out var gimbalRestRotations);
            _wheelRestRotations.TryGetValue(i, out var wheelRestRotations);
            _wheelRestPositions.TryGetValue(i, out var wheelRestPositions);

            // Plan 216: reentry tint from the active vessel's part temperatures (the only vessel the sim heats).
            Dictionary<string, double> heatRatios = null;
            if (i == DemoFreePlaySession.PrimaryVesselIndex && _host != null && _host.Session != null)
            {
                var thermal = _host.Session.ThermalReadouts;
                if (thermal.Count > 0)
                {
                    heatRatios = new Dictionary<string, double>(thermal.Count, System.StringComparer.Ordinal);
                    foreach (var r in thermal)
                        if (r.InstanceId != null) heatRatios[r.InstanceId] = r.Ratio;
                }
            }

            for (var p = 0; p < count; p++)
            {
                var child = children[p];
                if (child == null) continue;

                var part = vessel.Parts[p];
                var pos = part.VesselBodyLocalPosition;
                // Block 12 (Bug A): no ground-offset shift — the sim already places every part
                // CoM-relative (Block 1) and roots the vessel at true CoM (Block 6's AftClearance
                // correction), so the part pose the sim computed is rendered verbatim.
                child.transform.localPosition = BodyToRootLocal(pos);

                child.transform.localRotation = ToUnityPartRotation(part.VesselBodyLocalRotation);

                // Block 5: gimbal animation (reads deflection from snapshot, not from controls)
                if (partDefs != null && partDefs.TryGetValue(p, out var gimbalDef))
                {
                    // No throttle argument: the sim's deflection is already zero whenever the
                    // vessel is not producing thrust (gimbal capacity is throttle-gated in
                    // FlightControls.ControlTorque), so the renderer must not re-decide that.
                    // The deflection is vessel-wide, though, so only engines that are burning
                    // (plan 046: fired stage, own section not dry) swivel. The rest get zero,
                    // which also puts them back at their rest pose.
                    var burning = part.EngineRunning;
                    ApplyGimbalAnimation(child, gimbalDef,
                        burning ? vessel.GimbalPitchRadians : 0.0,
                        burning ? vessel.GimbalYawRadians : 0.0,
                        gimbalRestRotations,
                        part.ControlAxes,
                        gimbalPartToNodeMap != null && gimbalPartToNodeMap.TryGetValue(p, out var toNodeMap) ? toNodeMap : null);
                }

                // Plan 039e: wheel animation — per-PART steering/spin/compression, unlike gimbal's
                // vessel-wide pitch/yaw above, because a vessel's own wheels genuinely differ from
                // each other (see RenderPartSnapshot's remarks on why this isn't the gimbal shape).
                // Plan 074: deploy pose first; wheel offsets compose onto it (docs/21 §3.5).
                DeployAnimationPresenter deploy = null;
                if (deployMap != null && deployMap.TryGetValue(p, out deploy) && deploy != null)
                {
                    if (deploy.TracksSun)
                    {
                        // The root's local frame is the body frame with X mirrored (children are posed in it), so a cast with X negated (plan 281).
                        var facing = _host?.Session != null && part.PartInstanceId != null
                            ? _host.Session.GetSolarPanelFacingBody(i, part.PartInstanceId) : null;
                        deploy.SimFacingWorld = facing is Periapsis.Sim.Math.Vec3 f
                            ? root.transform.TransformDirection(BodyToRootLocal(f))
                            : (Vector3?)null;
                    }
                    deploy.Apply(part.DeployFraction, sunWorld, Time.deltaTime);
                    // Pick box follows the settled pose (plan 074 Block D).
                    if (deploy.ConsumeSettledChange() && deploy.TryGetComponent<BoxCollider>(out var pickBox))
                    {
                        var pb = ComputePartLocalBounds(deploy.gameObject);
                        pickBox.center = pb.center;
                        pickBox.size = pb.size;
                    }
                }

                // Plan 124: lights on a ModuleLight part are on exactly when the session says so (the switch, and the
                // pool running dry, both land in LightStates).
                var lightPresenter = child.GetComponent<PartLightPresenter>();
                if (lightPresenter != null)
                    lightPresenter.Apply(_host != null && _host.Session != null && part.PartInstanceId != null
                        && _host.Session.IsLightOn(i, part.PartInstanceId));

                // Plan 216: _TemperatureColor on the original part shaders; a part that cools back resets to none.
                var heatTint = child.GetComponent<PartHeatTint>();
                if (heatRatios != null || heatTint != null)
                {
                    var ratio = heatRatios != null && part.PartInstanceId != null
                        && heatRatios.TryGetValue(part.PartInstanceId, out var hr) ? hr : 0.0;
                    if (heatTint == null && ratio > PartHeatTint.ThresholdRatio)
                        heatTint = PartHeatTint.Attach(child);
                    if (heatTint != null)
                        heatTint.Apply(ratio);
                }

                // Plan 295: the throttle and heat emissive glow (the heat ratio is the one the tint reads).
                var glowPresenter = child.GetComponent<PartGlowPresenter>();
                if (glowPresenter != null)
                {
                    var glowRatio = heatRatios != null && part.PartInstanceId != null
                        && heatRatios.TryGetValue(part.PartInstanceId, out var glowHr) ? glowHr : 0.0;
                    glowPresenter.Apply(Time.deltaTime, part.EngineRunning, throttle, glowRatio);
                }

                // Plan 078 Block C: launch clamp tower and release. Radial up comes from the body transform.
                var clamp = child.GetComponent<LaunchClampPresenter>();
                if (clamp != null)
                {
                    Transform clampBody = null;
                    var bodies = _host != null ? _host.GetComponent<BodyRenderer>() : null;
                    if (bodies != null && _host.Session != null)
                        bodies.TryGetBodyTransform(_host.Session.PadBodyId, out clampBody);
                    var fixture = _host != null && _host.Session != null && i < _host.Session.World.Vessels.Count
                        && _host.Session.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.GroundFixture;
                    clamp.Apply(clampBody, fixture, Time.deltaTime);
                }

                if (partDefs != null && partDefs.TryGetValue(p, out var wheelDef))
                {
                    ApplyWheelAnimation(child, wheelDef, part.WheelSteeringAngleRadians,
                        part.WheelSpinAngleRadians, part.WheelCompressionMetres,
                        wheelRestRotations, wheelRestPositions, deploy);
                }

                // Plan 282: control surface about its hinge (shared rule; the sim's deflection and the forward direction in this part's frame).
                if (surfaceRigMap != null && surfaceRigMap.TryGetValue(p, out var surfaceRig) && surfaceRig.Transform != null)
                {
                    var surfaceDelta = PartPoseRules.ControlSurface(
                        surfaceRig.Hinge, part.ControlSurfaceDeflectionRadians, part.ControlSurfaceForwardPart);
                    surfaceRig.Transform.localRotation = surfaceRig.Rest * ToUnity(surfaceDelta.Rotation);
                }

                // Block 8: exhaust effect update (plan 046: per-part engine running flag)
                if (exhaustMap != null && exhaustMap.TryGetValue(p, out var exhaust))
                {
                    // EngineRunning is set by the sim only for engines that burned on the last
                    // step (activated, own feed section not dry, throttle up) — plan 046.
                    var partThrottle = part.EngineRunning ? throttle : 0f;
                    var ambientAtm = _host != null && _host.Session != null ? _host.Session.PrimaryAmbientPressureAtm : 0.0;
                    exhaust.UpdateEffect(partThrottle, part.EngineRunning && partThrottle > 0.001f, ambientAtm);
                }

                // Plan 054: chute cap/canopy.
                if (chuteMap != null && chuteMap.TryGetValue(p, out var chute) && chute != null)
                    chute.Apply(part.Parachute, airflowWorld, vessel.AirspeedMetresPerSecond, Time.deltaTime);
            }

            // Plan 315: the engine, air and staging sound of the controlled vessel.
            if (i == DemoFreePlaySession.PrimaryVesselIndex && _host != null && _host.Session != null)
                FeedSound(vessel, children, partDefs);
        }

        private FlightSoundPlayer _sound;
        private string _installRoot;

        /// <summary>Hands the controlled vessel to the sound player (plan 315). Silent while the menu is open or time is warped.</summary>
        private void FeedSound(RenderVesselSnapshot vessel, List<GameObject> children, Dictionary<int, PartDefinition> partDefs)
        {
            if (_installRoot == null)
            {
                var service = FindFirstObjectByType<ContentRootService>();
                _installRoot = service != null && service.Roots != null && !string.IsNullOrEmpty(service.Roots.InstallRoot) ? service.Roots.InstallRoot : null;
                if (_installRoot == null)
                    return;
            }
            if (_sound == null)
            {
                var go = new GameObject("FlightSound");
                go.transform.SetParent(transform, false);
                _sound = go.AddComponent<FlightSoundPlayer>();
            }
            _sound.Feed(_installRoot, _host.Session, vessel, children, partDefs, SettingsUI.IsPaused || _host.timeScale > 1.0001f);
        }

        /// <summary>
        /// Try to load a clone from the registry.  Returns null if the part name is
        /// empty, unknown, or previously failed.
        /// </summary>
        /// <summary>
        /// Plan 071c: the project-authored figure for a person outside (suit coloured by their role) or a
        /// flag, in place of the part's install model.
        /// </summary>
        private GameObject BuildCrewOrFlagFigure(int vesselIndex, string partName)
        {
            if (string.Equals(partName, Periapsis.Sim.Presentation.DemoFreePlaySession.FlagPartName, System.StringComparison.Ordinal))
                return CrewFigures.BuildFlag();
            var role = "Pilot";
            var host = GetComponent<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session != null && vesselIndex >= 0 && vesselIndex < session.World.Vessels.Count
                && session.World.Vessels[vesselIndex].Crew != null)
            {
                foreach (var names in session.World.Vessels[vesselIndex].Crew.Values)
                {
                    if (names.Count == 0)
                        continue;
                    var member = session.Roster.Find(names[0]);
                    if (member != null)
                        role = member.Role.ToString();
                    break;
                }
            }
            return CrewFigures.BuildPerson(CrewFigures.RoleColour(role));
        }

        /// <summary>Part names whose install model must not be used (plan 071 §16).</summary>
        internal static bool IsCrewOrFlagPart(string partName) =>
            Periapsis.Sim.Presentation.CrewFigureRules.IsCrewOrFlagPart(partName);

        private GameObject TryLoadPartClone(string partName, PartRegistry registry)
        {
            if (string.IsNullOrEmpty(partName))
                return null;
            // Plan 071: a person outside and a flag are never drawn with the install's models (the look
            // is the original's); they get project-authored figures instead.
            if (IsCrewOrFlagPart(partName))
                return null;
            if (_failedParts.Contains(partName))
                return null;
            if (registry == null)
                return null;

            var clone = registry.LoadForSlot(partName);
            if (clone == null)
            {
                Debug.LogWarning($"[PartVesselRenderer] Failed to load part: '{partName}'");
                _failedParts.Add(partName);
                return null;
            }
            Debug.Log($"[PartVesselRenderer] Loaded part: '{partName}'");

            // Attach-node discs (AttachNodeVisualizer) are a building/editor-only affordance for
            // snapping parts together — every loaded part gets them by default (PartLoader.cs), and
            // only the catalogue-browsing preview (PartPreviewRenderer.cs) hides them today. Flight
            // rendering never did, so every part showed its cyan-blue node markers mid-flight, with
            // no purpose there. Hide them the same way PartPreviewRenderer already does for its own
            // preview.
            var nodeVis = clone.GetComponentInChildren<AttachNodeVisualizer>();
            if (nodeVis != null)
                nodeVis.SetNodesVisible(false);

            return clone;
        }

        /// <summary>
        /// Create a small magenta cube placeholder for a part that could not be loaded.
        /// </summary>
        private static GameObject CreatePartPlaceholder(int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "PartPlaceholder_" + index;
            go.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            var r = go.GetComponent<Renderer>();
            if (r != null)
                r.material.color = new Color(0.95f, 0.2f, 0.95f);
            var c = go.GetComponent<Collider>();
            if (c != null)
                Destroy(c);
            return go;
        }

        // ------------------------------------------------------------------
        // Block 6: Shroud visibility
        // ------------------------------------------------------------------

        /// <summary>
        /// Check whether the part has a jettison/shroud module and show the shroud meshes only
        /// when another part is stack-mounted directly beneath it (RenderPartSnapshot.HasStackChildBelow).
        /// </summary>
        private static void ApplyShroudVisibility(GameObject clone, PartDefinition partDef,
            int partIndex, IReadOnlyList<RenderPartSnapshot> allParts)
        {
            if (!EnginePartData.TryParseJettison(partDef, out var jettisons))
                return;

            // Shroud shows only when something is stack-mounted underneath, exactly as in the
            // editor (EditorPreviewRenderer.ApplyShroudVisibilityByNode). This used to be "any part
            // anywhere lower on the vessel" and was also inverted (shown when nothing was below),
            // so a core engine with side boosters, and nothing under it, wore a shroud.
            var bottomOccupied = allParts[partIndex].HasStackChildBelow;

            // Toggle shroud meshes based on bottom node occupancy: every jettison name of every
            // ModuleJettison block. A part may have multiple blocks (e.g., a core engine with lateral
            // panels), and each block's jettisonName may be comma-separated (already split by the parser).
            foreach (var jettisonSpec in jettisons)
            {
                foreach (var jettisonName in jettisonSpec.JettisonNames)
                {
                    var shroudTransform = FindChildInHierarchy(clone.transform, jettisonName);
                    if (shroudTransform != null)
                    {
                        shroudTransform.gameObject.SetActive(bottomOccupied);
                    }
                }
            }
        }

        /// <summary>
        /// Plan 209 (docs/26): show or hide the named child objects of the selected part variant. Each <c>GAMEOBJECTS</c>
        /// entry is <c>child = true|false</c>. A child that <see cref="ApplyShroudVisibility"/> already decided keeps the shroud
        /// rule when the variant shows it (the shroud still needs something underneath); a variant that hides it always wins.
        /// Names the model does not contain are skipped. Texture swaps and attach-node moves are out of scope.
        /// </summary>
        public static int ApplyPartVariantObjects(GameObject clone, PartDefinition partDef, string variantName)
        {
            var variants = PartVariantsData.ReadPart(partDef);
            if (variants == null)
                return 0;
            var shroudNames = new HashSet<string>(System.StringComparer.Ordinal);
            if (EnginePartData.TryParseJettison(partDef, out var jettisons))
                foreach (var jettison in jettisons)
                    foreach (var name in jettison.JettisonNames)
                        shroudNames.Add(name);
            var changed = 0;
            // Plan 265: which objects the variant shows or hides is the shared rule in data/Parts.
            foreach (var pair in PartVariantsData.VisibleObjects(variants, variantName, shroudNames))
            {
                var child = FindChildInHierarchy(clone.transform, pair.Key);
                if (child == null)
                    continue;
                child.gameObject.SetActive(pair.Value);
                changed++;
            }
            return changed;
        }

        // ------------------------------------------------------------------
        // Block 7: Gimbal animation
        // ------------------------------------------------------------------

        /// <summary>
        /// Apply gimbal rotation to the engine's gimbal transform from the sim's deflection angles.
        /// The deflection angles are the output of the sim's gimbal-control law, not an input-derived
        /// guess (Block 5, docs/plans/024-engine-gimbal-thrust-vectoring-task.md).
        /// </summary>
        private static void ApplyGimbalAnimation(GameObject clone, PartDefinition partDef,
            double gimbalPitchRadians, double gimbalYawRadians,
            Dictionary<string, Quaternion> gimbalRestRotations,
            PartControlAxes controlAxes,
            Dictionary<string, Periapsis.Sim.Math.Quat> partToNode)
        {
            if (!EnginePartData.TryParseGimbal(partDef, out var gimbals))
                return;

            // Plan 264: the clamp to each nozzle's range and the Euler composition are the shared rule in
            // sim/Presentation; this method only finds the transforms and composes onto their rest rotation.
            // Plan 282: about the vessel's own pitch and yaw axes as they lie in each node's frame (the older rule turned about the node's own X and Y,
            // which is the vessel's only for an engine mounted unturned, and had the sense wrong across the craft-file reflection).
            var deltas = PartPoseRules.Gimbal(gimbals, gimbalPitchRadians, gimbalYawRadians, controlAxes,
                partToNode ?? new Dictionary<string, Periapsis.Sim.Math.Quat>());
            foreach (var delta in deltas)
            {
                var gimbal = delta;
                var gimbalTransform = FindChildInHierarchy(clone.transform, gimbal.TransformName);
                if (gimbalTransform == null)
                    continue;

                // Block 14: compose onto the model's authored rest pose instead of replacing it
                // outright — the pre-Block-14 bug assumed every gimbal transform's rest rotation
                // was Unity identity, which stomped any authored rest orientation (visible as a
                // ~90°-rotated nozzle in flight). Falls back to identity (today's old behavior)
                // only if no rest rotation was captured for this transform — should be rare.
                var restRotation = Quaternion.identity;
                if (gimbalRestRotations != null
                    && gimbalRestRotations.TryGetValue(RestKey(partDef.Name, gimbal.TransformName), out var cachedRest))
                {
                    restRotation = cachedRest;
                }

                // Apply local rotation: pitch about X, yaw about Y, composed onto rest pose
                gimbalTransform.localRotation = restRotation * ToUnity(gimbal.Rotation);
            }
        }

        /// <summary>
        /// Plan 039e: animate one wheel's steering hinge, spin axle, and suspension strut from its
        /// own live snapshot values. Unlike <see cref="ApplyGimbalAnimation"/>, all three inputs are
        /// already this specific part's own values (<see cref="RenderPartSnapshot"/> carries wheel
        /// state per-part) — there is no vessel-wide value to apply uniformly here.
        /// </summary>
        /// <remarks>
        /// Axis conventions (steering about the hinge's local Y, spin about the axle's local X,
        /// suspension travel along the strut's local Y) are a first assumption verified in-Editor
        /// against the real corpus wheel model (plan 039e Block 3) — see the plan's own notes for
        /// what was actually observed, since the corpus does not declare per-transform axis
        /// conventions anywhere a parser could read them.
        /// </remarks>
        private static void ApplyWheelAnimation(GameObject clone, PartDefinition partDef,
            double steeringAngleRadians, double spinAngleRadians, double compressionMetres,
            Dictionary<string, Quaternion> wheelRestRotations, Dictionary<string, Vector3> wheelRestPositions,
            DeployAnimationPresenter deploy = null)
        {
            if (!WheelPartData.TryParseWheel(partDef, out var wheel))
                return;

            // Plan 264: angles, axes and the suspension stroke clamp are the shared rule in sim/Presentation.
            var pose = PartPoseRules.Wheel(wheel, steeringAngleRadians, spinAngleRadians, compressionMetres);

            // Steering hinge: turn about its own local up axis, composed onto its authored rest
            // pose — never replaced outright (the exact trap 024's gimbal work hit first; see
            // ApplyGimbalAnimation's own remarks).
            if (pose.SteeringTransformName != null)
            {
                var steeringTransform = FindChildInHierarchy(clone.transform, pose.SteeringTransformName);
                if (steeringTransform != null)
                {
                    var restRotation = Quaternion.identity;
                    if (wheelRestRotations != null
                        && wheelRestRotations.TryGetValue(RestKey(partDef.Name, wheel.SteeringTransformName), out var cachedSteerRest))
                        restRotation = cachedSteerRest;
                    if (deploy != null && deploy.TryGetPosed(steeringTransform, out _, out var posedSteer))
                        restRotation = posedSteer;

                    steeringTransform.localRotation = restRotation * ToUnity(pose.SteeringRotation);
                }
            }

            // Spin axle: roll about its own local right axis, composed onto rest.
            if (pose.SpinTransformName != null)
            {
                var spinTransform = FindChildInHierarchy(clone.transform, pose.SpinTransformName);
                if (spinTransform != null)
                {
                    var restRotation = Quaternion.identity;
                    if (wheelRestRotations != null
                        && wheelRestRotations.TryGetValue(RestKey(partDef.Name, wheel.WheelName), out var cachedSpinRest))
                        restRotation = cachedSpinRest;
                    if (deploy != null && deploy.TryGetPosed(spinTransform, out _, out var posedSpin))
                        restRotation = posedSpin;

                    spinTransform.localRotation = restRotation * ToUnity(pose.SpinRotation);
                }
            }

            // Suspension strut: translate along its own local travel axis, composed onto (added
            // to) its rest position — a translation, not a rotation, unlike the two transforms
            // above.
            if (pose.SuspensionTransformName != null)
            {
                var suspensionTransform = FindChildInHierarchy(clone.transform, pose.SuspensionTransformName);
                if (suspensionTransform != null)
                {
                    var restPosition = Vector3.zero;
                    if (wheelRestPositions != null
                        && wheelRestPositions.TryGetValue(RestKey(partDef.Name, wheel.SuspensionTransformName), out var cachedSuspRest))
                        restPosition = cachedSuspRest;
                    if (deploy != null && deploy.TryGetPosed(suspensionTransform, out var posedSusp, out _))
                        restPosition = posedSusp;

                    var travelMetres = (float)pose.SuspensionTravelMetres;
                    // Plan 074: a strut the deploy clip slides compresses back along that stroke,
                    // never past its stowed end (docs/21 §3.5). Otherwise the generic local −Y.
                    // Plan 141: the sim's compression is vessel metres, localPosition is the strut parent's
                    // units. The part's rescale and the model's own scale (1.25 × 1.5 on landingLeg1-2)
                    // sit between them, so convert along the direction of travel.
                    var stroke = Vector3.zero;
                    var hasStroke = deploy != null && deploy.TryGetStroke(suspensionTransform, out stroke);
                    var travelDirection = hasStroke ? -stroke.normalized : Vector3.down;
                    var travel = travelMetres / MetresPerLocalUnit(suspensionTransform.parent, clone.transform.parent, travelDirection);
                    if (hasStroke)
                        suspensionTransform.localPosition = restPosition + travelDirection * Mathf.Min(travel, stroke.magnitude);
                    else
                        suspensionTransform.localPosition = restPosition + travelDirection * travel;
                }
            }
        }

        /// <summary>
        /// Vessel metres per local unit of <paramref name="localSpace"/> along <paramref name="localDirection"/>,
        /// measured against <paramref name="metreSpace"/> (the vessel root, one unit per metre in the sim). 1 when
        /// either space is missing or degenerate.
        /// </summary>
        private static float MetresPerLocalUnit(Transform localSpace, Transform metreSpace, Vector3 localDirection)
        {
            if (localSpace == null || localDirection.sqrMagnitude < 1e-8f)
                return 1f;
            var world = localSpace.TransformVector(localDirection.normalized);
            var metres = metreSpace != null ? metreSpace.InverseTransformVector(world).magnitude : world.magnitude;
            return metres > 1e-6f ? metres : 1f;
        }

        // ------------------------------------------------------------------
        // Block 8: Exhaust helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Find the thrust transform for exhaust effect placement.
        /// Cascade: StockEngineSpec.ThrustVectorTransformName → gimbal transform → bottom-most child → part origin.
        /// </summary>
        private static Transform FindThrustTransform(GameObject clone, PartDefinition partDef)
        {
            // 1. Try thrustVectorTransformName from engine module
            var thrustName = GetThrustVectorTransformName(partDef);
            if (!string.IsNullOrEmpty(thrustName))
            {
                var t = FindChildInHierarchy(clone.transform, thrustName);
                if (t != null) return t;
            }

            // 2. Fall back to gimbal transform name
            if (EnginePartData.TryParseGimbal(partDef, out var gimbals) && gimbals.Count > 0)
            {
                var gimbalName = gimbals[0].GimbalTransformName;
                if (!string.IsNullOrEmpty(gimbalName))
                {
                    var t = FindChildInHierarchy(clone.transform, gimbalName);
                    if (t != null) return t;
                }
            }

            // 3. Fall back to bottom-most named child
            Transform lowest = null;
            float lowestY = float.MaxValue;
            for (var i = 0; i < clone.transform.childCount; i++)
            {
                var child = clone.transform.GetChild(i);
                if (child.localPosition.y < lowestY)
                {
                    lowestY = child.localPosition.y;
                    lowest = child;
                }
            }
            if (lowest != null)
                return lowest;

            // 4. Fall back to part origin
            return clone.transform;
        }

        /// <summary>
        /// Check whether a part definition has a ModuleEngines or ModuleEnginesFX block.
        /// </summary>
        private static bool HasEngineModule(PartDefinition partDef)
        {
            if (partDef?.SourceNode == null) return false;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE") continue;
                var names = child.GetValues("name");
                if (names.Count == 0) continue;
                var moduleName = names[0].Trim();
                if (moduleName == "ModuleEngines" || moduleName == "ModuleEnginesFX")
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Parse thrustVectorTransformName from the first engine module in the part definition.
        /// </summary>
        private static string GetThrustVectorTransformName(PartDefinition partDef)
        {
            if (partDef?.SourceNode == null) return null;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE") continue;
                var names = child.GetValues("name");
                if (names.Count == 0) continue;
                var moduleName = names[0].Trim();
                if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX") continue;

                var vals = child.GetValues("thrustVectorTransformName");
                if (vals.Count > 0 && !string.IsNullOrEmpty(vals[0]))
                    return vals[0].Trim();
                return null;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Shared helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Get the PartDefinition for a part name from the registry's cached template.
        /// </summary>
        private static PartDefinition GetPartDefinitionForName(string partName, PartRegistry registry)
        {
            if (string.IsNullOrEmpty(partName) || registry == null)
                return null;
            var template = registry.LoadPart(partName);
            return template?.GetPartDefinition();
        }

        /// <summary>
        /// Search for a child transform by name in the clone hierarchy.
        /// Direct child lookup first, then recursive.
        /// </summary>
        private static Transform FindChildInHierarchy(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
                return null;

            // Direct child (fast path)
            var direct = root.Find(name);
            if (direct != null)
                return direct;

            // Recursive search
            return FindChildRecursiveStatic(root, name);
        }

        /// <summary>
        /// Plan 039e: capture <paramref name="transformName"/>'s rest <c>localRotation</c> under
        /// <paramref name="clone"/> into <paramref name="restRotations"/>, unless a rotation is
        /// already captured for that name — see <see cref="_wheelRestRotations"/>'s remarks on why
        /// reusing one entry per transform name (not per part instance) is correct here.
        /// </summary>
        private static void CaptureWheelRestPose(
            GameObject clone, string partName, string transformName, Dictionary<string, Quaternion> restRotations)
        {
            if (string.IsNullOrEmpty(transformName) || restRotations.ContainsKey(RestKey(partName, transformName)))
                return;

            var t = FindChildInHierarchy(clone.transform, transformName);
            if (t != null)
                restRotations[RestKey(partName, transformName)] = t.localRotation;
        }

        /// <summary>
        /// Plan 074 / 100: rest poses (wheel and gimbal) are cached per part TYPE and transform name.
        /// Keyed by name alone, a vessel mixing wheel types (a gear bay beside medium gear, both with
        /// a <c>SuspensionPivot</c>) gave every type the first type's rest pose, which put the
        /// bay's wheel 1.5 m off its strut; gimbals had the same flaw.
        /// </summary>
        private static string RestKey(string partName, string transformName) =>
            partName + "/" + transformName;

        /// <summary>A sim rotation delta (<see cref="PartPoseRules"/>) as the Unity quaternion with the same components.</summary>
        private static Quaternion ToUnity(Periapsis.Sim.Math.Quat q) =>
            new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);

        private static Transform FindChildRecursiveStatic(Transform parent, string name)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name)
                    return child;
                var found = FindChildRecursiveStatic(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Signature computation
        // ------------------------------------------------------------------

        private static string ComputePartsSignature(IReadOnlyList<RenderPartSnapshot> parts)
        {
            if (parts == null || parts.Count == 0)
                return string.Empty;

            var names = new string[parts.Count];
            for (var i = 0; i < parts.Count; i++)
                // Plan 072a: instance ids too, so pick markers never keep a stale id when a
                // vessel index is reused by a different vessel with the same part names.
                names[i] = (parts[i].PartName ?? "") + "#" + (parts[i].PartInstanceId ?? "");
            return string.Join("|", names);
        }

        private static string ComputeNamesSignature(IReadOnlyList<string> names)
        {
            if (names == null || names.Count == 0)
                return string.Empty;

            var safe = new string[names.Count];
            for (var i = 0; i < names.Count; i++)
                safe[i] = names[i] ?? "";
            return string.Join("|", safe);
        }

        // ------------------------------------------------------------------
        // Stale vessel cleanup
        // ------------------------------------------------------------------

        /// <summary>
        /// Destroy roots and children for vessel indices no longer present in the frame.
        /// </summary>
        private void RemoveStaleVessels(HashSet<int> seen, RenderFrameSnapshot frame)
        {
            var stale = new List<int>();
            foreach (var kv in _vesselRoots)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var idx in stale)
            {
                DestroyVesselRoot(idx);
            }
        }

        // ------------------------------------------------------------------
        // Pose / scale (same DisplayScale as bodies — Factor + Y↔Z)
        // ------------------------------------------------------------------

        /// <summary>
        /// Apply camera-local pose and mesh scale for a vessel root.
        /// Position: Y↔Z then <see cref="DisplayScale.SimToDisplay"/> (× Factor).
        /// Rotation: Y↔Z directions only (no Factor).
        /// For non-placeholder roots the scale is overridden to <c>Factor</c> after
        /// <see cref="VesselDisplay.ApplyVisual"/> so that children (positioned in
        /// vessel-body-local metres) are correctly converted to display units.
        /// </summary>
        private void PoseRoot(int vesselIndex, RenderVesselSnapshot vessel, float meshMetres, bool isNonPlaceholder)
        {
            if (!_vesselRoots.TryGetValue(vesselIndex, out var root) || root == null)
                return;

            var t = root.transform;
            var world = _host != null ? _host.Session?.World : null;
            var origin = _host != null && _host.LastFrame != null
                ? _host.LastFrame.CameraOriginInertial
                : default;
            var cache = new Dictionary<int, UnityEngine.Vector3>(1);
            var bodyRenderer = GetComponent<BodyRenderer>();
            // Position ALWAYS comes from the double-precision (sim − origin) × Factor path.
            //
            // Landed craft used to be placed through BodyRenderer.TryPlaceOnBody, which runs
            // BodyFixedToMeshLocal → TransformPoint → InverseTransformPoint on the body's own
            // transform. At Factor=1 that transform sits ~600,000 display units from the scene
            // origin (one body radius), where float32 has a 0.0625 m quantum — so a parked craft
            // snapped to a 6.25 cm grid, and because the body genuinely orbits its star the grid
            // slid every frame. Measured: vessel jitter range exactly 0.0625 (1 ULP) and
            // vessel↔KSC relative range exactly 0.125 (2 ULP).
            //
            // GetVesselDisplayPosition subtracts in double and casts to float once, so a
            // craft-focus origin yields a near-zero, fully precise result. A landed craft's sim
            // position is pinned in the BODY-FIXED frame and converted to inertial, so it already
            // co-rotates with the terrain — nothing is lost by dropping the body-transform path.
            //
            // In surface/rover mode additionally rotate through the focused body's inverse
            // frame so the display-space vessel position stays constant alongside the ground
            // (plan 041). NaN → inertial path unchanged.
            double vesselTheta = SurfaceFrameTheta(world);
            t.localPosition = world != null
                ? (vesselTheta != double.NaN
                    ? DisplayScale.GetVesselDisplayPosition(vesselIndex, world, origin, cache, vesselTheta)
                    : DisplayScale.GetVesselDisplayPosition(vesselIndex, world, origin, cache))
                : CameraLocalToDisplay(vessel.CameraLocalPosition);
            // Same frame as the position above: in surface/rover mode the attitude goes through the
            // body-fixed rotation too, so a landed craft turns with the ground.
            t.localRotation = Quaternion.LookRotation(
                DisplayScale.SimDirToDisplay(vessel.CameraLocalForward, vesselTheta),
                DisplayScale.SimDirToDisplay(vessel.CameraLocalUp, vesselTheta));

            // The root is drawn at the sim centre of mass, which already rests the craft on its part boxes (plan 095).

            var cam = GetComponent<SolarSystemCamera>();
            var cameraDistance = cam != null ? cam.distance : float.MaxValue;
            var bodyRadius = cam != null ? cam.FocusedBodyDisplayRadius : 0f;
            var closeMul = bodyRenderer != null ? bodyRenderer.closeLodMultiplier : 15f;
            var soiMul = bodyRenderer != null ? bodyRenderer.soiLodMultiplier : 100f;
            var tier = BodyRenderer.ComputeTier(cameraDistance, bodyRadius, closeMul, soiMul);
            var focused = cam != null && cam.focusVesselIndex == vesselIndex;
            var inSolarOrbit = false;
            if (world != null && vesselIndex >= 0 && vesselIndex < world.Vessels.Count)
                inSolarOrbit = VesselDisplay.IsSolarOrbit(world.Vessels[vesselIndex].Vessel.DominantBodyId);
            var sceneCam = cam != null ? cam.UnityCamera : Camera.main;
            VesselDisplay.ApplyVisual(
                t, meshMetres, cameraDistance, focused, tier, inSolarOrbit, sceneCam);

            // For non-placeholder roots, children are positioned in vessel-body-local
            // metres.  Override the root scale to Factor so that child positions are
            // correctly converted from metres to display units.  ApplyVisual uses
            // meshMetres * Factor which would over-scale when meshMetres > 1.
            // Plan 078 Block C: a released clamp (ground fixture) is not shown in the map view.
            var clampFixtureMap = t.Find("MapIcon");
            if (clampFixtureMap != null && world.Vessels[vesselIndex].Kind == Periapsis.Sim.World.VesselKind.GroundFixture)
                clampFixtureMap.gameObject.SetActive(false);

            if (isNonPlaceholder && t.gameObject.activeSelf)
            {
                var mapIcon = t.Find("MapIcon");
                var iconVisible = mapIcon != null && mapIcon.gameObject.activeSelf;
                if (!iconVisible)
                {
                    t.localScale = Vector3.one * WorldScale.Factor;
                }
            }
        }

        /// <summary>
        /// Camera-local metres → display position: Y↔Z (sim Z-up → Unity Y-up) then Factor.
        /// Same convention as <see cref="DisplayScale.GetBodyDisplayPosition"/> / orbit samples.
        /// </summary>
        private static Vector3 CameraLocalToDisplay(Periapsis.Sim.Math.Float3 f) =>
            DisplayScale.SimToDisplay(new Vector3(f.X, f.Z, f.Y));

        /// <summary>
        /// Vessel-body-frame part orientation → the child clone's Unity <c>localRotation</c>.
        ///
        /// <para>The vessel root's Unity local frame is the assembly (hangar) frame rotated by
        /// <c>CraftAssembly.AssemblyToBodyBasis</c> (call it B, +90° about X): that is exactly
        /// what the position path already does — assembly (x,y,z) → body (x,−z,y) applied
        /// straight to <c>localPosition</c> — and it is why the stack (assembly +Y) comes out
        /// along root-local +Z, which <see cref="PoseRoot"/> aims radially outward.</para>
        ///
        /// <para>A part <i>model</i> is authored in the same convention as the hangar: its own
        /// +Y is the stack axis. So the rotation the clone needs is model→root-local, i.e. the
        /// rigid rotation B composed with the part's assembly-frame rotation q:
        /// <c>B ⊗ q</c>. The sim hands us <c>VesselBodyLocalRotation = B q B⁻¹</c> (a
        /// conjugation — the correct <i>frame</i> change for a physical orientation, and
        /// identity-in/identity-out), so the renderer recovers the composition by
        /// right-multiplying: <c>(B q B⁻¹) ⊗ B = B ⊗ q</c>.</para>
        ///
        /// <para>CORRECTION (was <c>Quat.ToUnityHandedness()</c>): that call is conjugation by a
        /// 180° rotation about (0,1,1)/√2, so the whole chain collapsed to conjugation by 90°
        /// about +Z — a conjugation, hence identity-in/identity-out, hence every unrotated part
        /// rendered with its model +Y along root-local +Y (a lateral axis) and lay on its side
        /// while the stack itself stood correctly vertical. It also disagreed with the position
        /// path, which uses no handedness flip at all. The stored <c>.craft</c> rotation is
        /// Unity-authored data (a stock craft's upright stack parts are all <c>rot = 0,0,0,1</c>),
        /// not a sim-frame value, so no handedness conversion belongs anywhere in this path;
        /// what was missing was the model-frame composition with B.</para>
        /// </summary>
        private static Quaternion ToUnityPartRotation(Periapsis.Sim.Math.Quat bodyRotation)
        {
            // Plan 281: the sim's body rotation is the craft as built (the file's turn conjugated by the X mirror); the root's local frame is the
            // body frame with X mirrored, so the mirror is taken back first: M(B M q M B^-1) = B q B^-1, the value this method always received.
            var m = Periapsis.Sim.Craft.CraftAssembly.MirrorRotation(bodyRotation) * Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyBasis;
            return new Quaternion((float)m.X, (float)m.Y, (float)m.Z, (float)m.W);
        }

        /// <summary>
        /// A sim body-frame position or direction as the vessel root's local vector (plan 281). The body frame is the craft as built in the sim's right-handed
        /// frame; the root is built with <c>LookRotation</c>, a proper rotation, in a left-handed display, so its local X is the negative of body X (docs/23 §1.2)
        /// and every body-frame vector placed under the root takes that one reflection here. Its own inverse.
        /// </summary>
        public static Vector3 BodyToRootLocal(Periapsis.Sim.Math.Vec3 body) =>
            new Vector3(-(float)body.X, (float)body.Y, (float)body.Z);

        /// <summary>
        /// The focused body's rotation angle when the display is ground-locked (surface/rover mode),
        /// else NaN (inertial). Positions and directions must both use it.
        /// </summary>
        private double SurfaceFrameTheta(Sim.World.World world)
        {
            if (!(_host.Session.EffectiveViewMode is FlightViewMode.Surface or FlightViewMode.Rover))
                return double.NaN;
            var focusCam = GetComponent<SolarSystemCamera>();
            if (focusCam == null || world == null)
                return double.NaN;
            foreach (var b in world.Bodies)
                if (b.Id == focusCam.LodFocusBodyId)
                    return b.RotationAngleAt(_host.LastFrame.UniversalTime);
            return double.NaN;
        }

        /// <summary>
        /// Plan 072a: bounds of a part clone's renderers in the clone's own local space, so the
        /// pick box stays tight however the part is rotated or scaled.
        /// </summary>
        private static Bounds ComputePartLocalBounds(GameObject clone)
        {
            var t = clone.transform;
            var renderers = clone.GetComponentsInChildren<Renderer>();
            var any = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in renderers)
            {
                // Plan 074: corners of the mesh's own bounds, taken through the renderer's
                // transform. The world AABB (r.bounds) inflated the box whenever the vessel was
                // rotated, which showed once the box was re-measured in flight.
                Bounds mb;
                Matrix4x4 toWorld;
                if (r is SkinnedMeshRenderer smr) { mb = smr.localBounds; toWorld = r.transform.localToWorldMatrix; }
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) { mb = mf.sharedMesh.bounds; toWorld = r.transform.localToWorldMatrix; }
                else { mb = r.bounds; toWorld = Matrix4x4.identity; }
                var c = mb.center;
                var e = mb.extents;
                for (var k = 0; k < 8; k++)
                {
                    var corner = toWorld.MultiplyPoint3x4(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z));
                    var local = t.InverseTransformPoint(corner);
                    if (!any) { bounds = new Bounds(local, Vector3.zero); any = true; }
                    else bounds.Encapsulate(local);
                }
            }
            if (!any)
                return new Bounds(Vector3.zero, Vector3.one * 0.5f);
            // Enforce a minimum size so tiny parts are still clickable.
            var size = bounds.size;
            bounds.size = new Vector3(Mathf.Max(size.x, 0.1f), Mathf.Max(size.y, 0.1f), Mathf.Max(size.z, 0.1f));
            return bounds;
        }

    }
}
