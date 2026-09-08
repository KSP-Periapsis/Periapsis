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
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Root panel — anchored left, fixed width, stretches full height.
            // Sized for a 3-column preview grid (017d §Scope-decisions #3); see CreatePartCell
            // for the matching per-cell/icon sizing (170×200 cells, 130px icons).
            _panel = CreatePanel(canvasGo.transform, "CataloguePanel", new Vector2(560, 0));
            var panelRect = _panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            var panelLayout = _panel.AddComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(8, 8, 8, 8);
            panelLayout.spacing = 4;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            // Title
            _titleText = CreateText(_panel.transform, "Title", "Part Catalogue", 28, FontStyles.Bold);
            var titleLE = _titleText.gameObject.AddComponent<LayoutElement>();
            titleLE.preferredHeight = 38;
            titleLE.flexibleWidth = 1;

            // Row wrapping the scroll view and a reserved column for the visible scrollbar,
            // so the scrollbar sits outside the scroll GO's own Mask instead of being clipped
            // by it (and doesn't overlap grid cells).
            var scrollRowGo = new GameObject("ScrollRow");
            scrollRowGo.transform.SetParent(_panel.transform, false);
            scrollRowGo.AddComponent<RectTransform>();
            var scrollRowLE = scrollRowGo.AddComponent<LayoutElement>();
            scrollRowLE.flexibleWidth = 1;
            scrollRowLE.flexibleHeight = 1;
            scrollRowLE.minHeight = 100;
            var scrollRowLayout = scrollRowGo.AddComponent<HorizontalLayoutGroup>();
            scrollRowLayout.spacing = 4;
            scrollRowLayout.childForceExpandWidth = false;
            scrollRowLayout.childForceExpandHeight = true;

            // Scroll view — the ScrollRect sits on its own GO with a Mask for clipping.
            // The Mask+Image on this GO acts as the viewport; no separate viewport child needed.
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(scrollRowGo.transform, false);
            var scrollRect = scrollGo.AddComponent<RectTransform>();
            scrollRect.sizeDelta = new Vector2(0, 0);
            var scrollLE = scrollGo.AddComponent<LayoutElement>();
            scrollLE.flexibleWidth = 1;
            scrollLE.flexibleHeight = 1;
            scrollLE.minHeight = 100;

            // Mask + Image on the scroll GO itself clips the content
            var scrollImg = scrollGo.AddComponent<Image>();
            scrollImg.color = new Color(0.12f, 0.12f, 0.12f, 0.9f);
            scrollImg.raycastTarget = true; // needed for scroll wheel events
            var mask = scrollGo.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            _scrollView = scrollGo.AddComponent<ScrollRect>();
            _scrollView.horizontal = false;
            _scrollView.vertical = true;
            _scrollView.movementType = ScrollRect.MovementType.Clamped;
            // Tuned for the 260px-tall grid rows (was 150, sized for the old 38px text rows —
            // that made scrolling a wheel notch barely move a grid row).
            _scrollView.scrollSensitivity = 600f;
            // Use the scroll GO's own rect as viewport for scroll bounds calculation
            _scrollView.viewport = scrollRect;

            // Content — child of the scroll GO, top-anchored, sized by children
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
            var contentFitter = contentGo.AddComponent<ContentSizeFitter>();
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scrollView.content = contentRect;

            // Visible vertical scrollbar — its own fixed-width column reserved by
            // scrollRowLayout, not a child of scrollGo (which would clip it via Mask).
            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(scrollRowGo.transform, false);
            scrollbarGo.AddComponent<RectTransform>();
            var scrollbarLE = scrollbarGo.AddComponent<LayoutElement>();
            scrollbarLE.preferredWidth = 14;
            scrollbarLE.flexibleWidth = 0;
            var scrollbarTrack = scrollbarGo.AddComponent<Image>();
            scrollbarTrack.color = new Color(0.22f, 0.22f, 0.26f, 0.9f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(scrollbarGo.transform, false);
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.sizeDelta = Vector2.zero;
            var handleImage = handleGo.AddComponent<Image>();
            handleImage.color = new Color(0.7f, 0.7f, 0.78f, 1f);

            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handleRect;
            var scrollbarColors = scrollbar.colors;
            scrollbarColors.normalColor = new Color(0.7f, 0.7f, 0.78f, 1f);
            scrollbarColors.highlightedColor = new Color(0.82f, 0.82f, 0.9f, 1f);
            scrollbarColors.pressedColor = new Color(0.9f, 0.9f, 1f, 1f);
            scrollbar.colors = scrollbarColors;

            // Permanent (not auto-hide/expand) since the column is already reserved by
            // scrollRowLayout — auto-expand would try to resize the viewport itself too.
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

            _allParts = new List<PartDefinition>(catalogue.Parts);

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

            // Clear any existing rows and collapse state
            foreach (Transform child in contentParent)
            {
                Destroy(child.gameObject);
            }
            _categoryExpanded.Clear();
            _categoryContainers.Clear();
            _categoryArrows.Clear();
            _categoryPartNames.Clear();
            _categoriesPreloaded.Clear();
            foreach (var coroutine in _preloadCoroutines)
                StopCoroutine(coroutine);
            _preloadCoroutines.Clear();

            // Rebuild the name lookup PlacementController (Block 6) uses to resolve an
            // already-placed part's name back to its PartDefinition. First definition wins on
            // a duplicate name, matching PartCatalogue's own tie-break rule.
            _partsByName.Clear();
            foreach (var part in parts)
            {
                if (!_partsByName.ContainsKey(part.Name))
                    _partsByName[part.Name] = part;
            }

            // Group parts by category
            var grouped = GroupByCategory(parts);

            // Populate sections in fixed category order
            foreach (var categoryName in FixedCategories)
            {
                if (grouped.TryGetValue(categoryName, out var categoryParts))
                {
                    CreateCategorySection(contentParent, categoryName, categoryParts);
                }
            }

            // Add catch-all section for unrecognized categories
            if (grouped.TryGetValue(CatchAllCategoryName, out var otherParts))
            {
                CreateCategorySection(contentParent, CatchAllCategoryName, otherParts);
            }

            // Force layout rebuild
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentParent as RectTransform);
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

        private void CreateCategorySection(Transform contentParent, string categoryName, List<PartDefinition> parts)
        {
            // Category header — clickable to collapse/expand
            var headerGo = new GameObject(categoryName + "_Header");
            headerGo.transform.SetParent(contentParent, false);
            var headerRect = headerGo.AddComponent<RectTransform>();
            headerRect.sizeDelta = new Vector2(0, 38);
            var headerLE = headerGo.AddComponent<LayoutElement>();
            headerLE.preferredHeight = 38;
            headerLE.flexibleWidth = 1;
            var headerImage = headerGo.AddComponent<Image>();
            headerImage.color = new Color(0.25f, 0.25f, 0.25f);
            headerImage.raycastTarget = true;

            var headerButton = headerGo.AddComponent<Button>();
            headerButton.targetGraphic = headerImage;
            var headerColors = headerButton.colors;
            headerColors.normalColor = new Color(0.25f, 0.25f, 0.25f);
            headerColors.highlightedColor = new Color(0.35f, 0.35f, 0.35f);
            headerColors.pressedColor = new Color(0.4f, 0.4f, 0.4f);
            headerButton.colors = headerColors;

            // Arrow + category name in a horizontal layout
            var headerContentGo = new GameObject("HeaderContent");
            headerContentGo.transform.SetParent(headerGo.transform, false);
            var headerContentRect = headerContentGo.AddComponent<RectTransform>();
            headerContentRect.anchorMin = Vector2.zero;
            headerContentRect.anchorMax = Vector2.one;
            headerContentRect.sizeDelta = Vector2.zero;
            var headerContentLayout = headerContentGo.AddComponent<HorizontalLayoutGroup>();
            headerContentLayout.padding = new RectOffset(6, 6, 2, 2);
            headerContentLayout.spacing = 4;
            headerContentLayout.childForceExpandWidth = false;
            headerContentLayout.childForceExpandHeight = false;
            headerContentLayout.childAlignment = TextAnchor.MiddleLeft;

            var arrowText = CreateText(headerContentGo.transform, "Arrow", "\u25BC", 22, FontStyles.Normal);
            arrowText.raycastTarget = false;
            var arrowLE = arrowText.gameObject.AddComponent<LayoutElement>();
            arrowLE.preferredWidth = 22;

            var headerText = CreateText(headerContentGo.transform, "Text", categoryName, 22, FontStyles.Bold);
            headerText.alignment = TextAlignmentOptions.Left;
            headerText.raycastTarget = false;
            var headerTextLE = headerText.gameObject.AddComponent<LayoutElement>();
            headerTextLE.flexibleWidth = 1;

            // Container for part cells — toggled by header click. A 3-column grid (017d
            // §Scope-decisions #3) of preview cells rather than a single-column list, so
            // parts are recognisable at a glance.
            var containerGo = new GameObject(categoryName + "_Rows");
            containerGo.transform.SetParent(contentParent, false);
            var containerRect = containerGo.AddComponent<RectTransform>();
            containerRect.sizeDelta = new Vector2(0, 0);
            var containerLayout = containerGo.AddComponent<GridLayoutGroup>();
            containerLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            containerLayout.constraintCount = PreviewColumns;
            containerLayout.cellSize = new Vector2(170, 210);
            containerLayout.spacing = new Vector2(8, 8);
            var containerLE = containerGo.AddComponent<LayoutElement>();
            containerLE.flexibleWidth = 1;
            containerLE.flexibleHeight = 0; // sized by children via ContentSizeFitter
            var containerFitter = containerGo.AddComponent<ContentSizeFitter>();
            containerFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Default: collapsed
            _categoryExpanded[categoryName] = false;
            _categoryContainers[categoryName] = containerGo;
            _categoryArrows[categoryName] = arrowText;
            containerGo.SetActive(false);
            arrowText.text = ">";

            // Part cells go inside the container
            var partNames = new List<string>(parts.Count);
            foreach (var part in parts.OrderBy(p => GetDisplayName(p)))
            {
                CreatePartCell(containerGo.transform, part);
                partNames.Add(part.Name);
            }
            _categoryPartNames[categoryName] = partNames;

            // Wire header click to toggle
            headerButton.onClick.AddListener(() => ToggleCategory(categoryName, arrowText));
        }

        private void ToggleCategory(string categoryName, TextMeshProUGUI arrowText)
        {
            var isExpanded = !_categoryExpanded[categoryName];
            _categoryExpanded[categoryName] = isExpanded;

            if (_categoryContainers.TryGetValue(categoryName, out var container))
            {
                container.SetActive(isExpanded);
            }

            arrowText.text = isExpanded ? "v" : ">";

            // Accordion: opening a category closes whichever other one was open, so the grid
            // doesn't grow into one long scroll of every category at once.
            if (isExpanded)
            {
                foreach (var other in new List<string>(_categoryExpanded.Keys))
                {
                    if (other == categoryName || !_categoryExpanded[other])
                        continue;

                    _categoryExpanded[other] = false;
                    if (_categoryContainers.TryGetValue(other, out var otherContainer))
                        otherContainer.SetActive(false);
                    if (_categoryArrows.TryGetValue(other, out var otherArrow))
                        otherArrow.text = ">";
                }

                PreloadCategoryIfNeeded(categoryName);
            }

            // Force layout rebuild so the scroll content resizes
            if (_scrollView?.content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollView.content);
            }
        }

        // Preview texture size in pixels — tiny thumbnails suffice for grid cells;
        // 32² = ~1 KB per preview (down from ~41 KB at 160²), saving >97 %.
        private const int PreviewTextureSize = 32;

        // Number of preview columns in a grid layout.
        private const int PreviewColumns = 3;

        private void CreatePartCell(Transform contentParent, PartDefinition part)
        {
            // Grid cell: preview on top, name below. Sized to fit inside the 170×210
            // GridLayoutGroup cell set up in CreateCategorySection.
            var rowGo = new GameObject($"Part_{part.Name}");
            rowGo.transform.SetParent(contentParent, false);
            var rowRect = rowGo.AddComponent<RectTransform>();
            rowRect.sizeDelta = new Vector2(170, 210);
            var rowLE = rowGo.AddComponent<LayoutElement>();
            rowLE.preferredHeight = 210;
            rowLE.flexibleWidth = 1;

            var rowImage = rowGo.AddComponent<Image>();
            rowImage.color = new Color(0.18f, 0.18f, 0.22f);
            rowImage.raycastTarget = true;

            var rowButton = rowGo.AddComponent<Button>();
            rowButton.targetGraphic = rowImage;

            // Hover highlight — a distinct blue tint rather than a barely-visible brightness
            // bump, and a snappier fade so it reads as responsive.
            var colors = rowButton.colors;
            colors.normalColor = new Color(0.18f, 0.18f, 0.22f);
            colors.highlightedColor = new Color(0.5f, 0.65f, 0.85f);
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
            iconRect.sizeDelta = new Vector2(130, 130);
            var iconLE = iconGo.AddComponent<LayoutElement>();
            iconLE.preferredHeight = 130;
            iconLE.preferredWidth = 130;
            var iconPlaceholder = iconGo.AddComponent<Image>();
            iconPlaceholder.color = new Color(0.1f, 0.1f, 0.12f);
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
                tmpText.fontSize = 16;
                tmpText.color = Color.white;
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
                txt.color = Color.white;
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
                fallback.color = new Color(0.16f, 0.08f, 0.16f);
                fallback.raycastTarget = false;
                Debug.LogWarning($"[Periapsis] PartCatalogueUI: Preview FAILED for '{partName}'.");
            }
        }

        /// <summary>
        /// Resolve the part's display name: uses localization dictionary when available,
        /// falls back to literal title / part name.
        /// </summary>
        private string GetDisplayName(PartDefinition part)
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
    }
}
