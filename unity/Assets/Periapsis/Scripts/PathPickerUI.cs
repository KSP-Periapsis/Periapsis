using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Periapsis.Data.Content;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// First-run path picker UI. Shows on launch when no install path is configured.
    /// Allows browse/validate/save/skip-to-demo-only.
    /// </summary>
    public class PathPickerUI : MonoBehaviour
    {
        [Header("Scene")]
        [Tooltip("Scene to load after save/skip (default: FreePlay)")]
        public string nextSceneName = "FreePlay";

        private ContentRootService _service;
        private string _currentPath = "";
        private InstallValidationResult _lastValidation;

        // UI references
        private Text _titleText;
        private Text _pathLabel;
        private InputField _pathInput;
        private Text _statusText;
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

            BuildUI();
            RefreshFromSettings();
        }

        private void BuildUI()
        {
            // Canvas
            var canvasGo = new GameObject("PathPickerCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            canvasGo.AddComponent<GraphicRaycaster>();

            // Root panel (centered)
            var panel = CreatePanel(canvasGo.transform, "Panel", new Vector2(600, 400));
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 10;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Title
            _titleText = CreateText(panel.transform, "Title", "Periapsis — Reference Install", 24, FontStyle.Bold);

            // Path label
            _pathLabel = CreateText(panel.transform, "PathLabel", "Current: (none)", 14, FontStyle.Normal);
            _pathLabel.color = Color.gray;

            // Browse button
            _browseButton = CreateButton(panel.transform, "BrowseButton", "Browse...");
            _browseButton.onClick.AddListener(OnBrowse);

            // Path input
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(panel.transform, false);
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
            _validateButton = CreateButton(panel.transform, "ValidateButton", "Validate");
            _validateButton.onClick.AddListener(OnValidate);

            // Status text
            _statusText = CreateText(panel.transform, "StatusText", "", 14, FontStyle.Normal);
            _statusText.alignment = TextAnchor.MiddleLeft;

            // Button row
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panel.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 40);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 10;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            _saveButton = CreateButton(rowLayout.transform, "SaveButton", "Save & Continue");
            _saveButton.onClick.AddListener(OnSaveAndContinue);
            _demoOnlyButton = CreateButton(rowLayout.transform, "DemoOnlyButton", "Continue Demo-Only");
            _demoOnlyButton.onClick.AddListener(OnDemoOnly);
            _clearButton = CreateButton(rowLayout.transform, "ClearButton", "Clear Settings");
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
            OnValidate();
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

        private void OnSaveAndContinue()
        {
            if (_lastValidation == null || !_lastValidation.IsValid)
            {
                Debug.LogWarning("[Periapsis] Cannot save invalid path.");
                return;
            }
            var newSettings = ContentRootSettings.WithInstall(_currentPath);
            _service.SaveAndReload(newSettings);
            LoadNextScene();
        }

        private void OnDemoOnly()
        {
            LoadNextScene();
        }

        private void OnClear()
        {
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
