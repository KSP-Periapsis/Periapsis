using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Handles map-view interaction with manoeuvre node markers.
    /// Active only when in map view. Provides selection, placement, retiming, and context menu.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class ManoeuvreNodeInteraction : MonoBehaviour
    {
        /// <summary>
        /// Frame in which Escape was consumed by a manoeuvre drag cancel.
        /// <see cref="SettingsUI"/> checks this so cancelling a drag does not also
        /// open the pause menu (same pattern as <c>CraftPickerUI.EscapeConsumedFrame</c>).
        /// </summary>
        public static int EscapeConsumedFrame { get; private set; } = -1;

        /// <summary>Mark Escape as consumed this frame so <see cref="SettingsUI"/> skips the pause menu.</summary>
        public static void ConsumeEscape() => EscapeConsumedFrame = Time.frameCount;

        /// <summary>
        /// True while any manoeuvre drag (retime or Δv handle) is in progress.
        /// Static so <see cref="SettingsUI"/> can suppress the pause menu on the frame
        /// Escape is pressed, regardless of Update order (same two-condition pattern
        /// as <c>CraftPickerUI.IsOpen</c>).
        /// </summary>
        public static bool IsAnyDragActive { get; private set; }

        private DemoFreePlayHost _host;
        private SolarSystemCamera _camera;
        private OrbitLineRenderer _orbitRenderer;
        private Camera _unityCamera;
        private bool _isDragging;

        /// <summary>
        /// Returns true if a node drag is currently in progress.
        /// Camera drag should be suppressed while this is true.
        /// </summary>
        public bool IsDragging => _isDragging;

        private const float RightClickSlopPixels = 5f;

        /// <summary>Screen-space radius within which the cursor counts as "on" a trajectory.</summary>
        private const float HoverPixelThreshold = 20f;
        private bool _leftPressArmed;
        private bool _leftDragged;
        private Vector2 _leftPressScreenPos;
        private int _grabbedNodeIndex = -1;
        private bool _rightPressArmed;
        private bool _rightDragged;
        private Vector2 _rightPressScreenPos;

        private int _draggedNodeIndex = -1;
        private double _preDragNodeUt;

        private GameObject _hoverGhost;
        private GameObject _contextMenuGo;
        private int _contextMenuNodeIndex = -1;

        void Start()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _camera = FindFirstObjectByType<SolarSystemCamera>();
            _unityCamera = Camera.main;
        }

        void Update()
        {
            // Keep the static flag in sync so SettingsUI can suppress the pause menu
            // regardless of Update order (drag starts on a previous frame, so by the
            // time Escape is pressed this is already true).
            IsAnyDragActive = _isDragging;

            // Available in normal flight view as well as map view — wherever the trajectory
            // is actually drawn. OrbitLineRenderer hides the path when the camera is right on
            // the craft, and with nothing drawn the hit tests simply find nothing, so no extra
            // gate is needed for that case.
            // A pointer over UI belongs to the UI. Without this, clicking Delete in the
            // context menu also ran the world click path — which closed the menu and placed a
            // node — and the button's own onClick never got the chance to fire.
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                SetHoverGhostActive(false);
                return;
            }

            if (_host?.Session == null || _camera == null)
                return;

            var mouse = Mouse.current;
            var keyboard = Keyboard.current;

            if (mouse != null)
            {
                // Button scheme, chosen so no gesture is overloaded:
                //   left click  on a marker  -> select it
                //   left drag   from a marker -> retime that node along its own segment
                //   left click  on a segment  -> place a new node there
                //   right click on a marker  -> select it and open the context menu
                // Retiming is deliberately bound to a drag that STARTS on a marker. An
                // earlier revision retimed on any right-drag while a node was selected,
                // which silently stole camera orbit for the whole map view.

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _leftPressArmed = true;
                    _leftDragged = false;
                    _leftPressScreenPos = mouse.position.ReadValue();
                    _grabbedNodeIndex = TryPickMarker();
                }
                else if (_leftPressArmed && mouse.leftButton.isPressed)
                {
                    var move = mouse.position.ReadValue() - _leftPressScreenPos;
                    if (!_leftDragged
                        && move.sqrMagnitude > RightClickSlopPixels * RightClickSlopPixels)
                    {
                        _leftDragged = true;

                        // Only a drag that began on a marker retimes.
                        if (_grabbedNodeIndex >= 0 && !_isDragging)
                        {
                            _host.Session.SelectManoeuvreNodeIndex(_grabbedNodeIndex);
                            var sel = _host.Session.ManoeuvrePlan?.SelectedNode;
                            if (sel.HasValue)
                            {
                                _isDragging = true;
                                _draggedNodeIndex = _grabbedNodeIndex;
                                _preDragNodeUt = sel.Value.UniversalTime;
                                CloseContextMenu();
                            }
                        }
                    }
                }
                else if (mouse.leftButton.wasReleasedThisFrame)
                {
                    var wasDragging = _isDragging;
                    _isDragging = false;
                    _draggedNodeIndex = -1;

                    var clickOccurred = _leftPressArmed && !_leftDragged;
                    _leftPressArmed = false;
                    _leftDragged = false;

                    if (clickOccurred && !wasDragging)
                    {
                        if (_grabbedNodeIndex >= 0)
                        {
                            CloseContextMenu();
                            _host.Session.SelectManoeuvreNodeIndex(_grabbedNodeIndex);
                        }
                        else
                        {
                            CloseContextMenu();
                            HandlePlacementClick();
                        }
                    }

                    _grabbedNodeIndex = -1;
                }

                // Right click on a marker opens the context menu. Slop discrimination keeps a
                // right-drag (camera orbit) from opening it.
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
                else if (mouse.rightButton.wasReleasedThisFrame)
                {
                    var clickOccurred = _rightPressArmed && !_rightDragged;
                    _rightPressArmed = false;
                    _rightDragged = false;

                    if (clickOccurred)
                        HandleMarkerClick();
                }

                // A right-click press while retiming cancels the drag.
                if (_isDragging && mouse.rightButton.wasPressedThisFrame)
                    CancelRetimeDrag();

                if (_isDragging && _draggedNodeIndex >= 0 && mouse.leftButton.isPressed)
                    HandleRetimeDrag();

                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && _isDragging)
                {
                    CancelRetimeDrag();
                    EscapeConsumedFrame = Time.frameCount;
                }
            }

            UpdateHoverGhost();
        }

        // ── Hover preview ───────────────────────────────────────────────

        /// <summary>
        /// Show a translucent ghost marker at the point on a trajectory under the cursor, so the
        /// player can see where a click would put a node before committing to it. Hidden while
        /// dragging, while the cursor is over an existing marker (that gesture selects, it does
        /// not place), and whenever the cursor is not near any trajectory.
        /// </summary>
        private void UpdateHoverGhost()
        {
            if (_isDragging || _leftPressArmed)
            {
                SetHoverGhostActive(false);
                return;
            }

            if (TryPickMarker() >= 0)
            {
                SetHoverGhostActive(false);
                return;
            }

            var ray = GetMouseRay();
            if (!ray.HasValue)
            {
                SetHoverGhostActive(false);
                return;
            }

            var paths = BuildCandidatePaths();
            if (paths == null)
            {
                SetHoverGhostActive(false);
                return;
            }

            var hit = FindClosestSegmentHit(paths, ray.Value);
            if (hit == null)
            {
                SetHoverGhostActive(false);
                return;
            }

            var ghost = GetOrCreateHoverGhost();
            ghost.SetActive(true);
            ghost.transform.position = hit.Value.world;

            // Pixel-constant, and a touch smaller than a real node marker so the preview reads
            // as provisional rather than placed.
            var camDist = _unityCamera != null
                ? Vector3.Distance(_unityCamera.transform.position, hit.Value.world)
                : 1f;
            var size = Mathf.Max(1e-6f, camDist * 0.006f);
            ghost.transform.localScale = Vector3.one * size;
        }

        private void SetHoverGhostActive(bool active)
        {
            if (_hoverGhost != null && _hoverGhost.activeSelf != active)
                _hoverGhost.SetActive(active);
        }

        private GameObject GetOrCreateHoverGhost()
        {
            if (_hoverGhost != null)
                return _hoverGhost;

            _hoverGhost = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _hoverGhost.name = "ManoeuvreHoverGhost";
            _hoverGhost.transform.SetParent(transform, false);

            // Preview only — a collider here would be picked up by TryPickMarker and by any
            // other map raycast.
            var col = _hoverGhost.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            var shader = Shader.Find("Periapsis/DebugMarker");
            var mat = new Material(shader ?? Shader.Find("Standard"));
            mat.color = new Color(1f, 1f, 1f, 0.55f);
            _hoverGhost.GetComponent<Renderer>().sharedMaterial = mat;

            _hoverGhost.SetActive(false);
            return _hoverGhost;
        }

        /// <summary>
        /// Resolve the manoeuvre-node marker under the cursor, or -1 when there is none.
        /// Raycasts only the dedicated marker layer so nothing else in the map can be hit.
        /// </summary>
        private int TryPickMarker()
        {
            var ray = GetMouseRay();
            if (!ray.HasValue) return -1;

            var layerMask = 1 << OrbitLineRenderer.ManoeuvreNodeMarkerLayer;
            if (!Physics.Raycast(ray.Value, out var hit, 10000f, layerMask))
                return -1;

            var marker = hit.collider.GetComponent<OrbitLineRenderer.NodeMarkerIndex>();
            return marker == null ? -1 : marker.NodeIndex;
        }

        /// <summary>
        /// Handle a right-click (click without drag) on a marker.
        /// Opens a context menu or handles it directly.
        /// </summary>
        private void HandleMarkerClick()
        {
            var ray = GetMouseRay();
            if (!ray.HasValue) return;

            var layerMask = 1 << OrbitLineRenderer.ManoeuvreNodeMarkerLayer;
            if (!Physics.Raycast(ray.Value, out var hit, 10000f, layerMask))
                return;

            var nodeMarkerIndex = hit.collider.GetComponent<OrbitLineRenderer.NodeMarkerIndex>();
            if (nodeMarkerIndex == null)
                return;

            // Select the node
            var nodeIndex = nodeMarkerIndex.NodeIndex;
            _host.Session.SelectManoeuvreNodeIndex(nodeIndex);

            CloseContextMenu();
            OpenContextMenu(nodeIndex, hit.collider.transform.position);
        }

        /// <summary>
        /// Open a context menu at the cursor with Delete and Execute options.
        /// </summary>
        private void OpenContextMenu(int nodeIndex, Vector3 nodeWorldPos)
        {
            if (_unityCamera == null)
                return;

            var canvas = FindHudCanvas();
            if (canvas == null)
                return;

            _contextMenuNodeIndex = nodeIndex;

            _contextMenuGo = new GameObject("ManoeuvreContextMenu");
            _contextMenuGo.transform.SetParent(canvas.transform, false);
            var rectTransform = _contextMenuGo.AddComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0f, 1f);
            rectTransform.sizeDelta = new Vector2(110f, 48f);

            // Anchor the menu to the NODE, not the raw cursor pixel. The HUD canvas is
            // ScaleWithScreenSize at 1280x720, so screen pixels are NOT canvas units —
            // assigning the mouse position straight to anchoredPosition (what this did
            // before) puts the menu somewhere else entirely on any non-720p window.
            var screenPos = _unityCamera.WorldToScreenPoint(nodeWorldPos);
            var canvasRect = canvas.transform as RectTransform;
            Vector2 localPoint;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (canvasRect != null
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect, screenPos, cam, out localPoint))
            {
                rectTransform.anchoredPosition = localPoint + new Vector2(8f, -8f);
            }

            var bg = _contextMenuGo.AddComponent<Image>();
            bg.color = new Color(0.1f, 0.1f, 0.15f, 0.95f);

            // childControlWidth/Height must be ON for the group to actually size its children.
            // With them off (the default on a bare AddComponent) the buttons keep their own
            // zero-ish rect and stack on top of each other, which is why they overlapped and
            // did not read as buttons.
            var layout = _contextMenuGo.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.spacing = 3f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = _contextMenuGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddMenuButton(_contextMenuGo.transform, "Delete", OnContextMenuDelete);
            AddMenuButton(_contextMenuGo.transform, "Execute", OnContextMenuExecute);
        }

        /// <summary>
        /// The canvas <see cref="FlightHud"/> builds on, preferred by name: the navball owns a
        /// separate overlay canvas on its own camera, and menus must not land there.
        /// </summary>
        private Canvas FindHudCanvas()
        {
            Canvas fallback = null;
            // InstanceID order preserves the old FindObjectsOfType behaviour: the fallback is
            // "the first canvas seen", so the result must stay deterministic.
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.InstanceID))
            {
                if (c == null) continue;
                if (c.gameObject.name == "FlightHudCanvas")
                    return c;
                if (fallback == null)
                    fallback = c;
            }
            return fallback;
        }

        /// <summary>
        /// Create a button for the context menu.
        /// </summary>
        private void AddMenuButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();

            // A LayoutElement is what gives the layout group a height to work with.
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 20f;
            le.preferredHeight = 20f;

            var img = go.AddComponent<Image>();
            img.color = new Color(0.22f, 0.24f, 0.30f, 0.98f);
            img.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.transition = Selectable.Transition.ColorTint;
            var colours = button.colors;
            colours.normalColor = Color.white;
            colours.highlightedColor = new Color(1.5f, 1.5f, 1.6f, 1f);
            colours.pressedColor = new Color(0.7f, 0.7f, 0.8f, 1f);
            button.colors = colours;
            button.onClick.AddListener(onClick);
            button.onClick.AddListener(CloseContextMenu);

            // The label goes on a CHILD object. Image is a Graphic and so is
            // TextMeshProUGUI, and Unity permits only one Graphic per GameObject — adding
            // both to `go` is why this menu rendered as empty boxes.
            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = label;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 12f;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Close the context menu.
        /// </summary>
        private void CloseContextMenu()
        {
            if (_contextMenuGo != null)
                Destroy(_contextMenuGo);
            _contextMenuGo = null;
            _contextMenuNodeIndex = -1;
        }

        /// <summary>
        /// Context menu Delete action.
        /// </summary>
        private void OnContextMenuDelete()
        {
            if (_host?.Session != null)
            {
                _host.Session.RemoveSelectedManoeuvre();
            }
        }

        /// <summary>
        /// Context menu Execute action.
        /// </summary>
        private void OnContextMenuExecute()
        {
            if (_host?.Session != null)
            {
                _host.Session.ExecuteSelectedManoeuvre();
            }
        }

        /// <summary>
        /// Handle a left-click to place a new node on a segment.
        /// Raycasts against the rendered segments and creates a node at the hit point.
        /// </summary>
        /// <summary>
        /// The trajectories a node can be placed on, taken straight from
        /// <see cref="OrbitLineRenderer.PickablePaths"/> — the live vessel path plus one planned
        /// segment per node, exactly as drawn this frame.
        /// <para>
        /// This used to re-sample the sim here every frame (a 2048-point
        /// <c>ForwardOrbitPath.Sample</c> plus <c>GetChainedSegments</c>, synchronously, for
        /// hover as well as clicks), which was the source of the frame-rate collapse. It also
        /// resolved the display origin with a <c>Vec3.Zero</c> fallback rather than the camera
        /// origin the renderer uses, so the projected points sat somewhere other than the drawn
        /// line and the hit test found nothing in normal flight view.
        /// </para>
        /// </summary>
        private IReadOnlyList<ForwardOrbitPath.Result> BuildCandidatePaths()
        {
            if (_orbitRenderer == null)
                _orbitRenderer = GetComponent<OrbitLineRenderer>();
            if (_orbitRenderer == null)
                return null;

            var paths = _orbitRenderer.PickablePaths;
            return paths != null && paths.Count > 0 ? paths : null;
        }

        private void HandlePlacementClick()
        {
            var ray = GetMouseRay();
            if (!ray.HasValue) return;

            var paths = BuildCandidatePaths();
            if (paths == null) return;

            var bestHit = FindClosestSegmentHit(paths, ray.Value);
            if (bestHit == null)
                return;

            if (!_host.Session.TryAddManoeuvreNodeAtUt(bestHit.Value.ut, out var reason))
                Debug.LogWarning("[Periapsis] Failed to add manoeuvre node: " + reason);
        }

        /// <summary>
        /// During a retime drag, update the selected node's UT to match the mouse position
        /// along its segment.
        /// </summary>
        private void HandleRetimeDrag()
        {
            var ray = GetMouseRay();
            if (!ray.HasValue) return;

            var session = _host.Session;
            var world = session.World;
            if (world == null || world.Vessels.Count <= 0)
            {
                _isDragging = false;
                return;
            }

            var plan = session.ManoeuvrePlan;
            if (plan == null || plan.SelectedNode == null)
            {
                _isDragging = false;
                return;
            }

            var vessel = world.Vessels[0].Vessel;

            // Use the renderer's cached pickable paths instead of recomputing
            // synchronously every frame.  The old code called GetChainedSegments
            // (2048 samples) AND ForwardOrbitPath.Sample (2048 samples) on the
            // main thread each frame during a drag — the source of the 250→8 FPS
            // collapse.  The cached paths are already computed by the async
            // preview and the vessel-orbit pass; they are at most one refresh
            // interval stale, which is imperceptible during a drag.
            //
            // Pickable-path layout:
            //   [0]   = vessel's current orbit (pre-burn for node 0)
            //   [i+1] = ghost segment i (post-burn of node i = pre-burn of node i+1)
            // So the pre-burn orbit for node i is paths[i].
            var paths = BuildCandidatePaths();
            if (paths == null || paths.Count <= _draggedNodeIndex)
            {
                _isDragging = false;
                return;
            }

            var retimingOrbit = paths[_draggedNodeIndex];
            var segmentPoints = new List<ForwardOrbitPath.Result> { retimingOrbit };
            var hit = FindClosestSegmentHit(segmentPoints, ray.Value);
            if (hit != null)
            {
                session.SetManoeuvreNodeTime(hit.Value.ut);
            }
        }

        /// <summary>
        /// Cancel an in-progress retime drag, restoring the node to its pre-drag state.
        /// </summary>
        private void CancelRetimeDrag()
        {
            if (_isDragging && _draggedNodeIndex >= 0)
            {
                _host.Session.SetManoeuvreNodeTime(_preDragNodeUt);
            }
            _isDragging = false;
            _draggedNodeIndex = -1;
        }

        /// <summary>
        /// Get a ray from the mouse position into the world.
        /// Returns null if the camera is not available.
        /// </summary>
        private Ray? GetMouseRay()
        {
            if (_unityCamera == null)
                return null;

            var mouse = Mouse.current;
            if (mouse == null)
                return null;

            var screenPos = mouse.position.ReadValue();
            return _unityCamera.ScreenPointToRay(screenPos);
        }

        /// <summary>
        /// Find the closest point on any segment to the given ray.
        /// Returns (ut, screenDistance) or null if no close hit found.
        /// Prefers the closest in screen space; ties go to the selected node's segment.
        /// </summary>
        private (double ut, float screenDist, Vector3 world)? FindClosestSegmentHit(
            IReadOnlyList<ForwardOrbitPath.Result> segments,
            Ray ray)
        {
            if (_unityCamera == null)
                return null;

            (double bestUt, float bestScreenDist, int bestSegmentIndex, Vector3 world)? best = null;

            for (int segIdx = 0; segIdx < segments.Count; segIdx++)
            {
                var segment = segments[segIdx];
                var hit = FindClosestPointOnSegment(segment, ray);
                if (hit == null)
                    continue;

                var (ut, screenDist, world) = hit.Value;

                // Screen-space proximity threshold to avoid empty-space clicks
                if (screenDist > HoverPixelThreshold)
                    continue;

                if (best == null || screenDist < best.Value.bestScreenDist)
                {
                    best = (ut, screenDist, segIdx, world);
                }
                else if (Mathf.Approximately(screenDist, best.Value.bestScreenDist))
                {
                    // Tie-break: prefer selected node's segment
                    if (segIdx == _host.Session.ManoeuvrePlan?.SelectedIndex)
                        best = (ut, screenDist, segIdx, world);
                }
            }

            return best != null
                ? (best.Value.bestUt, best.Value.bestScreenDist, best.Value.world)
                : null;
        }

        /// <summary>
        /// Find the closest point on a segment (across all its point lists: Current, Next, Transfer)
        /// to the given ray. Returns (ut, screenDistance) or null if nothing is close enough.
        /// </summary>
        private (double ut, float screenDist, Vector3 world)? FindClosestPointOnSegment(
            ForwardOrbitPath.Result segment,
            Ray ray)
        {
            if (_unityCamera == null)
                return null;

            var mouse = Mouse.current;
            if (mouse == null)
                return null;

            // Hoisted out of the per-edge loop: these were being recomputed thousands of times
            // a frame (a dictionary lookup and an input read per edge, over 2048-point paths).
            var mouseScreenPos = mouse.position.ReadValue();
            var origin = DisplayScale.ResolveOrigin(
                _orbitRenderer != null ? _orbitRenderer.LastRenderOrigin : Vec3.Zero);

            var pointLists = new[]
            {
                segment.Current,
                segment.Next,
                segment.Transfer
            };

            (double ut, float screenDist, Vector3 world)? best = null;

            foreach (var points in pointLists)
            {
                if (points == null || points.Count < 2)
                    continue;

                for (int i = 0; i < points.Count - 1; i++)
                {
                    var p0 = points[i];
                    var p1 = points[i + 1];

                    var hit = FindClosestPointOnSegmentEdge(p0, p1, ray, mouseScreenPos, origin);
                    if (hit == null)
                        continue;

                    var (ut, screenDist, world) = hit.Value;
                    if (best == null || screenDist < best.Value.screenDist)
                    {
                        best = (ut, screenDist, world);
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Find the closest point on a line segment (edge) to the given ray.
        /// Returns (ut, screenDistance) or null if the closest approach is too far.
        /// </summary>
        private (double ut, float screenDist, Vector3 world)? FindClosestPointOnSegmentEdge(
            ForwardOrbitPath.Point p0,
            ForwardOrbitPath.Point p1,
            Ray ray,
            Vector2 mouseScreenPos,
            Vec3 origin)
        {
            if (_unityCamera == null || p0.AttractorId != p1.AttractorId)
                return null;

            var bodyInertial = DisplayScale.ResolveBodyInertial(p0.AttractorId, _host.Session.World);

            var worldP0 = DisplayScale.SimToDisplay(
                p0.Relative + bodyInertial - origin);
            var worldP1 = DisplayScale.SimToDisplay(
                p1.Relative + bodyInertial - origin);

            // Find closest point on the segment to the ray
            var closestWorldPoint = ClosestPointOnLineSegmentToRay(
                (Vector3)worldP0, (Vector3)worldP1, ray, out var t);

            // Check screen-space distance
            var screenPoint = _unityCamera.WorldToScreenPoint(closestWorldPoint);
            if (screenPoint.z <= 0f)
                return null; // Behind camera

            var screenDist = ((Vector2)screenPoint - mouseScreenPos).magnitude;

            // Interpolate UT along the segment. Kept in double: UT runs to millions of
            // seconds, where float carries barely one-second resolution.
            var ut = p0.Ut + (p1.Ut - p0.Ut) * t;

            return (ut, screenDist, closestWorldPoint);
        }

        /// <summary>
        /// Find the closest point on a line segment AB to a ray origin.
        /// Returns the 3D world point and sets t to the parametric distance along AB (0-1).
        /// </summary>
        private Vector3 ClosestPointOnLineSegmentToRay(
            Vector3 a,
            Vector3 b,
            Ray ray,
            out float t)
        {
            var ab = b - a;
            var ar = ray.origin - a;

            // Project ray origin onto line AB
            var abLen2 = Vector3.Dot(ab, ab);
            if (abLen2 < 0.001f)
            {
                t = 0f;
                return a;
            }

            t = Vector3.Dot(ar, ab) / abLen2;
            t = Mathf.Clamp01(t);

            return a + t * ab;
        }
    }
}
