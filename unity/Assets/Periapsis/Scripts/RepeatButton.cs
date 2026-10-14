// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// A button that fires an event when pressed, and continues to fire at intervals while held.
    /// Initial delay before repeat starts, then fires at a fixed interval.
    /// </summary>
    public class RepeatButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [Tooltip("Delay before repeat starts (seconds)")]
        public float initialDelay = 0.15f;

        [Tooltip("Interval between repeats after initial delay (seconds)")]
        public float repeatInterval = 0.05f;

        public UnityEvent onRepeat = new UnityEvent();

        private bool _isPressed;
        private float _nextRepeatTime;
        private bool _initialDelayPassed;

        void Update()
        {
            if (!_isPressed) return;

            if (Time.unscaledTime >= _nextRepeatTime)
            {
                onRepeat?.Invoke();
                _nextRepeatTime = Time.unscaledTime + (_initialDelayPassed ? repeatInterval : initialDelay);
                _initialDelayPassed = true;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPressed = true;
            _initialDelayPassed = false;
            _nextRepeatTime = Time.unscaledTime + initialDelay;
            onRepeat?.Invoke(); // Fire immediately on press
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
        }
    }
}
