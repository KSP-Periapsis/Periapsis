// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Periapsis.Data.Content;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// First-run path picker UI. Shows on launch when no install path is configured.
    /// Allows browse/validate/save/skip-to-demo-only.
    /// </summary>
    public class PathPickerUI : MonoBehaviour
    {
        [Header("Scene")]
        [Tooltip("Scene to load after save/skip (default: LoadingScene)")]
        public string nextSceneName = "LoadingScene";

        private ContentRootService _service;
        private string _currentPath = "";
        private InstallValidationResult _lastValidation;

        // UI references
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _pathLabel;
        private TMP_InputField _pathInput;
        private TextMeshProUGUI _statusText;
        private Button _browseButton;
        private Button _validateButton;
        private Button _saveButton;
        private Button _demoOnlyButton;
        private Button _clearButton;

        void Start()
        {
            _service = ContentRootService.Instance;
            if (_service == null)
            {
                Debug.LogError("[Periapsis] PathPickerUI requires ContentRootService in scene.");
                return;
            }

            // Skip the picker entirely when a path is already saved and still validates — no reason
            // to make the user click through "Save & Continue" again for a path that hasn't changed
            // since last session. Reconfiguring is still reachable from WorldScene's own SettingsUI
            // (Esc), which exposes the same browse/validate/save/clear controls.
            var savedPath = _service.Settings?.InstallPath;
            if (!string.IsNullOrEmpty(savedPath) && _service.ValidatePath(savedPath).IsValid)
            {
                Debug.Log($"[Periapsis] PathPickerUI: saved install path is still valid ({savedPath}) — skipping picker.");
                LoadNextScene();
                return;
            }

            BuildUI();
            RefreshFromSettings();
        }

        private void BuildUI()
        {
            // Canvas
            var canvasGo = new GameObject("PathPickerCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 1;
            canvas.sortingOrder = UiLayers.Modal;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080);
            canvasGo.GetComponent<CanvasScaler>().matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Root panel (centered)
            var panel = UiKit.Panel(canvasGo.transform, "Panel", Vector2.zero, strong: true);
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(900, 600);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset((int)UiTheme.Pad3, (int)UiTheme.Pad3, (int)UiTheme.Pad3, (int)UiTheme.Pad3);
            layout.spacing = (int)UiTheme.Pad2;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Title
            _titleText = UiKit.Label(panel.transform, "Title", "Periapsis — Reference Install", UiTheme.FontHeading, UiTheme.Text, TextAlignmentOptions.Center);
            _titleText.fontStyle = FontStyles.Bold;

            // Path label
            _pathLabel = UiKit.Label(panel.transform, "PathLabel", "Current: (none)", UiTheme.FontBody, UiTheme.TextDim, TextAlignmentOptions.Left);

            // Browse button
            _browseButton = UiKit.Button(panel.transform, "BrowseButton", "Browse...", UiTheme.ButtonHeight);
            _browseButton.onClick.AddListener(OnBrowse);

            // Path input (TMP_InputField)
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(panel.transform, false);
            var inputRect = inputGo.AddComponent<RectTransform>();
            inputRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight);
            var inputImage = inputGo.AddComponent<Image>();
            inputImage.color = UiTheme.InputBg;
            _pathInput = inputGo.AddComponent<TMP_InputField>();
            _pathInput.textComponent = CreateTextMeshPro(inputGo.transform, "", UiTheme.FontBody, FontStyles.Normal);
            _pathInput.textComponent.color = UiTheme.Text;
            _pathInput.textComponent.alignment = TextAlignmentOptions.Left;
            _pathInput.onValueChanged.AddListener(OnPathChanged);

            // Validate button
            _validateButton = UiKit.Button(panel.transform, "ValidateButton", "Validate", UiTheme.ButtonHeight);
            _validateButton.onClick.AddListener(PerformValidation);

            // Status text
            _statusText = UiKit.Label(panel.transform, "StatusText", "", UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.Left);

            // Button row
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panel.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, UiTheme.ButtonHeight);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = (int)UiTheme.Pad2;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            _saveButton = UiKit.Button(rowLayout.transform, "SaveButton", "Save & Continue", UiTheme.ButtonHeight);
            _saveButton.onClick.AddListener(OnSaveAndContinue);
            _demoOnlyButton = UiKit.Button(rowLayout.transform, "DemoOnlyButton", "Continue Demo-Only", UiTheme.ButtonHeight);
            _demoOnlyButton.onClick.AddListener(OnDemoOnly);
            _clearButton = UiKit.Button(rowLayout.transform, "ClearButton", "Clear Settings", UiTheme.ButtonHeight);
            _clearButton.onClick.AddListener(OnClear);
        }

        private void RefreshFromSettings()
        {
            if (_service.Settings == null) return;
            _currentPath = _service.Settings.InstallPath ?? "";
            _pathInput.text = _currentPath;
            _pathLabel.text = string.IsNullOrEmpty(_currentPath)
                ? "Current: (demo-only)"
                : $"Current: {_currentPath}";
            PerformValidation();
        }

        private void OnBrowse()
        {
            Debug.Log("[Periapsis] PathPickerUI: OnBrowse clicked");
            try
            {
                var path = FolderPicker.OpenFolderPanel("Select Reference Install", _currentPath);
                if (!string.IsNullOrEmpty(path))
                {
                    _pathInput.text = path;
                    _currentPath = path;
                    PerformValidation();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] OnBrowse error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void OnPathChanged(string newPath)
        {
            _currentPath = newPath;
        }

        private void PerformValidation()
        {
            Debug.Log("[Periapsis] PathPickerUI: PerformValidation called");
            if (_service == null)
            {
                Debug.LogWarning("[Periapsis] PathPickerUI: Service not initialized yet.");
                return;
            }

            try
            {
                _lastValidation = _service.ValidatePath(_currentPath);
                UpdateStatusText();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] PerformValidation error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void UpdateStatusText()
        {
            if (_lastValidation == null)
            {
                _statusText.text = "";
                return;
            }
            if (_lastValidation.IsValid)
            {
                _statusText.text = $"Valid ({_lastValidation.GameDataPath})";
                _statusText.color = UiTheme.Good;
            }
            else
            {
                _statusText.text = $"{_lastValidation.Code}: {_lastValidation.Message}";
                _statusText.color = UiTheme.Danger;
            }
        }

        private void OnSaveAndContinue()
        {
            Debug.Log("[Periapsis] PathPickerUI: OnSaveAndContinue clicked");
            if (_lastValidation == null || !_lastValidation.IsValid)
            {
                Debug.LogWarning("[Periapsis] Cannot save invalid path.");
                return;
            }
            try
            {
                var newSettings = ContentRootSettings.WithInstall(_currentPath);
                _service.SaveAndReload(newSettings);
                LoadNextScene();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] OnSaveAndContinue error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void OnDemoOnly()
        {
            Debug.Log("[Periapsis] PathPickerUI: Demo-only mode — skipping loading scene.");
            SceneManager.LoadScene("StartMenu");
        }

        private void OnClear()
        {
            Debug.Log("[Periapsis] PathPickerUI: OnClear clicked");
            _service.ClearAndReload();
            _pathInput.text = "";
            _currentPath = "";
            RefreshFromSettings();
        }

        private void LoadNextScene()
        {
            if (string.IsNullOrEmpty(nextSceneName))
            {
                Debug.LogWarning("[Periapsis] No next scene configured.");
                return;
            }
            SceneManager.LoadScene(nextSceneName);
        }

        // UI helpers
        /// <summary>Create a text input component for use in panels.</summary>
        private TextMeshProUGUI CreateTextMeshPro(Transform parent, string content, float fontSize, FontStyles style)
        {
            var go = new GameObject("TMP_Text");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(UiTheme.Pad, 0);
            rect.offsetMax = new Vector2(-UiTheme.Pad, 0);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = UiTheme.Text;
            text.alignment = TextAlignmentOptions.Left;
            return text;
        }
    }
}
