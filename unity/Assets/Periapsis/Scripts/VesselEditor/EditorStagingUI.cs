// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Stage list panel (docs/plans/018-editor-staging.md): one row per stage slot, plus an
    /// "Unstaged" bucket. Two numbering schemes are deliberately kept separate: internally,
    /// <see cref="EditorAssemblyDraftEntry.Stage"/> keeps the file-format direction (a higher raw
    /// value fires earlier — matches <c>.craft</c>'s <c>istg</c> convention and
    /// <c>sim/Resources/Staging.cs</c>'s countdown), so the newest engine auto-added to a fresh
    /// top stage really does fire first. The player-facing label shown on each row inverts that:
    /// the raw-highest stage (fires first) is displayed as "Stage 0", the active one — matching
    /// the real stock UI's "0 is active, higher numbers fire later" convention — and is always
    /// the bottom row on screen (also matching stock: the active stage sits closest to the
    /// launch control, with later stages stacked above it — see <see cref="RebuildRows"/> for
    /// where the row-build order is reversed to achieve that). <see cref="BuildStageRow"/> is the
    /// one place the number/highlight conversion happens; every other stage-index plumbing in
    /// this file (drop zones, drag identity, remove/move calls) works in raw indices and does not
    /// need to care. Drag-and-drop only —
    /// there is no 3D-viewport
    /// click-to-select and no "Assign" button. Two things are draggable, both resolved by
    /// <see cref="EditorStagingDropZone.OnDrop"/> reading whichever component it finds on the
    /// dropped object: a part chip (<see cref="EditorStagingDragItem"/>, reassigns/clears that
    /// part's stage) and a stage row's header (<see cref="EditorStagingStageDragItem"/>, reorders
    /// the whole stage — building a rocket top-down typically means the last-added engine should
    /// fire first, but that doesn't always land right, so whole stages can be dragged into a
    /// different firing position without re-dragging every part in them). Moving a part or a
    /// stage never touches the hangar view — hovering, however, does: hovering a stage row's
    /// header or a part chip calls <see cref="VesselEditorController.SetHighlight"/> to tint the
    /// corresponding rendered part(s) in the hangar (<see cref="HighlightEntries"/>), since two
    /// stages can easily contain the same kind of engine/decoupler and the list text alone can't
    /// tell them apart. A stage row's highlight is not just its own staged members — it also
    /// includes every passive/dead-mass part reachable by walking up the tree from each member
    /// until hitting the next staged part or the root (<see cref="EditorAssemblyDraft.GetStageHighlightSet"/> —
    /// "a stage is also the passive parts up the stack, up to the next stage"), so the fuel tank
    /// an engine actually draws from lights up with it. A single part chip's hover highlights only
    /// that one part — no chain — so an engine and its paired decoupler (which can sit on either
    /// side of it, see <see cref="FindDecouplerEnginePartner"/>) behave identically to hover
    /// regardless of which one has a longer passive-ancestor chain toward the root.
    ///
    /// Two tiers of part share the same rows and the same drag/drop mechanism — there is no
    /// separate panel section: <b>primary</b> parts (<see cref="PartStagingEligibility.HasStageAction"/>
    /// — engines, decouplers, parachutes, launch clamps, fairings/service modules) are
    /// auto-assigned a fresh stage the moment they're attached (<see cref="AutoStagePrimaryParts"/>),
    /// because a craft cannot fly without staging them correctly. <b>Secondary</b> parts
    /// (<see cref="PartStagingEligibility.IsActionGroupCandidate"/> — solar panels, landing legs,
    /// antennas, and similar parts more commonly bound to an action group, a mechanism this
    /// project has not implemented yet) are shown dimmed and start in the Unstaged row, never
    /// auto-assigned — but nothing stops the player from dragging one into a stage manually if
    /// they want it there. Parts with neither kind of module (tanks, structural, wings, …) are
    /// dead mass for staging and are hidden from this panel entirely.
    /// </summary>
    public class EditorStagingUI : MonoBehaviour
    {

        private const float PanelWidth = 280f;
        private const float EdgeMargin = 12f;

        // Wheel scroll speed for the stage list. Unity's default (1, about a pixel per notch) is
        // unusably slow; like the part list (600 for 200 px cards) and the settings pane (200),
        // this is sized to the content: ~1.5 stage rows (60–80 px each) per notch.
        private const float StageListScrollSensitivity = 120f;

        private VesselEditorController _controller;
        private PartCatalogueUI _catalogueUi;
        private RectTransform _listRoot;
        private readonly List<GameObject> _rowObjects = new List<GameObject>();
        private IReadOnlyDictionary<string, double> _densityMap;
        private TextMeshProUGUI _footerText;

        // Sum of the per-stage Δv from the latest analysis, or null when there is none. Shown in
        // the panel footer, so the total always agrees with the rows it sums.
        private double? _totalDeltaV;

        private readonly Dictionary<int, EditorStageAnalysis.StageAnalysisRow> _stageAnalysis =
            new Dictionary<int, EditorStageAnalysis.StageAnalysisRow>();

        // Sea-level TWR reference: the home body's gravitational parameter and radius.
        private const double HomeBodyMu = 3.5316e12;
        private const double HomeBodyRadiusMetres = 600000;

        // Built once from the catalogue: decouplers cut the fuel feed, so the analysis needs them.
        private HashSet<string> _decouplerNames;
        private HashSet<string> _parachuteNames;

        /// <summary>
        /// Entry ids that have already been through <see cref="AutoStagePrimaryParts"/> once —
        /// prevents re-auto-staging a primary part the player deliberately dragged back to
        /// Unstaged. Not persisted (session-local, per <see cref="EditorAssemblyDraft"/> instance
        /// lifetime); cleared whenever the draft goes empty so ids aren't stale after a Clear.
        /// </summary>
        private readonly HashSet<string> _autoStagedIds = new HashSet<string>();

        /// <summary>
        /// The draft <see cref="_autoStagedIds"/> belongs to. When the controller swaps in another draft (a
        /// craft loaded from file), every part already in it counts as staged by the file: auto-staging is for
        /// parts the player places afterwards. Without this, a loaded stock craft's unstaged heat shield got a
        /// new first stage that cut the pod off the rocket, and every stage read 0 m/s (plan 081 review).
        /// </summary>
        private EditorAssemblyDraft _autoStagedDraft;

        private string _lastSignature;

        void Start()
        {
            _controller = FindFirstObjectByType<VesselEditorController>();
            _catalogueUi = FindFirstObjectByType<PartCatalogueUI>();
            if (_controller == null)
            {
                Debug.LogError("[Periapsis] EditorStagingUI: VesselEditorController not found.");
                enabled = false;
                return;
            }

            // Resource densities for Δv/TWR analysis (plan 052 Block 6) load lazily in
            // RefreshStageAnalysis: the GameData path may not be set yet here (plan 081 review).
            EnsureDensityMap();

            BuildUi();
            RebuildRows(force: true);
        }

        void Update()
        {
            RebuildRows(force: false);
        }

        private void BuildUi()
        {
            var canvasGo = new GameObject("StagingCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = UiLayers.EditorStaging;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f; // same as the top bar's canvas, so TopBarHeight lines up
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("StagingPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            // Bottom-right quarter: from the screen's horizontal centreline down to the bottom
            // edge, clear of the top-right toolbars. The list scrolls inside; the craft-total Δv
            // is the footer (it used to be a separate ThrustHUD box below this panel).
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0.5f);
            panelRect.pivot = new Vector2(1f, 0.5f);
            panelRect.offsetMin = new Vector2(-EdgeMargin - PanelWidth, EdgeMargin);
            panelRect.offsetMax = new Vector2(-EdgeMargin, 0f);
            var panelImage = panel.AddComponent<Image>();
            panelImage.color = UiTheme.EditorStagingPanelBg;
            UiKit.Surface(panelImage);

            var outer = panel.AddComponent<VerticalLayoutGroup>();
            // Title bar flush at the top (the shared window look); padding only below it.
            outer.padding = new RectOffset(0, 0, 0, (int)UiTheme.Pad);
            outer.spacing = 4;
            outer.childForceExpandWidth = true;
            outer.childForceExpandHeight = false;
            outer.childControlWidth = true;
            outer.childControlHeight = true;

            var titleBar = UiWindow.TitleBar(panel.transform, "Staging", out _);
            AddButton(titleBar, "+ Stage", 80, delegate
            {
                _controller.Draft.AddStage();
            });
            var hint = AddLabel(panel.transform, "Drag parts between stages", 260, TextAlignmentOptions.Left, UiTheme.FontSmall);
            hint.color = UiTheme.TextDim;
            hint.margin = new Vector4(UiTheme.Pad2, 0f, UiTheme.Pad2, 0f);

            // Scroll area: takes all height below the header. The Mask clips rows, and the list
            // (its content) is top-anchored and grows downward, so it can never ride up over the
            // header. Before, the list sat in the panel's layout uncontrolled and grew about its
            // centre, overlapping the "+ Stage" row once the stack was taller than the panel.
            var scrollRow = new GameObject("ScrollRow");
            scrollRow.transform.SetParent(panel.transform, false);
            scrollRow.AddComponent<RectTransform>();
            // Inset from the panel edge (the panel itself has no side padding, for the title bar).
            var scrollPad = (int)UiTheme.Pad;
            var scrollRowLE = scrollRow.AddComponent<LayoutElement>();
            scrollRowLE.flexibleHeight = 1;
            scrollRowLE.minHeight = 40;
            var scrollRowLayout = scrollRow.AddComponent<HorizontalLayoutGroup>();
            scrollRowLayout.spacing = 2;
            scrollRowLayout.padding = new RectOffset(scrollPad, scrollPad, 0, 0);
            scrollRowLayout.childControlWidth = true;
            scrollRowLayout.childControlHeight = true;
            scrollRowLayout.childForceExpandWidth = false;
            scrollRowLayout.childForceExpandHeight = true;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollRow.transform, false);
            var viewportRect = viewportGo.AddComponent<RectTransform>();
            var viewportLE = viewportGo.AddComponent<LayoutElement>();
            viewportLE.flexibleWidth = 1;
            var viewportImage = viewportGo.AddComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0f); // raycast target for the wheel (a zero-alpha Image still raycasts)
            viewportGo.AddComponent<RectMask2D>();
            var scroll = viewportGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Mathf.Max(StageListScrollSensitivity, UiTheme.ScrollStep);
            scroll.viewport = viewportRect;

            var scrollbarGo = new GameObject("Scrollbar");
            scrollbarGo.transform.SetParent(scrollRow.transform, false);
            scrollbarGo.AddComponent<RectTransform>();
            var scrollbarLE = scrollbarGo.AddComponent<LayoutElement>();
            scrollbarLE.preferredWidth = 8;
            scrollbarLE.flexibleWidth = 0;
            var trackImage = scrollbarGo.AddComponent<Image>();
            trackImage.color = UiTheme.BarTrack;
            UiKit.Round(trackImage);
            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(scrollbarGo.transform, false);
            var handleRect = handleGo.AddComponent<RectTransform>();
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.sizeDelta = Vector2.zero;
            var handleImage = handleGo.AddComponent<Image>();
            handleImage.color = UiTheme.TextDim;
            UiKit.Round(handleImage);
            var scrollbar = scrollbarGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handleRect;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            var listGo = new GameObject("List");
            listGo.transform.SetParent(viewportGo.transform, false);
            _listRoot = listGo.AddComponent<RectTransform>();
            _listRoot.anchorMin = new Vector2(0f, 1f);
            _listRoot.anchorMax = new Vector2(1f, 1f);
            _listRoot.pivot = new Vector2(0.5f, 1f);
            _listRoot.anchoredPosition = Vector2.zero;
            _listRoot.sizeDelta = Vector2.zero;
            scroll.content = _listRoot;

            // Footer: craft-total Δv, the sum of the stage rows above.
            var footerGo = new GameObject("Footer");
            footerGo.transform.SetParent(panel.transform, false);
            footerGo.AddComponent<RectTransform>();
            var footerLE = footerGo.AddComponent<LayoutElement>();
            footerLE.preferredHeight = 24;
            footerLE.flexibleHeight = 0;
            _footerText = footerGo.AddComponent<TextMeshProUGUI>();
            _footerText.font = TMP_Settings.defaultFontAsset;
            _footerText.fontSize = UiTheme.FontSmall;
            _footerText.fontStyle = FontStyles.Bold;
            _footerText.alignment = TextAlignmentOptions.MidlineRight;
            _footerText.color = UiTheme.Text;
            _footerText.raycastTarget = false;
            _footerText.text = "Total dV -";
            var listLayout = listGo.AddComponent<VerticalLayoutGroup>();
            listLayout.spacing = 3;
            listLayout.childForceExpandWidth = true;
            listLayout.childForceExpandHeight = false;
            listLayout.childControlWidth = true;
            listLayout.childControlHeight = true;
            var fitter = listGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        /// <summary>
        /// Rebuilds the stage/unstaged rows only when the draft's stage assignments actually
        /// changed since the last call — the panel would otherwise tear down and recreate every
        /// row's GameObjects 60 times a second (which would also cancel any drag in progress).
        /// </summary>
        private void RebuildRows(bool force)
        {
            if (_controller == null)
                return;

            var draft = _controller.Draft;
            if (!ReferenceEquals(draft, _autoStagedDraft))
            {
                _autoStagedDraft = draft;
                _autoStagedIds.Clear();
                foreach (var e in draft.Entries)
                    _autoStagedIds.Add(e.EntryId);
            }
            var preSignature = ComputeSignature(draft);
            if (!force && preSignature == _lastSignature)
                return;

            AutoStagePrimaryParts(draft);

            _lastSignature = ComputeSignature(draft);

            foreach (var go in _rowObjects)
            {
                if (go != null)
                    Destroy(go);
            }

            _rowObjects.Clear();

            // GetStages() returns highest-raw-index (fires first, displayed as "Stage 0") first —
            // the right order for a firing-priority API, but the opposite of what belongs at the
            // top of this panel: real KSP puts the active stage ("0") at the BOTTOM, closest to
            // the launch control, with later stages stacked above it. Build in reverse so the
            // on-screen order matches that, without changing what GetStages() itself returns.
            RefreshStageAnalysis(draft);
            if (_footerText != null)
                _footerText.text = _totalDeltaV is double total && total > 0
                    ? $"Total dV {(int)total} m/s"
                    : "Total dV -";

            var stages = draft.GetStages();
            for (var i = stages.Count - 1; i >= 0; i--)
                BuildStageRow(draft, stages[i]);

            BuildUnstagedRow(draft, draft.GetUnstagedEntries());
        }

        /// <summary>
        /// Every currently-unstaged, root-connected part carrying a primary stage-action module
        /// gets staged automatically. A parachute always joins one dedicated stage at the very
        /// bottom of the raw sequence — fires last, found or created by
        /// <see cref="FindOrCreateParachuteStage"/> — since it deploys at the end of the flight,
        /// not alongside whatever engine/decoupler is currently claiming the top. Everything else
        /// gets a fresh stage of its own (highest first — the same "new stage above the current
        /// top" <see cref="EditorAssemblyDraft.AddStage"/> already means) — unless it pairs with a
        /// directly node-connected decoupler/clamp-or-engine partner (<see cref="FindDecouplerEnginePartner"/>),
        /// in which case both share one stage: a decoupler separating and the engine it releases
        /// (or that releases it) igniting happen at the same moment, not two consecutive ones.
        /// Runs to a fixed point: each pass re-reads <see cref="EditorAssemblyDraft.GetUnstagedEntries"/>
        /// rather than working off a stale snapshot, so a symmetry group fanned out by
        /// <see cref="EditorAssemblyDraft.AssignStage"/> on an earlier iteration is not
        /// double-processed. Parked (not root-connected) parts and secondary/action-group
        /// parts are left alone — secondary parts default to Unstaged and stay there unless the
        /// player drags them into a stage themselves.
        /// </summary>
        private void AutoStagePrimaryParts(EditorAssemblyDraft draft)
        {
            if (draft.Entries.Count == 0)
            {
                _autoStagedIds.Clear();
                return;
            }

            var catalogue = _catalogueUi != null ? _catalogueUi.Catalogue : null;
            if (catalogue == null)
                return;

            while (true)
            {
                EditorAssemblyDraftEntry? next = null;
                PartDefinition nextDef = null;
                foreach (var e in draft.GetUnstagedEntries())
                {
                    if (_autoStagedIds.Contains(e.EntryId) || !draft.IsConnectedToRoot(e.EntryId))
                        continue;
                    if (!catalogue.TryGet(e.PartName, out var def) || def == null)
                        continue;
                    if (PartStagingEligibility.HasStageAction(def))
                    {
                        next = e;
                        nextDef = def;
                        break;
                    }
                }

                if (next is not EditorAssemblyDraftEntry entry)
                    break;

                int stage;
                EditorAssemblyDraftEntry? partner = null;

                if (PartStagingEligibility.IsParachute(nextDef))
                {
                    stage = FindOrCreateParachuteStage(draft, catalogue);
                }
                else
                {
                    partner = FindDecouplerEnginePartner(draft, catalogue, entry, nextDef);

                    // Join the partner's existing stage if it was already staged in an earlier
                    // pass (e.g. a decoupler staged before its engine was even attached);
                    // otherwise start a fresh one, shared with the partner if it's unstaged too.
                    stage = partner is EditorAssemblyDraftEntry existingPartner && existingPartner.Stage is int existingStage
                        ? existingStage
                        : draft.AddStage();
                }

                draft.AssignStage(entry.EntryId, stage);
                foreach (var member in draft.GetGroupMembers(entry.EntryId))
                    _autoStagedIds.Add(member.EntryId);

                if (partner is EditorAssemblyDraftEntry unstagedPartner && unstagedPartner.Stage is null)
                {
                    draft.AssignStage(unstagedPartner.EntryId, stage);
                    foreach (var member in draft.GetGroupMembers(unstagedPartner.EntryId))
                        _autoStagedIds.Add(member.EntryId);
                }
            }
        }

        /// <summary>
        /// The raw stage index of the dedicated parachute stage — an existing stage whose members
        /// are all parachutes (found freshly on every call rather than cached, so it stays correct
        /// even if the player drags it to a different position or removes it), or a freshly
        /// created one at the very bottom of the raw sequence
        /// (<see cref="EditorAssemblyDraft.InsertStageAtBottom"/>) if none exists yet.
        /// </summary>
        private static int FindOrCreateParachuteStage(EditorAssemblyDraft draft, PartCatalogue catalogue)
        {
            foreach (var row in draft.GetStages())
            {
                if (row.Members.Count == 0)
                    continue;

                var allParachutes = true;
                foreach (var member in row.Members)
                {
                    if (!catalogue.TryGet(member.PartName, out var def) || def == null || !PartStagingEligibility.IsParachute(def))
                    {
                        allParachutes = false;
                        break;
                    }
                }

                if (allParachutes)
                    return row.Index;
            }

            return draft.InsertStageAtBottom();
        }

        /// <summary>
        /// The directly stack-node-connected neighbor (parent or child; never a surface
        /// attachment) that pairs with <paramref name="entry"/> as a decoupler↔engine pair —
        /// whichever role <paramref name="entryDef"/> is not, the neighbor must be. Checked in
        /// both directions since "decoupler below engine" and "engine below decoupler" are both
        /// real configurations and either should still share one stage.
        /// </summary>
        private static EditorAssemblyDraftEntry? FindDecouplerEnginePartner(
            EditorAssemblyDraft draft, PartCatalogue catalogue, EditorAssemblyDraftEntry entry, PartDefinition entryDef)
        {
            var entryIsEngine = PartStagingEligibility.IsEngine(entryDef);
            var entryIsDecoupler = !entryIsEngine && PartStagingEligibility.IsDecouplerOrClamp(entryDef);
            if (!entryIsEngine && !entryIsDecoupler)
                return null;

            if (entry.ParentEntryId != null && entry.ParentNodeKey != null
                && !AttachmentNode.IsSurfaceKey(entry.ParentNodeKey)
                && draft.TryGetEntry(entry.ParentEntryId, out var parent)
                && catalogue.TryGet(parent.PartName, out var parentDef) && parentDef != null
                && IsOppositeRole(entryIsEngine, entryIsDecoupler, parentDef))
            {
                return parent;
            }

            foreach (var candidate in draft.Entries)
            {
                if (!string.Equals(candidate.ParentEntryId, entry.EntryId, StringComparison.Ordinal))
                    continue;
                if (candidate.ParentNodeKey == null || AttachmentNode.IsSurfaceKey(candidate.ParentNodeKey))
                    continue;
                if (!catalogue.TryGet(candidate.PartName, out var childDef) || childDef == null)
                    continue;
                if (IsOppositeRole(entryIsEngine, entryIsDecoupler, childDef))
                    return candidate;
            }

            return null;
        }

        private static bool IsOppositeRole(bool entryIsEngine, bool entryIsDecoupler, PartDefinition otherDef)
        {
            if (entryIsEngine)
                return PartStagingEligibility.IsDecouplerOrClamp(otherDef);
            if (entryIsDecoupler)
                return PartStagingEligibility.IsEngine(otherDef);
            return false;
        }

        /// <summary>
        /// Run <see cref="EditorStageAnalysis.Analyse"/> once for the whole draft and index the
        /// result by raw stage, so each row looks its numbers up instead of re-analysing.
        /// </summary>
        /// <summary>
        /// Harness seam (plan 075): the footer text exactly as displayed plus the cached per-stage
        /// analysis behind it — what the player sees, so a missed refresh shows up here too.
        /// </summary>
        public string DescribeReadout()
        {
            var sb = new StringBuilder();
            sb.Append("footer='").Append(_footerText != null ? _footerText.text : "?").Append("'\n");
            foreach (var kv in _stageAnalysis)
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "  S{0}: dV={1:F1} TWR={2:F3}\n", kv.Key, kv.Value.DeltaVMetresPerSecond, kv.Value.ThrustToWeightRatio);
            return sb.ToString();
        }

        /// <summary>
        /// Load the resource densities once the GameData path is known. Start order across the editor's
        /// MonoBehaviours is undefined, and <see cref="PartCatalogueUI"/> may set the path after this
        /// component's Start; without densities every stage read 0 m/s (plan 081 review).
        /// </summary>
        private void EnsureDensityMap()
        {
            if (_densityMap != null)
                return;
            var registry = PartRegistry.Instance;
            if (registry != null && !string.IsNullOrEmpty(registry.GameDataPath))
            {
                _densityMap = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(
                    registry.GameDataPath);
            }
        }

        private void RefreshStageAnalysis(EditorAssemblyDraft draft)
        {
            _stageAnalysis.Clear();
            _totalDeltaV = null;
            EnsureDensityMap();
            var catalogue = _catalogueUi != null ? _catalogueUi.Catalogue : null;
            if (catalogue == null || draft.StageCount == 0)
                return;
            if (_decouplerNames == null)
            {
                _decouplerNames = new HashSet<string>(StringComparer.Ordinal);
                _parachuteNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var def in catalogue.Parts)
                {
                    if (PartStagingEligibility.IsDecouplerOrClamp(def))
                        _decouplerNames.Add(def.Name);
                    if (PartStagingEligibility.IsParachute(def))
                        _parachuteNames.Add(def.Name);
                }
            }
            try
            {
                var rows = EditorStageAnalysis.Analyse(
                    draft, catalogue.ByName, _densityMap,
                    bodyMu: HomeBodyMu, bodyRadius: HomeBodyRadiusMetres,
                    decouplerPartNames: _decouplerNames, parachutePartNames: _parachuteNames);
                foreach (var a in rows)
                    _stageAnalysis[a.Stage] = a;
                _totalDeltaV = EditorStageAnalysis.TotalDeltaV(rows);
            }
            catch (System.Exception ex)
            {
                // Rows still render without the readout, but the failure is visible.
                Debug.LogWarning($"[Periapsis] EditorStagingUI: stage analysis failed: {ex}");
            }
        }

        private void BuildStageRow(EditorAssemblyDraft draft, EditorStageRow row)
        {
            // Raw Stage integers keep the file-format direction (higher fires earlier, matches
            // `.craft`'s istg convention and Staging.ActivateStage's countdown) — that part of
            // the model is unchanged. Only the player-facing NUMBER is inverted here: the raw-
            // highest stage (fires first) is displayed as "Stage 0", the active one, matching
            // the real stock UI convention rather than the raw istg-style value directly.
            var displayNumber = draft.StageCount - 1 - row.Index;
            var isActive = row.Index == draft.StageCount - 1;

            // Per-stage Δv and TWR, computed once per rebuild in RefreshStageAnalysis (plan 052 Block 6).
            double stageDv = 0;
            double stageTwr = 0;
            if (_stageAnalysis.TryGetValue(row.Index, out var analysisRow))
            {
                stageDv = analysisRow.DeltaVMetresPerSecond;
                stageTwr = analysisRow.ThrustToWeightRatio;
            }

            var rowGo = new GameObject("Stage" + row.Index);
            rowGo.transform.SetParent(_listRoot, false);
            var rowImage = rowGo.AddComponent<Image>();
            rowImage.color = isActive ? UiTheme.EditorStageRowActive : UiTheme.EditorStageRowBg;
            UiKit.Round(rowImage);
            var rowLayout = rowGo.AddComponent<VerticalLayoutGroup>();
            rowLayout.padding = new RectOffset(4, 4, 3, 3);
            rowLayout.spacing = 2;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            var rowFitter = rowGo.AddComponent<ContentSizeFitter>();
            rowFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var dropZone = rowGo.AddComponent<EditorStagingDropZone>();
            dropZone.Draft = draft;
            dropZone.Stage = row.Index;
            _rowObjects.Add(rowGo);

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(rowGo.transform, false);
            var headRect = headGo.AddComponent<RectTransform>();
            headRect.sizeDelta = new Vector2(0, 20);
            // Faint tint, not transparent — an Image (any alpha) is what makes this a valid
            // raycast/drag surface at all, and the tint doubles as a "this is a drag handle" hint.
            var headImage = headGo.AddComponent<Image>();
            headImage.color = UiTheme.EditorStageHead;
            UiKit.Round(headImage);
            var headLayout = headGo.AddComponent<HorizontalLayoutGroup>();
            headLayout.spacing = 4;
            headLayout.childForceExpandWidth = false;
            headLayout.childForceExpandHeight = true;
            headLayout.childControlWidth = true;
            var title = isActive ? "Stage " + displayNumber + " (current)" : "Stage " + displayNumber;
            var stageDrag = headGo.AddComponent<EditorStagingStageDragItem>();
            stageDrag.StageIndex = row.Index;
            stageDrag.DisplayLabel = title;
            var stageIndex = row.Index;
            stageDrag.OnHoverChanged = on => HighlightEntries(GetEntryIds(draft.GetStageHighlightSet(stageIndex)), on);
            AddLabel(headGo.transform, title, 140, TextAlignmentOptions.Left);

            // Flexible spacer: pushes the Δv/TWR readout and the remove button to the right edge.
            // Without it a stage with no engine (no readout) left the button mid-row.
            var spacerGo = new GameObject("Spacer");
            spacerGo.transform.SetParent(headGo.transform, false);
            spacerGo.AddComponent<RectTransform>();
            spacerGo.AddComponent<LayoutElement>().flexibleWidth = 1;

            // Δv and TWR readout (plan 052 Block 6)
            if (stageDv > 0 || stageTwr > 0)
            {
                var dvTwrText = $"dV {(int)stageDv}  TWR {stageTwr:F1}";
                var dvLabel = AddLabel(headGo.transform, dvTwrText, 100, TextAlignmentOptions.Right);
                // TWR red below 1.0 on the first-firing (active) stage
                if (isActive && stageTwr > 0 && stageTwr < 1.0)
                    dvLabel.color = UiTheme.Danger;
            }

            var removeButton = AddButton(headGo.transform, "-", 22, delegate
            {
                draft.RemoveStage(row.Index);
            });
            UiKit.Danger(removeButton);

            var eligibleMembers = FilterShowable(row.Members);
            if (eligibleMembers.Count == 0)
                AddLabel(rowGo.transform, "  (drop a part here)", 200, TextAlignmentOptions.Left, UiTheme.FontSmall);
            else
                foreach (var member in eligibleMembers)
                    BuildMemberChip(rowGo.transform, member);
        }

        private void BuildUnstagedRow(EditorAssemblyDraft draft, IReadOnlyList<EditorAssemblyDraftEntry> members)
        {
            var rowGo = new GameObject("Unstaged");
            rowGo.transform.SetParent(_listRoot, false);
            var rowImage = rowGo.AddComponent<Image>();
            rowImage.color = UiTheme.EditorUnstagedRowBg;
            UiKit.Round(rowImage);
            var rowLayout = rowGo.AddComponent<VerticalLayoutGroup>();
            rowLayout.padding = new RectOffset(4, 4, 3, 3);
            rowLayout.spacing = 2;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            var rowFitter = rowGo.AddComponent<ContentSizeFitter>();
            rowFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var dropZone = rowGo.AddComponent<EditorStagingDropZone>();
            dropZone.Draft = draft;
            dropZone.Stage = null;
            _rowObjects.Add(rowGo);

            AddLabel(rowGo.transform, "Unstaged", 200, TextAlignmentOptions.Left);
            var eligibleMembers = FilterShowable(members);
            foreach (var member in eligibleMembers)
                BuildMemberChip(rowGo.transform, member);
        }

        /// <summary>
        /// A draggable chip for one part: the whole line is the drag surface
        /// (<see cref="EditorStagingDragItem"/>) as well as a drop target's raycast surface, so
        /// dragging it onto another row reassigns its stage without any 3D-viewport interaction.
        /// Secondary (action-group-candidate) parts render dimmed — same mechanism, same rows,
        /// just visually not a first-class citizen of the stage list. Shows the same resolved
        /// display name the part catalogue does (<see cref="PartCatalogueUI.ResolveDisplayName"/>)
        /// — not the raw part id and not an unresolved <c>#autoLOC_...</c> title key.
        /// </summary>
        private void BuildMemberChip(Transform parent, EditorAssemblyDraftEntry member)
        {
            var secondary = IsSecondary(member);
            var displayName = _catalogueUi != null
                ? _catalogueUi.ResolveDisplayName(member.PartName)
                : member.PartName;

            var lineGo = new GameObject("Chip_" + member.EntryId);
            lineGo.transform.SetParent(parent, false);
            var lineRect = lineGo.AddComponent<RectTransform>();
            lineRect.sizeDelta = new Vector2(0, 20);
            var lineImage = lineGo.AddComponent<Image>();
            lineImage.color = secondary ? UiTheme.EditorSecondaryChipBg : UiTheme.EditorPartChipBg;
            UiKit.Round(lineImage);
            var dragItem = lineGo.AddComponent<EditorStagingDragItem>();
            dragItem.EntryId = member.EntryId;
            dragItem.DisplayLabel = displayName;
            var entryId = member.EntryId;
            dragItem.OnHoverChanged = on => HighlightEntries(new List<string> { entryId }, on);

            var lineLayout = lineGo.AddComponent<HorizontalLayoutGroup>();
            lineLayout.padding = new RectOffset(4, 4, 2, 2);
            lineLayout.spacing = 4;
            lineLayout.childForceExpandWidth = false;
            lineLayout.childForceExpandHeight = true;

            AddLabel(lineGo.transform, displayName, 200, TextAlignmentOptions.Left, UiTheme.FontSmall,
                secondary ? UiTheme.EditorSecondaryText : UiTheme.Text);
        }

        /// <summary>
        /// Keeps parts that carry either a primary stage-action module
        /// (<see cref="PartStagingEligibility.HasStageAction"/>) or a secondary/action-group
        /// module (<see cref="PartStagingEligibility.IsActionGroupCandidate"/>) — both tiers show
        /// in the same rows (see class doc). A part the catalogue can't resolve (missing/modded)
        /// is kept rather than hidden — this panel should never make a part disappear because we
        /// failed to classify it, only because we positively know it is dead mass for staging.
        /// </summary>
        private IReadOnlyList<EditorAssemblyDraftEntry> FilterShowable(IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            var catalogue = _catalogueUi != null ? _catalogueUi.Catalogue : null;
            if (catalogue == null || entries.Count == 0)
                return entries;

            var result = new List<EditorAssemblyDraftEntry>(entries.Count);
            foreach (var e in entries)
            {
                if (!catalogue.TryGet(e.PartName, out var def) || def == null
                    || PartStagingEligibility.HasStageAction(def)
                    || PartStagingEligibility.IsActionGroupCandidate(def))
                    result.Add(e);
            }

            return result;
        }

        /// <summary>
        /// True if <paramref name="member"/> is a secondary/action-group-candidate part and not
        /// also a primary one (primary takes precedence for styling — a part carrying both kinds
        /// of module, none exist today, would render as primary, not dimmed). Unresolvable parts
        /// render as primary (not dimmed) — same "don't hide/downgrade what we can't classify"
        /// rule as <see cref="FilterShowable"/>.
        /// </summary>
        private bool IsSecondary(EditorAssemblyDraftEntry member)
        {
            var catalogue = _catalogueUi != null ? _catalogueUi.Catalogue : null;
            if (catalogue == null || !catalogue.TryGet(member.PartName, out var def) || def == null)
                return false;

            return !PartStagingEligibility.HasStageAction(def) && PartStagingEligibility.IsActionGroupCandidate(def);
        }

        /// <summary>
        /// Forwards a hover on/off to <see cref="VesselEditorController.SetHighlight"/> so the
        /// hangar view highlights whichever parts a stage row or part chip refers to
        /// (docs/plans/018-editor-staging.md — distinguishing stages that share the same kind of
        /// engines/decouplers needs a way to see which physical parts they actually are). A no-op
        /// if the controller went away (scene tearing down) or the entry set is empty.
        /// </summary>
        private void HighlightEntries(IReadOnlyCollection<string> entryIds, bool on)
        {
            if (_controller != null)
                _controller.SetHighlight(entryIds, on);
        }

        private static List<string> GetEntryIds(IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            var ids = new List<string>(entries.Count);
            foreach (var e in entries)
                ids.Add(e.EntryId);
            return ids;
        }

        /// <summary>
        /// Cheap change signature over stage assignments — the only thing this panel's rows
        /// depend on now that selection is gone. Not a hash; a plain concatenation is fine at
        /// hangar part counts.
        /// </summary>
        private static string ComputeSignature(EditorAssemblyDraft draft)
        {
            var sb = new StringBuilder();
            sb.Append(draft.StageCount).Append('|');
            foreach (var e in draft.Entries)
            {
                sb.Append(e.EntryId).Append(':').Append(e.Stage?.ToString() ?? "u");
                // Plan 075: launch settings change dV/TWR/mass, so they are part of the signature.
                if (e.LaunchSettings is { } ls && !ls.IsEmpty)
                {
                    sb.Append(':').Append((int)ls.Deploy).Append(':')
                        .Append(ls.ThrustLimit?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "-");
                    if (ls.ResourceFills != null)
                        foreach (var kv in ls.ResourceFills)
                            sb.Append(':').Append(kv.Key).Append('=')
                                .Append(kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }
                sb.Append(',');
            }
            return sb.ToString();
        }

        private static Button AddButton(Transform parent, string caption, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, 20);
            var layoutElement = go.AddComponent<LayoutElement>();
            layoutElement.preferredWidth = width;
            layoutElement.preferredHeight = 20;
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
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = caption;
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
            return button;
        }

        private static TextMeshProUGUI AddLabel(Transform parent, string caption, float width, TextAlignmentOptions alignment, float fontSize = UiTheme.FontSmall, Color? color = null)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, 18);
            var layoutElement = go.AddComponent<LayoutElement>();
            layoutElement.preferredWidth = width;
            layoutElement.preferredHeight = 18;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = caption;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.color = color ?? UiTheme.Text;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }
    }
}
