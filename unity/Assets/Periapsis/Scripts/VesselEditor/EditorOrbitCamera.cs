// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Small, independent orbit camera around the vessel editor's design/craft-root origin
    /// (world origin in this scene — docs/10-presentation-layer.md §1.1's "editor is not on
    /// rails" camera model). Right-click-drag orbits, scroll zooms — expressed directly in
    /// metres since <c>WorldScale.Factor</c> is pinned to 1 in this scene
    /// (<see cref="VesselEditorController"/>), so there is no display-unit/metres split and no
    /// blend to reproduce here (docs/plans/013-close-up-factor.md's blend policy is deliberately
    /// not imported — only its ceiling constant is relevant, and that lives in the controller).
    /// Left-click is left free for catalogue/placement clicks (plan 017 Blocks 4/5), matching
    /// the existing convention in this project (<c>SolarSystemCamera</c>, <c>FreeCameraController</c>)
    /// of reserving right-drag for camera control.
    ///
    /// Deliberately does not depend on <c>SolarSystemCamera</c> — no bodies, no rails, no focus
    /// state, no map mode. Much simpler by design (docs/plans/017-editor-catalogue-and-attach.md
    /// Solution §2).
    /// </summary>
    public class EditorOrbitCamera : MonoBehaviour
    {
        [Header("Orbit")]
        [Tooltip("Look-at point this camera orbits. World origin = design/craft-root origin.")]
        public Vector3 orbitCentre = Vector3.zero;

        [Tooltip("Distance from orbitCentre, in metres (Factor is pinned to 1 in this scene).")]
        public float distanceMetres = 10f;

        [Tooltip("Degrees of yaw/pitch per pixel of right-drag.")]
        public float rotateSpeed = 1f;

        [Tooltip("Fractional zoom change per scroll notch.")]
        public float zoomStepFraction = 0.1f;

        [Tooltip("Closest allowed distance, in metres.")]
        public float minDistanceMetres = 0.5f;

        [Tooltip("Farthest allowed distance, in metres.")]
        public float maxDistanceMetres = 500f;

        [Header("Vertical pan (plan 052 Block 8)")]
        [Tooltip("Metres per scroll notch when Shift is held.")]
        public float verticalScrollStep = 2f;

        [Tooltip("Metres per pixel of middle-drag vertical.")]
        public float verticalDragSpeed = 0.05f;

        [Tooltip("Metres per Page Up/Down press.")]
        public float verticalPageStep = 5f;

        [Tooltip("Minimum orbit centre Y (floor).")]
        public float minOrbitY = 0f;

        [Tooltip("Maximum orbit centre Y (ceiling).")]
        public float maxOrbitY = 60f;

        [Header("Start orientation")]
        [Tooltip("Non-zero by default so all three axes are foreshortened, not just one edge-on. " +
            "Yaw (around world Y) does most of the work here — it's what separates the X and Z " +
            "move/rotate handles on screen; pitch alone leaves them overlapped when looking straight " +
            "down an axis.")]
        public float yaw = -45f;
        public float pitch = 20f;

        void Start()
        {
            // Facility-shaped starting angle only. The DISTANCE is not set here — the interior
            // loader calls FrameRoom once the room is built and its real extent is known, because a
            // constant goes stale the moment the tier or the facility changes.
            var controller = FindFirstObjectByType<VesselEditorController>();
            if (controller != null && controller.Facility == EditorFacility.SPH)
            {
                // The hangar builds along the floor, so look roughly level with it.
                pitch = 8f;
                minDistanceMetres = 1f;
                maxDistanceMetres = 400f;
            }
            else
            {
                // The assembly building builds upright, so look slightly down from above.
                pitch = 15f;
                minDistanceMetres = 2f;
                maxDistanceMetres = 600f;
            }
            ApplyTransform();
        }

        /// <summary>
        /// Frame the room the editor sits inside, sized from its measured bounds.
        ///
        /// <para>The orbit centre is lifted to roughly a third of the room's height so the view sits
        /// inside the build volume rather than on the floor line, and the distance is derived from
        /// the room's largest horizontal extent and the camera's own field of view, so it fits
        /// whatever the geometry turns out to be.</para>
        /// </summary>
        public void FrameRoom(Vector3 roomSize, float anchorY, EditorFacility facility)
        {
            var shortSpan = Mathf.Min(roomSize.x, roomSize.z);
            if (shortSpan <= 0.01f) return;

            distanceMetres = Mathf.Clamp(shortSpan * 0.45f, minDistanceMetres, maxDistanceMetres);

            orbitCentre = new Vector3(0f, anchorY > 0.01f ? anchorY : Mathf.Clamp(roomSize.y * 0.25f, 2f, 30f), 0f);

            // Vertical clamp from room bounds (plan 052 Block 8).
            minOrbitY = 0f;
            maxOrbitY = Mathf.Max(roomSize.y * 0.9f, 10f);

            ApplyTransform();

            Debug.Log($"[Periapsis] EditorOrbitCamera: framed {facility} room {roomSize} -> " +
                $"distance {distanceMetres:F1}m, centre {orbitCentre}, Y range [{minOrbitY:F0}..{maxOrbitY:F0}]");
        }

        void LateUpdate()
        {
            FollowCraftHorizontally();
            HandleInput();
            ApplyTransform();
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null)
                return;

            var shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

            // Right-click drag to orbit.
            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.1f * rotateSpeed;
                pitch -= delta.y * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -85f, 85f);
            }

            // Middle-click drag for vertical pan (plan 052 Block 8).
            if (mouse.middleButton.isPressed)
            {
                var deltaY = mouse.delta.y.ReadValue();
                var verticalDelta = -deltaY * verticalDragSpeed;
                orbitCentre = new Vector3(
                    orbitCentre.x,
                    Mathf.Clamp(orbitCentre.y + verticalDelta, minOrbitY, maxOrbitY),
                    orbitCentre.z);
            }

            // Scroll: Shift+scroll = vertical pan, plain scroll = zoom.
            // But not when the pointer is over a UI element (catalogue panel).
            if (!UiInput.WorldClickAllowed())
                return;

            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                if (shiftHeld)
                {
                    // Vertical pan
                    var verticalDelta = Mathf.Sign(scroll) * verticalScrollStep;
                    orbitCentre = new Vector3(
                        orbitCentre.x,
                        Mathf.Clamp(orbitCentre.y + verticalDelta, minOrbitY, maxOrbitY),
                        orbitCentre.z);
                }
                else
                {
                    // Zoom
                    var factor = 1f - zoomStepFraction * Mathf.Sign(scroll);
                    distanceMetres = Mathf.Clamp(distanceMetres * factor, minDistanceMetres, maxDistanceMetres);
                }
            }

            // Page Up/Down for vertical step (plan 052 Block 8).
            if (keyboard != null)
            {
                if (keyboard.pageUpKey.wasPressedThisFrame)
                {
                    orbitCentre = new Vector3(
                        orbitCentre.x,
                        Mathf.Clamp(orbitCentre.y + verticalPageStep, minOrbitY, maxOrbitY),
                        orbitCentre.z);
                }
                if (keyboard.pageDownKey.wasPressedThisFrame)
                {
                    orbitCentre = new Vector3(
                        orbitCentre.x,
                        Mathf.Clamp(orbitCentre.y - verticalPageStep, minOrbitY, maxOrbitY),
                        orbitCentre.z);
                }
            }
        }

        private void ApplyTransform()
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var offset = rotation * new Vector3(0f, 0f, -distanceMetres);
            transform.position = orbitCentre + offset;
            transform.LookAt(orbitCentre, Vector3.up);
            ApplyViewportCentreShift();
        }

        private EditorPreviewRenderer _preview;

        /// <summary>
        /// Keep the orbit pivot on the craft's horizontal centre (render bounds of the placed
        /// parts), so orbiting turns round the craft wherever it stands in the room. The pivot
        /// height stays the player's (scroll/pan, CentreOnWorldPoint). With no parts placed the
        /// pivot is left where it is.
        /// </summary>
        private void FollowCraftHorizontally()
        {
            if (_preview == null) _preview = FindFirstObjectByType<EditorPreviewRenderer>();
            if (_preview == null) return;
            var has = false;
            var bounds = new Bounds();
            foreach (var instance in _preview.Instances)
            {
                if (instance == null) continue;
                foreach (var r in instance.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled) continue;
                    if (!has) { bounds = r.bounds; has = true; }
                    else bounds.Encapsulate(r.bounds);
                }
            }
            if (!has) return;
            orbitCentre = new Vector3(bounds.center.x, orbitCentre.y, bounds.center.z);
        }

        private Camera _camera;
        private PartCatalogueUI _catalogue;

        /// <summary>
        /// Off-centre projection: the orbit centre is drawn at the middle of the viewport left
        /// free by the catalogue panel, not the middle of the whole screen. The camera still looks
        /// at the orbit centre, so orbit and zoom are unchanged; ScreenPointToRay uses the same
        /// projection, so picking stays consistent.
        /// </summary>
        private void ApplyViewportCentreShift()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            if (_camera == null) return;
            if (_catalogue == null) _catalogue = FindFirstObjectByType<PartCatalogueUI>();

            var width = (float)Screen.width;
            var left = _catalogue != null && width > 0f ? Mathf.Clamp01(_catalogue.ScreenRightEdge / width) : 0f;

            _camera.ResetProjectionMatrix();
            if (left <= 0f) return;
            // Free area spans [left, 1] of the screen; its centre in NDC is `left`. A view-space
            // point on the axis lands at NDC x = -m02, so set m02 = -left.
            var p = _camera.projectionMatrix;
            p.m02 = -left;
            _camera.projectionMatrix = p;
        }

        /// <summary>
        /// Centre the orbit pivot height on a world-space point (plan 052 Block 8).
        /// Called when the player double-clicks a part in the editor viewport.
        /// </summary>
        public void CentreOnWorldPoint(Vector3 worldPoint)
        {
            orbitCentre = new Vector3(
                orbitCentre.x,
                Mathf.Clamp(worldPoint.y, minOrbitY, maxOrbitY),
                orbitCentre.z);
        }
    }
}
