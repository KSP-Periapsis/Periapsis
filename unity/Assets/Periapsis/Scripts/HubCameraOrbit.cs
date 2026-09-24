// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.InputSystem;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Mouse-driven orbit around a fixed anchor point (the KSC pad complex).
    /// Directly positions Camera.main.transform in LateUpdate — no indirection through
    /// SolarSystemCamera fields. This is the simplest possible approach: input → camera.
    /// </summary>
    public class HubCameraOrbit : MonoBehaviour
    {
        public const float DefaultDistance = 676f;

        [Tooltip("Distance from the anchor, metres.")]
        public float distance = DefaultDistance;

        [Tooltip("Pitch above the local horizon, degrees.")]
        public float pitch = 30f;

        [Tooltip("Yaw around the anchor, degrees. 0 = directly behind.")]
        public float yaw = -286f;

        [Tooltip("Point above the anchor's position that the camera looks at, metres.")]
        public float lookAtHeight = 10f;

        public float rotateSpeed = 3f;
        public float zoomSpeed = 1f;
        public float minDistance = 30f;
        public float maxDistance = 2000f;

        private Transform _target;
        private Camera _camera;

        /// <summary>The current look-at target, or null.</summary>
        internal Transform Target => _target;

        /// <summary>Set up orbit on the given target anchor.</summary>
        public void Initialize(Transform target)
        {
            _target = target;
            _camera = Camera.main;
            distance = DefaultDistance;
        }

        /// <summary>
        /// Set up orbit on the given target, with an explicit look-at height (plan 037 flag-pole
        /// focus). The two-arg overload keeps existing <see cref="DemoFreePlayHost"/> call sites
        /// unchanged — only the controller calls this one.
        /// </summary>
        public void Initialize(Transform target, float lookHeight)
        {
            Initialize(target);
            lookAtHeight = lookHeight;
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            // Right-drag to orbit
            if (mouse.rightButton.isPressed)
            {
                yaw += mouse.delta.x.ReadValue() * 0.1f * rotateSpeed;
                pitch -= mouse.delta.y.ReadValue() * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -60f, 80f);
            }

            // Scroll to zoom
            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance -= Mathf.Sign(scroll) * zoomSpeed * (distance * 0.15f);
                distance = Mathf.Clamp(distance, minDistance, maxDistance);
            }
        }

        void LateUpdate()
        {
            if (_target == null || _camera == null) return;

            var up = _target.up;  // surface normal
            var lookAt = _target.position + up * lookAtHeight;

            // The anchor IS the surface frame — up is the outward radial, forward a surface
            // tangent (see DemoFreePlayHost.PlaceKscAnchor). Use it directly rather than
            // rebuilding one from world axes: projecting world-forward onto the surface plane
            // picks an azimuth reference that is inertial, not ground-fixed, so yaw would creep
            // relative to the terrain as the body rotates and the view would slowly swing.
            var surfaceFrame = _target.rotation;


            // Apply yaw (rotation around surface normal) and pitch (elevation)
            var orbit = surfaceFrame * Quaternion.Euler(pitch, yaw, 0f);
            
            // Position camera
            _camera.transform.position = lookAt + orbit * new Vector3(0f, 0f, -distance);
            
            // Camera looks at the target, with its up aligned to the surface normal
            _camera.transform.LookAt(lookAt, up);
        }
    }
}
