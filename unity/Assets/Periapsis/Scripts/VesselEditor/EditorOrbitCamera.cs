using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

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

        [Header("Start orientation")]
        [Tooltip("Non-zero by default so all three axes are foreshortened, not just one edge-on. " +
            "Yaw (around world Y) does most of the work here — it's what separates the X and Z " +
            "move/rotate handles on screen; pitch alone leaves them overlapped when looking straight " +
            "down an axis.")]
        public float yaw = -45f;
        public float pitch = 20f;

        void Start()
        {
            ApplyTransform();
        }

        void LateUpdate()
        {
            HandleInput();
            ApplyTransform();
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            if (mouse == null)
                return;

            // Right-click drag to orbit.
            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.1f * rotateSpeed;
                pitch -= delta.y * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -85f, 85f);
            }

            // Scroll to zoom — but not when the pointer is over a UI element (catalogue panel).
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                var factor = 1f - zoomStepFraction * Mathf.Sign(scroll);
                distanceMetres = Mathf.Clamp(distanceMetres * factor, minDistanceMetres, maxDistanceMetres);
            }
        }

        private void ApplyTransform()
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            var offset = rotation * new Vector3(0f, 0f, -distanceMetres);
            transform.position = orbitCentre + offset;
            transform.LookAt(orbitCentre, Vector3.up);
        }
    }
}
