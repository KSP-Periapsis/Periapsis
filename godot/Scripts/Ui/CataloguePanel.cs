// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;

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
    private readonly Func<PartDefinition, string?>? _costLine;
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
    private readonly Func<PartAvailability?>? _availability;
    private Button? _showLockedButton;
    private bool _showLocked;
    private readonly HashSet<string> _lockedShown = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sizes = new(StringComparer.Ordinal);
    private OptionButton? _sizeDropdown;
    private IReadOnlyList<PartSizeChip> _sizeChips = Array.Empty<PartSizeChip>();

    /// <param name="parts">The parts to list (the catalogue's listed parts).</param>
    /// <param name="displayName">A part's display name (the localisation is the head's).</param>
    /// <param name="previews">Renders the tiles' pictures (null: the tiles show no picture).</param>
    /// <param name="glyphs">The category glyphs of the icon bar (null: the bar shows each category's initial).</param>
    /// <param name="availability">Plan 407: which parts the game lets the player use (null: all). In a science or career game the grid lists the researched parts and, behind the "Show locked" toggle, the rest greyed with a lock.</param>
    public CataloguePanel(IReadOnlyList<PartDefinition> parts, Func<PartDefinition, string> displayName, PartPreviewRenderer? previews = null, CategoryGlyphs? glyphs = null, Func<PartAvailability?>? availability = null, Func<PartDefinition, string?>? costLine = null)
    {
        _availability = availability;
        _parts = parts;
        _displayName = displayName;
        _costLine = costLine;
        _previews = previews;
        _glyphs = glyphs;
    }

    /// <summary>Raised with the part a click picked.</summary>
    public event Action<PartDefinition>? PartPicked;

    /// <summary>Plan 407: raised with a locked part and the line saying what unlocks it, when its greyed tile is clicked (the part is not picked).</summary>
    public event Action<PartDefinition, string>? LockedPartPressed;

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

    /// <summary>Plan 412: the size chips above the grid, in order (the install's bulkhead profiles).</summary>
    public IReadOnlyList<PartSizeChip> SizeChips => _sizeChips;

    /// <summary>Plan 412: the profile ids switched on now (empty: no size filter).</summary>
    public IReadOnlyCollection<string> SelectedSizes => _sizes;

    /// <summary>Plan 441: the size dropdown (item 0 is "All sizes", then one item per profile), or null without any.</summary>
    public OptionButton? SizeDropdown => _sizeDropdown;

    /// <summary>Plan 441: picks one size profile (or, with on false, back to all sizes); the grid follows.</summary>
    public void SetSizeSelected(string id, bool on)
    {
        if (_sizeDropdown is null)
            return;
        _sizes.Clear();
        if (on && _sizeChips.Any(c => c.Id == id))
            _sizes.Add(id);
        SyncSizeDropdown();
        Rebuild();
    }

    /// <summary>Plan 441: back to all sizes.</summary>
    public void ClearSizes()
    {
        _sizes.Clear();
        SyncSizeDropdown();
        Rebuild();
    }

    private void SyncSizeDropdown()
    {
        if (_sizeDropdown is null)
            return;
        var index = 0;
        for (var i = 0; i < _sizeChips.Count; i++)
            if (_sizes.Contains(_sizeChips[i].Id))
                index = i + 1;
        if (_sizeDropdown.Selected != index)
            _sizeDropdown.Select(index);
    }

    /// <summary>Plan 407: true while the grid also lists the parts that are not unlocked yet (greyed, with a lock).</summary>
    public bool ShowingLocked => _showLocked;

    /// <summary>Plan 407: the names of the greyed (locked) tiles in the grid shown now.</summary>
    public IReadOnlyCollection<string> LockedPartNames => _lockedShown;

    /// <summary>Plan 407: the "Show locked" toggle (visible only in a game that gates parts).</summary>
    public Button? ShowLockedButton => _showLockedButton;

    /// <summary>Plan 407: shows or hides the locked parts (what the toggle does).</summary>
    public void SetShowLocked(bool show)
    {
        _showLocked = show;
        if (_showLockedButton is not null && _showLockedButton.ButtonPressed != show)
            _showLockedButton.SetPressedNoSignal(show);
        Rebuild();
    }

    /// <summary>Plan 407: redraws the grid after what is researched may have changed (the editor calls it when it is entered), moving to a category that has parts when the one shown has none.</summary>
    public void RefreshAvailability()
    {
        if (_grid is null)
            return;
        if (ShownIn(_category).Count == 0 && string.IsNullOrWhiteSpace(_search))
            _category = FirstCategoryWithParts();
        Rebuild();
    }

    private IReadOnlyList<PartDefinition> ShownPool()
    {
        var availability = _availability?.Invoke();
        if (availability is null || !availability.Gated || _showLocked)
            return _parts;
        var list = new List<PartDefinition>();
        foreach (var part in _parts)
            if (availability.IsAvailable(part))
                list.Add(part);
        return list;
    }

    private IReadOnlyList<PartDefinition> ShownIn(string category) => PartCatalogueQuery.Filter(ShownPool(), _displayName, null, category);

    private string FirstCategoryWithParts()
    {
        foreach (var category in _categories)
            if (ShownIn(category).Count > 0)
                return category;
        return _categories.Count > 0 ? _categories[0] : "";
    }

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
        // Plan 407: in a science or career game the grid lists only what is unlocked; this toggle adds the rest, greyed with a lock.
        _showLockedButton = UiKit.ActionButton("Show locked parts", "Also list the parts that are not unlocked yet, greyed out");
        _showLockedButton.Name = "ShowLocked";
        _showLockedButton.ToggleMode = true;
        _showLockedButton.Toggled += on => SetShowLocked(on);
        column.AddChild(_showLockedButton);
        // Plan 412: a row of size chips (the parts' bulkhead profiles); any number on, combined with the category and the search.
        _sizeChips = PartSizeRules.ChipsFor(_parts);
        if (_sizeChips.Count > 0)
        {
            // Plan 441: one dropdown showing the active size filter, instead of a row of chips.
            _sizeDropdown = new OptionButton { Name = "SizeFilter", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, TooltipText = "Show only parts of one size" };
            _sizeDropdown.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontCaption));
            _sizeDropdown.AddItem("All sizes");
            foreach (var chip in _sizeChips)
                _sizeDropdown.AddItem(chip.Label + " (" + chip.Count + ")");
            _sizeDropdown.Select(0);
            _sizeDropdown.ItemSelected += index =>
            {
                UiKit.Clicked?.Invoke();
                _sizes.Clear();
                if (index > 0 && index <= _sizeChips.Count)
                    _sizes.Add(_sizeChips[(int)index - 1].Id);
                Rebuild();
            };
            column.AddChild(_sizeDropdown);
        }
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
        // Plan 447: a stack dragged out of a slot and dropped on the part list is taken out of its container.
        _panel.SetDragForwarding(new Callable(),
            Callable.From<Vector2, Variant, bool>((_, data) => InventoryDrag.IsInventory(data) && InventoryDrag.Current?.RemoveFromSource is not null),
            Callable.From<Vector2, Variant>((_, data) =>
            {
                var remove = InventoryDrag.IsInventory(data) ? InventoryDrag.Current?.RemoveFromSource : null;
                InventoryDrag.Current = null;
                remove?.Invoke();
            }));
        _panel.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                BackgroundPressed?.Invoke();
        };
        AddChild(_panel);

        SelectCategory(FirstCategoryWithParts());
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

        var availability = _availability?.Invoke();
        var gated = availability is { Gated: true };
        if (_showLockedButton is not null)
            _showLockedButton.Visible = gated;
        var pool = ShownPool();
        var shown = searching
            ? PartCatalogueQuery.Filter(pool, _displayName, _search)
            : PartCatalogueQuery.Filter(pool, _displayName, null, _category);
        // Plan 412: the size chips narrow whatever the category or the search found.
        shown = PartSizeRules.Filter(shown, _sizes);
        _lockedShown.Clear();
        foreach (var part in shown)
        {
            var partLock = gated ? availability!.LockOf(part) : null;
            var tile = BuildTile(part, partLock);
            _partButtons[part.Name] = tile;
            if (partLock is not null)
                _lockedShown.Add(part.Name);
            _grid.AddChild(tile);
        }
        _previews?.Request(shown.Select(part => part.Name));
        // A category with nothing unlocked in it is dimmed in the bar.
        foreach (var (name, entry) in _iconButtons)
            entry.Button.Modulate = gated && ShownIn(name).Count == 0 ? new Color(1f, 1f, 1f, 0.4f) : UiTheme.NoModulate;
        if (_count is not null)
        {
            var hidden = gated && !_showLocked ? PartSizeRules.Filter(searching ? PartCatalogueQuery.Filter(_parts, _displayName, _search) : PartCatalogueQuery.Filter(_parts, _displayName, null, _category), _sizes).Count - shown.Count : 0;
            _count.Text = $"{shown.Count} part{(shown.Count == 1 ? "" : "s")}" + (searching ? " matching" : " in " + _category) + (_sizes.Count > 0 ? " of size " + string.Join(", ", _sizes.Select(PartSizeRules.LabelOf)) : "") + (hidden > 0 ? $" ({hidden} locked, hidden)" : "");
        }
    }

    private Button BuildTile(PartDefinition part, PartLock? partLock = null)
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
            // Plan 554: the tooltip is the part's info (mass, size, crash tolerance, temperature limits, modules); the lock words follow the title.
            TooltipText = PartTooltip(part, partLock?.Words),
        };
        button.AddChild(stack);
        // Plan 486: a part an accepted contract asks to test is a green tile, and its tooltip names the contract.
        if (partLock is null && ContractTest?.Invoke(part) is { Length: > 0 } testLabel)
        {
            UiKit.SetButtonLook(button, UiKit.ButtonLook.Test);
            button.AddThemeStyleboxOverride("pressed", UiKit.ButtonStyle(UiKit.ButtonLook.Test, hover: true));
            button.TooltipText += "\n" + testLabel;
            button.SetMeta("contractTest", testLabel);
        }
        var picked = part;
        if (partLock is null)
        {
            button.Pressed += () => PartPicked?.Invoke(picked);
            // Plan 447 (inventory step 4): a part that can be stored is dragged from its tile onto a slot of a part window; any other tile gives no drag.
            button.SetDragForwarding(Callable.From<Vector2, Variant>(_ => BeginItemDrag(button, picked)), new Callable(), new Callable());
        }
        else
        {
            // Plan 407: a locked part is greyed with a lock, shows what unlocks it, and cannot be picked.
            stack.Modulate = new Color(1f, 1f, 1f, 0.4f);
            var glyph = new LockGlyph { Name = "Lock", MouseFilter = MouseFilterEnum.Ignore };
            glyph.AnchorLeft = 1f;
            glyph.AnchorRight = 1f;
            glyph.OffsetLeft = -UiTheme.Px(22);
            glyph.OffsetRight = -UiTheme.Px(5);
            glyph.OffsetTop = UiTheme.Px(5);
            glyph.OffsetBottom = UiTheme.Px(25);
            button.AddChild(glyph);
            var words = partLock.Words;
            button.Pressed += () => LockedPartPressed?.Invoke(picked, words);
        }
        _tilePictures[part.Name] = picture;
        return button;
    }

    /// <summary>Plan 486: the label ("Test for #7") of a part an accepted contract asks to test, or null; set by the editor.</summary>
    public Func<PartDefinition, string?>? ContractTest { get; set; }

    private string _marksShown = "";

    /// <summary>Plan 486: redraws the grid when a contract was accepted, finished or cancelled since the tiles were made (their green marks change); cheap when nothing did.</summary>
    public void RefreshContractMarks()
    {
        if (ContractTest is null || _grid is null)
            return;
        var signature = string.Join("|", _parts.Where(p => _partButtons.ContainsKey(p.Name)).Select(p => ContractTest(p) ?? ""));
        if (signature == _marksShown)
            return;
        _marksShown = signature;
        Rebuild();
    }

    /// <summary>Plan 447: true for a part a slot can hold (set by the editor); only such a tile starts an inventory drag.</summary>
    public Func<PartDefinition, bool>? IsStorableItem { get; set; }

    /// <summary>Plan 554: the hover text of a tile: the part's info lines (<see cref="PartInfoLines"/>), the lock words after the title, the funds line in place of the plain cost.</summary>
    private string PartTooltip(PartDefinition part, string? lockWords)
    {
        var lines = PartInfoLines.For(part, _displayName(part), _costLine?.Invoke(part)).ToList();
        if (lockWords is not null)
            lines.Insert(1, lockWords);
        return string.Join("\n", lines);
    }

    private Variant BeginItemDrag(Control tile, PartDefinition part)
    {
        if (IsStorableItem?.Invoke(part) != true)
            return default;
        InventoryDrag.Current = new InventoryDrag.Payload(null, -1, part.Name, _displayName(part), null);
        if (tile.GetViewport()?.GuiIsDragging() == true)
            tile.SetDragPreview(InventoryDrag.Preview(_displayName(part)));
        return InventoryDrag.Tag;
    }

    /// <summary>A small padlock, drawn so no font has to carry it (plan 407).</summary>
    private sealed partial class LockGlyph : Control
    {
        public override void _Draw()
        {
            var w = Size.X;
            var h = Size.Y;
            var color = UiTheme.Warning;
            DrawRect(new Rect2(0, h * 0.42f, w, h * 0.58f), color);
            DrawArc(new Vector2(w * 0.5f, h * 0.42f), w * 0.30f, Mathf.Pi, Mathf.Pi * 2f, 12, color, Mathf.Max(2f, w * 0.13f), true);
        }
    }

    private void OnPreviewReady(string partName)
    {
        if (_tilePictures.TryGetValue(partName, out var rect))
            rect.Texture = _previews?.Get(partName);
    }
}
