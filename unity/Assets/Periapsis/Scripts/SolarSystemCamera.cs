using UnityEngine;
using UnityEngine.InputSystem;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Free-flying solar system camera with body focus selection.
    /// Orbits around a focused body, with adaptive speed based on distance.
    /// Exposes <see cref="CameraOriginInertial"/> for the presentation adapter.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class SolarSystemCamera : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        [Header("Orbit")]
        [Tooltip("Distance from focus body (in display units).")]
        public float distance = 200f;

        [Tooltip("Pitch angle (degrees).")]
        public float pitch = 20f;

        [Tooltip("Yaw angle (degrees).")]
        public float yaw = 0f;

        [Header("Focus")]
        [Tooltip("Body id to focus on. -1 = follow primary vessel (default camera behaviour).")]
        public int focusBodyId = -1;

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 50f;
        public float moveSpeed = 0.5f;

        /// <summary>Camera origin in sim inertial space. Read by DemoFreePlayHost each frame.</summary>
        public Vec3 CameraOriginInertial { get; private set; }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;

            HandleInput();
            UpdateOrigin();
            ApplyTransform();
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse == null) return;

            // Right-click drag to orbit.
            if (mouse.rightButton.isPressed)
            {
                yaw += mouse.delta.x.ReadValue() * 0.1f * rotateSpeed;
                pitch -= mouse.delta.y.ReadValue() * 0.1f * rotateSpeed;
                pitch = Mathf.Clamp(pitch, -85f, 85f);
            }

            // Scroll to zoom (proportional to distance).
            var scroll = mouse.scroll.y.ReadValue();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance -= scroll * 0.01f * zoomSpeed * Mathf.Max(1f, distance * 0.01f);
                distance = Mathf.Clamp(distance, 0.5f, 1e6f);
            }

            // Number keys to switch focus body.
            if (keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) focusBodyId = 1;
                if (keyboard.digit2Key.wasPressedThisFrame) focusBodyId = 2;
                if (keyboard.digit3Key.wasPressedThisFrame) focusBodyId = 3;
                if (keyboard.digit0Key.wasPressedThisFrame) focusBodyId = -1;
            }
        }

        private void UpdateOrigin()
        {
            var world = _host.Session.World;

            if (focusBodyId >= 0 && world.BodyPositions.TryGetValue(focusBodyId, out var bodyPos))
            {
                CameraOriginInertial = bodyPos;
            }
            else
            {
                // Follow primary vessel (default).
                CameraOriginInertial = SimPresentationAdapter.ResolvePrimaryVesselOrigin(world);
            }
        }

        private void ApplyTransform()
        {
            // Position camera in Unity world relative to the origin.
            // The origin is at the sim inertial position; Unity renders camera-local.
            // So the camera sits at a local offset from the origin.
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var localOffset = rot * new Vector3(0f, 0f, -distance);

            // Place the camera GameObject at the local offset (since origin maps to Unity world origin
            // after the sim→Unity projection subtracts it).
            transform.localPosition = localOffset;
            transform.LookAt(Vector3.zero);
        }
    }
}
