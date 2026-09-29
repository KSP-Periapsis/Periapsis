// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Runtime-built craft picker panel: opens when the pad is clicked, lists saved craft
    /// files from the active game's Ships/VAB folder, and loads a selected craft onto the
    /// pad to enter flight (plan 023a testing convenience).
    ///
    /// Hidden by default; re-scans the directory every time it is shown (user may have just
    /// saved from the editor). Escape and the Cancel button close it. Auto-hides if the world
    /// mode changes away from Space Center.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class CraftPickerUI : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private GameObject _canvasGo;
        private GameObject _panelGo;
        private Transform _contentTransform;
        private bool _built;
        private bool _isOpen;

        /// <summary>
        /// True while the picker is showing. Public because Escape has more than one listener in
        /// this scene: <c>SettingsUI</c> toggles the settings panel on every Escape press, so without
        /// this the same keystroke that closes the picker also opens settings — over the top of it,
        /// since settings renders at sorting order 100 against the picker's 40.
        /// </summary>
        public static bool IsOpen { get; private set; }

        /// <summary>
        /// <see cref="Time.frameCount"/> of the frame in which the picker consumed an Escape press,
        /// or -1.
        /// <para>
        /// Needed in addition to <see cref="IsOpen"/> because MonoBehaviour Update order is not
        /// defined: if the picker runs first it has already cleared <see cref="IsOpen"/> by the time
        /// another listener checks, and that listener would act on the same keystroke. A listener must
        /// therefore ignore Escape when <see cref="IsOpen"/> is set <i>or</i> when this equals the
        /// current frame.
        /// </para>
        /// </summary>
        public static int EscapeConsumedFrame { get; private set; } = -1;

        void Start()
        {
            _host = GetComponent<DemoFreePlayHost>();
            EnsureBuilt();
        }

        void Update()
        {
            // Auto-hide if we left Space Center mode (e.g., craft loaded and entered flight).
            if (_isOpen && WorldState.CurrentMode != WorldMode.SpaceCenter)
            {
                Hide();
            }

            // Escape key closes the picker.
            if (_isOpen)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard[InputBindings.Ui.CloseCraftPicker].wasPressedThisFrame)
                {
                    // Record before hiding: Hide() clears IsOpen, and another listener whose Update
                    // runs later this frame needs to know the keystroke was already spent.
                    EscapeConsumedFrame = Time.frameCount;
                    Hide();
                }
            }
        }

        void OnDestroy()
        {
            // A scene unload while the picker is open would otherwise leave the static latched true
            // and permanently swallow Escape for every other listener.
            if (_isOpen)
            {
                _isOpen = false;
                IsOpen = false;
            }
        }

        /// <summary>Show the picker, re-scanning the craft directory.</summary>
        public void Show()
        {
            EnsureBuilt();
            if (_canvasGo == null) return;
            _canvasGo.SetActive(true);
            _isOpen = true;
            IsOpen = true;
            RefreshCraftList();
        }

        /// <summary>Hide the picker.</summary>
        public void Hide()
        {
            if (_canvasGo != null)
                _canvasGo.SetActive(false);
            _isOpen = false;
            IsOpen = false;
        }

        /// <summary>Scan the craft directory and rebuild the entry buttons.</summary>
        private void RefreshCraftList()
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
            buttonRect.sizeDelta = new Vector2(500f, 60f);

            // Visual background (dark)
            var img = buttonGo.AddComponent<Image>();
            img.color = new Color(0.15f, 0.15f, 0.15f, 0.8f);

            // Button component
            var button = buttonGo.AddComponent<Button>();
            button.targetGraphic = img;

            // Closure to capture craft path for the click handler.
            var path = absoluteCraftPath;
            button.onClick.AddListener(() => OnCraftSelected(path));

            // Layout element to set height
            var layoutElem = buttonGo.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = 60f;
            layoutElem.flexibleWidth = 1f;

            // Container for text (name + time) stacked vertically
            var textContainerGo = new GameObject("TextContainer");
            textContainerGo.transform.SetParent(buttonGo.transform, false);
            var textContainerRect = textContainerGo.AddComponent<RectTransform>();
            textContainerRect.anchorMin = new Vector2(0f, 0f);
            textContainerRect.anchorMax = new Vector2(1f, 1f);
            textContainerRect.offsetMin = new Vector2(8f, 0f);
            textContainerRect.offsetMax = new Vector2(-8f, 0f);

            var verticalLayout = textContainerGo.AddComponent<VerticalLayoutGroup>();
            // childControl* must be TRUE, not false: the name/time children below set
            // LayoutElement.preferredHeight and flexibleWidth, and a layout group only honours
            // those when it controls the child's size. With them off the group ignores
            // preferredHeight and uses each child's raw RectTransform size instead.
            verticalLayout.childControlWidth = true;
            verticalLayout.childControlHeight = true;
            verticalLayout.childForceExpandWidth = true;
            verticalLayout.childForceExpandHeight = false;

            // Craft name text (larger)
            var nameGo = new GameObject("Name");
            nameGo.transform.SetParent(textContainerGo.transform, false);
            var nameText = nameGo.AddComponent<TextMeshProUGUI>();
            nameText.text = fileName;
            nameText.font = TMP_Settings.defaultFontAsset;
            nameText.fontSize = 14;
            nameText.color = Color.white;
            nameText.alignment = TextAlignmentOptions.Left;

            var nameLayoutElem = nameGo.AddComponent<LayoutElement>();
            nameLayoutElem.preferredHeight = 24f;
            nameLayoutElem.flexibleWidth = 1f;

            // Last modified time text (smaller)
            var timeGo = new GameObject("Time");
            timeGo.transform.SetParent(textContainerGo.transform, false);
            var timeText = timeGo.AddComponent<TextMeshProUGUI>();
            timeText.text = lastModified.ToString("yyyy-MM-dd HH:mm");
            timeText.font = TMP_Settings.defaultFontAsset;
            timeText.fontSize = 10;
            timeText.color = new Color(0.8f, 0.8f, 0.8f, 0.8f);
            timeText.alignment = TextAlignmentOptions.Left;

            var timeLayoutElem = timeGo.AddComponent<LayoutElement>();
            timeLayoutElem.preferredHeight = 16f;
            timeLayoutElem.flexibleWidth = 1f;
        }

        /// <summary>Show "No saved craft" message when directory is empty or missing.</summary>
        private void ShowEmptyMessage()
        {
            if (_contentTransform == null) return;

            var messageGo = new GameObject("NoCraftMessage");
            messageGo.transform.SetParent(_contentTransform, false);
            var messageRect = messageGo.AddComponent<RectTransform>();
            messageRect.sizeDelta = new Vector2(500f, 100f);

            var messageText = messageGo.AddComponent<TextMeshProUGUI>();
            messageText.text = "No saved craft — build one in the assembly building.";
            messageText.font = TMP_Settings.defaultFontAsset;
            messageText.fontSize = 12;
            messageText.color = new Color(0.7f, 0.7f, 0.7f, 0.8f);
            messageText.alignment = TextAlignmentOptions.Center;
            messageText.raycastTarget = false;

            var layoutElem = messageGo.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = 100f;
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

        /// <summary>Build the runtime Canvas and panel if not already built.</summary>
        private void EnsureBuilt()
        {
            if (_built)
                return;
            _built = true;

            // Main canvas
            _canvasGo = new GameObject("CraftPickerCanvas");
            _canvasGo.transform.SetParent(transform, false);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40; // Above SpaceCenterUI (20), below SettingsUI (100)
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            _canvasGo.AddComponent<GraphicRaycaster>();

            // Semi-transparent dark background overlay (click-outside to close? No — will just hide)
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(_canvasGo.transform, false);
            var bgRect = bgGo.AddComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0f, 0f, 0f, 0.5f);

            // Panel container (centered, max width 600, max height 500)
            _panelGo = new GameObject("Panel");
            _panelGo.transform.SetParent(_canvasGo.transform, false);
            var panelRect = _panelGo.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(600f, 500f);
            var panelImg = _panelGo.AddComponent<Image>();
            panelImg.color = new Color(0.1f, 0.1f, 0.1f, 0.95f);

            // Panel title
            var titleGo = new GameObject("Title");
            titleGo.transform.SetParent(_panelGo.transform, false);
            var titleRect = titleGo.AddComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.offsetMin = new Vector2(0f, -40f);
            titleRect.offsetMax = new Vector2(0f, 0f);
            var titleText = titleGo.AddComponent<TextMeshProUGUI>();
            titleText.text = "Load Craft";
            titleText.font = TMP_Settings.defaultFontAsset;
            titleText.fontSize = 16;
            titleText.color = Color.white;
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.raycastTarget = false;

            // ScrollRect container
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(_panelGo.transform, false);
            var scrollRect = scrollGo.AddComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0f, 0f);
            scrollRect.anchorMax = new Vector2(1f, 1f);
            scrollRect.offsetMin = new Vector2(8f, 48f);
            scrollRect.offsetMax = new Vector2(-8f, -8f);

            // Clip content to the viewport. Without a mask a ScrollRect still scrolls, but the
            // entries draw outside the panel and over the rest of the screen — it does not throw,
            // it just looks broken. RectMask2D is the cheap rectangular option (no stencil buffer).
            scrollGo.AddComponent<RectMask2D>();

            var scroller = scrollGo.AddComponent<ScrollRect>();
            scroller.movementType = ScrollRect.MovementType.Clamped;
            // Vertical list: allowing horizontal drag lets the entries slide sideways for no reason.
            scroller.horizontal = false;
            scroller.vertical = true;

            var scrollImg = scrollGo.AddComponent<Image>();
            scrollImg.color = new Color(0.05f, 0.05f, 0.05f, 0.8f);

            // Scrollable content
            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = new Vector2(0f, 0f);
            _contentTransform = contentGo.transform;

            var verticalGroup = contentGo.AddComponent<VerticalLayoutGroup>();
            // See the note in the entry builder: the craft-entry buttons carry
            // LayoutElement.preferredHeight (60), so the group has to control child size for that
            // to mean anything.
            verticalGroup.childControlWidth = true;
            verticalGroup.childControlHeight = true;
            verticalGroup.childForceExpandWidth = true;
            verticalGroup.childForceExpandHeight = false;
            verticalGroup.padding = new RectOffset(4, 4, 4, 4);
            verticalGroup.spacing = 4f;

            // A ScrollRect's content must size itself to its children or there is nothing to
            // scroll: the RectTransform starts at sizeDelta 0 and a VerticalLayoutGroup does not
            // grow its own parent. Without this the list is clipped to zero height and the entries
            // are simply invisible — a silent failure, since nothing throws.
            var contentSizeFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            var layoutFitter = contentGo.AddComponent<LayoutElement>();
            layoutFitter.flexibleWidth = 1f;

            scroller.content = contentRect;
            scroller.viewport = scrollRect;

            // Scrollbar (vertical)
            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(_panelGo.transform, false);
            var scrollbarRect = scrollbarGo.AddComponent<RectTransform>();
            scrollbarRect.anchorMin = new Vector2(1f, 0f);
            scrollbarRect.anchorMax = new Vector2(1f, 1f);
            scrollbarRect.pivot = new Vector2(1f, 0.5f);
            scrollbarRect.offsetMin = new Vector2(-16f, 48f);
            scrollbarRect.offsetMax = new Vector2(0f, -8f);

            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var scrollbarImg = scrollbarGo.AddComponent<Image>();
            scrollbarImg.color = new Color(0.3f, 0.3f, 0.3f, 0.5f);
            scroller.verticalScrollbar = scrollbar;

            // Scrollbar handle
            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(scrollbarGo.transform, false);
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(16f, 20f);
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = new Color(0.5f, 0.5f, 0.5f, 0.7f);
            scrollbar.handleRect = handleRect;

            // Cancel button
            var cancelGo = new GameObject("CancelButton");
            cancelGo.transform.SetParent(_panelGo.transform, false);
            var cancelRect = cancelGo.AddComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(0.5f, 0f);
            cancelRect.anchorMax = new Vector2(0.5f, 0f);
            cancelRect.pivot = new Vector2(0.5f, 0f);
            cancelRect.offsetMin = new Vector2(-60f, 8f);
            cancelRect.offsetMax = new Vector2(60f, 40f);

            var cancelImg = cancelGo.AddComponent<Image>();
            cancelImg.color = new Color(0.3f, 0.3f, 0.3f, 0.8f);

            var cancelButton = cancelGo.AddComponent<Button>();
            cancelButton.targetGraphic = cancelImg;
            cancelButton.onClick.AddListener(Hide);

            var cancelTextGo = new GameObject("Text");
            cancelTextGo.transform.SetParent(cancelGo.transform, false);
            var cancelText = cancelTextGo.AddComponent<TextMeshProUGUI>();
            cancelText.text = "Cancel";
            cancelText.font = TMP_Settings.defaultFontAsset;
            cancelText.fontSize = 12;
            cancelText.color = Color.white;
            cancelText.alignment = TextAlignmentOptions.Center;
            cancelText.raycastTarget = false;

            // Start hidden
            _canvasGo.SetActive(false);
            _isOpen = false;
            IsOpen = false;
        }
    }
}
