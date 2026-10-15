// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's part catalogue (plan 274), in the kit's style: a search field, the category buttons in the shared fixed order
/// (<see cref="PartCatalogueQuery"/>, the same rules the Unity head's panel runs) and the parts of the chosen category (or of the search) sorted by display name.
/// A click on a part asks the editor to pick it; a click on the panel's empty space is a drop of the part in hand (it deletes it). It lists and asks: placing is not its business.
/// </summary>
public sealed partial class CataloguePanel : Control
{
    private readonly IReadOnlyList<PartDefinition> _parts;
    private readonly Func<PartDefinition, string> _displayName;
    private readonly Dictionary<string, Button> _categoryButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _partButtons = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _categories = Array.Empty<string>();
    private string _category = "";
    private string _search = "";
    private VBoxContainer? _list;
    private LineEdit? _searchField;
    private Label? _count;
    private PanelContainer? _panel;

    /// <param name="parts">The parts to list (the catalogue's listed parts).</param>
    /// <param name="displayName">A part's display name (the localisation is the head's).</param>
    public CataloguePanel(IReadOnlyList<PartDefinition> parts, Func<PartDefinition, string> displayName)
    {
        _parts = parts;
        _displayName = displayName;
    }

    /// <summary>Raised with the part a click picked.</summary>
    public event Action<PartDefinition>? PartPicked;

    /// <summary>Raised when a click landed on the panel's empty space (a drop of the part in hand).</summary>
    public event Action? BackgroundPressed;

    /// <summary>A click on the panel's empty space (what a drop of the part in hand is); the harness presses it.</summary>
    public void PressBackground() => BackgroundPressed?.Invoke();

    /// <summary>The category shown now.</summary>
    public string Category => _category;

    /// <summary>The search text now.</summary>
    public string SearchText => _search;

    /// <summary>The categories that have parts, in the shared order (the buttons).</summary>
    public IReadOnlyList<string> Categories => _categories;

    /// <summary>The names of the parts listed now, in order.</summary>
    public IReadOnlyList<string> ListedPartNames => _partButtons.Keys.ToList();

    /// <summary>The search field (the editor stops its keys while it has the keyboard).</summary>
    public LineEdit? SearchField => _searchField;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text("Parts", UiTheme.FontHeading));
        _searchField = new LineEdit { PlaceholderText = "Search", ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _searchField.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        _searchField.TextChanged += text =>
        {
            _search = text;
            Rebuild();
        };
        column.AddChild(_searchField);

        _categories = PartCatalogueQuery.CategoriesWithParts(_parts);
        var bar = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bar.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        bar.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var category in _categories)
        {
            var name = category;
            var button = new Button { Text = name, FocusMode = FocusModeEnum.None, Name = "Category_" + name };
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton));
            button.Pressed += () => SelectCategory(name);
            _categoryButtons[name] = button;
            bar.AddChild(button);
        }
        column.AddChild(bar);
        column.AddChild(UiKit.HorizontalDivider());

        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.4f));
        var scroll = UiKit.Scroll(_list);
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(scroll);
        _count = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_count);

        _panel = UiKit.Panel(column, active: true);
        _panel.Name = "CataloguePanel";
        _panel.MouseFilter = MouseFilterEnum.Stop;
        _panel.SetAnchorsPreset(LayoutPreset.LeftWide);
        _panel.OffsetLeft = UiTheme.Px(UiTheme.Margin);
        _panel.OffsetRight = UiTheme.Px(UiTheme.Margin + UiTheme.EditorCatalogueWidth);
        _panel.OffsetTop = UiTheme.Px(UiTheme.EditorCatalogueTop);
        _panel.OffsetBottom = -UiTheme.Px(UiTheme.Margin);
        _panel.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                BackgroundPressed?.Invoke();
        };
        AddChild(_panel);

        SelectCategory(_categories.Count > 0 ? _categories[0] : "");
    }

    /// <summary>True when a viewport point is over the panel.</summary>
    public bool ContainsPoint(Vector2 point) => _panel is not null && _panel.GetGlobalRect().HasPoint(point);

    /// <summary>The right edge of the panel in viewport pixels (the editor camera could centre the craft in what is left).</summary>
    public double RightEdge => _panel?.GetGlobalRect().End.X ?? 0.0;

    /// <summary>Shows a category's parts (clears the search).</summary>
    public void SelectCategory(string category)
    {
        _category = category;
        _search = "";
        if (_searchField is not null)
            _searchField.Text = "";
        Rebuild();
    }

    /// <summary>Sets the search text (what typing in the field does).</summary>
    public void SetSearch(string text)
    {
        _search = text;
        if (_searchField is not null)
            _searchField.Text = text;
        Rebuild();
    }

    /// <summary>The button of a part in the list shown now (the harness presses it), or null when it is not listed.</summary>
    public Button? ButtonFor(string partName) => _partButtons.GetValueOrDefault(partName);

    /// <summary>Picks a part by name through its button, as a click does. False when it is not in the list shown now.</summary>
    public bool Pick(string partName)
    {
        if (ButtonFor(partName) is not { } button)
            return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    private void Rebuild()
    {
        if (_list is null)
            return;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }
        _partButtons.Clear();
        foreach (var (name, button) in _categoryButtons)
            UiKit.SetButtonLook(button, name == _category && string.IsNullOrWhiteSpace(_search) ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);

        var shown = string.IsNullOrWhiteSpace(_search)
            ? PartCatalogueQuery.Filter(_parts, _displayName, null, _category)
            : PartCatalogueQuery.Filter(_parts, _displayName, _search);
        foreach (var part in shown)
        {
            var button = new Button
            {
                Name = part.Name,
                Text = _displayName(part),
                Alignment = HorizontalAlignment.Left,
                ClipText = true,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.EditorRowHeight)),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                TooltipText = part.Name,
            };
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
            var picked = part;
            button.Pressed += () => PartPicked?.Invoke(picked);
            _partButtons[part.Name] = button;
            _list.AddChild(button);
        }
        if (_count is not null)
            _count.Text = $"{shown.Count} part{(shown.Count == 1 ? "" : "s")}" + (string.IsNullOrWhiteSpace(_search) ? " in " + _category : " matching");
    }
}
