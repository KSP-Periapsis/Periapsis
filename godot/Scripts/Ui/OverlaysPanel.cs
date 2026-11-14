// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>One overlay the map can show (plan 689): a switch with a name, a group heading and a line of detail (a scale, the network's mode).</summary>
public sealed class OverlayEntry
{
    /// <summary>A stable id ("resource:Ore", "network").</summary>
    public required string Id { get; init; }

    /// <summary>The heading the entry is listed under ("Resources", "Network").</summary>
    public required string Group { get; init; }

    /// <summary>The name of the row.</summary>
    public required string Label { get; init; }

    /// <summary>True while the overlay has something to show (a body surveyed, the network on); an entry that is not available is not listed.</summary>
    public required Func<bool> Available { get; init; }

    /// <summary>True while the overlay is switched on.</summary>
    public required Func<bool> IsOn { get; init; }

    /// <summary>Switches the overlay (a press of the row).</summary>
    public required Action Toggle { get; init; }

    /// <summary>The line under the row (the scale of the colours, the mode); empty for none.</summary>
    public Func<string> Detail { get; init; } = () => "";
}

/// <summary>
/// The overlays the map offers (plan 689). A new overlay is one <see cref="Register"/> call from the code that draws it: the Overlays tool of the rail lists whatever is registered, so a new
/// overlay never needs a button of its own.
/// </summary>
public sealed class OverlayRegistry
{
    private readonly List<OverlayEntry> _entries = new();

    /// <summary>Every registered entry, in the order registered.</summary>
    public IReadOnlyList<OverlayEntry> Entries => _entries;

    /// <summary>Adds an overlay; an id registered twice replaces the first.</summary>
    public void Register(OverlayEntry entry)
    {
        _entries.RemoveAll(e => e.Id == entry.Id);
        _entries.Add(entry);
    }

    /// <summary>The entry with this id, or null.</summary>
    public OverlayEntry? Find(string id) => _entries.FirstOrDefault(e => e.Id == id);
}

/// <summary>The panel of the rail's Overlays tool (plan 689): the registered overlays under their group headings, each a row that switches it, with its detail line under it.</summary>
public sealed partial class OverlaysPanel : DraggablePanel
{
    private readonly VBoxContainer _rows;
    private readonly Dictionary<string, (Button Button, Label Detail)> _items = new();
    private string _shown = "\u0001";

    /// <summary>The overlays listed; null until the host sets it.</summary>
    public OverlayRegistry? Source { get; set; }

    /// <summary>Plan 1671: which of the registry's overlays this panel lists (null: all of them).</summary>
    public Func<OverlayEntry, bool>? Shows { get; set; }

    public OverlaysPanel()
    {
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "overlays";
        Visible = false;
        Name = "OverlaysPanel";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text(Txt.Get("#PERI_ovl_title"), UiTheme.FontHeading, UiTheme.Text));
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(_rows);
        AddChild(column);
    }

    /// <summary>The ids of the rows listed now.</summary>
    public IReadOnlyCollection<string> RowIds => _items.Keys;

    /// <summary>The button of a row, or null.</summary>
    public Button? ButtonFor(string id) => _items.TryGetValue(id, out var item) ? item.Button : null;

    /// <summary>The detail line of a row, or null.</summary>
    public string? DetailOf(string id) => _items.TryGetValue(id, out var item) ? item.Detail.Text : null;

    /// <summary>Redraws from the registry: the rows when the available set changed, the lit state and detail lines always.</summary>
    public void Refresh()
    {
        var available = Source?.Entries.Where(e => e.Available() && (Shows?.Invoke(e) ?? true)).ToList() ?? new List<OverlayEntry>();
        var signature = string.Join("|", available.Select(e => e.Id + "/" + e.Label));
        if (signature != _shown)
        {
            _shown = signature;
            foreach (var child in _rows.GetChildren())
            {
                _rows.RemoveChild(child);
                child.QueueFree();
            }
            _items.Clear();
            if (available.Count == 0)
            {
                var none = UiKit.Text(Txt.Get("#PERI_ovl_none"), UiTheme.FontCaption, UiTheme.TextDim);
                none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                none.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth - 40f), 0);
                _rows.AddChild(none);
            }
            string? group = null;
            foreach (var entry in available)
            {
                if (entry.Group != group)
                {
                    group = entry.Group;
                    _rows.AddChild(UiKit.Section(group));
                }
                var button = UiKit.ActionButton(entry.Label);
                button.Name = "Overlay_" + entry.Id;
                button.Pressed += entry.Toggle;
                _rows.AddChild(button);
                var detail = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
                detail.Name = "Detail_" + entry.Id;
                _rows.AddChild(detail);
                _items[entry.Id] = (button, detail);
            }
            CallDeferred(Control.MethodName.ResetSize);
        }
        foreach (var entry in available)
        {
            if (!_items.TryGetValue(entry.Id, out var item))
                continue;
            UiKit.SetButtonLook(item.Button, entry.IsOn() ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            var text = entry.Detail();
            if (item.Detail.Text != text)
                item.Detail.Text = text;
        }
    }
}
