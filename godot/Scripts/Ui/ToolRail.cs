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
        new(MessagesId, "#PERI_tool_messages", ToolIcons.Message, "#PERI_tool_messages_tip", true),
    };

    private readonly Dictionary<string, (Button Button, TextureRect Icon)> _buttons = new();
    private (PanelContainer Badge, Label Label)? _messageBadge;

    /// <summary>Plan 1797: the buttons, top to bottom in the order they were added (stock tools, then the contracts tool, then the extras).</summary>
    private readonly List<Button> _order = new();

    /// <summary>
    /// Plan 1797: the holder of the rail's columns; one column until the window is too short for the buttons (then they wrap, as the original game's app launcher does).
    /// Plan 2068: a horizontal rail holds its rows instead (the holder is a column of rows).
    /// </summary>
    private readonly BoxContainer _columns;

    private readonly bool _horizontal;
    private readonly Action<string> _onPressed;
    private readonly List<BoxContainer> _columnBoxes = new();
    private int _builtColumns;
    private int _builtCount;
    private float _builtScale = 1f;

    /// <summary>Plan 1797: the height the rail was last fitted to (null before the first fit); a tool added later is fitted to it again.</summary>
    private float? _availableHeight;

    /// <summary>Plan 2068: the width a horizontal rail was last fitted to (null before the first fit).</summary>
    private float? _availableWidth;

    /// <summary>Plan 2068: true for a horizontal rail (a row of buttons that wraps into more rows when the width is short).</summary>
    public bool Horizontal => _horizontal;

    /// <summary>Plan 1797: set when the buttons themselves changed (added or removed), so the columns are rebuilt even if the count is the same.</summary>
    private bool _layoutStale;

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

    /// <summary>
    /// Builds the rail; <paramref name="onPressed"/> gets the id of a tool when its button is clicked (a disabled one never fires). <paramref name="stock"/>
    /// false builds it without the flight's tools: the space centre's and the editor's rails hold only the tools added with <see cref="AddExtra"/> and the
    /// mods' buttons (plan 2015).
    /// </summary>
    public ToolRail(Action<string> onPressed, bool contracts = false, bool stock = true, bool horizontal = false)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _onPressed = onPressed;
        _horizontal = horizontal;
        _columns = horizontal
            ? new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore }
            : new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var tool in stock ? Tools : Array.Empty<Tool>())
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
    public Button AddExtra(string id, string label, Texture2D? icon, string tooltip, string? beforeId = null)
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
        _layoutStale = true;
        Refit();
        return button;
    }

    /// <summary>Plan 2015: takes a button added with <see cref="AddExtra"/> out of the rail (its layout follows); a tool the rail does not hold is ignored.</summary>
    public void RemoveExtra(string id)
    {
        if (!_buttons.TryGetValue(id, out var entry))
            return;
        _order.Remove(entry.Button);
        _buttons.Remove(id);
        entry.Button.GetParent()?.RemoveChild(entry.Button);
        entry.Button.QueueFree();
        _layoutStale = true;
        Refit();
    }

    /// <summary>Plan 1797: fits the rail again to the space it was last fitted to (a button was added or removed); before any fit it stays one column or row.</summary>
    private void Refit()
    {
        if (_horizontal)
        {
            if (_availableWidth is { } width)
                FitToWidth(width);
            else
                Relayout(1, 1f);
            return;
        }
        if (_availableHeight is { } height)
            FitTo(height);
        else
            Relayout(1, 1f);
    }

    /// <summary>
    /// Plan 2068: fits a horizontal rail into <paramref name="availableWidth"/> pixels. The buttons keep their full size and fill each row from the left; when they do
    /// not all fit, they wrap into more rows (the rows are as even as the count allows). A call that changes nothing does nothing.
    /// </summary>
    public void FitToWidth(float availableWidth)
    {
        _availableWidth = availableWidth;
        var count = _order.Count;
        if (count == 0)
            return;
        var gap = UiTheme.PxI(UiTheme.Gap * 0.5f);
        // The pill's own horizontal margins are a PanelPadding at each end (UiKit.PillPanel).
        var content = availableWidth - 2f * UiTheme.Px(UiTheme.PanelPadding);
        var perRow = Mathf.Max(1, Mathf.FloorToInt((content + gap) / (UiTheme.Px(UiTheme.RailButtonWidth) + gap)));
        Relayout(Mathf.CeilToInt(count / (float)perRow), 1f);
    }

    /// <summary>
    /// Plan 1797: fits the buttons into <paramref name="availableHeight"/> pixels (from the top of the rail to the lowest point it may reach). The buttons keep their
    /// width and shrink in height to <see cref="MinButtonScale"/> of their full height; when they still do not fit, they wrap into more columns, top to bottom in each.
    /// The flight's layout calls it whenever the window changes; a call that changes nothing does nothing.
    /// </summary>
    public void FitTo(float availableHeight)
    {
        _availableHeight = availableHeight;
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
        if (columns == _builtColumns && count == _builtCount && !_layoutStale && Mathf.Abs(scale - _builtScale) < 0.001f)
            return;
        var buttonSize = new Vector2(UiTheme.Px(UiTheme.RailButtonWidth), UiTheme.Px(FullButtonHeight * scale));
        foreach (var button in _order)
            button.CustomMinimumSize = buttonSize;
        if (_layoutStale || columns != _builtColumns || count != _builtCount)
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
                // Plan 2068: a horizontal rail's boxes are rows (buttons side by side), a vertical rail's are columns.
                BoxContainer box = _horizontal ? new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore } : new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
                _columns.AddChild(box);
                _columnBoxes.Add(box);
                for (var r = c * rows; r < Math.Min(count, (c + 1) * rows); r++)
                    box.AddChild(_order[r]);
            }
            _builtColumns = columns;
            _builtCount = count;
            _layoutStale = false;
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

    /// <summary>Plan 2030: whether the rail lists a button with this id (<see cref="ButtonFor"/> throws for an id the rail does not list, such as a switched-off mod's tool).</summary>
    public bool HasButton(string id) => _buttons.ContainsKey(id);

    /// <summary>Plan 364: the unread count on the messages button (the badge is hidden at 0).</summary>
    public void SetMessageBadge(int unread)
    {
        if (_messageBadge is { } badge)
            UiKit.SetBadge(badge, unread);
    }

    /// <summary>Plan 364: the messages button's badge text, or null while it is hidden (the harness reads it).</summary>
    public string? MessageBadgeText => _messageBadge is { } badge && badge.Badge.Visible ? badge.Label.Text : null;

    private readonly List<(Periapsis.Sim.World.ExternalToolbarButton Model, Button Button)> _external = new();

    /// <summary>Plan 1619: the mod toolbar buttons shown under the tools, in their order (the harness reads and presses them).</summary>
    public IReadOnlyList<(Periapsis.Sim.World.ExternalToolbarButton Model, Button Button)> ExternalButtons => _external;

    private Rect2[] _reportedRects = Array.Empty<Rect2>();

    /// <summary>
    /// Plan 2033: gives the provider where each mod button is drawn on the screen (top-down pixels), so a mod that places its window by its button
    /// (<c>GetAnchorUL</c>/<c>GetAnchorUR</c>) gets the rail's real position. Sent only when a button moved or was added.
    /// </summary>
    public void ReportExternalRects()
    {
        if (_external.Count == 0 || Periapsis.Sim.World.ExternalModules.Provider is not Periapsis.ModHost.Native.NativeModuleProvider provider)
            return;
        var rects = new Rect2[_external.Count];
        var changed = _reportedRects.Length != rects.Length;
        for (var i = 0; i < rects.Length; i++)
        {
            rects[i] = _external[i].Button.GetGlobalRect();
            if (!changed && rects[i] != _reportedRects[i])
                changed = true;
        }
        if (!changed)
            return;
        _reportedRects = rects;
        var sent = new List<(string Key, float X, float Y, float W, float H)>(rects.Length);
        for (var i = 0; i < rects.Length; i++)
            sent.Add((_external[i].Model.Key, (float)rects[i].Position.X, (float)rects[i].Position.Y, (float)rects[i].Size.X, (float)rects[i].Size.Y));
        provider.SetToolbarButtonRects(sent);
    }

    /// <summary>
    /// Plan 1619: shows a provider's toolbar buttons (a mod's stock-toolbar button, the native mod layer) below the tools, each with the mod's own picture and
    /// lit while on; <paramref name="onPressed"/> gets a button's key. Rebuilt when the list changes (a button added or removed, or a picture changed); only the
    /// look changes when only a state did.
    /// </summary>
    public void SetExternalButtons(IReadOnlyList<Periapsis.Sim.World.ExternalToolbarButton> listed, Action<string> onPressed, Action<string, bool>? onHover = null)
    {
        // Plan 2053: a button the data lists as hidden (ExternalToolbarRail.Hidden) is not drawn; the provider still holds it.
        var buttons = Periapsis.Sim.World.ExternalToolbarRail.Shown(listed);
        var same = buttons.Count == _external.Count;
        for (var i = 0; same && i < buttons.Count; i++)
            same = buttons[i].Key == _external[i].Model.Key && buttons[i].TextureName == _external[i].Model.TextureName && buttons[i].Title == _external[i].Model.Title;
        if (!same)
        {
            // Plan 1797: the mod buttons are in the rail's layout (_order) like the tools, so a removed one leaves it too.
            foreach (var (_, old) in _external)
            {
                _order.Remove(old);
                old.GetParent()?.RemoveChild(old);
                old.QueueFree();
            }
            _external.Clear();
            foreach (var model in buttons)
            {
                // Plan 2067: the tooltip is the mod's name (the provider's Title); a type name is never shown.
                var owner = model.Owner;
                var label = string.IsNullOrWhiteSpace(model.Title) ? owner[(owner.LastIndexOf('.') + 1)..] : model.Title;
                // Plan 2045: a mod button whose mod named no picture (or a picture the head does not hold) gets the generic glyph, not an empty pill;
                // its tooltip is the owner's label either way. A named picture that holds no visible pixels is drawn as published and fails the
                // rail-picture check (EditorCheck.ModScenes), so it is found rather than hidden.
                var (button, icon) = UiKit.RailButton(ExternalGuiLayer.ToolbarTexture(model.TextureName) ?? GenericModGlyph(), "", label);
                button.Name = "mod:" + model.Key;
                var key = model.Key;
                button.Pressed += () => onPressed(key);
                if (onHover is not null) // plan 1620: the mod's hover callbacks
                {
                    button.MouseEntered += () => onHover(key, true);
                    button.MouseExited += () => onHover(key, false);
                }
                icon.Modulate = Colors.White; // the mod's own colours
                _order.Add(button);
                _external.Add((model, button));
            }
            _layoutStale = true;
            Refit();
        }
        for (var i = 0; i < buttons.Count; i++)
        {
            _external[i] = (buttons[i], _external[i].Button);
            UiKit.SetButtonLook(_external[i].Button, buttons[i].On ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        }
    }

    private static ImageTexture? _genericModGlyph;

    /// <summary>
    /// Plan 2045: the picture of a mod button that gave none the head can show: a plain ring, drawn once (the same on every rail). The button's tooltip
    /// names the mod.
    /// </summary>
    private static ImageTexture GenericModGlyph()
    {
        if (_genericModGlyph is not null)
            return _genericModGlyph;
        const int size = 38;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var colour = new Color(0.78f, 0.84f, 0.88f);
        var centre = (size - 1) / 2.0;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var d = Math.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                if (d is > 11.0 and < 15.0)
                    image.SetPixel(x, y, colour);
            }
        _genericModGlyph = ImageTexture.CreateFromImage(image);
        return _genericModGlyph;
    }

    /// <summary>Lights the tool's button while its panel is open.</summary>
    public void SetOpen(string id, bool open)
    {
        // Plan 2044: a tool with no rail button (the small scan map) has nothing to light.
        if (_buttons.TryGetValue(id, out var button))
            UiKit.SetButtonLook(button.Button, open ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }
}
