// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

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
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_ovl_title"), out _));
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
