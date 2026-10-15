// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
#pragma warning disable CS8632
using UnityEngine;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Short-lived on-screen message for flight events (quicksave, quickload, etc.).
    /// Shows text near the top-left of the screen for about two seconds, then fades out.
    /// Singleton, created on first use and kept across scene loads (DontDestroyOnLoad) so a
    /// message queued before a reload (quickload) shows in the new scene.
    /// Renders through UiToasts with key "message".
    /// </summary>
    public class FlightMessage : MonoBehaviour
    {
        private static FlightMessage _instance;

        /// <summary>
        /// Message text to show as soon as the new scene's FlightMessage instance is ready.
        /// Set before a scene reload (e.g. quickload) so the message survives the transition —
        /// the old scene's GameObject is destroyed, but this static field persists.
        /// </summary>
        private static string _pendingMessage;

        private const float DisplayDuration = (float)HudText.MessageSeconds;

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void Update()
        {
            // Wait for the post-load hitch to pass so the timer is not spent on one long frame.
            if (_pendingMessage != null && Time.unscaledDeltaTime < 0.1f)
            {
                var msg = _pendingMessage;
                _pendingMessage = null;
                Show(msg);
            }
        }

        /// <summary>
        /// Show a message for about two seconds, then fade it out.
        /// </summary>
        public static void Show(string message)
        {
            GetOrCreateInstance();
            UiToasts.Show("message", message, Color.white, DisplayDuration);
        }

        /// <summary>
        /// Schedule a message to appear as soon as the new scene's FlightMessage is ready.
        /// Use this before a scene reload (e.g. quickload) — the instance is
        /// DontDestroyOnLoad, so it carries the message across and shows it once frames settle.
        /// </summary>
        public static void ShowAfterSceneLoad(string message)
        {
            _pendingMessage = message;
            GetOrCreateInstance(); // DontDestroyOnLoad, so it survives the reload and shows the message
        }

        private static FlightMessage GetOrCreateInstance()
        {
            if (_instance != null)
                return _instance;

            _instance = FindFirstObjectByType<FlightMessage>();
            if (_instance != null)
                return _instance;

            var go = new GameObject("FlightMessage");
            _instance = go.AddComponent<FlightMessage>();
            // Awake sets _instance and calls DontDestroyOnLoad.
            return _instance;
        }
    }
}
