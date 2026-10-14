// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.InputSystem;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Basic free-look camera: WASD to move, right-click-drag to look, scroll to adjust speed.
    /// </summary>
    public class FreeCameraController : MonoBehaviour
    {
        [Header("Movement")]
        public float moveSpeed = 5f;
        public float fastMultiplier = 3f;

        [Header("Look")]
        public float lookSensitivity = 3f;

        private float _pitch;
        private float _yaw;
        private bool _looking;

        void Start()
        {
            var euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x;
        }

        void Update()
        {
            // Right-click drag to look
            var mouse = Mouse.current;
            if (mouse == null) return;

            _looking = mouse.rightButton.isPressed;

            if (_looking)
            {
                var delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity * 0.1f;
                _pitch -= delta.y * lookSensitivity * 0.1f;
                _pitch = Mathf.Clamp(_pitch, -89f, 89f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            }

            // WASD movement
            var forward = 0f;
            var right = 0f;
            var up = 0f;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb[InputBindings.FreeCam.MoveForward].isPressed) forward += 1;
                if (kb[InputBindings.FreeCam.MoveBack].isPressed) forward -= 1;
                if (kb[InputBindings.FreeCam.MoveRight].isPressed) right += 1;
                if (kb[InputBindings.FreeCam.MoveLeft].isPressed) right -= 1;
                if (kb[InputBindings.FreeCam.MoveUp].isPressed) up += 1;
                if (kb[InputBindings.FreeCam.MoveDown].isPressed) up -= 1;
            }

            var speed = moveSpeed;
            if (kb != null && kb[InputBindings.FreeCam.FastMove].isPressed)
                speed *= fastMultiplier;

            var movement = (transform.forward * forward + transform.right * right + Vector3.up * up) * speed * Time.deltaTime;
            transform.position += movement;

            // Scroll to adjust speed
            var scroll = mouse.scroll.ReadValue();
            if (scroll.y != 0)
            {
                moveSpeed = Mathf.Clamp(moveSpeed + scroll.y * 0.5f, 0.5f, 100f);
            }
        }
    }
}
