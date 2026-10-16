// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Data.Cache;
using Periapsis.Data.Content;
// NOTE: do NOT add `using UnityEngine.Rendering;` here. Unity has its own
// UnityEngine.Rendering.GraphicsSettings, and importing that namespace would make every unqualified
// GraphicsSettings below ambiguous. Fully qualify it if it is ever genuinely needed.
using Periapsis.Data.Settings;
// Aliases rather than `using UnityEngine.InputSystem;`. That namespace is large (InputSystem,
// InputSettings, Pointer, Mouse, EnhancedTouch, …) and this file already sits where one more
// imported type name could collide with something in UnityEngine.UI, TMPro or Periapsis.Data.Settings
// without it being obvious which. The Controls section needs exactly two names from it, so it takes
// exactly two names from it.
using Key = UnityEngine.InputSystem.Key;
using Keyboard = UnityEngine.InputSystem.Keyboard;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Start-menu settings pane (plan 032a). Compact (~450x600), centered, scrollable, and built
    /// entirely in code at runtime — the same no-prefab pattern as <see cref="SettingsUI"/>,
    /// <see cref="PathPickerUI"/> and <see cref="StartMenuUI"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is NOT the in-flight pause menu. <see cref="SettingsUI"/> keeps that role (WorldScene,
    /// ESC); this pane is the settings surface the start menu opens, and it owns configuration that
    /// does not belong in a flight pause menu — starting with the reference install path.
    /// </para>
    /// <para>
    /// Sub-plans each occupy one tab behind a horizontal tab bar — 032b Cache, 032c Graphics
    /// and 032d Controls. The Controls section has its own internal scroll view for its 71 binding
    /// rows. The Close button stays where it is — a fixed footer OUTSIDE the tabbed content — so
    /// it remains reachable whatever tab is active.
    /// </para>
    /// </remarks>
    public class SettingsPaneUI : MonoBehaviour
    {
        // Panel geometry. Every child is positioned from these, so changing one moves the lot.
        private const float PanelWidth = 675f;
        private const float PanelHeight = 900f;
        private const float Margin = 18f;
        private const float FooterHeight = 66f;
        private const float Gap = 12f;
        private const float TabBarHeight = 51f;

        // Scroll sensitivity for the Controls section's internal ScrollView. The original single-pane
        // scroll used the default (20), which was too slow for the amount of content.
        private const float ScrollSensitivity = 200f;

        private bool _isVisible;

        private GameObject _panel;

        // Canvas root. Overlay panels that must draw ON TOP of _panel (the Clear Cache
        // confirmation, the resolution revert prompt, the Controls reset confirmation) are parented
        // here as later siblings, not inside the panel — inside it they would be clipped by the
        // scroll viewport's RectMask2D.
        private Transform _canvasTransform;

        // ===== Tab bar =====
        // Four tabs (Install Path, Cache, Graphics, Controls) sit in a horizontal bar below the
        // title. Clicking a tab shows that section's content and hides the others. The active tab
        // is brighter with a 2px accent underline; inactive tabs are dimmer.

        private Button[] _tabButtons;
        private Image[] _tabBackgrounds;
        private GameObject[] _tabIndicators;
        private int _activeSectionIndex;

        // Section containers — one per tab, stacked in the content area. Only the active one is
        // SetActive(true). Each BuildXxxSection receives its own container as parent.
        private GameObject[] _sectionContainers;

        // Controls section ScrollView. The only section that needs its own scroll (71 binding rows).
        private ScrollRect _controlsScrollRect;

        // ===== Install Path section =====
        private ContentRootService _service;
        private string _currentPath = "";
        private InstallValidationResult _lastValidation;

        private TextMeshProUGUI _pathLabel;
        private TMP_InputField _pathInput;
        private TextMeshProUGUI _statusText;
        private Button _browseButton;
        private Button _validateButton;
        private Button _saveButton;
        private Button _clearButton;

        // ===== Cache section (plan 032b) =====
        private TextMeshProUGUI _cachePathLabel;
        private GameObject _cacheStatsTable;
        private TextMeshProUGUI _cacheNoteText;
        private Button _clearCacheButton;
        private GameObject _clearCacheConfirmPanel;

        // Built once by BuildCacheSection, updated in place by RefreshCacheSection.
        private readonly List<CacheStatRow> _cacheStatRows = new List<CacheStatRow>();

        // ===== Graphics section (plan 032c) =====

        // Picker geometry. Shared by all four rows so they line up with each other.
        private const float DropdownRowHeight = 45f;
        private const float DropdownControlWidth = 225f;
        private const float DropdownPopupHeight = 225f;
        private const float DropdownItemHeight = 30f;

        // Seconds the player has to back out of a resolution change before it is persisted. Long
        // enough to find the Revert button on a display that may have come up unreadable, short
        // enough not to feel like a wait.
        private const float RevertCountdownSeconds = (float)ResolutionRules.RevertCountdownSeconds;

        private const string RevertPromptMessage =
            "Resolution changed. Click Revert if the screen is unreadable.";

        // Fullscreen picker. Labels are indexed in lockstep with the persisted codes, so a dropdown
        // index is never mistaken for a mode code. Unity's own FullScreenMode numbering disagrees
        // with this format's — see GraphicsSettingsApplier.ToFullScreenMode.
        private static readonly int[] FullscreenModeCodes =
        {
            GraphicsSettings.FullscreenModeWindowed,
            GraphicsSettings.FullscreenModeFullscreen,
            GraphicsSettings.FullscreenModeBorderless,
        };
        private static readonly string[] FullscreenModeLabels = { "Windowed", "Fullscreen", "Borderless" };

        // VSync picker. These ARE QualitySettings.vSyncCount values, named so no bare 0/1/2 has to
        // be matched against a label by position anywhere below.
        private const int VSyncOff = 0;
        private const int VSyncOn = 1;
        private const int VSyncHalfRefresh = 2;
        private static readonly int[] VSyncValues = { VSyncOff, VSyncOn, VSyncHalfRefresh };
        // Indexed by GraphicsSettings.ShadowQuality (Off, Low, Medium, High).
        private static readonly string[] ShadowQualityLabels = { "Off", "Low", "Medium", "High" };
        private static readonly string[] VSyncLabels = { "Off", "On", "Half Refresh" };

        private TMP_Dropdown _resolutionDropdown;
        private TMP_Dropdown _fullscreenDropdown;
        private TMP_Dropdown _qualityDropdown;
        private TMP_Dropdown _vsyncDropdown;
        private TMP_Dropdown _shadowQualityDropdown;
        private Slider _shadowDistanceSlider;
        private Button _applyGraphicsButton;
        private TextMeshProUGUI _graphicsNoteText;

        // Resolution choices in dropdown order, filled once by BuildGraphicsSection.
        private readonly List<Vector2Int> _resolutionOptions = new List<Vector2Int>();
        private string[] _qualityLevelNames = new string[0];

        /// <summary>
        /// The last settings the player CONFIRMED. This is what Revert restores, so during the
        /// resolution countdown it deliberately still holds the pre-change values even though the
        /// screen is already showing the new ones.
        /// </summary>
        private GraphicsSettings _appliedGraphics;

        /// <summary>
        /// What the four pickers currently express. Moving a picker updates this and nothing else —
        /// only Apply touches the display or the store.
        /// </summary>
        private GraphicsSettings _pendingGraphics;

        // Resolution revert prompt. Canvas-level sibling of _panel (see _canvasTransform) so it
        // draws above the pane and cannot scroll away with the content.
        private GameObject _revertPromptPanel;
        private TextMeshProUGUI _revertPromptText;

        /// <summary>
        /// Snapshot of exactly what a running countdown will persist when it expires. NOT
        /// <see cref="_pendingGraphics"/>: the prompt covers only the middle of the pane, so the
        /// pickers stay clickable while it runs, and confirming whatever they say at that moment
        /// would save values that were never applied.
        /// </summary>
        private GraphicsSettings _awaitingConfirmation;

        // Countdown driven by a coroutine, not Update(): a permanent per-frame tick for a prompt
        // that appears once in a session is waste. (The pane does now have an Update, added by the
        // Controls section's remap flow, but it no-ops unless a row is listening — see below. That
        // is not a reason to move this countdown into it: a coroutine stops itself, a poll has to be
        // told when to stop.) Null when no countdown is running, which is also how Hide() knows
        // there is nothing to stop.
        private Coroutine _revertCoroutine;

        // ===== Controls section (plan 032d) =====

        // Row geometry. The name column flexes, the key column and the Remap button do not — the
        // same label-then-fixed-value shape CreateStatRow and CreateDropdownRow use, and for the
        // same reason: with forceExpandWidth on, every child would be handed leftover width and the
        // key labels would stop lining up down the column.
        private const float BindingRowHeight = 33f;
        private const float BindingKeyColumnWidth = 156f;
        private const float BindingRemapButtonWidth = 96f;
        private const float BindingRemapButtonHeight = 30f;

        private const string ListeningPrompt = "Press a key...";
        private const string RemapButtonLabel = "Remap";
        private const string CancelButtonLabel = "Cancel";

        // Colour language: white = the catalog default, accent blue = the player moved this one,
        // grey = frozen (and the reason is printed under it), amber = this row is listening right
        // now. The accent is the same blue the dropdown checkmark uses, so "you changed this" reads
        // the same way in both sections.
        private static readonly Color BindingNameColor = UiTheme.Text;
        private static readonly Color BindingNameFrozenColor = UiTheme.TextDisabled;
        private static readonly Color BindingKeyColor = UiTheme.Text;
        private static readonly Color BindingKeyRemappedColor = UiTheme.Accent;
        private static readonly Color BindingKeyFrozenColor = UiTheme.TextDisabled;
        private static readonly Color BindingKeyListeningColor = UiTheme.Warning;
        private static readonly Color BindingReasonColor = UiTheme.TextDim;
        private static readonly Color BindingGroupHeaderColor = UiTheme.BindingGroupHeader;
        private static readonly Color BindingDevHeaderColor = UiTheme.TextDim;
        private static readonly Color BindingRowIdleTint = new Color(0f, 0f, 0f, 0f);
        private static readonly Color BindingRowListeningTint = UiTheme.BindingListeningRow;

        private TextMeshProUGUI _controlsNoteText;
        private Button _resetControlsButton;
        private GameObject _controlsResetConfirmPanel;

        // Built once by BuildControlsSection and updated in place by RefreshControlsSection — the
        // same split the cache statistics table uses, and safe here because the catalog is immutable
        // at runtime: the row set never changes, only the keys printed in it do.
        private readonly List<ControlsRow> _controlsRows = new List<ControlsRow>();

        /// <summary>
        /// The ID this pane is listening for, or null. That null test is the first statement of
        /// <see cref="Update"/>, which is what keeps a pane that is otherwise idle free of any
        /// per-frame work.
        /// </summary>
        private string _listeningActionId;

        /// <summary>
        /// The pane currently listening, or null. This — not a bool — backs
        /// <see cref="IsListeningForBinding"/>, so the flag cannot outlive the pane that set it:
        /// a destroyed instance compares equal to null through Unity's Object overload.
        /// </summary>
        private static SettingsPaneUI _listeningPane;

        /// <summary>
        /// True while some row of some pane is waiting for the player to press a key. Another
        /// Escape listener must not act on Escape while this holds.
        /// </summary>
        public static bool IsListeningForBinding => _listeningPane != null;

        void Start()
        {
            _service = ContentRootService.Instance;
            if (_service == null)
            {
                // Not fatal: the pane still opens and still shows its Close button, but the
                // install-path controls have nothing to talk to and are disabled (see
                // RefreshFromSettings). StartMenuUI can also create this component lazily in a
                // scene that never had a ContentRootService.
                Debug.LogWarning("[Periapsis.SettingsPaneUI] ContentRootService not found in scene — install path controls will be disabled.");
            }

            BuildUI();

            // Honour a Show()/Toggle() that arrived before Start ran (possible when another
            // component AddComponent's this one and immediately opens it), otherwise start hidden.
            _panel.SetActive(_isVisible);
            RefreshFromSettings();

            if (_isVisible)
            {
                // That early Show() returned before it could populate the cache section (it bails
                // while _panel is null), so catch it up here — but only when the pane really is
                // open: RefreshCacheSection walks the filesystem and must not run for a pane
                // nobody can see. RefreshGraphicsSection and RefreshControlsSection are along for
                // the ride; they only re-sync labels from in-memory state and cost nothing.
                RefreshCacheSection();
                RefreshGraphicsSection();
                RefreshControlsSection();
                RebuildContentLayout();
            }
        }

        /// <summary>
        /// The Controls section's remap poll, and the only per-frame work this pane does. The first
        /// statement is a guard that makes the whole method free unless a row is in listening mode —
        /// see <see cref="_listeningActionId"/>. Everything it does lives in the Controls region
        /// further down.
        /// </summary>
        void Update()
        {
            if (_listeningActionId == null)
                return;

            if (WasEscapePressedThisFrame())
            {
                UiInput.ConsumeEscape();
                Debug.Log("[Periapsis.SettingsPaneUI] Remap cancelled.");
                CancelListening();
                return;
            }

            Key pressed;
            try
            {
                pressed = InputBindings.ReadPressedKeyThisFrame();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] ReadPressedKeyThisFrame error: {ex.Message}\n{ex.StackTrace}");
                CancelListening();
                SetControlsNote("Could not read the keyboard (see log).", UiTheme.Danger);
                return;
            }

            // Key.None here means "nothing relevant was pressed", not "bind nothing". Returning
            // keeps the row listening so the player can still press a key; SetKey refuses None
            // anyway, so the alternative would be a remap that silently ends.
            if (pressed == Key.None)
                return;

            var actionId = _listeningActionId;
            // Read the label before the binding changes anything about how it is resolved.
            var keyName = DescribeKey(pressed);
            // Plan 273: the shared rule says whether another action of the same context is already on the key. The binding still applies; the note says so.
            RebindResult rebind = null;
            try
            {
                rebind = ControlsRules.Rebind(GameSettingsStore.Load().Controls, actionId, pressed.ToString());
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] Conflict check error: {ex.Message}");
            }
            try
            {
                // SetKey persists immediately, so there is no separate Save step and nothing to
                // lose if the pane closes a frame later.
                InputBindings.SetKey(actionId, pressed);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] SetKey('{actionId}') error: {ex.Message}\n{ex.StackTrace}");
                CancelListening();
                SetControlsNote("Could not save that binding (see log).", UiTheme.Danger);
                return;
            }

            Debug.Log($"[Periapsis.SettingsPaneUI] Bound '{actionId}' to {keyName}.");
            CancelListening();
            var conflictNote = rebind == null ? null : ControlsRules.ConflictMessage(rebind, keyName);
            if (conflictNote != null)
                SetControlsNote($"'{keyName}' bound and saved. {conflictNote}", UiTheme.Warning);
            else
                SetControlsNote($"'{keyName}' bound and saved.", UiTheme.Good);
        }

        void OnDisable()
        {
            // Runs on scene unload and again just before OnDestroy. A pane that goes away
            // mid-remap must not leave IsListeningForBinding latched, or SettingsUI keeps yielding
            // on Escape for the rest of the session and the pause menu stops opening at all —
            // CraftPickerUI.OnDestroy guards IsOpen for exactly this reason.
            ClearListeningState();
        }

        // ===== Public API =====

        /// <summary>True while the pane is open.</summary>
        public bool IsVisible => _isVisible;

        /// <summary>Open the pane if it is closed, close it if it is open.</summary>
        public void Toggle()
        {
            if (_isVisible)
                Hide();
            else
                Show();
        }

        /// <summary>Open the pane and re-read current settings so it never shows stale state.</summary>
        public void Show()
        {
            _isVisible = true;
            if (_panel == null)
                return; // Start() has not run yet; it will apply _isVisible when it does.

            _panel.SetActive(true);
            RefreshFromSettings();
            RefreshCacheSection();
            RefreshGraphicsSection();
            RefreshControlsSection();
            RebuildContentLayout();
        }

        /// <summary>Force an immediate layout pass over the scroll content.</summary>
        /// <remarks>
        /// Content is sized by a ContentSizeFitter inside a RectMask2D viewport. Without an
        /// immediate rebuild it keeps its previous (or zero) height until the end of the frame
        /// and the section renders blank or clipped — the same failure StartMenuUI works around
        /// in RefreshLoadList and PartCatalogueUI works around after repopulating its list.
        /// </remarks>
        private void RebuildContentLayout()
        {
            // Only the Controls section has its own ScrollView; rebuild its content when active.
            if (_activeSectionIndex == 3 && _controlsScrollRect != null && _controlsScrollRect.content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_controlsScrollRect.content);
            Canvas.ForceUpdateCanvases();
        }

        /// <summary>
        /// Build the horizontal tab bar below the title. Four equal-width tabs; clicking one calls
        /// <see cref="ShowSection"/> to swap the visible section.
        /// </summary>
        private void BuildTabBar(Transform panelTransform)
        {
            var tabBarGo = new GameObject("TabBar");
            tabBarGo.transform.SetParent(panelTransform, false);
            var tabBarRect = tabBarGo.AddComponent<RectTransform>();
            tabBarRect.anchorMin = new Vector2(0f, 1f);
            tabBarRect.anchorMax = new Vector2(1f, 1f);
            tabBarRect.pivot = new Vector2(0.5f, 1f);
            tabBarRect.offsetMin = new Vector2(Margin, -(Margin + UiTheme.TitleBarHeight + Gap + TabBarHeight));
            tabBarRect.offsetMax = new Vector2(-Margin, -(Margin + UiTheme.TitleBarHeight + Gap));

            // Real tabs: no bar behind them, rounded only on top, sitting directly on the page
            // (the content area starts where this bar ends). The selected tab is the page colour,
            // so it reads as part of the page; the others are faint bands.
            var tabBarLayout = tabBarGo.AddComponent<HorizontalLayoutGroup>();
            tabBarLayout.spacing = 4;
            tabBarLayout.padding = new RectOffset(0, 0, 0, 0);
            tabBarLayout.childControlWidth = true;
            tabBarLayout.childControlHeight = true;
            tabBarLayout.childForceExpandWidth = true;
            tabBarLayout.childForceExpandHeight = true;

            string[] labels = { "Install Path", "Cache", "Graphics", "Controls", "Audio" };
            _tabButtons = new Button[labels.Length];
            _tabBackgrounds = new Image[labels.Length];
            _tabIndicators = new GameObject[labels.Length];

            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;

                var tabGo = new GameObject("Tab_" + labels[i].Replace(' ', '_'));
                tabGo.transform.SetParent(tabBarGo.transform, false);
                tabGo.AddComponent<RectTransform>();

                var tabImage = tabGo.AddComponent<Image>();
                tabImage.sprite = UiKit.RoundedTopSprite;
                tabImage.type = Image.Type.Sliced;
                tabImage.color = i == 0 ? UiTheme.PanelBg : UiTheme.TabIdle;
                tabImage.raycastTarget = true;

                // No colour transition: the selected tab must match the page colour exactly,
                // and a hover tint would break the join.
                var tabButton = tabGo.AddComponent<Button>();
                tabButton.targetGraphic = tabImage;
                tabButton.transition = Selectable.Transition.None;
                tabButton.onClick.AddListener(() => ShowSection(index));

                var tabText = UiKit.Label(
                    tabGo.transform, "Label", labels[i], UiTheme.FontBody,
                    i == 0 ? UiTheme.Text : UiTheme.TextDim);
                var textRect = tabText.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.sizeDelta = Vector2.zero;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;
                tabText.alignment = TextAlignmentOptions.Center;
                tabText.raycastTarget = false;

                // 2px accent underline for the active tab — same blue the binding remap uses,
                // so "this is the current tab" reads the same way as "this binding was changed".
                var indicatorGo = new GameObject("Indicator");
                indicatorGo.transform.SetParent(tabGo.transform, false);
                var indicatorRect = indicatorGo.AddComponent<RectTransform>();
                // Along the top edge of the selected tab, inset past its rounded corners.
                indicatorRect.anchorMin = new Vector2(0f, 1f);
                indicatorRect.anchorMax = new Vector2(1f, 1f);
                indicatorRect.pivot = new Vector2(0.5f, 1f);
                indicatorRect.sizeDelta = new Vector2(-2f * UiTheme.CornerRadius, 2f);
                var indicatorImage = indicatorGo.AddComponent<Image>();
                indicatorImage.color = UiTheme.Accent;
                indicatorImage.raycastTarget = false;
                indicatorGo.SetActive(i == 0);

                _tabButtons[i] = tabButton;
                _tabBackgrounds[i] = tabImage;
                _tabIndicators[i] = indicatorGo;
            }
        }

        /// <summary>
        /// Show the section at <paramref name="index"/> and hide the others. Updates tab visuals
        /// and rebuilds layout so the newly visible section sizes correctly.
        /// </summary>
        private void ShowSection(int index)
        {
            if (_sectionContainers == null || index < 0 || index >= _sectionContainers.Length)
                return;

            _activeSectionIndex = index;

            for (int i = 0; i < _sectionContainers.Length; i++)
            {
                if (_sectionContainers[i] != null)
                    _sectionContainers[i].SetActive(i == index);
            }

            UpdateTabVisuals();
            RebuildContentLayout();
        }

        /// <summary>
        /// Sync tab background colours, text colours and indicator visibility with
        /// <see cref="_activeSectionIndex"/>.
        /// </summary>
        private void UpdateTabVisuals()
        {
            if (_tabBackgrounds == null)
                return;

            for (int i = 0; i < _tabBackgrounds.Length; i++)
            {
                bool active = i == _activeSectionIndex;

                if (_tabBackgrounds[i] != null)
                    _tabBackgrounds[i].color = active ? UiTheme.PanelBg : UiTheme.TabIdle;

                if (_tabButtons != null && _tabButtons[i] != null)
                {
                    var label = _tabButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                    if (label != null)
                        label.color = active ? UiTheme.Text : UiTheme.TextDim;
                }

                if (_tabIndicators != null && _tabIndicators[i] != null)
                    _tabIndicators[i].SetActive(active);
            }
        }

        /// <summary>Close the pane.</summary>
        public void Hide()
        {
            _isVisible = false;
            if (_panel != null)
                _panel.SetActive(false);

            // The confirmation prompt is a sibling of _panel on the canvas, so hiding the panel
            // does not hide it — closing the pane with the prompt open would otherwise leave it
            // floating over the start menu.
            if (_clearCacheConfirmPanel != null)
                _clearCacheConfirmPanel.SetActive(false);

            // And again for the Controls reset confirmation, which is the third such sibling.
            if (_controlsResetConfirmPanel != null)
                _controlsResetConfirmPanel.SetActive(false);

            // A remap cannot outlive the pane that offered it. ClearListeningState, not
            // CancelListening: the statics are what matter here, and repainting rows under an
            // inactive panel (plus the layout rebuild that comes with it) buys nothing Show() will
            // not redo the moment the pane reopens.
            ClearListeningState();

            // Same hazard, same fix, for the resolution revert prompt — plus the countdown itself.
            // The coroutine belongs to this component, which stays enabled while _panel is hidden,
            // so it would otherwise keep running against an invisible prompt and persist a
            // resolution the player can no longer see the countdown for. Abandoning the
            // confirmation (rather than resolving it) is the plan's own failure mode for a player
            // who quits mid-countdown: applied for this session, not written to disk.
            AbandonResolutionConfirmation();
        }

        // ===== Construction =====

        private void BuildUI()
        {
            // Canvas — same recipe as SettingsUI: overlay, 1920x1080 reference.
            var canvasGo = UiKit.Canvas("SettingsPaneCanvas", UiLayers.SettingsPane);
            _canvasTransform = canvasGo.transform;

            _panel = UiKit.Panel(canvasGo.transform, "SettingsPanel", new Vector2(PanelWidth, PanelHeight), strong: true);
            // This pane covers screen area that other UI may sit behind, so it swallows
            // clicks instead of letting them fall through to whatever is underneath.
            var panelImage = _panel.GetComponent<Image>();
            if (panelImage != null)
                panelImage.raycastTarget = true;

            // NOTE: the panel deliberately has NO VerticalLayoutGroup. Its three bands (title,
            // scroll region, footer) are positioned by explicit anchors and offsets. A layout group
            // here would have to derive the scroll region's height from the ScrollRect, and a
            // ScrollRect reports nothing useful as an ILayoutElement — EditorSaveLoadUI documents
            // exactly this collapse, and StartMenuUI needs a hand-set LayoutElement to survive it.
            // Explicit offsets make the footer's reserved strip unconditional.

            // ---- Title band ----
            var titleBar = UiWindow.TitleBar(_panel.transform, "Settings", out var titleText);
            var titleRect = titleBar.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            // Flush with the panel's top edge, like every window and dialog.
            titleRect.offsetMin = new Vector2(0f, -UiTheme.TitleBarHeight);
            titleRect.offsetMax = Vector2.zero;

            // ---- Fixed footer (OUTSIDE the scroll region, on purpose) ----
            var footerGo = new GameObject("Footer");
            footerGo.transform.SetParent(_panel.transform, false);
            var footerRect = footerGo.AddComponent<RectTransform>();
            footerRect.anchorMin = new Vector2(0f, 0f);
            footerRect.anchorMax = new Vector2(1f, 0f);
            footerRect.pivot = new Vector2(0.5f, 0f);
            footerRect.offsetMin = new Vector2(Margin, Margin);
            footerRect.offsetMax = new Vector2(-Margin, Margin + FooterHeight);
            var footerLayout = footerGo.AddComponent<HorizontalLayoutGroup>();
            footerLayout.spacing = 15;
            footerLayout.childControlWidth = true;
            footerLayout.childControlHeight = true;
            footerLayout.childForceExpandWidth = true;
            footerLayout.childForceExpandHeight = true;

            var closeButton = UiKit.Button(footerGo.transform, "CloseButton", "Close");
            closeButton.onClick.AddListener(Hide);

            // ---- Tab bar: horizontal, below the title, above the content area ----
            BuildTabBar(_panel.transform);

            // ---- Content area: fills between tab bar and footer ----
            // Each section is a separate container stacked in this area. Only the active section's
            // container is SetActive(true). No outer ScrollView — the Controls section has its own
            // internal scroll for its 71 binding rows; the other sections fit without scrolling.
            var contentAreaGo = new GameObject("ContentArea");
            contentAreaGo.transform.SetParent(_panel.transform, false);
            var contentAreaRect = contentAreaGo.AddComponent<RectTransform>();
            contentAreaRect.anchorMin = Vector2.zero;
            contentAreaRect.anchorMax = Vector2.one;
            contentAreaRect.offsetMin = new Vector2(Margin, Margin + FooterHeight + Gap);
            // Starts exactly where the tab bar ends, so the selected tab joins the page.
            contentAreaRect.offsetMax = new Vector2(-Margin, -(Margin + UiTheme.TitleBarHeight + Gap + TabBarHeight));
            var contentAreaImage = contentAreaGo.AddComponent<Image>();
            contentAreaImage.color = UiTheme.PanelBg;
            // Square on top (the tabs sit on it), rounded at the bottom, and no edge line: an
            // outline would draw across the join under the selected tab.
            contentAreaImage.sprite = UiKit.RoundedBottomSprite;
            contentAreaImage.type = Image.Type.Sliced;
            contentAreaImage.raycastTarget = false;

            // Section containers — one per tab, all filling the content area.
            _sectionContainers = new GameObject[5];
            string[] sectionNames = { "InstallPath", "Cache", "Graphics", "Controls", "Audio" };
            for (int i = 0; i < sectionNames.Length; i++)
            {
                var sectionGo = new GameObject("Section_" + sectionNames[i]);
                sectionGo.transform.SetParent(contentAreaGo.transform, false);
                var sectionRect = sectionGo.AddComponent<RectTransform>();
                sectionRect.anchorMin = Vector2.zero;
                sectionRect.anchorMax = Vector2.one;
                sectionRect.offsetMin = Vector2.zero;
                sectionRect.offsetMax = Vector2.zero;
                var sectionLayout = sectionGo.AddComponent<VerticalLayoutGroup>();
                sectionLayout.padding = new RectOffset(24, 24, 18, 18);
                sectionLayout.spacing = 15;
                sectionLayout.childControlWidth = true;
                sectionLayout.childControlHeight = true;
                sectionLayout.childForceExpandWidth = true;
                sectionLayout.childForceExpandHeight = false;
                _sectionContainers[i] = sectionGo;
            }

            BuildInstallPathSection(_sectionContainers[0].transform);
            BuildCacheSection(_sectionContainers[1].transform);
            BuildGraphicsSection(_sectionContainers[2].transform);
            BuildControlsSection(_sectionContainers[3].transform);
            BuildAudioSection(_sectionContainers[4].transform);

            // Default to the first tab (Install Path).
            ShowSection(0);

            // Built last so they are the canvas's last children and therefore draw over the panel.
            BuildClearCacheConfirmPanel(_canvasTransform);
            BuildResolutionRevertPanel(_canvasTransform);
            BuildControlsResetConfirmPanel(_canvasTransform);
        }

        /// <summary>
        /// Section header: bold label followed by a 1px divider that spans the content width.
        /// </summary>
        private void CreateSectionHeader(Transform parent, string title)
        {
            var header = CreateText(
                parent,
                "SectionHeader_" + title.Replace(' ', '_'),
                title,
                UiTheme.FontTitle,
                FontStyles.Bold,
                UiTheme.Text);
            header.alignment = TextAlignmentOptions.Left;
            header.raycastTarget = false;

            var dividerGo = new GameObject("Divider");
            dividerGo.transform.SetParent(parent, false);
            var dividerRect = dividerGo.AddComponent<RectTransform>();
            dividerRect.sizeDelta = new Vector2(0f, 1f);
            var dividerImage = dividerGo.AddComponent<Image>();
            dividerImage.color = UiTheme.Divider;
            dividerImage.raycastTarget = false;
            // The LayoutElement is load-bearing. The content group controls child height, and a
            // bare height-1 RectTransform reports no preferred size — so it either collapses to
            // zero (invisible) or, with force-expand on, stretches to fill leftover space.
            var dividerLayout = dividerGo.AddComponent<LayoutElement>();
            dividerLayout.flexibleWidth = 1;
            dividerLayout.flexibleHeight = 0;
            dividerLayout.minHeight = 1;
            dividerLayout.preferredHeight = 1;
        }

        // ===== Install Path section =====

        private void BuildInstallPathSection(Transform parent)
        {
            CreateSectionHeader(parent, "Install Path");

            _pathLabel = UiKit.Label(
                parent, "PathLabel", "Current: (demo-only)", UiTheme.FontBody, UiTheme.TextDim, TextAlignmentOptions.TopLeft);
            _pathLabel.raycastTarget = false;
            _pathLabel.textWrappingMode = TextWrappingModes.Normal;

            _browseButton = UiKit.Button(parent, "BrowseButton", "Browse...");
            _browseButton.onClick.AddListener(OnBrowse);

            // Path input — same construction as PathPickerUI: an Image background plus a stretched
            // child TMP text component. TMP_InputField derives its preferred height from that child,
            // which is what sizes the row inside the content layout group.
            var inputGo = new GameObject("PathInput");
            inputGo.transform.SetParent(parent, false);
            inputGo.AddComponent<RectTransform>();
            var inputLayout = inputGo.AddComponent<LayoutElement>();
            inputLayout.flexibleWidth = 1;
            inputLayout.flexibleHeight = 0;
            inputLayout.minHeight = 45;
            inputLayout.preferredHeight = 45;
            var inputImage = inputGo.AddComponent<Image>();
            inputImage.color = UiTheme.ButtonPressed;
            _pathInput = inputGo.AddComponent<TMP_InputField>();
            _pathInput.textComponent = CreateTextMeshPro(inputGo.transform, "", UiTheme.FontBody, FontStyles.Normal);
            _pathInput.textComponent.color = UiTheme.Text;
            _pathInput.textComponent.alignment = TextAlignmentOptions.Left;
            _pathInput.onValueChanged.AddListener(OnPathChanged);

            _validateButton = UiKit.Button(parent, "ValidateButton", "Validate");
            _validateButton.onClick.AddListener(PerformValidation);

            _statusText = UiKit.Label(parent, "StatusText", "", UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.TopLeft);
            _statusText.alignment = TextAlignmentOptions.TopLeft;
            _statusText.raycastTarget = false;
            _statusText.textWrappingMode = TextWrappingModes.Normal;

            // Save / Clear row
            var rowGo = new GameObject("ButtonRow");
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();
            var rowLayoutElement = rowGo.AddComponent<LayoutElement>();
            rowLayoutElement.flexibleWidth = 1;
            rowLayoutElement.flexibleHeight = 0;
            rowLayoutElement.minHeight = 52;
            rowLayoutElement.preferredHeight = 52;
            var rowLayout = rowGo.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 15;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            _saveButton = UiKit.Button(rowGo.transform, "SaveButton", "Save");
            _saveButton.onClick.AddListener(OnSave);

            _clearButton = UiKit.Button(rowGo.transform, "ClearButton", "Clear");
            _clearButton.onClick.AddListener(OnClear);
        }

        /// <summary>
        /// Resolve the service on demand. <c>Instance</c> is assigned in ContentRootService.Awake,
        /// but this pane can be created lazily by StartMenuUI long after that ran — or in a scene
        /// that never had one at all — so a single cached lookup in Start() is not enough.
        /// </summary>
        private ContentRootService Service
        {
            get
            {
                if (_service == null)
                    _service = ContentRootService.Instance;
                return _service;
            }
        }

        private void RefreshFromSettings()
        {
            var service = Service;
            if (service == null)
            {
                _currentPath = "";
                _lastValidation = null;
                if (_pathLabel != null)
                    _pathLabel.text = "Current: (service unavailable)";
                SetStatus("", UiTheme.Text);
                SetInstallControlsEnabled(false);
                return;
            }

            SetInstallControlsEnabled(true);

            // Settings is populated in ContentRootService.Awake; EnsureInitialized is idempotent,
            // so a pane that somehow wins the lifecycle race can still read a resolved value.
            if (service.Settings == null)
                service.EnsureInitialized();

            _currentPath = service.Settings != null ? (service.Settings.InstallPath ?? "") : "";
            if (_pathInput != null)
                _pathInput.text = _currentPath;
            if (_pathLabel != null)
            {
                _pathLabel.text = string.IsNullOrEmpty(_currentPath)
                    ? "Current: (demo-only)"
                    : $"Current: {_currentPath}";
            }

            PerformValidation();
        }

        private void SetInstallControlsEnabled(bool enabled)
        {
            if (_browseButton != null) _browseButton.interactable = enabled;
            if (_validateButton != null) _validateButton.interactable = enabled;
            if (_saveButton != null) _saveButton.interactable = enabled;
            if (_clearButton != null) _clearButton.interactable = enabled;
            if (_pathInput != null) _pathInput.interactable = enabled;
        }

        private void OnPathChanged(string newPath)
        {
            _currentPath = newPath ?? "";
        }

        private void OnBrowse()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Browse clicked");
            try
            {
                var path = FolderPicker.OpenFolderPanel("Select Reference Install", _currentPath);
                if (string.IsNullOrEmpty(path))
                    return;

                if (_pathInput != null)
                    _pathInput.text = path; // fires OnPathChanged
                _currentPath = path;
                PerformValidation();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] OnBrowse error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void PerformValidation()
        {
            var service = Service;
            if (service == null)
            {
                _lastValidation = null;
                SetStatus("Content service unavailable.", UiTheme.Warning);
                return;
            }

            try
            {
                _lastValidation = service.ValidatePath(_currentPath);
                UpdateStatusText();
            }
            catch (System.Exception ex)
            {
                _lastValidation = null;
                Debug.LogError($"[Periapsis.SettingsPaneUI] ValidatePath error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void UpdateStatusText()
        {
            if (_statusText == null)
                return;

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

        private void SetStatus(string message, Color color)
        {
            if (_statusText == null)
                return;
            _statusText.text = message;
            _statusText.color = color;
        }

        private void OnSave()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Save clicked");
            var service = Service;
            if (service == null)
            {
                Debug.LogWarning("[Periapsis.SettingsPaneUI] ContentRootService unavailable — cannot save.");
                return;
            }

            // Same guard PathPickerUI.OnSaveAndContinue uses: never persist a path that did not
            // validate, or the next launch resolves content roots against a directory that is not
            // a reference install.
            if (_lastValidation == null || !_lastValidation.IsValid)
            {
                Debug.LogWarning("[Periapsis.SettingsPaneUI] Cannot save an invalid install path.");
                SetStatus("Not saved — path is not valid.", UiTheme.Danger);
                return;
            }

            try
            {
                var newSettings = ContentRootSettings.WithInstall(_currentPath);
                service.SaveAndReload(newSettings);
                Debug.Log($"[Periapsis.SettingsPaneUI] Install path saved: {_currentPath}");
                RefreshFromSettings();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] SaveAndReload error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void OnClear()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Clear clicked");
            var service = Service;
            if (service == null)
            {
                Debug.LogWarning("[Periapsis.SettingsPaneUI] ContentRootService unavailable — cannot clear.");
                return;
            }

            try
            {
                service.ClearAndReload();
                _currentPath = "";
                _lastValidation = null;
                if (_pathInput != null)
                    _pathInput.text = "";
                Debug.Log("[Periapsis.SettingsPaneUI] Install path cleared — demo-only.");
                RefreshFromSettings();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] ClearAndReload error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        // ===== Cache section (plan 032b) =====

        /// <summary>
        /// One row of the cache statistics table. Rows are built once by <see cref="BuildCacheSection"/>
        /// and updated in place by <see cref="RefreshCacheSection"/>.
        /// </summary>
        private sealed class CacheStatRow
        {
            public GameObject Root;
            public TextMeshProUGUI Count;
            public TextMeshProUGUI Size;
            public System.Func<CacheStatistics, int> CountSelector;
            public System.Func<CacheStatistics, long> SizeSelector;

            /// <summary>The Total row stays on screen at zero; categories disappear instead.</summary>
            public bool AlwaysShow;
        }

        private void BuildCacheSection(Transform parent)
        {
            CreateSectionHeader(parent, "Cache");

            // The RESOLVED cache root from CacheManager, never a reconstruction. This label is the
            // regression canary for plan 030: if it ever shows a company segment ("DefaultCompany")
            // or "LocalLow", the cache-root change has regressed.
            _cachePathLabel = UiKit.Label(
                parent, "CachePathLabel", "(cache unavailable)", UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.TopLeft);
            _cachePathLabel.raycastTarget = false;
            // Wrapped and left-aligned exactly like the install-path label above: a full Windows
            // path does not fit on one line at this pane width.
            _cachePathLabel.textWrappingMode = TextWrappingModes.Normal;

            // Statistics table.
            //
            // Three layout-group columns (category / files / size) rather than one multi-line label
            // of padded strings: TMP's default font is proportional and there are no reliable tab
            // stops here, so space-padding cannot line the numbers up. Fixed-width right-aligned
            // value columns can — and stay aligned when a category row is hidden.
            var tableGo = new GameObject("CacheStatsTable");
            tableGo.transform.SetParent(parent, false);
            tableGo.AddComponent<RectTransform>();
            var tableLayoutElement = tableGo.AddComponent<LayoutElement>();
            tableLayoutElement.flexibleWidth = 1;
            tableLayoutElement.flexibleHeight = 0;
            var tableLayout = tableGo.AddComponent<VerticalLayoutGroup>();
            // 3px rather than the content group's 18: these are table rows, not separate controls.
            tableLayout.spacing = 3;
            tableLayout.childControlWidth = true;
            tableLayout.childControlHeight = true;
            tableLayout.childForceExpandWidth = true;
            tableLayout.childForceExpandHeight = false;
            _cacheStatsTable = tableGo;

            CreateStatRow(tableGo.transform, "", "Files", "Size", FontStyles.Bold, UiTheme.TextDim);

            // Body-texture blobs dominate a real install (~1.07 GB of ~1.08 GB), which is exactly why
            // the breakdown is shown per category instead of collapsing to one total.
            AddStatRow(tableGo.transform, "Meshes", s => s.MeshCount, s => s.MeshSizeBytes, false);
            AddStatRow(tableGo.transform, "Body textures", s => s.BodyTextureCount, s => s.BodyTextureSizeBytes, false);
            AddStatRow(tableGo.transform, "Part textures", s => s.PartTextureCount, s => s.PartTextureSizeBytes, false);
            AddStatRow(tableGo.transform, "Facility textures", s => s.FacilityTextureCount, s => s.FacilityTextureSizeBytes, false);
            AddStatRow(tableGo.transform, "Loose textures", s => s.LooseTextureCount, s => s.LooseTextureSizeBytes, false);
            AddStatRow(tableGo.transform, "Previews", s => s.PreviewCount, s => s.PreviewSizeBytes, false);
            AddStatRow(tableGo.transform, "Index", s => s.IndexCount, s => s.IndexSizeBytes, false);
            AddStatRow(tableGo.transform, "Total", s => s.TotalFileCount, s => s.TotalSizeBytes, true, FontStyles.Bold);

            // Visible only when something is wrong (service missing, directory walk threw).
            _cacheNoteText = UiKit.Label(
                parent, "CacheNoteText", "", UiTheme.FontSmall, UiTheme.Warning, TextAlignmentOptions.TopLeft);
            _cacheNoteText.raycastTarget = false;
            _cacheNoteText.textWrappingMode = TextWrappingModes.Normal;
            _cacheNoteText.gameObject.SetActive(false);

            _clearCacheButton = UiKit.Button(parent, "ClearCacheButton", "Clear Cache...");
            _clearCacheButton.onClick.AddListener(OnClearCache);
        }

        /// <summary>Add a data row to the statistics table and register it for refresh.</summary>
        private CacheStatRow AddStatRow(
            Transform parent,
            string label,
            System.Func<CacheStatistics, int> countSelector,
            System.Func<CacheStatistics, long> sizeSelector,
            bool alwaysShow,
            FontStyles style = FontStyles.Normal)
        {
            var row = CreateStatRow(parent, label, "", "", style, UiTheme.Text);
            row.CountSelector = countSelector;
            row.SizeSelector = sizeSelector;
            row.AlwaysShow = alwaysShow;
            _cacheStatRows.Add(row);
            return row;
        }

        /// <summary>
        /// One table row: a flexible-width category label plus two fixed-width right-aligned value
        /// columns. The fixed columns use StartMenuUI's load-row recipe (preferredWidth with
        /// flexibleWidth 0).
        /// </summary>
        private CacheStatRow CreateStatRow(
            Transform parent,
            string label,
            string countText,
            string sizeText,
            FontStyles style,
            Color color)
        {
            var rowGo = new GameObject(
                string.IsNullOrEmpty(label) ? "StatRow_Header" : "StatRow_" + label.Replace(' ', '_'));
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();
            var rowLayoutElement = rowGo.AddComponent<LayoutElement>();
            rowLayoutElement.flexibleWidth = 1;
            rowLayoutElement.flexibleHeight = 0;
            rowLayoutElement.minHeight = 27;
            rowLayoutElement.preferredHeight = 27;
            var rowLayout = rowGo.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 9;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            // forceExpandWidth MUST stay false: it would hand leftover width to every child
            // equally and stretch the two fixed value columns out of alignment.
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;

            var labelText = CreateText(rowGo.transform, "Label", label, UiTheme.FontBody, style, color);
            var labelLayoutElement = labelText.gameObject.AddComponent<LayoutElement>();
            labelLayoutElement.flexibleWidth = 1;
            labelLayoutElement.flexibleHeight = 0;
            labelText.alignment = TextAlignmentOptions.Left;
            labelText.raycastTarget = false;

            var count = CreateText(rowGo.transform, "Count", countText, UiTheme.FontBody, style, color);
            var countLayoutElement = count.gameObject.AddComponent<LayoutElement>();
            countLayoutElement.preferredWidth = 78;
            countLayoutElement.flexibleWidth = 0;
            countLayoutElement.flexibleHeight = 0;
            count.alignment = TextAlignmentOptions.Right;
            count.raycastTarget = false;

            var size = CreateText(rowGo.transform, "Size", sizeText, UiTheme.FontBody, style, color);
            var sizeLayoutElement = size.gameObject.AddComponent<LayoutElement>();
            sizeLayoutElement.preferredWidth = 126;
            sizeLayoutElement.flexibleWidth = 0;
            sizeLayoutElement.flexibleHeight = 0;
            size.alignment = TextAlignmentOptions.Right;
            size.raycastTarget = false;

            return new CacheStatRow { Root = rowGo, Count = count, Size = size };
        }

        /// <summary>
        /// Confirmation overlay for Clear Cache — same pattern as SettingsUI.BuildQuitConfirmPanel
        /// and StartMenuUI.BuildOverwritePanel.
        /// </summary>
        /// <remarks>
        /// Parented to the canvas, NOT to <see cref="_panel"/>: as a later sibling of the panel it
        /// draws on top of it, and being outside the scroll viewport it is not clipped by the
        /// viewport's RectMask2D.
        /// </remarks>
        private void BuildClearCacheConfirmPanel(Transform canvasTransform)
        {
            _clearCacheConfirmPanel = UiKit.Panel(canvasTransform, "ClearCacheConfirmPanel", new Vector2(540, 225), strong: true);
            var panelRect = _clearCacheConfirmPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _clearCacheConfirmPanel.GetComponent<Image>();
            // Swallow clicks: the prompt sits over the pane, and a stray click landing on a control
            // behind it would fire something the player is not looking at.
            panelImage.raycastTarget = true;

            var panelLayout = _clearCacheConfirmPanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(24, 24, 24, 24);
            panelLayout.spacing = 15;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            var promptText = UiKit.Label(
                panelLayout.transform,
                "PromptText",
                "Clear the entire derived cache?\nEverything in it is rebuilt from the reference install, so the next load takes a few minutes.",
                UiTheme.FontBody,
                UiTheme.Text,
                TextAlignmentOptions.Center);
            promptText.enableWordWrapping = true;
            promptText.raycastTarget = false;
            promptText.textWrappingMode = TextWrappingModes.Normal;

            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panelLayout.transform, false);
            buttonRow.AddComponent<RectTransform>();
            var rowLayoutElement = buttonRow.AddComponent<LayoutElement>();
            rowLayoutElement.flexibleWidth = 1;
            rowLayoutElement.flexibleHeight = 0;
            rowLayoutElement.minHeight = 52;
            rowLayoutElement.preferredHeight = 52;
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 18;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            var confirmButton = UiKit.Button(buttonRow.transform, "ConfirmClearButton", "Clear");
            confirmButton.onClick.AddListener(OnConfirmClearCache);

            var cancelButton = UiKit.Button(buttonRow.transform, "CancelClearButton", "Cancel");
            cancelButton.onClick.AddListener(OnCancelClearCache);

            _clearCacheConfirmPanel.SetActive(false);
        }

        /// <summary>
        /// Re-read the cache root path and the statistics into the section's labels. Tolerates a
        /// missing service, a missing cache manager and a throwing directory walk.
        /// </summary>
        /// <remarks>
        /// PERF: <c>GetStatistics()</c> walks the whole cache root synchronously on the main thread
        /// — a real install holds ~1 GB across a few thousand files, so this is not free. Plan 032b
        /// accepts that cost, which is why this runs only from <see cref="Show"/> (and the Start()
        /// catch-up for an early Show) and after a successful clear — never from Update().
        /// </remarks>
        private void RefreshCacheSection()
        {
            var cacheManager = ResolveCacheManager();
            if (cacheManager == null)
            {
                if (_cachePathLabel != null)
                    _cachePathLabel.text = "(cache unavailable)";
                SetCacheStatsVisible(false);
                SetCacheNote("Cache statistics are unavailable.", UiTheme.Warning);
                if (_clearCacheButton != null)
                    _clearCacheButton.interactable = false;
                return;
            }

            if (_clearCacheButton != null)
                _clearCacheButton.interactable = true;

            try
            {
                var cacheRoot = cacheManager.GetCacheRootPath();
                if (_cachePathLabel != null)
                    _cachePathLabel.text = string.IsNullOrEmpty(cacheRoot) ? "(cache root unresolved)" : cacheRoot;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] GetCacheRootPath error: {ex.Message}\n{ex.StackTrace}");
                if (_cachePathLabel != null)
                    _cachePathLabel.text = "(cache root unavailable)";
            }

            try
            {
                CacheStatistics stats = cacheManager.GetStatistics();

                SetCacheNote("", UiTheme.Text);
                SetCacheStatsVisible(true);

                foreach (var row in _cacheStatRows)
                {
                    if (row == null || row.Root == null)
                        continue;

                    int count = row.CountSelector(stats);
                    // Suppress empty categories rather than showing a wall of "0 B" lines. The
                    // layout group ignores inactive children, so the table shrinks with them.
                    bool visible = row.AlwaysShow || count > 0;
                    row.Root.SetActive(visible);
                    if (!visible)
                        continue;

                    row.Count.text = count.ToString(CultureInfo.InvariantCulture);
                    row.Size.text = FormatBytes(row.SizeSelector(stats));
                }
            }
            catch (System.Exception ex)
            {
                // GetStatistics() enumerates the filesystem, so a locked or permissions-denied
                // directory throws IOException/UnauthorizedAccessException. Report it instead of
                // leaving the previous numbers on screen as if they were current.
                Debug.LogError($"[Periapsis.SettingsPaneUI] GetStatistics error: {ex.Message}\n{ex.StackTrace}");
                SetCacheStatsVisible(false);
                SetCacheNote("Could not read cache statistics (see log).", UiTheme.Danger);
            }
        }

        /// <summary>
        /// Resolve the cache manager on demand. <see cref="ContentRootService.EnsureInitialized"/>
        /// is idempotent, so a pane that wins the lifecycle race can still get one.
        /// </summary>
        private CacheManager ResolveCacheManager()
        {
            var service = Service;
            if (service == null)
                return null;

            if (service.CacheManager == null)
                service.EnsureInitialized();

            return service.CacheManager;
        }

        private void SetCacheStatsVisible(bool visible)
        {
            if (_cacheStatsTable != null)
                _cacheStatsTable.SetActive(visible);
        }

        private void SetCacheNote(string message, Color color)
        {
            if (_cacheNoteText == null)
                return;

            _cacheNoteText.text = message ?? "";
            _cacheNoteText.color = color;
            // Deactivated rather than left empty: an empty TMP label still reports a line of
            // preferred height to the content layout group, leaving a gap under the table.
            _cacheNoteText.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        /// <summary>
        /// Human-readable byte size. Invariant culture throughout, so a comma-decimal locale cannot
        /// turn "1.08 GB" into "1,08 GB".
        /// </summary>
        private static string FormatBytes(long bytes) => SettingsFormat.FormatBytes(bytes);

        private void OnClearCache()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Clear Cache clicked");
            if (_clearCacheConfirmPanel != null)
                _clearCacheConfirmPanel.SetActive(true);
        }

        private void OnCancelClearCache()
        {
            if (_clearCacheConfirmPanel != null)
                _clearCacheConfirmPanel.SetActive(false);
        }

        private void OnConfirmClearCache()
        {
            if (_clearCacheConfirmPanel != null)
                _clearCacheConfirmPanel.SetActive(false);

            var cacheManager = ResolveCacheManager();
            if (cacheManager == null)
            {
                Debug.LogWarning("[Periapsis.SettingsPaneUI] CacheManager unavailable — cannot clear the cache.");
                return;
            }

            try
            {
                cacheManager.ClearCache();
                Debug.Log("[Periapsis.SettingsPaneUI] Derived cache cleared.");
                RefreshCacheSection();
                // Row visibility just changed, so the content height changed; without an immediate
                // rebuild the table keeps its old height until the end of the frame.
                RebuildContentLayout();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] ClearCache error: {ex.Message}\n{ex.StackTrace}");
                SetCacheNote("Clearing the cache failed (see log).", UiTheme.Danger);
            }
        }

        // ===== Graphics section (plan 032c) =====

        private void BuildGraphicsSection(Transform parent)
        {
            CreateSectionHeader(parent, "Graphics");

            // One read of the store for the whole section. LoadOrDefaults never throws (it catches
            // and logs internally) and fills in the current display resolution when nothing has
            // been chosen yet, so both models start from something real rather than 0x0. The
            // fallback keeps that property even if LoadOrDefaults were ever to hand back null:
            // CreateDefault() alone has no resolution, and a picker preselecting row 0 while the
            // model says 0x0 would be a caption that lies.
            var loaded = GraphicsSettingsApplier.LoadOrDefaults();
            _appliedGraphics = loaded
                ?? GraphicsSettingsApplier.WithCurrentResolution(GraphicsSettings.CreateDefault());
            _pendingGraphics = _appliedGraphics;

            BuildResolutionOptions();
            _qualityLevelNames = GraphicsSettingsApplier.GetQualityLevelNames();

            // Listeners are attached AFTER the first PopulateDropdown so nothing in construction is
            // mistaken for player input. PopulateDropdown also preselects via SetValueWithoutNotify,
            // so the preselection itself would not have fired them either.
            _resolutionDropdown = CreateDropdownRow(parent, "Resolution", "ResolutionDropdown");
            PopulateDropdown(_resolutionDropdown, FormatResolutionOptions(), IndexOfResolution(_appliedGraphics));
            if (_resolutionDropdown != null)
                _resolutionDropdown.onValueChanged.AddListener(OnResolutionChanged);

            _fullscreenDropdown = CreateDropdownRow(parent, "Fullscreen", "FullscreenDropdown");
            PopulateDropdown(_fullscreenDropdown, FullscreenModeLabels, IndexOfFullscreenMode(_appliedGraphics.FullscreenMode));
            if (_fullscreenDropdown != null)
                _fullscreenDropdown.onValueChanged.AddListener(OnFullscreenModeChanged);

            _qualityDropdown = CreateDropdownRow(parent, "Quality", "QualityDropdown");
            PopulateDropdown(_qualityDropdown, _qualityLevelNames, _appliedGraphics.QualityLevel);
            if (_qualityDropdown != null)
                _qualityDropdown.onValueChanged.AddListener(OnQualityLevelChanged);

            _vsyncDropdown = CreateDropdownRow(parent, "VSync", "VSyncDropdown");
            PopulateDropdown(_vsyncDropdown, VSyncLabels, IndexOfVSync(_appliedGraphics.VSyncCount));
            if (_vsyncDropdown != null)
                _vsyncDropdown.onValueChanged.AddListener(OnVSyncChanged);

            BuildShadowRows(parent);

            _applyGraphicsButton = UiKit.Button(parent, "ApplyGraphicsButton", "Apply Graphics");
            _applyGraphicsButton.onClick.AddListener(OnApplyGraphics);

            // Feedback line, same recipe as the cache section's note: deactivated while empty so it
            // does not leave a blank line in the content layout. A quality or vsync change is its own
            // feedback, but "saved" is not visible any other way.
            _graphicsNoteText = UiKit.Label(
                parent, "GraphicsNoteText", "", UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.TopLeft);
            _graphicsNoteText.raycastTarget = false;
            _graphicsNoteText.textWrappingMode = TextWrappingModes.Normal;
            _graphicsNoteText.gameObject.SetActive(false);
        }

        /// <summary>
        /// Shadow quality dropdown and distance slider. The slider is 0-1 in <see cref="UiKit.Slider"/>, so the
        /// distance is mapped through a square so the short range (50-600 m) gets most of the travel.
        /// </summary>
        private void BuildShadowRows(Transform parent)
        {
            _shadowQualityDropdown = CreateDropdownRow(parent, "Shadows", "ShadowQualityDropdown");
            PopulateDropdown(_shadowQualityDropdown, ShadowQualityLabels, _appliedGraphics.ShadowQuality);
            if (_shadowQualityDropdown != null)
                _shadowQualityDropdown.onValueChanged.AddListener(OnShadowQualityChanged);

            var distanceRow = new GameObject("Row_ShadowDistance");
            distanceRow.transform.SetParent(parent, false);
            distanceRow.AddComponent<RectTransform>();
            var distanceRowElement = distanceRow.AddComponent<LayoutElement>();
            distanceRowElement.flexibleWidth = 1;
            distanceRowElement.flexibleHeight = 0;
            distanceRowElement.minHeight = DropdownRowHeight;
            distanceRowElement.preferredHeight = DropdownRowHeight;
            var distanceLayout = distanceRow.AddComponent<HorizontalLayoutGroup>();
            distanceLayout.spacing = 9;
            distanceLayout.childControlWidth = true;
            distanceLayout.childControlHeight = true;
            distanceLayout.childForceExpandWidth = false;
            distanceLayout.childForceExpandHeight = true;

            var distanceLabel = CreateText(
                distanceRow.transform, "Label", "Shadow distance", UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            var distanceLabelElement = distanceLabel.gameObject.AddComponent<LayoutElement>();
            distanceLabelElement.flexibleWidth = 1;
            distanceLabelElement.flexibleHeight = 0;
            distanceLabel.alignment = TextAlignmentOptions.Left;
            distanceLabel.raycastTarget = false;

            _shadowDistanceSlider = UiKit.Slider(
                distanceRow.transform, "ShadowDistanceSlider",
                ShadowDistanceToSlider(_appliedGraphics.ShadowDistanceMetres),
                FormatShadowDistance, OnShadowDistanceChanged);
            var sliderElement = _shadowDistanceSlider.gameObject.GetComponent<LayoutElement>();
            if (sliderElement == null)
                sliderElement = _shadowDistanceSlider.gameObject.AddComponent<LayoutElement>();
            sliderElement.minWidth = DropdownControlWidth;
            sliderElement.preferredWidth = DropdownControlWidth;
            sliderElement.flexibleWidth = 0;
        }

        // Plan 273: the slider mapping and the label are shared rules (GraphicsSettings, SettingsFormat), so every head's slider agrees.
        private static float ShadowDistanceToSlider(double metres)
        {
            return (float)GraphicsSettings.ShadowDistanceToSlider(metres);
        }

        private static double SliderToShadowDistance(float value)
        {
            return GraphicsSettings.SliderToShadowDistance(value);
        }

        private static string FormatShadowDistance(float sliderValue)
        {
            return SettingsFormat.FormatShadowDistance(SliderToShadowDistance(sliderValue));
        }

        private void OnShadowQualityChanged(int index)
        {
            if (_pendingGraphics == null || index < 0 || index >= ShadowQualityLabels.Length)
                return;

            _pendingGraphics = BuildSettings(
                width: _pendingGraphics.ResolutionWidth,
                height: _pendingGraphics.ResolutionHeight,
                fullscreenMode: _pendingGraphics.FullscreenMode,
                qualityLevel: _pendingGraphics.QualityLevel,
                vsyncCount: _pendingGraphics.VSyncCount,
                shadowQuality: index,
                shadowDistanceMetres: _pendingGraphics.ShadowDistanceMetres);
        }

        private void OnShadowDistanceChanged(float sliderValue)
        {
            if (_pendingGraphics == null)
                return;

            _pendingGraphics = BuildSettings(
                width: _pendingGraphics.ResolutionWidth,
                height: _pendingGraphics.ResolutionHeight,
                fullscreenMode: _pendingGraphics.FullscreenMode,
                qualityLevel: _pendingGraphics.QualityLevel,
                vsyncCount: _pendingGraphics.VSyncCount,
                shadowQuality: _pendingGraphics.ShadowQuality,
                shadowDistanceMetres: SliderToShadowDistance(sliderValue));
        }

        /// <summary>
        /// The resolution choices in dropdown order: everything the display reports, plus the
        /// currently-applied size when the display does not report it.
        /// </summary>
        /// <remarks>
        /// That last case is not hypothetical. In the Editor <c>Screen.currentResolution</c> is the
        /// Game view's size, which is almost never one of the monitor's modes, so a store written
        /// from there holds a size <c>GetAvailableResolutions()</c> cannot return. Adding it keeps the
        /// caption truthful instead of silently preselecting some other row and letting Apply write
        /// that row's size back.
        /// </remarks>
        private void BuildResolutionOptions()
        {
            _resolutionOptions.Clear();

            var reported = GraphicsSettingsApplier.GetAvailableResolutions();
            if (reported != null)
                _resolutionOptions.AddRange(reported);

            if (_appliedGraphics != null &&
                _appliedGraphics.HasResolution &&
                IndexOfResolution(_appliedGraphics) < 0)
            {
                _resolutionOptions.Insert(
                    0, new Vector2Int(_appliedGraphics.ResolutionWidth, _appliedGraphics.ResolutionHeight));
            }
        }

        private List<string> FormatResolutionOptions()
        {
            var labels = new List<string>(_resolutionOptions.Count);
            for (int i = 0; i < _resolutionOptions.Count; i++)
                labels.Add(GraphicsSettingsApplier.FormatResolution(_resolutionOptions[i]));
            return labels;
        }

        private int IndexOfResolution(GraphicsSettings graphics)
        {
            if (graphics == null || !graphics.HasResolution)
                return -1;

            for (int i = 0; i < _resolutionOptions.Count; i++)
            {
                if (_resolutionOptions[i].x == graphics.ResolutionWidth &&
                    _resolutionOptions[i].y == graphics.ResolutionHeight)
                    return i;
            }
            return -1;
        }

        private static int IndexOfFullscreenMode(int code)
        {
            for (int i = 0; i < FullscreenModeCodes.Length; i++)
            {
                if (FullscreenModeCodes[i] == code)
                    return i;
            }

            // Unknown code — a hand-edited store, or a format that grew a fourth mode. Show the
            // format's own default rather than row 0, which would claim "Windowed" for a file that
            // never said that.
            for (int i = 0; i < FullscreenModeCodes.Length; i++)
            {
                if (FullscreenModeCodes[i] == GraphicsSettings.DefaultFullscreenMode)
                    return i;
            }
            return 0;
        }

        private static int IndexOfVSync(int value)
        {
            for (int i = 0; i < VSyncValues.Length; i++)
            {
                if (VSyncValues[i] == value)
                    return i;
            }

            // Same reasoning as IndexOfFullscreenMode: fall back to the format's default, not to
            // "Off", which would misreport a nonsense value as a deliberate choice.
            for (int i = 0; i < VSyncValues.Length; i++)
            {
                if (VSyncValues[i] == GraphicsSettings.DefaultVSyncCount)
                    return i;
            }
            return 0;
        }

        /// <summary>
        /// One picker row: a flexible-width label on the left, a fixed-width <see cref="TMP_Dropdown"/>
        /// on the right — the same label-then-fixed-value-column shape the cache statistics rows use.
        /// </summary>
        /// <remarks>
        /// The returned dropdown has <c>template</c>, <c>captionText</c> and <c>itemText</c> assigned
        /// but no options and no listeners; the caller populates it.
        /// </remarks>
        private TMP_Dropdown CreateDropdownRow(Transform parent, string labelText, string name)
        {
            var rowGo = new GameObject("Row_" + name);
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();
            var rowLayoutElement = rowGo.AddComponent<LayoutElement>();
            rowLayoutElement.flexibleWidth = 1;
            rowLayoutElement.flexibleHeight = 0;
            rowLayoutElement.minHeight = DropdownRowHeight;
            rowLayoutElement.preferredHeight = DropdownRowHeight;
            var rowLayout = rowGo.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 9;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            // forceExpandWidth MUST stay false, for the reason CreateStatRow gives: it would hand
            // leftover width to every child and stretch the control past its intended size.
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = true;

            var label = CreateText(
                rowGo.transform, "Label", labelText, UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            var labelLayoutElement = label.gameObject.AddComponent<LayoutElement>();
            labelLayoutElement.flexibleWidth = 1;
            labelLayoutElement.flexibleHeight = 0;
            label.alignment = TextAlignmentOptions.Left;
            label.raycastTarget = false;

            var dropdownGo = new GameObject(name);
            dropdownGo.transform.SetParent(rowGo.transform, false);
            dropdownGo.AddComponent<RectTransform>();
            var dropdownLayoutElement = dropdownGo.AddComponent<LayoutElement>();
            dropdownLayoutElement.minWidth = DropdownControlWidth;
            dropdownLayoutElement.preferredWidth = DropdownControlWidth;
            dropdownLayoutElement.flexibleWidth = 0;
            dropdownLayoutElement.flexibleHeight = 0;
            dropdownLayoutElement.minHeight = DropdownRowHeight;
            dropdownLayoutElement.preferredHeight = DropdownRowHeight;

            var background = dropdownGo.AddComponent<Image>();
            background.sprite = UiKit.DefaultButtonSprite;
            background.color = UiTheme.InputBg;
            // Raycast target stays ON: TMP_Dropdown opens from OnPointerClick, so the raycaster has
            // to hit a Graphic on this GameObject or the control does nothing when clicked.
            background.raycastTarget = true;

            var dropdown = dropdownGo.AddComponent<TMP_Dropdown>();
            dropdown.targetGraphic = background;

            // Caption, then arrow, then template. Sibling order is draw order, so the template goes
            // last to keep the popup above the caption.
            var caption = CreateText(dropdownGo.transform, "Label", "", UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            var captionRect = caption.GetComponent<RectTransform>();
            captionRect.anchorMin = Vector2.zero;
            captionRect.anchorMax = Vector2.one;
            // Right inset clears the arrow; no wrapping (TMP's default) so a long label clips rather
            // than pushing the caption's height past the row.
            captionRect.offsetMin = new Vector2(12, 3);
            captionRect.offsetMax = new Vector2(-33, -3);
            caption.alignment = TextAlignmentOptions.Left;
            caption.raycastTarget = false;

            var arrowGo = new GameObject("Arrow");
            arrowGo.transform.SetParent(dropdownGo.transform, false);
            var arrowRect = arrowGo.AddComponent<RectTransform>();
            arrowRect.anchorMin = new Vector2(1f, 0.5f);
            arrowRect.anchorMax = new Vector2(1f, 0.5f);
            arrowRect.pivot = new Vector2(0.5f, 0.5f);
            arrowRect.sizeDelta = new Vector2(18, 18);
            arrowRect.anchoredPosition = new Vector2(-16, 0);
            var arrowImage = arrowGo.AddComponent<Image>();
            arrowImage.sprite = DropdownArrowSprite;
            arrowImage.color = UiTheme.TextDim;
            arrowImage.raycastTarget = false;

            TextMeshProUGUI itemLabel;
            dropdown.template = BuildDropdownTemplate(dropdownGo.transform, out itemLabel);
            dropdown.captionText = caption;
            dropdown.itemText = itemLabel;

            return dropdown;
        }

        /// <summary>
        /// Build the popup template a <see cref="TMP_Dropdown"/> needs, and hand back the per-row
        /// text component for the caller to assign to <c>itemText</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is the part that cannot be skipped. A TMP_Dropdown with no template logs "The
        /// dropdown template is not assigned" and opens nothing; one whose template is structurally
        /// wrong logs "The dropdown template is not valid" and also opens nothing. Reading
        /// <c>TMP_Dropdown.SetupTemplate</c>, the requirements are exactly: a <c>Toggle</c> somewhere
        /// below the template that is not the template itself, that Toggle's parent must be a
        /// RectTransform, and <c>itemText</c> must be on the Toggle's GameObject or below it. The
        /// hierarchy below mirrors the one Unity's own TMP dropdown prefab ships with.
        /// </para>
        /// <para>
        /// The template GameObject is left INACTIVE on purpose. <c>TMP_Dropdown.Awake</c> deactivates
        /// it too, but Awake runs when the component is added — before the template exists here — so
        /// deactivating it is this method's job. Left active, the option list renders permanently.
        /// </para>
        /// <para>
        /// The ScrollRect is what keeps a ~30-entry resolution list on screen. <c>TMP_Dropdown.Show</c>
        /// grows the Content to fit every item but never grows the template past its authored height,
        /// so without a scroll path the tail of the list simply runs off the popup.
        /// </para>
        /// </remarks>
        private RectTransform BuildDropdownTemplate(Transform dropdownTransform, out TextMeshProUGUI itemLabel)
        {
            var templateGo = new GameObject("Template");
            templateGo.transform.SetParent(dropdownTransform, false);
            var templateRect = templateGo.AddComponent<RectTransform>();
            // Anchored to the dropdown's bottom edge with its own pivot at its top, so it hangs
            // downward. Show() flips the layout on an axis when the popup would fall outside the
            // root canvas, so a row near the bottom of the screen drops upward instead.
            templateRect.anchorMin = new Vector2(0f, 0f);
            templateRect.anchorMax = new Vector2(1f, 0f);
            templateRect.pivot = new Vector2(0.5f, 1f);
            templateRect.anchoredPosition = Vector2.zero;
            templateRect.sizeDelta = new Vector2(0f, DropdownPopupHeight);

            var templateImage = templateGo.AddComponent<Image>();
            templateImage.sprite = UiKit.DefaultButtonSprite;
            templateImage.color = UiTheme.PanelBgStrong;
            UiKit.Surface(templateImage);
            templateImage.raycastTarget = true;

            var templateScroll = templateGo.AddComponent<ScrollRect>();
            templateScroll.horizontal = false;
            templateScroll.vertical = true;
            templateScroll.movementType = ScrollRect.MovementType.Clamped;
            templateScroll.scrollSensitivity = UiTheme.ScrollStep;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(templateGo.transform, false);
            var viewportRect = viewportGo.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();
            // Fully transparent but still a raycast target, exactly like the pane's own viewport: a
            // drag that starts between two items has to hit a Graphic under this ScrollRect.
            var viewportImage = viewportGo.AddComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0f);
            viewportImage.raycastTarget = true;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            // Deliberately NO layout group here. Show() sizes this rect itself (item height times
            // item count, plus padding it derives from the item's offsets against this one) and
            // positions every item by hand; a VerticalLayoutGroup would fight both.
            contentRect.sizeDelta = new Vector2(0f, DropdownItemHeight + 12f);

            templateScroll.viewport = viewportRect;
            templateScroll.content = contentRect;

            // ---- Item: the row every option is cloned from ----
            var itemGo = new GameObject("Item");
            itemGo.transform.SetParent(contentGo.transform, false);
            var itemRect = itemGo.AddComponent<RectTransform>();
            // Centre-anchored at zero offset, matching Unity's own prefab. Show() derives the
            // popup's top and bottom padding from this rect against the Content rect, so different
            // anchors here silently change how much empty space the list gets.
            itemRect.anchorMin = new Vector2(0f, 0.5f);
            itemRect.anchorMax = new Vector2(1f, 0.5f);
            itemRect.pivot = new Vector2(0.5f, 0.5f);
            itemRect.sizeDelta = new Vector2(0f, DropdownItemHeight);
            itemRect.anchoredPosition = Vector2.zero;

            // UnityEngine.UI.Toggle has to be fully qualified HERE and nowhere else in the project:
            // this class also has a public Toggle() method (open/close the pane), and a simple name
            // in a type position finds the method group first and fails to compile.
            var itemToggle = itemGo.AddComponent<UnityEngine.UI.Toggle>();
            itemToggle.toggleTransition = UnityEngine.UI.Toggle.ToggleTransition.Fade;

            var itemBackgroundGo = new GameObject("Item Background");
            itemBackgroundGo.transform.SetParent(itemGo.transform, false);
            var itemBackgroundRect = itemBackgroundGo.AddComponent<RectTransform>();
            itemBackgroundRect.anchorMin = Vector2.zero;
            itemBackgroundRect.anchorMax = Vector2.one;
            itemBackgroundRect.offsetMin = Vector2.zero;
            itemBackgroundRect.offsetMax = Vector2.zero;
            var itemBackground = itemBackgroundGo.AddComponent<Image>();
            itemBackground.sprite = UiKit.DefaultButtonSprite;
            itemBackground.color = UiTheme.ButtonIdle;
            itemBackground.raycastTarget = true;
            // targetGraphic is what the Toggle's colour tint drives — the hover/press highlight.
            itemToggle.targetGraphic = itemBackground;

            var checkmarkGo = new GameObject("Item Checkmark");
            checkmarkGo.transform.SetParent(itemGo.transform, false);
            var checkmarkRect = checkmarkGo.AddComponent<RectTransform>();
            checkmarkRect.anchorMin = new Vector2(0f, 0.5f);
            checkmarkRect.anchorMax = new Vector2(0f, 0.5f);
            checkmarkRect.pivot = new Vector2(0.5f, 0.5f);
            checkmarkRect.sizeDelta = new Vector2(15, 15);
            checkmarkRect.anchoredPosition = new Vector2(18, 0);
            var checkmark = checkmarkGo.AddComponent<Image>();
            // A plain tinted quad rather than a tick sprite: the project ships no UI atlas, and an
            // Image with no sprite draws a solid rect, so this needs no asset at all.
            checkmark.sprite = UiKit.DefaultButtonSprite;
            checkmark.color = UiTheme.Accent;
            checkmark.raycastTarget = false;
            // graphic is what the Toggle fades in and out with isOn — the selected-row marker.
            itemToggle.graphic = checkmark;

            itemLabel = CreateText(itemGo.transform, "Item Label", "", UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            var itemLabelRect = itemLabel.GetComponent<RectTransform>();
            itemLabelRect.anchorMin = Vector2.zero;
            itemLabelRect.anchorMax = Vector2.one;
            itemLabelRect.offsetMin = new Vector2(33, 1);
            itemLabelRect.offsetMax = new Vector2(-12, -1);
            itemLabel.alignment = TextAlignmentOptions.Left;
            itemLabel.raycastTarget = false;

            // Last statement: everything the template must contain has to exist before it is hidden,
            // and SetupTemplate's GetComponentInChildren<Toggle> skips inactive GameObjects.
            templateGo.SetActive(false);

            return templateRect;
        }

        /// <summary>
        /// Fill a picker and preselect a row WITHOUT firing its change listener.
        /// </summary>
        /// <remarks>
        /// <c>TMP_Dropdown.value</c>'s setter invokes <c>onValueChanged</c>, so preselecting through
        /// it would push the freshly-read model back through a listener that writes to that same
        /// model. That happens to be idempotent here, but <c>SetValueWithoutNotify</c> is the
        /// documented way to keep construction and refresh out of the "player changed something"
        /// path, and it keeps the pickers honest if a listener ever grows side effects.
        /// </remarks>
        private static void PopulateDropdown(TMP_Dropdown dropdown, IList<string> labels, int selectedIndex)
        {
            if (dropdown == null || labels == null)
                return;

            var options = new List<TMP_Dropdown.OptionData>(labels.Count);
            for (int i = 0; i < labels.Count; i++)
                options.Add(new TMP_Dropdown.OptionData(labels[i]));

            dropdown.options = options;
            dropdown.SetValueWithoutNotify(ClampIndex(selectedIndex, labels.Count));
            dropdown.RefreshShownValue();
        }

        /// <summary>
        /// Guard a preselection index against a list that may be shorter than expected — an empty
        /// <c>Screen.resolutions</c>, or a quality asset that lost a level. Out-of-range is clamped
        /// rather than rejected: showing the nearest row beats showing a blank caption.
        /// </summary>
        private static int ClampIndex(int index, int count)
        {
            if (count <= 0 || index < 0)
                return 0;
            return index > count - 1 ? count - 1 : index;
        }

        /// <summary>
        /// Re-sync the four pickers from <see cref="_pendingGraphics"/>. Touches neither the store
        /// nor the display, and fires no listener, so it is safe on every <see cref="Show"/>.
        /// </summary>
        private void RefreshGraphicsSection()
        {
            var model = _pendingGraphics;
            if (model == null)
                return; // BuildGraphicsSection has not run, so there is no UI to sync.

            PopulateDropdown(_resolutionDropdown, FormatResolutionOptions(), IndexOfResolution(model));
            PopulateDropdown(_fullscreenDropdown, FullscreenModeLabels, IndexOfFullscreenMode(model.FullscreenMode));
            PopulateDropdown(_qualityDropdown, _qualityLevelNames, model.QualityLevel);
            PopulateDropdown(_vsyncDropdown, VSyncLabels, IndexOfVSync(model.VSyncCount));

            PopulateDropdown(_shadowQualityDropdown, ShadowQualityLabels, model.ShadowQuality);
            if (_shadowDistanceSlider != null)
            {
                var sliderValue = ShadowDistanceToSlider(model.ShadowDistanceMetres);
                UiKit.SetSliderValue(_shadowDistanceSlider, sliderValue, FormatShadowDistance(sliderValue));
            }
        }

        /// <summary>
        /// A new <see cref="GraphicsSettings"/>. The model is immutable (<c>init</c>-only), so every
        /// picker change builds a fresh instance instead of mutating one — which is also what makes
        /// the revert path safe: the value captured before Apply cannot be changed by anything that
        /// happens after it. Callers pass named arguments; five positional ints of the same type
        /// would be one transposition away from writing a resolution into the quality field.
        /// </summary>
        private static GraphicsSettings BuildSettings(int width, int height, int fullscreenMode, int qualityLevel, int vsyncCount, int shadowQuality, double shadowDistanceMetres)
        {
            return new GraphicsSettings
            {
                ResolutionWidth = width,
                ResolutionHeight = height,
                FullscreenMode = fullscreenMode,
                QualityLevel = qualityLevel,
                VSyncCount = vsyncCount,
                ShadowQuality = shadowQuality,
                ShadowDistanceMetres = shadowDistanceMetres,
            };
        }

        private void OnResolutionChanged(int index)
        {
            if (_pendingGraphics == null || index < 0 || index >= _resolutionOptions.Count)
                return;

            var size = _resolutionOptions[index];
            _pendingGraphics = BuildSettings(
                width: size.x,
                height: size.y,
                fullscreenMode: _pendingGraphics.FullscreenMode,
                qualityLevel: _pendingGraphics.QualityLevel,
                vsyncCount: _pendingGraphics.VSyncCount,
                shadowQuality: _pendingGraphics.ShadowQuality,
                shadowDistanceMetres: _pendingGraphics.ShadowDistanceMetres);
        }

        private void OnFullscreenModeChanged(int index)
        {
            if (_pendingGraphics == null || index < 0 || index >= FullscreenModeCodes.Length)
                return;

            // The dropdown index is NOT the mode code. Unity's FullScreenMode numbering disagrees
            // with this format's, and FullscreenModeCodes exists so nothing here ever confuses the
            // two. See GraphicsSettingsApplier.ToFullScreenMode.
            _pendingGraphics = BuildSettings(
                width: _pendingGraphics.ResolutionWidth,
                height: _pendingGraphics.ResolutionHeight,
                fullscreenMode: FullscreenModeCodes[index],
                qualityLevel: _pendingGraphics.QualityLevel,
                vsyncCount: _pendingGraphics.VSyncCount,
                shadowQuality: _pendingGraphics.ShadowQuality,
                shadowDistanceMetres: _pendingGraphics.ShadowDistanceMetres);
        }

        private void OnQualityLevelChanged(int index)
        {
            if (_pendingGraphics == null || index < 0 || index >= _qualityLevelNames.Length)
                return;

            _pendingGraphics = BuildSettings(
                width: _pendingGraphics.ResolutionWidth,
                height: _pendingGraphics.ResolutionHeight,
                fullscreenMode: _pendingGraphics.FullscreenMode,
                qualityLevel: index,
                vsyncCount: _pendingGraphics.VSyncCount,
                shadowQuality: _pendingGraphics.ShadowQuality,
                shadowDistanceMetres: _pendingGraphics.ShadowDistanceMetres);
        }

        private void OnVSyncChanged(int index)
        {
            if (_pendingGraphics == null || index < 0 || index >= VSyncValues.Length)
                return;

            _pendingGraphics = BuildSettings(
                width: _pendingGraphics.ResolutionWidth,
                height: _pendingGraphics.ResolutionHeight,
                fullscreenMode: _pendingGraphics.FullscreenMode,
                qualityLevel: _pendingGraphics.QualityLevel,
                vsyncCount: VSyncValues[index],
                shadowQuality: _pendingGraphics.ShadowQuality,
                shadowDistanceMetres: _pendingGraphics.ShadowDistanceMetres);
        }

        /// <summary>
        /// Apply the pending settings to the display. Persisting them is a separate decision — see
        /// the resolution branch below.
        /// </summary>
        private void OnApplyGraphics()
        {
            var pending = _pendingGraphics;
            if (pending == null)
                return;

            Debug.Log(
                "[Periapsis.SettingsPaneUI] Apply Graphics clicked: " +
                $"{pending.ResolutionWidth}x{pending.ResolutionHeight} mode={pending.FullscreenMode} " +
                $"quality={pending.QualityLevel} vsync={pending.VSyncCount}");

            // Supersede any confirmation still running. A second Apply is a new decision, and
            // letting the first countdown expire afterwards would write settings this one has
            // already replaced — including, if this Apply changed the resolution back, resurrecting
            // the very values the player just undid.
            AbandonResolutionConfirmation();

            // Captured before anything is applied. _appliedGraphics must keep holding this value
            // until the change is confirmed, because it is what Revert restores.
            var previous = _appliedGraphics ?? pending;

            bool resolutionChanged =
                previous.ResolutionWidth != pending.ResolutionWidth ||
                previous.ResolutionHeight != pending.ResolutionHeight;

            try
            {
                GraphicsSettingsApplier.ApplyAll(pending);
            }
            catch (System.Exception ex)
            {
                // Screen.SetResolution and the quality switch are the parts that can throw on a
                // display that rejects the mode. Report and stop: a change that did not take must
                // not be written to disk.
                Debug.LogError($"[Periapsis.SettingsPaneUI] ApplyAll error: {ex.Message}\n{ex.StackTrace}");
                SetGraphicsNote("Could not apply graphics settings (see log).", UiTheme.Danger);
                return;
            }

            if (!resolutionChanged)
            {
                // Nothing that can make the screen unreadable moved, so there is nothing to confirm
                // and no reason to defer the write. GraphicsSettingsApplier.Save logs its own
                // failure rather than throwing.
                GraphicsSettingsApplier.Save(pending);
                _appliedGraphics = pending;
                SetGraphicsNote("Graphics settings applied and saved.", UiTheme.Good);
                return;
            }

            // Resolution DID change. Plan 032c is explicit that an unconfirmed resolution is never
            // persisted — a player who cannot read the screen must be able to quit and get the old
            // one back at the next launch. So: apply now (they have to see it to judge it), but hold
            // the write until the countdown expires un-reverted. This is where the task doc's
            // "Apply calls Save() immediately" is deliberately not followed; the plan doc states the
            // intent and wins.
            _awaitingConfirmation = pending;
            ShowResolutionRevertPrompt();
            SetGraphicsNote(
                "Resolution applied — not saved until the countdown finishes.",
                UiTheme.Warning);
        }

        /// <summary>
        /// Confirmation overlay for a resolution change. Same canvas-level pattern as
        /// <see cref="BuildClearCacheConfirmPanel"/>: parented to the canvas, NOT to
        /// <see cref="_panel"/>, so it draws above the pane and cannot scroll away with the content
        /// while the countdown runs.
        /// </summary>
        private void BuildResolutionRevertPanel(Transform canvasTransform)
        {
            _revertPromptPanel = new GameObject("ResolutionRevertPanel");
            _revertPromptPanel.transform.SetParent(canvasTransform, false);
            var panelRect = _revertPromptPanel.AddComponent<RectTransform>();
            panelRect.sizeDelta = new Vector2(570, 240);
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _revertPromptPanel.AddComponent<Image>();
            panelImage.color = UiTheme.PanelBgStrong;
            UiKit.Surface(panelImage);
            // Swallow clicks, for the reason the Clear Cache prompt gives plus one more: during this
            // prompt a stray click through to the pane could land on a second Apply.
            panelImage.raycastTarget = true;

            var panelLayout = _revertPromptPanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(24, 24, 24, 24);
            panelLayout.spacing = 15;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            _revertPromptText = CreateText(
                panelLayout.transform, "PromptText", RevertPromptMessage, UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            _revertPromptText.alignment = TextAlignmentOptions.Center;
            _revertPromptText.raycastTarget = false;
            _revertPromptText.textWrappingMode = TextWrappingModes.Normal;

            var revertButton = UiKit.Button(panelLayout.transform, "RevertButton", "Revert");
            revertButton.onClick.AddListener(OnRevertResolution);

            _revertPromptPanel.SetActive(false);
        }

        private void ShowResolutionRevertPrompt()
        {
            StopRevertCountdown();

            if (_revertPromptPanel != null)
            {
                SetRevertCountdownText(RevertCountdownSeconds);
                _revertPromptPanel.SetActive(true);
            }

            if (!isActiveAndEnabled)
            {
                // Unity refuses to start a coroutine on a disabled component. With no countdown
                // there is nothing to expire the confirmation, so do not leave a prompt on screen
                // claiming otherwise — say what actually happened instead, and drop the snapshot so
                // nothing can be persisted by a countdown that is not running.
                Debug.LogWarning("[Periapsis.SettingsPaneUI] Pane is not active — resolution applied but cannot be confirmed by countdown.");
                _awaitingConfirmation = null;
                SetGraphicsNote("Resolution applied but could not be confirmed; it will not be saved.", UiTheme.Warning);
                if (_revertPromptPanel != null)
                    _revertPromptPanel.SetActive(false);
                return;
            }

            _revertCoroutine = StartCoroutine(ResolutionRevertCountdown());
        }

        /// <summary>
        /// Tick the prompt down, then confirm. A coroutine rather than a poll: a permanent
        /// per-frame tick to serve a prompt that appears at most once per Apply is waste. Stopping
        /// it is <see cref="StopRevertCountdown"/>, which <see cref="Hide"/> calls.
        /// </summary>
        private IEnumerator ResolutionRevertCountdown()
        {
            // Unscaled on purpose: a countdown that exists to rescue an unreadable display must not
            // be stretched or frozen by anything that changes Time.timeScale.
            float remaining = RevertCountdownSeconds;
            while (remaining > 0f)
            {
                SetRevertCountdownText(remaining);
                yield return null;
                remaining -= Time.unscaledDeltaTime;
            }

            // Cleared before confirming, so nothing downstream sees a live handle for a countdown
            // that has already finished.
            _revertCoroutine = null;
            ConfirmResolutionChange();
        }

        private void SetRevertCountdownText(float remaining)
        {
            if (_revertPromptText == null)
                return;

            // Ceil so the first frame reads "5" and the last reads "1"; Floor would open on "4" and
            // close on "0", which looks like the countdown started late.
            int seconds = ResolutionRules.CountdownLabelSeconds(remaining);

            _revertPromptText.text = string.Format(
                CultureInfo.InvariantCulture,
                "{0}\nKeeping this resolution in {1}...",
                RevertPromptMessage,
                seconds);
        }

        /// <summary>The countdown expired un-reverted: persist what was applied five seconds ago.</summary>
        private void ConfirmResolutionChange()
        {
            if (_revertPromptPanel != null)
                _revertPromptPanel.SetActive(false);

            // The snapshot, not _pendingGraphics. The prompt does not cover the whole pane, so the
            // pickers are still clickable while the countdown runs; persisting whatever they happen
            // to say now would save a quality or vsync value that was never applied.
            var confirmed = _awaitingConfirmation;
            _awaitingConfirmation = null;
            if (confirmed == null)
                return;

            // This is the moment plan 032c calls "confirmed", so this is the moment the resolution
            // is allowed to reach the store — and not one frame earlier.
            GraphicsSettingsApplier.Save(confirmed);
            _appliedGraphics = confirmed;
            Debug.Log($"[Periapsis.SettingsPaneUI] Resolution change confirmed and saved: {confirmed.ResolutionWidth}x{confirmed.ResolutionHeight}");
            SetGraphicsNote("Graphics settings applied and saved.", UiTheme.Good);
        }

        private void OnRevertResolution()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Revert clicked");

            // Read the target BEFORE abandoning anything. _appliedGraphics still holds the
            // pre-change settings — the countdown never moved it forward — and that, not the
            // pending model, is what has to go back on screen.
            var restore = _appliedGraphics;

            AbandonResolutionConfirmation();

            if (restore == null)
                return;

            try
            {
                GraphicsSettingsApplier.ApplyAll(restore);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] Revert ApplyAll error: {ex.Message}\n{ex.StackTrace}");
                SetGraphicsNote("Could not revert the resolution (see log).", UiTheme.Danger);
                return;
            }

            // Deliberately NOT saved. The rejected values never reach the store, and the store
            // already holds `restore`, so disk and screen agree again without a write.
            _pendingGraphics = restore;
            RefreshGraphicsSection();
            SetGraphicsNote("Resolution change reverted.", UiTheme.Warning);
        }

        /// <summary>
        /// End an in-flight resolution confirmation WITHOUT persisting it: stop the countdown, hide
        /// the prompt, drop the snapshot. Three callers, all of which mean "this change was never
        /// confirmed" — <see cref="Hide"/> (the player walked away), <see cref="OnRevertResolution"/>
        /// (the player rejected it) and a second <see cref="OnApplyGraphics"/> (the player superseded
        /// it). Keeping them on one path is what stops any of them from leaving a live coroutine
        /// behind that later saves something nobody accepted.
        /// </summary>
        private void AbandonResolutionConfirmation()
        {
            StopRevertCountdown();
            if (_revertPromptPanel != null)
                _revertPromptPanel.SetActive(false);
            _awaitingConfirmation = null;
        }

        private void StopRevertCountdown()
        {
            if (_revertCoroutine == null)
                return;

            StopCoroutine(_revertCoroutine);
            _revertCoroutine = null;
        }

        private void SetGraphicsNote(string message, Color color)
        {
            if (_graphicsNoteText == null)
                return;

            _graphicsNoteText.text = message ?? "";
            _graphicsNoteText.color = color;
            // Deactivated rather than left empty, for the reason SetCacheNote gives: an empty TMP
            // label still reports a line of preferred height to the content layout group.
            bool visible = !string.IsNullOrEmpty(message);
            _graphicsNoteText.gameObject.SetActive(visible);
            // Showing or hiding the note changes the content height, so rebuild now rather than at
            // the end of the frame — same reason OnConfirmClearCache does it.
            RebuildContentLayout();
        }

        // ===== Controls section (plan 032d) =====
        //
        // Read-only over InputActionCatalog: the row set is built once from the catalog (which is
        // immutable at runtime) and every repaint asks InputBindings what an action is bound to now.
        // Nothing here hardcodes a key or an action ID, so a catalog entry added later appears in the
        // pane with no change to this file.

        /// <summary>Sub-heading the developer fixtures and cheats are grouped under.</summary>
        private const string DeveloperSubHeading = "Dev";

        /// <summary>One binding row. Built once; only its text and colours change afterwards.</summary>
        private sealed class ControlsRow
        {
            public InputActionDefinition Definition;
            public GameObject Root;

            /// <summary>Listening-mode tint. Never a raycast target — see CreateControlsRow.</summary>
            public Image Background;

            public TextMeshProUGUI Name;
            public TextMeshProUGUI Key;
            public Button RemapButton;

            /// <summary>The button's own child label, so it can read "Cancel" while listening.</summary>
            public TextMeshProUGUI RemapLabel;
        }

        // ===== Audio (plan 315) =====

        private Slider _masterVolumeSlider, _effectsVolumeSlider, _uiVolumeSlider;

        /// <summary>Master, effects and interface volume sliders (0 to 100 %), stored in the shared settings file the other heads read.</summary>
        private void BuildAudioSection(Transform parent)
        {
            CreateSectionHeader(parent, "Sound");
            var mix = FlightSoundPlayer.Mix;
            _masterVolumeSlider = BuildVolumeRow(parent, "Master volume", "MasterVolumeSlider", mix.Master);
            _effectsVolumeSlider = BuildVolumeRow(parent, "Effects volume", "EffectsVolumeSlider", mix.Effects);
            _uiVolumeSlider = BuildVolumeRow(parent, "Interface volume", "UiVolumeSlider", mix.Ui);
            var note = UiKit.Label(
                parent, "AudioNoteText", "Engines, wind and staging follow the effects volume, button clicks the interface volume; the master scales both. The other heads read the same settings.",
                UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.TopLeft);
            note.raycastTarget = false;
            note.textWrappingMode = TextWrappingModes.Normal;
        }

        private Slider BuildVolumeRow(Transform parent, string label, string sliderName, double value)
        {
            var row = new GameObject("Row_" + sliderName);
            row.transform.SetParent(parent, false);
            row.AddComponent<RectTransform>();
            var rowElement = row.AddComponent<LayoutElement>();
            rowElement.flexibleWidth = 1;
            rowElement.flexibleHeight = 0;
            rowElement.minHeight = DropdownRowHeight;
            rowElement.preferredHeight = DropdownRowHeight;
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 9;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            var text = CreateText(row.transform, "Label", label, UiTheme.FontBody, FontStyles.Normal, UiTheme.Text);
            var textElement = text.gameObject.AddComponent<LayoutElement>();
            textElement.flexibleWidth = 1;
            textElement.flexibleHeight = 0;
            text.alignment = TextAlignmentOptions.Left;
            text.raycastTarget = false;

            var slider = UiKit.Slider(
                row.transform, sliderName, (float)value, v => SoundSettings.FormatPercent(v), _ => OnVolumeChanged());
            var sliderElement = slider.gameObject.GetComponent<LayoutElement>();
            if (sliderElement == null)
                sliderElement = slider.gameObject.AddComponent<LayoutElement>();
            sliderElement.minWidth = DropdownControlWidth;
            sliderElement.preferredWidth = DropdownControlWidth;
            sliderElement.flexibleWidth = 0;
            return slider;
        }

        private void OnVolumeChanged()
        {
            if (_masterVolumeSlider == null || _effectsVolumeSlider == null || _uiVolumeSlider == null)
                return;
            FlightSoundPlayer.SetMix(new SoundSettings
            {
                Master = _masterVolumeSlider.value,
                Effects = _effectsVolumeSlider.value,
                Ui = _uiVolumeSlider.value,
            });
        }

        private void BuildControlsSection(Transform parent)
        {
            CreateSectionHeader(parent, "Controls");

            // Scope line first, so a player hunting for a mouse binding sees this before scrolling
            // through ~70 keyboard rows looking for one that does not exist.
            var scopeNote = CreateText(
                parent,
                "ControlsScopeNote",
                "Keyboard only for now — mouse buttons, scroll and gamepad are not configurable yet.",
                UiTheme.FontSmall,
                FontStyles.Normal,
                BindingReasonColor);
            scopeNote.alignment = TextAlignmentOptions.TopLeft;
            scopeNote.raycastTarget = false;
            scopeNote.textWrappingMode = TextWrappingModes.Normal;

            // Internal ScrollView for the binding rows. 71 rows at ~22px each is ~1500px — far
            // more than the content area can show. The scroll view fills the remaining space
            // between the scope note and the reset button (flexibleHeight = 1).
            var scrollGo = new GameObject("ControlsScrollView");
            scrollGo.transform.SetParent(parent, false);
            scrollGo.AddComponent<RectTransform>();
            var scrollLayoutElement = scrollGo.AddComponent<LayoutElement>();
            scrollLayoutElement.flexibleWidth = 1;
            scrollLayoutElement.flexibleHeight = 1;
            scrollLayoutElement.minHeight = 120;

            var scrollImage = scrollGo.AddComponent<Image>();
            scrollImage.color = UiTheme.InputBg;
            // raycastTarget stays ON: a drag that starts on empty space has to hit a Graphic whose
            // ancestor chain contains the ScrollRect, or drag-to-scroll does nothing.
            scrollImage.raycastTarget = true;

            _controlsScrollRect = scrollGo.AddComponent<ScrollRect>();
            _controlsScrollRect.movementType = ScrollRect.MovementType.Clamped;
            _controlsScrollRect.vertical = true;
            _controlsScrollRect.horizontal = false;
            _controlsScrollRect.scrollSensitivity = Mathf.Max(ScrollSensitivity, UiTheme.ScrollStep);

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRect = viewportGo.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();
            var viewportImage = viewportGo.AddComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0f);
            viewportImage.raycastTarget = true;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = Vector2.zero;

            var contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(12, 12, 6, 6);
            contentLayout.spacing = 3;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            var contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _controlsScrollRect.content = contentRect;
            _controlsScrollRect.viewport = viewportRect;

            // Built inside a guard because the catalog's own type initialiser throws on a duplicate
            // action ID. A pane that cannot list the bindings should still open, still show its
            // other three sections, and still have a working Close button.
            string buildError = null;
            try
            {
                BuildControlsRows(contentGo.transform);
            }
            catch (System.Exception ex)
            {
                buildError = "Could not list the key bindings (see log).";
                Debug.LogError($"[Periapsis.SettingsPaneUI] BuildControlsRows error: {ex.Message}\n{ex.StackTrace}");
            }

            _resetControlsButton = UiKit.Button(parent, "ResetControlsButton", "Reset to Defaults...");
            _resetControlsButton.onClick.AddListener(OnResetControls);
            if (_controlsRows.Count == 0 && _resetControlsButton != null)
                _resetControlsButton.interactable = false;

            _controlsNoteText = UiKit.Label(parent, "ControlsNoteText", "", UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.TopLeft);
            _controlsNoteText.raycastTarget = false;
            _controlsNoteText.textWrappingMode = TextWrappingModes.Normal;
            // Deactivated while empty, for the reason SetCacheNote gives: an empty TMP label still
            // reports a line of preferred height to the content layout group.
            _controlsNoteText.gameObject.SetActive(false);

            if (buildError != null)
                SetControlsNote(buildError, UiTheme.Danger);
        }

        /// <summary>
        /// One group per catalog context, in <see cref="InputActionCatalog.Contexts"/> order, with
        /// the developer actions split out under their own sub-heading inside the group they belong
        /// to.
        /// </summary>
        /// <remarks>
        /// Two passes over each context rather than a sort: the <c>flight.dev_*</c> entries are a
        /// fixture spawner, a CSV logger, a torque dump and an infinite-propellant cheat, and left
        /// interleaved with the real flight controls they read as flight controls. Ordering them
        /// last under a "Dev" heading is the difference between a player finding a cheat by accident
        /// and a developer finding it on purpose.
        /// </remarks>
        private void BuildControlsRows(Transform parent)
        {
            _controlsRows.Clear();

            var contexts = InputActionCatalog.Contexts;
            if (contexts == null)
                return;

            for (int c = 0; c < contexts.Count; c++)
            {
                var context = contexts[c];
                if (string.IsNullOrEmpty(context))
                    continue;

                // Materialised once: ByContext is a yielding iterator and the dev/player split needs
                // two passes over the same entries.
                var entries = new List<InputActionDefinition>();
                foreach (var definition in InputActionCatalog.ByContext(context))
                {
                    if (definition != null && !string.IsNullOrEmpty(definition.Id))
                        entries.Add(definition);
                }

                if (entries.Count == 0)
                    continue;

                CreateControlsGroupHeader(
                    parent, "ControlsGroup_", ContextDisplayName(context), UiTheme.FontBody, BindingGroupHeaderColor);

                bool devHeadingCreated = false;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool developerPass = pass == 1;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (entries[i].IsDeveloperAction != developerPass)
                            continue;

                        if (developerPass && !devHeadingCreated)
                        {
                            CreateControlsGroupHeader(
                                parent, "ControlsDevGroup_", DeveloperSubHeading, UiTheme.FontBody, BindingDevHeaderColor);
                            devHeadingCreated = true;
                        }

                        var row = CreateControlsRow(parent, entries[i]);
                        if (row != null)
                            _controlsRows.Add(row);
                    }
                }
            }
        }

        /// <summary>
        /// Player-facing name for a catalog context. A switch on the catalog's own constants rather
        /// than a capitaliser: "ui" upper-cases to "Ui", "freecam" to "Freecam", and "eva" is an
        /// initialism that has to stay upper-case.
        /// </summary>
        private static string ContextDisplayName(string context)
        {
            switch (context)
            {
                case InputActionCatalog.ContextFlight: return "Flight";
                case InputActionCatalog.ContextCamera: return "Camera";
                case InputActionCatalog.ContextFreeCamera: return "Free camera";
                case InputActionCatalog.ContextEditor: return "Vessel editor";
                case InputActionCatalog.ContextDebug: return "Debug and viewer";
                case InputActionCatalog.ContextUserInterface: return "UI";
                default:
                    // A context the catalog grew after this switch was written. Show something
                    // readable rather than dropping the group: the bindings still work, and a
                    // missing heading is the kind of gap nobody reports.
                    return string.IsNullOrEmpty(context)
                        ? "Other"
                        : char.ToUpperInvariant(context[0]).ToString() + context.Substring(1);
            }
        }

        private void CreateControlsGroupHeader(
            Transform parent, string namePrefix, string title, float fontSize, Color color)
        {
            var text = CreateText(parent, namePrefix + title.Replace(' ', '_'), title, fontSize, FontStyles.Bold, color);
            text.alignment = TextAlignmentOptions.Left;
            text.raycastTarget = false;

            // The LayoutElement is load-bearing, for the reason CreateSectionHeader's divider gives:
            // the group container controls child height, and a LayoutElement sits at a higher layout
            // priority than TMP's own ILayoutElement, so without an explicit height here the heading
            // would take the size CreateText baked into sizeDelta instead of the one asked for.
            var layoutElement = text.gameObject.AddComponent<LayoutElement>();
            layoutElement.flexibleWidth = 1;
            layoutElement.flexibleHeight = 0;
            layoutElement.minHeight = fontSize + 6f;
            layoutElement.preferredHeight = fontSize + 6f;
        }

        /// <summary>
        /// One binding row: name on the left, current key on the right, and a Remap button when the
        /// catalog says the action is remappable. A frozen action gets a reason line instead of a
        /// button, so the player is told why rather than left with a control that does nothing.
        /// </summary>
        /// <remarks>
        /// The row root deliberately carries NO LayoutElement. Its own VerticalLayoutGroup is what
        /// knows the row's height (fixed main line, plus a reason line for frozen rows only), and a
        /// LayoutElement at priority 1 would suppress the layout group's priority-0 contribution and
        /// collapse the row. The cache stat rows can set an explicit height because they are always
        /// single-line; this one is not.
        /// </remarks>
        private ControlsRow CreateControlsRow(Transform parent, InputActionDefinition definition)
        {
            if (definition == null)
                return null;

            var id = definition.Id ?? "";
            var rowGo = new GameObject("ControlsRow_" + id.Replace('.', '_'));
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();

            // Listening-mode tint. raycastTarget stays OFF: a drag that starts on a row has to reach
            // the ScrollRect below it, or the section stops scrolling wherever a row covers it.
            var background = rowGo.AddComponent<Image>();
            background.sprite = UiKit.DefaultButtonSprite;
            background.color = BindingRowIdleTint;
            background.raycastTarget = false;

            var rowLayout = rowGo.AddComponent<VerticalLayoutGroup>();
            // 6px either side so the highlight extends a little past the text without shifting it.
            rowLayout.padding = new RectOffset(6, 6, 0, 0);
            rowLayout.spacing = 0;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;

            // ---- Main line: name | key | Remap ----
            var lineGo = new GameObject("MainLine");
            lineGo.transform.SetParent(rowGo.transform, false);
            lineGo.AddComponent<RectTransform>();
            var lineLayoutElement = lineGo.AddComponent<LayoutElement>();
            lineLayoutElement.flexibleWidth = 1;
            lineLayoutElement.flexibleHeight = 0;
            lineLayoutElement.minHeight = BindingRowHeight;
            lineLayoutElement.preferredHeight = BindingRowHeight;
            var lineLayout = lineGo.AddComponent<HorizontalLayoutGroup>();
            lineLayout.spacing = 9;
            lineLayout.childControlWidth = true;
            lineLayout.childControlHeight = true;
            // forceExpandWidth MUST stay false, for the reason CreateStatRow gives: it would hand
            // leftover width to every child equally and push the key column out of alignment.
            lineLayout.childForceExpandWidth = false;
            lineLayout.childForceExpandHeight = true;

            var name = CreateText(
                lineGo.transform,
                "Name",
                string.IsNullOrEmpty(definition.DisplayName) ? id : definition.DisplayName,
                UiTheme.FontBody,
                FontStyles.Normal,
                BindingNameColor);
            var nameLayoutElement = name.gameObject.AddComponent<LayoutElement>();
            nameLayoutElement.flexibleWidth = 1;
            nameLayoutElement.flexibleHeight = 0;
            name.alignment = TextAlignmentOptions.Left;
            name.raycastTarget = false;

            var key = CreateText(lineGo.transform, "Key", "", UiTheme.FontBody, FontStyles.Normal, BindingKeyColor);
            var keyLayoutElement = key.gameObject.AddComponent<LayoutElement>();
            keyLayoutElement.preferredWidth = BindingKeyColumnWidth;
            keyLayoutElement.flexibleWidth = 0;
            keyLayoutElement.flexibleHeight = 0;
            key.alignment = TextAlignmentOptions.Right;
            key.raycastTarget = false;

            Button remapButton = null;
            TextMeshProUGUI remapLabel = null;
            if (definition.Remappable)
            {
                remapButton = UiKit.Button(lineGo.transform, "RemapButton", RemapButtonLabel);

                // UiKit.Button sizes for a full-width section button (flexibleWidth 1, height 35).
                // In a row it has to be a small fixed chip, so override the LayoutElement it added.
                var remapLayoutElement = remapButton.GetComponent<LayoutElement>();
                if (remapLayoutElement != null)
                {
                    remapLayoutElement.flexibleWidth = 0;
                    remapLayoutElement.flexibleHeight = 0;
                    remapLayoutElement.minWidth = BindingRemapButtonWidth;
                    remapLayoutElement.preferredWidth = BindingRemapButtonWidth;
                    remapLayoutElement.minHeight = BindingRemapButtonHeight;
                    remapLayoutElement.preferredHeight = BindingRemapButtonHeight;
                }

                remapLabel = remapButton.GetComponentInChildren<TextMeshProUGUI>();
            }

            var row = new ControlsRow
            {
                Definition = definition,
                Root = rowGo,
                Background = background,
                Name = name,
                Key = key,
                RemapButton = remapButton,
                RemapLabel = remapLabel,
            };

            // Captured per row after the object exists: the closure is what ties this click to this
            // action, and there is no index or ID lookup for it to get wrong later.
            if (remapButton != null)
                remapButton.onClick.AddListener(() => OnRemapClicked(row));

            // ---- Reason line, frozen rows only ----
            if (!definition.Remappable)
            {
                var reason = string.IsNullOrEmpty(definition.NotRemappableReason)
                    ? "Not remappable."
                    : definition.NotRemappableReason;
                var reasonText = CreateText(rowGo.transform, "Reason", reason, UiTheme.FontSmall, FontStyles.Normal, BindingReasonColor);
                reasonText.alignment = TextAlignmentOptions.TopLeft;
                reasonText.raycastTarget = false;
                // Wrapped so a reason the catalog lengthens later still shows in full; it fits on
                // one line today, and TMP sizes the row from its own preferred height.
                reasonText.textWrappingMode = TextWrappingModes.Normal;
            }

            return row;
        }

        /// <summary>
        /// Repaint every row from <see cref="InputBindings"/>. Read-only: touches neither the store
        /// nor the bindings, so it is safe on every <see cref="Show"/>.
        /// </summary>
        private void RefreshControlsSection()
        {
            if (_controlsRows.Count == 0)
                return;

            for (int i = 0; i < _controlsRows.Count; i++)
                UpdateControlsRow(_controlsRows[i]);

            // Row content just changed and the note under the section can appear or disappear with
            // it, so the content height is not necessarily what it was: rebuild now rather than at
            // the end of the frame, for the reason OnConfirmClearCache does. Show() rebuilds again
            // immediately after calling this; one extra immediate pass on a user-initiated open is
            // cheaper than a call site that forgets one.
            RebuildContentLayout();
        }

        private void UpdateControlsRow(ControlsRow row)
        {
            if (row == null || row.Root == null)
                return;

            var definition = row.Definition;
            if (definition == null)
                return;

            bool listening = string.Equals(_listeningActionId, definition.Id, System.StringComparison.Ordinal);
            bool frozen = !definition.Remappable;

            if (row.Name != null)
                row.Name.color = frozen ? BindingNameFrozenColor : BindingNameColor;

            if (row.Key != null)
            {
                if (listening)
                {
                    row.Key.text = ListeningPrompt;
                    row.Key.color = BindingKeyListeningColor;
                }
                else
                {
                    row.Key.text = DescribeBinding(definition);
                    // Greyed for a frozen row; accent blue for one the player has moved, so a
                    // non-default binding is visible without reading every label.
                    row.Key.color = frozen
                        ? BindingKeyFrozenColor
                        : (IsActionRemapped(definition.Id) ? BindingKeyRemappedColor : BindingKeyColor);
                }
            }

            if (row.Background != null)
                row.Background.color = listening ? BindingRowListeningTint : BindingRowIdleTint;

            // The button doubles as the mouse-only way out of listening mode.
            if (row.RemapLabel != null)
                row.RemapLabel.text = listening ? CancelButtonLabel : RemapButtonLabel;
        }

        /// <summary>
        /// The text a row's key cell shows when it is not listening: the layout-accurate name of
        /// whatever the action is bound to right now, override or catalog default.
        /// </summary>
        private static string DescribeBinding(InputActionDefinition definition)
        {
            try
            {
                var name = InputBindings.GetKeyDisplayName(definition.Id);
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] Could not read the binding for '{definition.Id}': {ex.Message}");
            }

            // Never leave the cell empty: a row with no key in it reads as a control that does
            // nothing, which is the exact misreading the frozen rows' reason line exists to prevent.
            // The catalog's raw enum name is uglier but honest.
            return string.IsNullOrEmpty(definition.DefaultKeyName) ? "(unbound)" : definition.DefaultKeyName;
        }

        private static string DescribeKey(Key key)
        {
            try
            {
                var name = InputBindings.KeyDisplayName(key);
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] KeyDisplayName error: {ex.Message}");
            }
            return key.ToString();
        }

        private static bool IsActionRemapped(string actionId)
        {
            try
            {
                return InputBindings.IsRemapped(actionId);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] IsRemapped('{actionId}') error: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Escape, polled here rather than taken from <see cref="InputBindings.ReadPressedKeyThisFrame"/>
        /// — that method deliberately excludes Escape so the key can cancel a remap instead of being
        /// captured by it, which means this pane has to notice the press itself.
        /// </summary>
        private static bool WasEscapePressedThisFrame()
        {
            try
            {
                var keyboard = Keyboard.current;
                return keyboard != null && keyboard[Key.Escape].wasPressedThisFrame;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] Escape poll error: {ex.Message}");
                return false;
            }
        }

        // ---- Listening mode ----

        private void OnRemapClicked(ControlsRow row)
        {
            if (row == null || row.Definition == null)
                return;

            var definition = row.Definition;
            if (!definition.Remappable)
            {
                // Unreachable: no button is created for a frozen row. Kept because the alternative
                // is a binding InputBindings.SetKey would refuse anyway, silently.
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] '{definition.Id}' is not remappable: {definition.NotRemappableReason}");
                return;
            }

            bool wasThisRow = string.Equals(_listeningActionId, definition.Id, System.StringComparison.Ordinal);

            // Exactly one row listens. Clearing first and repainting once at the end is what makes
            // "click Remap on another row" MOVE the listener instead of leaving two rows both
            // reading "Press a key..." with only one of them able to complete.
            ClearListeningState();

            if (wasThisRow)
            {
                // The button reads "Cancel" while its own row is listening, so this is the
                // mouse-only way out — Escape is the other, and requiring a keyboard to leave a
                // keyboard dialog would be its own trap.
                Debug.Log($"[Periapsis.SettingsPaneUI] Remap of '{definition.Id}' cancelled by its own button.");
                RefreshControlsSection();
                return;
            }

            _listeningActionId = definition.Id;
            _listeningPane = this;

            // Drop keyboard focus from the button that started this. A clicked uGUI Button becomes
            // the EventSystem's selected object, and Space or Enter then re-fires its click — which
            // while listening would toggle the remap straight back off, on exactly the two keys a
            // player is most likely to be trying to bind. Fully qualified: this file imports
            // UnityEngine.UI, not UnityEngine.EventSystems, and importing the latter for one name is
            // the same trade the Key/Keyboard aliases at the top make.
            try
            {
                var eventSystem = UnityEngine.EventSystems.EventSystem.current;
                if (eventSystem != null)
                    eventSystem.SetSelectedGameObject(null);
            }
            catch (System.Exception ex)
            {
                // No EventSystem, or a scene mid-teardown. Not worth failing the remap over: the
                // player can still cancel with Escape or by clicking the row's Cancel button.
                Debug.LogWarning($"[Periapsis.SettingsPaneUI] Could not clear UI selection before listening: {ex.Message}");
            }

            Debug.Log($"[Periapsis.SettingsPaneUI] Listening for a new binding for '{definition.Id}'...");
            RefreshControlsSection();
        }

        /// <summary>End listening and repaint, so no row is left reading "Press a key...".</summary>
        private void CancelListening()
        {
            ClearListeningState();
            RefreshControlsSection();
        }

        /// <summary>
        /// Drop every trace of a remap in progress.
        /// </summary>
        private void ClearListeningState()
        {
            _listeningActionId = null;

            if (_listeningPane == this)
                _listeningPane = null;
        }
        // ---- Reset to defaults ----

        /// <summary>
        /// Confirmation overlay for Reset to Defaults — the Clear Cache prompt's pattern exactly,
        /// including being parented to the canvas rather than to <see cref="_panel"/> so it draws
        /// above the pane and is not clipped by the scroll viewport's RectMask2D.
        /// </summary>
        private void BuildControlsResetConfirmPanel(Transform canvasTransform)
        {
            _controlsResetConfirmPanel = UiKit.Panel(canvasTransform, "ControlsResetConfirmPanel", new Vector2(540, 225), strong: true);
            var panelRect = _controlsResetConfirmPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelImage = _controlsResetConfirmPanel.GetComponent<Image>();
            // Swallow clicks, for the reason the Clear Cache prompt gives: a stray click landing on
            // a Remap button behind the prompt would start a listen the player cannot see.
            panelImage.raycastTarget = true;

            var panelLayout = _controlsResetConfirmPanel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(24, 24, 24, 24);
            panelLayout.spacing = 15;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            var promptText = UiKit.Label(
                panelLayout.transform,
                "PromptText",
                "Reset every key binding to its default?\nAny key you have remapped is lost. Other settings are untouched.",
                UiTheme.FontBody,
                UiTheme.Text,
                TextAlignmentOptions.Center);
            promptText.raycastTarget = false;
            promptText.textWrappingMode = TextWrappingModes.Normal;
            promptText.enableWordWrapping = true;

            var buttonRow = new GameObject("ButtonRow");
            buttonRow.transform.SetParent(panelLayout.transform, false);
            buttonRow.AddComponent<RectTransform>();
            var rowLayoutElement = buttonRow.AddComponent<LayoutElement>();
            rowLayoutElement.flexibleWidth = 1;
            rowLayoutElement.flexibleHeight = 0;
            rowLayoutElement.minHeight = 52;
            rowLayoutElement.preferredHeight = 52;
            var rowLayout = buttonRow.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 18;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            var confirmButton = UiKit.Button(buttonRow.transform, "ConfirmResetButton", "Reset");
            confirmButton.onClick.AddListener(OnConfirmResetControls);

            var cancelButton = UiKit.Button(buttonRow.transform, "CancelResetButton", "Cancel");
            cancelButton.onClick.AddListener(OnCancelResetControls);

            _controlsResetConfirmPanel.SetActive(false);
        }

        private void OnResetControls()
        {
            Debug.Log("[Periapsis.SettingsPaneUI] Reset to Defaults clicked");
            if (_controlsResetConfirmPanel != null)
                _controlsResetConfirmPanel.SetActive(true);
        }

        private void OnCancelResetControls()
        {
            if (_controlsResetConfirmPanel != null)
                _controlsResetConfirmPanel.SetActive(false);
        }

        private void OnConfirmResetControls()
        {
            if (_controlsResetConfirmPanel != null)
                _controlsResetConfirmPanel.SetActive(false);

            // A listen in progress is meaningless once every binding is about to be dropped, and
            // leaving it armed would rebind whatever the player presses next on top of the reset
            // they just confirmed.
            ClearListeningState();

            try
            {
                // Persists immediately, and preserves the other settings categories: InputBindings
                // writes through GameSettingsStore.Load().WithControls(...) rather than a fresh file.
                InputBindings.ResetToDefaults();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis.SettingsPaneUI] ResetToDefaults error: {ex.Message}\n{ex.StackTrace}");
                SetControlsNote("Could not reset the bindings (see log).", UiTheme.Danger);
                return;
            }

            Debug.Log("[Periapsis.SettingsPaneUI] Control bindings reset to their defaults.");
            RefreshControlsSection();
            SetControlsNote("All bindings reset to their defaults.", UiTheme.Good);
        }

        private void SetControlsNote(string message, Color color)
        {
            if (_controlsNoteText == null)
                return;

            _controlsNoteText.text = message ?? "";
            _controlsNoteText.color = color;
            // Deactivated rather than left empty, for the reason SetCacheNote gives.
            _controlsNoteText.gameObject.SetActive(!string.IsNullOrEmpty(message));
            // Showing or hiding the note changes the content height, so rebuild now rather than at
            // the end of the frame — same reason SetGraphicsNote does.
            RebuildContentLayout();
        }

        // ===== UI helpers (pattern copied from SettingsUI / StartMenuUI / PathPickerUI) =====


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
            rect.sizeDelta = new Vector2(0, fontSize + 15);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }

        /// <summary>Child text component for a <see cref="TMP_InputField"/> (from PathPickerUI).</summary>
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

        private static Sprite _dropdownArrowSprite;

        /// <summary>
        /// Downward-pointing caret for a dropdown's right-hand edge, drawn into a texture at runtime
        /// the same way <see cref="UiKit.DefaultButtonSprite"/> is.
        /// </summary>
        /// <remarks>
        /// Not a text glyph. The project ships no UI sprite atlas, and the default TMP font asset is
        /// generated from a plain Latin face, so a character like U+25BC would come back as a missing
        /// glyph. A generated triangle has no asset dependency and no font dependency.
        /// </remarks>
        private static Sprite DropdownArrowSprite
        {
            get
            {
                if (_dropdownArrowSprite == null)
                {
                    const int size = 24;
                    const int bottom = 4;  // transparent margin under the point
                    const int top = 19;    // transparent margin over the wide edge
                    int apex = size / 2;

                    var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                    var pixels = new Color[size * size]; // default(Color) is fully transparent
                    for (int y = bottom; y <= top; y++)
                    {
                        // Texture space is y-up, so the widest row is at `top` and the single-pixel
                        // point at `bottom`: a caret that reads as "opens downward".
                        float halfWidth = (y - bottom) * (apex / (float)(top - bottom));
                        int x0 = Mathf.Max(0, Mathf.RoundToInt(apex - halfWidth));
                        int x1 = Mathf.Min(size - 1, Mathf.RoundToInt(apex + halfWidth));
                        for (int x = x0; x <= x1; x++)
                            pixels[y * size + x] = Color.white;
                    }

                    tex.SetPixels(pixels);
                    tex.Apply();
                    _dropdownArrowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                }
                return _dropdownArrowSprite;
            }
        }
    }
}
