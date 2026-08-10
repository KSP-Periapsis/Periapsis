using UnityEngine;
using UnityEngine.UI;
using Periapsis.Data.Content;
using Periapsis.Data.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// In-game settings overlay (pause menu). Accessible from FreePlay via ESC or button.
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
        private Text _pathLabel;
        private InputField _pathInput;
        private Text _statusText;
        private Text _cacheStatsText;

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
            if (Input.GetKeyDown(KeyCode.Escape))
            {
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
            _panel = CreatePanel(canvasGo.transform, "SettingsPanel", new Vector2(600, 500));
            var layout = _panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 10;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Title
            var titleText = CreateText(layout.transform, "Title", "Settings — Reference Install", 24, FontStyle.Bold);

            // Path label
            _pathLabel = CreateText(layout.transform, "PathLabel", "Current: (none)", 14, FontStyle.Normal);
            _pathLabel.color = Color.gray;

            // Browse button
            var browseButton = CreateButton(layout.transform, "BrowseButton", "Browse...");
            browseButton.onClick.AddListener(OnBrowse);

            // Path input
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(layout.transform, false);
            var inputRect = inputGo.AddComponent<RectTransform>();
            inputRect.sizeDelta = new Vector2(0, 30);
            var inputImage = inputGo.AddComponent<Image>();
            inputImage.color = new Color(0.2f, 0.2f, 0.2f);
            _pathInput = inputGo.AddComponent<InputField>();
            _pathInput.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            _pathInput.fontSize = 14;
            _pathInput.textColor = Color.white;
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(inputGo.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(5, 0);
            textRect.offsetMax = new Vector2(-5, 0);
            var text = textGo.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = 14;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            _pathInput.textComponent = text;
            _pathInput.onValueChanged.AddListener(OnPathChanged);

            // Validate button
            var validateButton = CreateButton(layout.transform, "ValidateButton", "Validate");
            validateButton.onClick.AddListener(OnValidate);

            // Status text
            _statusText = CreateText(layout.transform, "StatusText", "", 14, FontStyle.Normal);
            _statusText.alignment = TextAnchor.MiddleLeft;

            // Cache section title
            var cacheTitle = CreateText(layout.transform, "CacheTitle", "Derived Cache", 18, FontStyle.Bold);
            cacheTitle.alignment = TextAnchor.MiddleLeft;

            // Cache statistics text
            _cacheStatsText = CreateText(layout.transform, "CacheStatsText", "Cache: (not initialized)", 14, FontStyle.Normal);
            _cacheStatsText.alignment = TextAnchor.MiddleLeft;
            _cacheStatsText.color = Color.gray;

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
            OnValidate();
            UpdateCacheStats();
        }

        private void UpdateCacheStats()
        {
            if (_cacheManager == null)
            {
                _cacheStatsText.text = "Cache: (not initialized)";
                return;
            }

            var stats = _cacheManager.GetStatistics();
            _cacheStatsText.text = $"Meshes: {stats.MeshCount} | Textures: {stats.TextureCount} | Size: {stats.TotalSizeMB:F2} MB";
        }

        private void OnBrowse()
        {
            var path = FolderPicker.OpenFolderPanel("Select Reference Install", _currentPath);
            if (!string.IsNullOrEmpty(path))
            {
                _pathInput.text = path;
                _currentPath = path;
                OnValidate();
            }
        }

        private void OnPathChanged(string newPath)
        {
            _currentPath = newPath;
        }

        private void OnValidate()
        {
            _lastValidation = _service.ValidatePath(_currentPath);
            UpdateStatusText();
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
                _statusText.text = $"✓ Valid ({_lastValidation.GameDataPath})";
                _statusText.color = Color.green;
            }
            else
            {
                _statusText.text = $"✗ {_lastValidation.Code}: {_lastValidation.Message}";
                _statusText.color = Color.red;
            }
        }

        private void OnSave()
        {
            if (_lastValidation == null || !_lastValidation.IsValid)
            {
                Debug.LogWarning("[Periapsis] Cannot save invalid path.");
                return;
            }
            var newSettings = ContentRootSettings.WithInstall(_currentPath);
            _service.SaveAndReload(newSettings);
            Debug.Log("[Periapsis] Settings saved. Restart or reload scene to apply.");
        }

        private void OnClear()
        {
            _service.ClearAndReload();
            _pathInput.text = "";
            _currentPath = "";
            RefreshFromSettings();
        }

        private void OnClearCache()
        {
            if (_cacheManager == null)
            {
                Debug.LogWarning("[Periapsis] CacheManager not available.");
                return;
            }

            _cacheManager.ClearCache();
            Debug.Log("[Periapsis] Cache cleared.");
            UpdateCacheStats();
        }

        // UI helpers (same as PathPickerUI)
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
            return go;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0, fontSize + 10);
            var text = go.AddComponent<Text>();
            text.text = content;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }

        private Button CreateButton(Transform parent, string name, string label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0, 35);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.3f, 0.3f, 0.3f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            var text = textGo.AddComponent<Text>();
            text.text = label;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = 14;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;

            return btn;
        }
    }
}
