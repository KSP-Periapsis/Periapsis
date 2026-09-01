using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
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
            _titleText = CreateText(panel.transform, "Title", "Periapsis — Reference Install", 24, FontStyles.Bold);

            // Path label
            _pathLabel = CreateText(panel.transform, "PathLabel", "Current: (none)", 14, FontStyles.Normal);
            _pathLabel.color = Color.gray;

            // Browse button
            _browseButton = CreateButton(panel.transform, "BrowseButton", "Browse...");
            _browseButton.onClick.AddListener(OnBrowse);

            // Path input (TMP_InputField)
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(panel.transform, false);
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
            _validateButton = CreateButton(panel.transform, "ValidateButton", "Validate");
            _validateButton.onClick.AddListener(PerformValidation);

            // Status text
            _statusText = CreateText(panel.transform, "StatusText", "", 14, FontStyles.Normal);
            _statusText.alignment = TextAlignmentOptions.Left;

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
                _statusText.color = Color.green;
            }
            else
            {
                _statusText.text = $"{_lastValidation.Code}: {_lastValidation.Message}";
                _statusText.color = Color.red;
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
            EditorLaunchHandoff.RequestSpaceCenter();
            SceneManager.LoadScene("WorldScene");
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
            EditorLaunchHandoff.RequestSpaceCenter();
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
