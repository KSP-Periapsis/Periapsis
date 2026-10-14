// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Single gate between UI and world input.
    /// Every system that needs to know "is the pointer over UI?" or "did something
    /// already consume Escape?" asks here instead of rolling its own flag.
    /// </summary>
    public static class UiInput
    {
        private static int _escapeConsumedFrame = -1;

        /// <summary>
        /// Turn off uGUI keyboard navigation in every scene. The Input System UI module maps WASD
        /// and the arrows to Navigate, so after clicking a catalogue row the editor's WASD part
        /// rotation also walked the selection through the menu. No screen uses keyboard
        /// navigation; mouse clicks are unaffected.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void DisableKeyboardNavigation()
        {
            DisableNavigationOnCurrent();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) =>
            DisableNavigationOnCurrent();

        private static void DisableNavigationOnCurrent()
        {
            foreach (var es in Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
                es.sendNavigationEvents = false;
        }
        private static readonly System.Collections.Generic.List<RaycastResult> _hits =
            new System.Collections.Generic.List<RaycastResult>();

        /// <summary>
        /// True when the pointer is over any uGUI element that raycasts,
        /// or over a known IMGUI rect (during the migration only — will be empty
        /// once every surface is uGUI).
        /// </summary>
        public static bool PointerOverUi
        {
            get
            {
                // Not IsPointerOverGameObject(): with the Input System it often stays true
                // after a UI click and swallows the next world click (see PlacementController).
                // A fresh raycast at the current pointer position has no such latch.
                var es = EventSystem.current;
                var mouse = Mouse.current;
                if (es == null || mouse == null)
                    return false;
                var eventData = new PointerEventData(es) { position = mouse.position.ReadValue() };
                _hits.Clear();
                es.RaycastAll(eventData, _hits);
                return _hits.Count > 0;
            }
        }

        /// <summary>
        /// True when a world click (left or right) should be processed.
        /// False when the pointer is over UI — prevents picking a part through a button,
        /// starting a camera drag on a panel, etc.
        /// </summary>
        public static bool WorldClickAllowed() => !PointerOverUi;

        /// <summary>
        /// True on the frame Escape was pressed and not yet consumed.
        /// Only <c>SettingsUI</c> (the pause menu) should read this.
        /// </summary>
        public static bool EscapePressedThisFrame
        {
            get
            {
                if (_escapeConsumedFrame == Time.frameCount)
                    return false;
                // The pause key is rebindable (InputBindings "ui.toggle_pause", Escape by default).
                var keyboard = Keyboard.current;
                var key = InputBindings.Ui.TogglePause;
                return keyboard != null && key != Key.None && keyboard[key].wasPressedThisFrame;
            }
        }

        /// <summary>
        /// Mark Escape as consumed this frame so <c>SettingsUI</c> will not also act on it.
        /// Used by the manoeuvre-node drag cancel and the settings-pane key-rebind listen.
        /// </summary>
        public static void ConsumeEscape()
        {
            _escapeConsumedFrame = Time.frameCount;
        }
    }
}
