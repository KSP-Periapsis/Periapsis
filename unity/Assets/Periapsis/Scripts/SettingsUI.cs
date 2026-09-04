using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.InputSystem;
using Periapsis.Data.Content;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// In-game settings overlay (pause menu). Accessible from WorldScene via ESC or button.
    /// Provides install path config: browse, validate, save, clear, demo-only fallback.
    /// Also displays cache statistics and provides cache clear functionality.
    /// </summary>
    public class SettingsUI : MonoBehaviour
    {
        private ContentRootService _service;
        private CacheManager _cacheManager;
        private string _currentPath = "";
        private InstallValidationResult _lastValidation;
        private bool _isVisible;

        // UI references
        private GameObject _panel;
        private TextMeshProUGUI _pathLabel;
        private TMP_InputField _pathInput;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _cacheStatsText;
        private Button _returnHubButton;
        private Button _returnEditorButton;
        private Button _revertPadButton;

        void Start()
        {
            _service = ContentRootService.Instance;
            if (_service == null)
            {
                Debug.LogWarning("[Periapsis] SettingsUI requires ContentRootService in scene.");
                return;
            }

            _cacheManager = _service.CacheManager;

            BuildUI();
            _panel.SetActive(false);
            RefreshFromSettings();
        }

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current[Key.Escape].wasPressedThisFrame)
            {
                // The craft picker is modal and owns Escape while it is up. Both conditions are
                // required: IsOpen covers the picker's Update not having run yet this frame, and
                // EscapeConsumedFrame covers it having run and already closed itself — component
                // Update order is undefined, so either one alone leaves a race that opens settings
                // on top of the picker.
                if (CraftPickerUI.IsOpen || CraftPickerUI.EscapeConsumedFrame == Time.frameCount)
                    return;

                Toggle();
            }
        }

        public void Toggle()
        {
            _isVisible = !_isVisible;
            _panel.SetActive(_isVisible);
            if (_isVisible)
                RefreshFromSettings();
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

            // Panel (centered)
            _panel = CreatePanel(canvasGo.transform, "SettingsPanel", new Vector2(600, 560));
            var layout = _panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 10;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Title
            var titleText = CreateText(layout.transform, "Title", "Settings - Reference Install", 24, FontStyles.Bold);

            // Path label
            _pathLabel = CreateText(layout.transform, "PathLabel", "Current: (none)", 14, FontStyles.Normal);
            _pathLabel.color = Color.gray;

            // Browse button
            var browseButton = CreateButton(layout.transform, "BrowseButton", "Browse...");
            browseButton.onClick.AddListener(OnBrowse);

            // Path input (TMP_InputField)
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(layout.transform, false);
            var inputRect = inputGo.AddComponent<RectTransform>();
            inputRect.sizeDelta = new Vector2(0, 30);
            var inputImage = inputGo.AddComponent<Image>();
            inputImage.color = new Color(0.2f, 0.2f, 0.2f);
            _pathInput = inputGo.AddComponent<TMP_InputField>();
            _pathInput.textComponent = CreateTextMeshPro(inputGo.transform, "", 14, FontStyles.Normal);
            _pathInput.textComponent.color = Color.white;
            _pathInput.textComponent.alignment = TextAlignmentOptions.Left;
            _pathInput.onValueChanged.AddListener(OnPathChanged);

            // Validate button
            var validateButton = CreateButton(layout.transform, "ValidateButton", "Validate");
            validateButton.onClick.AddListener(PerformValidation);

            // Status text
            _statusText = CreateText(layout.transform, "StatusText", "", 14, FontStyles.Normal);
            _statusText.alignment = TextAlignmentOptions.Left;

            // Cache section title
            var cacheTitle = CreateText(layout.transform, "CacheTitle", "Derived Cache", 18, FontStyles.Bold);
            cacheTitle.alignment = TextAlignmentOptions.Left;

            // Cache statistics text
            _cacheStatsText = CreateText(layout.transform, "CacheStatsText", "Cache: (not initialized)", 14, FontStyles.Normal);
            _cacheStatsText.alignment = TextAlignmentOptions.Left;
            _cacheStatsText.color = Color.gray;

            // Flight exits (plan 022d, revised): return keeps the vessels; revert ends them.
            _returnHubButton = CreateButton(layout.transform, "ReturnHubButton", "Return to Space Center");
            _returnHubButton.onClick.AddListener(OnReturnToSpaceCenter);
            _returnEditorButton = CreateButton(layout.transform, "ReturnEditorButton", "Revert to VAB");
            _returnEditorButton.onClick.AddListener(OnReturnToAssemblyBuilding);
            _revertPadButton = CreateButton(layout.transform, "RevertPadButton", "Revert to pad");
            _revertPadButton.onClick.AddListener(OnRevertToPad);

            // Button row
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(layout.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 40);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 10;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            var saveButton = CreateButton(rowLayout.transform, "SaveButton", "Save");
            saveButton.onClick.AddListener(OnSave);
            var clearButton = CreateButton(rowLayout.transform, "ClearButton", "Clear");
            clearButton.onClick.AddListener(OnClear);
            var clearCacheButton = CreateButton(rowLayout.transform, "ClearCacheButton", "Clear Cache");
            clearCacheButton.onClick.AddListener(OnClearCache);
            var closeButton = CreateButton(rowLayout.transform, "CloseButton", "Close");
            closeButton.onClick.AddListener(() => Toggle());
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
            UpdateCacheStats();
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var inFlight = host != null && WorldState.CurrentMode == WorldMode.Flight;
            if (_returnHubButton != null)
                _returnHubButton.gameObject.SetActive(inFlight);
            if (_returnEditorButton != null)
                _returnEditorButton.gameObject.SetActive(inFlight);
            if (_revertPadButton != null)
                _revertPadButton.gameObject.SetActive(inFlight);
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
            Debug.Log("[Periapsis] Revert to VAB (loads last autosave)");
            SceneManager.LoadScene("VesselEditor");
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

        private void UpdateCacheStats()
        {
            if (_cacheManager == null)
            {
                _cacheStatsText.text = "Cache: (not initialized)";
                return;
            }

            var stats = _cacheManager.GetStatistics();
            _cacheStatsText.text = $"Cache: {stats.MeshCount} meshes, {stats.TextureCount} textures ({stats.TotalSizeMB:F1} MB)";
        }

        private void OnBrowse()
        {
            Debug.Log("[Periapsis] SettingsUI: OnBrowse clicked");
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
            Debug.Log("[Periapsis] SettingsUI: PerformValidation called");
            if (_service == null)
            {
                Debug.LogWarning("[Periapsis] SettingsUI: Service not initialized yet.");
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
                _statusText.color = Color.green;
            }
            else
            {
                _statusText.text = $"{_lastValidation.Code}: {_lastValidation.Message}";
                _statusText.color = Color.red;
            }
        }

        private void OnSave()
        {
            Debug.Log("[Periapsis] SettingsUI: OnSave clicked");
            if (_lastValidation == null || !_lastValidation.IsValid)
            {
                Debug.LogWarning("[Periapsis] Cannot save invalid path.");
                return;
            }
            try
            {
                var newSettings = ContentRootSettings.WithInstall(_currentPath);
                _service.SaveAndReload(newSettings);
                Debug.Log("[Periapsis] Settings saved. Restart or reload scene to apply.");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] OnSave error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void OnClear()
        {
            Debug.Log("[Periapsis] SettingsUI: OnClear clicked");
            _service.ClearAndReload();
            _pathInput.text = "";
            _currentPath = "";
            RefreshFromSettings();
        }

        private void OnClearCache()
        {
            Debug.Log("[Periapsis] SettingsUI: OnClearCache clicked");
            if (_cacheManager == null)
            {
                Debug.LogWarning("[Periapsis] CacheManager not available.");
                return;
            }

            _cacheManager.ClearCache();
            Debug.Log("[Periapsis] Cache cleared.");
            UpdateCacheStats();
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

        private TextMeshProUGUI CreateTextMeshPro(Transform parent, string content, float fontSize, FontStyles style)
        {
            var go = new GameObject("TMP_Text");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(5, 0);
            rect.offsetMax = new Vector2(-5, 0);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Left;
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
