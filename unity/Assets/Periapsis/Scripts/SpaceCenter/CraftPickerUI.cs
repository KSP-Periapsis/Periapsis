// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Modal craft picker window: opens when the pad is clicked, lists saved craft
    /// files from the active game's Ships/VAB folder, and loads a selected craft onto the
    /// pad to enter flight. Built as a <see cref="UiWindow"/> managed by <see cref="UiWindows"/>
    /// (plan 073b coherent UI).
    ///
    /// Hidden by default; re-scans the directory every time it is shown (user may have just
    /// saved from the editor). Closed via the × button or Cancel. Auto-hides if the world
    /// mode changes away from Space Center.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class CraftPickerUI : MonoBehaviour
    {
        /// <summary>Picker width in canvas units (1920×1080 reference). [H] our choice.</summary>
        public const float WindowWidth = 720f;

        /// <summary>Height of the craft list before it scrolls. [H] our choice.</summary>
        public const float ListHeight = 520f;

        /// <summary>Height of one craft entry. [H] our choice.</summary>
        public const float EntryHeight = 72f;

        private DemoFreePlayHost _host;
        private UiWindow _window;
        private Transform _contentTransform;
        private bool _isOpen;

        /// <summary>
        /// True while the picker is showing.
        /// </summary>
        public static bool IsOpen { get; private set; }

        void Start()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void Update()
        {
            // Auto-hide if we left Space Center mode (e.g., craft loaded and entered flight).
            if (_isOpen && WorldState.CurrentMode != WorldMode.SpaceCenter)
            {
                Hide();
            }

            // Detect close via the window's × button (CloseRequested is set by UiWindow).
            if (_isOpen && _window != null && _window.CloseRequested)
            {
                // UiWindows.Update will destroy the window this frame; just reset our state.
                _isOpen = false;
                IsOpen = false;
                _window = null;
            }
        }

        void OnDestroy()
        {
            // A scene unload while the picker is open would otherwise leave the static latched true.
            if (_isOpen)
            {
                _isOpen = false;
                IsOpen = false;
            }
        }

        /// <summary>Show the picker, re-scanning the craft directory.</summary>
        public void Show()
        {
            // Close any existing window first.
            if (_window != null)
            {
                UiWindows.Close(_window);
                _window = null;
            }

            _window = UiWindows.Open("Load Craft", "craft-picker", WindowWidth,
                null, maxPerKind: 1, pinnable: false, modal: true);

            if (_window == null) return;

            BuildContent();

            _isOpen = true;
            IsOpen = true;
            RefreshCraftList();
        }

        /// <summary>Hide the picker.</summary>
        public void Hide()
        {
            if (_window != null)
            {
                UiWindows.Close(_window);
                _window = null;
            }
            _contentTransform = null;
            _isOpen = false;
            IsOpen = false;
        }

        /// <summary>Build the content area: scroll list + Cancel button.</summary>
        private void BuildContent()
        {
            if (_window == null) return;
            var content = _window.Content;

            // Scroll list for craft entries
            var (scrollRoot, scrollContent) = UiKit.ScrollList(content, "CraftScroll", spacing: UiTheme.Pad);
            var scrollLe = scrollRoot.AddComponent<LayoutElement>();
            scrollLe.flexibleWidth = 1f;
            scrollLe.preferredHeight = ListHeight;
            _contentTransform = scrollContent;

            // Cancel button at the bottom
            var cancelBtn = UiKit.Button(content, "CancelButton", "Cancel");
            cancelBtn.onClick.AddListener(Hide);
        }

        /// <summary>Scan the craft directory and rebuild the entry buttons.</summary>
        public void RefreshCraftList()
        {
            if (_contentTransform == null) return;

            // Destroy previous entry buttons.
            foreach (Transform child in _contentTransform)
                Destroy(child.gameObject);

            // Plan 060: list from the active game's Ships/VAB/ folder.
            var craftDir = GameSaveService.GetGameFolder().ShipsVabPath(GameSaveService.EnsureActiveGame());

            // If directory doesn't exist, show "No saved craft" message.
            if (!Directory.Exists(craftDir))
            {
                ShowEmptyMessage();
                return;
            }

            var craftFiles = Directory.GetFiles(craftDir, "*.craft");

            if (craftFiles.Length == 0)
            {
                ShowEmptyMessage();
                return;
            }

            // Sort by last-write time, newest first.
            var sortedFiles = craftFiles
                .OrderByDescending(f => File.GetLastWriteTime(f))
                .ToList();

            foreach (var craftPath in sortedFiles)
            {
                CreateCraftButton(craftPath);
            }
        }

        /// <summary>Create a single craft entry button.</summary>
        private void CreateCraftButton(string absoluteCraftPath)
        {
            if (_contentTransform == null) return;

            var fileName = Path.GetFileNameWithoutExtension(absoluteCraftPath);
            var lastModified = File.GetLastWriteTime(absoluteCraftPath);

            // Root button container
            var buttonGo = new GameObject(fileName);
            buttonGo.transform.SetParent(_contentTransform, false);
            var buttonRect = buttonGo.AddComponent<RectTransform>();
            buttonRect.sizeDelta = new Vector2(0f, EntryHeight);

            // Visual background
            var img = buttonGo.AddComponent<Image>();
            img.sprite = UiKit.DefaultButtonSprite;
            img.color = Color.white; // the ColorBlock below carries the face colours

            // Button component with themed colours
            var button = buttonGo.AddComponent<Button>();
            button.targetGraphic = img;
            var colors = button.colors;
            colors.normalColor = UiTheme.ButtonIdle;
            colors.highlightedColor = UiTheme.ButtonHover;
            colors.pressedColor = UiTheme.ButtonPressed;
            colors.disabledColor = UiTheme.ButtonDisabled;
            colors.fadeDuration = 0.1f;
            button.colors = colors;

            // Closure to capture craft path for the click handler.
            var path = absoluteCraftPath;
            button.onClick.AddListener(() => OnCraftSelected(path));

            // Layout element to set height
            var layoutElem = buttonGo.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = EntryHeight;
            layoutElem.flexibleWidth = 1f;

            // Container for text (name + time) stacked vertically
            var textContainerGo = new GameObject("TextContainer");
            textContainerGo.transform.SetParent(buttonGo.transform, false);
            var textContainerRect = textContainerGo.AddComponent<RectTransform>();
            textContainerRect.anchorMin = new Vector2(0f, 0f);
            textContainerRect.anchorMax = new Vector2(1f, 1f);
            textContainerRect.offsetMin = new Vector2(12f, 0f);
            textContainerRect.offsetMax = new Vector2(-12f, 0f);

            var verticalLayout = textContainerGo.AddComponent<VerticalLayoutGroup>();
            verticalLayout.childControlWidth = true;
            verticalLayout.childControlHeight = true;
            verticalLayout.childForceExpandWidth = true;
            verticalLayout.childForceExpandHeight = false;
            verticalLayout.childAlignment = TextAnchor.MiddleLeft;

            // Craft name text (larger)
            var nameGo = new GameObject("Name");
            nameGo.transform.SetParent(textContainerGo.transform, false);
            var nameText = nameGo.AddComponent<TextMeshProUGUI>();
            nameText.text = fileName;
            nameText.font = TMP_Settings.defaultFontAsset;
            nameText.fontSize = UiTheme.FontTitle;
            nameText.raycastTarget = false;
            nameText.color = UiTheme.Text;
            nameText.alignment = TextAlignmentOptions.Left;

            var nameLayoutElem = nameGo.AddComponent<LayoutElement>();
            nameLayoutElem.preferredHeight = UiTheme.FontTitle + UiTheme.Pad;
            nameLayoutElem.flexibleWidth = 1f;

            // Last modified time text (smaller)
            var timeGo = new GameObject("Time");
            timeGo.transform.SetParent(textContainerGo.transform, false);
            var timeText = timeGo.AddComponent<TextMeshProUGUI>();
            timeText.text = lastModified.ToString("yyyy-MM-dd HH:mm");
            timeText.font = TMP_Settings.defaultFontAsset;
            timeText.fontSize = UiTheme.FontSmall;
            timeText.color = UiTheme.TextDim;
            timeText.raycastTarget = false;
            timeText.alignment = TextAlignmentOptions.Left;

            var timeLayoutElem = timeGo.AddComponent<LayoutElement>();
            timeLayoutElem.preferredHeight = UiTheme.FontSmall + UiTheme.Pad;
            timeLayoutElem.flexibleWidth = 1f;
        }

        /// <summary>Show "No saved craft" message when directory is empty or missing.</summary>
        private void ShowEmptyMessage()
        {
            if (_contentTransform == null) return;

            var messageGo = new GameObject("NoCraftMessage");
            messageGo.transform.SetParent(_contentTransform, false);
            var messageRect = messageGo.AddComponent<RectTransform>();
            messageRect.sizeDelta = new Vector2(0f, 150f);

            var messageText = messageGo.AddComponent<TextMeshProUGUI>();
            messageText.text = "No saved craft — build one in the assembly building.";
            messageText.font = TMP_Settings.defaultFontAsset;
            messageText.fontSize = UiTheme.FontBody;
            messageText.color = UiTheme.TextDim;
            messageText.alignment = TextAlignmentOptions.Center;
            messageText.raycastTarget = false;

            var layoutElem = messageGo.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = 150f;
            layoutElem.flexibleWidth = 1f;
        }

        /// <summary>Handle craft selection: load it and enter flight.</summary>
        private void OnCraftSelected(string craftPath)
        {
            Hide();

            // Report the not-ready case instead of returning silently. Clicking an entry before the
            // session exists (entering WorldScene directly, or before boot finishes) otherwise looks
            // like the picker is simply broken: the panel closes and nothing happens.
            if (_host == null || _host.Session == null)
            {
                Debug.LogWarning(
                    "[Periapsis] Craft picker: cannot launch yet — " +
                    (_host == null ? "no DemoFreePlayHost" : "session not created") +
                    ". Craft was: " + craftPath);
                return;
            }

            Debug.Log($"[Periapsis] Loading craft: {craftPath}");
            // Always the pad: this picker only opens from OnPadClicked (the pad marker), so it
            // must launch to the pad regardless of WorldState.LastLaunchSite.
            _host.SpawnVesselFromPath(craftPath, Periapsis.UnityIntegration.LaunchSite.Pad);
        }
    }
}
