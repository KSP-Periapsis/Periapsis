using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.InputSystem;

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
        public static bool IsPaused { get; private set; }

        // UI references
        private GameObject _panel;
        private Button _returnHubButton;
        private Button _returnEditorButton;
        private Button _revertPadButton;
        private Button _saveGameButton;
        private Button _exitToMenuButton;
        private Button _exitGameButton;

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
            if (Keyboard.current != null && Keyboard.current[InputBindings.Ui.TogglePause].wasPressedThisFrame)
            {
                // The craft picker is modal and owns Escape while it is up. Both conditions are
                // required: IsOpen covers the picker's Update not having run yet this frame, and
                // EscapeConsumedFrame covers it having run and already closed itself — component
                // Update order is undefined, so either one alone leaves a race that opens settings
                // on top of the picker.
                if (CraftPickerUI.IsOpen || CraftPickerUI.EscapeConsumedFrame == Time.frameCount)
                    return;

                // The settings pane's remap flow uses Escape to cancel a rebind, so it owns the key
                // while listening and for the frame in which it swallowed the press. This is the
                // same undefined-Update-order race as the picker above, needing the same two
                // conditions: IsListeningForBinding covers the pane's Update not having run yet
                // this frame, EscapeConsumedFrame covers it having run and already cancelled.
                if (SettingsPaneUI.IsListeningForBinding
                    || SettingsPaneUI.EscapeConsumedFrame == Time.frameCount)
                    return;

                // Manoeuvre node / Δv drag cancel owns Escape for the frame it fires.
                // Two conditions, same race coverage as the craft picker above:
                // IsAnyDragActive covers ManoeuvreNodeInteraction.Update() not having
                // run yet this frame; EscapeConsumedFrame covers it having run and
                // already cancelled the drag.
                if (ManoeuvreNodeInteraction.IsAnyDragActive
                    || ManoeuvreNodeInteraction.EscapeConsumedFrame == Time.frameCount)
                    return;

                Toggle();
            }
        }

        public void Toggle()
        {
            _isVisible = !_isVisible;
            IsPaused = _isVisible;
            _panel.SetActive(_isVisible);
            if (_isVisible)
                RefreshFromSettings();
        }

        void OnDestroy()
        {
            // Scene exits from the menu destroy this component while open; never leave the next
            // scene's sim frozen.
            IsPaused = false;
        }

        private void BuildUI()
        {
            // Canvas
            var canvasGo = new GameObject("SettingsCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            canvasGo.AddComponent<GraphicRaycaster>();

            // Panel (centered) — compact, only pause-menu controls
            _panel = CreatePanel(canvasGo.transform, "SettingsPanel", new Vector2(320, 0));
            var layout = _panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 12, 12);
            layout.spacing = 6;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            // Let the panel shrink-wrap its content height
            var fitter = _panel.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Title
            CreateText(layout.transform, "Title", "Menu", 20, FontStyles.Bold);

            // Flight exits (plan 022d, revised): return keeps the vessels; revert ends them.
            _returnHubButton = CreateButton(layout.transform, "ReturnHubButton", "Return to Space Center");
            _returnHubButton.onClick.AddListener(OnReturnToSpaceCenter);
            _returnEditorButton = CreateButton(layout.transform, "ReturnEditorButton", "Revert to VAB");
            _returnEditorButton.onClick.AddListener(OnReturnToAssemblyBuilding);
            _revertPadButton = CreateButton(layout.transform, "RevertPadButton", "Revert to pad");
            _revertPadButton.onClick.AddListener(OnRevertToPad);

            // Save game
            _saveGameButton = CreateButton(layout.transform, "SaveGameButton", "Save Game");
            _saveGameButton.onClick.AddListener(OnSaveGame);

            // Scene exits
            _exitToMenuButton = CreateButton(layout.transform, "ExitToMenuButton", "Exit to Main Menu");
            _exitToMenuButton.onClick.AddListener(OnExitToMainMenu);
            _exitGameButton = CreateButton(layout.transform, "ExitGameButton", "Exit Game");
            _exitGameButton.onClick.AddListener(OnExitGame);

            // Quit confirmation overlay (hidden initially)
            BuildQuitConfirmPanel(canvasGo.transform);

            // Close button row
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(layout.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 32);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 10;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            var closeButton = CreateButton(rowLayout.transform, "CloseButton", "Close");
            closeButton.onClick.AddListener(() => Toggle());
        }

        private void RefreshFromSettings()
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var inFlight = host != null && WorldState.CurrentMode == WorldMode.Flight;
            if (_returnHubButton != null)
                _returnHubButton.gameObject.SetActive(inFlight);
            if (_returnEditorButton != null)
                _returnEditorButton.gameObject.SetActive(inFlight);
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

        private void OnReturnToAssemblyBuilding()
        {
            // Was hardcoded to VesselEditorVAB regardless of which building this flight actually
            // launched from — a craft launched out of the SPH landed back in the VAB. See
            // WorldState.LastLaunchSite (added for the same reason RevertToPad needed it).
            var scene = WorldState.LastLaunchSite == LaunchSite.Runway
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

            try
            {
                var session = host.Session;
                if (session == null)
                {
                    Debug.LogError("[Periapsis] Session not available for saving.");
                    return;
                }

                var world = session.World;
                if (world == null)
                {
                    Debug.LogError("[Periapsis] World not available for saving.");
                    return;
                }

                // Auto-create a slot when the player reached flight without going through the
                // start menu (e.g. editor handoff or playing the scene directly in the Editor).
                var slot = WorldState.ActiveSaveSlot;
                if (slot == null)
                {
                    Debug.Log("[Periapsis] No active save slot — creating default.");
                    slot = GameSaveService.CreateSlot(
                        "Quick Save",
                        world.UniversalTime,
                        world.Vessels.Count,
                        WorldState.CurrentMode.ToString());
                    WorldState.ActiveSaveSlot = slot;
                }

                // Live flight state (orbit, attitude, throttle, manoeuvre plan) lives on the session;
                // put it on the vessel record so it is saved (051).
                session.PrepareWorldForSave();
                var saveText = world.ToFlightSaveText();
                GameSaveService.WritePersistentSave(slot, saveText);

                // The camera pose goes beside the save, so a resume frames the craft as it was (051).
                var solarCam = host.GetComponent<SolarSystemCamera>();
                if (solarCam != null)
                {
                    GameSaveService.WriteCameraState(slot, new GameSaveService.CameraState
                    {
                        OrbitMetres = solarCam.orbitMetres,
                        Pitch = solarCam.pitch,
                        Yaw = solarCam.yaw,
                    });
                }

                var meta = new Periapsis.Sim.Save.GameSave(
                    slot.DisplayName,
                    world.UniversalTime,
                    world.Vessels.Count,
                    WorldState.CurrentMode.ToString());
                GameSaveService.UpdateSlotMetadata(slot, meta);

                Debug.Log($"[Periapsis] Game saved to slot '{slot.DisplayName}'");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] OnSaveGame error: {ex.Message}\n{ex.StackTrace}");
            }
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
                WorldState.ActiveSaveSlot = null;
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
            _quitConfirmPanel = new GameObject("QuitConfirmPanel");
            _quitConfirmPanel.transform.SetParent(canvasTransform, false);
            var panelRect = _quitConfirmPanel.AddComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(300, 130);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _quitConfirmPanel.AddComponent<Image>();
            panelImage.color = new Color(0.18f, 0.18f, 0.18f, 0.98f);

            var panelLayout = _quitConfirmPanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(14, 14, 14, 14);
            panelLayout.spacing = 8;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;

            var promptText = CreateText(
                panelLayout.transform, "PromptText", "Save before exiting?", 14, FontStyles.Normal);
            promptText.alignment = TextAlignmentOptions.Center;

            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panelLayout.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 32);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;

            var saveExitBtn = CreateButton(rowLayout.transform, "SaveExitButton", "Save & Exit");
            saveExitBtn.onClick.AddListener(OnQuitSaveAndExit);

            var dontSaveBtn = CreateButton(rowLayout.transform, "DontSaveButton", "Don't Save");
            dontSaveBtn.onClick.AddListener(OnQuitExitWithoutSaving);

            var cancelBtn = CreateButton(rowLayout.transform, "CancelButton", "Cancel");
            cancelBtn.onClick.AddListener(OnQuitCancel);

            _quitConfirmPanel.SetActive(false);
        }

        // UI helpers
        private GameObject CreatePanel(Transform parent, string name, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = size;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = new Color(0.15f, 0.15f, 0.15f, 0.95f);
            img.raycastTarget = false;
            return go;
        }

        private TextMeshProUGUI CreateText(Transform parent, string name, string content, float fontSize, FontStyles style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0, fontSize + 10);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }

        private static Sprite _defaultButtonSprite;

        private static Sprite DefaultButtonSprite
        {
            get
            {
                if (_defaultButtonSprite == null)
                {
                    var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                    var colors = new Color[16];
                    for (int i = 0; i < 16; i++) colors[i] = Color.white;
                    tex.SetPixels(colors);
                    tex.Apply();
                    _defaultButtonSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
                }
                return _defaultButtonSprite;
            }
        }

        private Button CreateButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var layout = go.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1;
            layout.flexibleHeight = 1;
            layout.minHeight = 35;
            var img = go.AddComponent<Image>();
            img.sprite = DefaultButtonSprite;
            img.color = new Color(0.3f, 0.3f, 0.3f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            var text = CreateText(go.transform, "Text", label, 14, FontStyles.Normal);
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;

            return btn;
        }
    }
}
