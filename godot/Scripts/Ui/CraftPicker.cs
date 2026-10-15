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

        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        if (_entries.Count == 0)
        {
            var empty = UiKit.Text("No craft here. Build one in the assembly building.", UiTheme.FontBody, UiTheme.TextDim);
            empty.Name = "NoCraft";
            list.AddChild(empty);
        }
        foreach (var entry in _entries)
        {
            _names.Add(entry.Name);
            var button = EntryButton(entry);
            _buttons[entry.Name] = button;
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
