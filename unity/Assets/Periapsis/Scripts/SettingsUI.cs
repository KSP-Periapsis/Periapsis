// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.InputSystem;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// In-game pause menu overlay. Accessible from WorldScene via ESC.
    /// Provides flight exits, save game, exit-to-menu, and exit-game.
    /// Install-path configuration lives elsewhere (separate panel, not in-flight).
    /// </summary>
    public class SettingsUI : MonoBehaviour
    {
        private bool _isVisible;

        /// <summary>
        /// True while the pause menu is open. <see cref="DemoFreePlayHost"/> stops stepping the sim
        /// (and ignores flight input) while this holds, so the HUD holds still for reading.
        /// </summary>
        public static bool IsPaused => _menuOpen || FlightReportUI.IsOpen;

        // Plan 234: the flight-end report pauses the sim the same way; either one open holds the step.
        private static bool _menuOpen;

        // UI references
        private GameObject _panel;
        private Button _returnHubButton;
        private Button _returnEditorButton;
        private Button _revertPadButton;
        private Button _saveGameButton;
        private Button _exitToMenuButton;
        private Button _exitGameButton;

        // Debug section (plan 056)
        private GameObject _debugGroup;
        private Button _spawnDockingPairButton;
        private Button _toggleComMarkersButton;

        // Quit confirmation panel
        private GameObject _quitConfirmPanel;
        // 0 = none, 1 = exit to menu, 2 = exit game
        private int _pendingExitAction;

        void Start()
        {
            BuildUI();
            _panel.SetActive(false);
            RefreshFromSettings();
        }

        void Update()
        {
            // Manoeuvre node / Δv drag cancel owns Escape for the frame it fires.
            if (ManoeuvreNodeInteraction.IsAnyDragActive)
            {
                if (UiInput.EscapePressedThisFrame)
                {
                    UiInput.ConsumeEscape();
                    ManoeuvreNodeInteraction.ConsumeEscape();
                }
                return;
            }

            // The settings pane's remap flow uses Escape to cancel a rebind.
            if (SettingsPaneUI.IsListeningForBinding)
            {
                if (UiInput.EscapePressedThisFrame)
                    UiInput.ConsumeEscape();
                return;
            }

            if (UiInput.EscapePressedThisFrame)
                Toggle();
        }

        public void Toggle()
        {
            _isVisible = !_isVisible;
            _menuOpen = _isVisible;
            _panel.SetActive(_isVisible);
            if (_isVisible)
                RefreshFromSettings();
        }

        void OnDestroy()
        {
            // Scene exits from the menu destroy this component while open; never leave the next
            // scene's sim frozen.
            _menuOpen = false;
        }

        /// <summary>Pause-menu width in canvas units. [H] our choice.</summary>
        public const float MenuWidth = 360f;

        /// <summary>Quit-confirm dialog width in canvas units. [H] our choice.</summary>
        public const float QuitConfirmWidth = 480f;

        private void BuildUI()
        {
            var canvasGo = UiKit.Canvas("SettingsCanvas", UiLayers.PauseMenu);
            _panel = UiKit.Dialog(canvasGo.transform, "SettingsPanel", "Menu", MenuWidth, out var content);
            // Part-window style: flat rows, tight column.
            var column = content.GetComponent<VerticalLayoutGroup>();
            column.spacing = 2f;
            column.padding = new RectOffset((int)UiTheme.Pad, (int)UiTheme.Pad, (int)UiTheme.Pad, (int)UiTheme.Pad);

            // Flight exits (plan 022d, revised): return keeps the vessels; revert ends them.
            _returnHubButton = UiKit.MenuItem(content, "ReturnHubButton", "Return to Space Center");
            _returnHubButton.onClick.AddListener(OnReturnToSpaceCenter);
            _returnEditorButton = UiKit.MenuItem(content, "ReturnEditorButton", "Revert to VAB");
            _returnEditorButton.onClick.AddListener(OnReturnToAssemblyBuilding);
            _revertPadButton = UiKit.MenuItem(content, "RevertPadButton", "Revert to pad");
            _revertPadButton.onClick.AddListener(OnRevertToPad);

            _saveGameButton = UiKit.MenuItem(content, "SaveGameButton", "Save Game");
            _saveGameButton.onClick.AddListener(OnSaveGame);

            // Debug section (plan 056): developer fixtures moved off F-keys into the Esc menu.
            var debug = UiKit.Column(content, "DebugGroup", 0f, 2f);
            _debugGroup = debug.gameObject;
            UiKit.Divider(debug);
            var debugLabel = UiKit.Label(debug, "DebugLabel", "Debug", UiTheme.FontSmall, UiTheme.TextDim,
                TextAlignmentOptions.MidlineLeft);
            debugLabel.margin = new Vector4(UiTheme.Pad2, UiTheme.Pad / 2f, UiTheme.Pad2, 0f);
            _spawnDockingPairButton = UiKit.MenuItem(debug, "SpawnDockingPairButton", "Spawn docking pair");
            _spawnDockingPairButton.onClick.AddListener(OnSpawnDockingPair);
            _toggleComMarkersButton = UiKit.MenuItem(debug, "ToggleComMarkersButton", "Toggle CoM markers");
            _toggleComMarkersButton.onClick.AddListener(OnToggleComMarkers);

            UiKit.Divider(content);
            _exitToMenuButton = UiKit.MenuItem(content, "ExitToMenuButton", "Exit to Main Menu");
            _exitToMenuButton.onClick.AddListener(OnExitToMainMenu);
            _exitGameButton = UiKit.MenuItem(content, "ExitGameButton", "Exit Game");
            _exitGameButton.onClick.AddListener(OnExitGame);

            UiKit.MenuItem(content, "CloseButton", "Close").onClick.AddListener(() => Toggle());

            // Quit confirmation overlay (hidden initially), drawn after the menu so it is on top.
            BuildQuitConfirmPanel(canvasGo.transform);
        }

        private void RefreshFromSettings()
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var inFlight = host != null && WorldState.CurrentMode == WorldMode.Flight;
            if (_returnHubButton != null)
                _returnHubButton.gameObject.SetActive(inFlight);
            if (_returnEditorButton != null)
            {
                _returnEditorButton.gameObject.SetActive(inFlight);
                // Name the building this vessel launched from (saved with it, so a loaded rover
                // from the runway says SPH); was a fixed "Revert to VAB".
                var site = host != null ? host.CurrentLaunchSite : WorldState.LastLaunchSite;
                var label = _returnEditorButton.GetComponentInChildren<TMP_Text>();
                if (label != null)
                    label.text = site == LaunchSite.Runway ? "Revert to SPH" : "Revert to VAB";
            }
            if (_revertPadButton != null)
            {
                var site = host != null ? host.CurrentLaunchSite : WorldState.LastLaunchSite;
                var label = _revertPadButton.GetComponentInChildren<TMP_Text>();
                if (label != null)
                    label.text = site == LaunchSite.Runway ? "Revert to runway" : "Revert to pad";
            }
            if (_revertPadButton != null)
                _revertPadButton.gameObject.SetActive(inFlight);
            if (_saveGameButton != null)
            {
                // Save is available whenever a host exists — the world with active vessels
                // persists in both Flight and SpaceCentre modes, so saving from either is valid.
                var hasWorld = host != null;
                _saveGameButton.gameObject.SetActive(hasWorld);
                _saveGameButton.interactable = hasWorld;
            }
            // Debug section: flight only (plan 056).
            if (_debugGroup != null)
                _debugGroup.SetActive(inFlight);
            // Exit buttons are always visible — the player must never be trapped
            // in a scene with no way out, regardless of world mode.
            if (_exitToMenuButton != null)
                _exitToMenuButton.gameObject.SetActive(true);
            if (_exitGameButton != null)
                _exitGameButton.gameObject.SetActive(true);
        }

        private void OnReturnToSpaceCenter()
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null)
                return;
            host.ReturnToHubKeepingFlight();
            if (_isVisible)
                Toggle();
        }

        private void OnReturnToAssemblyBuilding() => RevertToAssemblyBuilding();

        /// <summary>Load the building this flight launched from (the pause menu's and the flight report's button).</summary>
        public static void RevertToAssemblyBuilding()
        {
            // Was hardcoded to VesselEditorVAB regardless of which building this flight actually
            // launched from — a craft launched out of the SPH landed back in the VAB. See
            // WorldState.LastLaunchSite (added for the same reason RevertToPad needed it).
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var site = host != null ? host.CurrentLaunchSite : WorldState.LastLaunchSite;
            var scene = site == LaunchSite.Runway
                ? "VesselEditorSPH"
                : "VesselEditorVAB";
            Debug.Log($"[Periapsis] Revert to {(scene == "VesselEditorSPH" ? "SPH" : "VAB")} "
                     + "(loads last autosave)");
            SceneManager.LoadScene(scene);
        }

        private void OnRevertToPad()
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null)
                return;
            host.RevertToPad();
            if (_isVisible)
                Toggle();
        }

        private void OnSaveGame()
        {
            Debug.Log("[Periapsis] SettingsUI: OnSaveGame clicked");
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null)
            {
                Debug.LogWarning("[Periapsis] DemoFreePlayHost not found — cannot save.");
                return;
            }

            var folder = GameSaveService.GetGameFolder();
            var slug = WorldState.ActiveGameSlug;
            if (slug == null)
            {
                Debug.Log("[Periapsis] No active game — creating default.");
                slug = folder.CreateGame("Flight save");
                WorldState.ActiveGameSlug = slug;
            }

            // Named save point (not "persistent" — that is the autosave slot).
            // Use a timestamp to avoid collisions when two saves happen in the same game-second.
            var saveName = "save-" + System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");

            var error = GameSaveService.SaveToSlot(slug, saveName, host);
            if (error != null)
                Debug.LogError($"[Periapsis] OnSaveGame error: {error}");
            else
                Debug.Log($"[Periapsis] Game saved to '{slug}/{saveName}'");
        }

        private void OnSpawnDockingPair()
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host != null)
                host.SpawnOrbitalDockingPair();
        }

        private void OnToggleComMarkers()
        {
            var renderer = FindFirstObjectByType<PartVesselRenderer>();
            if (renderer != null)
                renderer.ToggleDebugMarkers();
        }

        private void OnExitToMainMenu()
        {
            Debug.Log("[Periapsis] SettingsUI: Exit to Main Menu — prompting save");
            _pendingExitAction = 1;
            _quitConfirmPanel.SetActive(true);
        }

        private void OnExitGame()
        {
            Debug.Log("[Periapsis] SettingsUI: Exit Game — prompting save");
            _pendingExitAction = 2;
            _quitConfirmPanel.SetActive(true);
        }

        private void OnQuitSaveAndExit()
        {
            _quitConfirmPanel.SetActive(false);
            OnSaveGame();
            PerformPendingExit();
        }

        private void OnQuitExitWithoutSaving()
        {
            _quitConfirmPanel.SetActive(false);
            PerformPendingExit();
        }

        private void OnQuitCancel()
        {
            _quitConfirmPanel.SetActive(false);
            _pendingExitAction = 0;
        }

        private void PerformPendingExit()
        {
            var action = _pendingExitAction;
            _pendingExitAction = 0;
            if (_isVisible)
                Toggle();

            if (action == 1)
            {
                Debug.Log("[Periapsis] SettingsUI: Exiting to Main Menu");
                WorldState.ActiveGameSlug = null;
                WorldState.ActiveSavePointName = null;
                EditorLaunchHandoff.RequestSpaceCenter();
                SceneManager.LoadScene("StartMenu");
            }
            else if (action == 2)
            {
                Debug.Log("[Periapsis] SettingsUI: Exiting Game");
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void BuildQuitConfirmPanel(Transform canvasTransform)
        {
            _quitConfirmPanel = UiKit.Dialog(canvasTransform, "QuitConfirmPanel", "Exit", QuitConfirmWidth,
                out var content);
            UiKit.Label(content, "PromptText", "Save before exiting?", UiTheme.FontBody, UiTheme.Text,
                TextAlignmentOptions.Center);

            var row = UiKit.ButtonRow(content);
            UiKit.Button(row, "SaveExitButton", "Save & Exit").onClick.AddListener(OnQuitSaveAndExit);
            var dontSave = UiKit.Button(row, "DontSaveButton", "Don't Save");
            UiKit.Danger(dontSave);
            dontSave.onClick.AddListener(OnQuitExitWithoutSaving);
            UiKit.Button(row, "CancelButton", "Cancel").onClick.AddListener(OnQuitCancel);

            _quitConfirmPanel.SetActive(false);
        }

    }
}
