// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections.Generic;
using Periapsis.UnityIntegration.Ui;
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

        /// <summary>Width of the menu column (title and button panel). [H] our choice.</summary>
        public const float MenuWidth = 420f;

        /// <summary>Menu column's left inset from the screen edge. [H] our choice.</summary>
        public const float MenuLeft = 96f;

        private void BuildUI()
        {
            var canvasGo = UiKit.Canvas("StartMenuCanvas", UiLayers.StartMenu);

            // Column: game title and tagline on the open scene, then the button panel. Vertically
            // centred on the left; height follows content.
            var column = UiKit.Column(canvasGo.transform, "MenuColumn", 0f, UiTheme.Pad);
            column.anchorMin = new Vector2(0f, 0.5f);
            column.anchorMax = new Vector2(0f, 0.5f);
            column.pivot = new Vector2(0f, 0.5f);
            column.anchoredPosition = new Vector2(MenuLeft, 0f);
            column.sizeDelta = new Vector2(MenuWidth, 0f);
            column.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var header = UiKit.Label(column, "Header", ProductName, UiTheme.FontDisplay, UiTheme.Text,
                TextAlignmentOptions.BottomLeft);
            header.fontStyle = FontStyles.Bold;
            header.characterSpacing = 4f;
            var subtitle = UiKit.Label(column, "Subtitle", SubtitleText, UiTheme.FontBody, UiTheme.TextDim,
                TextAlignmentOptions.TopLeft);
            subtitle.margin = new Vector4(2f, 0f, 0f, UiTheme.Pad3);

            // Button panel: the shared panel look, flat rows inside.
            var panel = UiKit.Panel(column, "MenuPanel", Vector2.zero);
            var rows = panel.AddComponent<VerticalLayoutGroup>();
            var pad = (int)UiTheme.Pad;
            rows.padding = new RectOffset(pad, pad, pad, pad);
            rows.spacing = 2f;
            rows.childControlWidth = true;
            rows.childControlHeight = true;
            rows.childForceExpandWidth = true;
            rows.childForceExpandHeight = false;

            _resumeButton = UiKit.MenuItem(panel.transform, "ResumeButton", "Resume");
            _resumeButton.onClick.AddListener(OnResume);
            _newGameButton = UiKit.MenuItem(panel.transform, "NewGameButton", "New Game");
            _newGameButton.onClick.AddListener(OnNewGameClicked);
            _loadButton = UiKit.MenuItem(panel.transform, "LoadButton", "Load");
            _loadButton.onClick.AddListener(OnLoadClicked);
            _settingsButton = UiKit.MenuItem(panel.transform, "SettingsButton", "Settings");
            _settingsButton.onClick.AddListener(OnSettings);
            UiKit.Divider(panel.transform);
            _exitButton = UiKit.MenuItem(panel.transform, "ExitButton", "Exit");
            _exitButton.onClick.AddListener(OnExit);

            BuildNewGamePanel(canvasGo.transform);
            BuildLoadPanel(canvasGo.transform);
            BuildOverwritePanel(canvasGo.transform);
        }

        /// <summary>New-game dialog width in canvas units. [H] our choice.</summary>
        public const float NewGameDialogWidth = 460f;

        /// <summary>Load dialog width in canvas units. [H] our choice.</summary>
        public const float LoadDialogWidth = 560f;

        /// <summary>Height of the load list before it scrolls. [H] our choice.</summary>
        public const float LoadListHeight = 420f;

        /// <summary>Height of one game or save row in the load list. [H] our choice.</summary>
        public const float LoadRowHeight = 60f;

        /// <summary>Side of the square delete button on a load-list row. [H] our choice.</summary>
        public const float DeleteButtonSize = 30f;

        /// <summary>Overwrite-confirm dialog width in canvas units. [H] our choice.</summary>
        public const float ConfirmDialogWidth = 440f;

        private void BuildNewGamePanel(Transform canvasTransform)
        {
            _newGamePanel = UiKit.Dialog(canvasTransform, "NewGamePanel", "New Game", NewGameDialogWidth,
                out var content);

            UiKit.Label(content, "NameLabel", "Name", UiTheme.FontSmall, UiTheme.TextDim,
                TextAlignmentOptions.MidlineLeft);
            _newGameNameField = UiKit.InputField(content, "NameInput", "New Game");
            _newGameNameField.contentType = TMP_InputField.ContentType.Standard;

            var row = UiKit.ButtonRow(content);
            UiKit.Button(row, "ConfirmButton", "Create").onClick.AddListener(OnNewGameConfirm);
            UiKit.Button(row, "CancelButton", "Cancel").onClick.AddListener(OnNewGameCancel);

            _newGamePanel.SetActive(false);
        }

        private void BuildLoadPanel(Transform canvasTransform)
        {
            _loadPanel = UiKit.Dialog(canvasTransform, "LoadPanel", "Load Game", LoadDialogWidth,
                out var content);

            var (scrollRoot, listContent) = UiKit.ScrollList(content, "ScrollView", spacing: UiTheme.Pad);
            var scrollLe = scrollRoot.AddComponent<LayoutElement>();
            scrollLe.preferredHeight = LoadListHeight;
            scrollLe.flexibleWidth = 1f;
            scrollRoot.GetComponent<Image>().color = UiTheme.InputBg;
            _loadListContent = listContent;

            _loadErrorText = UiKit.Label(content, "ErrorText", "", UiTheme.FontSmall, UiTheme.Danger,
                TextAlignmentOptions.TopLeft);

            var row = UiKit.ButtonRow(content);
            UiKit.Button(row, "CloseButton", "Close").onClick.AddListener(OnLoadClose);

            _loadPanel.SetActive(false);
        }

        private void BuildOverwritePanel(Transform canvasTransform)
        {
            _overwritePanel = UiKit.Dialog(canvasTransform, "OverwritePanel", "Overwrite", ConfirmDialogWidth,
                out var content);

            UiKit.Label(content, "PromptText", "A save with this name already exists. Overwrite?",
                UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.Center);

            var row = UiKit.ButtonRow(content);
            var overwrite = UiKit.Button(row, "OverwriteButton", "Overwrite");
            UiKit.Danger(overwrite);
            overwrite.onClick.AddListener(OnOverwriteConfirm);
            UiKit.Button(row, "CancelButton", "Cancel").onClick.AddListener(OnOverwriteCancel);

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

        /// <summary>
        /// Close every start-menu dialog (New Game, Load, overwrite confirm, Settings), so opening
        /// one from the menu never leaves another open behind it.
        /// </summary>
        private void CloseDialogs()
        {
            _newGamePanel.SetActive(false);
            _overwritePanel.SetActive(false);
            _loadPanelOpen = false;
            _loadPanel.SetActive(false);
            if (_settingsPane != null && _settingsPane.IsVisible)
                _settingsPane.Hide();
        }

        private void OnNewGameClicked()
        {
            CloseDialogs();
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
            var open = !_loadPanelOpen;
            CloseDialogs();
            _loadPanelOpen = open;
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
            var label = UiKit.Label(_loadListContent, "EmptyLabel", message, UiTheme.FontBody, UiTheme.TextDim,
                TextAlignmentOptions.Center);
            label.gameObject.AddComponent<LayoutElement>().minHeight = LoadRowHeight;
        }

        private void AddBackButton()
        {
            var button = UiKit.Button(_loadListContent, "BackButton", "← Back to games");
            button.onClick.AddListener(() => { _selectedGameSlug = null; RefreshLoadList(); });
        }

        private void AddGameButton(Periapsis.Sim.Save.GameEntry game)
        {
            var slug = game.Slug;
            LoadRow(game.Info.Name, BuildGameDisplayText(game),
                () => { _selectedGameSlug = slug; RefreshLoadList(); },
                () => OnDeleteGameClicked(slug));
        }

        private void AddSavePointButton(Periapsis.Sim.Save.SavePointEntry save, string gameName)
        {
            var slug = _selectedGameSlug;
            var name = save.Name;
            LoadRow(save.Name, BuildSavePointDisplayText(save, gameName),
                () => OnLoadSavePointClicked(slug, name),
                () => OnDeleteSavePointClicked(slug, name));
        }

        /// <summary>One load-list row: a wide button with the entry's text, and a delete × beside it.</summary>
        private void LoadRow(string name, string text, UnityEngine.Events.UnityAction onClick,
            UnityEngine.Events.UnityAction onDelete)
        {
            var row = new GameObject(name + "_Row");
            row.transform.SetParent(_loadListContent, false);
            row.AddComponent<RectTransform>();
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = UiTheme.Pad;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            // Not forced: the entry fills the row height, the delete button stays square and centred.
            h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            var rowLe = row.AddComponent<LayoutElement>();
            rowLe.minHeight = LoadRowHeight;
            rowLe.preferredHeight = LoadRowHeight;

            var button = UiKit.MenuItem(row.transform, name, "");
            var buttonLe = button.GetComponent<LayoutElement>();
            buttonLe.flexibleWidth = 1f;
            buttonLe.minHeight = LoadRowHeight;
            buttonLe.preferredHeight = LoadRowHeight;
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = UiTheme.FontSmall;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.rectTransform.offsetMin = new Vector2(UiTheme.Pad2, UiTheme.Pad);
            label.rectTransform.offsetMax = new Vector2(-UiTheme.Pad2, -UiTheme.Pad);
            button.onClick.AddListener(onClick);

            var delete = UiKit.Button(row.transform, "DeleteButton", "×");
            var deleteLe = delete.GetComponent<LayoutElement>();
            deleteLe.flexibleWidth = 0f;
            deleteLe.minWidth = DeleteButtonSize;
            deleteLe.preferredWidth = DeleteButtonSize;
            deleteLe.minHeight = DeleteButtonSize;
            deleteLe.preferredHeight = DeleteButtonSize;
            delete.GetComponentInChildren<TextMeshProUGUI>().fontSize = UiTheme.FontBody;
            UiKit.Danger(delete);
            delete.onClick.AddListener(onDelete);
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
                var open = !_settingsPane.IsVisible;
                CloseDialogs();
                if (open)
                    _settingsPane.Show();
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

        // ===== UI HELPER METHODS =====

    }
}
