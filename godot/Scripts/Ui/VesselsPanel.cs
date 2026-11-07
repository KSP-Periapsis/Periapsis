// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Vessels tool's panel (plan 286), the Godot counterpart of the Unity head's Vessels tool: every vessel of the flight (the session's <c>VesselList</c>, controlled
/// first then by distance) with its name, kind, body, situation and distance, and a Switch (control) and a Target or Untarget button per row. The words are the shared
/// <see cref="VesselsToolModel"/>; a press goes to the session (<c>SwitchControlTo</c>, <c>SetTarget</c>, <c>ClearTarget</c>), the calls the take-control and
/// cycle-target keys make. Rows are rebuilt only when the model's signature changes; the distances are redrawn on every refresh.
/// </summary>
public sealed partial class VesselsPanel : DraggablePanel
{
    private readonly DemoFreePlaySession _session;
    private readonly Label _header;
    private readonly VBoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private readonly Dictionary<int, (Label Info, string Prefix)> _info = new();
    private readonly Dictionary<int, (Button Switch, Button Target)> _buttons = new();
    private readonly List<string> _names = new();
    private readonly Func<string>? _takeControlKeyName;
    private readonly Label _keyHint;
    private string _shown = "";
    private readonly VesselTypeFilterRow _typeRow;

    /// <summary>Plan 1426: the row of kind buttons at the top.</summary>
    public VesselTypeFilterRow TypeRow => _typeRow;

    /// <summary>Where a refusal goes (the flight messages); null drops it.</summary>
    public Action<string>? Message { get; set; }

    public VesselsPanel(DemoFreePlaySession session, Func<string>? takeControlKeyName = null)
    {
        _session = session;
        _takeControlKeyName = takeControlKeyName;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "vessels"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "VesselsPanel";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text("VESSELS", UiTheme.FontHeading, UiTheme.Text));
        _typeRow = new VesselTypeFilterRow(); // plan 1426: the kinds shown, here and on the map (shared with the Tracking Station)
        column.AddChild(_typeRow);
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        _keyHint = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _keyHint.Name = "KeyHint";
        _keyHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _keyHint.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth - 40f), 0);
        column.AddChild(_keyHint);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(MaxListHeight));
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        AddChild(column);
    }

    /// <summary>Tallest the list grows before it scrolls, in unscaled pixels. [H] our choice (the Unity tool's own 420).</summary>
    public const float MaxListHeight = 420f;

    /// <summary>Height reserved per row when sizing the list, in unscaled pixels. [H] our choice.</summary>
    public const float RowHeightEstimate = 84f;

    /// <summary>The header line as drawn ("2 vessels").</summary>
    public string HeaderText => _header.Text;

    /// <summary>The line naming the take-control key as drawn.</summary>
    public string KeyHintText => _keyHint.Text;

    /// <summary>How many rows are drawn.</summary>
    public int RowCount => _buttons.Count;

    /// <summary>The names of the rows as drawn, in the order shown.</summary>
    public IReadOnlyList<string> RowNames => _names;

    /// <summary>The info line of a row (by the vessel's index in the flight), or null.</summary>
    public string? InfoOf(int index) => _info.TryGetValue(index, out var line) ? line.Info.Text : null;

    /// <summary>The Switch button of a row, or null.</summary>
    public Button? SwitchButtonFor(int index) => _buttons.TryGetValue(index, out var pair) ? pair.Switch : null;

    /// <summary>The Target or Untarget button of a row, or null.</summary>
    public Button? TargetButtonFor(int index) => _buttons.TryGetValue(index, out var pair) ? pair.Target : null;

    /// <summary>Redraws from the session: the rows when they changed, the distances always.</summary>
    public void Refresh()
    {
        var typeFilter = VesselTypeFilterStore.Filter;
        _typeRow.Sync();
        var rows = new List<VesselListEntry>();
        foreach (var entry in _session.VesselList())
        {
            if (typeFilter.Shows(entry))
                rows.Add(entry); // plan 1426: the controlled vessel is listed whatever the filter says
            else if (entry.IsControlled)
                rows.Add(entry);
        }
        var signature = VesselsToolModel.Signature(rows) + "|" + typeFilter.ToCfg();
        _header.Text = VesselsToolModel.Header(rows.Count);
        _keyHint.Text = $"[ and ] focus a vessel, {_takeControlKeyName?.Invoke() ?? "P"} takes control of the focused one";
        if (signature != _shown)
        {
            _shown = signature;
            foreach (var child in _rows.GetChildren())
            {
                _rows.RemoveChild(child);
                child.QueueFree();
            }
            _info.Clear();
            _buttons.Clear();
            _names.Clear();
            foreach (var row in rows)
                AddRow(row);
            // The list is as tall as its rows, up to the cap, then it scrolls.
            _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(Mathf.Min(MaxListHeight, rows.Count * RowHeightEstimate)));
            CallDeferred(Control.MethodName.ResetSize);
        }
        foreach (var row in rows)
        {
            if (_info.TryGetValue(row.Index, out var line))
                line.Info.Text = line.Prefix + VesselsToolModel.DistanceText(row);
        }
    }

    private void AddRow(VesselListEntry row)
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + row.Index, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        var name = UiKit.Text(row.Name, UiTheme.FontBody, row.IsControlled ? UiTheme.Accent : UiTheme.Text);
        name.Name = "Name";
        name.ClipText = true;
        box.AddChild(name);
        var prefix = VesselsToolModel.InfoPrefix(row);
        var info = UiKit.Text(prefix + VesselsToolModel.DistanceText(row), UiTheme.FontCaption, UiTheme.TextDim);
        info.Name = "Info";
        info.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth - 40f), 0);
        box.AddChild(info);
        if (row.SwitchRefusal is { } refusal && !row.IsControlled)
        {
            var reason = UiKit.Text(refusal, UiTheme.FontCaption, UiTheme.Warning);
            reason.Name = "Reason";
            box.AddChild(reason);
        }

        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var index = row.Index;
        var switchButton = UiKit.ActionButton(Txt.Get("#PERI_al_switch"), Txt.Get("#PERI_vp_switch_tip"));
        switchButton.Name = "SwitchBtn";
        switchButton.Disabled = !row.CanSwitch;
        switchButton.Pressed += () =>
        {
            if (_session.SwitchControlTo(index) is { } failed)
                Message?.Invoke(Txt.Get("#PERI_tsc_cannot_take_control", failed));
        };
        var targetButton = UiKit.ActionButton(row.IsTarget ? Txt.Get("#PERI_vp_untarget") : Txt.Get("#PERI_sim_target"), Txt.Get("#PERI_vp_target_tip"));
        targetButton.Name = "TargetBtn";
        targetButton.Disabled = !row.CanTarget;
        var wasTarget = row.IsTarget;
        targetButton.Pressed += () =>
        {
            if (wasTarget)
            {
                _session.ClearTarget();
                return;
            }
            if (_session.SetTarget(index) is { } failed)
                Message?.Invoke(Txt.Get("#PERI_vp_cannot_target", failed));
        };
        buttons.AddChild(switchButton);
        buttons.AddChild(targetButton);
        box.AddChild(buttons);
        box.AddChild(UiKit.HorizontalDivider());
        _rows.AddChild(box);
        _info[row.Index] = (info, prefix);
        _buttons[row.Index] = (switchButton, targetButton);
        _names.Add(row.Name);
    }
}
