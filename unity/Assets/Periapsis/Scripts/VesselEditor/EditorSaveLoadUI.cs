// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Sim.Craft;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Config;
using System.IO;
using System.Linq;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Save and Load box for the vessel editor: a ship-name field, a Save button, and a Load
    /// button that opens a list of <c>*.craft</c> files from
    /// the active game's <c>Ships/&lt;facility&gt;/</c>, all in one panel (018d — previously two
    /// separate sibling components, <c>EditorSaveUI</c> and <c>EditorLoadUI</c>, merged into one
    /// since they always shared the same box and the same catalogue-acquisition guard).
    /// Also runs periodic autosave, same as the original <c>EditorSaveUI</c> did.
    /// </summary>
    public class EditorSaveLoadUI : MonoBehaviour
    {
        private VesselEditorController _controller;
        private PartCatalogue _catalogue;
        private TMP_InputField _shipNameField;
        private float _autosaveTimer;

        private GameObject _fileListPanel;
        private TextMeshProUGUI _errorText;
        private Transform _fileListContent;
        private bool _panelOpen;

        private const float AutosaveIntervalSeconds = 30f;
        public const string AutosaveShipName = "autosave";

        /// <summary>
        /// Autosave craft path for the active game's Editor folder.
        /// </summary>
        public static string AutosaveCraftPath
        {
            get
            {
                var folder = GameSaveService.GetGameFolder();
                // Plan 309: the name and place are the shared rule (EditorCraftFiles), the Godot editor writes the same file.
                return EditorCraftFiles.AutosavePath(folder.EditorPath(GameSaveService.EnsureActiveGame()),
                    _currentFacility == "SPH" ? EditorFacility.SPH : EditorFacility.VAB);
            }
        }

        /// <summary>
        /// Cached facility string so the static AutosaveCraftPath accessor can include it.
        /// Updated from SaveDraft and RefreshFileList which know the current facility.
        /// </summary>
        private static string _currentFacility = "VAB";

        void Start()
        {
            _controller = gameObject.GetComponent<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Missing VesselEditorController on same GameObject.");
                enabled = false;
                return;
            }

            var registry = PartRegistry.Instance;
            if (registry == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveLoadUI] No PartRegistry found.");
                enabled = false;
                return;
            }

            var gameDataPath = registry.GameDataPath;
            if (string.IsNullOrEmpty(gameDataPath))
            {
                Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Empty GameDataPath.");
                enabled = false;
                return;
            }

            var result = PartCatalogue.FromDirectory(gameDataPath);
            _catalogue = result.Catalogue.Parts.Count > 0 ? result.Catalogue : null;
            if (_catalogue == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Empty catalogue — cannot load parts.");
                enabled = false;
                return;
            }

            BuildUI();
            TryLoadAutosave();
        }

        void Update()
        {
            _autosaveTimer += Time.deltaTime;
            if (_autosaveTimer >= AutosaveIntervalSeconds)
            {
                _autosaveTimer = 0f;
                if (_controller.Draft.Entries.Count > 0)
                {
                    SaveDraft(AutosaveShipName, autosave: true);
                }
            }
        }

        /// <summary>Height of the editor top bar, in reference-resolution pixels.</summary>
        public const float TopBarHeight = 44f;

        private void BuildUI()
        {
            var canvasGo = new GameObject("SaveLoadUICanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = UiLayers.EditorSaveLoad;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f; // same scaling as the catalogue canvas, so TopBarHeight lines up
            canvasGo.AddComponent<GraphicRaycaster>();

            // Full-width top bar behind the name field and buttons; the catalogue panel starts
            // below it (PartCatalogueUI reads TopBarHeight) instead of the controls sitting on it.
            var barGo = new GameObject("TopBar");
            barGo.transform.SetParent(canvasGo.transform, false);
            var barRect = barGo.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = Vector2.zero;
            barRect.sizeDelta = new Vector2(0f, TopBarHeight);
            var barImage = barGo.AddComponent<Image>();
            barImage.color = UiTheme.PanelBgStrong; // full-width bar: the panel colour, square (it spans the screen edge)

            var panel = new GameObject("SaveLoadUIPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(8f, -(TopBarHeight - 36f) / 2f);
            // Wide enough for the ship-name field plus both Save and Load buttons.
            panelRect.sizeDelta = new Vector2(380f, 36f);
            var img = panel.AddComponent<Image>();
            img.color = UiTheme.PanelBg;
            UiKit.Surface(img);

            var layout = panel.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 5, 5);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            // childForceExpand only actually resizes children when childControl is also on —
            // without these, the ship-name field and both buttons keep RectTransform's default
            // 100x100 size regardless of the panel's real 380x36, instead of sharing it evenly.
            layout.childControlWidth = true;
            layout.childControlHeight = true;

            // Create input field
            var inputFieldGo = new GameObject("ShipNameInput");
            inputFieldGo.transform.SetParent(panel.transform, false);
            _shipNameField = inputFieldGo.AddComponent<TMP_InputField>();
            _shipNameField.text = "Untitled Ship";
            _shipNameField.contentType = TMP_InputField.ContentType.Standard;
            _shipNameField.lineType = TMP_InputField.LineType.SingleLine;

            var inputImage = inputFieldGo.AddComponent<Image>();
            inputImage.color = UiTheme.InputBg;
            _shipNameField.targetGraphic = inputImage;
            // Explicit LayoutElement — see the matching note in AddButton(): without one, this
            // row's real raycastable rect (computed from Image's ambiguous "no sprite" preferred
            // size) did not match where the visible text and background actually rendered,
            // so clicks that looked like they landed on the field never hit anything at all.
            var inputLayoutElement = inputFieldGo.AddComponent<LayoutElement>();
            inputLayoutElement.flexibleWidth = 1f;
            inputLayoutElement.minWidth = 120f;

            var textAreaGo = new GameObject("Text Area");
            textAreaGo.transform.SetParent(inputFieldGo.transform, false);
            var textAreaRect = textAreaGo.AddComponent<RectTransform>();
            textAreaRect.anchorMin = Vector2.zero;
            textAreaRect.anchorMax = Vector2.one;
            textAreaRect.offsetMin = new Vector2(4f, 4f);
            textAreaRect.offsetMax = new Vector2(-4f, -4f);
            // Matches TMP_InputField's own default prefab structure — clips the caret/selection
            // highlight and text to the field's visible bounds.
            textAreaGo.AddComponent<RectMask2D>();

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(textAreaGo.transform, false);
            var textMesh = textGo.AddComponent<TextMeshProUGUI>();
            textMesh.text = "Untitled Ship";
            textMesh.font = TMP_Settings.defaultFontAsset;
            textMesh.fontSize = UiTheme.FontBody;
            textMesh.color = UiTheme.Text;
            textMesh.raycastTarget = false;
            var textRect = textMesh.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            _shipNameField.textViewport = textAreaRect;
            _shipNameField.textComponent = textMesh;

            // TMP_InputField builds its caret/selection renderer, registers the text
            // component's dirty-vertex callbacks and caches the viewport's RectMask2D in
            // OnEnable() — and every one of those steps sits behind an
            // `if (m_TextComponent != null)` / `if (m_TextViewport != null)` guard
            // (com.unity.ugui Runtime/TMP/TMP_InputField.cs, OnEnable). AddComponent above
            // ran Awake+OnEnable synchronously, ~40 lines before textViewport/textComponent
            // existed, so that entire block was skipped — and nothing re-runs it later: the
            // textComponent setter only calls SetTextComponentWrapMode(). The field therefore
            // had no "Caret" child at all, which is why clicking it produced only Selectable's
            // own pressed-colour transition and never a caret or a selection highlight.
            // Toggling enabled forces OnDisable/OnEnable to run now that both are wired.
            _shipNameField.enabled = false;
            _shipNameField.enabled = true;

            // Save and Load buttons, side by side in the same box.
            AddButton(panel.transform, "Save", OnSaveClicked);
            AddButton(panel.transform, "Load", OnLoadClicked);

            // File list popup (below the panel, hidden initially) — its own floating overlay,
            // since it only appears while choosing a file to load.
            _fileListPanel = new GameObject("LoadUIFileListPanel");
            _fileListPanel.transform.SetParent(canvasGo.transform, false);
            var fileListPanelRect = _fileListPanel.AddComponent<RectTransform>();
            fileListPanelRect.anchorMin = new Vector2(0f, 1f);
            fileListPanelRect.anchorMax = new Vector2(0f, 1f);
            fileListPanelRect.pivot = new Vector2(0f, 1f);
            fileListPanelRect.anchoredPosition = new Vector2(12f, -60f);
            fileListPanelRect.sizeDelta = new Vector2(300f, 400f);
            var fileListImg = _fileListPanel.AddComponent<Image>();
            fileListImg.color = UiTheme.PanelBgStrong;
            UiKit.Surface(fileListImg);

            // NOTE: _fileListPanel deliberately has NO LayoutGroup of its own. ScrollView and
            // ErrorText below are positioned by explicit anchors (ScrollView fills the panel
            // minus a reserved strip at the bottom for ErrorText) — a LayoutGroup here would
            // fight that stretch anchoring by trying to stack them as if they were equal-sized
            // rows, collapsing ScrollView's computed height near zero (its RectTransform has no
            // LayoutElement/Graphic of its own to report a preferred size) and squashing every
            // file row into an overlapping cluster at the panel's top edge.

            // Scrollable content area — fills the panel, reserving space at the bottom for the
            // error text strip.
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(_fileListPanel.transform, false);
            var scrollRectTransform = scrollGo.AddComponent<RectTransform>();
            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRectTransform.anchorMin = Vector2.zero;
            scrollRectTransform.anchorMax = Vector2.one;
            scrollRectTransform.offsetMin = new Vector2(0f, 64f);
            scrollRectTransform.offsetMax = Vector2.zero;

            var scrollImage = scrollGo.AddComponent<Image>();
            scrollImage.color = UiTheme.PanelBg;
            UiKit.Surface(scrollImage);
            // Clip file rows to the scrollable viewport instead of letting them render past it.
            scrollGo.AddComponent<RectMask2D>();

            // Scrollbar
            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(scrollGo.transform, false);
            var scrollbarRect = scrollbarGo.AddComponent<RectTransform>();
            scrollbarRect.anchorMin = new Vector2(1f, 0f);
            scrollbarRect.anchorMax = new Vector2(1f, 1f);
            scrollbarRect.offsetMin = new Vector2(-12f, 0f);
            scrollbarRect.offsetMax = Vector2.zero;
            scrollbarRect.sizeDelta = new Vector2(12f, 0f);
            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var scrollbarImage = scrollbarGo.AddComponent<Image>();
            scrollbarImage.color = UiTheme.BarTrack;

            // Content area
            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = new Vector2(0f, 0f);

            var contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(4, 4, 4, 4);
            contentLayout.spacing = 2;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            // Force each row's width to match Content's width — without this, a row's own
            // sizeDelta.x (left at its RectTransform default) wins instead, which is 0 for the
            // rows AddFileButton creates below.
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = false;

            // Content's own height must grow to fit its rows (anchorMin/anchorMax both at y=1
            // above means Content's declared height is otherwise pinned to sizeDelta.y, i.e. 0)
            // — needed for ScrollRect to compute a real scrollable range.
            var contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _fileListContent = contentGo.transform;
            scrollRect.content = contentRect;
            scrollRect.vertical = true;
            scrollRect.horizontal = false;
            scrollRect.scrollSensitivity = UiTheme.ScrollStep;

            // Error text area
            var errorGo = new GameObject("ErrorText");
            errorGo.transform.SetParent(_fileListPanel.transform, false);
            _errorText = errorGo.AddComponent<TextMeshProUGUI>();
            _errorText.text = "";
            _errorText.font = TMP_Settings.defaultFontAsset;
            _errorText.fontSize = UiTheme.FontSmall;
            _errorText.color = UiTheme.Danger;
            _errorText.alignment = TextAlignmentOptions.TopLeft;
            _errorText.raycastTarget = false;
            _errorText.textWrappingMode = TextWrappingModes.Normal;
            // Bottom strip of the panel, stretched horizontally — anchorMin/anchorMax already
            // pin this to the panel's bottom edge (y=0 in this anchor frame), so anchoredPosition
            // stays at the origin; sizeDelta.y is the only thing giving it height (extending
            // upward from the bottom edge, since pivot.y = 0). A prior version additionally
            // offset this by -380, which pushed the whole rect below the panel entirely.
            var errorRect = _errorText.GetComponent<RectTransform>();
            errorRect.anchorMin = Vector2.zero;
            errorRect.anchorMax = new Vector2(1f, 0f);
            errorRect.pivot = Vector2.zero;
            errorRect.anchoredPosition = Vector2.zero;
            errorRect.sizeDelta = new Vector2(0f, 60f);

            // Start with file-list popup hidden
            _fileListPanel.SetActive(false);
            _panelOpen = false;
        }

        private void OnSaveClicked()
        {
            var shipName = _shipNameField != null && !string.IsNullOrWhiteSpace(_shipNameField.text)
                ? _shipNameField.text.Trim()
                : "Untitled Ship";
            SaveDraft(shipName);
        }

        private void SaveDraft(string shipName, bool autosave = false)
        {
            if (_controller.Draft.Entries.Count == 0)
            {
                Debug.Log("[Periapsis.EditorSaveLoadUI] Nothing to save (empty draft).");
                return;
            }

            try
            {
                // Plan 060: save to the active game's Ships/<facility>/ folder.
                var facility = _controller.Draft.Facility == EditorFacility.SPH ? "SPH" : "VAB";
                _currentFacility = facility;

                string path;
                if (autosave)
                {
                    // The autosave lives in the game's Editor/ folder, never in a Ships/ list.
                    path = AutosaveCraftPath;
                }
                else
                {
                    var folder = GameSaveService.GetGameFolder();
                    var slug = GameSaveService.EnsureActiveGame();
                    var craftDir = facility == "SPH" ? folder.ShipsSphPath(slug) : folder.ShipsVabPath(slug);
                    path = Path.Combine(craftDir, SanitiseFileName(shipName) + ".craft");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                // Convert facility to type string for the writer
                var typeString = facility;

                var craftDoc = EditorAssemblyDraftCraftWriter.Write(
                    _controller.Draft,
                    _catalogue,
                    shipName,
                    "",
                    typeString);

                var configFile = craftDoc.ToConfigFile();
                ConfigWriter.WriteFile(configFile, path);

                Debug.Log("[Periapsis] Saved craft to " + path);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Periapsis] Save failed: " + ex.Message);
            }
        }

        private void OnLoadClicked()
        {
            _panelOpen = !_panelOpen;
            if (_fileListPanel != null)
                _fileListPanel.SetActive(_panelOpen);

            if (_panelOpen)
                RefreshFileList();
        }

        private void RefreshFileList()
        {
            // Clear existing file buttons
            foreach (Transform child in _fileListContent)
                Destroy(child.gameObject);

            _errorText.text = "";

            // Plan 060: list from the active game's Ships/<facility>/ folder.
            var facility = _controller.Draft.Facility == EditorFacility.SPH ? "SPH" : "VAB";
            _currentFacility = facility;

            var folder = GameSaveService.GetGameFolder();
            var slug = GameSaveService.EnsureActiveGame();
            var craftDir = facility == "SPH" ? folder.ShipsSphPath(slug) : folder.ShipsVabPath(slug);

            if (!Directory.Exists(craftDir))
            {
                Directory.CreateDirectory(craftDir);
            }

            var craftFiles = Directory.GetFiles(craftDir, "*.craft");

            if (craftFiles.Length == 0)
            {
                // Show "No saved craft" label
                var emptyGo = new GameObject("NoCraftLabel");
                emptyGo.transform.SetParent(_fileListContent, false);
                var emptyText = emptyGo.AddComponent<TextMeshProUGUI>();
                emptyText.text = "No saved craft";
                emptyText.font = TMP_Settings.defaultFontAsset;
                emptyText.fontSize = UiTheme.FontSmall;
                emptyText.color = UiTheme.TextDim;
                emptyText.alignment = TextAlignmentOptions.Center;
                emptyText.raycastTarget = false;
                // TextMeshProUGUI (above) already forced a RectTransform onto emptyGo.
                var emptyRect = emptyGo.GetComponent<RectTransform>();
                emptyRect.sizeDelta = new Vector2(0f, 30f);
            }
            else
            {
                // Add a button for each craft file
                foreach (var filePath in craftFiles)
                {
                    var fileName = Path.GetFileName(filePath);
                    AddFileButton(fileName, filePath);
                }
            }
        }

        private void AddFileButton(string displayName, string filePath)
        {
            var go = new GameObject(displayName);
            go.transform.SetParent(_fileListContent, false);
            var img = go.AddComponent<Image>();
            img.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(img);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = new ColorBlock
            {
                normalColor = UiTheme.ButtonIdle,
                highlightedColor = UiTheme.ButtonHover,
                pressedColor = UiTheme.ButtonPressed,
                disabledColor = UiTheme.ButtonDisabled,
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            button.colors = colors;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = displayName;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = UiTheme.FontSmall;
            text.color = UiTheme.Text;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            // Image (above) already forced a RectTransform onto `go` via its own
            // RequireComponent — fetch it rather than AddComponent, which would return null
            // for a component that already exists.
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, 24f);

            // Closure to capture filePath
            var localPath = filePath;
            button.onClick.AddListener(() => OnFileClicked(localPath));
        }

        private void TryLoadAutosave()
        {
            _currentFacility = _controller.Draft.Facility == EditorFacility.SPH ? "SPH" : "VAB";
            var path = AutosaveCraftPath;
            if (!File.Exists(path))
                return;
            if (LoadCraftFile(path, out var error))
                Debug.Log("[Periapsis] Restored editor draft from autosave: " + path);
            else
                Debug.LogWarning("[Periapsis] Autosave present but failed to load: " + error);
        }

        private void OnFileClicked(string filePath)
        {
            _errorText.text = "";
            if (LoadCraftFile(filePath, out var error))
            {
                _fileListPanel.SetActive(false);
                _panelOpen = false;
            }
            else
            {
                _errorText.text = error;
            }
        }

        /// <summary>Load a .craft into the hangar draft. Returns false and an error string on failure.</summary>
        private bool LoadCraftFile(string filePath, out string error)
        {
            error = "";
            try
            {
                var parseResult = ConfigParser.ParseFile(filePath);
                if (!parseResult.Success || parseResult.File is null)
                {
                    var diagnostics = string.Join("\n", parseResult.Diagnostics.Select(d => d.Message));
                    error = "Failed to parse craft file:\n" + diagnostics;
                    Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Parse failed: " + diagnostics);
                    return false;
                }

                var craftDoc = CraftDocument.Parse(parseResult.File);
                var loadResult = EditorAssemblyDraftCraftLoader.Load(craftDoc, _catalogue);

                if (loadResult is EditorAssemblyDraftCraftLoader.LoadResult.Success success)
                {
                    _controller.ReplaceDraft(success.Draft);
                    Debug.Log("[Periapsis] Loaded craft from " + filePath);
                    return true;
                }

                if (loadResult is EditorAssemblyDraftCraftLoader.LoadResult.Failure failure)
                {
                    error = string.Join("\n", failure.Problems);
                    Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Load failed:\n" + error);
                    return false;
                }

                error = "Unknown load result";
                return false;
            }
            catch (System.Exception ex)
            {
                error = "Error: " + ex.Message;
                Debug.LogWarning("[Periapsis.EditorSaveLoadUI] Exception: " + ex);
                return false;
            }
        }

        private static Button AddButton(Transform parent, string caption, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(img);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = new ColorBlock
            {
                normalColor = UiTheme.ButtonIdle,
                highlightedColor = UiTheme.ButtonHover,
                pressedColor = UiTheme.ButtonPressed,
                disabledColor = UiTheme.ButtonDisabled,
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            button.colors = colors;
            if (onClick != null)
                button.onClick.AddListener(onClick);
            // Explicit LayoutElement so the parent HorizontalLayoutGroup has an unambiguous
            // preferred width to compute from — a plain Image with no sprite reports no
            // meaningful preferred size on its own, which left this row's real, raycastable
            // rect not matching the panel's visible bounds.
            var buttonLayoutElement = go.AddComponent<LayoutElement>();
            buttonLayoutElement.preferredWidth = 70f;
            buttonLayoutElement.flexibleWidth = 0f;
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = caption;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = UiTheme.FontBody;
            text.color = UiTheme.Text;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            return button;
        }

        /// <summary>
        /// Strip characters that are invalid in file names or that could escape the craft
        /// directory (path separators, dots, etc.). Collapses whitespace. Returns "untitled"
        /// when the result would be empty.
        /// </summary>
        private static string SanitiseFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "untitled";

            var invalid = System.IO.Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            var len = 0;
            foreach (var c in name)
            {
                if (c == '/' || c == '\\' || c == '.' || System.Array.IndexOf(invalid, c) >= 0)
                {
                    if (len > 0 && chars[len - 1] != '_')
                        chars[len++] = '_';
                }
                else
                {
                    chars[len++] = c;
                }
            }

            var result = new string(chars, 0, len).Trim().Trim('_');
            return string.IsNullOrEmpty(result) ? "untitled" : result;
        }
    }
}
