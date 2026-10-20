// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's crew window (plan 275), in the kit's style: every part of the craft with seats and a button per seat. A press cycles the seat through the shared
/// <see cref="EditorCrewAssignment"/> (the default fill, each person of the game's roster who is not seated elsewhere, empty, the default again); "Back to the default
/// fill" clears every choice. Once a seat is chosen the manifest travels with the launch (the editor reads it; it is not saved into the craft file). It lists and asks: which
/// people can be chosen and what a press does is the shared rule's.
/// </summary>
public sealed partial class EditorCrewWindow : Control
{
    private readonly Func<EditorAssemblyDraft> _draft;
    private readonly Func<EditorCrewAssignment> _crew;
    private readonly Func<string, int> _capacityOf;
    private readonly Func<string, string> _displayName;
    private readonly Dictionary<(int Part, int Seat), Button> _seatButtons = new();
    private PanelContainer? _panel;
    private VBoxContainer? _list;
    private Label? _status;
    private Button? _reset;
    private string _shown = "";

    /// <param name="draft">The draft being built.</param>
    /// <param name="crew">The editor's crew assignment (replaced when the roster is read again).</param>
    /// <param name="capacityOf">The seats of a part by part name.</param>
    /// <param name="displayName">A part's display name by part name.</param>
    public EditorCrewWindow(Func<EditorAssemblyDraft> draft, Func<EditorCrewAssignment> crew, Func<string, int> capacityOf, Func<string, string> displayName)
    {
        _draft = draft;
        _crew = crew;
        _capacityOf = capacityOf;
        _displayName = displayName;
    }

    /// <summary>True while the window is up.</summary>
    public bool IsOpen => _panel?.Visible ?? false;

    /// <summary>The status line ("Crew: default fill" or "Crew: as chosen").</summary>
    public string StatusText => _status?.Text ?? "";

    /// <summary>The seat button of a crewed part (by its index in the draft) and seat, or null.</summary>
    public Button? SeatButton(int partIndex, int seat) => _seatButtons.GetValueOrDefault((partIndex, seat));

    /// <summary>The "Back to the default fill" button.</summary>
    public Button? ResetButton => _reset;

    /// <summary>The panel.</summary>
    public Control? Panel => _panel;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text("Crew", UiTheme.FontHeading));
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_status);
        column.AddChild(UiKit.HorizontalDivider());
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var scroll = UiKit.Scroll(_list);
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.EditorCrewListHeight));
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(scroll);
        _reset = UiKit.ActionButton("Back to the default fill", "Clear every seat choice");
        _reset.Name = "ResetCrew";
        _reset.Pressed += () =>
        {
            _crew().Reset();
            _shown = "";
        };
        column.AddChild(_reset);

        _panel = UiKit.MovablePanel(column, "editor-crew", active: true); // plan 363: movable
        _panel.Name = "CrewPanel";
        _panel.MouseFilter = MouseFilterEnum.Stop;
        _panel.SetAnchorsPreset(LayoutPreset.TopRight);
        _panel.GrowHorizontal = GrowDirection.Begin;
        _panel.OffsetRight = -UiTheme.Px(UiTheme.Margin * 2f + UiTheme.EditorStagingWidth);
        _panel.OffsetLeft = _panel.OffsetRight - UiTheme.Px(UiTheme.EditorCrewWidth);
        _panel.OffsetTop = UiTheme.Px(UiTheme.EditorStagingTop);
        _panel.Visible = false;
        AddChild(_panel);
    }

    /// <summary>Shows the window, or hides it when it is up (the top bar's Crew button).</summary>
    public void Toggle()
    {
        if (_panel is null)
            return;
        _panel.Visible = !_panel.Visible;
        _shown = "";
        Refresh();
    }

    /// <summary>Hides the window.</summary>
    public void Close()
    {
        if (_panel is not null)
            _panel.Visible = false;
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.crew-window");
        Refresh();
    }

    /// <summary>Rebuilds the seat list when the crewed parts of the draft or the assignment changed.</summary>
    public void Refresh()
    {
        if (_list is null || _panel is null || !_panel.Visible)
            return;
        var draft = _draft();
        var parts = EditorCrewAssignment.SeatedParts(draft, _capacityOf);
        var signature = new StringBuilder();
        foreach (var part in parts)
            signature.Append(part.PartIndex).Append(':').Append(part.PartName).Append('|');
        signature.Append(_crew().GetHashCode().ToString(CultureInfo.InvariantCulture));
        if (signature.ToString() == _shown)
            return;
        _shown = signature.ToString();

        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }
        _seatButtons.Clear();
        var crew = _crew();
        foreach (var part in parts)
        {
            _list.AddChild(UiKit.Text($"{_displayName(part.PartName)}  ({part.Capacity} seat{(part.Capacity == 1 ? "" : "s")})", UiTheme.FontBody));
            var seats = crew.SeatsOf(part.PartIndex, part.Capacity);
            for (var seat = 0; seat < part.Capacity; seat++)
            {
                var partIndex = part.PartIndex;
                var capacity = part.Capacity;
                var seatIndex = seat;
                var button = UiKit.ActionButton(crew.Describe(seats[seat]));
                button.Name = $"Seat_{partIndex}_{seatIndex}";
                button.Pressed += () =>
                {
                    button.Text = crew.Describe(crew.Cycle(partIndex, seatIndex, capacity));
                    UpdateStatus();
                };
                _seatButtons[(partIndex, seatIndex)] = button;
                _list.AddChild(button);
            }
        }
        if (parts.Count == 0)
            _list.AddChild(UiKit.Text("No part of this craft has seats.", UiTheme.FontBody, UiTheme.TextDim));
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var chosen = _crew().Chosen;
        if (_status is not null)
            _status.Text = chosen ? "Crew: as chosen" : "Crew: default fill";
        if (_reset is not null)
            _reset.Visible = chosen;
    }
}
