// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The flag picker (plan 350): a modal window with a grid of the flags the game offers (the install's <c>Flags</c> folders, then the player's own images; see
/// <see cref="FlagCatalogue"/>). A click marks a flag, the Select button (or a double click) confirms it, Cancel or Escape closes the window. Used for the agency flag at new game and in the space
/// centre, and for the craft's flag in the editor. It lists and asks: what a choice changes is the caller's.
/// </summary>
public sealed partial class FlagPicker : Control
{
    /// <summary>Tiles per grid row.</summary>
    private const int Columns = 5;

    /// <summary>A tile's picture size, unscaled pixels: the flag image is 2 : 1.</summary>
    private const float TilePictureWidth = 110f, TilePictureHeight = 55f;

    private readonly string _title;
    private readonly string _current;
    private readonly List<string> _urls = new();
    private readonly Dictionary<string, Button> _tiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _hover = UiKit.Text("", UiTheme.FontBody);
    private ScrollContainer? _scroll;
    private Button? _select;

    /// <param name="title">The window's title (what the flag is for).</param>
    /// <param name="currentUrl">The flag in use now: it starts marked.</param>
    public FlagPicker(string title, string? currentUrl)
    {
        _title = title;
        _current = FlagLibrary.UrlOrDefault(currentUrl);
        Marked = _current;
    }

    /// <summary>Raised with the flag url the player confirmed.</summary>
    public event Action<string>? Chosen;

    /// <summary>Raised when the player closed the window without choosing.</summary>
    public event Action? Cancelled;

    /// <summary>The window's title.</summary>
    public string Title => _title;

    /// <summary>The flag marked now (the one in use until the player clicks another).</summary>
    public string Marked { get; private set; }

    /// <summary>The urls of the tiles, in grid order (the harness reads them).</summary>
    public IReadOnlyList<string> ListedUrls => _urls;

    /// <summary>The tile button of a flag url, or null.</summary>
    public Button? TileFor(string url) => _tiles.TryGetValue(url, out var button) ? button : null;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var tileWidth = UiTheme.Px(TilePictureWidth + 14f);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(tileWidth * Columns + UiTheme.Px(UiTheme.Gap) * (Columns - 1) + UiTheme.Px(24f), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text(_title, UiTheme.FontHeading));
        _hover.Name = "FlagName";
        column.AddChild(_hover);
        column.AddChild(UiKit.HorizontalDivider());

        var grid = new GridContainer { Columns = Columns };
        grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap));
        grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap));
        foreach (var entry in FlagLibrary.Catalogue.Entries)
            AddTile(grid, entry);
        if (_urls.Count == 0)
            grid.AddChild(UiKit.Text("No flag images found.", UiTheme.FontBody, UiTheme.TextDim));
        _scroll = UiKit.Scroll(grid);
        _scroll.Name = "FlagScroll";
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(300f));
        column.AddChild(_scroll);

        var hint = UiKit.Text(FlagLibrary.UserFolder is { } folder
            ? "Your own flags: put PNG images (2 : 1) in " + folder
            : "Your own flags: put PNG images in the Flags folder beside the saves.", UiTheme.FontCaption, UiTheme.TextDim);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(hint);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _select = UiKit.ActionButton("Select");
        _select.Name = "Select";
        _select.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _select.Pressed += Confirm;
        var cancel = UiKit.ActionButton("Cancel");
        cancel.Name = "Cancel";
        cancel.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        cancel.Pressed += Cancel;
        buttons.AddChild(_select);
        buttons.AddChild(cancel);
        column.AddChild(buttons);
        centre.AddChild(UiKit.Panel(column, active: true));
        Mark(Marked);
        Fit();
        GetViewport().SizeChanged += Fit;
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Fit;

    private void Fit()
    {
        if (_scroll is null)
            return;
        var visible = GetViewport().GetVisibleRect().Size;
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(UiTheme.Px(300f), Mathf.Max(100f, visible.Y - UiTheme.Px(UiTheme.PickerChrome) - UiTheme.Px(40f))));
    }

    private void AddTile(GridContainer grid, FlagEntry entry)
    {
        _urls.Add(entry.Url);
        var button = new Button
        {
            Name = "Flag_" + entry.Url.Replace('/', '_'),
            Icon = FlagLibrary.PreviewTexture(entry.Url),
            ExpandIcon = true,
            IconAlignment = HorizontalAlignment.Center,
            TooltipText = entry.DisplayName,
            CustomMinimumSize = new Vector2(UiTheme.Px(TilePictureWidth + 14f), UiTheme.Px(TilePictureHeight + 14f)),
            FocusMode = FocusModeEnum.None,
            ToggleMode = false,
        };
        var url = entry.Url;
        button.Pressed += () =>
        {
            UiKit.Clicked?.Invoke();
            Mark(url);
        };
        button.MouseEntered += () => _hover.Text = entry.DisplayName + (entry.IsUser ? "  (your own)" : "");
        button.MouseExited += () => _hover.Text = FlagLibrary.DisplayName(Marked);
        button.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { Pressed: true, DoubleClick: true, ButtonIndex: MouseButton.Left })
            {
                Mark(url);
                Confirm();
            }
        };
        _tiles[entry.Url] = button;
        grid.AddChild(button);
    }

    /// <summary>Marks a flag (what a click on its tile does); an unknown url is ignored.</summary>
    public void Mark(string url)
    {
        if (!_tiles.ContainsKey(url))
            return;
        Marked = url;
        foreach (var (key, button) in _tiles)
            UiKit.SetButtonLook(button, string.Equals(key, url, StringComparison.OrdinalIgnoreCase) ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        _hover.Text = FlagLibrary.DisplayName(url);
    }

    /// <summary>Confirms the marked flag (what Select does).</summary>
    public void Confirm() => Chosen?.Invoke(Marked);

    /// <summary>Closes without choosing.</summary>
    public void Cancel() => Cancelled?.Invoke();

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Cancel();
        }
    }
}
