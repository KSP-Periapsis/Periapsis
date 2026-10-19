// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's part catalogue (plan 274, regridded in plan 317), in the kit's style: a vertical bar of category icons on the left (the install's glyphs, in the shared
/// fixed order of <see cref="PartCatalogueQuery"/>, the same rules the Unity head's panel runs), and beside it a search field and a grid of tiles, each a rendered picture of the part
/// (<see cref="PartPreviewRenderer"/>) over its display name, of the chosen category (or of the search) sorted by display name.
/// A click on a tile asks the editor to pick the part; a click on the panel's empty space is a drop of the part in hand (it deletes it). It lists and asks: placing is not its business.
/// </summary>
public sealed partial class CataloguePanel : Control
{
    private readonly IReadOnlyList<PartDefinition> _parts;
    private readonly Func<PartDefinition, string> _displayName;
    private readonly PartPreviewRenderer? _previews;
    private readonly CategoryGlyphs? _glyphs;
    private readonly Dictionary<string, (Button Button, TextureRect Icon)> _iconButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _partButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextureRect> _tilePictures = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _categories = Array.Empty<string>();
    private string _category = "";
    private string _search = "";
    private GridContainer? _grid;
    private LineEdit? _searchField;
    private Label? _count;
    private PanelContainer? _panel;

    /// <param name="parts">The parts to list (the catalogue's listed parts).</param>
    /// <param name="displayName">A part's display name (the localisation is the head's).</param>
    /// <param name="previews">Renders the tiles' pictures (null: the tiles show no picture).</param>
    /// <param name="glyphs">The category glyphs of the icon bar (null: the bar shows each category's initial).</param>
    public CataloguePanel(IReadOnlyList<PartDefinition> parts, Func<PartDefinition, string> displayName, PartPreviewRenderer? previews = null, CategoryGlyphs? glyphs = null)
    {
        _parts = parts;
        _displayName = displayName;
        _previews = previews;
        _glyphs = glyphs;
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

    /// <summary>The categories that have parts, in the shared order (the icon bar).</summary>
    public IReadOnlyList<string> Categories => _categories;

    /// <summary>The names of the parts listed now, in order.</summary>
    public IReadOnlyList<string> ListedPartNames => _partButtons.Keys.ToList();

    /// <summary>The search field (the editor stops its keys while it has the keyboard).</summary>
    public LineEdit? SearchField => _searchField;

    private ScrollContainer? _iconScroll;

    /// <summary>Plan 397: scrolls the icon bar until the category's button is inside it, so a click at the button's place lands on it (the bar scrolls when the screen is too short for every category).</summary>
    public void ScrollCategoryIntoView(string category)
    {
        if (_iconScroll is { } scroll && CategoryButton(category) is { } button)
            scroll.EnsureControlVisible(button);
    }

    /// <summary>The icon-bar button of a category (the harness clicks it), or null.</summary>
    public Button? CategoryButton(string category) => _iconButtons.TryGetValue(category, out var entry) ? entry.Button : null;

    /// <summary>True when the category's icon-bar button shows an install glyph (not the initial).</summary>
    public bool CategoryHasGlyph(string category) => _iconButtons.TryGetValue(category, out var entry) && entry.Icon.Texture is not null;

    /// <summary>The picture a part's tile shows now (null while the tile has none yet, or when the part is not listed).</summary>
    public Texture2D? TilePicture(string partName) => _tilePictures.TryGetValue(partName, out var rect) ? rect.Texture : null;

    /// <summary>The columns of the tile grid.</summary>
    public int TileColumns => _grid?.Columns ?? 0;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (_previews is not null)
            _previews.Ready += OnPreviewReady;

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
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
        column.AddChild(UiKit.HorizontalDivider());

        _grid = new GridContainer { Columns = UiTheme.EditorTileColumns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        var scroll = UiKit.Scroll(_grid);
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(scroll);
        _count = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_count);

        // The category icon bar on the left of everything else.
        _categories = PartCatalogueQuery.CategoriesWithParts(_parts);
        var iconBar = new VBoxContainer();
        iconBar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var category in _categories)
            iconBar.AddChild(BuildIconButton(category));
        var iconScroll = UiKit.Scroll(iconBar);
        _iconScroll = iconScroll;
        iconScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        iconScroll.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorIconButton) + UiTheme.Px(8), 0);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        row.AddChild(iconScroll);
        row.AddChild(new VSeparator());
        row.AddChild(column);

        _panel = UiKit.Panel(row, active: true);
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

    public override void _ExitTree()
    {
        if (_previews is not null)
            _previews.Ready -= OnPreviewReady;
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

    /// <summary>The tile of a part in the grid shown now (the harness presses it), or null when it is not listed.</summary>
    public Button? ButtonFor(string partName) => _partButtons.GetValueOrDefault(partName);

    /// <summary>Picks a part by name through its tile, as a click does. False when it is not in the grid shown now.</summary>
    public bool Pick(string partName)
    {
        if (ButtonFor(partName) is not { } button)
            return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    private Button BuildIconButton(string category)
    {
        var size = UiTheme.Px(UiTheme.EditorIconButton);
        var button = new Button { Name = "Category_" + category, TooltipText = category, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(size, size) };
        var glyph = _glyphs?.Get(category, true);
        var icon = new TextureRect
        {
            Texture = glyph, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore, Name = "Glyph",
        };
        icon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, UiTheme.PxI(5));
        button.AddChild(icon);
        if (glyph is null)
        {
            button.Text = category.Length > 0 ? category[..1] : "?";
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton));
        }
        var name = category;
        button.Pressed += () => SelectCategory(name);
        _iconButtons[category] = (button, icon);
        return button;
    }

    private void Rebuild()
    {
        if (_grid is null)
            return;
        foreach (var child in _grid.GetChildren())
        {
            _grid.RemoveChild(child);
            child.QueueFree();
        }
        _partButtons.Clear();
        _tilePictures.Clear();
        var searching = !string.IsNullOrWhiteSpace(_search);
        foreach (var (name, entry) in _iconButtons)
        {
            var active = name == _category && !searching;
            UiKit.SetButtonLook(entry.Button, active ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            if (_glyphs?.Get(name, true) is { } glyph)
            {
                entry.Icon.Texture = glyph;
                entry.Icon.Modulate = active ? UiTheme.NoModulate : new Color(1f, 1f, 1f, 0.7f);
            }
        }

        var shown = searching
            ? PartCatalogueQuery.Filter(_parts, _displayName, _search)
            : PartCatalogueQuery.Filter(_parts, _displayName, null, _category);
        foreach (var part in shown)
        {
            var tile = BuildTile(part);
            _partButtons[part.Name] = tile;
            _grid.AddChild(tile);
        }
        _previews?.Request(shown.Select(part => part.Name));
        if (_count is not null)
            _count.Text = $"{shown.Count} part{(shown.Count == 1 ? "" : "s")}" + (searching ? " matching" : " in " + _category);
    }

    private Button BuildTile(PartDefinition part)
    {
        var captionHeight = UiTheme.Px(UiTheme.FontCaption) * 2.6f;
        var label = UiKit.Text(_displayName(part), UiTheme.FontCaption);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        // Plan 327: the tile keeps its size; a long name wraps to two lines and then ends in an ellipsis (the full name is the tooltip).
        label.MaxLinesVisible = 2;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.CustomMinimumSize = new Vector2(0, captionHeight);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var picture = new TextureRect
        {
            Texture = _previews?.Get(part.Name), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorTilePreview), UiTheme.Px(UiTheme.EditorTilePreview)),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore, Name = "Preview",
        };
        var stack = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        stack.AddThemeConstantOverride("separation", 0);
        stack.AddChild(picture);
        stack.AddChild(label);
        stack.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, UiTheme.PxI(3));
        var button = new Button
        {
            Name = part.Name,
            FocusMode = FocusModeEnum.None,
            ClipContents = true,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorTileWidth), UiTheme.Px(UiTheme.EditorTilePreview) + captionHeight + UiTheme.Px(8)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = _displayName(part),
        };
        button.AddChild(stack);
        var picked = part;
        button.Pressed += () => PartPicked?.Invoke(picked);
        _tilePictures[part.Name] = picture;
        return button;
    }

    private void OnPreviewReady(string partName)
    {
        if (_tilePictures.TryGetValue(partName, out var rect))
            rect.Texture = _previews?.Get(partName);
    }
}
