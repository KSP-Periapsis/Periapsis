// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting
// (same convention as DemoFreePlayHost.cs). Needed here for TryGetPartByName's
// `out PartDefinition?` (Block 6 addition).
#pragma warning disable CS8632
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Part catalogue panel for the vessel editor (docs/plans/017-editor-catalogue-and-attach.md
    /// Solution §3). Code-built (no prefabs), grouped by <see cref="PartDefinition.Category"/>
    /// using the fixed section order from docs/10-presentation-layer.md §1.6.
    /// Requires a resolved install path; with none, the list is empty.
    ///
    /// Fires <see cref="OnPartSelected"/> when a row is clicked, exposing the selected
    /// <see cref="PartDefinition"/> for Block 6's placement logic to consume.
    /// </summary>
    public class PartCatalogueUI : MonoBehaviour
    {
        /// <summary>
        /// Fired when a catalogue row is clicked. Passes the selected part definition.
        /// </summary>
        public event Action<PartDefinition> OnPartSelected;

        // Fixed category order per docs/10-presentation-layer.md §1.6
        private static readonly string[] FixedCategories = new[]
        {
            "Aero",
            "FuelTank",
            "Engine",
            "Utility",
            "Structural",
            "Pods",
            "Coupling",
            "Electrical",
            "Science",
            "Ground",
            "Cargo",
            "Thermal",
            "Payload",
            "Communication",
            "Control"
        };

        // "Propulsion" isn't a genuine separate section — every part carrying it in the
        // reference install is fuel-tank-like (folder Parts/FuelTank/*, or in one case a nose
        // cone with a LiquidFuel RESOURCE and no engine module). Fold it into FuelTank rather
        // than giving it its own (redundant) category, per docs/10-presentation-layer.md §1.6's
        // "function over skin" — the spec only requires the raw category literals be groupable
        // somewhere, not each get its own section.
        private static readonly Dictionary<string, string> CategoryAliases = new Dictionary<string, string>
        {
            ["Propulsion"] = "FuelTank",
        };

        /// <summary>
        /// Max parts to show — diagnostic limiter, no longer needed now that previews only
        /// render per-category on first expand instead of all at once. 0 = unlimited.
        /// </summary>
        private const int MaxParts = 0;

        private const string CatchAllCategoryName = "Other";

        // UI references
        private GameObject _panel;
        private ScrollRect _scrollView;
        private List<PartDefinition> _allParts = new List<PartDefinition>();

        // Plan 052 Block 7: left vertical icon bar with category glyphs
        private Transform _iconBarRoot;
        private readonly Dictionary<string, Button> _categoryButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Image> _categoryButtonImages = new Dictionary<string, Image>();
        private string _activeCategory;

        /// <summary>
        /// The loaded catalogue (name → <see cref="PartDefinition"/> lookup), exposed so other
        /// hangar panels can resolve a part's config without re-scanning GameData themselves —
        /// <see cref="EditorStagingUI"/> uses this to decide which parts carry a stage-action
        /// module (docs/plans/018-editor-staging.md). Null until <see cref="LoadCatalogue"/> has
        /// successfully scanned an install (no ContentRootService, or no install path configured
        /// yet); consumers must treat null as "unknown," not "no parts."
        /// </summary>
        public PartCatalogue Catalogue { get; private set; }

        // Localization dictionary for resolving part display names (017d §1). Loaded lazily
        // from the install's localisation.cfg; null is safe — PartNameResolver falls back to
        // the literal title / part name.
        private LocalizationDictionary _localization;

        // Reference to the catalogue title TextMeshProUGUI for progress updates during
        // async preview loading. Set by BuildUI when creating the title element.
        private TextMeshProUGUI _titleText;

        /// <summary>
        /// Name → definition lookup over the currently loaded catalogue,
        /// rebuilt whenever <see cref="_allParts"/> changes (see
        /// <see cref="PopulateCatalogue"/>). Added for <see cref="PlacementController"/> (Block
        /// 6), which needs to resolve an already-placed part's name (from
        /// <c>EditorAssemblyDraftEntry.PartName</c>) back to its <see cref="PartDefinition"/> —
        /// for its attach nodes and <c>AttachRules</c> — without reparsing the install.
        /// </summary>
        private readonly Dictionary<string, PartDefinition> _partsByName = new Dictionary<string, PartDefinition>();

        // Cache of icon Transforms per part name, shared by the click handler and the
        // per-category preload coroutine below.
        private readonly Dictionary<string, Transform> _iconSlots = new Dictionary<string, Transform>();

        // Part names per category, so expanding a category can preload just that category's
        // previews instead of the whole catalogue — most categories are never opened in a
        // given session, so rendering them anyway would be wasted GPU/CPU work.
        private readonly Dictionary<string, List<string>> _categoryPartNames = new Dictionary<string, List<string>>();

        // Categories whose preview preload has already been started (or finished), so
        // re-collapsing/re-expanding a category doesn't re-render its already-cached previews.
        private readonly HashSet<string> _categoriesPreloaded = new HashSet<string>();

        // Running per-category preload coroutines, stopped on catalogue reload (e.g. install
        // path change) so they don't keep rendering into a torn-down _iconSlots.
        private readonly List<Coroutine> _preloadCoroutines = new List<Coroutine>();

        // Collapsible category state: category name → (expanded?, row container GO, header arrow)
        private readonly Dictionary<string, bool> _categoryExpanded = new Dictionary<string, bool>();
        private readonly Dictionary<string, GameObject> _categoryContainers = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, TextMeshProUGUI> _categoryArrows = new Dictionary<string, TextMeshProUGUI>();

        /// <summary>
        /// Look up a part definition by its <see cref="PartDefinition.Name"/> from the
        /// currently loaded catalogue. False if no part with
        /// that name has been loaded.
        /// </summary>
        public bool TryGetPartByName(string name, out PartDefinition? part) => _partsByName.TryGetValue(name, out part);

        /// <summary>
        /// True when <paramref name="screenPoint"/> lies over the catalogue panel (title,
        /// legend, list, empty space). Used so a click/drop on the list discards the
        /// in-hand part instead of placing it into the scene through the UI.
        /// Overlay canvas — pass <c>null</c> as the camera to
        /// <see cref="RectTransformUtility.RectangleContainsScreenPoint"/>.
        /// </summary>
        public bool ContainsScreenPoint(Vector2 screenPoint)
        {
            if (_panel == null)
                return false;
            var rect = _panel.GetComponent<RectTransform>();
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);
        }

        /// <summary>
        /// Screen-space x of the catalogue panel's right edge, in pixels (0 when not built or
        /// hidden). The editor camera shifts its view centre by this so the craft is centred in
        /// the free viewport, not behind the panel.
        /// </summary>
        public float ScreenRightEdge
        {
            get
            {
                if (_panel == null || !_panel.activeInHierarchy)
                    return 0f;
                var corners = new Vector3[4];
                _panel.GetComponent<RectTransform>().GetWorldCorners(corners);
                return Mathf.Max(0f, corners[2].x);
            }
        }

        void Start()
        {
            BuildUI();
            LoadCatalogue();
        }

        private void BuildUI()
        {
            // Canvas — overlay mode so it doesn't depend on Camera.main existing
            var canvasGo = new GameObject("CatalogueCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = UiLayers.EditorCatalogue;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Root panel — anchored left, fixed width, stretches full height.
            _panel = CreatePanel(canvasGo.transform, "CataloguePanel", new Vector2(560, 0));
            var panelRect = _panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            // Start below the save/load top bar rather than running up underneath it.
            panelRect.offsetMax = new Vector2(panelRect.offsetMax.x, -EditorSaveLoadUI.TopBarHeight);

            var panelLayout = _panel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(8, 8, 8, 8);
            panelLayout.spacing = 4;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            // Title
            _titleText = CreateText(_panel.transform, "Title", "Parts", UiTheme.FontTitle, FontStyles.Bold);
            var titleLE = _titleText.gameObject.AddComponent<LayoutElement>();
            titleLE.preferredHeight = 28;
            titleLE.flexibleWidth = 1;

            // Horizontal row: icon bar (left) + scroll area (right)
            var bodyRowGo = new GameObject("BodyRow");
            bodyRowGo.transform.SetParent(_panel.transform, false);
            bodyRowGo.AddComponent<RectTransform>();
            var bodyRowLE = bodyRowGo.AddComponent<LayoutElement>();
            bodyRowLE.flexibleWidth = 1;
            bodyRowLE.flexibleHeight = 1;
            bodyRowLE.minHeight = 100;
            var bodyRowLayout = bodyRowGo.AddComponent<HorizontalLayoutGroup>();
            bodyRowLayout.spacing = 4;
            bodyRowLayout.childForceExpandWidth = false;
            bodyRowLayout.childForceExpandHeight = true;

            // Left: vertical icon bar (one button per category)
            var iconBarGo = new GameObject("IconBar");
            iconBarGo.transform.SetParent(bodyRowGo.transform, false);
            var iconBarRect = iconBarGo.AddComponent<RectTransform>();
            var iconBarLE = iconBarGo.AddComponent<LayoutElement>();
            iconBarLE.preferredWidth = 40;
            iconBarLE.flexibleWidth = 0;
            var iconBarImage = iconBarGo.AddComponent<Image>();
            iconBarImage.color = UiTheme.EditorIconBarBg;
            var iconBarLayout = iconBarGo.AddComponent<VerticalLayoutGroup>();
            iconBarLayout.padding = new RectOffset(2, 2, 4, 4);
            iconBarLayout.spacing = 2;
            iconBarLayout.childForceExpandWidth = true;
            iconBarLayout.childForceExpandHeight = false;
            iconBarLayout.childControlWidth = true;
            iconBarLayout.childControlHeight = false;
            _iconBarRoot = iconBarGo.transform;

            // Right: scroll view with the part grid
            var scrollRowGo = new GameObject("ScrollRow");
            scrollRowGo.transform.SetParent(bodyRowGo.transform, false);
            scrollRowGo.AddComponent<RectTransform>();
            var scrollRowLE = scrollRowGo.AddComponent<LayoutElement>();
            scrollRowLE.flexibleWidth = 1;
            scrollRowLE.flexibleHeight = 1;
            scrollRowLE.minHeight = 100;
            var scrollRowLayout = scrollRowGo.AddComponent<HorizontalLayoutGroup>();
            scrollRowLayout.spacing = 4;
            scrollRowLayout.childForceExpandWidth = false;
            scrollRowLayout.childForceExpandHeight = true;

            // Scroll view
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(scrollRowGo.transform, false);
            var scrollRect = scrollGo.AddComponent<RectTransform>();
            scrollRect.sizeDelta = new Vector2(0, 0);
            var scrollLE = scrollGo.AddComponent<LayoutElement>();
            scrollLE.flexibleWidth = 1;
            scrollLE.flexibleHeight = 1;
            scrollLE.minHeight = 100;

            var scrollImg = scrollGo.AddComponent<Image>();
            scrollImg.color = UiTheme.PanelBg;
            UiKit.Surface(scrollImg);
            scrollImg.raycastTarget = true;
            var mask = scrollGo.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            _scrollView = scrollGo.AddComponent<ScrollRect>();
            _scrollView.horizontal = false;
            _scrollView.vertical = true;
            _scrollView.movementType = ScrollRect.MovementType.Clamped;
            _scrollView.scrollSensitivity = Mathf.Max(600f, UiTheme.ScrollStep);
            _scrollView.viewport = scrollRect;

            // Content — single grid for the active category
            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = new Vector2(0f, 0f);
            // Content only stacks the per-category grids (one active at a time); each grid lays
            // out its own cells. A grid here squeezed the whole active category into one
            // 160x200 cell, so Content never grew taller than the viewport and could not scroll.
            var contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(4, 4, 4, 4);
            contentLayout.spacing = 8;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            var contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollView.content = contentRect;

            // Scrollbar
            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(scrollRowGo.transform, false);
            scrollbarGo.AddComponent<RectTransform>();
            var scrollbarLE = scrollbarGo.AddComponent<LayoutElement>();
            scrollbarLE.preferredWidth = 14;
            scrollbarLE.flexibleWidth = 0;
            var scrollbarTrack = scrollbarGo.AddComponent<Image>();
            scrollbarTrack.color = UiTheme.BarTrack;

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(scrollbarGo.transform, false);
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.sizeDelta = Vector2.zero;
            var handleImage = handleGo.AddComponent<Image>();
            handleImage.color = UiTheme.TextDim;

            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handleRect;
            var scrollbarColors = scrollbar.colors;
            scrollbarColors.normalColor = UiTheme.TextDim;
            scrollbarColors.highlightedColor = new Color(0.82f, 0.82f, 0.9f, 1f);
            scrollbarColors.pressedColor = new Color(0.9f, 0.9f, 1f, 1f);
            scrollbar.colors = scrollbarColors;

            _scrollView.verticalScrollbar = scrollbar;
            _scrollView.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        private void LoadCatalogue()
        {
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService == null)
            {
                Debug.LogWarning("[Periapsis] PartCatalogueUI: ContentRootService not found.");
                _allParts = new List<PartDefinition>();
                PopulateCatalogue(_allParts);
                return;
            }

            // Ensure the service has loaded roots
            if (contentService.Roots == null)
            {
                contentService.Reload();
            }

            var installRoot = contentService.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(installRoot))
            {
                Debug.Log("[Periapsis] PartCatalogueUI: No install path configured.");
                _allParts = new List<PartDefinition>();
                PopulateCatalogue(_allParts);
                return;
            }

            var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");

            // Ensure PartRegistry knows the GameData path so PartPreviewRenderer
            // can load part templates. VesselEditorController also sets this in its
            // own Start, but Start() order across MonoBehaviours is undefined.
            if (PartRegistry.Instance != null && string.IsNullOrEmpty(PartRegistry.Instance.GameDataPath))
            {
                PartRegistry.Instance.SetGameDataPath(gameDataPath);
            }

            var (catalogue, errors) = PartCatalogue.FromDirectory(gameDataPath);
            Catalogue = catalogue;

            if (errors.Count > 0)
            {
                Debug.LogWarning($"[Periapsis] PartCatalogueUI: {errors.Count} parse errors while loading catalogue");
            }

            _allParts = new List<PartDefinition>(catalogue.ListedParts);

            // Diagnostic limiter — cap to MaxParts so we can test whether a single part
            // or total volume causes memory spikes. Set MaxParts = 0 for unlimited.
            if (MaxParts > 0 && _allParts.Count > MaxParts)
            {
                var limited = _allParts.Take(MaxParts).ToList();
                Debug.Log($"[Periapsis] PartCatalogueUI: Capped from {_allParts.Count} to {MaxParts} parts (MaxParts={MaxParts}).");
                _allParts = limited;
            }

            LoadLocalization(installRoot);
            Debug.Log($"[Periapsis] PartCatalogueUI: Loaded {_allParts.Count} parts from {gameDataPath}");
            PopulateCatalogue(_allParts);
        }

        /// <summary>
        /// Load the install's localisation.cfg into <see cref="_localization"/> (017d §1) so
        /// <see cref="GetDisplayName"/> can resolve <c>#autoLOC_...</c> title keys. A missing
        /// file or parse failure leaves <see cref="_localization"/> null — display falls back
        /// to the literal title / part name (017d §Scope-decisions #5).
        /// </summary>
        private void LoadLocalization(string installRoot)
        {
            _localization = null;
            var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");

            // KSP stores localisation.cfg at various paths under GameData (e.g.
            // GameData/Squad/Localization/dictionary.cfg or mod/*/localisation/localisation.cfg).
            // Search recursively and use the first valid one found.
            var candidates = new[]
            {
                System.IO.Path.Combine(gameDataPath, "localisation.cfg"),
                System.IO.Path.Combine(gameDataPath, "Squad", "Localization", "dictionary.cfg"),
            };

            // Also scan for any other localisation*.cfg or dictionary*.cfg files under GameData
            if (System.IO.Directory.Exists(gameDataPath))
            {
                try
                {
                    foreach (var pattern in new[] { "localisation.cfg", "dictionary.cfg" })
                    {
                        foreach (var path in System.IO.Directory.GetFiles(
                            gameDataPath, pattern, System.IO.SearchOption.AllDirectories))
                        {
                            // Skip duplicates
                            if (!candidates.Contains(path))
                                candidates = candidates.Append(path).ToArray();
                        }

                    }
                }
                catch { /* Ignore directory scan errors */ }
            }

            foreach (var locPath in candidates)
            {
                if (File.Exists(locPath))
                {
                    Debug.Log($"[Periapsis] PartCatalogueUI: Trying localisation.cfg at {locPath}");
                    try
                    {
                        var text = File.ReadAllText(locPath);
                        _localization = LocalizationDictionary.Load(text);
                        if (_localization != null)
                        {
                            Debug.Log($"[Periapsis] PartCatalogueUI: Localization loaded from {locPath}, {_localization.KeyCount("en-us")} keys.");
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[Periapsis] PartCatalogueUI: failed to load {locPath}: {ex.Message}");
                    }
                }
            }

            Debug.LogWarning("[Periapsis] PartCatalogueUI: No valid localisation.cfg found — names will show as raw part IDs.");
        }

        private void PopulateCatalogue(List<PartDefinition> parts)
        {
            var contentParent = _scrollView.content.transform;

            // Clear existing content
            foreach (Transform child in contentParent)
                Destroy(child.gameObject);
            foreach (Transform child in _iconBarRoot)
                Destroy(child.gameObject);

            _categoryExpanded.Clear();
            _categoryContainers.Clear();
            _categoryArrows.Clear();
            _categoryPartNames.Clear();
            _categoriesPreloaded.Clear();
            _categoryButtons.Clear();
            _categoryButtonImages.Clear();
            foreach (var coroutine in _preloadCoroutines)
                StopCoroutine(coroutine);
            _preloadCoroutines.Clear();

            // Rebuild name lookup
            _partsByName.Clear();
            foreach (var part in parts)
            {
                if (!_partsByName.ContainsKey(part.Name))
                    _partsByName[part.Name] = part;
            }

            // Group parts by category
            var grouped = GroupByCategory(parts);

            // Build icon bar buttons (one per category that has parts)
            var categoriesWithParts = new List<string>();
            foreach (var categoryName in FixedCategories)
            {
                if (grouped.ContainsKey(categoryName))
                    categoriesWithParts.Add(categoryName);
            }
            if (grouped.ContainsKey(CatchAllCategoryName))
                categoriesWithParts.Add(CatchAllCategoryName);

            StageIconAtlas.EnsureLoaded();

            foreach (var categoryName in categoriesWithParts)
            {
                BuildIconButton(_iconBarRoot, categoryName);
            }

            // Pre-create all category grids (hidden except active), so switching is instant
            foreach (var categoryName in categoriesWithParts)
            {
                if (grouped.TryGetValue(categoryName, out var categoryParts))
                    CreateCategoryGrid(contentParent, categoryName, categoryParts);
            }

            // Activate first category by default
            if (categoriesWithParts.Count > 0)
            {
                var first = string.IsNullOrEmpty(_activeCategory) ? categoriesWithParts[0] : _activeCategory;
                if (!categoriesWithParts.Contains(first))
                    first = categoriesWithParts[0];
                SetActiveCategory(first);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(contentParent as RectTransform);
        }

        /// <summary>
        /// Build one icon-bar button for a category. Uses the StageIconAtlas glyph when
        /// available, falls back to a text label.
        /// </summary>
        private void BuildIconButton(Transform parent, string categoryName)
        {
            var btnGo = new GameObject("CatBtn_" + categoryName);
            btnGo.transform.SetParent(parent, false);
            var btnRect = btnGo.AddComponent<RectTransform>();
            btnRect.sizeDelta = new Vector2(36, 36);
            var btnLE = btnGo.AddComponent<LayoutElement>();
            btnLE.preferredWidth = 36;
            btnLE.preferredHeight = 36;

            var btnImage = btnGo.AddComponent<Image>();
            btnImage.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(btnImage);
            btnImage.raycastTarget = true;

            var button = btnGo.AddComponent<Button>();
            button.targetGraphic = btnImage;
            var colors = button.colors;
            colors.normalColor = UiTheme.ButtonIdle;
            colors.highlightedColor = UiTheme.ButtonHover;
            colors.pressedColor = UiTheme.ButtonPressed;
            button.colors = colors;

            _categoryButtons[categoryName] = button;
            _categoryButtonImages[categoryName] = btnImage;

            // Try atlas glyph first
            var glyphKey = CategoryNameToGlyphKey(categoryName);
            var glyph = StageIconAtlas.CategoryGlyph(glyphKey, true);
            if (glyph != null)
            {
                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(btnGo.transform, false);
                var iconRect = iconGo.AddComponent<RectTransform>();
                iconRect.anchorMin = Vector2.zero;
                iconRect.anchorMax = Vector2.one;
                iconRect.offsetMin = new Vector2(4, 4);
                iconRect.offsetMax = new Vector2(-4, -4);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.raycastTarget = false;
                ApplyCategoryGlyph(iconImg, glyphKey, false);
            }
            else
            {
                // Fallback: text label (first 2 chars)
                var labelGo = new GameObject("Label");
                labelGo.transform.SetParent(btnGo.transform, false);
                var labelRect = labelGo.AddComponent<RectTransform>();
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
                var label = labelGo.AddComponent<TextMeshProUGUI>();
                label.text = categoryName.Length > 3 ? categoryName.Substring(0, 3) : categoryName;
                label.font = TMP_Settings.defaultFontAsset;
                label.fontSize = UiTheme.FontTiny;
                label.color = Color.white;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }

            button.onClick.AddListener(() => SetActiveCategory(categoryName));
        }

        /// <summary>
        /// Map a catalogue category name to the lowercase glyph key used by StageIconAtlas.
        /// </summary>
        // Tint for an inactive category glyph: dimmed, but still readable on the dark icon bar.

        /// <summary>
        /// The unselected glyph artwork is dark, drawn for a light button, so it vanishes on the
        /// dark icon bar. Both states use the bright selected artwork; inactive is dimmed by tint.
        /// Falls back to the unselected artwork, untinted, when a category has no selected variant.
        /// </summary>
        private static void ApplyCategoryGlyph(Image img, string glyphKey, bool active)
        {
            var bright = StageIconAtlas.CategoryGlyph(glyphKey, true);
            var hasBright = bright != null && bright != StageIconAtlas.CategoryGlyph(glyphKey, false);
            img.sprite = bright;
            img.color = active || !hasBright ? Color.white : UiTheme.TextDim;
        }

        private static string CategoryNameToGlyphKey(string categoryName)
        {
            switch (categoryName)
            {
                case "Pods": return "pods";
                case "FuelTank": return "fueltank";
                case "Engine": return "engine";
                case "Control": return "cmdctrl";
                case "Structural": return "structural";
                case "Coupling": return "coupling";
                case "Payload": return "payload";
                case "Aero": return "aerodynamics";
                case "Ground": return "ground";
                case "Thermal": return "thermal";
                case "Electrical": return "electrical";
                case "Communication": return "communication";
                case "Science": return "science";
                case "Cargo": return "cargo";
                case "Utility": return "utility";
                default: return categoryName.ToLowerInvariant();
            }
        }

        /// <summary>
        /// Switch the visible grid to the given category. Updates icon bar selection highlight.
        /// </summary>
        private void SetActiveCategory(string categoryName)
        {
            _activeCategory = categoryName;

            // Show/hide category grids
            foreach (var kv in _categoryContainers)
            {
                kv.Value.SetActive(kv.Key == categoryName);
            }

            // Update icon bar selection highlight
            foreach (var kv in _categoryButtonImages)
            {
                var isActive = kv.Key == categoryName;
                kv.Value.color = isActive
                    ? UiTheme.Accent
                    : UiTheme.ButtonIdle;

                var iconImg = kv.Value.transform.Find("Icon");
                if (iconImg != null)
                {
                    var img = iconImg.GetComponent<Image>();
                    if (img != null)
                        ApplyCategoryGlyph(img, CategoryNameToGlyphKey(kv.Key), isActive);
                }
            }

            // Preload the active category's previews
            PreloadCategoryIfNeeded(categoryName);

            // Reset scroll position
            if (_scrollView != null)
                _scrollView.verticalNormalizedPosition = 1f;

            // Force layout rebuild
            if (_scrollView?.content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollView.content);
        }

        /// <summary>
        /// Create the grid container for one category. All categories are created upfront;
        /// only the active one is shown (plan 052 Block 7).
        /// </summary>
        private void CreateCategoryGrid(Transform contentParent, string categoryName, List<PartDefinition> parts)
        {
            var containerGo = new GameObject("Grid_" + categoryName);
            containerGo.transform.SetParent(contentParent, false);
            var containerRect = containerGo.AddComponent<RectTransform>();
            containerRect.sizeDelta = new Vector2(0, 0);
            var containerLayout = containerGo.AddComponent<GridLayoutGroup>();
            containerLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            containerLayout.constraintCount = PreviewColumns;
            containerLayout.cellSize = new Vector2(PartCellWidth, PartCellHeight);
            containerLayout.spacing = new Vector2(8, 8);
            var containerLE = containerGo.AddComponent<LayoutElement>();
            containerLE.flexibleWidth = 1;
            containerLE.flexibleHeight = 0;
            // No ContentSizeFitter: Content's VerticalLayoutGroup sizes this grid from its
            // preferred height (a fitter under a layout group fights it).

            _categoryContainers[categoryName] = containerGo;
            containerGo.SetActive(false); // hidden until activated

            var partNames = new List<string>(parts.Count);
            foreach (var part in parts.OrderBy(p => GetDisplayName(p)))
            {
                CreatePartCell(containerGo.transform, part);
                partNames.Add(part.Name);
            }
            _categoryPartNames[categoryName] = partNames;
        }

        /// <summary>
        /// Start preloading a category's previews the first time it's expanded — not before,
        /// so collapsed categories (most of them, in a typical session) never pay for a
        /// render. Spread one part per frame, since each preview is a full offscreen camera
        /// pass (instantiate, light, render, readback, teardown) and rendering a whole
        /// category in one frame would stall that click.
        /// </summary>
        private void PreloadCategoryIfNeeded(string categoryName)
        {
            if (!_categoriesPreloaded.Add(categoryName))
                return; // already started (or finished) for this category

            if (!_categoryPartNames.TryGetValue(categoryName, out var partNames))
                return;

            _preloadCoroutines.Add(StartCoroutine(PreloadCategoryPreviewsCoroutine(partNames)));
        }

        private IEnumerator PreloadCategoryPreviewsCoroutine(List<string> partNames)
        {
            foreach (var partName in partNames)
            {
                if (_iconSlots.TryGetValue(partName, out var iconTrans) && iconTrans != null)
                    RenderPreviewIntoSlot(partName, iconTrans);
                yield return null;
            }
        }

        private Dictionary<string, List<PartDefinition>> GroupByCategory(List<PartDefinition> parts)
        {
            var result = new Dictionary<string, List<PartDefinition>>();

            foreach (var part in parts)
            {
                var category = part.Category;
                if (!string.IsNullOrEmpty(category) && CategoryAliases.TryGetValue(category, out var aliased))
                    category = aliased;

                string key;
                if (string.IsNullOrEmpty(category))
                {
                    key = CatchAllCategoryName;
                }
                else if (Array.IndexOf(FixedCategories, category) >= 0)
                {
                    key = category;
                }
                else
                {
                    key = CatchAllCategoryName;
                }

                if (!result.TryGetValue(key, out var list))
                {
                    list = new List<PartDefinition>();
                    result[key] = list;
                }

                list.Add(part);
            }

            return result;
        }

        // Preview texture size in pixels — tiny thumbnails suffice for grid cells.
        private const int PreviewTextureSize = 32;

        // Number of preview columns in a grid layout.
        private const int PreviewColumns = 3;

        // Three cells plus spacing must fit beside the icon bar and scrollbar in the 560px
        // panel (~474px usable), or the third column slides under the scrollbar.
        // Height = padding 10 + preview + spacing 10 + name 40 + padding 10.
        private const float PartCellWidth = 144f;
        private const float PartPreviewSize = 112f;
        private const float PartCellHeight = PartPreviewSize + 70f;

        private void CreatePartCell(Transform contentParent, PartDefinition part)
        {
            // Grid cell: preview on top, name below. Sized to the PartCellWidth×PartCellHeight
            // GridLayoutGroup cell set up in CreateCategoryGrid.
            var rowGo = new GameObject($"Part_{part.Name}");
            rowGo.transform.SetParent(contentParent, false);
            var rowRect = rowGo.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(PartCellWidth, PartCellHeight);
            var rowLE = rowGo.AddComponent<LayoutElement>();
            rowLE.preferredHeight = PartCellHeight;
            rowLE.flexibleWidth = 1;

            var rowImage = rowGo.AddComponent<Image>();
            rowImage.color = Color.white; // the ColorBlock carries the face colour
            UiKit.Round(rowImage);
            rowImage.raycastTarget = true;

            var rowButton = rowGo.AddComponent<Button>();
            rowButton.targetGraphic = rowImage;

            // Hover highlight — a distinct blue tint rather than a barely-visible brightness
            // bump, and a snappier fade so it reads as responsive.
            var colors = rowButton.colors;
            colors.normalColor = UiTheme.ButtonIdle;
            colors.highlightedColor = UiTheme.Accent;
            colors.pressedColor = new Color(0.3f, 0.6f, 0.9f);
            colors.fadeDuration = 0.08f;
            rowButton.colors = colors;

            // Vertical layout: large preview on top, name below
            var vlg = rowGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 10, 10);
            vlg.spacing = 10;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Preview area, sized to fit the grid cell with room for the name label below.
            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(rowGo.transform, false);
            var iconRect = iconGo.AddComponent<RectTransform>();
            iconRect.sizeDelta = new Vector2(PartPreviewSize, PartPreviewSize);
            var iconLE = iconGo.AddComponent<LayoutElement>();
            iconLE.preferredHeight = PartPreviewSize;
            iconLE.preferredWidth = PartPreviewSize;
            var iconPlaceholder = iconGo.AddComponent<Image>();
            iconPlaceholder.color = UiTheme.EditorIconBarBg;
            iconPlaceholder.raycastTarget = false;

            _iconSlots[part.Name] = iconGo.transform;

            // Part name
            var displayName = GetDisplayName(part);
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(rowGo.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            var textLE = textGo.AddComponent<LayoutElement>();
            textLE.preferredHeight = 40; // two lines at the reduced wrapped font size below
            textLE.flexibleWidth = 1;

            if (TMP_Settings.defaultFontAsset != null)
            {
                var tmpText = textGo.AddComponent<TextMeshProUGUI>();
                tmpText.text = displayName;
                tmpText.font = TMP_Settings.defaultFontAsset;
                tmpText.fontSize = UiTheme.FontSmall;
                tmpText.color = UiTheme.Text;
                tmpText.alignment = TextAlignmentOptions.Top;
                tmpText.textWrappingMode = TextWrappingModes.Normal;
                tmpText.overflowMode = TextOverflowModes.Truncate;
                tmpText.raycastTarget = false;
            }
            else
            {
                var txt = textGo.AddComponent<Text>();
                txt.text = displayName;
                txt.fontSize = 14;
                txt.color = UiTheme.Text;
                txt.alignment = TextAnchor.UpperCenter;
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                txt.verticalOverflow = VerticalWrapMode.Truncate;
            }

            var cell = rowGo.AddComponent<PartCatalogueCell>();
            cell.PartName = part.Name;
            rowButton.onClick.AddListener(OnRowClicked);
        }

        /// <summary>
        /// On part-row click: find the PartCatalogueCell component on the clicked row, fire
        /// <see cref="OnPartSelected"/> so <see cref="PlacementController"/> picks the part up
        /// (Solution §4), and render its preview if the per-category preload hasn't reached
        /// it yet.
        /// </summary>
        private void OnRowClicked()
        {
            // Find the PartCatalogueCell on the clicked row (walk up from the button's parent).
            var cell = EventSystem.current?.currentSelectedGameObject?.GetComponent<PartCatalogueCell>();
            if (cell == null)
            {
                // Fallback: walk up from the sender to find the cell component.
                var sender = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                if (sender != null)
                    cell = sender.GetComponentInParent<PartCatalogueCell>();
            }

            if (cell == null || string.IsNullOrEmpty(cell.PartName))
            {
                Debug.LogWarning("[Periapsis] PartCatalogueUI: No PartCatalogueCell found on clicked row.");
                return;
            }

            var partName = cell.PartName;
            if (_iconSlots.TryGetValue(partName, out var iconTrans))
                RenderPreviewIntoSlot(partName, iconTrans);

            if (_partsByName.TryGetValue(partName, out var part))
                OnPartSelected?.Invoke(part);
        }

        /// <summary>
        /// Render (or reuse the cached) preview for <paramref name="partName"/> into
        /// <paramref name="iconTrans"/>'s placeholder slot. Shared by <see cref="OnRowClicked"/>
        /// (in case a click lands before the startup preload reaches that part) and
        /// <see cref="PreloadPreviewsCoroutine"/>. A no-op if the slot already has a texture.
        /// </summary>
        private void RenderPreviewIntoSlot(string partName, Transform iconTrans)
        {
            var existingRaw = iconTrans.GetComponent<UnityEngine.UI.RawImage>();
            if (existingRaw != null && existingRaw.texture != null) return;

            // Only destroy the placeholder Image (not Transform/RectTransform which other
            // components depend on). Use DestroyImmediate so the component is removed
            // synchronously before we add RawImage (which can't coexist with Image).
            var placeholder = iconTrans.GetComponent<Image>();
            if (placeholder != null)
                DestroyImmediate(placeholder);

            var tex = PartPreviewRenderer.RenderPreview(partName, PartPreviewRenderer.PreviewSize);
            if (tex != null)
            {
                var raw = iconTrans.gameObject.AddComponent<UnityEngine.UI.RawImage>();
                raw.texture = tex;
                raw.color = Color.white;
                raw.raycastTarget = false;
                raw.material = null; // Use default material
                raw.SetNativeSize(); // Set size to match texture
            }
            else
            {
                var fallback = iconTrans.gameObject.AddComponent<Image>();
                fallback.color = UiTheme.EditorIconBarBg;
                fallback.raycastTarget = false;
                Debug.LogWarning($"[Periapsis] PartCatalogueUI: Preview FAILED for '{partName}'.");
            }
        }

        /// <summary>
        /// Resolve the part's display name: uses localization dictionary when available,
        /// falls back to literal title / part name.
        /// </summary>
        public string GetDisplayName(PartDefinition part)
        {
            return PartNameResolver.ResolveDisplayName(part, _localization);
        }

        /// <summary>
        /// Resolve <paramref name="partName"/> to its display name the same way the catalogue's
        /// own cells do (<see cref="GetDisplayName"/>) — exposed so other hangar panels
        /// (<see cref="EditorStagingUI"/>) that show a part name but don't have their own
        /// catalogue/localization lookup can show the same name a player sees in the catalogue,
        /// not the raw part id or an unresolved <c>#autoLOC_...</c> key. Falls back to
        /// <paramref name="partName"/> itself when the catalogue can't resolve it.
        /// </summary>
        public string ResolveDisplayName(string partName)
        {
            if (Catalogue != null && Catalogue.TryGet(partName, out var def) && def != null)
                return GetDisplayName(def);
            return partName;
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
            img.color = UiTheme.PanelBgStrong;
            UiKit.Surface(img);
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
            text.color = UiTheme.Text;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }
    }
}
