// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Data.Craft;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The craft picker (plan 273): a modal window listing the craft of one building (the game's own, then the install's, in the shared
/// <see cref="CraftList"/> order). A click on an entry asks the hub to launch it; Cancel (or Escape) closes the window. The Godot counterpart of the Unity
/// <c>CraftPickerUI</c>, in the kit style. It lists and asks: reading the files and the launch are the caller's.
/// </summary>
public sealed partial class CraftPicker : Control
{
    private readonly string _title;
    private readonly string _siteLine;
    private readonly IReadOnlyList<CraftListEntry> _entries;
    private readonly List<string> _names = new();
    private readonly Dictionary<string, Button> _buttons = new(StringComparer.OrdinalIgnoreCase);
    private ScrollContainer? _scroll;
    private readonly Dictionary<CraftSource, Button> _tabButtons = new();
    private readonly Dictionary<CraftSource, List<Button>> _tabEntries = new();
    private readonly Dictionary<CraftSource, Label> _tabEmpty = new();

    /// <param name="title">The window's title (the site the pick launches at).</param>
    /// <param name="siteLine">A line under the title (what a pick replaces).</param>
    /// <param name="entries">The craft to offer, in list order.</param>
    public CraftPicker(string title, string siteLine, IReadOnlyList<CraftListEntry> entries)
    {
        _title = title;
        _siteLine = siteLine;
        _entries = entries;
    }

    /// <summary>Raised with the craft the player picked.</summary>
    public event Action<CraftListEntry>? Chosen;

    /// <summary>Raised when the player closed the window without picking.</summary>
    public event Action? Cancelled;

    /// <summary>The window's title.</summary>
    public string Title => _title;

    /// <summary>The names of the craft listed, in order (the harness reads them).</summary>
    public IReadOnlyList<string> ListedNames => _names;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // The dim swallows every click, so nothing behind the window (the hub's facilities) hears one.
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text(_title, UiTheme.FontHeading));
        var site = UiKit.Text(_siteLine, UiTheme.FontCaption, UiTheme.TextDim);
        site.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(site);
        column.AddChild(UiKit.HorizontalDivider());

        // Plan 327: two tabs instead of one long list: "Own" (the game's craft for this building) and "Stock" (the install's).
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var (source, caption) in new[] { (CraftSource.Game, "Own"), (CraftSource.Install, "Stock") })
        {
            var tab = UiKit.ActionButton(caption);
            tab.Name = caption + "Tab";
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tab.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            var captured = source;
            tab.Pressed += () => SelectTab(captured);
            _tabButtons[source] = tab;
            _tabEntries[source] = new List<Button>();
            tabs.AddChild(tab);
        }
        column.AddChild(tabs);

        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var (source, text) in new[]
        {
            (CraftSource.Game, "No craft of your own here. Build one in the assembly building."),
            (CraftSource.Install, "No stock craft here."),
        })
        {
            var empty = UiKit.Text(text, UiTheme.FontBody, UiTheme.TextDim);
            empty.Name = source == CraftSource.Game ? "NoCraft" : "NoStockCraft";
            _tabEmpty[source] = empty;
            list.AddChild(empty);
        }
        foreach (var entry in _entries)
        {
            _names.Add(entry.Name);
            var button = EntryButton(entry);
            _buttons[entry.Name] = button;
            _tabEntries[entry.Source].Add(button);
            list.AddChild(button);
        }
        var scroll = UiKit.Scroll(list);
        _scroll = scroll;
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.PickerListHeight));
        column.AddChild(scroll);

        var cancel = UiKit.ActionButton("Cancel");
        cancel.Name = "Cancel";
        cancel.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        cancel.Pressed += Cancel;
        column.AddChild(cancel);
        centre.AddChild(UiKit.Panel(column, active: true));
        // The picker opens on the player's own craft, or on the stock ones when there are none.
        SelectTab(_tabEntries[CraftSource.Game].Count > 0 || _tabEntries[CraftSource.Install].Count == 0 ? CraftSource.Game : CraftSource.Install);
        Fit();
        GetViewport().SizeChanged += Fit;
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Fit;

    /// <summary>Keeps the list inside the visible area (a larger UI scale makes the visible area smaller).</summary>
    private void Fit()
    {
        if (_scroll is null)
            return;
        var visible = GetViewport().GetVisibleRect().Size;
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(UiTheme.Px(UiTheme.PickerListHeight), Mathf.Max(100f, visible.Y - UiTheme.Px(UiTheme.PickerChrome))));
    }

    /// <summary>The tab shown now: <see cref="CraftSource.Game"/> is "Own", <see cref="CraftSource.Install"/> is "Stock".</summary>
    public CraftSource Tab { get; private set; } = CraftSource.Game;

    /// <summary>The tab button of a source (the harness clicks it).</summary>
    public Button TabButton(CraftSource source) => _tabButtons[source];

    /// <summary>The names of the craft the shown tab lists.</summary>
    public IReadOnlyList<string> VisibleNames
    {
        get
        {
            var visible = new List<string>();
            foreach (var entry in _entries)
                if (entry.Source == Tab)
                    visible.Add(entry.Name);
            return visible;
        }
    }

    /// <summary>Shows one tab's craft (what a click on its tab does).</summary>
    public void SelectTab(CraftSource source)
    {
        Tab = source;
        foreach (var (key, buttons) in _tabEntries)
        {
            foreach (var button in buttons)
                button.Visible = key == source;
            _tabEmpty[key].Visible = key == source && buttons.Count == 0;
            UiKit.SetButtonLook(_tabButtons[key], key == source ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        }
    }

    /// <summary>Picks a craft by name (what a click on its entry does). False when no craft of that name is listed.</summary>
    public bool Pick(string name)
    {
        foreach (var entry in _entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                Chosen?.Invoke(entry);
                return true;
            }
        }
        return false;
    }

    /// <summary>The entry button of a craft (the harness clicks it), or null.</summary>
    public Button? ButtonFor(string name) => _buttons.GetValueOrDefault(name);

    /// <summary>Closes the window without a pick (the Cancel button).</summary>
    public void Cancel() => Cancelled?.Invoke();

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Cancel();
        }
    }

    private Button EntryButton(CraftListEntry entry)
    {
        var button = new Button
        {
            Name = entry.Name,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
        };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = UiTheme.Px(UiTheme.Gap * 1.5f);
        row.OffsetRight = -UiTheme.Px(UiTheme.Gap * 1.5f);
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        var name = UiKit.Text(entry.Name, UiTheme.FontBody);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(name);
        var meta = UiKit.Text(
            (entry.Source == CraftSource.Game ? "Game" : "Install") + "   " + entry.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            UiTheme.FontCaption, UiTheme.TextDim);
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(meta);
        button.AddChild(row);
        button.Pressed += () => Chosen?.Invoke(entry);
        return button;
    }
}
