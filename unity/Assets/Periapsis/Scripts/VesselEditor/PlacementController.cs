// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Vec3 = Periapsis.Sim.Math.Vec3;
using Quat = Periapsis.Sim.Math.Quat;
using SimPose = Periapsis.Sim.Math.Pose; // UnityEngine also defines a Pose struct

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Owns the part-in-hand interaction (docs/plans/017-editor-catalogue-and-attach.md
    /// Solution §4/§5, task doc Block 6): spawns a preview clone when a catalogue row is
    /// picked, follows the cursor with it, detects the nearest legal candidate attach node on
    /// whatever placed part is under the cursor, and commits the attachment to
    /// <see cref="VesselEditorController.Draft"/> on click.
    ///
    /// The very first part placed has nothing to attach to, so it skips the whole
    /// hover/candidate flow and goes straight to <see cref="EditorAssemblyDraft.PlaceRoot"/>
    /// (Solution §4 does not describe a hover step for the root; the root sits at the
    /// assembly origin).
    ///
    /// Left-click commits a legal candidate; dropping the ghost on the catalogue
    /// panel (or clicking a catalogue row) discards it — including parts picked off
    /// the craft, which are deleted rather than restored. Escape cancels an
    /// in-progress placement: a part picked from the catalogue (or duplicated with
    /// Shift+click) is discarded; a part picked off the craft (or a free-placed
    /// part) is restored to the pose and attachment it left. A still right-click
    /// (no drag) also drops the in-hand part the same way; right-drag is reserved
    /// for <see cref="EditorOrbitCamera"/> and does not pick up, drop, or cancel.
    /// Shift+left-click on a placed part copies that part and
    /// everything attached beneath it — not the parent chain — onto the cursor; the
    /// original stays. While placing, WASD/QE
    /// rotate the ghost 90° about the world axes (W/S about X, A/D about Z, Q/E about
    /// Y); hold Shift for a 180° flip on the same axis.
    /// </summary>
    public class PlacementController : MonoBehaviour
    {
        [Header("Raycasting")]
        [Tooltip("Max distance (metres) for the placement raycast against placed-part colliders.")]
        public float maxRaycastDistance = 1000f;

        private enum State
        {
            Idle,
            Placing,
        }

        private State _state = State.Idle;

        // Explicit mask excluding "Ignore Raycast" for the placement raycast below.
        private static int PlacementRaycastMask;

        // Scratch buffer for surface-attach raycasts (skip the editor pick box).
        private readonly RaycastHit[] _surfaceHits = new RaycastHit[32];

        // Wired scene components. _controller/_catalogueUI are baked into the scene by
        // SceneBuilder and exist from scene load; _previewRenderer is added lazily at runtime
        // by VesselEditorController (see PreviewRenderer below), so it is looked up on demand
        // rather than cached once in Start.
        private VesselEditorController _controller;
        private PartCatalogueUI _catalogueUI;
        private EditorPreviewRenderer _previewRenderer;
        private EditorOffsetGizmo OffsetGizmo
        {
            get
            {
                if (_offsetGizmo == null)
                    _offsetGizmo = FindFirstObjectByType<EditorOffsetGizmo>();
                return _offsetGizmo;
            }
        }

        private EditorOffsetGizmo _offsetGizmo;

        // In-hand state, valid only while _state == State.Placing.
        private PartDefinition _inHandPart;
        private GameObject _inHandClone;

        // Set when the in-hand part was picked off the craft (not the catalogue). Cancel
        // restores these entries — the picked part and its subtree — to the draft.
        private EditorAssemblyDraftEntry[] _restoreOnCancel;

        // Set when the in-hand ghost is a Shift+click duplicate: the copied subtree (clicked
        // part first, then descendants). Originals stay in the draft; cancel discards this.
        private EditorAssemblyDraftEntry[] _inHandSubtree;

        // Extra clones parented under _inHandClone so a duplicated tree follows the cursor.
        private readonly List<GameObject> _inHandExtraClones = new List<GameObject>();

        // Extra copies of the whole in-hand branch (root + descendants) for Mirror/Radial.
        // Separate from _inHandExtraClones so a picked-up tree can still be fanned.
        private sealed class SymmetryGhostTree
        {
            public GameObject Root;
            public readonly List<GameObject> Descendants = new List<GameObject>();
        }

        private readonly List<SymmetryGhostTree> _symmetryGhosts = new List<SymmetryGhostTree>();

        // WASD/QE extra rotation, always starts at identity. Multiplied on top of
        // <see cref="_inHandBaseRotation"/> while free-hovering.
        private Quaternion _inHandRotation = Quaternion.identity;
        // Plan 057: Q/E roll about the surface normal while surface-attaching, in degrees.
        private float _surfaceRoll;

        /// <summary>
        /// W/A/S/D tilt of a surface-attached part, in the surface frame (z = outward normal,
        /// y = the parent's axis projected onto the surface). Q/E roll stays in
        /// <see cref="_surfaceRoll"/>.
        /// </summary>
        private Quaternion _surfaceTilt = Quaternion.identity;

        // Orientation of the assembly as picked or copied (identity for a catalogue pick).
        private Quaternion _inHandBaseRotation = Quaternion.identity;

        // True when the ghost came from the craft (pick-up or Shift+click copy), not the
        // catalogue. Copied tanks often have identity world rotation, so we cannot detect
        // that by comparing _inHandBaseRotation to identity — that path ran the catalogue
        // surface-align and yawed the pair 90° CCW from how it floated.
        private bool _inHandFromCraft;

        // True when the in-hand ghost is the draft root that was picked off the craft.
        // Free-drop inserts it back as root at the ghost pose, not as a parked PlaceFree part.
        private bool _inHandWasRoot;

        // HandlePartSelected may run in the same frame as this Update's left-click.
        // When it does, skip the catalogue-drop discard so we do not immediately
        // throw away the part that was just picked from a row.
        private bool _pickedFromCatalogueThisFrame;

        // Plan 052 Block 8: double-click to centre camera on a part.
        private float _lastLeftClickTime;
        private string _lastLeftClickEntryId;
        private const float DoubleClickWindow = 0.3f;

        // Right-press tracking: a still click drops an in-hand part; a drag is camera-only.
        private bool _rightPressArmed;
        private bool _rightDragged;
        private Vector2 _rightPressScreenPos;
        private const float RightClickSlopPixels = 5f;

        // Current candidate, valid only while _hasCandidate is true (recomputed every frame).
        private bool _hasCandidate;
        private bool _surfaceAttach;
        private Vector3 _surfaceHitPoint;
        private Vector3 _surfaceHitNormal;
        private string _candidateParentEntryId;
        private AttachmentNode _candidateParentNode;
        private AttachmentNode _candidateChildNode;

        /// <summary>
        /// <see cref="EditorPreviewRenderer"/> is not baked into the scene by <c>SceneBuilder</c> —
        /// <see cref="VesselEditorController"/> adds it to itself lazily, inside its own
        /// <c>Start</c>. MonoBehaviour <c>Start</c> order across scene objects is unspecified
        /// (the same caution <c>PartDemoBootstrap</c> and <c>VesselEditorController</c> already
        /// record for their own dependencies), so this controller's own <c>Start</c> might run
        /// before the renderer exists. Re-attempting the lookup on every access — mirroring
        /// <see cref="VesselEditorController"/>'s own <c>PreviewRenderer</c> property — means the
        /// first successful access wins regardless of ordering, rather than caching a null
        /// forever.
        /// </summary>
        private EditorPreviewRenderer PreviewRenderer
        {
            get
            {
                if (_previewRenderer == null)
                    _previewRenderer = FindFirstObjectByType<EditorPreviewRenderer>();
                return _previewRenderer;
            }
        }

        void Awake()
        {
            var ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            PlacementRaycastMask = ignoreRaycastLayer >= 0 ? ~(1 << ignoreRaycastLayer) : ~0;
        }

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            _catalogueUI = FindFirstObjectByType<PartCatalogueUI>();

            if (_controller == null || _catalogueUI == null)
            {
                Debug.LogError("[Periapsis] PlacementController: required scene component(s) not found; placement disabled.");
                enabled = false;
                return;
            }

            _catalogueUI.OnPartSelected += HandlePartSelected;
        }

        void OnDestroy()
        {
            if (_catalogueUI != null)
                _catalogueUI.OnPartSelected -= HandlePartSelected;

            ReleaseInHandClone();
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            // Right-drag belongs to the orbit camera. A still right-click (press+release
            // without moving past the slop) drops the in-hand part. Track this in both
            // Idle and Placing so a drag that starts on a click is never treated as a drop.
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    _rightPressArmed = true;
                    _rightDragged = false;
                    _rightPressScreenPos = CursorPosition(mouse);
                }
                else if (_rightPressArmed && mouse.rightButton.isPressed)
                {
                    var move = CursorPosition(mouse) - _rightPressScreenPos;
                    if (move.sqrMagnitude > RightClickSlopPixels * RightClickSlopPixels)
                        _rightDragged = true;
                }

                if (mouse.rightButton.wasReleasedThisFrame)
                {
                    var drop = _rightPressArmed && !_rightDragged && _state == State.Placing;
                    // Plan 075: still right-click in idle on a placed part opens the part window.
                    var idleClickPart = _rightPressArmed && !_rightDragged && _state == State.Idle;
                    _rightPressArmed = false;
                    _rightDragged = false;
                    if (drop)
                    {
                        CancelPlacement();
                        _pickedFromCatalogueThisFrame = false;
                        return;
                    }
                    if (idleClickPart && !IsPointerOverUi(mouse))
                    {
                        HandleIdleRightClick(mouse);
                    }
                }
            }

            // Ignore left-clicks while the right button is held so an orbit never
            // picks a part off the craft or commits a placement.
            var rightHeld = mouse != null && mouse.rightButton.isPressed;

            if (_state == State.Idle)
            {
                if (keyboard != null && keyboard[InputBindings.Editor.ClearGizmoSelection].wasPressedThisFrame && OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();

                // Hangar tool (017c): Place picks up; Move/Rotate select an attached child.
                // Parked parts always pick up. Catalogue clicks stay UI.
                if (mouse != null && mouse.leftButton.wasPressedThisFrame && !rightHeld)
                {
                    var overUi = IsPointerOverUi(mouse);
                    if (!overUi)
                        HandleIdleLeftClick();
                }
                _pickedFromCatalogueThisFrame = false;
                return;
            }

            // _state == State.Placing
            if (keyboard != null && keyboard[InputBindings.Editor.CancelPlacement].wasPressedThisFrame)
            {
                CancelPlacement();
                return;
            }

            HandleInHandRotation();
            UpdateCandidateAndFollowCursor();

            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !rightHeld)
            {
                if (_pickedFromCatalogueThisFrame)
                {
                    // Row click already swapped the in-hand part this frame.
                }
                else if (IsPointerOverCatalogue(mouse))
                {
                    // Drop onto the list: delete the ghost, do not restore a pick-up.
                    DiscardPlacement();
                }
                else
                {
                    CommitPlacement();
                }
            }

            _pickedFromCatalogueThisFrame = false;
        }

        /// <summary>
        /// Catalogue row clicked (<see cref="PartCatalogueUI.OnPartSelected"/>). The very first
        /// part goes straight onto the draft as the root — Solution §4 has no hover/attach step
        /// for it, since there is nothing yet to attach to. Every subsequent part enters
        /// placement mode: a preview clone follows the cursor until committed or cancelled.
        /// </summary>
        private void HandlePartSelected(PartDefinition part)
        {
            _pickedFromCatalogueThisFrame = true;
            _controller.Draft.HangarTool = EditorHangarTool.Place;
            if (OffsetGizmo != null)
                OffsetGizmo.ClearSelection();

            if (_state == State.Placing)
                DiscardPlacement();

            if (_controller.Draft.RootEntryId == null)
            {
                _controller.Draft.PlaceRoot(part.Name);
                _controller.RebuildPreview();
                return;
            }

            var registry = PartRegistry.Instance;
            var clone = registry != null ? registry.LoadForSlot(part.Name) : null;
            if (clone == null)
            {
                Debug.LogWarning($"[Periapsis] PlacementController: failed to load preview clone for '{part.Name}'");
                return;
            }

            // Kept off the default raycast layers so this controller's own placement raycast
            // (which explicitly passes PlacementRaycastMask) never hits its own in-hand clone
            // instead of a placed part behind it.
            SetLayerRecursively(clone, LayerMask.NameToLayer("Ignore Raycast"));

            _inHandPart = part;
            _inHandClone = clone;
            _restoreOnCancel = null;
            _inHandSubtree = null;
            _inHandRotation = Quaternion.identity;
            _surfaceRoll = 0f;
            _surfaceTilt = Quaternion.identity;
            _inHandBaseRotation = Quaternion.identity;
            _inHandFromCraft = false;
            _inHandWasRoot = false;
            _state = State.Placing;

            // Hide shroud/fairing meshes on the preview clone — easier to see the part mesh
            // while moving it around the craft. Fairings reappear after commit when a child
            // sits below the engine (handled by ApplyShroudVisibilityByNode in PreviewRenderer).
            ApplyShroudVisibility(clone, part);
        }

        /// <summary>
        /// Each frame while placing: raycast from the cursor against placed parts. If we hit
        /// a placed part with a legal candidate node, snap the ghost to the attach pose
        /// computed by <see cref="ComputeGhostPose"/>. Otherwise compute a free-floating
        /// position on the fixed 2D editor plane (XY, normal +Z) so the user steers the
        /// ghost in 2D — depth (Z) is locked to the craft anchor's Z.
        /// </summary>
        private void UpdateCandidateAndFollowCursor()
        {
            _hasCandidate = false;
            _surfaceAttach = false;

            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _inHandClone == null)
                return;

            // Move ghost to follow cursor on plane perpendicular to camera
            var ghostPos = FreeHoverPosition(camera);
            var ghostRot = CurrentFreeRotation();

            // A picked-up root stays a root on drop — do not snap it on as a child.
            // Stack nodes are searched whatever the symmetry count. CORRECTION: this used to skip
            // the stack search whenever RadialCount > 1, on the assumption that any placement
            // under symmetry is a radial copy. A symmetry setting left above 1x then made every
            // stack part un-snappable (017d hit it once via Clear(); a picked-up tank with three
            // radial decouplers could not go back on its decoupler). Symmetry for a stack attach
            // is decided in CollectSymmetryCopies instead.
            if (!_inHandWasRoot && PreviewRenderer != null)
            {
                // The shared rule (EditorPlacement): the nearest free, mating, legal stack node within snap distance, on the first parent that has one.
                var ghostAssembly = UnityWorldToAssemblyPose(ghostPos, CurrentFreeRotation());
                var found = EditorPlacement.FindStackCandidate(
                    _controller.Draft, TryGetPart, InstanceAssemblyPose, _inHandPart, ghostAssembly.Position, ghostAssembly.Rotation);
                if (found is { } stack)
                {
                    _candidateParentNode = stack.ParentNode;
                    _candidateChildNode = stack.ChildNode;
                    _candidateParentEntryId = stack.ParentEntryId;
                    _hasCandidate = true;
                    ComputeGhostPose(ghostPos, out var snappedPos, out var snappedRot);
                    ghostPos = snappedPos;
                    ghostRot = snappedRot;
                }
            }

            if (!_inHandWasRoot && !_hasCandidate)
                EvaluateSurfaceCandidate(camera);

            if (_hasCandidate)
            {
                ComputeGhostPose(ghostPos, out var snappedPos, out var snappedRot);
                ghostPos = snappedPos;
                ghostRot = snappedRot;
            }

            _inHandClone.transform.SetPositionAndRotation(ghostPos, ghostRot);
            UpdateSymmetryGhosts();
        }

        /// <summary>
        /// Plan 134: read-only report of what <see cref="EditorPlacement.FindStackCandidate"/> would decide for every node of
        /// the entry <paramref name="targetEntryId"/> with <paramref name="partName"/> in hand. Takes the
        /// catalogue definition directly, so no ghost, no mouse and no state change. One line per node:
        /// key, kind, occupied (and by which entry), mating node, compatibility verdict, world position.
        /// The 0.5 m snap radius is a hover test and is not part of the report (see the last line).
        /// </summary>
        public string DiagnoseAttach(string partName, string targetEntryId)
        {
            var controller = _controller != null ? _controller : FindFirstObjectByType<VesselEditorController>();
            var catalogueUI = _catalogueUI != null ? _catalogueUI : FindFirstObjectByType<PartCatalogueUI>();
            if (controller == null || catalogueUI == null)
                return "no editor controller or catalogue";
            if (!catalogueUI.TryGetPartByName(partName, out var held) || held == null)
                return "held part not in catalogue: " + partName;

            var draft = controller.Draft;
            var entries = draft.Entries;
            var parentIndex = -1;
            for (var i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].EntryId, targetEntryId, System.StringComparison.Ordinal))
                {
                    parentIndex = i;
                    break;
                }
            }
            if (parentIndex < 0)
                return "no entry " + targetEntryId + " (entries=" + entries.Count + ")";

            var parentEntry = entries[parentIndex];
            if (!catalogueUI.TryGetPartByName(parentEntry.PartName, out var parentPart) || parentPart == null)
                return "target part not in catalogue: " + parentEntry.PartName;

            var renderer = PreviewRenderer;
            Transform instance = null;
            if (renderer != null && parentIndex < renderer.Instances.Count && renderer.Instances[parentIndex] != null)
                instance = renderer.Instances[parentIndex].transform;

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append("DiagnoseAttach held=").Append(partName)
              .Append(" target=").Append(targetEntryId).Append(' ').Append(parentEntry.PartName)
              .Append(" entries=").Append(entries.Count)
              .Append(" instance=").Append(instance != null ? "yes" : "NO")
              .Append(" heldRules=").Append(RulesText(held.AttachRules))
              .Append(" targetRules=").Append(RulesText(parentPart.AttachRules)).Append('\n');

            var nodes = parentPart.GetAttachmentNodes();
            if (nodes.Count == 0)
                sb.Append("  (target part has no attach nodes)\n");
            foreach (var node in nodes)
            {
                var surface = AttachmentNode.IsSurfaceKey(node.Key);
                sb.Append("  ").Append(node.Key).Append(surface ? " surface" : " stack");

                var occupiedBy = FindOccupant(entries, parentEntry.EntryId, node.Key);
                sb.Append(" occupied=").Append(occupiedBy ?? (surface ? "n/a" : "no"));

                if (surface)
                {
                    sb.Append(" skipped=surface-node\n");
                    continue;
                }

                if (TryGetMatingNode(held, node, out var childNode))
                    sb.Append(" mate=").Append(childNode.Key);
                else
                {
                    sb.Append(" mate=NONE\n");
                    continue;
                }

                var compat = AttachmentCompatibility.Evaluate(
                    inHandNode: childNode,
                    inHandAttachRules: held.AttachRules,
                    placedNode: node,
                    placedAttachRules: parentPart.AttachRules);
                sb.Append(" legal=").Append(compat.IsLegal ? "yes" : "NO")
                  .Append(" confidence=").Append(compat.Confidence);

                var local = NodeLocalPosition(node);
                sb.Append(" local=(").Append(local.x.ToString("F3", ci)).Append(',')
                  .Append(local.y.ToString("F3", ci)).Append(',').Append(local.z.ToString("F3", ci)).Append(')');
                if (instance != null)
                {
                    var w = instance.TransformPoint(local);
                    sb.Append(" world=(").Append(w.x.ToString("F3", ci)).Append(',')
                      .Append(w.y.ToString("F3", ci)).Append(',').Append(w.z.ToString("F3", ci)).Append(')');
                }
                sb.Append(" wouldSnap=").Append(occupiedBy == null && compat.IsLegal ? "yes" : "NO").Append('\n');
            }
            sb.Append("  note: hover also needs the held node within 0.5 m of the target node (not evaluated here)\n");
            return sb.ToString();
        }

        private static string RulesText(bool[] rules) => EditorPlacement.RulesText(rules);

        /// <summary>Describes which draft entry holds <paramref name="nodeKey"/> of <paramref name="entryId"/>, or null.</summary>
        private static string FindOccupant(IReadOnlyList<EditorAssemblyDraftEntry> entries, string entryId, string nodeKey) =>
            EditorPlacement.FindOccupant(entries, entryId, nodeKey);

        /// <summary>
        /// Compute a free-floating ghost position when not snapped to a candidate node.
        /// Projects the mouse cursor onto a 2D editor plane through the craft cluster
        /// centre — restricting movement to 2D so snapping is easier (no depth axis to
        /// worry about). The plane is the one the craft is actually built in: it holds
        /// the build axis and the hangar's vertical, so the locked-out axis is always
        /// the one you never want to slide a part along.
        /// </summary>
        private Vector3 FreeHoverPosition(Camera camera)
        {
            // Anchor: average position of all placed instances.
            var previewRenderer = FindFirstObjectByType<EditorPreviewRenderer>();
            Vector3 anchor = Vector3.zero;
            int count = 0;
            if (previewRenderer != null)
            {
                foreach (var inst in previewRenderer.Instances)
                {
                    if (inst != null)
                    {
                        anchor += inst.transform.position;
                        count++;
                    }
                }
            }

            // Empty draft (picked-up root took the last connected parts): still project
            // the cursor onto the editor plane through the origin. Returning the origin
            // here nailed the ghost to (0,0,0) every frame — the same pose PlaceRoot uses
            // — so picking the root looked like a no-op.
            if (count == 0)
                anchor = Vector3.zero;

            var editorPlane = new Plane(EditorPlaneNormal, anchor);

            var mouse = Mouse.current;
            if (mouse != null)
            {
                var ray = camera.ScreenPointToRay(CursorPosition(mouse));
                if (editorPlane.Raycast(ray, out var dist))
                {
                    return ray.GetPoint(dist);
                }
            }

            // Fallback: the anchor itself (already on the plane).
            return anchor;
        }

        /// <summary>
        /// Normal of the 2D plane the ghost slides in while free-hovering — i.e. the one
        /// world axis placement locks out.
        /// <para>
        /// The plane must contain both the craft's build axis (assembly +Y, wherever this
        /// facility's <c>PresentationRoot</c> points it) and the hangar's vertical, so the
        /// locked axis is their cross product. In the VAB those two coincide — the stack
        /// goes straight up — so the cross product degenerates and any horizontal axis will
        /// do; world Z keeps the front-on view the VAB has always had. In the SPH the root
        /// lays the craft along the floor, putting the build axis on world Z: the plane is
        /// then ZY and the locked axis is X. Hardcoding +Z as the normal (as this did)
        /// meant the SPH built in XY — locking out the very axis a fuselage extends along,
        /// so a part could be slid up, down and sideways but never fore or aft.
        /// </para>
        /// </summary>
        private Vector3 EditorPlaneNormal
        {
            get
            {
                var root = AssemblyRoot;
                if (root == null)
                    return Vector3.forward;

                var buildAxis = root.TransformDirection(Vector3.up);
                var normal = Vector3.Cross(buildAxis, Vector3.up);
                return normal.sqrMagnitude < 1e-6f ? Vector3.forward : normal.normalized;
            }
        }

        /// <summary>
        /// The ghost's world pose for the current candidate, from the shared placement rules in the assembly frame
        /// (<see cref="EditorPlacement.StackGhostPose"/>, <see cref="EditorSurfaceAttach.GhostPose"/>), against the parent as the
        /// hangar draws it, then carried back into the world through the presentation root. The commit stores a stack mate from
        /// the two nodes (<see cref="EditorAssemblyDraft.ComputeChildPose"/>) and a surface mount relative to the stored parent
        /// pose, so hover and commit cannot disagree.
        /// </summary>
        private void ComputeGhostPose(
            Vector3 surfaceHitPos,
            out Vector3 ghostWorldPos,
            out Quaternion ghostWorldRot)
        {
            var parentPoseOrNull = InstanceAssemblyPose(_candidateParentEntryId);
            if (!parentPoseOrNull.HasValue)
            {
                ghostWorldPos = surfaceHitPos;
                ghostWorldRot = Quaternion.identity;
                return;
            }
            var parentPose = parentPoseOrNull.Value;

            SimPose pose;
            if (_surfaceAttach)
            {
                var hit = new EditorSurfaceHit(PointToAssembly(_surfaceHitPoint), DirectionToAssembly(_surfaceHitNormal));
                var tilt = new Quat(_surfaceTilt.x, _surfaceTilt.y, _surfaceTilt.z, _surfaceTilt.w);
                pose = EditorSurfaceAttach.GhostPose(parentPose, hit, _candidateChildNode, InHandMeshCentreLocal(), _surfaceRoll, tilt);
            }
            else
            {
                var current = UnityWorldToAssemblyPose(Vector3.zero, CurrentFreeRotation()).Rotation;
                pose = EditorPlacement.StackGhostPose(parentPose, _candidateParentNode, _candidateChildNode, current);
            }

            AssemblyPoseToWorld(pose, out ghostWorldPos, out ghostWorldRot);
        }

        /// <summary>
        /// The centre of the in-hand part's own visible meshes in its local frame, or null with none: it tells the surface rule
        /// whether the mesh extends along or against the part's node (a part's world bounds shift with rotation, so the
        /// corners are measured in the ghost clone's local space). Hidden renderers and a picked-up subtree's extra clones
        /// would skew it.
        /// </summary>
        private Vec3? InHandMeshCentreLocal()
        {
            if (_inHandClone == null)
                return null;
            var localBounds = new Bounds();
            var hasBounds = false;
            foreach (var r in _inHandClone.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || IsUnderExtraClone(r.transform))
                    continue;
                var meshLocal = TransformAABBToLocal(r.transform, _inHandClone.transform, r.localBounds);
                if (!hasBounds) { localBounds = meshLocal; hasBounds = true; }
                else localBounds.Encapsulate(meshLocal);
            }
            if (!hasBounds)
                return null;
            var c = localBounds.center;
            return new Vec3(c.x, c.y, c.z);
        }

        private Quaternion CurrentFreeRotation()
        {
            return _inHandRotation * _inHandBaseRotation;
        }

        private PartDefinition TryGetPart(string partName) =>
            _catalogueUI != null && _catalogueUI.TryGetPartByName(partName, out var part) ? part : null;

        /// <summary>The pose the hangar draws entry <paramref name="entryId"/> at, in the assembly frame, or null with no instance.</summary>
        private SimPose? InstanceAssemblyPose(string entryId)
        {
            var t = FindInstanceTransform(entryId);
            return t == null ? (SimPose?)null : UnityWorldToAssemblyPose(t.position, t.rotation);
        }

        private Vec3 PointToAssembly(Vector3 world)
        {
            var root = AssemblyRoot;
            var p = root != null ? root.InverseTransformPoint(world) : world;
            return new Vec3(p.x, p.y, p.z);
        }

        private Vec3 DirectionToAssembly(Vector3 world)
        {
            var root = AssemblyRoot;
            var d = root != null ? root.InverseTransformDirection(world) : world;
            return new Vec3(d.x, d.y, d.z);
        }

        private Vector3 PointToWorld(Vec3 assembly)
        {
            var local = new Vector3((float)assembly.X, (float)assembly.Y, (float)assembly.Z);
            var root = AssemblyRoot;
            return root != null ? root.TransformPoint(local) : local;
        }

        private Vector3 DirectionToWorld(Vec3 assembly)
        {
            var local = new Vector3((float)assembly.X, (float)assembly.Y, (float)assembly.Z);
            var root = AssemblyRoot;
            return root != null ? root.TransformDirection(local) : local;
        }

        private void AssemblyPoseToWorld(SimPose assembly, out Vector3 position, out Quaternion rotation)
        {
            var localPos = new Vector3((float)assembly.Position.X, (float)assembly.Position.Y, (float)assembly.Position.Z);
            var localRot = new Quaternion((float)assembly.Rotation.X, (float)assembly.Rotation.Y, (float)assembly.Rotation.Z, (float)assembly.Rotation.W);
            var root = AssemblyRoot;
            if (root == null)
            {
                position = localPos;
                rotation = localRot;
                return;
            }
            position = root.TransformPoint(localPos);
            rotation = root.rotation * localRot;
        }

        private bool IsUnderExtraClone(Transform t)
        {
            foreach (var extra in _inHandExtraClones)
            {
                if (extra != null && t.IsChildOf(extra.transform))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Transform a renderer's local-space AABB (<see cref="Renderer.localBounds"/>, in
        /// <paramref name="fromTransform"/>'s space) into the local space of
        /// <paramref name="localRoot"/> by transforming all 8 corners. The result does not
        /// depend on the ghost's world pose. CORRECTION: this used to be fed the world-space
        /// <c>Renderer.bounds</c> and then applied <paramref name="fromTransform"/> to it a
        /// second time, so the centroid, and with it the inside-out decision, changed with
        /// where the ghost stood in the world: right on one test, backwards on the next.
        /// </summary>
        private static Bounds TransformAABBToLocal(Transform fromTransform, Transform localRoot, Bounds localBounds)
        {
            var corners = new Vector3[8];
            var ext = localBounds.extents;
            var ctr = localBounds.center;
            for (var i = 0; i < 8; i++)
            {
                var c = ctr;
                c.x += (i & 1) != 0 ? ext.x : -ext.x;
                c.y += (i & 2) != 0 ? ext.y : -ext.y;
                c.z += (i & 4) != 0 ? ext.z : -ext.z;
                corners[i] = localRoot.InverseTransformPoint(fromTransform.TransformPoint(c));
            }
            var local = new Bounds(corners[0], Vector3.zero);
            for (var i = 1; i < 8; i++)
                local.Encapsulate(corners[i]);
            return local;
        }

        /// <summary>
        /// Raycast the cursor against placed-part colliders. A hit on a part that accepts surface mounts, with a held part that has
        /// <c>node_attach</c>, is a surface candidate anywhere on the collider, not at a disc. Legality and the hit refinement
        /// (the drawn mesh's point and normal, the meridian snap, squaring to the parent's axis) are the shared rules in
        /// <see cref="EditorSurfaceAttach"/>; the ray and the mesh probe stay here.
        /// </summary>
        private void EvaluateSurfaceCandidate(Camera camera)
        {
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _inHandPart == null)
                return;
            if (IsPointerOverCatalogue(mouse))
                return;
            if (!TryGetSurfaceNode(_inHandPart, out _))
                return;

            var ray = camera.ScreenPointToRay(CursorPosition(mouse));
            if (!TryRaycastSurfaceHit(ray, out var hit))
                return;

            var parentIndex = FindInstanceIndex(hit.transform);
            if (parentIndex < 0)
                return;

            var entries = _controller.Draft.Entries;
            if (parentIndex >= entries.Count)
                return;

            var parentEntry = entries[parentIndex];
            if (!_catalogueUI.TryGetPartByName(parentEntry.PartName, out var parentPart) || parentPart == null)
                return;
            if (!EditorSurfaceAttach.EvaluateMount(_inHandPart, parentPart, out var childNode, out var parentNode, out _))
                return;

            _candidateParentEntryId = parentEntry.EntryId;
            _candidateParentNode = parentNode;
            _candidateChildNode = childNode;
            var hitPoint = hit.point;
            var hitNormal = hit.normal.sqrMagnitude > 1e-8f ? hit.normal.normalized : Vector3.up;
            var preview = PreviewRenderer;
            var parentRoot = preview != null && parentIndex < preview.Instances.Count && preview.Instances[parentIndex] != null
                ? preview.Instances[parentIndex].transform
                : null;
            var parentPoseOrNull = InstanceAssemblyPose(parentEntry.EntryId);
            if (parentRoot != null && parentPoseOrNull.HasValue)
            {
                // The collider is a coarse stand-in (the pod's is a cylinder, its mesh a cone), so the rule asks this head for the
                // drawn mesh under the same ray, and again inward along a snapped normal.
                bool Probe(Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal)
                {
                    if (TryRaycastRenderMesh(parentRoot, new Ray(PointToWorld(origin), DirectionToWorld(direction)), out var worldPoint, out var worldNormal))
                    {
                        point = PointToAssembly(worldPoint);
                        normal = DirectionToAssembly(worldNormal);
                        return true;
                    }
                    point = default;
                    normal = default;
                    return false;
                }

                var resolved = EditorSurfaceAttach.Resolve(
                    parentPoseOrNull.Value, PointToAssembly(hitPoint), DirectionToAssembly(hitNormal),
                    PointToAssembly(ray.origin), DirectionToAssembly(ray.direction), SurfaceSnapActiveThisFrame(), Probe);
                hitPoint = PointToWorld(resolved.Point);
                hitNormal = DirectionToWorld(resolved.Normal);
            }

            _surfaceHitPoint = hitPoint;
            _surfaceHitNormal = hitNormal;
            _surfaceAttach = true;
            _hasCandidate = true;
        }

        /// <summary>
        /// Nearest hit of <paramref name="ray"/> on the visible meshes under <paramref name="root"/>.
        /// Normal is the triangle's geometric normal, turned to face the ray origin. Meshes that
        /// are not CPU-readable are skipped, so the caller keeps the collider hit.
        /// </summary>
        private static bool TryRaycastRenderMesh(Transform root, Ray ray, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = default;
            var best = float.PositiveInfinity;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mesh == null || !mesh.isReadable || mr == null || !mr.enabled)
                    continue;
                var t = mf.transform;
                var o = t.InverseTransformPoint(ray.origin);
                var d = t.InverseTransformDirection(ray.direction);
                var verts = mesh.vertices;
                var tris = mesh.triangles;
                for (var i = 0; i + 2 < tris.Length; i += 3)
                {
                    var a = verts[tris[i]];
                    var b = verts[tris[i + 1]];
                    var c = verts[tris[i + 2]];
                    if (!RayTriangle(o, d, a, b, c, out var u))
                        continue;
                    var wp = t.TransformPoint(o + d * u);
                    var dist = Vector3.Dot(wp - ray.origin, ray.direction);
                    if (dist <= 0f || dist >= best)
                        continue;
                    var n = t.TransformDirection(Vector3.Cross(b - a, c - a));
                    if (n.sqrMagnitude < 1e-12f)
                        continue;
                    n.Normalize();
                    if (Vector3.Dot(n, ray.direction) > 0f)
                        n = -n;
                    best = dist;
                    point = wp;
                    normal = n;
                }
            }
            return best < float.PositiveInfinity;
        }

        // Moller-Trumbore, double-sided.
        private static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(d, e2);
            var det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f)
                return false;
            var inv = 1f / det;
            var s = o - a;
            var u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f)
                return false;
            var q = Vector3.Cross(s, e1);
            var v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f)
                return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }

        private bool SurfaceSnapActiveThisFrame()
        {
            if (_controller == null || !_controller.Draft.SurfaceSnap)
                return false;
            var keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed))
                return false;
            return true;
        }

        private static bool TryGetSurfaceNode(PartDefinition part, out AttachmentNode node)
        {
            node = default;
            return part != null && EditorPlacement.TryGetSurfaceNode(part.GetAttachmentNodes(), out node);
        }

        /// <summary>
        /// Surface snap must follow the part mesh (a tank's cylinder), not the AABB
        /// <see cref="EditorPickBox"/> used so stack-end clicks still pick the part.
        /// Falls back to that box only when no mesh collider is hit (models with no COL*).
        /// </summary>
        private bool TryRaycastSurfaceHit(Ray ray, out RaycastHit hit)
        {
            var count = Physics.RaycastNonAlloc(ray, _surfaceHits, maxRaycastDistance, PlacementRaycastMask);
            if (count <= 0)
            {
                hit = default(RaycastHit);
                return false;
            }

            // The nearest PART wins. A part with a mesh collider is measured by its mesh, so a
            // tank's box corners never steal the hit from a neighbour's real surface. A part
            // with NO mesh collider (e.g. the radial decoupler: pick box only) is measured by
            // its box. Otherwise any mesh behind it wins: "mesh beats box at any distance"
            // used to attach side tanks to the core tank through the decoupler the cursor was on.
            var bestDist = float.MaxValue;
            var best = -1;
            var bestBoxDist = float.MaxValue;
            var bestBox = -1;
            var n = count < _surfaceHits.Length ? count : _surfaceHits.Length;
            for (var i = 0; i < n; i++)
            {
                var h = _surfaceHits[i];
                if (h.collider == null)
                    continue;
                var instanceIndex = FindInstanceIndex(h.transform);
                if (instanceIndex < 0)
                    continue;

                var isBox = h.collider.GetComponent<EditorPickBox>() != null;
                if (isBox)
                {
                    if (h.distance < bestBoxDist)
                    {
                        bestBoxDist = h.distance;
                        bestBox = i;
                    }
                    if (InstanceHasMeshCollider(instanceIndex))
                        continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    best = i;
                }
            }

            if (best >= 0)
            {
                hit = _surfaceHits[best];
                return true;
            }

            if (bestBox >= 0)
            {
                hit = _surfaceHits[bestBox];
                return true;
            }

            hit = default(RaycastHit);
            return false;
        }

        /// <summary>True when the placed part's clone has a real (non pick-box) collider.</summary>
        private bool InstanceHasMeshCollider(int instanceIndex)
        {
            var preview = PreviewRenderer;
            if (preview == null || instanceIndex >= preview.Instances.Count || preview.Instances[instanceIndex] == null)
                return true; // unknown: keep the old "mesh governs" behaviour
            var colliders = preview.Instances[instanceIndex].GetComponentsInChildren<Collider>();
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i].GetComponent<EditorPickBox>() == null)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// WASD/QE rotate the in-hand ghost about world axes in 90° steps. Shift+the same
        /// key flips 180° on that axis. W/S = world X, A/D = world Z (spin in the editor
        /// XY plane), Q/E = world Y. Surface-attached, W/S and A/D tilt in the surface frame and
        /// Q/E roll about the normal.
        /// </summary>
        private void HandleInHandRotation()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            var angle = (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                ? 180f
                : 90f;

            // On a surface, W/A/S/D tilt in the surface frame instead of about world axes, which
            // the surface pose ignores (plan 057 rebuilds it from the normal every frame).
            if (_surfaceAttach)
            {
                if (keyboard[InputBindings.Editor.RotateXPositive].wasPressedThisFrame)
                    _surfaceTilt = Quaternion.AngleAxis(angle, Vector3.right) * _surfaceTilt;
                if (keyboard[InputBindings.Editor.RotateXNegative].wasPressedThisFrame)
                    _surfaceTilt = Quaternion.AngleAxis(-angle, Vector3.right) * _surfaceTilt;
                if (keyboard[InputBindings.Editor.RotateZPositive].wasPressedThisFrame)
                    _surfaceTilt = Quaternion.AngleAxis(angle, Vector3.up) * _surfaceTilt;
                if (keyboard[InputBindings.Editor.RotateZNegative].wasPressedThisFrame)
                    _surfaceTilt = Quaternion.AngleAxis(-angle, Vector3.up) * _surfaceTilt;
                if (keyboard[InputBindings.Editor.RotateYPositive].wasPressedThisFrame)
                    _surfaceRoll = (_surfaceRoll + angle) % 360f;
                if (keyboard[InputBindings.Editor.RotateYNegative].wasPressedThisFrame)
                    _surfaceRoll = (_surfaceRoll - angle) % 360f;
                return;
            }

            if (keyboard[InputBindings.Editor.RotateXPositive].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(angle, Vector3.right) * _inHandRotation;
            if (keyboard[InputBindings.Editor.RotateXNegative].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(-angle, Vector3.right) * _inHandRotation;
            if (keyboard[InputBindings.Editor.RotateZPositive].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(angle, Vector3.forward) * _inHandRotation;
            if (keyboard[InputBindings.Editor.RotateZNegative].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(-angle, Vector3.forward) * _inHandRotation;
            if (keyboard[InputBindings.Editor.RotateYPositive].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(angle, Vector3.up) * _inHandRotation;
            if (keyboard[InputBindings.Editor.RotateYNegative].wasPressedThisFrame)
                _inHandRotation = Quaternion.AngleAxis(-angle, Vector3.up) * _inHandRotation;
        }

        /// <summary>
        /// Walk up from a raycast hit's transform to find which top-level
        /// <see cref="EditorPreviewRenderer.Instances"/> entry it belongs to (part models are
        /// multi-object hierarchies — the collider hit is rarely the instance root itself).
        /// Returns the instance's index, which is also the index of its entry in
        /// <see cref="VesselEditorController.Draft"/>'s <c>Entries</c> (both are built from the
        /// same <see cref="EditorAssemblyDraft.Snapshot"/> in the same order — see
        /// <see cref="EditorPreviewRenderer.Instances"/>'s own doc comment). -1 if the hit
        /// belongs to none of them (e.g. it is the in-hand clone itself, or the gizmo).
        /// </summary>
        private int FindInstanceIndex(Transform hitTransform)
        {
            var instances = PreviewRenderer != null ? PreviewRenderer.Instances : null;
            if (instances == null)
                return -1;

            for (var t = hitTransform; t != null; t = t.parent)
            {
                // Skip node indicator GOs created by AttachNodeVisualizer — rays should
                // pass through them and hit the part collider underneath.  Node names start
                // with "node_" (e.g. node_stack_top, node_attach).
                if (t.name.StartsWith("node_", System.StringComparison.Ordinal))
                    continue;

                for (var i = 0; i < instances.Count; i++)
                {
                    if (instances[i] != null && instances[i].transform == t)
                        return i;
                }
            }

            return -1;
        }

        /// <summary>The in-hand part's node that mates with <paramref name="parentNode"/> (the shared rule).</summary>
        private static bool TryGetMatingNode(PartDefinition inHandPart, AttachmentNode parentNode, out AttachmentNode childNode) =>
            EditorPlacement.TryGetMatingNode(inHandPart.GetAttachmentNodes(), parentNode, out childNode);

        // ── Harness seam (plan 274 block 0) ───────────────────────────────────────────
        // Lets PeriapsisHarness drive the same pipeline a player's cursor does (candidate search,
        // ghost pose, commit with symmetry) with a scripted screen position, no mouse needed.
        // It changes no behaviour while _harnessCursor is null.
        private Vector2? _harnessCursor;

        private Vector2 CursorPosition(Mouse mouse) =>
            _harnessCursor ?? mouse.position.ReadValue();

        /// <summary>Harness: picks <paramref name="partName"/> from the catalogue as a row click does.</summary>
        public string HarnessBeginPlace(string partName)
        {
            if (_catalogueUI == null || !_catalogueUI.TryGetPartByName(partName, out var part) || part == null)
                return "part not in catalogue: " + partName;
            HandlePartSelected(part);
            return _state == State.Placing ? "placing " + partName : "placed root " + partName;
        }

        /// <summary>Harness: the scripted cursor in screen pixels; null gives the real mouse back.</summary>
        public void HarnessSetCursor(Vector2? screen) => _harnessCursor = screen;

        /// <summary>Harness: one hover step (what Update does each frame while placing); reports the candidate.</summary>
        public string HarnessHover()
        {
            if (_state != State.Placing) return "not placing";
            UpdateCandidateAndFollowCursor();
            return "candidate=" + _hasCandidate + " surface=" + _surfaceAttach + " parent=" + _candidateParentEntryId
                + " parentNode=" + (_hasCandidate ? _candidateParentNode.Key : "-")
                + " childNode=" + (_hasCandidate ? _candidateChildNode.Key : "-");
        }

        /// <summary>Harness: the click that commits the in-hand part.</summary>
        public string HarnessCommit()
        {
            if (_state != State.Placing) return "not placing";
            CommitPlacement();
            return "entries=" + _controller.Draft.Entries.Count;
        }

        private void CommitPlacement()
        {
            Debug.Log($"[Periapsis.Placement] CommitPlacement: _hasCandidate={_hasCandidate} part={_inHandPart?.Name}");

            // The pose the ghost is *currently displaying*, in the assembly frame. What is stored from it (a stack mate from the two
            // nodes, a surface mount relative to the stored parent, copies from the stored poses) is the shared EditorPlacement rule.
            var ghostPose = UnityTransformToAssemblyPose(_inHandClone.transform);
            var hand = new EditorInHand(_inHandPart, _inHandSubtree, _inHandWasRoot);
            var candidate = _hasCandidate && !_inHandWasRoot
                ? new EditorCandidate(_candidateParentEntryId, _candidateParentNode, _candidateChildNode, _surfaceAttach)
                : null;
            var drawnParent = candidate != null && _surfaceAttach ? InstanceAssemblyPose(_candidateParentEntryId) : null;
            var result = EditorPlacement.Commit(
                _controller.Draft, TryGetPart, hand, candidate, ghostPose, drawnParent, AssemblyUp, InstanceAssemblyPose);
            foreach (var warning in result.Warnings)
                Debug.LogWarning("[Periapsis.Placement] " + warning);
            Debug.Log($"[Periapsis.Placement] Placed '{_inHandPart.Name}' x{result.LandedRoots.Count} — draft now has {_controller.Draft.Entries.Count} entries");

            ReleaseInHandClone();
            _hasCandidate = false;
            _restoreOnCancel = null;
            _inHandSubtree = null;
            _inHandWasRoot = false;
            _state = State.Idle;

            _controller.RebuildPreview();
        }

        private void CancelPlacement()
        {
            ReleaseInHandClone();
            _hasCandidate = false;
            _state = State.Idle;

            if (_restoreOnCancel != null && _restoreOnCancel.Length > 0)
            {
                _controller.Draft.RestoreEntries(_restoreOnCancel, asRoot: _inHandWasRoot);
                _controller.RebuildPreview();
            }

            _restoreOnCancel = null;
            _inHandSubtree = null;
            _inHandRotation = Quaternion.identity;
            _surfaceRoll = 0f;
            _surfaceTilt = Quaternion.identity;
            _inHandBaseRotation = Quaternion.identity;
            _inHandFromCraft = false;
            _inHandWasRoot = false;
        }

        /// <summary>
        /// Public entry point to dismiss any active in-hand ghost (e.g. from "Clear").
        /// Drops the ghost without restoring a prior pick-up.
        /// </summary>
        public void DiscardInHand()
        {
            if (_state == State.Idle)
                return;
            DiscardPlacement();
        }

        /// <summary>
        /// Drop the in-hand part without restoring a pick-up. Used when the ghost is
        /// released over the catalogue (delete) or replaced by a new catalogue row.
        /// </summary>
        private void DiscardPlacement()
        {
            ReleaseInHandClone();
            _hasCandidate = false;
            _restoreOnCancel = null;
            _inHandSubtree = null;
            _inHandRotation = Quaternion.identity;
            _surfaceRoll = 0f;
            _surfaceTilt = Quaternion.identity;
            _inHandBaseRotation = Quaternion.identity;
            _inHandFromCraft = false;
            _inHandWasRoot = false;
            _state = State.Idle;
        }

        private bool IsPointerOverCatalogue(Mouse mouse)
        {
            return _catalogueUI != null && _catalogueUI.ContainsScreenPoint(CursorPosition(mouse));
        }

        private readonly List<RaycastResult> _uiRaycastHits = new List<RaycastResult>();

        private bool IsPointerOverUi(Mouse mouse)
        {
            if (IsPointerOverCatalogue(mouse))
                return true;
            // Do not use IsPointerOverGameObject() — with the Input System it often
            // stays true after a toolbar click and swallows every hangar click.
            if (EventSystem.current == null)
                return false;
            var eventData = new PointerEventData(EventSystem.current)
            {
                position = CursorPosition(mouse)
            };
            _uiRaycastHits.Clear();
            EventSystem.current.RaycastAll(eventData, _uiRaycastHits);
            for (var i = 0; i < _uiRaycastHits.Count; i++)
            {
                var go = _uiRaycastHits[i].gameObject;
                if (go == null)
                    continue;
                // Labels (Thrust HUD, strip titles) must not swallow hangar clicks — but any
                // genuinely interactive widget must (Button, and also TMP_InputField/Toggle/
                // Slider/Dropdown, all of which derive from Selectable same as Button; a
                // Button-only check let a click on the vessel-editor's ship-name field
                // (EditorSaveLoadUI, 018d) fall through to a concurrent hangar-click here,
                // interrupting the field's own focus/edit before it could ever show a caret).
                if (go.GetComponentInParent<Selectable>() != null)
                    return true;
            }
            return false;
        }

        private void HandleIdleLeftClick()
        {
            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _controller == null)
            {
                return;
            }

            var ray = camera.ScreenPointToRay(CursorPosition(mouse));
            if (OffsetGizmo != null && OffsetGizmo.TryBeginHandleDrag(ray))
            {
                return;
            }

            var keyboard = Keyboard.current;
            var duplicate = keyboard != null
                && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            var tool = _controller.Draft.HangarTool;

            if (!TryRaycastSurfaceHit(ray, out var hit))
            {
                if (OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();
                return;
            }

            var instanceIndex = FindInstanceIndex(hit.transform);
            if (instanceIndex < 0)
            {
                if (OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();
                return;
            }

            var entries = _controller.Draft.Entries;
            if (instanceIndex >= entries.Count)
            {
                return;
            }

            var entry = entries[instanceIndex];
            var connected = _controller.Draft.IsConnectedToRoot(entry.EntryId);

            // Plan 052 Block 8: double-click on a part centres the camera pivot on it.
            var now = Time.unscaledTime;
            if (string.Equals(entry.EntryId, _lastLeftClickEntryId, System.StringComparison.Ordinal)
                && (now - _lastLeftClickTime) < DoubleClickWindow)
            {
                var cam = FindFirstObjectByType<EditorOrbitCamera>();
                if (cam != null)
                {
                    cam.CentreOnWorldPoint(hit.point);
                }
                _lastLeftClickTime = 0f;
                _lastLeftClickEntryId = null;
                return; // consume the double-click, don't pick up
            }
            _lastLeftClickTime = now;
            _lastLeftClickEntryId = entry.EntryId;

            if (duplicate && tool == EditorHangarTool.Place)
            {
                TryDuplicatePart();
                return;
            }

            if (tool == EditorHangarTool.Place || !connected)
            {
                if (OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();
                TryPickOffPart();
                return;
            }

            if (OffsetGizmo == null)
            {
                Debug.LogWarning("[Periapsis.Move] OffsetGizmo is null — cannot Select");
                return;
            }

            OffsetGizmo.Select(entry.EntryId);
        }

        /// <summary>
        /// Plan 075 Block D: right-click in idle state on a placed part opens the editor part
        /// window for that part's launch settings. Uses the same raycast and instance resolution
        /// as <see cref="HandleIdleLeftClick"/>.
        /// </summary>
        private void HandleIdleRightClick(Mouse mouse)
        {
            OpenPartWindowAt(CursorPosition(mouse));
        }

        /// <summary>
        /// The still-right-click action at <paramref name="screenPos"/> (screen pixels): raycast,
        /// resolve the placed part, open its window. Returns the entry id opened for, or null.
        /// Public as a harness seam so the raycast/instance mapping is exercised without a mouse.
        /// </summary>
        public string OpenPartWindowAt(Vector2 screenPos)
        {
            var camera = Camera.main;
            if (camera == null || _controller == null || _catalogueUI == null || _catalogueUI.Catalogue == null)
                return null;

            var ray = camera.ScreenPointToRay(screenPos);
            if (!TryRaycastSurfaceHit(ray, out var hit))
                return null;

            var instanceIndex = FindInstanceIndex(hit.transform);
            if (instanceIndex < 0)
                return null;

            var entries = _controller.Draft.Entries;
            if (instanceIndex >= entries.Count)
                return null;

            var entry = entries[instanceIndex];
            // Top-left just right of and below the click (screen pixels, origin bottom-left).
            var openPos = new Vector2(screenPos.x + EditorPartWindow.OpenOffsetPixels,
                screenPos.y - EditorPartWindow.OpenOffsetPixels);
            EditorPartWindow.OpenForEntry(_controller, _catalogueUI.Catalogue, entry.EntryId, openPos, closeOthers: true);
            return entry.EntryId;
        }

        /// <summary>
        /// Raycast from the camera through the mouse cursor against placed-part colliders.
        /// If a placed part is hit, pick up that part and everything attached under it
        /// (one tree branch). Other symmetry copies of the clicked part are deleted.
        /// </summary>
        private void TryPickOffPart()
        {
            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null)
                return;

            var ray = camera.ScreenPointToRay(CursorPosition(mouse));

            if (TryRaycastSurfaceHit(ray, out var hit))
            {
                var instanceIndex = FindInstanceIndex(hit.transform);
                if (instanceIndex < 0)
                    return;

                var entries = _controller.Draft.Entries;
                if (instanceIndex >= entries.Count)
                    return;

                var entry = entries[instanceIndex];
                var pickingRoot = string.Equals(
                    entry.EntryId, _controller.Draft.RootEntryId, System.StringComparison.Ordinal);
                Debug.Log($"[Periapsis.Placement] Picking up part '{entry.PartName}' (entry {entry.EntryId})");

                // Capture poses while draft entries and preview instances still line up.
                // Deleting symmetry siblings first shifts entry indices and the child
                // ghost would be posed where a leftover copy sat.
                var subtree = _controller.Draft.GetSubtree(entry.EntryId);
                var worldPoses = CaptureSubtreeWorldPoses(subtree);
                var taken = _controller.Draft.DetachBranchBreakingSymmetry(entry.EntryId);
                _controller.RebuildPreview();

                // Load a preview clone and enter placement mode — same flow as picking
                // from the catalogue, so the ghost follows the cursor on the 2D plane
                // and can be snapped to any legal node (or placed as root).
                if (!_catalogueUI.TryGetPartByName(entry.PartName, out var partDef) || partDef == null)
                {
                    Debug.LogWarning($"[Periapsis.Placement] Could not find PartDefinition for '{entry.PartName}'");
                    RestoreTaken(taken, pickingRoot);
                    return;
                }

                var registry = PartRegistry.Instance;
                var clone = registry != null ? registry.LoadForSlot(entry.PartName) : null;
                if (clone == null)
                {
                    Debug.LogWarning($"[Periapsis.Placement] Failed to load preview clone for '{entry.PartName}'");
                    RestoreTaken(taken, pickingRoot);
                    return;
                }

                var ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
                SetLayerRecursively(clone, ignoreLayer);
                clone.transform.SetPositionAndRotation(worldPoses[0].position, worldPoses[0].rotation);

                _inHandPart = partDef;
                _inHandClone = clone;
                _restoreOnCancel = CopyEntries(taken);
                _inHandSubtree = CopyEntries(subtree);
                _inHandRotation = Quaternion.identity;
                _surfaceRoll = 0f;
                _surfaceTilt = Quaternion.identity;
                _inHandBaseRotation = worldPoses[0].rotation;
                _inHandFromCraft = true;
                _inHandWasRoot = pickingRoot;
                _state = State.Placing;

                ApplyShroudVisibility(clone, partDef);
                AttachSubtreeGhosts(subtree, ignoreLayer, worldPoses);
            }
        }

        /// <summary>
        /// Shift+click on a placed part: copy that part and every entry attached beneath it
        /// onto the cursor. The original tree is left in the draft. Cancel discards the copy.
        /// </summary>
        private void TryDuplicatePart()
        {
            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null)
                return;

            var ray = camera.ScreenPointToRay(CursorPosition(mouse));
            if (!TryRaycastSurfaceHit(ray, out var hit))
                return;

            var instanceIndex = FindInstanceIndex(hit.transform);
            if (instanceIndex < 0)
                return;

            var entries = _controller.Draft.Entries;
            if (instanceIndex >= entries.Count)
                return;

            var entry = entries[instanceIndex];
            var subtree = _controller.Draft.GetSubtree(entry.EntryId);
            if (subtree.Count == 0)
                return;

            if (!_catalogueUI.TryGetPartByName(entry.PartName, out var partDef) || partDef == null)
            {
                Debug.LogWarning($"[Periapsis.Placement] Could not find PartDefinition for '{entry.PartName}'");
                return;
            }

            var registry = PartRegistry.Instance;
            var clone = registry != null ? registry.LoadForSlot(entry.PartName) : null;
            if (clone == null)
            {
                Debug.LogWarning($"[Periapsis.Placement] Failed to load preview clone for '{entry.PartName}'");
                return;
            }

            var ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            SetLayerRecursively(clone, ignoreLayer);

            var worldPoses = CaptureSubtreeWorldPoses(subtree);
            clone.transform.SetPositionAndRotation(worldPoses[0].position, worldPoses[0].rotation);

            _inHandPart = partDef;
            _inHandClone = clone;
            _restoreOnCancel = null;
            _inHandSubtree = CopyEntries(subtree);
            _inHandRotation = Quaternion.identity;
            _surfaceRoll = 0f;
            _surfaceTilt = Quaternion.identity;
            _inHandBaseRotation = worldPoses[0].rotation;
            _inHandFromCraft = true;
            _inHandWasRoot = false;
            _state = State.Placing;

            ApplyShroudVisibility(clone, partDef);
            AttachSubtreeGhosts(subtree, ignoreLayer, worldPoses);

            Debug.Log($"[Periapsis.Placement] Duplicating '{entry.PartName}' subtree ({subtree.Count} parts)");
        }

        private struct GhostWorldPose
        {
            public Vector3 position;
            public Quaternion rotation;
        }

        private GhostWorldPose[] CaptureSubtreeWorldPoses(IReadOnlyList<EditorAssemblyDraftEntry> subtree)
        {
            var poses = new GhostWorldPose[subtree.Count];
            for (var i = 0; i < poses.Length; i++)
                poses[i].rotation = Quaternion.identity;

            var previewRenderer = PreviewRenderer;
            var entries = _controller.Draft.Entries;
            if (previewRenderer == null)
                return poses;

            var instances = previewRenderer.Instances;
            for (var i = 0; i < subtree.Count; i++)
            {
                for (var e = 0; e < entries.Count && e < instances.Count; e++)
                {
                    if (entries[e].EntryId != subtree[i].EntryId || instances[e] == null)
                        continue;
                    poses[i].position = instances[e].transform.position;
                    poses[i].rotation = instances[e].transform.rotation;
                    break;
                }
            }

            return poses;
        }

        /// <summary>
        /// Spawn clones of the copied descendants, pose them where the originals sat, and
        /// parent them to the in-hand root so the whole tree follows the cursor.
        /// <paramref name="worldPoses"/> is parallel to <paramref name="subtree"/> (index 0 is the root).
        /// </summary>
        private void AttachSubtreeGhosts(
            IReadOnlyList<EditorAssemblyDraftEntry> subtree,
            int ignoreLayer,
            GhostWorldPose[] worldPoses)
        {
            if (subtree.Count <= 1 || _inHandClone == null)
                return;

            var registry = PartRegistry.Instance;
            if (registry == null)
                return;

            for (var i = 1; i < subtree.Count; i++)
            {
                var child = subtree[i];
                var extra = registry.LoadForSlot(child.PartName);
                _inHandExtraClones.Add(extra);
                if (extra == null)
                    continue;

                if (worldPoses != null && i < worldPoses.Length)
                    extra.transform.SetPositionAndRotation(worldPoses[i].position, worldPoses[i].rotation);

                SetLayerRecursively(extra, ignoreLayer);
                extra.transform.SetParent(_inHandClone.transform, true);

                if (_catalogueUI.TryGetPartByName(child.PartName, out var childDef) && childDef != null)
                    ApplyShroudVisibility(extra, childDef);
            }
        }

        private GameObject FindExtraClone(string entryId)
        {
            return FindCloneIn(_inHandExtraClones, entryId);
        }

        private GameObject FindCloneIn(IList<GameObject> clones, string entryId)
        {
            if (_inHandSubtree == null || clones == null)
                return null;
            for (var i = 1; i < _inHandSubtree.Length; i++)
            {
                if (_inHandSubtree[i].EntryId != entryId)
                    continue;
                var extraIndex = i - 1;
                if (extraIndex >= 0 && extraIndex < clones.Count)
                    return clones[extraIndex];
                return null;
            }

            return null;
        }

        /// <summary>
        /// The assembly (VAB) frame is the hangar's <b>PresentationRoot-local</b> frame, so this
        /// converts the ghost's world transform into that root's local space (and back).
        /// <para>
        /// CORRECTION (was a straight world-space component copy): that held only in the VAB,
        /// where <c>PresentationRoot</c> is at identity, so world and assembly coincided and the
        /// bug was invisible. The SPH root carries a 90°-about-X rotation to lay the craft along
        /// the floor (<see cref="VesselEditorController"/>), and
        /// <see cref="EditorPreviewRenderer"/> applies every stored <c>AssemblyPose</c> as a
        /// <c>localRotation</c>/<c>localPosition</c> under that root. Storing the in-hand ghost's
        /// <i>world</i> rotation and re-rendering it as a <i>local</i> one therefore dropped
        /// exactly that root rotation: a part committed in the SPH came out rolled 90° from the
        /// ghost the player had just aimed (measured on a roverWheel1 surface-attached to a
        /// fuelTank: its suspension axis rendered along world +Z, fore/aft, instead of world +Y,
        /// vertical — the attach node itself pointed correctly at the hull the whole time, which
        /// is why this read as a pure 90° roll rather than a misplacement).
        /// </para>
        /// <para>
        /// PREVIOUS CORRECTION (was <c>CraftAssembly.BodyToAssemblyPose</c>): part models load with their
        /// native model axes (stack along +Y) and are placed here with identity rotation, which is
        /// exactly how a stock <c>.craft</c>'s <c>pos</c>/<c>rot</c> are authored — a real stock
        /// file stacks along assembly +Y (measured: every <c>pos</c> in
        /// <c>Squad/Contracts/PrebuiltCraft/…</c> has the varying component in Y). Running the
        /// Unity pose through <c>BodyToAssemblyPose</c> stored it pre-rotated by
        /// <c>AssemblyToBodyBasis.Inverse</c>, i.e. stacking along assembly −Z. Every consumer
        /// inside the editor undid that again (the draft's own body conversion is the exact
        /// inverse), so the hangar looked right — but <c>EditorAssemblyDraftCraftWriter</c> emits
        /// <c>AssemblyPose</c> verbatim, so the written file stacked along −Z. Reloaded for
        /// flight, <c>CraftAssembly.AssemblyToBodyPose</c> then mapped that to vessel-body +Y
        /// instead of the +Z nose axis the sim and <c>PartVesselRenderer.PoseRoot</c> assume,
        /// and the craft rendered lying on its side on the pad (measured in a written
        /// <c>launch.craft</c>: a tank one metre below the pod came out as
        /// <c>pos = 0,2.2e-16,0.96</c> instead of <c>0,-0.96,0</c>).
        /// </para>
        /// <para>
        /// Deliberately does NOT call <c>Quat.ToUnityHandedness()</c> — that conversion exists
        /// for the <c>VesselBodyLocalRotation</c> → <c>Transform.localRotation</c> render step
        /// (<see cref="PartVesselRenderer.ReposeChildren"/>, <see cref="EditorPreviewRenderer"/>'s
        /// own pose helper), a different context than this one. Adding it here decouples the
        /// stored <c>Pose.Rotation</c> from what <c>Pose.Position</c> means, which
        /// <c>Pose.Compose</c> silently tolerates for a single part (it round-trips via
        /// cancellation) but corrupts any symmetry-group broadcast that composes one part's delta
        /// against a *different* part's stored rotation
        /// (docs/plans/017c-editor-offset-and-rotate.md's Mirror/Radial move-and-rotate bug).
        /// </para>
        /// </summary>
        private SimPose UnityTransformToAssemblyPose(Transform t) =>
            UnityWorldToAssemblyPose(t.position, t.rotation);

        /// <summary>See <see cref="UnityTransformToAssemblyPose"/> — same reasoning, reverse direction.</summary>
        private void ApplyAssemblyPoseToTransform(SimPose assembly, Transform t)
        {
            var localPos = new Vector3(
                (float)assembly.Position.X, (float)assembly.Position.Y, (float)assembly.Position.Z);
            var localRot = new Quaternion(
                (float)assembly.Rotation.X, (float)assembly.Rotation.Y,
                (float)assembly.Rotation.Z, (float)assembly.Rotation.W);

            var root = AssemblyRoot;
            if (root == null)
            {
                t.SetPositionAndRotation(localPos, localRot);
                return;
            }

            t.SetPositionAndRotation(root.TransformPoint(localPos), root.rotation * localRot);
        }

        /// <summary>
        /// The transform the assembly frame is expressed relative to. Null only before
        /// <see cref="VesselEditorController"/> has built it, in which case the conversions
        /// degrade to the world-space identity they used before (correct in the VAB, where the
        /// root sits at identity anyway).
        /// </summary>
        private Transform AssemblyRoot => _controller != null ? _controller.PresentationRoot : null;

        /// <summary>Assembly-space direction that points "up" in the hangar the player sees.</summary>
        private Vec3 AssemblyUp
        {
            get
            {
                var root = AssemblyRoot;
                var up = root != null
                    ? root.InverseTransformDirection(Vector3.up).normalized
                    : Vector3.up;
                return new Vec3(up.x, up.y, up.z);
            }
        }

        /// <summary>
        /// Extra in-hand copies for Mirror/Radial of the current tool count. Count 1
        /// never adds copies. A picked-up or duplicated branch is copied as a whole
        /// tree, not only its root.
        /// </summary>
        private struct PendingSymmetryCopy
        {
            public SimPose Pose;
            public string DestParentId;
            /// <summary>Orbit angle in degrees around the parent's +Y axis (VAB up).
            /// Zero for non-orbit symmetry (mirror, sibling).</summary>
            public double AngleDegrees;
        }

        private void UpdateSymmetryGhosts()
        {
            if (_inHandClone == null || _inHandPart == null || _controller == null)
                return;

            var copies = CollectSymmetryCopies();
            EnsureSymmetryGhostCount(copies.Count);

            var ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            for (var i = 0; i < copies.Count; i++)
            {
                var tree = _symmetryGhosts[i];
                if (tree == null || tree.Root == null)
                    continue;
                SetLayerRecursively(tree.Root, ignoreLayer);
                ApplyAssemblyPoseToTransform(copies[i].Pose, tree.Root.transform);
                SyncSymmetryDescendantLocals(tree);
            }
        }

        private List<PendingSymmetryCopy> CollectSymmetryCopies()
        {
            var copies = new List<PendingSymmetryCopy>();
            if (_controller == null || !_hasCandidate || _inHandClone == null)
                return copies;

            // The shared rule (EditorSymmetryCopies): siblings of a symmetric parent, or the ring/twin about a single parent's axis,
            // computed in the assembly frame from the poses the hangar draws.
            var primary = UnityTransformToAssemblyPose(_inHandClone.transform);
            foreach (var copy in EditorSymmetryCopies.Collect(
                         _controller.Draft, _candidateParentEntryId, _surfaceAttach, primary, AssemblyUp, InstanceAssemblyPose))
                copies.Add(new PendingSymmetryCopy { Pose = copy.Pose, DestParentId = copy.DestParentId });
            return copies;
        }

        private Transform FindInstanceTransform(string entryId)
        {
            var preview = PreviewRenderer;
            if (preview == null || _controller == null || string.IsNullOrEmpty(entryId))
                return null;

            var entries = _controller.Draft.Entries;
            var instances = preview.Instances;
            for (var i = 0; i < entries.Count && i < instances.Count; i++)
            {
                if (instances[i] == null)
                    continue;
                if (entries[i].EntryId == entryId)
                    return instances[i].transform;
            }

            return null;
        }

        /// <summary>See <see cref="UnityTransformToAssemblyPose"/>'s doc comment.</summary>
        private SimPose UnityWorldToAssemblyPose(Vector3 pos, Quaternion rot)
        {
            var root = AssemblyRoot;
            if (root != null)
            {
                pos = root.InverseTransformPoint(pos);
                rot = Quaternion.Inverse(root.rotation) * rot;
            }

            var rotSim = new Quat(rot.x, rot.y, rot.z, rot.w);
            return new SimPose(new Vec3(pos.x, pos.y, pos.z), rotSim);
        }

        private void EnsureSymmetryGhostCount(int count)
        {
            while (_symmetryGhosts.Count > count)
            {
                var last = _symmetryGhosts[_symmetryGhosts.Count - 1];
                _symmetryGhosts.RemoveAt(_symmetryGhosts.Count - 1);
                ReleaseSymmetryGhostTree(last);
            }

            while (_symmetryGhosts.Count < count && _inHandPart != null)
                _symmetryGhosts.Add(SpawnSymmetryGhostTree());
        }

        private SymmetryGhostTree SpawnSymmetryGhostTree()
        {
            var tree = new SymmetryGhostTree();
            var registry = PartRegistry.Instance;
            var ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            tree.Root = registry != null ? registry.LoadForSlot(_inHandPart.Name) : null;
            if (tree.Root != null)
            {
                SetLayerRecursively(tree.Root, ignoreLayer);
                ApplyShroudVisibility(tree.Root, _inHandPart);
            }

            if (_inHandSubtree == null || _inHandSubtree.Length <= 1)
                return tree;

            for (var i = 1; i < _inHandSubtree.Length; i++)
            {
                var extra = registry != null ? registry.LoadForSlot(_inHandSubtree[i].PartName) : null;
                tree.Descendants.Add(extra);
                if (extra == null)
                    continue;

                SetLayerRecursively(extra, ignoreLayer);
                if (_catalogueUI != null
                    && _catalogueUI.TryGetPartByName(_inHandSubtree[i].PartName, out var def)
                    && def != null)
                    ApplyShroudVisibility(extra, def);

                if (tree.Root == null)
                    continue;

                extra.transform.SetParent(tree.Root.transform, false);
                var src = FindExtraClone(_inHandSubtree[i].EntryId);
                if (src != null)
                {
                    extra.transform.localPosition = src.transform.localPosition;
                    extra.transform.localRotation = src.transform.localRotation;
                    extra.transform.localScale = src.transform.localScale;
                }
            }

            return tree;
        }

        /// <summary>
        /// Copies each descendant ghost's local offset from the primary's matching descendant
        /// clone. Every symmetry image (Mirror at any count, Radial's ear) is a rigid rotation
        /// of the whole branch about the parent's cylinder axis, so once the ghost tree's root
        /// carries the rotated world pose (<see cref="UpdateSymmetryGhosts"/>), Unity's normal
        /// parent/child transform propagation reproduces the correct rotated pose for every
        /// descendant from an unchanged local offset — no per-descendant recomputation needed.
        /// </summary>
        private void SyncSymmetryDescendantLocals(SymmetryGhostTree tree)
        {
            if (tree == null || _inHandSubtree == null)
                return;

            for (var i = 0; i < tree.Descendants.Count; i++)
            {
                var dst = tree.Descendants[i];
                var srcIndex = i + 1;
                var src = srcIndex < _inHandSubtree.Length
                    ? FindExtraClone(_inHandSubtree[srcIndex].EntryId)
                    : null;
                if (dst == null || src == null)
                    continue;

                dst.transform.localPosition = src.transform.localPosition;
                dst.transform.localRotation = src.transform.localRotation;
                dst.transform.localScale = src.transform.localScale;
            }
        }

        private void ReleaseSymmetryGhostTree(SymmetryGhostTree tree)
        {
            if (tree == null)
                return;

            var registry = PartRegistry.Instance;
            for (var i = 0; i < tree.Descendants.Count; i++)
            {
                var extra = tree.Descendants[i];
                if (extra == null)
                    continue;
                extra.transform.SetParent(null, true);
                if (registry != null)
                    registry.ReleaseClone(extra);
                else
                    Destroy(extra);
            }

            tree.Descendants.Clear();
            if (tree.Root == null)
                return;

            if (registry != null)
                registry.ReleaseClone(tree.Root);
            else
                Destroy(tree.Root);
            tree.Root = null;
        }

        private void RestoreTaken(IReadOnlyList<EditorAssemblyDraftEntry> taken, bool asRoot = false)
        {
            if (taken == null || taken.Count == 0)
                return;
            _controller.Draft.RestoreEntries(taken, asRoot);
            _controller.RebuildPreview();
        }

        private static EditorAssemblyDraftEntry[] CopyEntries(IReadOnlyList<EditorAssemblyDraftEntry> source)
        {
            if (source == null || source.Count == 0)
                return null;
            var copy = new EditorAssemblyDraftEntry[source.Count];
            for (var i = 0; i < source.Count; i++)
                copy[i] = source[i];
            return copy;
        }

        private void ReleaseInHandClone()
        {
            var registry = PartRegistry.Instance;

            for (var i = 0; i < _inHandExtraClones.Count; i++)
            {
                var extra = _inHandExtraClones[i];
                if (extra == null)
                    continue;
                extra.transform.SetParent(null, true);
                if (registry != null)
                    registry.ReleaseClone(extra);
                else
                    Destroy(extra);
            }

            _inHandExtraClones.Clear();

            for (var i = 0; i < _symmetryGhosts.Count; i++)
                ReleaseSymmetryGhostTree(_symmetryGhosts[i]);
            _symmetryGhosts.Clear();

            if (_inHandClone != null)
            {
                if (registry != null)
                    registry.ReleaseClone(_inHandClone);
                else
                    Destroy(_inHandClone);
                _inHandClone = null;
            }

            _inHandPart = null;
        }

        private static Vector3 NodeLocalPosition(AttachmentNode node) =>
            new Vector3((float)node.PosX, (float)node.PosY, (float)node.PosZ);

        private static Vector3 NodeLocalDirection(AttachmentNode node) =>
            new Vector3((float)node.DirX, (float)node.DirY, (float)node.DirZ);

        /// <summary>Hide fairing/shroud meshes on a clone when no child sits below the engine.</summary>
        private static void ApplyShroudVisibility(GameObject clone, PartDefinition partDef)
        {
            if (clone == null || partDef == null) return;

            // Parse ModuleJettison to get fairing names
            if (!Periapsis.Data.Parts.EnginePartData.TryParseJettison(partDef, out var jettisons))
                return;

            // For each jettison, hide all corresponding shroud meshes
            foreach (var jettison in jettisons)
            {
                foreach (var name in jettison.JettisonNames)
                {
                    var shroudTransform = FindChildByName(clone.transform, name);
                    if (shroudTransform != null)
                        shroudTransform.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Find a child transform by name in the hierarchy (recursive search).</summary>
        private static Transform FindChildByName(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
                return null;

            var direct = parent.Find(name);
            if (direct != null)
                return direct;

            for (var i = 0; i < parent.childCount; i++)
            {
                var found = FindChildByName(parent.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            if (layer < 0)
                return; // "Ignore Raycast" not found (renamed?) — leave layers untouched.

            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursively(child.gameObject, layer);
        }
    }
}
