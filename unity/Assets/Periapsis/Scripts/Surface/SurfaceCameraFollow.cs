// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.InputSystem;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Third-person follow camera for Surface mode (plan 007 §4). Structurally the disabled
    /// <see cref="CameraFollow"/> — distance/pitch/yaw, mouse right-drag to orbit, scroll to zoom — with
    /// one substantive change: "behind" is computed relative to the character's own rotated up axis, not
    /// world <c>+Y</c>, because on a sphere the local vertical rotates as the character walks. That is the
    /// same "up isn't always +Y" adjustment <see cref="SurfaceCharacter"/> itself needs.
    ///
    /// Moves <c>Camera.main.transform</c> directly rather than this component's own GameObject, matching
    /// <see cref="SolarSystemCamera"/>'s own <c>ApplyTransform</c> — one camera in the scene, swapped between two
    /// controllers, so both must drive the same transform or the view would not actually change on toggle.
    /// The near/far clip planes are overridden for human scale and restored by
    /// <see cref="RestoreCamera"/> on exit, because <see cref="SolarSystemCamera"/> sets its far plane
    /// once in <c>Awake</c> and would never restore it itself.
    ///
    /// <b>Azimuth reference.</b> The orbit basis is a stored tangential forward vector, re-projected onto
    /// the current tangent plane every frame (a discrete parallel transport) and rotated only by mouse
    /// input — deliberately not the character's own facing. Deriving it from the character would close a
    /// feedback loop: <see cref="SurfaceCharacter"/> already builds its movement direction from the
    /// camera's forward and then turns to face that direction, so a camera that chased the character's
    /// facing would make "hold D" spiral instead of walking a straight line.
    /// </summary>
    public class SurfaceCameraFollow : MonoBehaviour
    {
        [Header("Orbit")]
        [Tooltip("Distance from the character, metres.")]
        public float distance = 8f;

        [Tooltip("Pitch above the local horizon, degrees.")]
        public float pitch = 15f;

        [Tooltip("Yaw around the character's local vertical, degrees, relative to the azimuth " +
                 "reference established at spawn. 0 = directly behind.")]
        public float yaw = 0f;

        [Tooltip("Height above the character's centre that the camera looks at, metres.")]
        public float lookAtHeight = 0.6f;

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 1f;

        [Tooltip("Closest the camera may orbit, metres.")]
        public float minDistance = 2f;

        [Tooltip("Furthest the camera may orbit, metres.")]
        public float maxDistance = 60f;

        [Header("Clip planes")]
        [Tooltip("Near clip while in Surface mode. Kept well above the millimetre range " +
                 "SolarSystemCamera uses for heightmap inspection: the ground mesh is a 600 km-radius " +
                 "sphere, so an extreme near/far ratio would z-fight across the whole terrain.")]
        public float surfaceNearClip = 0.3f;

        [Tooltip("Far clip while in Surface mode. Horizon distance from eye height h on radius R is " +
                 "about sqrt(2Rh) — roughly 1.5 km on the home body — so this is generous.")]
        public float surfaceFarClip = 20000f;

        private Transform _character;
        private Camera _camera;
        private Vector3 _forwardReference;

        private float _savedNearClip;
        private float _savedFarClip;
        private bool _cameraSaved;

        /// <summary>Called by <see cref="SurfaceModeController"/> right after the character spawns.</summary>
        public void Initialize(Transform character)
        {
            _character = character;
            _camera = Camera.main;

            if (_camera != null)
            {
                _savedNearClip = _camera.nearClipPlane;
                _savedFarClip = _camera.farClipPlane;
                _cameraSaved = true;
                _camera.nearClipPlane = surfaceNearClip;
                _camera.farClipPlane = surfaceFarClip;
            }

            if (_character != null)
                _forwardReference = _character.forward;
        }

        /// <summary>
        /// Put the shared camera's clip planes back. <see cref="SolarSystemCamera"/> re-derives its near
        /// plane every frame but sets its far plane only in <c>Awake</c>, so without this the solar
        /// system would render into a 20 km far plane after one Surface-mode visit and every distant
        /// body would vanish.
        /// </summary>
        public void RestoreCamera()
        {
            if (_camera == null || !_cameraSaved) return;
            _camera.nearClipPlane = _savedNearClip;
            _camera.farClipPlane = _savedFarClip;
            _cameraSaved = false;
        }

        void OnDestroy()
        {
            RestoreCamera();
        }

        void LateUpdate()
        {
            if (_character == null || _camera == null) return;

            HandleInput();

            var up = _character.up;

            // Parallel-transport the azimuth reference onto the current tangent plane. Over a walk the
            // plane tilts continuously, so the projection is always a small correction rather than a jump.
            var forward = Vector3.ProjectOnPlane(_forwardReference, up);
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.ProjectOnPlane(_character.forward, up);
                if (forward.sqrMagnitude < 1e-6f)
                    return;
            }
            forward.Normalize();
            _forwardReference = forward;

            var basis = Quaternion.LookRotation(forward, up);
            var orbit = basis * Quaternion.Euler(pitch, yaw, 0f);

            var target = _character.position + up * lookAtHeight;
            _camera.transform.position = target + orbit * new Vector3(0f, 0f, -distance);
            _camera.transform.LookAt(target, up);
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            // Right-drag to orbit — the same binding SolarSystemCamera and CameraFollow use, which is
            // free here because SolarSystemCamera is disabled while Surface mode is active.
            if (mouse.rightButton.isPressed)
            {
                yaw += mouse.delta.x.ReadValue() * 0.1f * rotateSpeed;
                pitch -= mouse.delta.y.ReadValue() * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -60f, 80f);
            }

            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance -= Mathf.Sign(scroll) * zoomSpeed * (distance * 0.15f);
                distance = Mathf.Clamp(distance, minDistance, maxDistance);
            }
        }
    }
}
