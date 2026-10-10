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
                    _rightPressScreenPos = mouse.position.ReadValue();
                }
                else if (_rightPressArmed && mouse.rightButton.isPressed)
                {
                    var move = mouse.position.ReadValue() - _rightPressScreenPos;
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
                    Debug.Log("[Periapsis.Move] idle-click overUi=" + overUi
                        + " tool=" + (_controller != null ? _controller.Draft.HangarTool.ToString() : "no-ctrl")
                        + " gizmo=" + (OffsetGizmo != null)
                        + " uiHits=" + UiHitNames());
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
            var previewRenderer = PreviewRenderer;
            if (!_inHandWasRoot && previewRenderer != null)
            {
                for (int parentIndex = 0; parentIndex < previewRenderer.Instances.Count; parentIndex++)
                {
                    var parentInstance = previewRenderer.Instances[parentIndex];
                    if (parentInstance == null)
                        continue;

                    EvaluateCandidate(parentIndex, ghostPos);

                    if (_hasCandidate)
                    {
                        ComputeGhostPose(ghostPos, out var snappedPos, out var snappedRot);
                        ghostPos = snappedPos;
                        ghostRot = snappedRot;
                        break;
                    }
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

        private void EvaluateCandidate(int parentIndex, Vector3 ghostWorldPos)
        {
            var entries = _controller.Draft.Entries;
            if (parentIndex < 0 || parentIndex >= entries.Count)
                return;

            var parentEntry = entries[parentIndex];
            if (!_catalogueUI.TryGetPartByName(parentEntry.PartName, out var parentPart) || parentPart == null)
                return;

            var previewRenderer = PreviewRenderer;
            if (previewRenderer == null || parentIndex >= previewRenderer.Instances.Count)
                return;
            var parentInstance = previewRenderer.Instances[parentIndex];
            if (parentInstance == null)
                return;

            var parentNodes = parentPart.GetAttachmentNodes();
            if (parentNodes.Count == 0)
                return;

            // Find the nearest parent node to the in-hand part's OWN prospective mating node —
            // not to the ghost's raw cursor-derived position. The ghost currently sits at
            // ghostWorldPos with the current free rotation (its pre-snap pose for this frame), so a
            // child node's current world position is approximated by offsetting from there by
            // that node's own local offset, rotated. Comparing cursor position directly to
            // target nodes judged proximity by wherever the mouse ray happened to land rather
            // than by where the held part's own node actually is.
            const float snapDistance = 0.5f; // Only snap if the child node is within this distance of a node
            const float snapDistanceSq = snapDistance * snapDistance;

            AttachmentNode? nearestParentNode = null;
            var nearestChildNode = default(AttachmentNode);
            var nearestDistSq = float.MaxValue;

            foreach (var parentNode in parentNodes)
            {
                // node_attach is not a snap disc — surface mounting is handled separately.
                if (AttachmentNode.IsSurfaceKey(parentNode.Key))
                    continue;

                // Already-mated stack nodes are not legal snap targets.
                if (_controller.Draft.IsNodeOccupied(parentEntry.EntryId, parentNode.Key))
                    continue;

                if (!TryGetMatingNode(_inHandPart, parentNode, out var childNode))
                    continue;

                var candidateParentNodeWorldPos = parentInstance.transform.TransformPoint(NodeLocalPosition(parentNode));
                var childNodeWorldPosGuess = ghostWorldPos + CurrentFreeRotation() * NodeLocalPosition(childNode);
                var distSq = (candidateParentNodeWorldPos - childNodeWorldPosGuess).sqrMagnitude;

                if (distSq < nearestDistSq && distSq <= snapDistanceSq)
                {
                    nearestDistSq = distSq;
                    nearestParentNode = parentNode;
                    nearestChildNode = childNode;
                }
            }

            if (nearestParentNode == null)
            {
                _hasCandidate = false;
                return;
            }


            var compatibility = AttachmentCompatibility.Evaluate(
                inHandNode: nearestChildNode,
                inHandAttachRules: _inHandPart.AttachRules,
                placedNode: nearestParentNode.Value,
                placedAttachRules: parentPart.AttachRules);

            if (!compatibility.IsLegal)
            {
                _hasCandidate = false;
                return;
            }

            // Success — snap to this node
            _candidateParentNode = nearestParentNode.Value;
            _candidateChildNode = nearestChildNode;
            _candidateParentEntryId = parentEntry.EntryId;
            _hasCandidate = true;

            // Compute ghost pose so child node aligns with parent node
            ComputeGhostPose(ghostWorldPos, out var ghostPos, out var ghostRot);
            _inHandClone.transform.SetPositionAndRotation(ghostPos, ghostRot);
        }

        /// <summary>
        /// Plan 134: read-only report of what <see cref="EvaluateCandidate"/> would decide for every node of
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

        private static string RulesText(bool[] rules)
        {
            if (rules == null) return "null";
            var chars = new char[rules.Length];
            for (var i = 0; i < rules.Length; i++)
                chars[i] = rules[i] ? '1' : '0';
            return new string(chars);
        }

        /// <summary>Describes which draft entry holds <paramref name="nodeKey"/> of <paramref name="entryId"/>, or null.</summary>
        private static string FindOccupant(IReadOnlyList<EditorAssemblyDraftEntry> entries, string entryId, string nodeKey)
        {
            if (AttachmentNode.IsSurfaceKey(nodeKey))
                return null;
            foreach (var e in entries)
            {
                if (e.EntryId == entryId && e.ChildNodeKey == nodeKey)
                    return e.EntryId + "(own child node, parent=" + e.ParentEntryId + ")";
                if (e.ParentEntryId == entryId && e.ParentNodeKey == nodeKey)
                    return e.EntryId + " " + e.PartName;
            }
            return null;
        }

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
                var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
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
        /// Compute the ghost's world-space pose by mating nodes directly against the parent's
        /// *rendered* Unity transform, using each node's raw local position/direction exactly as
        /// <see cref="NodeLocalPosition"/>/<see cref="NodeLocalDirection"/> decode them.
        ///
        /// This is deliberately <i>not</i> routed through <see cref="EditorAssemblyDraft.ComputeChildPose"/>
        /// (assembly space) plus <see cref="CraftAssembly.AssemblyToBodyPose"/> (assembly→body via
        /// quaternion conjugation, not composition): a node's local position/direction are never
        /// themselves reinterpreted through that same change of basis, so mating in assembly
        /// space and converting the *result* forward does not reproduce the same pose as mating
        /// directly in body space against the parent's already-rendered transform — confirmed by
        /// direct calculation (a parent node at assembly-local (0,1,0) rendered at body position
        /// (0,1,0), but a child mated in assembly space and then converted rendered its own
        /// mating node at (0,-1,2) — not touching). Mating here, entirely within body space using
        /// the parent's real rendered transform, is self-consistent by construction: the result
        /// is exactly what every other already-rendered part's node position already means.
        /// <see cref="CommitPlacement"/> converts this same rendered pose back to an assembly
        /// pose for storage via <c>CraftAssembly.BodyToAssemblyPose</c>, rather than recomputing
        /// anything — so hover and commit cannot disagree.
        /// </summary>
        private void ComputeGhostPose(
            Vector3 surfaceHitPos,
            out Vector3 ghostWorldPos,
            out Quaternion ghostWorldRot)
        {
            var previewRenderer = PreviewRenderer;
            if (previewRenderer == null)
            {
                ghostWorldPos = surfaceHitPos;
                ghostWorldRot = Quaternion.identity;
                return;
            }

            var entries = _controller.Draft.Entries;
            var parentIdx = -1;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].EntryId == _candidateParentEntryId)
                {
                    parentIdx = i;
                    break;
                }
            }

            var parentTransform = parentIdx >= 0 && parentIdx < previewRenderer.Instances.Count
                ? previewRenderer.Instances[parentIdx]?.transform
                : null;
            if (parentTransform == null)
            {
                ghostWorldPos = surfaceHitPos;
                ghostWorldRot = Quaternion.identity;
                return;
            }

            var childLocal = NodeLocalPosition(_candidateChildNode);
            var childLocalDir = NodeLocalDirection(_candidateChildNode).normalized;

            var currentRot = CurrentFreeRotation();

            if (_surfaceAttach)
            {
                var normal = _surfaceHitNormal.sqrMagnitude > 1e-8f
                    ? _surfaceHitNormal.normalized
                    : Vector3.up;
                // Plan 057: detect whether the mesh extends along or against the node_attach
                // direction. Parts whose mesh lies along +node_attach (chutes, sensors, batteries)
                // need node_attach aligned with +normal so the mesh points outward. Parts whose
                // mesh lies against node_attach (decouplers, fins, solar panels, struts) need
                // the original -normal alignment. Measured by the renderer bounds centroid
                // computed in the ghost clone's local space (world-space AABBs shift with rotation).
                var targetDir = -normal;
                if (_inHandClone != null)
                {
                    var localBounds = new Bounds();
                    var hasBounds = false;
                    foreach (var r in _inHandClone.GetComponentsInChildren<Renderer>())
                    {
                        // Only the in-hand part's own visible meshes: hidden renderers (e.g. a
                        // stowed canopy) and a picked-up subtree's extra clones would skew it.
                        if (!r.enabled || IsUnderExtraClone(r.transform))
                            continue;
                        var meshLocal = TransformAABBToLocal(r.transform, _inHandClone.transform, r.localBounds);
                        if (!hasBounds) { localBounds = meshLocal; hasBounds = true; }
                        else localBounds.Encapsulate(meshLocal);
                    }
                    if (hasBounds && localBounds.center.sqrMagnitude > 1e-8f)
                    {
                        var dot = Vector3.Dot(localBounds.center.normalized, childLocalDir);
                        if (dot > 0)
                            targetDir = normal;
                    }
                }
                // The pose is rebuilt from scratch each frame so nothing drifts: the node
                // direction goes onto targetDir, and the part's own up (projected off the node
                // axis) goes onto the parent's axis projected into the surface plane. Moving round
                // a pod or tank then only changes heading, never tilt. Q/E roll about the surface
                // normal (_surfaceRoll) and W/A/S/D tilt in the surface frame (_surfaceTilt); the
                // world-axis _inHandRotation does not apply here.
                var partRef = Vector3.ProjectOnPlane(Vector3.up, childLocalDir);
                if (partRef.sqrMagnitude < 1e-6f)
                    partRef = Vector3.ProjectOnPlane(Vector3.forward, childLocalDir);
                var worldRef = Vector3.ProjectOnPlane(parentTransform.up, targetDir);
                if (worldRef.sqrMagnitude < 1e-6f)
                    worldRef = Vector3.ProjectOnPlane(parentTransform.forward, targetDir);
                var baseRot = Quaternion.LookRotation(targetDir, worldRef)
                    * Quaternion.Inverse(Quaternion.LookRotation(childLocalDir, partRef));
                var surfaceFrame = Quaternion.LookRotation(normal, worldRef.sqrMagnitude > 1e-6f
                    ? Vector3.ProjectOnPlane(worldRef, normal)
                    : Vector3.ProjectOnPlane(parentTransform.forward, normal));
                var tilt = surfaceFrame * _surfaceTilt * Quaternion.Inverse(surfaceFrame);
                ghostWorldRot = Quaternion.AngleAxis(_surfaceRoll, normal) * tilt * baseRot;
                ghostWorldPos = _surfaceHitPoint - ghostWorldRot * childLocal;
                return;
            }

            var parentNodeWorldPos = parentTransform.TransformPoint(NodeLocalPosition(_candidateParentNode));
            var parentDir = parentTransform.TransformDirection(NodeLocalDirection(_candidateParentNode)).normalized;

            ghostWorldRot = AlignNodeToWorldDir(currentRot, childLocalDir, -parentDir);
            ghostWorldPos = parentNodeWorldPos - ghostWorldRot * childLocal;
        }

        private Quaternion CurrentFreeRotation()
        {
            return _inHandRotation * _inHandBaseRotation;
        }

        /// <summary>
        /// Smallest rotation that takes <paramref name="nodeLocalDir"/> under
        /// <paramref name="currentRot"/> onto <paramref name="targetWorldDir"/>.
        /// </summary>
        private static Quaternion AlignNodeToWorldDir(
            Quaternion currentRot,
            Vector3 nodeLocalDir,
            Vector3 targetWorldDir)
        {
            var currentDir = currentRot * nodeLocalDir;
            if (currentDir.sqrMagnitude < 1e-8f || targetWorldDir.sqrMagnitude < 1e-8f)
                return currentRot;
            return Quaternion.FromToRotation(currentDir.normalized, targetWorldDir.normalized) * currentRot;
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
        /// Raycast the cursor against placed-part colliders. A hit on a part that has
        /// <c>node_attach</c> (side-mount allowed) mates with the in-hand part's own
        /// <c>node_attach</c>, if it has one — anywhere on the collider, not at a disc.
        /// </summary>
        private void EvaluateSurfaceCandidate(Camera camera)
        {
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _inHandPart == null)
                return;
            if (IsPointerOverCatalogue(mouse))
                return;
            if (!TryGetSurfaceNode(_inHandPart, out var childNode))
                return;

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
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
            // Plan 057: target accepts surface attachments when position 3 is true
            // (pod-like parts with no node_attach can now receive surface mounts).
            if (!AttachmentCompatibility.AcceptsSurfaceAttachments(parentPart.AttachRules))
                return;
            // If the target has its own node_attach, use the full Evaluate path (existing behaviour).
            // Otherwise, the target side is already decided by AcceptsSurfaceAttachments (position 3).
            // We only need to check the in-hand surface gate (position 1). A synthetic node_attach
            // would wrongly trigger the placed-side position 1 gate, which the pod fails (pos1=0).
            var hasTargetSurfaceNode = TryGetSurfaceNode(parentPart, out var parentNode);
            if (hasTargetSurfaceNode)
            {
                var compatibility = AttachmentCompatibility.Evaluate(
                    inHandNode: childNode,
                    inHandAttachRules: _inHandPart.AttachRules,
                    placedNode: parentNode,
                    placedAttachRules: parentPart.AttachRules);
                if (!compatibility.IsLegal)
                    return;
            }
            else
            {
                // No target node_attach: check only the in-hand surface gate (position 1).
                if (_inHandPart.AttachRules == null || _inHandPart.AttachRules.Length < 5 || !_inHandPart.AttachRules[1])
                    return;
            }

            _candidateParentEntryId = parentEntry.EntryId;
            _candidateParentNode = hasTargetSurfaceNode
                ? parentNode
                : new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
            _candidateChildNode = childNode;
            var hitPoint = hit.point;
            var hitNormal = hit.normal.sqrMagnitude > 1e-8f ? hit.normal.normalized : Vector3.up;
            var preview = PreviewRenderer;
            var parentRoot = preview != null && parentIndex < preview.Instances.Count && preview.Instances[parentIndex] != null
                ? preview.Instances[parentIndex].transform
                : null;
            // Plan 057: the collider is a coarse stand-in (the pod's is a cylinder, its mesh a
            // cone), so the attach point and normal come from the rendered mesh when the same
            // ray hits it. The in-hand part then lies flat on the visible surface.
            if (parentRoot != null && TryRaycastRenderMesh(parentRoot, ray, out var meshPoint, out var meshNormal))
            {
                hitPoint = meshPoint;
                hitNormal = meshNormal;
            }
            if (SurfaceSnapActiveThisFrame() && parentRoot != null)
            {
                SnapSurfaceHitToOctant(parentRoot, ref hitPoint, ref hitNormal);
                // The octant snap returns a purely radial normal; re-probe the mesh inward along
                // it so a sloped surface keeps its slope at the snapped angle.
                var probe = new Ray(hitPoint + hitNormal * 5f, -hitNormal);
                if (TryRaycastRenderMesh(parentRoot, probe, out var snapPoint, out var snapNormal))
                {
                    hitPoint = snapPoint;
                    hitNormal = snapNormal;
                }
            }
            // Square the part to the parent's axis: a faceted mesh's triangle normal is off the true
            // outward direction by up to half a facet, which tilted surface parts (a panel on a tank
            // lay a few degrees askew — owner, 2026-10-08). Snapped or not, it is applied last so a
            // re-probed facet normal cannot bring the tilt back.
            if (parentRoot != null)
                SquareNormalToAxis(parentRoot, hitPoint, ref hitNormal);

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

        /// <summary>
        /// Replace the normal's heading around <paramref name="parent"/>'s axis (its local up, the stack
        /// axis) with the true radial direction from that axis out to <paramref name="point"/>, keeping
        /// the normal's slope along the axis. On a cylinder side this is exactly square to the radius; on
        /// an end cap the normal stays along the axis; on a cone the part still lies against the slope.
        /// </summary>
        private static void SquareNormalToAxis(Transform parent, Vector3 point, ref Vector3 normal)
        {
            var axis = parent.up;
            var fromAxis = point - parent.position;
            var radial = fromAxis - axis * Vector3.Dot(fromAxis, axis);
            if (radial.sqrMagnitude < 1e-8f)
                return; // on the axis (centre of an end cap): no heading to correct
            var axial = Vector3.Dot(normal, axis);
            var heading = normal - axis * axial;
            if (heading.sqrMagnitude < 1e-8f)
                return; // the normal runs along the axis (an end cap): already square
            // Only a facet-sized error is corrected. A flat face (a plate, a wing) can point well away
            // from the axis-radial direction, and forcing it there would tilt the part instead.
            if (Vector3.Angle(heading, radial) > SquareToAxisMaxDegrees)
                return;
            var horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - axial * axial));
            normal = (radial.normalized * horizontal + axis * axial).normalized;
        }

        /// <summary>
        /// Largest heading error <see cref="SquareNormalToAxis"/> corrects, in degrees: covers the
        /// facet error of a cylinder with 15 or more sides (±12°) and leaves flat faces alone. [H] our choice.
        /// </summary>
        public static float SquareToAxisMaxDegrees = 12f;

        private static void SnapSurfaceHitToOctant(Transform parent, ref Vector3 point, ref Vector3 normal)
        {
            if (parent == null)
                return;
            var snapped = EditorSymmetry.SnapAroundCylinder(
                new Vec3(point.x, point.y, point.z),
                new Vec3(parent.position.x, parent.position.y, parent.position.z),
                new Vec3(parent.up.x, parent.up.y, parent.up.z),
                new Vec3(parent.right.x, parent.right.y, parent.right.z),
                8);
            point = new Vector3((float)snapped.Position.X, (float)snapped.Position.Y, (float)snapped.Position.Z);
            var radial = snapped.Radial;
            if (radial.SqrMagnitude > 1e-16)
            {
                // Plan 057: keep the collider normal's slope along the part axis (a cone's
                // surface tilts), only its heading snaps. CORRECTION: this used to replace the
                // normal with the pure radial, so a radial part on the pod's cone stood upright
                // instead of lying against the slope.
                var radialDir = new Vector3((float)radial.X, (float)radial.Y, (float)radial.Z).normalized;
                var axis = parent.up;
                var axial = Vector3.Dot(normal, axis);
                var horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - axial * axial));
                normal = (radialDir * horizontal + axis * axial).normalized;
            }
        }

        private static bool TryGetSurfaceNode(PartDefinition part, out AttachmentNode node)
        {
            node = default;
            if (part == null)
                return false;
            var nodes = part.GetAttachmentNodes();
            for (var i = 0; i < nodes.Count; i++)
            {
                if (AttachmentNode.IsSurfaceKey(nodes[i].Key))
                {
                    node = nodes[i];
                    return true;
                }
            }

            return false;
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

        /// <summary>
        /// Pick the in-hand part's own node to mate with <paramref name="parentNode"/>
        /// (task doc Block 6 step 4). A stack parent node mates with whichever in-hand stack
        /// node's own local direction is most anti-aligned (most negative dot product) with the
        /// parent node's own local direction — both compared in each part's own unrotated local
        /// frame, so no world transform is needed for this comparison. A single in-hand stack
        /// node is used directly with no comparison; zero in-hand stack nodes means this
        /// candidate cannot be mated by this part. A surface (<c>node_attach</c>) parent node
        /// mates with the in-hand part's own <c>node_attach</c>, if it has one.
        /// </summary>
        private static bool TryGetMatingNode(PartDefinition inHandPart, AttachmentNode parentNode, out AttachmentNode childNode)
        {
            childNode = default;
            var nodes = inHandPart.GetAttachmentNodes();
            var parentIsStack = parentNode.Key.StartsWith("node_stack_", System.StringComparison.Ordinal);

            if (parentIsStack)
            {
                AttachmentNode? single = null;
                var stackCount = 0;
                foreach (var n in nodes)
                {
                    if (!n.Key.StartsWith("node_stack_", System.StringComparison.Ordinal))
                        continue;
                    stackCount++;
                    if (stackCount == 1)
                        single = n;
                }

                if (stackCount == 0)
                    return false;

                if (stackCount == 1)
                {
                    childNode = single.Value;
                    return true;
                }

                var parentDir = NodeLocalDirection(parentNode).normalized;
                var bestDot = float.MaxValue;
                var found = false;
                foreach (var n in nodes)
                {
                    if (!n.Key.StartsWith("node_stack_", System.StringComparison.Ordinal))
                        continue;
                    var dot = Vector3.Dot(NodeLocalDirection(n).normalized, parentDir);
                    if (dot < bestDot)
                    {
                        bestDot = dot;
                        childNode = n;
                        found = true;
                    }
                }

                return found;
            }

            // Surface node: mate with the in-hand part's own node_attach, if any.
            foreach (var n in nodes)
            {
                if (string.Equals(n.Key, "node_attach", System.StringComparison.Ordinal))
                {
                    childNode = n;
                    return true;
                }
            }

            return false;
        }

        private void CommitPlacement()
        {
            Debug.Log($"[Periapsis.Placement] CommitPlacement: _hasCandidate={_hasCandidate} part={_inHandPart?.Name}");

            // Store the pose the ghost is *currently displaying*, not a fresh recomputation.
            var assemblyPose = UnityTransformToAssemblyPose(_inHandClone.transform);

            string newRootId;
            if (_inHandWasRoot)
            {
                newRootId = _controller.Draft.InsertRoot(
                    _inHandPart.Name,
                    assemblyPose,
                    _inHandSubtree != null && _inHandSubtree.Length > 0 ? _inHandSubtree[0].MassTonnes : null);
                Debug.Log($"[Periapsis.Placement] Re-placed root '{_inHandPart.Name}'");
            }
            else if (_hasCandidate)
            {
                // A stack attach is fully determined by the two nodes, so recompute it from the
                // node geometry rather than from the ghost's raw transform: the ghost can drift
                // from the mathematically correct node-aligned pose because the rendered frame is
                // CoM-relative and shifts whenever a part is added, which used to land an engine
                // slightly inside a longer fuel tank.
                //
                // A SURFACE attach is not. Its whole point is that the player chooses *where* on
                // the hull the part goes, and ComputeChildPose cannot express that: it mates node
                // to node, and a parent's node_attach is one single fixed point on the part
                // (fuelTank's is 0.625, 0, 0 — its equator). Routing surface attaches through it
                // dropped every part on that one spot no matter where the ghost was aimed, which
                // is the "it jumps when I let go" the hangar has had all along — measured on a
                // roverWheel1 aimed up the side of a fuelTank: it committed to the tank's own
                // node_attach every time, mid-height, wheel node offset and all.
                SimPose computedPose;
                if (_surfaceAttach)
                {
                    computedPose = GhostPoseRelativeToParent(_candidateParentEntryId, assemblyPose);
                }
                else if (_controller.Draft.TryGetEntry(_candidateParentEntryId, out var parentEntry))
                {
                    computedPose = EditorAssemblyDraft.ComputeChildPose(
                        parentEntry.AssemblyPose, _candidateParentNode, _candidateChildNode);
                }
                else
                {
                    computedPose = assemblyPose;
                }

                newRootId = _controller.Draft.AttachAt(
                    parentEntryId: _candidateParentEntryId,
                    parentNode: _candidateParentNode,
                    childPartName: _inHandPart.Name,
                    childNode: _candidateChildNode,
                    childAssemblyPose: computedPose,
                    childMassTonnes: _inHandSubtree != null && _inHandSubtree.Length > 0
                        ? _inHandSubtree[0].MassTonnes
                        : null);

                Debug.Log($"[Periapsis.Placement] Attach OK — draft now has {_controller.Draft.Entries.Count} entries");
            }
            else
            {
                // Free placement: part is not connected to the root tree.
                // It sits on the canvas as a semi-transparent "parked" part.
                newRootId = _controller.Draft.PlaceFree(
                    _inHandPart.Name,
                    assemblyPose,
                    _inHandSubtree != null && _inHandSubtree.Length > 0 ? _inHandSubtree[0].MassTonnes : null);
                Debug.Log($"[Periapsis.Placement] Free placement of '{_inHandPart.Name}' (not connected to root)");
            }

            Dictionary<string, string> primaryIdMap = null;
            if (_inHandSubtree != null && _inHandSubtree.Length > 0)
                primaryIdMap = CommitSubtreeDescendants(newRootId);

            CommitSymmetryCopies(newRootId, assemblyPose, primaryIdMap);

            // Plan 075: re-placing creates fresh entries, so carry each picked-up part's launch
            // settings over. SetLaunchSettings fans out to the symmetry copies just committed.
            if (primaryIdMap != null && _inHandSubtree != null)
            {
                foreach (var old in _inHandSubtree)
                {
                    if (old.LaunchSettings is { } ls && !ls.IsEmpty
                        && primaryIdMap.TryGetValue(old.EntryId, out var newId))
                        _controller.Draft.SetLaunchSettings(newId, ls);
                }
            }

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
            return _catalogueUI != null && _catalogueUI.ContainsScreenPoint(mouse.position.ReadValue());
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
                position = mouse.position.ReadValue()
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

        private string UiHitNames()
        {
            if (_uiRaycastHits == null || _uiRaycastHits.Count == 0)
                return "(none)";
            var s = "";
            for (var i = 0; i < _uiRaycastHits.Count && i < 5; i++)
            {
                if (i > 0)
                    s += ", ";
                var go = _uiRaycastHits[i].gameObject;
                s += go != null ? go.name : "?";
            }
            return s;
        }

        private void HandleIdleLeftClick()
        {
            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _controller == null)
            {
                Debug.Log("[Periapsis.Move] HandleIdleLeftClick abort camera/mouse/controller");
                return;
            }

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if (OffsetGizmo != null && OffsetGizmo.TryBeginHandleDrag(ray))
            {
                Debug.Log("[Periapsis.Move] click consumed as gizmo drag");
                return;
            }

            var keyboard = Keyboard.current;
            var duplicate = keyboard != null
                && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            var tool = _controller.Draft.HangarTool;

            if (!TryRaycastSurfaceHit(ray, out var hit))
            {
                Debug.Log("[Periapsis.Move] 3D raycast miss");
                if (OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();
                return;
            }

            var instanceIndex = FindInstanceIndex(hit.transform);
            Debug.Log("[Periapsis.Move] hit='" + hit.transform.name
                + "' idx=" + instanceIndex
                + " tool=" + tool
                + " entries=" + _controller.Draft.Entries.Count);
            if (instanceIndex < 0)
            {
                Debug.Log("[Periapsis.Move] FindInstanceIndex failed for '" + hit.transform.name + "'");
                if (OffsetGizmo != null)
                    OffsetGizmo.ClearSelection();
                return;
            }

            var entries = _controller.Draft.Entries;
            if (instanceIndex >= entries.Count)
            {
                Debug.Log("[Periapsis.Move] idx >= entry count");
                return;
            }

            var entry = entries[instanceIndex];
            var connected = _controller.Draft.IsConnectedToRoot(entry.EntryId);
            Debug.Log("[Periapsis.Move] entry=" + entry.EntryId
                + " part=" + entry.PartName
                + " connected=" + connected
                + " parent=" + entry.ParentEntryId
                + " isRoot=" + string.Equals(entry.EntryId, _controller.Draft.RootEntryId, System.StringComparison.Ordinal));

            // Plan 052 Block 8: double-click on a part centres the camera pivot on it.
            var now = Time.unscaledTime;
            if (string.Equals(entry.EntryId, _lastLeftClickEntryId, System.StringComparison.Ordinal)
                && (now - _lastLeftClickTime) < DoubleClickWindow)
            {
                var cam = FindFirstObjectByType<EditorOrbitCamera>();
                if (cam != null)
                {
                    cam.CentreOnWorldPoint(hit.point);
                    Debug.Log($"[Periapsis.Move] double-click centred camera on '{entry.PartName}' Y={hit.point.y:F1}");
                }
                _lastLeftClickTime = 0f;
                _lastLeftClickEntryId = null;
                return; // consume the double-click, don't pick up
            }
            _lastLeftClickTime = now;
            _lastLeftClickEntryId = entry.EntryId;

            if (duplicate && tool == EditorHangarTool.Place)
            {
                Debug.Log("[Periapsis.Move] Shift-duplicate (Place)");
                TryDuplicatePart();
                return;
            }

            if (tool == EditorHangarTool.Place || !connected)
            {
                Debug.Log("[Periapsis.Move] pick-up path tool=" + tool + " connected=" + connected);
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

            Debug.Log("[Periapsis.Move] Select '" + entry.EntryId + "' for " + tool);
            OffsetGizmo.Select(entry.EntryId);
        }

        /// <summary>
        /// Plan 075 Block D: right-click in idle state on a placed part opens the editor part
        /// window for that part's launch settings. Uses the same raycast and instance resolution
        /// as <see cref="HandleIdleLeftClick"/>.
        /// </summary>
        private void HandleIdleRightClick(Mouse mouse)
        {
            OpenPartWindowAt(mouse.position.ReadValue());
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

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());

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

            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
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

        /// <summary>
        /// Re-attach in-hand descendants using each extra clone's *current Unity pose*
        /// (body space → assembly), matching what the user saw parented under the ghost.
        /// Rebasing original assembly poses disagrees once a radial offset is run through
        /// <see cref="CraftAssembly.BodyToAssemblyPose"/>'s conjugation.
        /// </summary>
        private Dictionary<string, string> CommitSubtreeDescendants(string newRootId)
        {
            return CommitSubtreeOnto(newRootId, _inHandExtraClones);
        }

        private Dictionary<string, string> CommitSubtreeOnto(
            string newRootId,
            IList<GameObject> descendantClones)
        {
            var idMap = new Dictionary<string, string>();
            if (_inHandSubtree == null || _inHandSubtree.Length == 0)
                return idMap;

            idMap[_inHandSubtree[0].EntryId] = newRootId;
            if (_inHandSubtree.Length <= 1)
                return idMap;

            var pending = new List<EditorAssemblyDraftEntry>(_inHandSubtree.Length - 1);
            for (var i = 1; i < _inHandSubtree.Length; i++)
                pending.Add(_inHandSubtree[i]);

            var progressed = true;
            while (progressed && pending.Count > 0)
            {
                progressed = false;
                for (var i = pending.Count - 1; i >= 0; i--)
                {
                    var e = pending[i];
                    if (e.ParentEntryId == null || !idMap.ContainsKey(e.ParentEntryId))
                        continue;

                    var parentPartName = PartNameInSubtree(e.ParentEntryId);
                    if (parentPartName == null
                        || !TryGetNode(parentPartName, e.ParentNodeKey, out var parentNode)
                        || !TryGetNode(e.PartName, e.ChildNodeKey, out var childNode))
                    {
                        Debug.LogWarning(
                            $"[Periapsis.Placement] Could not re-attach duplicated descendant '{e.PartName}'");
                        pending.RemoveAt(i);
                        continue;
                    }

                    // Keep the descendant's pose relative to its parent from before the pick-up:
                    // new = newParent ∘ (oldParent⁻¹ ∘ oldChild), from the stored assembly poses
                    // (not the clone's Unity transform, which is in the CoM-rebased render frame
                    // and drifts as parts are added).
                    // CORRECTION: this used ComputeChildPose(newParent, parentNode, childNode).
                    // That is right for stack nodes (fixed points) but a surface-attached child
                    // uses the parent's generic srf node, so every radial child got the same pose:
                    // three radial decouplers on a picked-up tank came back stacked on one side.
                    var newParentId = idMap[e.ParentEntryId];
                    SimPose childAssemblyPose;
                    if (_controller.Draft.TryGetEntry(newParentId, out var newParentEntry)
                        && TryGetPoseInSubtree(e.ParentEntryId, out var oldParentPose))
                    {
                        var relative = oldParentPose.Inverse.Compose(e.AssemblyPose);
                        childAssemblyPose = newParentEntry.AssemblyPose.Compose(relative);
                    }
                    else if (_controller.Draft.TryGetEntry(newParentId, out newParentEntry))
                    {
                        childAssemblyPose = EditorAssemblyDraft.ComputeChildPose(
                            newParentEntry.AssemblyPose, parentNode, childNode);
                    }
                    else
                    {
                        var extra = FindCloneIn(descendantClones, e.EntryId);
                        childAssemblyPose = extra != null
                            ? UnityTransformToAssemblyPose(extra.transform)
                            : e.AssemblyPose;
                    }

                    var newId = _controller.Draft.AttachAt(
                        parentEntryId: newParentId,
                        parentNode: parentNode,
                        childPartName: e.PartName,
                        childNode: childNode,
                        childAssemblyPose: childAssemblyPose,
                        childMassTonnes: e.MassTonnes);

                    idMap[e.EntryId] = newId;
                    pending.RemoveAt(i);
                    progressed = true;
                }
            }

            if (pending.Count > 0)
                Debug.LogWarning($"[Periapsis.Placement] {pending.Count} duplicated descendant(s) could not be re-attached");

            return idMap;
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

        /// <summary>
        /// The in-hand ghost's pose expressed in the draft's own assembly coordinates, measured
        /// against <paramref name="parentEntryId"/>'s stored pose.
        /// <para>
        /// A world position cannot be converted to a stored assembly position on its own: the
        /// rendered frame is re-origined on the assembly's centre of mass
        /// (<c>SimPresentationAdapter</c>), which moves every time a part is added, so the two
        /// frames differ by an offset that is not knowable from the ghost alone. That offset is a
        /// pure translation applied equally to every part, so measuring the ghost's displacement
        /// from a part whose stored pose *is* known cancels it exactly, whatever the CoM happens
        /// to be. Rotation is unaffected by a translation and passes through as-is.
        /// </para>
        /// </summary>
        private SimPose GhostPoseRelativeToParent(string parentEntryId, SimPose ghostAssemblyPose)
        {
            var parentT = FindInstanceTransform(parentEntryId);
            if (parentT == null
                || _controller == null
                || !_controller.Draft.TryGetEntry(parentEntryId, out var parentEntry))
                return ghostAssemblyPose;

            var parentRendered = UnityWorldToAssemblyPose(parentT.position, parentT.rotation);
            var delta = ghostAssemblyPose.Position - parentRendered.Position;
            return new SimPose(parentEntry.AssemblyPose.Position + delta, ghostAssemblyPose.Rotation);
        }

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

            var draft = _controller.Draft;
            if (draft.RadialCount <= 1 || string.IsNullOrEmpty(_candidateParentEntryId))
                return copies;

            var members = draft.GetGroupMembers(_candidateParentEntryId);
            if (members.Count >= 2)
            {
                // On a grouped parent: only 1× (handled above) or the same N
                // as the group — copy the tree onto each sibling. Other counts
                // are not allowed (no fan around that one parent).
                if (draft.RadialCount != members.Count)
                    return copies;
                CollectSiblingTreeCopies(draft, members, copies);
                return copies;
            }

            // A stack attach onto a single (ungrouped) parent is one part: there is nowhere to
            // fan copies to around one stack node. Only surface attaches fan out.
            if (!_surfaceAttach)
                return copies;

            var primary = UnityTransformToAssemblyPose(_inHandClone.transform);
            var parentT = FindInstanceTransform(_candidateParentEntryId);
            if (parentT != null)
            {
                CollectUnityOrbitCopies(parentT, draft, copies);
                return copies;
            }

            if (!draft.TryGetEntry(_candidateParentEntryId, out var parent))
                return copies;
            // EditorSymmetry.ImagesAbout/RadialOpposite ring copies about the pivot's own
            // local +Y — which is the mesh's native stack axis exactly as it's rendered
            // (Unity world == assembly space, per UnityTransformToAssemblyPose's own
            // correction note: parts load with native model axes, stack along +Y, placed
            // at identity rotation). EditorSymmetry's own unit tests confirm this by
            // calling it with raw, unconverted poses. Wrapping this call in
            // CraftAssembly.BodyToAssemblyPose/AssemblyToBodyPose — the *real*
            // assembly-to-vessel-body change of basis, a genuine 90°-about-X remap
            // (CraftAssembly.AssemblyToBodyBasis) — fed it a pose rotated 90° from what it
            // actually expects, which is exactly the "still rotates 90 degrees" and
            // "copy spins instead of sliding along the curve" symptoms this was chasing:
            // fore/aft movement bled into the girth computation once the cylinder axis
            // itself was off by that same 90°. No conversion is needed at all — pass the
            // already-assembly-space poses straight through.
            var images = EditorSymmetry.ImagesAbout(
                primary,
                parent.AssemblyPose,
                draft.ToolMethod,
                draft.RadialCount,
                AssemblyUp);
            for (var i = 1; i < images.Count; i++)
            {
                copies.Add(new PendingSymmetryCopy
                {
                    Pose = images[i],
                    DestParentId = _candidateParentEntryId
                });
            }

            return copies;
        }

        private void CollectSiblingTreeCopies(
            EditorAssemblyDraft draft,
            IReadOnlyList<EditorAssemblyDraftEntry> members,
            List<PendingSymmetryCopy> copies)
        {
            if (!draft.TryGetEntry(_candidateParentEntryId, out var fromEntry))
                return;

            var fromT = FindInstanceTransform(_candidateParentEntryId);
            var primaryPos = _inHandClone.transform.position;
            var primaryRot = _inHandClone.transform.rotation;

            for (var i = 0; i < members.Count; i++)
            {
                var member = members[i];
                if (member.EntryId == _candidateParentEntryId)
                    continue;

                var toT = FindInstanceTransform(member.EntryId);
                SimPose pose;
                if (fromT != null && toT != null)
                {
                    var pos = toT.TransformPoint(fromT.InverseTransformPoint(primaryPos));
                    var rot = toT.rotation * Quaternion.Inverse(fromT.rotation) * primaryRot;
                    pose = UnityWorldToAssemblyPose(pos, rot);
                }
                else
                {
                    pose = EditorSymmetry.MapByParent(
                        fromEntry.AssemblyPose,
                        member.AssemblyPose,
                        UnityTransformToAssemblyPose(_inHandClone.transform));
                }

                copies.Add(new PendingSymmetryCopy
                {
                    Pose = pose,
                    DestParentId = member.EntryId
                });
            }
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

        private void CollectUnityOrbitCopies(Transform parentT, EditorAssemblyDraft draft, List<PendingSymmetryCopy> copies)
        {
            var pivot = parentT.position;
            var cylinder = parentT.up;
            if (cylinder.sqrMagnitude < 1e-8f)
                cylinder = Vector3.up;
            cylinder.Normalize();

            var primaryPos = _inHandClone.transform.position;
            var primaryRot = _inHandClone.transform.rotation;

            if (draft.ToolMethod == EditorSymmetryMethod.Radial)
            {
                // Calls the same canonical sim function CommitSymmetryCopies
                // recomputes from, instead of a second, hand-rolled reimplementation
                // in Unity space — the exact "preview and commit can silently
                // disagree" trap that made the committed pose land somewhere other
                // than what this preview ghost showed. Everything here stays in the
                // assembly frame, which is what PendingSymmetryCopy.Pose holds.
                var primaryAssembly = UnityTransformToAssemblyPose(_inHandClone.transform);
                var parentAssembly = UnityWorldToAssemblyPose(parentT.position, parentT.rotation);
                var copyAssembly = EditorSymmetry.RadialOpposite(
                    parentAssembly, primaryAssembly, AssemblyUp);
                if ((copyAssembly.Position - primaryAssembly.Position).SqrMagnitude < 1e-8)
                    return;
                copies.Add(new PendingSymmetryCopy
                {
                    Pose = copyAssembly,
                    DestParentId = _candidateParentEntryId
                });
                return;
            }

            var n = draft.RadialCount;
            for (var k = 1; k < n; k++)
            {
                var angle = -360f * k / n;
                Vector3 pos;
                Quaternion rot;
                OrbitUnity(pivot, cylinder, angle, primaryPos, primaryRot, out pos, out rot);
                copies.Add(new PendingSymmetryCopy
                {
                    Pose = UnityWorldToAssemblyPose(pos, rot),
                    DestParentId = _candidateParentEntryId,
                    AngleDegrees = angle
                });
            }
        }

        private static void OrbitUnity(
            Vector3 pivot,
            Vector3 axis,
            float angleDegrees,
            Vector3 pos,
            Quaternion rot,
            out Vector3 newPos,
            out Quaternion newRot)
        {
            var q = Quaternion.AngleAxis(angleDegrees, axis);
            newPos = q * (pos - pivot) + pivot;
            newRot = q * rot;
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

        private void CommitSymmetryCopies(
            string primaryId,
            SimPose primaryPose,
            Dictionary<string, string> primaryIdMap)
        {
            if (_inHandPart == null || _controller == null)
                return;

            var draft = _controller.Draft;
            var landedRoots = new List<string> { primaryId };
            var copyMaps = new List<Dictionary<string, string>>();
            if (primaryIdMap != null && primaryIdMap.Count > 0)
                copyMaps.Add(primaryIdMap);

            var copies = CollectSymmetryCopies();
            // A stack attach onto an ungrouped parent legitimately has no copies.
            if (draft.RadialCount > 1 && _surfaceAttach && copies.Count == 0)
            {
                Debug.LogWarning(
                    $"[Periapsis.Placement] CommitSymmetryCopies: CollectSymmetryCopies() "
                    + $"returned 0 copies for RadialCount={draft.RadialCount} "
                    + $"ToolMethod={draft.ToolMethod} hasCandidate={_hasCandidate} "
                    + $"candidateParent={_candidateParentEntryId}");
            }

            for (var i = 0; i < copies.Count; i++)
            {
                var tree = i < _symmetryGhosts.Count ? _symmetryGhosts[i] : null;

                var destParentId = copies[i].DestParentId;
                if (string.IsNullOrEmpty(destParentId) && _hasCandidate)
                    destParentId = _candidateParentEntryId;

                var destNode = _candidateParentNode;
                var destChild = _candidateChildNode;

                if (destParentId == null)
                {
                    Debug.LogWarning("[Periapsis.Placement] CommitSymmetryCopies: skipped copy "
                        + i + " — destParentId is null");
                    continue;
                }

                // Copies mate the way the primary did: surface nodes only for a surface attach.
                // A stack attach onto a symmetric set keeps the primary's stack nodes.
                // Plan 057: dest parent needs no node_attach — position 3 suffices.
                if (draft.RadialCount > 1
                    && _surfaceAttach
                    && TryGetSurfaceNode(_inHandPart, out var surfChild)
                    && draft.TryGetEntry(destParentId, out var destParentEntry)
                    && _catalogueUI != null
                    && _catalogueUI.TryGetPartByName(destParentEntry.PartName, out var destParentPart)
                    && destParentPart != null
                    && AttachmentCompatibility.AcceptsSurfaceAttachments(destParentPart.AttachRules))
                {
                    destChild = surfChild;
                    if (TryGetSurfaceNode(destParentPart, out var surfParent))
                        destNode = surfParent;
                    // else: destNode stays as _candidateParentNode (the primary's node,
                    // which is "node_attach" — IsNodeOccupied always returns false for it).
                }

                if (draft.IsNodeOccupied(destParentId, destNode.Key))
                {
                    Debug.LogWarning("[Periapsis.Placement] CommitSymmetryCopies: skipped copy "
                        + i + " — node '" + destNode.Key + "' on '" + destParentId + "' already occupied");
                    continue;
                }
                if (!TrySymmetryAttachLegal(destParentId, destNode, destChild))
                {
                    Debug.LogWarning("[Periapsis.Placement] CommitSymmetryCopies: skipped copy "
                        + i + " — attach illegal for node '" + destNode.Key + "' on '" + destParentId + "'");
                    continue;
                }

                // Compute the copy's pose from the canonical sim symmetry operator
                // (EditorSymmetry.ImagesAbout) rather than reapplying the preview's
                // world-space-computed angle around a hardcoded assembly +Y axis.
                //
                // CollectUnityOrbitCopies (preview) measures its flip/orbit angle about
                // the parent's REAL rendered Unity "up" — which only equals assembly +Y
                // when the parent itself happens to sit at identity rotation. Reapplying
                // that same numeric angle here, but rotated around a hardcoded (0,1,0),
                // silently disagrees whenever it doesn't — landing the copy inside the
                // hull instead of where the ghost showed it (measured directly: two
                // roverWheel1 copies on a Prospector-Rover-style chassis landed almost
                // entirely inside the fuselage's own bounding box instead of spread to
                // its sides). docs/plans/017b-editor-symmetry.md's own risk table already
                // calls out "wrong axis on a lying-down parent" as a High risk for this
                // exact reason. ImagesAbout already detects the real cylinder axis the
                // same way CollectSymmetryCopies's own no-live-parentT fallback trusts it
                // to (see the comment there) — asking it again here for the commit means
                // commit cannot diverge from that, the same "hover and commit cannot
                // disagree" guarantee ComputeGhostPose's own doc comment states for the
                // single-part attach case.
                //
                // Scoped to the ungrouped single-pivot case (plain Mirror/Radial orbit
                // around one parent) — a grouped destination means these copies came from
                // CollectSiblingTreeCopies instead, a different operation (map onto each
                // sibling's own pose), which this recompute does not model and must not
                // touch.
                SimPose copyPose;
                if (draft.GetGroupMembers(destParentId).Count < 2
                    && draft.TryGetEntry(destParentId, out var parentForPose)
                    && draft.TryGetEntry(primaryId, out var primaryEntry))
                {
                    // No AssemblyToBodyPose/BodyToAssemblyPose wrapping — ImagesAbout
                    // takes rendered/assembly-space poses directly (see the comment on
                    // the equivalent call in CollectSymmetryCopies's fallback branch).
                    var images = EditorSymmetry.ImagesAbout(
                        primaryEntry.AssemblyPose,
                        parentForPose.AssemblyPose,
                        draft.ToolMethod,
                        draft.RadialCount,
                        AssemblyUp);
                    copyPose = images.Count > i + 1
                        ? images[i + 1]
                        : primaryEntry.AssemblyPose;
                }
                else if (draft.TryGetEntry(_candidateParentEntryId, out var fromParentEntry)
                         && draft.TryGetEntry(destParentId, out var toParentEntry)
                         && draft.TryGetEntry(primaryId, out var primaryStored))
                {
                    // Grouped destination (the parent is itself one of a symmetry set, e.g.
                    // side tanks on a mirrored pair of radial decouplers): carry the primary's
                    // STORED pose from its parent onto this sibling parent, in pure assembly
                    // space. This used to read the ghost's rendered transform through
                    // UnityTransformToAssemblyPose, which is only right when the preview frame
                    // equals the assembly frame. When they differ (CoM re-origining), the copy
                    // was saved shifted by that offset: 4.85 m up on a 2x side-tank pair. The
                    // primary itself never had this problem, because GhostPoseRelativeToParent
                    // cancels the offset. Same idea here, without touching the preview at all.
                    copyPose = EditorSymmetry.MapByParent(
                        fromParentEntry.AssemblyPose, toParentEntry.AssemblyPose, primaryStored.AssemblyPose);
                }
                else
                {
                    copyPose = tree != null && tree.Root != null
                        ? UnityTransformToAssemblyPose(tree.Root.transform)
                        : copies[i].Pose;
                }

                var id = draft.AttachAt(
                    destParentId,
                    destNode,
                    _inHandPart.Name,
                    destChild,
                    copyPose,
                    childMassTonnes: _inHandSubtree != null && _inHandSubtree.Length > 0
                        ? _inHandSubtree[0].MassTonnes
                        : (double?)null);
                landedRoots.Add(id);

                if (_inHandSubtree != null && _inHandSubtree.Length > 1)
                {
                    var descendants = tree != null
                        ? (IList<GameObject>)tree.Descendants
                        : (IList<GameObject>)new List<GameObject>();
                    copyMaps.Add(CommitSubtreeOnto(id, descendants));
                }
            }

            if (landedRoots.Count >= 2)
                draft.FormGroup(landedRoots);

            if (_inHandSubtree == null || copyMaps.Count < 2)
                return;

            for (var i = 1; i < _inHandSubtree.Length; i++)
            {
                var oldId = _inHandSubtree[i].EntryId;
                var layer = new List<string>();
                for (var m = 0; m < copyMaps.Count; m++)
                {
                    string mapped;
                    if (copyMaps[m] != null && copyMaps[m].TryGetValue(oldId, out mapped))
                        layer.Add(mapped);
                }

                if (layer.Count >= 2)
                    draft.FormGroup(layer);
            }
        }

        private bool TrySymmetryAttachLegal(string parentEntryId, AttachmentNode parentNode, AttachmentNode childNode)
        {
            if (_catalogueUI == null || _inHandPart == null)
                return true;
            if (!_controller.Draft.TryGetEntry(parentEntryId, out var parentEntry))
                return false;
            if (!_catalogueUI.TryGetPartByName(parentEntry.PartName, out var parentPart) || parentPart == null)
                return false;

            var result = AttachmentCompatibility.Evaluate(
                childNode,
                _inHandPart.AttachRules,
                parentNode,
                parentPart.AttachRules);
            return result.IsLegal;
        }

        private bool TryGetPoseInSubtree(string entryId, out SimPose pose)
        {
            if (_inHandSubtree != null)
            {
                for (var i = 0; i < _inHandSubtree.Length; i++)
                {
                    if (_inHandSubtree[i].EntryId == entryId)
                    {
                        pose = _inHandSubtree[i].AssemblyPose;
                        return true;
                    }
                }
            }

            pose = default;
            return false;
        }

        private string PartNameInSubtree(string entryId)
        {
            if (_inHandSubtree == null)
                return null;
            for (var i = 0; i < _inHandSubtree.Length; i++)
            {
                if (_inHandSubtree[i].EntryId == entryId)
                    return _inHandSubtree[i].PartName;
            }

            return null;
        }

        private bool TryGetNode(string partName, string nodeKey, out AttachmentNode node)
        {
            node = default;
            if (string.IsNullOrEmpty(partName) || string.IsNullOrEmpty(nodeKey))
                return false;
            if (!_catalogueUI.TryGetPartByName(partName, out var part) || part == null)
                return false;

            var nodes = part.GetAttachmentNodes();
            for (var i = 0; i < nodes.Count; i++)
            {
                if (string.Equals(nodes[i].Key, nodeKey, System.StringComparison.Ordinal))
                {
                    node = nodes[i];
                    return true;
                }
            }

            return false;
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
