// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections.Generic;
// UnityEditor does not exist in a player build, so this using MUST stay guarded — unguarded it
// compiles fine in the Editor and then fails the standalone build. It is needed only by OnExit's
// UNITY_EDITOR branch. No other script under Scripts/ imports UnityEditor at all.
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Start menu UI: product name header, subtitle, and five buttons (Resume, New Game, Load,
    /// Settings, Exit). Menu is anchored LEFT, occupying about 1/3 of the screen. The home-body
    /// globe rotates on the right. Reached after LoadingScene completes and textures are warm.
    /// </summary>
    public class StartMenuUI : MonoBehaviour
    {
        private const string ProductName = "Periapsis";
        private const string SubtitleText = "Your lowest point. Mathematically speaking.";

        // Plan 032a: the start menu's Settings button opens the dedicated settings pane, NOT the
        // in-flight pause menu (SettingsUI) — that one belongs to WorldScene's ESC.
        private SettingsPaneUI _settingsPane;
        private Button _resumeButton;
        private Button _newGameButton;
        private Button _loadButton;
        private Button _settingsButton;
        private Button _exitButton;

        // New Game prompt panel (hidden initially)
        private GameObject _newGamePanel;
        private TMP_InputField _newGameNameField;

        // Load panel (hidden initially)
        private GameObject _loadPanel;
        private Transform _loadListContent;
        private TextMeshProUGUI _loadErrorText;
        private bool _loadPanelOpen;

        // Overwrite confirmation panel (hidden initially)
        private GameObject _overwritePanel;
        private string _pendingNewGameName;

        void Start()
        {
            _settingsPane = FindFirstObjectByType<SettingsPaneUI>();
            if (_settingsPane == null)
            {
                // Scenes are generated per-checkout (and gitignored), so a StartMenu scene built
                // before plan 032a has no SettingsPaneUI in it. Create one rather than leaving the
                // Settings button dead until the user reruns Periapsis → Build Scenes.
                Debug.LogWarning("[Periapsis.StartMenuUI] SettingsPaneUI not found in scene — creating one at runtime.");
                var paneGo = new GameObject("SettingsPaneUI");
                _settingsPane = paneGo.AddComponent<SettingsPaneUI>();
            }

            BuildUI();
            ApplySavedGraphicsSettings();
            RefreshResumeButton();
        }

        /// <summary>
        /// Apply the persisted graphics settings before the menu is on screen (plan 032c).
        /// </summary>
        /// <remarks>
        /// <para>
        /// Goes through <see cref="GraphicsSettingsApplier"/>, which is the only writer of display
        /// state in the project — nothing here calls <c>Screen</c> or <c>QualitySettings</c> directly.
        /// <c>ApplyOnStartup</c> rather than <c>ApplyAll</c> is deliberate: it skips the resolution
        /// change when <c>Application.isEditor</c>, because in the Editor <c>Screen.SetResolution</c>
        /// resizes the Game view instead of a display, and doing that on every Play would fight the
        /// user's own Editor layout and look like a bug. Quality and vsync still apply everywhere.
        /// </para>
        /// <para>
        /// Wrapped so that a failure to read or apply display state cannot stop the menu from
        /// building: a start menu at the wrong quality is usable, and no start menu is not. The
        /// applier's own load path already swallows store failures, so this catch is the backstop for
        /// anything Unity itself throws while changing the display.
        /// </para>
        /// </remarks>
        private void ApplySavedGraphicsSettings()
        {
            try
            {
                GraphicsSettingsApplier.ApplyOnStartup(GraphicsSettingsApplier.LoadOrDefaults());
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.StartMenuUI] Could not apply saved graphics settings: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void BuildUI()
        {
            // Canvas with 1280x720 reference resolution
            var canvasGo = new GameObject("StartMenuCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            canvasGo.AddComponent<GraphicRaycaster>();

            // Menu column: anchored TOP-left, so the header sits at the top of the column and the
            // buttons stack beneath it. Anchoring to the vertical centre made the stack's position
            // depend on its own total height, which is exactly what went wrong when the buttons
            // over-expanded.
            var menuColumn = new GameObject("MenuColumn");
            menuColumn.transform.SetParent(canvasGo.transform, false);
            var menuRect = menuColumn.AddComponent<RectTransform>();
            menuRect.anchorMin = new Vector2(0f, 1f);
            menuRect.anchorMax = new Vector2(0f, 1f);
            menuRect.pivot = new Vector2(0f, 1f);
            menuRect.anchoredPosition = new Vector2(40f, -60f);
            menuRect.sizeDelta = new Vector2(340f, 600f);

            var menuLayout = menuColumn.AddComponent<VerticalLayoutGroup>();
            menuLayout.padding = new RectOffset(20, 20, 20, 20);
            menuLayout.spacing = 12;
            menuLayout.childForceExpandWidth = true;
            menuLayout.childForceExpandHeight = false;
            // Pack from the top rather than distributing slack, so leftover column height ends up
            // as empty space below the Exit button instead of inflating every row.
            menuLayout.childAlignment = TextAnchor.UpperLeft;
            menuLayout.childControlHeight = true;
            menuLayout.childControlWidth = true;

            // Header: Product Name (large, bold).
            //
            // The explicit LayoutElement is load-bearing, not decoration. With childControlHeight
            // on, a VerticalLayoutGroup asks each child for a preferred height; a TMP object built
            // this same frame has not laid its glyphs out yet and answers ~0, so the header
            // collapsed to nothing and vanished. Stating the height removes the dependency on
            // TMP's layout timing entirely. Same for the subtitle below.
            var headerText = CreateText(
                menuLayout.transform,
                "Header",
                ProductName,
                32,
                FontStyles.Bold,
                Color.white);
            headerText.alignment = TextAlignmentOptions.Left;
            var headerLayout = headerText.gameObject.AddComponent<LayoutElement>();
            headerLayout.minHeight = 44;
            headerLayout.preferredHeight = 44;
            headerLayout.flexibleHeight = 0;

            // Subtitle (smaller, dimmer)
            var subtitleText = CreateText(
                menuLayout.transform,
                "Subtitle",
                SubtitleText,
                14,
                FontStyles.Normal,
                new Color(0.75f, 0.75f, 0.78f, 1f));
            subtitleText.alignment = TextAlignmentOptions.TopLeft;
            var subtitleLayout = subtitleText.gameObject.AddComponent<LayoutElement>();
            subtitleLayout.minHeight = 36;
            subtitleLayout.preferredHeight = 36;
            subtitleLayout.flexibleHeight = 0;

            // Spacer
            var spacer1 = new GameObject("Spacer");
            spacer1.transform.SetParent(menuLayout.transform, false);
            var spacerRect1 = spacer1.AddComponent<RectTransform>();
            spacerRect1.sizeDelta = new Vector2(0, 20);
            var spacerLayout1 = spacer1.AddComponent<LayoutElement>();
            spacerLayout1.minHeight = 20;
            spacerLayout1.preferredHeight = 20;
            spacerLayout1.flexibleHeight = 0;

            // Resume button
            _resumeButton = CreateButton(menuLayout.transform, "ResumeButton", "Resume");
            _resumeButton.onClick.AddListener(OnResume);

            // New Game button
            _newGameButton = CreateButton(menuLayout.transform, "NewGameButton", "New Game");
            _newGameButton.onClick.AddListener(OnNewGameClicked);

            // Load button
            _loadButton = CreateButton(menuLayout.transform, "LoadButton", "Load");
            _loadButton.onClick.AddListener(OnLoadClicked);

            // Settings button
            _settingsButton = CreateButton(menuLayout.transform, "SettingsButton", "Settings");
            _settingsButton.onClick.AddListener(OnSettings);

            // Exit button
            _exitButton = CreateButton(menuLayout.transform, "ExitButton", "Exit");
            _exitButton.onClick.AddListener(OnExit);

            // New Game prompt panel (hidden initially)
            BuildNewGamePanel(canvasGo.transform);

            // Load panel (hidden initially)
            BuildLoadPanel(canvasGo.transform);

            // Overwrite confirmation panel (hidden initially)
            BuildOverwritePanel(canvasGo.transform);
        }

        private void BuildNewGamePanel(Transform canvasTransform)
        {
            _newGamePanel = new GameObject("NewGamePanel");
            _newGamePanel.transform.SetParent(canvasTransform, false);
            var panelRect = _newGamePanel.AddComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(500, 250);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _newGamePanel.AddComponent<Image>();
            panelImage.color = new Color(0.15f, 0.15f, 0.15f, 0.95f);

            var panelLayout = _newGamePanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(20, 20, 20, 20);
            panelLayout.spacing = 15;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            // Title
            CreateText(
                panelLayout.transform,
                "Title",
                "New Game",
                20,
                FontStyles.Bold,
                Color.white);

            // Name input
            var inputGo = new GameObject("NameInput");
            inputGo.transform.SetParent(panelLayout.transform, false);
            var inputRect = inputGo.AddComponent<RectTransform>();
            inputRect.sizeDelta = new Vector2(0, 40);
            var inputImage = inputGo.AddComponent<Image>();
            inputImage.color = new Color(0.2f, 0.2f, 0.2f);
            _newGameNameField = inputGo.AddComponent<TMP_InputField>();
            _newGameNameField.textComponent = CreateTextMeshPro(inputGo.transform, "New Game", 14, FontStyles.Normal);
            _newGameNameField.textComponent.color = Color.white;
            _newGameNameField.textComponent.alignment = TextAlignmentOptions.Left;
            _newGameNameField.text = "New Game";
            _newGameNameField.contentType = TMP_InputField.ContentType.Standard;
            _newGameNameField.lineType = TMP_InputField.LineType.SingleLine;

            // Buttons row
            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panelLayout.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 40);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 10;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            var confirmButton = CreateButton(rowLayout.transform, "ConfirmButton", "Create");
            confirmButton.onClick.AddListener(OnNewGameConfirm);

            var cancelButton = CreateButton(rowLayout.transform, "CancelButton", "Cancel");
            cancelButton.onClick.AddListener(OnNewGameCancel);

            _newGamePanel.SetActive(false);
        }

        private void BuildLoadPanel(Transform canvasTransform)
        {
            _loadPanel = new GameObject("LoadPanel");
            _loadPanel.transform.SetParent(canvasTransform, false);
            var panelRect = _loadPanel.AddComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(420, 360);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _loadPanel.AddComponent<Image>();
            panelImage.color = new Color(0.15f, 0.15f, 0.15f, 0.95f);

            var panelLayout = _loadPanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(12, 12, 12, 12);
            panelLayout.spacing = 6;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;

            // Title
            CreateText(
                panelLayout.transform,
                "Title",
                "Load Game",
                18,
                FontStyles.Bold,
                Color.white);

            // Scrollable content area — the ScrollRect needs a viewport reference
            // for clipping to work; without it the content is laid out but never visible.
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(panelLayout.transform, false);
            var scrollRectTransform = scrollGo.AddComponent<RectTransform>();
            scrollRectTransform.sizeDelta = new Vector2(0, 220);
            // LayoutElement is load-bearing: without it the panel's VerticalLayoutGroup
            // (childControlWidth) overrides the stretch anchors and the ScrollView collapses
            // to zero size because it has no preferred dimensions to report.
            var scrollLayoutElement = scrollGo.AddComponent<LayoutElement>();
            scrollLayoutElement.flexibleWidth = 1;
            scrollLayoutElement.preferredHeight = 220;
            var scrollRect = scrollGo.AddComponent<ScrollRect>();

            var scrollImage = scrollGo.AddComponent<Image>();
            scrollImage.color = new Color(0.12f, 0.12f, 0.12f, 0.8f);
            scrollGo.AddComponent<RectMask2D>();

            // Viewport — child of the ScrollView, fills it, provides the clipping rect
            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRect = viewportGo.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();

            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(scrollGo.transform, false);
            var scrollbarRect = scrollbarGo.AddComponent<RectTransform>();
            scrollbarRect.anchorMin = new Vector2(1f, 0f);
            scrollbarRect.anchorMax = new Vector2(1f, 1f);
            scrollbarRect.offsetMin = new Vector2(-14f, 2f);
            scrollbarRect.offsetMax = new Vector2(-2f, -2f);
            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var scrollbarImage = scrollbarGo.AddComponent<Image>();
            scrollbarImage.color = new Color(0.25f, 0.25f, 0.25f, 0.9f);

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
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
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = false;

            var contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _loadListContent = contentGo.transform;
            scrollRect.content = contentRect;
            scrollRect.viewport = viewportRect;
            scrollRect.vertical = true;
            scrollRect.horizontal = false;
            scrollRect.scrollSensitivity = 20f;

            // Error text
            _loadErrorText = CreateText(
                panelLayout.transform,
                "ErrorText",
                "",
                12,
                FontStyles.Normal,
                new Color(1f, 0.4f, 0.4f, 1f));
            _loadErrorText.alignment = TextAlignmentOptions.TopLeft;

            // Close button — narrow, left-aligned at the bottom
            var closeButtonRow = new GameObject("CloseButtonRow");
            closeButtonRow.transform.SetParent(panelLayout.transform, false);
            var closeRowRect = closeButtonRow.AddComponent<RectTransform>();
            closeRowRect.sizeDelta = new Vector2(0, 35);
            var closeRowLayoutElement = closeButtonRow.AddComponent<LayoutElement>();
            closeRowLayoutElement.preferredHeight = 35;
            closeRowLayoutElement.flexibleHeight = 0;
            var closeRowLayout = closeButtonRow.AddComponent<HorizontalLayoutGroup>();
            closeRowLayout.spacing = 10;
            closeRowLayout.childForceExpandWidth = false;
            closeRowLayout.childForceExpandHeight = false;
            closeRowLayout.childAlignment = TextAnchor.LowerLeft;

            var closeButton = CreateButton(closeRowLayout.transform, "CloseButton", "Close");
            closeButton.onClick.AddListener(OnLoadClose);
            var closeLayout = closeButton.GetComponent<LayoutElement>();
            if (closeLayout != null)
            {
                closeLayout.flexibleWidth = 0;
                closeLayout.flexibleHeight = 0;
                closeLayout.minHeight = 30;
                closeLayout.preferredWidth = 80;
            }

            _loadPanel.SetActive(false);
        }

        private void BuildOverwritePanel(Transform canvasTransform)
        {
            _overwritePanel = new GameObject("OverwritePanel");
            _overwritePanel.transform.SetParent(canvasTransform, false);
            var panelRect = _overwritePanel.AddComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(340, 140);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _overwritePanel.AddComponent<Image>();
            panelImage.color = new Color(0.18f, 0.18f, 0.18f, 0.98f);

            var panelLayout = _overwritePanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(16, 16, 16, 16);
            panelLayout.spacing = 10;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;

            var promptText = CreateText(
                panelLayout.transform,
                "PromptText",
                "A save with this name already exists.\nOverwrite?",
                14,
                FontStyles.Normal,
                Color.white);
            promptText.alignment = TextAlignmentOptions.Center;

            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panelLayout.transform, false);
            var rowRect = buttonRow.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0, 35);
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 12;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;

            var overwriteButton = CreateButton(rowLayout.transform, "OverwriteButton", "Overwrite");
            overwriteButton.onClick.AddListener(OnOverwriteConfirm);

            var cancelButton = CreateButton(rowLayout.transform, "CancelButton", "Cancel");
            cancelButton.onClick.AddListener(OnOverwriteCancel);

            _overwritePanel.SetActive(false);
        }

        private void RefreshResumeButton()
        {
            if (_resumeButton != null)
                _resumeButton.interactable = NewestResumableGame() != null;
        }

        /// <summary>
        /// The game with the most recent LastPlayed that has at least one save point.
        /// A game New Game created but that was never saved has no save points; taking it
        /// just because it is newest made Resume fail to read and fall back to a placeholder
        /// session (playtest 2026-09-29).
        /// </summary>
        private static Periapsis.Sim.Save.GameEntry NewestResumableGame()
        {
            var folder = GameSaveService.GetGameFolder();
            foreach (var game in folder.EnumerateGames())
            {
                var saves = folder.ListSavePoints(game.Slug);
                if (saves.Count > 0)
                    return game;
            }
            return null;
        }

        private void OnResume()
        {
            var game = NewestResumableGame();
            if (game == null)
            {
                Debug.LogWarning("[Periapsis.StartMenuUI] No saves to resume.");
                return;
            }

            // Pick the newest save point of this game.
            var folder = GameSaveService.GetGameFolder();
            var saves = folder.ListSavePoints(game.Slug);
            if (saves.Count == 0)
            {
                Debug.LogWarning("[Periapsis.StartMenuUI] Game has no save points.");
                return;
            }
            var newest = saves[0]; // ListSavePoints returns newest first

            Debug.Log($"[Periapsis.StartMenuUI] Resuming game: {game.Info.Name}, save: {newest.Name}");

            HandOffToResume(game.Slug, newest.Name);
        }

        private void OnNewGameClicked()
        {
            _newGameNameField.text = "New Game";
            _newGamePanel.SetActive(true);
            _newGameNameField.ActivateInputField();
        }

        private void OnNewGameConfirm()
        {
            var displayName = _newGameNameField.text;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = "New Game";

            displayName = displayName.Trim();
            _newGamePanel.SetActive(false);

            // Check if a game with this name already exists — if so, ask before overwriting
            // rather than silently creating a duplicate.
            var folder = GameSaveService.GetGameFolder();
            var existing = folder.EnumerateGames();
            foreach (var game in existing)
            {
                if (string.Equals(game.Info.Name, displayName, System.StringComparison.OrdinalIgnoreCase))
                {
                    _pendingNewGameName = displayName;
                    _overwritePanel.SetActive(true);
                    return;
                }
            }

            CreateAndLaunchNewGame(displayName);
        }

        private void OnOverwriteConfirm()
        {
            _overwritePanel.SetActive(false);
            if (!string.IsNullOrWhiteSpace(_pendingNewGameName))
            {
                // Delete the existing game's directory, then create a fresh one with the same name.
                var folder = GameSaveService.GetGameFolder();
                var games = folder.EnumerateGames();
                foreach (var game in games)
                {
                    if (string.Equals(game.Info.Name, _pendingNewGameName, System.StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            folder.DeleteGame(game.Slug);
                        }
                        catch (System.Exception ex)
                        {
                            Debug.LogWarning("[Periapsis.StartMenuUI] Failed to delete old game: " + ex.Message);
                        }
                        break;
                    }
                }
                CreateAndLaunchNewGame(_pendingNewGameName);
                _pendingNewGameName = null;
            }
        }

        private void OnOverwriteCancel()
        {
            _overwritePanel.SetActive(false);
            _pendingNewGameName = null;
            // Return to the new game name prompt so the player can pick a different name
            _newGamePanel.SetActive(true);
            _newGameNameField.ActivateInputField();
        }

        private void CreateAndLaunchNewGame(string displayName)
        {
            var folder = GameSaveService.GetGameFolder();
            var slug = folder.CreateGame(displayName);
            Debug.Log($"[Periapsis.StartMenuUI] Created new game: {displayName}, slug={slug}");
            HandOffToNewGame(slug);
        }

        private void OnNewGameCancel()
        {
            _newGamePanel.SetActive(false);
        }

        // Plan 060: two-level load — first show games, then save points of selected game.
        private string _selectedGameSlug;

        private void OnLoadClicked()
        {
            _loadPanelOpen = !_loadPanelOpen;
            _loadPanel.SetActive(_loadPanelOpen);
            _selectedGameSlug = null;

            if (_loadPanelOpen)
                RefreshLoadList();
        }

        private void RefreshLoadList()
        {
            // Clear existing list
            foreach (Transform child in _loadListContent)
                Destroy(child.gameObject);

            _loadErrorText.text = "";

            var folder = GameSaveService.GetGameFolder();
            var games = folder.EnumerateGames();
            Debug.Log($"[Periapsis.StartMenuUI] RefreshLoadList: found {games.Count} game(s)");

            if (string.IsNullOrEmpty(_selectedGameSlug))
            {
                // Level 1: show games
                if (games.Count == 0)
                {
                    ShowEmptyLoadMessage("No saved games");
                }
                else
                {
                    foreach (var game in games)
                    {
                        AddGameButton(game);
                    }
                }
            }
            else
            {
                // Level 2: show save points of selected game
                var game = folder.TryGetGame(_selectedGameSlug);
                if (game == null)
                {
                    ShowEmptyLoadMessage("Game not found");
                    _selectedGameSlug = null;
                }
                else
                {
                    // Back button
                    AddBackButton();

                    var saves = folder.ListSavePoints(_selectedGameSlug);
                    if (saves.Count == 0)
                    {
                        ShowEmptyLoadMessage("No save points in " + game.Info.Name);
                    }
                    else
                    {
                        foreach (var save in saves)
                        {
                            AddSavePointButton(save, game.Info.Name);
                        }
                    }
                }
            }

            Canvas.ForceUpdateCanvases();
        }

        private void ShowEmptyLoadMessage(string message)
        {
            var emptyGo = new GameObject("EmptyLabel");
            emptyGo.transform.SetParent(_loadListContent, false);
            var emptyText = emptyGo.AddComponent<TextMeshProUGUI>();
            emptyText.text = message;
            emptyText.font = TMP_Settings.defaultFontAsset;
            emptyText.fontSize = 12;
            emptyText.color = new Color(0.7f, 0.7f, 0.7f, 0.8f);
            emptyText.alignment = TextAlignmentOptions.Center;
            emptyText.raycastTarget = false;
            var emptyRect = emptyGo.GetComponent<RectTransform>();
            emptyRect.sizeDelta = new Vector2(0f, 30f);
        }

        private void AddBackButton()
        {
            var go = new GameObject("BackButton");
            go.transform.SetParent(_loadListContent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, 30f);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.2f, 0.2f, 0.25f, 1f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = "← Back to games";
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 12;
            text.color = new Color(0.8f, 0.8f, 1f);
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            button.onClick.AddListener(() => { _selectedGameSlug = null; RefreshLoadList(); });
        }

        private void AddGameButton(Periapsis.Sim.Save.GameEntry game)
        {
            var row = new GameObject(game.Info.Name + "_Row");
            row.transform.SetParent(_loadListContent, false);
            var rowRect = row.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0f, 54f);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 4;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;

            // Game button (fills remaining width)
            var go = new GameObject(game.Info.Name);
            go.transform.SetParent(row.transform, false);
            var saveLayoutElem = go.AddComponent<LayoutElement>();
            saveLayoutElem.flexibleWidth = 1;
            saveLayoutElem.minHeight = 54;
            var img = go.AddComponent<Image>();
            img.color = new Color(0.25f, 0.25f, 0.25f, 1f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            var displayText = BuildGameDisplayText(game);

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = displayText;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 11;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(5f, 4f);
            textRect.offsetMax = new Vector2(-5f, -4f);

            var capturedSlug = game.Slug;
            button.onClick.AddListener(() => { _selectedGameSlug = capturedSlug; RefreshLoadList(); });

            // Delete (X) button — deletes the entire game
            var deleteGo = new GameObject("DeleteButton");
            deleteGo.transform.SetParent(row.transform, false);
            var deleteLayoutElem = deleteGo.AddComponent<LayoutElement>();
            deleteLayoutElem.preferredWidth = 32;
            deleteLayoutElem.flexibleWidth = 0;
            deleteLayoutElem.minHeight = 54;
            var deleteImg = deleteGo.AddComponent<Image>();
            deleteImg.color = new Color(0.35f, 0.18f, 0.18f, 1f);
            var deleteButton = deleteGo.AddComponent<Button>();
            deleteButton.targetGraphic = deleteImg;
            var xText = CreateText(deleteGo.transform, "X", "X", 16, FontStyles.Bold, new Color(0.9f, 0.4f, 0.4f, 1f));
            var xRect = xText.GetComponent<RectTransform>();
            xRect.anchorMin = Vector2.zero;
            xRect.anchorMax = Vector2.one;
            xRect.sizeDelta = Vector2.zero;
            xText.raycastTarget = false;

            var capturedSlugForDelete = game.Slug;
            deleteButton.onClick.AddListener(() => OnDeleteGameClicked(capturedSlugForDelete));
        }

        private void AddSavePointButton(Periapsis.Sim.Save.SavePointEntry save, string gameName)
        {
            var row = new GameObject(save.Name + "_Row");
            row.transform.SetParent(_loadListContent, false);
            var rowRect = row.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(0f, 54f);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 4;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;

            var go = new GameObject(save.Name);
            go.transform.SetParent(row.transform, false);
            var saveLayoutElem = go.AddComponent<LayoutElement>();
            saveLayoutElem.flexibleWidth = 1;
            saveLayoutElem.minHeight = 54;
            var img = go.AddComponent<Image>();
            img.color = new Color(0.22f, 0.22f, 0.28f, 1f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;

            var displayText = BuildSavePointDisplayText(save, gameName);

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = displayText;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 11;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(5f, 4f);
            textRect.offsetMax = new Vector2(-5f, -4f);

            var capturedSlug = _selectedGameSlug;
            var capturedName = save.Name;
            button.onClick.AddListener(() => OnLoadSavePointClicked(capturedSlug, capturedName));

            // Delete (X) button — deletes just this save point
            var deleteGo = new GameObject("DeleteButton");
            deleteGo.transform.SetParent(row.transform, false);
            var deleteLayoutElem = deleteGo.AddComponent<LayoutElement>();
            deleteLayoutElem.preferredWidth = 32;
            deleteLayoutElem.flexibleWidth = 0;
            deleteLayoutElem.minHeight = 54;
            var deleteImg = deleteGo.AddComponent<Image>();
            deleteImg.color = new Color(0.35f, 0.18f, 0.18f, 1f);
            var deleteButton = deleteGo.AddComponent<Button>();
            deleteButton.targetGraphic = deleteImg;
            var xText = CreateText(deleteGo.transform, "X", "X", 16, FontStyles.Bold, new Color(0.9f, 0.4f, 0.4f, 1f));
            var xRect = xText.GetComponent<RectTransform>();
            xRect.anchorMin = Vector2.zero;
            xRect.anchorMax = Vector2.one;
            xRect.sizeDelta = Vector2.zero;
            xText.raycastTarget = false;

            var capturedSlugForDelete = _selectedGameSlug;
            var capturedNameForDelete = save.Name;
            deleteButton.onClick.AddListener(() => OnDeleteSavePointClicked(capturedSlugForDelete, capturedNameForDelete));
        }

        private void OnDeleteGameClicked(string slug)
        {
            Debug.Log($"[Periapsis.StartMenuUI] Deleting game: {slug}");
            try
            {
                var folder = GameSaveService.GetGameFolder();
                folder.DeleteGame(slug);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Periapsis.StartMenuUI] Failed to delete game: " + ex.Message);
            }
            RefreshLoadList();
            RefreshResumeButton();
        }

        private void OnDeleteSavePointClicked(string slug, string savePointName)
        {
            Debug.Log($"[Periapsis.StartMenuUI] Deleting save point: {savePointName} in {slug}");
            try
            {
                var folder = GameSaveService.GetGameFolder();
                folder.DeleteSavePoint(slug, savePointName);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Periapsis.StartMenuUI] Failed to delete save point: " + ex.Message);
            }
            RefreshLoadList();
            RefreshResumeButton();
        }

        private string BuildGameDisplayText(Periapsis.Sim.Save.GameEntry game)
        {
            var name = game.Info.Name;
            var lastPlayed = FormatRealTimestamp(game.Info.LastPlayed);
            var folder = GameSaveService.GetGameFolder();
            var saves = folder.ListSavePoints(game.Slug);
            return $"{name}\n{lastPlayed}  |  {saves.Count} save{(saves.Count != 1 ? "s" : "")}";
        }

        private string BuildSavePointDisplayText(Periapsis.Sim.Save.SavePointEntry save, string gameName)
        {
            if (save?.Meta == null)
                return save?.Name ?? "(Unknown)";

            var name = save.Name;
            var ut = FormatInGameTime(save.Meta.UniversalTime);
            var timestamp = FormatRealTimestamp(save.Meta.WriteTime);
            var vesselCount = save.Meta.VesselCount;

            return $"{name}\n{ut}  |  {timestamp}  |  {vesselCount} vessel{(vesselCount != 1 ? "s" : "")}";
        }

        private string FormatInGameTime(double universalTime)
        {
            // 86400 s/day is a DISPLAY choice, not a simulated constant: neither sim/ nor data/
            // defines a day length, so there is no existing convention this contradicts. If a
            // calendar with the home body's real rotation period is introduced later, this is the
            // one place the Load list reads it from.
            var days = (int)(universalTime / 86400.0);
            var seconds = universalTime % 86400.0;
            var hours = (int)(seconds / 3600.0);
            var minutes = (int)((seconds % 3600.0) / 60.0);

            return $"Day {days} {hours:D2}:{minutes:D2}";
        }

        private string FormatRealTimestamp(string isoTimestamp)
        {
            // isoTimestamp is ISO 8601 format; parse and format it nicely
            if (string.IsNullOrEmpty(isoTimestamp))
                return "(unknown)";

            // Invariant culture + RoundtripKind, matching how GameSave writes this with
            // ToString("O"). Plain TryParse is culture-sensitive and discards the UTC designator,
            // so it can misread the value or fail outright depending on the machine's locale.
            // Displayed in the player's local time, since this is the real-world "when did I save
            // this" column rather than a sortable key.
            System.DateTime dt;
            if (System.DateTime.TryParse(
                    isoTimestamp,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out dt))
            {
                return dt.ToLocalTime().ToString(
                    "yyyy-MM-dd HH:mm:ss",
                    System.Globalization.CultureInfo.InvariantCulture);
            }

            return isoTimestamp;
        }

        private void OnLoadSavePointClicked(string gameSlug, string savePointName)
        {
            _loadPanel.SetActive(false);
            _loadPanelOpen = false;

            Debug.Log($"[Periapsis.StartMenuUI] Loading save point: {savePointName} from game {gameSlug}");

            HandOffToLoadedGame(gameSlug, savePointName);
        }

        private void OnLoadClose()
        {
            _loadPanel.SetActive(false);
            _loadPanelOpen = false;
        }

        private void OnSettings()
        {
            if (_settingsPane != null)
            {
                _settingsPane.Toggle();
            }
            else
            {
                Debug.LogWarning("[Periapsis.StartMenuUI] SettingsPaneUI not available.");
            }
        }

        private void OnExit()
        {
            Debug.Log("[Periapsis.StartMenuUI] Exit button clicked.");
            #if UNITY_EDITOR
            EditorApplication.isPlaying = false;
            #else
            Application.Quit();
            #endif
        }

        // ===== WORLD-SCENE HANDOFF =====
        // The menu is the SOLE producer of a world-entry intent: the loader stopped setting one
        // when the flow became loader -> menu -> world. Each of these records the active slot,
        // sets the intent, and loads the world scene directly — the pipeline has already run, so
        // none of them re-enter the loader.

        /// <summary>
        /// Resume: enter the world scene from the most recently written save of the newest game.
        /// </summary>
        private void HandOffToResume(string gameSlug, string savePointName)
        {
            Debug.Log($"[Periapsis.StartMenuUI] Resuming: game={gameSlug}, save={savePointName}");
            WorldState.ActiveGameSlug = gameSlug;
            WorldState.ActiveSavePointName = savePointName;
            var folder = GameSaveService.GetGameFolder();
            folder.TouchLastPlayed(gameSlug);
            EditorLaunchHandoff.RequestResume(gameSlug, savePointName);
            SceneManager.LoadScene("WorldScene");
        }

        /// <summary>
        /// New Game: enter the space centre with a fresh world, against a freshly created game.
        /// </summary>
        private void HandOffToNewGame(string gameSlug)
        {
            Debug.Log($"[Periapsis.StartMenuUI] Starting new game: {gameSlug}");
            WorldState.ActiveGameSlug = gameSlug;
            WorldState.ActiveSavePointName = null;
            var folder = GameSaveService.GetGameFolder();
            folder.TouchLastPlayed(gameSlug);
            EditorLaunchHandoff.RequestSpaceCenter();
            SceneManager.LoadScene("WorldScene");
        }

        /// <summary>
        /// Load: enter the world scene from the save point the player picked out of the list.
        /// </summary>
        private void HandOffToLoadedGame(string gameSlug, string savePointName)
        {
            Debug.Log($"[Periapsis.StartMenuUI] Loading: game={gameSlug}, save={savePointName}");
            WorldState.ActiveGameSlug = gameSlug;
            WorldState.ActiveSavePointName = savePointName;
            var folder = GameSaveService.GetGameFolder();
            folder.TouchLastPlayed(gameSlug);
            EditorLaunchHandoff.RequestResume(gameSlug, savePointName);
            SceneManager.LoadScene("WorldScene");
        }

        // ===== UI HELPER METHODS (copied pattern from PathPickerUI) =====

        private TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            string content,
            float fontSize,
            FontStyles style,
            Color color)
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
            text.color = color;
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
            // flexibleHeight MUST stay 0. PathPickerUI sets it to 1, but its buttons sit in a
            // content-sized panel; here the column is a fixed 640px tall, and five flexible
            // children split all the leftover space between them — which rendered ~130px-tall
            // buttons and squeezed the header out of the layout entirely.
            layout.flexibleHeight = 0;
            layout.minHeight = 38;
            layout.preferredHeight = 38;
            var img = go.AddComponent<Image>();
            img.sprite = DefaultButtonSprite;
            img.color = new Color(0.3f, 0.3f, 0.3f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            var text = CreateText(go.transform, "Text", label, 14, FontStyles.Normal, Color.white);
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
