// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The tool rail (plan 267): a vertical pill of icon-over-label buttons. Resources opens its panel, (plan 270) Manoeuvre opens the manoeuvre panel, (plan 285) Crew the crew panel and
/// (plan 286) Transfer, Docking and Vessels theirs.
/// </summary>
public sealed partial class ToolRail : VBoxContainer
{
    /// <summary>The id of the resources tool.</summary>
    public const string ResourcesId = "resources";

    /// <summary>The id of the manoeuvre tool (plan 270).</summary>
    public const string ManoeuvreId = "manoeuvre";

    /// <summary>The id of the crew tool (plan 285).</summary>
    public const string CrewId = "crew";

    /// <summary>The id of the transfer tool (plan 286).</summary>
    public const string TransferId = "transfer";

    /// <summary>The id of the vessels tool (plan 286).</summary>
    public const string VesselsId = "vessels";

    /// <summary>The id of the overlays tool (plan 689): the map's overlay switches, one registration each.</summary>
    public const string OverlaysId = "overlays";

    /// <summary>The id of the scan map tool (plan 1404).</summary>
    public const string ScanMapId = "scanmap";

    /// <summary>The id of the small scan map tool (plan 1443).</summary>
    public const string ScanSmallMapId = "scansmallmap";

    /// <summary>The id of the scan instruments tool (plan 1416).</summary>
    public const string ScanInstrumentsId = "scaninstruments";

    /// <summary>The id of the messages tool (plan 364).</summary>
    public const string MessagesId = "messages";

    // Plan 1808 pass A: the alarm clock is no longer a stock tool. A mod's tool is added with AddExtra, after the stock tools (see Hud).

    /// <summary>Plan 422: the contract tracker's tool; present only in a career game (<see cref="ToolRail"/>'s <c>contracts</c> argument), so <see cref="ToolIds"/> does not list it.</summary>
    public const string ContractsId = "contracts";

    private const string ContractsTooltipKey = "#PERI_tool_contracts_tip";

    // Plan 1466: a tool holds the keys of its texts; they are read when the rail is built, in the active language.
    private readonly record struct Tool(string Id, string LabelKey, string Icon, string TooltipKey, bool Enabled)
    {
        public string Label => Txt.Get(LabelKey);

        public string Tooltip => Txt.Get(TooltipKey);
    }

    private static readonly Tool[] Tools =
    {
        new(ResourcesId, "#PERI_tool_resources", ToolIcons.Resources, "#PERI_tool_resources_tip", true),
        new(ManoeuvreId, "#PERI_tool_manoeuvre", ToolIcons.Manoeuvre, "#PERI_tool_manoeuvre_tip", true),
        new(TransferId, "#PERI_tool_transfer", ToolIcons.Transfer, "#PERI_tool_transfer_tip", true),
        new(CrewId, "#PERI_tool_crew", ToolIcons.Crew, "#PERI_tool_crew_tip", true),
        new(VesselsId, "#PERI_tool_vessels", ToolIcons.Vessels, "#PERI_tool_vessels_tip", true),
        new(OverlaysId, "#PERI_tool_overlays", ToolIcons.Overlays, "#PERI_tool_overlays_tip", true),
        new(ScanMapId, "#PERI_tool_scan_map", ToolIcons.ScanMap, "#PERI_tool_scan_map_tip", true),
        new(ScanSmallMapId, "#PERI_tool_mini_map", ToolIcons.ScanSmallMap, "#PERI_tool_mini_map_tip", true),
        new(ScanInstrumentsId, "#PERI_tool_scan_data", ToolIcons.ScanInstruments, "#PERI_tool_scan_data_tip", true),
        new(MessagesId, "#PERI_tool_messages", ToolIcons.Message, "#PERI_tool_messages_tip", true),
    };

    private readonly Dictionary<string, (Button Button, TextureRect Icon)> _buttons = new();
    private (PanelContainer Badge, Label Label)? _messageBadge;

    /// <summary>Plan 1797: the buttons, top to bottom in the order they were added (stock tools, then the contracts tool, then the extras).</summary>
    private readonly List<Button> _order = new();

    /// <summary>Plan 1797: the holder of the rail's columns; one column until the window is too short for the buttons (then they wrap, as the original game's app launcher does).</summary>
    private readonly HBoxContainer _columns = new() { MouseFilter = MouseFilterEnum.Ignore };

    private readonly Action<string> _onPressed;
    private readonly List<VBoxContainer> _columnBoxes = new();
    private int _builtColumns;
    private int _builtCount;
    private float _builtScale = 1f;

    /// <summary>Plan 1797: a button's height is scaled down to this share of its full height before the rail wraps into a second column.</summary>
    public const float MinButtonScale = 0.8f;

    /// <summary>Plan 1797: the buttons' full height in unscaled units.</summary>
    public const float FullButtonHeight = UiTheme.RailButtonHeight;

    /// <summary>The number of columns the buttons are in now (1 unless the window is too short for them, plan 1797).</summary>
    public int ColumnCount => _columnBoxes.Count;

    /// <summary>The height of each button now, in pixels (the scale that fits the window, plan 1797).</summary>
    public float ButtonHeight => _order.Count == 0 ? 0f : (float)_order[0].CustomMinimumSize.Y;

    /// <summary>Every button of the rail, in the order they were added (the harness checks each one is on the screen).</summary>
    public IEnumerable<Button> Buttons => _order;

    /// <summary>Builds the rail; <paramref name="onPressed"/> gets the id of a tool when its button is clicked (a disabled one never fires).</summary>
    public ToolRail(Action<string> onPressed, bool contracts = false)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _onPressed = onPressed;
        foreach (var tool in Tools)
        {
            var (button, icon) = UiKit.RailButton(ToolIcons.Get(tool.Icon), tool.Label, tool.Tooltip);
            button.Name = tool.Id;
            var id = tool.Id;
            button.Pressed += () => onPressed(id);
            UiKit.SetButtonLook(button, tool.Enabled ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Disabled);
            icon.Modulate = tool.Enabled ? UiTheme.IconTint : UiTheme.TextDisabled;
            _buttons[tool.Id] = (button, icon);
            _order.Add(button);
            if (tool.Id == MessagesId)
                _messageBadge = UiKit.AttachBadge(button);
        }
        if (contracts)
        {
            var (button, icon) = UiKit.RailButton(ToolIcons.Get(ToolIcons.Contract), Txt.Get("#PERI_tool_contracts"), Txt.Get(ContractsTooltipKey));
            button.Name = ContractsId;
            button.Pressed += () => onPressed(ContractsId);
            UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
            icon.Modulate = UiTheme.IconTint;
            _buttons[ContractsId] = (button, icon);
            _order.Add(button);
        }
        _columns.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        // Plan 327: the rail is a column of square buttons; the full pill radius made a fat capsule, so it takes the same corner radius as the other panels.
        AddChild(UiKit.PillPanel(_columns, UiTheme.CornerRadius));
        Relayout(1, 1f);
    }

    /// <summary>
    /// Plan 1797: a tool added after the stock set (a mod's button) goes at the end of the rail, under the same press handler. Plan 1808 pass B: with
    /// <paramref name="beforeId"/> it goes in front of that tool's button instead (the stock tool's name), so a mod keeps its place among the stock buttons.
    /// </summary>
    public void AddExtra(string id, string label, Texture2D? icon, string tooltip, string? beforeId = null)
    {
        var (button, glyph) = UiKit.RailButton(icon, label, tooltip);
        button.Name = id;
        button.Pressed += () => _onPressed(id);
        UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
        glyph.Modulate = UiTheme.IconTint;
        _buttons[id] = (button, glyph);
        // The rail's order is its list; Relayout puts the buttons into columns from it. An anchor the rail does not hold means the end of the rail.
        var at = beforeId is null ? -1 : _order.FindIndex(b => b.Name == beforeId);
        if (at < 0)
            _order.Add(button);
        else
            _order.Insert(at, button);
        Relayout(_builtColumns, _builtScale);
    }

    /// <summary>
    /// Plan 1797: fits the buttons into <paramref name="availableHeight"/> pixels (from the top of the rail to the lowest point it may reach). The buttons keep their
    /// width and shrink in height to <see cref="MinButtonScale"/> of their full height; when they still do not fit, they wrap into more columns, top to bottom in each.
    /// The flight's layout calls it whenever the window changes; a call that changes nothing does nothing.
    /// </summary>
    public void FitTo(float availableHeight)
    {
        var count = _order.Count;
        if (count == 0)
            return;
        var gap = UiTheme.PxI(UiTheme.Gap * 0.5f);
        // The pill's own vertical margins (PillPanel) are a Gap at each end.
        var content = availableHeight - 2f * UiTheme.Px(UiTheme.Gap);
        var full = UiTheme.Px(FullButtonHeight);
        var fitScale = (((content + gap) / count) - gap) / full;
        if (fitScale >= MinButtonScale)
        {
            Relayout(1, Mathf.Min(1f, fitScale));
            return;
        }
        var minHeight = UiTheme.Px(FullButtonHeight * MinButtonScale);
        var rows = Mathf.Max(1, Mathf.FloorToInt((content + gap) / (minHeight + gap)));
        Relayout(Mathf.CeilToInt(count / (float)rows), MinButtonScale);
    }

    /// <summary>Puts the buttons into <paramref name="columns"/> columns at <paramref name="scale"/> of their full height, column-major (the first column holds the first buttons).</summary>
    private void Relayout(int columns, float scale)
    {
        columns = Mathf.Max(1, columns);
        var count = _order.Count;
        if (columns == _builtColumns && count == _builtCount && Mathf.Abs(scale - _builtScale) < 0.001f)
            return;
        var buttonSize = new Vector2(UiTheme.Px(UiTheme.RailButtonWidth), UiTheme.Px(FullButtonHeight * scale));
        foreach (var button in _order)
            button.CustomMinimumSize = buttonSize;
        if (columns != _builtColumns || count != _builtCount)
        {
            foreach (var button in _order)
                button.GetParent()?.RemoveChild(button);
            foreach (var box in _columnBoxes)
            {
                _columns.RemoveChild(box);
                box.QueueFree();
            }
            _columnBoxes.Clear();
            var rows = Mathf.CeilToInt(count / (float)columns);
            for (var c = 0; c < columns; c++)
            {
                var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
                _columns.AddChild(box);
                _columnBoxes.Add(box);
                for (var r = c * rows; r < Math.Min(count, (c + 1) * rows); r++)
                    box.AddChild(_order[r]);
            }
            _builtColumns = columns;
            _builtCount = count;
        }
        _builtScale = scale;
        // A Control keeps its last size when its minimum shrinks, so the rail is reset to its new minimum (the layout places it by its size).
        ResetSize();
    }

    /// <summary>The ids of the tools, top to bottom.</summary>
    public static IEnumerable<string> ToolIds()
    {
        foreach (var tool in Tools)
            yield return tool.Id;
    }

    /// <summary>The tooltip of a tool.</summary>
    public static string TooltipOf(string id)
    {
        foreach (var tool in Tools)
        {
            if (tool.Id == id)
                return tool.Tooltip;
        }
        return "";
    }

    /// <summary>The button of a tool (the harness reads its state and presses it).</summary>
    public Button ButtonFor(string id) => _buttons[id].Button;

    /// <summary>Plan 364: the unread count on the messages button (the badge is hidden at 0).</summary>
    public void SetMessageBadge(int unread)
    {
        if (_messageBadge is { } badge)
            UiKit.SetBadge(badge, unread);
    }

    /// <summary>Plan 364: the messages button's badge text, or null while it is hidden (the harness reads it).</summary>
    public string? MessageBadgeText => _messageBadge is { } badge && badge.Badge.Visible ? badge.Label.Text : null;

    /// <summary>Lights the tool's button while its panel is open.</summary>
    public void SetOpen(string id, bool open) =>
        UiKit.SetButtonLook(_buttons[id].Button, open ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
}
