// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Vec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Part-local RGB Move arrows / Rotate rings (docs/plans/017c).
    /// </summary>
    public class EditorOffsetGizmo : MonoBehaviour
    {
        public string SelectedEntryId { get { return _selectedId; } }
        public bool IsDragging { get { return _dragging; } }

        private VesselEditorController _controller;
        private EditorPreviewRenderer _preview;
        private GameObject _root;
        private GameObject _handleGroup;
        private readonly List<GameObject> _moveHandles = new List<GameObject>();
        private readonly List<GameObject> _rotateHandles = new List<GameObject>();

        // The drag itself (axis projection, ring angle and snap, pivot, clamp, symmetry follow) is the shared EditorGizmoDrag (plan 276);
        // this class draws the handles, picks one and hands the cursor ray over, converted into the assembly frame.
        private string _selectedId;
        private bool _dragging;
        private EditorGizmoDrag _drag;

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            _preview = FindFirstObjectByType<EditorPreviewRenderer>();
            _root = new GameObject("EditorGizmoRoot");
            // Parent the gizmo root to the presentation root so it inherits the facility-specific
            // orientation (038c Block 4) — the 90° rotation for SPH, applied to a single shared
            // parent that parts and markers also inherit.
            if (_controller != null && _controller.PresentationRoot != null)
            {
                _root.transform.SetParent(_controller.PresentationRoot, false);
            }
            _handleGroup = new GameObject("EditorGizmo_HandleGroup");
            _handleGroup.transform.SetParent(_root.transform, false);
            BuildMoveHandles();
            BuildRotateHandles();
            HideAll();
        }

        void OnDestroy()
        {
            if (_root != null)
                Destroy(_root);
        }

        public void ClearSelection()
        {
            CancelDrag();
            _selectedId = null;
            HideAll();
        }

        public void Select(string entryId)
        {
            Debug.Log("[Periapsis.Move] Gizmo.Select id=" + entryId
                + " root=" + (_root != null)
                + " moveHandles=" + _moveHandles.Count);
            _selectedId = entryId;
            CancelDrag();
            FollowSelection(true);
        }

        public bool TryBeginHandleDrag(Ray ray)
        {
            if (string.IsNullOrEmpty(_selectedId) || _controller == null)
                return false;
            var tool = _controller.Draft.HangarTool;
            if (tool != EditorHangarTool.Move && tool != EditorHangarTool.Rotate)
                return false;
            if (!Physics.Raycast(ray, out var hit, 2000f))
                return false;
            var axis = AxisFromTransform(hit.transform);
            if (axis < 0)
                return false;
            return BeginDrag(ray, axis, tool);
        }

        private bool BeginDrag(Ray ray, int axis, EditorHangarTool tool)
        {
            var inst = FindInstance();
            if (inst == null)
                return false;

            var rotate = tool == EditorHangarTool.Rotate;
            Vec3? pivotNode = null;
            if (rotate)
            {
                // Rotate about the node this part is attached to its parent by, not its own origin/centre: the real game does this so the
                // joint stays put and the part swings around it. The node is the model's own transform of that name, when it has one.
                var entries = _controller.Draft.Entries;
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries[i].EntryId != _selectedId)
                        continue;
                    var node = FindChildInHierarchy(inst, entries[i].ChildNodeKey);
                    if (node != null)
                    {
                        var local = inst.InverseTransformPoint(node.position);
                        pivotNode = new Vec3(local.x, local.y, local.z);
                    }
                    break;
                }
            }

            var o = ToAssemblyPoint(ray.origin);
            var d = ToAssemblyDirection(ray.direction);
            var cam = Camera.main;
            _drag = EditorGizmoDrag.Begin(_controller.Draft, _selectedId, rotate, axis, o, d,
                ToAssemblyDirection(cam.transform.forward), ToAssemblyDirection(cam.transform.right), pivotNode);
            _dragging = _drag != null;
            return _dragging;
        }

        // The hangar's Unity world is the assembly frame under the presentation root (its lift and, in the hangar, its quarter turn),
        // so the drag's rays go through the root's inverse before the shared rules see them.
        private Vec3 ToAssemblyPoint(Vector3 world)
        {
            var p = _controller.PresentationRoot != null ? _controller.PresentationRoot.InverseTransformPoint(world) : world;
            return new Vec3(p.x, p.y, p.z);
        }

        private Vec3 ToAssemblyDirection(Vector3 world)
        {
            var d = _controller.PresentationRoot != null ? _controller.PresentationRoot.InverseTransformDirection(world) : world;
            return new Vec3(d.x, d.y, d.z);
        }

        /// <summary>
        /// Plan 276 harness seam: a whole drag without a mouse. Selects <paramref name="entryId"/>, begins a drag on the handle of <paramref name="axis"/> with the ray at the press, applies one
        /// update with the ray at the end and stops (the stored poses stay). The cursor rays come from the caller, so the same drag can be made in both heads.
        /// </summary>
        public string HarnessDrag(string entryId, bool rotate, int axis, Ray grab, Ray now)
        {
            if (_controller == null)
                return "no controller";
            _controller.Draft.HangarTool = rotate ? EditorHangarTool.Rotate : EditorHangarTool.Move;
            Select(entryId);
            if (!BeginDrag(grab, axis, _controller.Draft.HangarTool))
                return "could not begin (no instance or not connected)";
            ApplyDrag(now);
            _dragging = false;
            return "dragged";
        }

        void Update()
        {
            if (_controller == null)
                return;

            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (_dragging && keyboard != null && keyboard[InputBindings.Editor.CancelGizmoDrag].wasPressedThisFrame)
            {
                CancelDrag();
                return;
            }

            if (_dragging && mouse != null && mouse.leftButton.isPressed)
                TickDrag();

            if (_dragging && mouse != null && mouse.leftButton.wasReleasedThisFrame)
                _dragging = false;
        }

        void LateUpdate()
        {
            FollowSelection(false);
        }

        private void TickDrag()
        {
            var camera = Camera.main;
            var mouse = Mouse.current;
            if (camera == null || mouse == null || _drag == null)
                return;

            ApplyDrag(camera.ScreenPointToRay(mouse.position.ReadValue()));
        }

        private void ApplyDrag(Ray ray)
        {
            // Move is deliberately NOT part-local: the real game keeps the translate axes pinned to the hangar's world plane even after the
            // part has been rotated, so rotating a part first doesn't change which way its move arrows push it (the shared rule does that).
            if (_drag == null)
                return;
            var cam = Camera.main;
            _drag.Update(ToAssemblyPoint(ray.origin), ToAssemblyDirection(ray.direction),
                ToAssemblyDirection(cam.transform.forward), ToAssemblyDirection(cam.transform.right), _controller.Draft.SurfaceSnap);
            _controller.RebuildPreview();
        }

        private void CancelDrag()
        {
            if (_dragging && _drag != null && _controller != null)
            {
                _drag.Cancel();
                _controller.RebuildPreview();
            }

            _dragging = false;
            _drag = null;
        }

        private void FollowSelection(bool log)
        {
            if (_root == null)
            {
                if (log)
                    Debug.Log("[Periapsis.Move] FollowSelection: _root is null");
                return;
            }
            var tool = _controller != null ? _controller.Draft.HangarTool : EditorHangarTool.Place;
            var inst = FindInstance();
            if (inst == null || tool == EditorHangarTool.Place)
            {
                if (log)
                    Debug.Log("[Periapsis.Move] FollowSelection hide selected=" + _selectedId
                        + " inst=" + (inst != null)
                        + " tool=" + tool
                        + " preview=" + (_preview != null)
                        + " instances=" + (_preview != null ? _preview.Instances.Count : -1));
                HideAll();
                return;
            }

            _root.SetActive(true);
            _root.transform.SetPositionAndRotation(inst.position, inst.rotation);
            var cam = Camera.main;
            var dist = cam != null ? Vector3.Distance(cam.transform.position, inst.position) : 10f;
            var scale = Mathf.Clamp(dist * 0.12f, 0.35f, 8f);
            _root.transform.localScale = Vector3.one * scale;

            // Pushing each arrow/ring out along its own axis doesn't work on a rocket: the +Y
            // arrow just walks into whatever part is stacked above, since there's no clear space
            // up the stack axis. Instead move the whole handle cluster together — move arrows
            // and rotate rings alike, they share this one anchor — diagonally out and away from
            // the part (into empty space to its side), so the puller sits clear of both the part
            // itself and its stack-mates, and every handle still radiates from that shared point
            // along its own axis as usual.
            var hasBounds = TryLocalColliderBounds(inst, out var boundsCenter, out var boundsSize);
            if (_handleGroup != null)
            {
                var half = boundsSize * 0.5f;
                const float margin = 1.3f;
                var neededPerAxis = Mathf.Max(half.x, Mathf.Max(half.y, half.z)) * margin;
                var diagDir = new Vector3(1f, 1f, 1f).normalized;
                var pushDistance = neededPerAxis * Mathf.Sqrt(3f);
                _handleGroup.transform.localPosition = (boundsCenter + diagDir * pushDistance) / Mathf.Max(scale, 1e-4f);
            }
            // The cluster's position follows the part (and its rotation, via _root above), but
            // each move arrow's own orientation is pinned to world axes regardless — see
            // TickDrag's comment on why move must not be part-local.
            for (var i = 0; i < _moveHandles.Count; i++)
                if (_moveHandles[i] != null)
                    _moveHandles[i].transform.rotation = Quaternion.FromToRotation(Vector3.up, MoveAxisDirections[i]);

            if (log)
                Debug.Log("[Periapsis.Move] Gizmo bounds hasBounds=" + hasBounds
                    + " center=" + boundsCenter + " size=" + boundsSize
                    + " colliders=" + inst.GetComponentsInChildren<Collider>().Length);
            if (log)
                Debug.Log("[Periapsis.Move] FollowSelection SHOW at " + inst.position
                    + " scale=" + _root.transform.localScale.x
                    + " tool=" + tool);

            var move = tool == EditorHangarTool.Move;
            for (var i = 0; i < _moveHandles.Count; i++)
                if (_moveHandles[i] != null)
                    _moveHandles[i].SetActive(move);
            for (var i = 0; i < _rotateHandles.Count; i++)
                if (_rotateHandles[i] != null)
                    _rotateHandles[i].SetActive(!move);
        }

        /// <summary>
        /// The instance's collision shell in its own local space — cheaper and coarser than the
        /// visual mesh, and exactly what "does an arrow start inside the part" should be judged
        /// against. Ignores trigger colliders and node-gizmo markers. Assumes instance scale ~1,
        /// matching <c>EditorPreviewRenderer.EnsureCollider</c>'s existing assumption.
        /// </summary>
        private static bool TryLocalColliderBounds(Transform inst, out Vector3 center, out Vector3 size)
        {
            var colliders = inst.GetComponentsInChildren<Collider>();
            Bounds bounds = default;
            var hasBounds = false;
            for (var i = 0; i < colliders.Length; i++)
            {
                var c = colliders[i];
                if (c == null || c.isTrigger || c.gameObject.name.StartsWith("node_"))
                    continue;
                if (!hasBounds)
                {
                    bounds = c.bounds;
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(c.bounds);
            }

            // Fall back to the render mesh if the instance has no usable collider — some
            // preview clones may not carry physics geometry at all — so a missing collider
            // degrades to the old (less precise) behaviour instead of collapsing to zero
            // clearance on every axis.
            if (!hasBounds)
            {
                var renderers = inst.GetComponentsInChildren<MeshRenderer>();
                for (var i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null || r.gameObject.name.StartsWith("node_"))
                        continue;
                    if (!hasBounds)
                    {
                        bounds = r.bounds;
                        hasBounds = true;
                    }
                    else
                        bounds.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds)
            {
                center = Vector3.zero;
                size = Vector3.zero;
                return false;
            }

            center = inst.InverseTransformPoint(bounds.center);
            size = bounds.size;
            return true;
        }

        /// <summary>Find a child transform by name (recursive search). Same utility as EditorPreviewRenderer.</summary>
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

        private Transform FindInstance()
        {
            if (_preview == null)
                _preview = FindFirstObjectByType<EditorPreviewRenderer>();
            if (_preview == null || _controller == null || string.IsNullOrEmpty(_selectedId))
                return null;
            var entries = _controller.Draft.Entries;
            var instances = _preview.Instances;
            for (var i = 0; i < entries.Count && i < instances.Count; i++)
            {
                if (instances[i] != null && entries[i].EntryId == _selectedId)
                    return instances[i].transform;
            }

            return null;
        }

        private void HideAll()
        {
            if (_root != null)
                _root.SetActive(false);
        }

        // Z points local -Z ("back") rather than +Z ("forward") — the craft's nose/forward
        // direction faces away from a part being worked on, so a +Z arrow tends to end up
        // pointing into the neighbouring part or off-screen. -Z reaches back toward the
        // viewer instead, which is where it's actually easy to grab.
        private static readonly Vector3[] MoveAxisDirections = { Vector3.right, Vector3.up, Vector3.back };

        private void BuildMoveHandles()
        {
            _moveHandles.Add(BuildArrow("EditorGizmo_MoveX", MoveAxisDirections[0], Color.red));
            _moveHandles.Add(BuildArrow("EditorGizmo_MoveY", MoveAxisDirections[1], Color.green));
            _moveHandles.Add(BuildArrow("EditorGizmo_MoveZ", MoveAxisDirections[2], Color.blue));
        }

        // Rotate rings share the move arrows' offset anchor point (both live under
        // _handleGroup) rather than encircling the part where it's mounted — one puller
        // location for both tools is easier to find than a ring buried in the stack.
        private void BuildRotateHandles()
        {
            _rotateHandles.Add(BuildRing("EditorGizmo_RotX", Vector3.right, Color.red));
            _rotateHandles.Add(BuildRing("EditorGizmo_RotY", Vector3.up, Color.green));
            _rotateHandles.Add(BuildRing("EditorGizmo_RotZ", Vector3.forward, Color.blue));
        }

        private GameObject BuildArrow(string name, Vector3 localAxis, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_handleGroup.transform, false);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, localAxis);

            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = name;
            shaft.transform.SetParent(go.transform, false);
            shaft.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            shaft.transform.localScale = new Vector3(0.04f, 0.45f, 0.04f);
            Tint(shaft, color);

            var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = name;
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            head.transform.localScale = new Vector3(0.14f, 0.14f, 0.14f);
            Tint(head, color);
            return go;
        }

        private GameObject BuildRing(string name, Vector3 axis, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_handleGroup.transform, false);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, axis);
            const int segs = 24;
            const float radius = 0.85f;
            for (var i = 0; i < segs; i++)
            {
                var a = (i / (float)segs) * Mathf.PI * 2f;
                var p = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = name;
                seg.transform.SetParent(go.transform, false);
                seg.transform.localPosition = p;
                seg.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                seg.transform.localScale = new Vector3(0.18f, 0.045f, 0.045f);
                Tint(seg, color);
            }

            return go;
        }

        private static void Tint(GameObject go, Color color)
        {
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null)
                return;
            var shader = Shader.Find("Unlit/Color");
            if (shader == null)
                shader = Shader.Find("Standard");
            var mat = new Material(shader);
            mat.color = color;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static int AxisFromTransform(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                var n = t.name;
                if (n.Contains("MoveX") || n.Contains("RotX"))
                    return 0;
                if (n.Contains("MoveY") || n.Contains("RotY"))
                    return 1;
                if (n.Contains("MoveZ") || n.Contains("RotZ"))
                    return 2;
            }

            return -1;
        }
    }
}
