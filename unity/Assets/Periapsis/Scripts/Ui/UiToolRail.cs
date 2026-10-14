// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
#pragma warning disable CS8632
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Describes a tool the rail can open. Registered via <see cref="UiToolRail.Register"/>.
    /// </summary>
    public class UiToolDefinition
    {
        /// <summary>Stable id (settings persistence, harness lookups).</summary>
        public string Id;

        /// <summary>Short label shown on the rail button.</summary>
        public string Label;

        /// <summary>Text glyph shown on the rail button (no new textures).</summary>
        public string Glyph;

        /// <summary>
        /// Build the tool's content into the given container. Called once when the tool is
        /// first docked or popped out. The container is a RectTransform owned by the rail
        /// (docked) or by a UiWindow (popped out).
        /// </summary>
        public Action<RectTransform> BuildContent;

        /// <summary>
        /// Refresh the tool's displayed values. Called at 5 Hz while the tool is open
        /// (docked or popped out). Values only — no layout rebuild.
        /// </summary>
        public Action<RectTransform> Refresh;

        /// <summary>
        /// Return the badge text shown under the rail button, or null/empty for none.
        /// Called at 2 Hz whether or not the tool is open.
        /// </summary>
        public Func<string> GetBadge;

        /// <summary>
        /// Return the badge colour (amber, red, etc.), or null for the default dim look.
        /// Called at 2 Hz alongside <see cref="GetBadge"/>.
        /// </summary>
        public Func<Color?> GetBadgeColor;

        /// <summary>
        /// Optional mini bar under the button (0–1), or null to hide it. Called at 2 Hz with
        /// <see cref="GetBadge"/>; the bar takes the badge colour, or the theme's good fill.
        /// </summary>
        public Func<float?> GetBadgeFill;
    }

    /// <summary>
    /// A vertical rail of tool buttons on the right edge of the flight HUD. One tool can be
    /// docked (open in a panel beside the rail); any number can be popped out into floating
    /// windows. Plan 077 Block A.
    /// </summary>
    public class UiToolRail : MonoBehaviour
    {
        /// <summary>Button width in canvas units. [H] our choice.</summary>
        public static float ButtonWidth = 44f;

        /// <summary>Button height in canvas units. [H] our choice.</summary>
        public static float ButtonHeight = 44f;

        /// <summary>Gap between rail buttons. [H] our choice.</summary>
        public static float ButtonSpacing = 4f;

        /// <summary>Width of the docked panel. [H] our choice.</summary>
        public static float DockedPanelWidth = 280f;

        /// <summary>Gap between the docked panel and the rail. [H] our choice.</summary>
        public static float DockedPanelGap = 4f;

        /// <summary>
        /// Distance of the rail's top edge below the screen's top edge, in canvas units. The rail
        /// and the docked panel hang from here so a tool opens downward into the clear upper
        /// right, above the flight readouts. [H] our choice (plan 077 Block D).
        /// </summary>
        public static float TopOffset = 150f;

        /// <summary>Gap between the rail and the screen's right edge, in canvas units. [H] our choice.</summary>
        public static float RightMargin = 8f;

        /// <summary>Tool refresh interval in seconds (5 Hz). [H] our choice.</summary>
        public static float ToolRefreshInterval = 0.2f;

        /// <summary>Height of a badge's mini bar in canvas units. [H] our choice.</summary>
        public static float BadgeBarHeight = 4f;

        /// <summary>Badge refresh interval in seconds (2 Hz). [H] our choice.</summary>
        public static float BadgeRefreshInterval = 0.5f;

        private readonly List<UiToolDefinition> _tools = new List<UiToolDefinition>();
        private readonly Dictionary<string, ToolSlot> _slots = new Dictionary<string, ToolSlot>();

        private RectTransform _railRoot;
        private RectTransform _dockedPanel;
        private TextMeshProUGUI _dockedTitle;
        private RectTransform _dockedContent;
        private string _dockedToolId;
        private readonly Dictionary<string, UiWindow> _poppedOut = new Dictionary<string, UiWindow>();

        private float _lastToolRefresh;
        private float _lastBadgeRefresh;

        /// <summary>True when a tool is docked (open in the rail's panel).</summary>
        public bool HasDocked => !string.IsNullOrEmpty(_dockedToolId);

        /// <summary>The id of the currently docked tool, or null.</summary>
        public string DockedToolId => _dockedToolId;

        /// <summary>Register a tool. Call before <see cref="Build"/>.</summary>
        public void Register(UiToolDefinition tool)
        {
            if (tool == null || string.IsNullOrEmpty(tool.Id)) return;
            _tools.Add(tool);
        }

        /// <summary>Build the rail UI. Call once after all tools are registered.</summary>
        public void Build(Transform parent)
        {
            var railGo = new GameObject("ToolRail");
            railGo.transform.SetParent(parent, false);
            _railRoot = railGo.AddComponent<RectTransform>();
            _railRoot.anchorMin = new Vector2(1f, 1f);
            _railRoot.anchorMax = new Vector2(1f, 1f);
            _railRoot.pivot = new Vector2(1f, 1f);
            _railRoot.anchoredPosition = new Vector2(-RightMargin, -TopOffset);

            // A panel strip behind the buttons: the gaps between them count as UI too, so a
            // click there never reaches the world (UiInput.PointerOverUi).
            var railBg = railGo.AddComponent<Image>();
            railBg.color = UiTheme.PanelBg;
            UiKit.Surface(railBg);

            var vlg = railGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = ButtonSpacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.padding = new RectOffset(2, 2, 4, 4);

            var csf = railGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (var tool in _tools)
            {
                var slot = CreateButton(railGo.transform, tool);
                _slots[tool.Id] = slot;
            }
        }

        /// <summary>Open a tool in the docked panel. If already docked, switches.</summary>
        public void OpenDocked(string toolId)
        {
            if (string.IsNullOrEmpty(toolId)) return;

            // If this tool is already docked, close it (toggle behaviour).
            if (_dockedToolId == toolId)
            {
                CloseDocked();
                return;
            }

            // If this tool is popped out, bring its window to front instead of docking a copy.
            if (_poppedOut.TryGetValue(toolId, out var existing) && existing != null && existing.IsAlive)
            {
                existing.Root.SetAsLastSibling();
                SetButtonLit(toolId, true);
                return;
            }

            // Switch: close the current docked tool first.
            if (!string.IsNullOrEmpty(_dockedToolId))
                CloseDocked();

            DockTool(toolId);
        }

        /// <summary>Close the docked tool if any.</summary>
        public void CloseDocked()
        {
            if (string.IsNullOrEmpty(_dockedToolId)) return;

            SetButtonLit(_dockedToolId, false);
            _dockedToolId = null;
            if (_dockedPanel != null)
                _dockedPanel.gameObject.SetActive(false);
            OnDockedToolChanged?.Invoke(null);
        }

        /// <summary>Pop the docked tool out into a floating window.</summary>
        public void PopOutDocked()
        {
            if (string.IsNullOrEmpty(_dockedToolId)) return;

            var toolId = _dockedToolId;
            var tool = FindTool(toolId);
            if (tool == null) return;

            // Pop out just left of the docked slot, top-aligned with it, so the next docked tool
            // stays visible (windows draw above the HUD). Screen pixels, origin bottom-left;
            // UiWindows staggers further windows below this one.
            var topLeft = DockedPanelTopLeftScreen();
            topLeft.x -= (DockedPanelWidth + DockedPanelGap) * UiWindows.Scale;

            // Close the docked panel but keep the button lit (the tool is still open, just popped out).
            _dockedToolId = null;
            if (_dockedPanel != null)
                _dockedPanel.gameObject.SetActive(false);
            OnDockedToolChanged?.Invoke(null);

            var win = UiWindows.Open(tool.Label, "tool_" + toolId, DockedPanelWidth, topLeft,
                maxPerKind: 1, pinnable: true, closable: true);
            if (win == null) return;

            win.SetPinned(true);
            _poppedOut[toolId] = win;
            tool.BuildContent?.Invoke(win.Content);
        }

        /// <summary>Call every frame from the hosting MonoBehaviour.</summary>
        public void Tick()
        {
            if (_tools.Count == 0) return;

            // Keep the docked panel positioned beside the rail each frame (layout may shift).
            if (_dockedPanel != null && _dockedPanel.gameObject.activeSelf)
                PositionDockedPanel();

            var now = Time.unscaledTime;

            // Badge refresh (2 Hz) — whether or not any tool is open.
            if (now - _lastBadgeRefresh >= BadgeRefreshInterval)
            {
                _lastBadgeRefresh = now;
                foreach (var tool in _tools)
                {
                    if (!_slots.TryGetValue(tool.Id, out var slot)) continue;
                    var badge = tool.GetBadge?.Invoke();
                    slot.BadgeLabel.text = badge ?? "";
                    var badgeColor = tool.GetBadgeColor?.Invoke();
                    slot.BadgeLabel.color = badgeColor ?? UiTheme.BadgeDefault;
                    var fill = tool.GetBadgeFill?.Invoke();
                    slot.BadgeBar.SetActive(fill.HasValue);
                    if (fill.HasValue)
                    {
                        slot.BadgeBarFill.anchorMax = new Vector2(Mathf.Clamp01(fill.Value), 1f);
                        slot.BadgeBarFillImage.color = badgeColor ?? UiTheme.Good;
                    }
                }
            }

            // Tool content refresh (5 Hz) — only for open tools.
            if (now - _lastToolRefresh >= ToolRefreshInterval)
            {
                _lastToolRefresh = now;

                // Docked tool.
                if (!string.IsNullOrEmpty(_dockedToolId) && _dockedContent != null)
                {
                    var tool = FindTool(_dockedToolId);
                    tool?.Refresh?.Invoke(_dockedContent);
                }

                // Popped-out tools.
                var deadKeys = new List<string>();
                foreach (var pair in _poppedOut)
                {
                    var win = pair.Value;
                    if (win == null || !win.IsAlive)
                    {
                        deadKeys.Add(pair.Key);
                        continue;
                    }
                    var tool = FindTool(pair.Key);
                    tool?.Refresh?.Invoke(win.Content);
                }

                // Clean up closed popped-out windows and un-light their buttons.
                foreach (var key in deadKeys)
                {
                    _poppedOut.Remove(key);
                    // If this tool is not also docked, un-light its button.
                    if (_dockedToolId != key)
                        SetButtonLit(key, false);
                }
            }
        }

        /// <summary>Screen rectangles occupied by the rail and any open panel (for UiAudit / harness).</summary>
        public Rect RailScreenRect
        {
            get
            {
                if (_railRoot == null) return Rect.zero;
                var corners = new Vector3[4];
                _railRoot.GetWorldCorners(corners);
                return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            }
        }

        /// <summary>Screen rectangle of the docked panel, or Rect.zero if none.</summary>
        public Rect DockedScreenRect
        {
            get
            {
                if (_dockedPanel == null || !_dockedPanel.gameObject.activeSelf) return Rect.zero;
                var corners = new Vector3[4];
                _dockedPanel.GetWorldCorners(corners);
                return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
            }
        }

        /// <summary>One line per rail button: id, lit, badge text (harness readout).</summary>
        public IEnumerable<string> DescribeButtons()
        {
            foreach (var tool in _tools)
            {
                if (!_slots.TryGetValue(tool.Id, out var slot)) continue;
                var lit = slot.Image.color == UiTheme.RailButtonLit;
                var corners = new Vector3[4];
                ((RectTransform)slot.Button.transform).GetWorldCorners(corners);
                var rect = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                var bar = slot.BadgeBar.activeSelf ? slot.BadgeBarFill.anchorMax.x.ToString("F2") : "-";
                var col = slot.BadgeLabel.color == UiTheme.BadgeRed ? "red"
                    : slot.BadgeLabel.color == UiTheme.BadgeAmber ? "amber" : "default";
                yield return $"{tool.Id} lit={lit} badge='{slot.BadgeLabel.text}' colour={col} bar={bar} rect={rect}";
            }
        }

        /// <summary>Screen rectangle of a rail button, or Rect.zero.</summary>
        public Rect ButtonScreenRect(string toolId)
        {
            if (!_slots.TryGetValue(toolId, out var slot)) return Rect.zero;
            return ScreenRect((RectTransform)slot.Button.transform);
        }

        /// <summary>Screen rectangle of the docked panel's pin or × button, or Rect.zero.</summary>
        public Rect DockedTitleButtonScreenRect(bool pin)
        {
            if (_dockedPanel == null || !_dockedPanel.gameObject.activeInHierarchy) return Rect.zero;
            var t = _dockedPanel.GetComponentsInChildren<Button>();
            foreach (var b in t)
                if (b.name == (pin ? "PinBtn" : "CloseBtn")) return ScreenRect((RectTransform)b.transform);
            return Rect.zero;
        }

        private static Rect ScreenRect(RectTransform r)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);
            return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y);
        }

        /// <summary>The docked panel's root (harness readouts), or null before the first dock.</summary>
        public RectTransform DockedPanelRoot => _dockedPanel;

        /// <summary>The live popped-out window for a tool, or null.</summary>
        public UiWindow PoppedOutWindow(string toolId)
        {
            return _poppedOut.TryGetValue(toolId, out var w) && w != null && w.IsAlive ? w : null;
        }

        /// <summary>Ids of currently popped-out tools.</summary>
        public IReadOnlyCollection<string> PoppedOutToolIds => _poppedOut.Keys;

        /// <summary>
        /// Called when the docked tool changes (open, switch, close). The argument is the new
        /// docked tool id, or null if no tool is docked. Used by persistence (plan 077 Block D).
        /// </summary>
        public Action<string?> OnDockedToolChanged;

        // ── Internals ─────────────────────────────────────────────

        private void DockTool(string toolId)
        {
            var tool = FindTool(toolId);
            if (tool == null) return;

            EnsureDockedPanel();
            _dockedToolId = toolId;
            _dockedTitle.text = tool.Label;

            // Active before building: TMP labels made under an inactive parent have no material yet,
            // and the kit bars set an outline on theirs, which then threw (re-opening a closed tool,
            // plan 077 review — the first open only worked because the panel was created active).
            _dockedPanel.gameObject.SetActive(true);

            // Clear old content and build new.
            ClearDockedContent();
            tool.BuildContent?.Invoke(_dockedContent);

            // Lay out now so the panel's rect is real this frame (an immediate pop-out reads it).
            LayoutRebuilder.ForceRebuildLayoutImmediate(_dockedPanel);
            SetButtonLit(toolId, true);
            OnDockedToolChanged?.Invoke(_dockedToolId);
        }

        private void EnsureDockedPanel()
        {
            if (_dockedPanel != null) return;

            var panelGo = new GameObject("DockedToolPanel");
            panelGo.transform.SetParent(_railRoot.parent, false);
            _dockedPanel = panelGo.AddComponent<RectTransform>();
            _dockedPanel.anchorMin = new Vector2(1f, 1f);
            _dockedPanel.anchorMax = new Vector2(1f, 1f);
            _dockedPanel.pivot = new Vector2(1f, 1f);

            var bg = panelGo.AddComponent<Image>();
            bg.color = UiTheme.PanelBgStrong;
            UiKit.Surface(bg);

            var vlg = panelGo.AddComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = panelGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Title bar with pin and close.
            var bar = UiWindow.TitleBar(panelGo.transform, "Tool", out _dockedTitle);

            // Pin (pop out) and close, the same title buttons part windows use.
            // U+2022 like UiWindow's pin: the default font has no arrow glyphs.
            UiWindow.TitleButton(bar, "PinBtn", "•").onClick.AddListener(PopOutDocked);
            UiWindow.TitleButton(bar, "CloseBtn", "×").onClick.AddListener(CloseDocked);

            // Content area.
            var contentGo = new GameObject("DockedContent");
            contentGo.transform.SetParent(panelGo.transform, false);
            _dockedContent = contentGo.AddComponent<RectTransform>();
            var contentLayout = contentGo.AddComponent<VerticalLayoutGroup>();
            var pad = (int)UiTheme.Pad2;
            contentLayout.padding = new RectOffset(pad, pad, pad, pad);
            contentLayout.spacing = UiTheme.Pad;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            PositionDockedPanel();
        }

        private void PositionDockedPanel()
        {
            if (_dockedPanel == null || _railRoot == null) return;
            // Place the docked panel to the left of the rail. All values in canvas units.
            // Both pivot on their top-right corner: the panel hangs one gap left of the rail, tops level.
            var railPos = _railRoot.anchoredPosition;
            _dockedPanel.anchoredPosition = new Vector2(
                railPos.x - _railRoot.rect.width - DockedPanelGap,
                railPos.y);
            _dockedPanel.sizeDelta = new Vector2(DockedPanelWidth, 0f);
        }

        private Vector2 DockedPanelTopLeftScreen()
        {
            if (_dockedPanel == null) return new Vector2(Screen.width * 0.5f, Screen.height * 0.75f);
            var corners = new Vector3[4];
            _dockedPanel.GetWorldCorners(corners);
            return new Vector2(corners[1].x, corners[1].y);
        }

        private void ClearDockedContent()
        {
            if (_dockedContent == null) return;
            // Detach, then destroy at end of frame: the old content leaves the layout at once and no
            // live reference to it is torn down mid-frame.
            for (var i = _dockedContent.childCount - 1; i >= 0; i--)
            {
                var child = _dockedContent.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                Destroy(child);
            }
        }

        private ToolSlot CreateButton(Transform parent, UiToolDefinition tool)
        {
            // Slot: the button with its badge underneath, so badges never overlap the next button.
            var slotGo = new GameObject("RailSlot_" + tool.Id);
            slotGo.transform.SetParent(parent, false);
            slotGo.AddComponent<RectTransform>();
            var slotVlg = slotGo.AddComponent<VerticalLayoutGroup>();
            slotVlg.spacing = 0f;
            slotVlg.childControlWidth = true;
            slotVlg.childControlHeight = true;
            slotVlg.childForceExpandWidth = false;
            slotVlg.childForceExpandHeight = false;

            var go = new GameObject("RailBtn_" + tool.Id);
            go.transform.SetParent(slotGo.transform, false);

            var img = go.AddComponent<Image>();
            UiKit.Round(img);
            img.color = UiTheme.ButtonIdle;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = ButtonWidth;
            le.minWidth = ButtonWidth;
            le.preferredHeight = ButtonHeight;
            le.minHeight = ButtonHeight;

            // Glyph + label column.
            var inner = new GameObject("Inner");
            inner.transform.SetParent(go.transform, false);
            var innerRect = inner.AddComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = Vector2.zero;
            innerRect.offsetMax = Vector2.zero;
            var innerVlg = inner.AddComponent<VerticalLayoutGroup>();
            innerVlg.spacing = 0f;
            innerVlg.childControlWidth = true;
            innerVlg.childControlHeight = true;
            innerVlg.childForceExpandWidth = true;
            innerVlg.childForceExpandHeight = true;
            innerVlg.padding = new RectOffset(2, 2, 2, 2);

            var glyph = UiKit.Label(inner.transform, "Glyph", tool.Glyph ?? "",
                UiTheme.FontTitle, UiTheme.Text, TextAlignmentOptions.Center);
            var label = UiKit.Label(inner.transform, "Label", tool.Label ?? "",
                UiTheme.FontTiny, UiTheme.Text, TextAlignmentOptions.Center);

            // Badge below the button.
            // Mini bar (hidden unless the tool supplies a fill).
            var barGo = new GameObject("BadgeBar");
            barGo.transform.SetParent(slotGo.transform, false);
            barGo.AddComponent<RectTransform>();
            var barImg = barGo.AddComponent<Image>();
            barImg.color = UiTheme.BarTrack;
            barImg.raycastTarget = false;
            var barLe = barGo.AddComponent<LayoutElement>();
            barLe.preferredWidth = ButtonWidth;
            barLe.preferredHeight = BadgeBarHeight;
            barLe.minHeight = BadgeBarHeight;
            var barFillGo = new GameObject("Fill");
            barFillGo.transform.SetParent(barGo.transform, false);
            var barFill = barFillGo.AddComponent<RectTransform>();
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = new Vector2(0f, 1f);
            barFill.offsetMin = Vector2.zero;
            barFill.offsetMax = Vector2.zero;
            var barFillImg = barFillGo.AddComponent<Image>();
            barFillImg.color = UiTheme.Good;
            barFillImg.raycastTarget = false;
            barGo.SetActive(false);

            var badge = UiKit.Label(slotGo.transform, "Badge", "",
                UiTheme.FontTiny, UiTheme.BadgeDefault, TextAlignmentOptions.Center);
            badge.enableWordWrapping = false;
            badge.overflowMode = TextOverflowModes.Ellipsis;
            var badgeLe = badge.gameObject.AddComponent<LayoutElement>();
            badgeLe.preferredWidth = ButtonWidth;
            badgeLe.minHeight = UiTheme.FontTiny + 2f;

            btn.onClick.AddListener(() => OpenDocked(tool.Id));

            return new ToolSlot
            {
                ToolId = tool.Id,
                Button = btn,
                Image = img,
                BadgeLabel = badge,
                BadgeBar = barGo,
                BadgeBarFill = barFill,
                BadgeBarFillImage = barFillImg,
            };
        }

        private void SetButtonLit(string toolId, bool lit)
        {
            if (!_slots.TryGetValue(toolId, out var slot)) return;
            slot.Image.color = lit ? UiTheme.RailButtonLit : UiTheme.ButtonIdle;
        }

        private UiToolDefinition FindTool(string toolId)
        {
            foreach (var t in _tools)
                if (t.Id == toolId) return t;
            return null;
        }

        private class ToolSlot
        {
            public string ToolId;
            public Button Button;
            public Image Image;
            public TextMeshProUGUI BadgeLabel;
            public GameObject BadgeBar;
            public RectTransform BadgeBarFill;
            public Image BadgeBarFillImage;
        }
    }
}
