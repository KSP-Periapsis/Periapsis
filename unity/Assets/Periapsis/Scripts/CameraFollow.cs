// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.InputSystem;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Simple orbit camera that stays behind the primary vessel (camera-local origin).
    /// Looks at the origin where the primary vessel sits.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        [Header("Orbit")]
        public float distance = 50f;
        public float pitch = 15f;
        public float yaw = 0f;

        [Header("Input")]
        public float rotateSpeed = 3f;
        public float zoomSpeed = 1000f;

        void LateUpdate()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                // Mouse drag to orbit.
                if (mouse.rightButton.isPressed)
                {
                    yaw += mouse.delta.x.ReadValue() * 0.01f * rotateSpeed;
                    pitch -= mouse.delta.y.ReadValue() * 0.01f * rotateSpeed;
                    pitch = Mathf.Clamp(pitch, -80f, 80f);
                }

                // Scroll to zoom (proportional to distance for consistent feel).
                distance -= mouse.scroll.y.ReadValue() * 0.01f * zoomSpeed * (distance / 50f);
                distance = Mathf.Clamp(distance, 0.1f, 5000f);
            }

            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var offset = rot * new Vector3(0f, 0f, -distance);
            transform.position = offset;
            transform.LookAt(Vector3.zero);
        }
    }
}
