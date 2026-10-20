// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 412: the small kit-style menu a right click on a crew portrait opens (the same look as the map's path menu): one button per entry, closed by a click anywhere else, by Escape or after an
/// entry was chosen. It lists what the owner gives it (an entry the person cannot use is not given) and calls the entry's action; it decides nothing.
/// </summary>
public sealed partial class CrewContextMenu : PanelContainer
{
    private readonly VBoxContainer _column = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<(string Id, Button Button)> _items = new();

    public CrewContextMenu()
    {
        Name = "CrewContextMenu";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        TopLevel = true;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PathMenuWidth), 0);
        _column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.75f));
        AddChild(_column);
    }

    /// <summary>The ids of the entries shown now, in order.</summary>
    public IReadOnlyList<string> EntryIds
    {
        get
        {
            var ids = new List<string>();
            foreach (var (id, _) in _items)
                ids.Add(id);
            return ids;
        }
    }

    /// <summary>The button of an entry (the harness presses it), or null.</summary>
    public Button? ButtonFor(string id)
    {
        foreach (var (key, button) in _items)
            if (key == id)
                return button;
        return null;
    }

    /// <summary>Opens the menu at a viewport position (kept inside the screen) with the given entries: id, caption, tooltip, whether it can be pressed, and what it does.</summary>
    public void OpenAt(Vector2 screen, IEnumerable<(string Id, string Caption, string Tooltip, bool Enabled, Action Run)> entries)
    {
        foreach (var child in _column.GetChildren())
        {
            _column.RemoveChild(child);
            child.QueueFree();
        }
        _items.Clear();
        foreach (var (id, caption, tooltip, enabled, run) in entries)
        {
            var button = UiKit.ActionButton(caption, tooltip);
            button.Name = id;
            button.Disabled = !enabled;
            button.Pressed += () =>
            {
                Close();
                run();
            };
            _column.AddChild(button);
            _items.Add((id, button));
        }
        if (_items.Count == 0)
        {
            Close();
            return;
        }
        Visible = true;
        ResetSize();
        var viewport = GetViewportRect().Size;
        Position = new Vector2(
            Mathf.Clamp(screen.X + UiTheme.Px(UiTheme.ContextMenuOffset) * 0.5f, 0f, Mathf.Max(0f, viewport.X - Size.X)),
            Mathf.Clamp(screen.Y + UiTheme.Px(UiTheme.ContextMenuOffset) * 0.5f, 0f, Mathf.Max(0f, viewport.Y - Size.Y)));
    }

    /// <summary>Closes the menu.</summary>
    public void Close() => Visible = false;

    public override void _Input(InputEvent @event)
    {
        if (!Visible)
            return;
        if (@event is InputEventMouseButton { Pressed: true } click && !GetGlobalRect().HasPoint(click.GlobalPosition))
            Close();
        else if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
            Close();
    }
}
