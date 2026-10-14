// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds and poses the GameObjects for one vessel's parts directly from a
    /// <see cref="RenderVesselSnapshot"/>, with no live flight session
    /// (docs/plans/017-editor-catalogue-and-attach.md Solution §6 correction). This is
    /// deliberately a much smaller sibling of <c>PartVesselRenderer</c>: it reuses only the one
    /// part of that pipeline that has no session coupling — <see cref="PartRegistry"/>'s
    /// template/clone API — to clone and pose parts. <c>PartVesselRenderer</c> itself is
    /// flight-only (<c>[RequireComponent(typeof(DemoFreePlayHost))]</c>, reads
    /// <c>_host.Session.CurrentControls</c>/<c>_host.Session.World</c> for gimbal/thrust/
    /// body-relative logic) and is neither modified nor instantiated here.
    ///
    /// Parts sit neutral and unpowered on the hangar floor: no gimbal, shroud, or
    /// thrust-exhaust animation. That is correct for a static craft-builder preview, not a
    /// missing feature — nothing here reads engine/control state because none exists in this
    /// scene.
    ///
    /// Diffs by list index against the previously-instantiated clones rather than destroying
    /// and rebuilding the whole hierarchy on every <see cref="UpdateFromSnapshot"/> call: an
    /// index whose part name is unchanged from last time is only re-posed; a changed, newly
    /// added, or previously-failed-to-load index gets a fresh clone; indices beyond the new
    /// snapshot's part count are released back to <see cref="PartRegistry"/>.
    /// </summary>
    public class EditorPreviewRenderer : MonoBehaviour
    {
        /// <summary>Clone currently instantiated at each index (parallel to <see cref="_instancedPartNames"/>).</summary>
        private readonly List<GameObject> _instances = new List<GameObject>();

        /// <summary>Part name the clone at each index was built from, or null if that slot failed to load.</summary>
        private readonly List<string> _instancedPartNames = new List<string>();

        /// <summary>
        /// The GameObjects this renderer currently has instantiated, in the same order as the
        /// most recent snapshot's <c>Parts</c> list (a null entry marks a part whose clone
        /// failed to load). A later block (placement/raycast, per the task doc's Block 6) can
        /// raycast against these directly — <see cref="PartRegistry"/>'s clones already carry
        /// the colliders loaded from each part's model (see <c>PartLoader</c>'s
        /// collider-node handling), or map a raycast hit's <c>GameObject</c> back to a part
        /// index via this list.
        /// </summary>
        public IReadOnlyList<GameObject> Instances => _instances;

        // ------------------------------------------------------------------
        // Block 9: debug markers (centre of mass / centre of thrust)
        // ------------------------------------------------------------------

        /// <summary>
        /// Centre-of-mass debug marker: a small sphere at this component's own local origin —
        /// trivially the true CoM, since Block 1's <c>CraftAssembly.RebaseToCentreOfMass</c>
        /// already re-expresses every part relative to CoM. Unlike the flight scene's
        /// <c>PartVesselRenderer</c> (one marker per vessel, keyed by vessel index), this scene
        /// previews exactly one vessel at a time, so a single field is enough. Created lazily the
        /// first time <see cref="UpdateFromSnapshot"/> runs; never repositioned.
        /// </summary>
        private GameObject _comMarker;

        /// <summary>
        /// Centre-of-thrust debug marker: a thrust-weighted average of every posed engine part's
        /// thrust-application point. Recomputed at the end of every <see cref="UpdateFromSnapshot"/>
        /// call (this scene has no separate "layout changed" signal, and is not a per-frame hot
        /// path, so recomputing unconditionally is fine here).
        /// </summary>
        private GameObject _cotMarker;

        /// <summary>
        /// Whether <see cref="_cotMarker"/> currently has a meaningful position (at least one
        /// engine part with positive <c>maxThrust</c>). When false, the CoT marker stays hidden
        /// regardless of <see cref="_debugMarkersVisible"/> — "no engines" means "no point," not
        /// "the point is at the origin."
        /// </summary>
        private bool _cotAvailable;

        /// <summary>
        /// Shared visibility flag for both debug markers, toggled by <see cref="ToggleDebugMarkers"/>
        /// (wired to <c>EditorToolStrip</c>'s new button). Defaults to hidden.
        /// </summary>
        private bool _debugMarkersVisible;

        /// <summary>
        /// Block 10: current shared visibility state of both debug markers, so <c>EditorToolStrip</c>
        /// can drive its "CoM/CoT" button's highlight without duplicating this component's own state.
        /// </summary>
        public bool DebugMarkersVisible => _debugMarkersVisible;

        /// <summary>
        /// Shows/hides both debug markers together. CoT stays hidden even when
        /// <paramref name="visible"/> is true if the previewed craft has no engines
        /// (<see cref="_cotAvailable"/>).
        /// </summary>
        public void SetDebugMarkersVisible(bool visible)
        {
            _debugMarkersVisible = visible;
            if (_comMarker != null)
                _comMarker.SetActive(visible);
            if (_cotMarker != null)
                _cotMarker.SetActive(visible && _cotAvailable);
        }

        /// <summary>Flips both debug markers' shared visibility. Convenience for a UI button's onClick.</summary>
        public void ToggleDebugMarkers()
        {
            SetDebugMarkersVisible(!_debugMarkersVisible);
        }

        /// <summary>Rebuild/repose this renderer's clones from <paramref name="vessel"/>'s parts. A null
        /// vessel, or one whose <c>Parts</c> is null (per <see cref="RenderVesselSnapshot"/>'s
        /// own contract: null means "no assembly data supplied", never an empty-list stand-in),
        /// clears every clone this renderer owns.</summary>
        /// <param name="vessel">The vessel snapshot to render.</param>
        /// <param name="draftEntries">Optional entries from the editor draft. When provided,
        /// attach-node connections are used for shroud/fairing visibility instead of
        /// position-based heuristics (docs/01 §7.1).</param>
        public void UpdateFromSnapshot(RenderVesselSnapshot? vessel, IReadOnlyList<EditorAssemblyDraftEntry>? draftEntries = null)
        {
            var parts = vessel?.Parts;
            if (parts == null)
            {
                ClearAll();
                return;
            }

            Debug.Log($"[EditorPreviewRenderer] UpdateFromSnapshot: {parts.Count} parts");

            var registry = PartRegistry.Instance;

            // Trim any trailing clones beyond the new part count.
            while (_instances.Count > parts.Count)
            {
                ReleaseLast();
            }

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];

                if (i >= _instances.Count)
                {
                    _instances.Add(null);
                    _instancedPartNames.Add(null);
                }

                var needsReplace = _instances[i] == null || _instancedPartNames[i] != part.PartName;
                if (needsReplace)
                {
                    ReplaceAt(i, part, registry);
                }

                if (_instances[i] != null)
                {
                    Pose(_instances[i], part);
                    // Plan 237: a fuel line or strut linked in a loaded craft reaches its target; unlinked keeps the rest pose.
                    ApplyLinkedMesh(_instances[i], part, registry);
                    // Plan 075: show deployables in the pose they will launch in. Instances are
                    // index-parallel to the draft entries (PlacementController relies on the same).
                    var deploy = _instances[i].GetComponent<DeployAnimationPresenter>();
                    if (deploy != null)
                    {
                        var choice = draftEntries != null && i < draftEntries.Count
                            && draftEntries[i].LaunchSettings is { } ls
                            ? ls.Deploy : PartLaunchSettings.DeployChoice.Unset;
                        double? fraction = choice == PartLaunchSettings.DeployChoice.Extended ? 1.0
                            : choice == PartLaunchSettings.DeployChoice.Retracted ? 0.0
                            : (double?)null;
                        deploy.Apply(fraction, null, 0f); // instant: Apply samples the clip directly
                    }
                }
            }

            // Block 6: Shroud/fairing visibility based on actual node connections.
            // Engines should only show their fairings when there's a part attached below them
            // (to the bottom stack node). Uses draft entries when available; falls back to
            // Z-position heuristic when not (e.g., flight rendering via PartVesselRenderer).
            if (draftEntries != null && draftEntries.Count > 0 && registry != null)
            {
                ApplyShroudVisibilityByNode(parts, draftEntries);
            }

            // Block 9: recompute CoM/CoT debug markers from this call's (possibly rebuilt/reposed)
            // clones. No separate "layout changed" signal exists in this scene, and this is not a
            // per-frame hot path, so recomputing unconditionally on every call is fine here.
            UpdateDebugMarkers(parts, registry);
        }

        private void ReplaceAt(int index, RenderPartSnapshot part, PartRegistry registry)
        {
            if (_instances[index] != null && registry != null)
            {
                registry.ReleaseClone(_instances[index]);
            }

            var clone = registry != null ? registry.LoadForSlot(part.PartName) : null;
            if (clone == null)
            {
                Debug.LogWarning($"[EditorPreviewRenderer] Failed to load part: '{part.PartName}'");
            }
            else
            {
                // Parent to presentation root (which may be rotated for SPH) instead of directly
                // to this component's transform. This ensures all parts, gizmos and markers
                // inherit the facility-specific orientation together (038c Block 4).
                var controller = GetComponent<VesselEditorController>();
                var presentationRoot = controller != null ? controller.PresentationRoot : transform;
                clone.transform.SetParent(presentationRoot, worldPositionStays: false);
                EnsureCollider(clone);
                AttachDeployPresenter(clone, part.PartName, registry);
                Debug.Log($"[EditorPreviewRenderer] Loaded part '{part.PartName}' at index {index}, pose: pos={part.VesselBodyLocalPosition} rot={part.VesselBodyLocalRotation}");
            }

            _instances[index] = clone;
            _instancedPartNames[index] = part.PartName;
        }

        private static void ApplyLinkedMesh(GameObject clone, RenderPartSnapshot part, PartRegistry registry)
        {
            var presenter = clone.GetComponent<LinkedMeshPresenter>();
            if (presenter == null && part.LinkedMesh == null)
                return;
            var partDef = registry != null ? registry.LoadPart(part.PartName)?.GetPartDefinition() : null;
            LinkedMeshPresenter.TryApply(clone, partDef, part.LinkedMesh);
        }

        /// <summary>
        /// Plan 075: the plan 074 deploy presenter on deployable parts, defaulting to the same
        /// launch default flight uses (legs retracted, gear extended, panels retracted) so the
        /// preview no longer shows the model's stored pose.
        /// </summary>
        private static void AttachDeployPresenter(GameObject clone, string partName, PartRegistry registry)
        {
            var template = registry.LoadPart(partName);
            var partDef = template?.GetPartDefinition();
            if (partDef == null || !DeployAnimationData.TryParse(partDef, out var spec) || spec == null)
                return;
            var defaultFraction = WheelPartData.TryParseWheel(partDef, out var wheel)
                && CraftDeployStates.IsDeployableWheel(wheel)
                ? CraftDeployStates.LaunchDefault(wheel).FractionTowardExtended
                : 0.0;
            DeployAnimationPresenter.Attach(clone, spec.Value, template.Model, partName, defaultFraction);
        }

        private void ReleaseLast()
        {
            var last = _instances.Count - 1;
            var registry = PartRegistry.Instance;
            if (_instances[last] != null && registry != null)
            {
                registry.ReleaseClone(_instances[last]);
            }

            _instances.RemoveAt(last);
            _instancedPartNames.RemoveAt(last);
        }

        private void ClearAll()
        {
            while (_instances.Count > 0)
            {
                ReleaseLast();
            }
        }

        /// <summary>
        /// Add a BoxCollider on the instance root sized to the visual mesh bounds.
        /// Model <c>COL*</c> MeshColliders are often open cylinders (no caps), so a
        /// ray along the stack axis — clicking the top or bottom of a tank — misses
        /// every triangle. Skipping "already has a collider" left those faces
        /// unpickable. Node-gizmo renderers are excluded from the bounds.
        /// </summary>
        private static void EnsureCollider(GameObject go)
        {
            if (go.GetComponent<BoxCollider>() != null)
                return;

            // Bounds in the part's OWN local space: each mesh's local bounds, corner by corner, through
            // mesh-local -> world -> part-local. The earlier version took the world AABB and used its size
            // as the local size, which swapped axes on any rotated part (a tank laid on its side got a box
            // standing 0.35 m proud of its top, swallowing the clicks meant for a panel mounted there —
            // owner, 2026-10-08).
            var toLocal = go.transform.worldToLocalMatrix;
            var filters = go.GetComponentsInChildren<MeshFilter>();
            Bounds bounds = default;
            var hasBounds = false;
            for (var i = 0; i < filters.Length; i++)
            {
                var f = filters[i];
                if (f == null || f.sharedMesh == null || f.gameObject.name.StartsWith("node_"))
                    continue;
                var r = f.GetComponent<MeshRenderer>();
                if (r == null)
                    continue;
                var mb = f.sharedMesh.bounds;
                var m = toLocal * f.transform.localToWorldMatrix;
                for (var c = 0; c < 8; c++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3(
                        (c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    var local = m.MultiplyPoint3x4(corner);
                    if (!hasBounds)
                    {
                        bounds = new Bounds(local, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                        bounds.Encapsulate(local);
                }
            }

            if (!hasBounds)
                return;

            var box = go.AddComponent<BoxCollider>();
            if (go.GetComponent<EditorPickBox>() == null)
                go.AddComponent<EditorPickBox>();
            box.center = bounds.center;
            box.size = bounds.size;
        }

        /// <summary>
        /// Pose a clone from its vessel-body-local snapshot pose. Position is a straight
        /// double→float per-axis cast (vessel-body-local axes already match Unity's).
        /// <para>
        /// Rotation is ALSO a straight cast, deliberately WITHOUT <c>Quat.ToUnityHandedness()</c>
        /// — unlike <c>PartVesselRenderer.ReposeChildren</c>, which needs that conversion because
        /// its rotations come from parsed <c>.craft</c>/physics state in the sim's own
        /// right-handed convention. Every <see cref="EditorAssemblyDraft"/> entry this renderer
        /// displays is authored entirely through this editor's own Unity gizmo/ghost transforms
        /// (<c>EditorOffsetGizmo</c>/<c>PlacementController</c>'s <c>UnityWorldToAssemblyPose</c>
        /// family, which for the same reason do not apply the handedness flip going in) — there
        /// is no file-parsed data in this pipeline to convert. Applying ToUnityHandedness here
        /// double-converted every rotated part's display, most visibly on a Mirror/Radial
        /// symmetry copy (genuinely rotated relative to its sibling) — see
        /// docs/plans/017c-editor-offset-and-rotate.md.
        /// </para>
        /// </summary>
        private static void Pose(GameObject go, RenderPartSnapshot part)
        {
            // The snapshot carries VESSEL-BODY poses (+Z nose), because
            // SimPresentationAdapter.BuildVesselSnapshot runs every part through
            // CraftAssembly.AssemblyToBodyPose for the flight renderer. The hangar is not the
            // flight frame: its Unity world is the ASSEMBLY (VAB) frame (+Y stack), which is what
            // PlacementController/EditorOffsetGizmo now store and what the .craft writer emits.
            // So undo the change of basis here rather than leaving it undone at the write
            // boundary — see PlacementController.UnityTransformToAssemblyPose's correction note.
            var assembly = CraftAssembly.BodyToAssemblyPose(
                new Periapsis.Sim.Math.Pose(part.VesselBodyLocalPosition, part.VesselBodyLocalRotation));

            var pos = assembly.Position;
            go.transform.localPosition = new Vector3((float)pos.X, (float)pos.Y, (float)pos.Z);

            var rot = assembly.Rotation;
            go.transform.localRotation = new Quaternion((float)rot.X, (float)rot.Y, (float)rot.Z, (float)rot.W);
        }

        // ------------------------------------------------------------------
        // Block 6: Shroud/fairing visibility based on actual node connections
        // ------------------------------------------------------------------

        /// <summary>
        /// Show/hide shroud meshes on engine parts based on whether a child part is actually
        /// attached to their bottom stack node (via draft entries), instead of using the
        /// Z-position heuristic from PartVesselRenderer.ApplyShroudVisibility.
        /// </summary>
        private void ApplyShroudVisibilityByNode(
            IReadOnlyList<RenderPartSnapshot> parts,
            IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            // Build a set: parentEntryId → childNodeKeys that are attached below it.
            // We only care when a child uses a BOTTOM node (node_stack_bottom or Base),
            // meaning it sits underneath the parent and the parent should show its fairing.
            var childrenOnBottom = new HashSet<string>();
            foreach (var entry in entries)
            {
                // ParentNodeKey is the node ON THE PARENT that this child attaches to.
                // If it's a bottom node, the child sits below the parent → parent shows fairing.
                if (!string.IsNullOrEmpty(entry.ParentEntryId) && !string.IsNullOrEmpty(entry.ParentNodeKey))
                {
                    if (entry.ParentNodeKey.IndexOf("bottom", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        entry.ParentNodeKey.IndexOf("Base", System.StringComparison.Ordinal) == 0)
                    {
                        childrenOnBottom.Add(entry.ParentEntryId);
                    }
                }
            }

            // For each engine part, toggle shroud visibility based on whether something
            // is attached to its bottom node.
            for (var i = 0; i < parts.Count && i < _instances.Count; i++)
            {
                var clone = _instances[i];
                if (clone == null) continue;

                // Get PartDefinition by name lookup through the registry template cache
                var partName = parts[i].PartName;
                var registry = PartRegistry.Instance;
                var partDef = registry != null && registry.TryGetTemplate(partName, out var tmpl)
                    ? tmpl?.GetPartDefinition()
                    : null;
                if (partDef == null) continue;

                // Skip non-engine parts
                if (!EnginePartData.TryParseJettison(partDef, out var jettisons))
                    continue;

                // Check if any child is attached below this engine
                var parentId = entries.Count > i ? entries[i].EntryId : null;
                bool hasChildOnBottom = !string.IsNullOrEmpty(parentId) && childrenOnBottom.Contains(parentId);

                // Toggle shroud meshes: show ONLY when something is attached below
                if (jettisons.Count > 0 && jettisons[0].JettisonNames.Length > 0)
                {
                    var jettisonName = jettisons[0].JettisonNames[0];
                    var shroudTransform = FindChildInHierarchy(clone.transform, jettisonName);
                    if (shroudTransform != null)
                    {
                        shroudTransform.gameObject.SetActive(hasChildOnBottom);
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // Block 9: debug markers (centre of mass / centre of thrust)
        // ------------------------------------------------------------------

        /// <summary>
        /// Ensures <see cref="_comMarker"/>/<see cref="_cotMarker"/> exist (creating them on first
        /// use, parented to this component's own <c>transform</c> — there is no separate per-vessel
        /// "root" GameObject in this scene, unlike <c>PartVesselRenderer</c>'s vessel roots), then
        /// recomputes the CoT marker's position from every currently-posed engine clone.
        /// </summary>
        private void UpdateDebugMarkers(IReadOnlyList<RenderPartSnapshot> parts, PartRegistry registry)
        {
            // Markers hang off the presentation root, not this transform: in the hangar that root
            // carries the 90 degree lay-along-the-floor rotation, and a marker parented anywhere
            // else would stay upright while the craft it annotates does not. Everything the player
            // sees in assembly space inherits exactly one rotation, from one parent.
            var markerController = GetComponent<VesselEditorController>();
            var markerParent = markerController != null && markerController.PresentationRoot != null
                ? markerController.PresentationRoot
                : transform;

            if (_comMarker == null)
            {
                _comMarker = CreateDebugMarker(markerParent, "DebugMarker_CoM", Color.yellow);
                _comMarker.transform.localPosition = Vector3.zero;
                _comMarker.SetActive(_debugMarkersVisible);
            }

            if (_cotMarker == null)
            {
                _cotMarker = CreateDebugMarker(markerParent, "DebugMarker_CoT", Color.cyan);
                _cotMarker.SetActive(false);
            }

            var weightedSum = Vector3.zero;
            double weightSum = 0;

            for (var i = 0; i < parts.Count && i < _instances.Count; i++)
            {
                var clone = _instances[i];
                if (clone == null) continue;

                // Same PartDefinition lookup ApplyShroudVisibilityByNode already uses — don't
                // invent a second one.
                var partName = parts[i].PartName;
                var partDef = registry != null && registry.TryGetTemplate(partName, out var tmpl)
                    ? tmpl?.GetPartDefinition()
                    : null;
                if (partDef == null) continue;

                if (!HasEngineModule(partDef)) continue;

                var thrustT = FindThrustTransform(clone, partDef);
                if (thrustT == null) continue;

                var maxThrust = GetMaxThrust(partDef);
                if (maxThrust <= 0) continue;

                var localPoint = transform.InverseTransformPoint(thrustT.position);
                weightedSum += localPoint * (float)maxThrust;
                weightSum += maxThrust;
            }

            if (weightSum > 0)
            {
                _cotMarker.transform.localPosition = weightedSum / (float)weightSum;
                _cotAvailable = true;
            }
            else
            {
                _cotAvailable = false;
            }

            _cotMarker.SetActive(_debugMarkersVisible && _cotAvailable);
        }

        /// <summary>
        /// A small, clearly-visible sphere primitive used for a debug marker. Duplicated from
        /// <c>PartVesselRenderer.CreateDebugMarker</c> rather than shared — this file already
        /// duplicates small Unity utilities against that renderer (see <see cref="FindChildInHierarchy"/>'s
        /// own doc comment) rather than introducing cross-file coupling between the flight and
        /// editor renderers.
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
        /// Find the thrust transform for CoT weighting. Cascade: <c>thrustVectorTransformName</c>
        /// from the engine module → gimbal transform name → bottom-most named child → part origin.
        /// Duplicated from <c>PartVesselRenderer.FindThrustTransform</c> (same reasoning as
        /// <see cref="CreateDebugMarker"/>).
        /// </summary>
        private static Transform FindThrustTransform(GameObject clone, PartDefinition partDef)
        {
            var thrustName = GetThrustVectorTransformName(partDef);
            if (!string.IsNullOrEmpty(thrustName))
            {
                var t = FindChildInHierarchy(clone.transform, thrustName);
                if (t != null) return t;
            }

            if (EnginePartData.TryParseGimbal(partDef, out var gimbals) && gimbals.Count > 0)
            {
                var gimbalName = gimbals[0].GimbalTransformName;
                if (!string.IsNullOrEmpty(gimbalName))
                {
                    var t = FindChildInHierarchy(clone.transform, gimbalName);
                    if (t != null) return t;
                }
            }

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

            return clone.transform;
        }

        /// <summary>
        /// Check whether a part definition has a <c>ModuleEngines</c>/<c>ModuleEnginesFX</c> block.
        /// Duplicated from <c>PartVesselRenderer.HasEngineModule</c> (same reasoning as
        /// <see cref="CreateDebugMarker"/>).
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
        /// Parse <c>thrustVectorTransformName</c> from the first engine module in the part
        /// definition. Duplicated from <c>PartVesselRenderer.GetThrustVectorTransformName</c>.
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

        /// <summary>
        /// Parse <c>maxThrust</c> from the first <c>ModuleEngines</c>/<c>ModuleEnginesFX</c> module in
        /// a part definition. Returns 0 if not found. Duplicated from
        /// <c>PartVesselRenderer.GetMaxThrust</c> (same reasoning as <see cref="CreateDebugMarker"/>).
        /// </summary>
        private static double GetMaxThrust(PartDefinition partDef)
        {
            if (partDef?.SourceNode == null) return 0;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE") continue;
                var names = child.GetValues("name");
                if (names.Count == 0) continue;
                var moduleName = names[0].Trim();
                if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX") continue;

                var vals = child.GetValues("maxThrust");
                if (vals.Count > 0 &&
                    double.TryParse(vals[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var thrust) &&
                    thrust > 0)
                    return thrust;
            }
            return 0;
        }

        /// <summary>Find a child transform by name (recursive search). Same utility as PartVesselRenderer.</summary>
        private static Transform FindChildInHierarchy(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
                return null;

            var direct = parent.Find(name);
            if (direct != null)
                return direct;

            for (var i = 0; i < parent.childCount; i++)
            {
                var found = FindChildInHierarchy(parent.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }
    }

    /// <summary>
    /// Marker on the bounds box <see cref="EditorPreviewRenderer"/> adds for pick-up.
    /// Surface-attach raycasts skip this collider and use the part's mesh collider so a
    /// tank hull stays round instead of following the box.
    /// </summary>
    public sealed class EditorPickBox : MonoBehaviour
    {
    }
}
