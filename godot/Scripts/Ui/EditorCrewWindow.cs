// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Txt = Periapsis.Data.Localization.OwnText;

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
    private ScrollContainer? _seatScroll;
    private ScrollContainer? _pickScroll;
    private VBoxContainer? _pick;
    private VBoxContainer? _pickList;
    private Label? _pickTitle;
    private readonly Dictionary<string, Button> _pickButtons = new();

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

    /// <summary>Plan 745: the draft index of the part whose seat (or seat group) the pointer is on; -1 when the pointer left. The editor lights that one part on the craft.</summary>
    public event Action<int>? PartHovered;

    private void Hover(int partIndex) => PartHovered?.Invoke(partIndex);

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
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_status);
        column.AddChild(UiKit.HorizontalDivider());
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var scroll = UiKit.Scroll(_list);
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.EditorCrewListHeight));
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(scroll);
        _seatScroll = scroll;
        // Plan 640: pressing a seat shows who can sit there as a list (with each one's trait, tourists marked), in place of the seat list; a pick sets the seat and returns.
        _pick = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _pick.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _pickTitle = UiKit.Text("", UiTheme.FontBody);
        _pick.AddChild(_pickTitle);
        _pickList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _pickList.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var pickScroll = UiKit.Scroll(_pickList);
        _pickScroll = pickScroll;
        pickScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.EditorCrewListHeight));
        pickScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _pick.AddChild(pickScroll);
        var cancel = UiKit.ActionButton(Txt.Get("#PERI_menu_cancel"), Txt.Get("#PERI_ecw_cancel_tip"));
        cancel.Name = "PickCancel";
        cancel.Pressed += ClosePick;
        _pick.AddChild(cancel);
        column.AddChild(_pick);
        _reset = UiKit.ActionButton(Txt.Get("#PERI_ecw_reset"), Txt.Get("#PERI_ecw_reset_tip"));
        _reset.Name = "ResetCrew";
        _reset.Pressed += () =>
        {
            _crew().Reset();
            _shown = "";
        };
        column.AddChild(_reset);

        _panel = UiKit.MovablePanel(column, "editor-crew", active: true); // plan 363: movable
        _panel.Name = "CrewPanel";
        // Plan 2021: the title bar (heading and close X) on top of the column; the X runs Close, as the editor's own close does.
        var titleBar = UiKit.TitleBar((DraggablePanel)_panel, Txt.Get("#PERI_ed_crew"), out _, () => Close());
        column.AddChild(titleBar);
        column.MoveChild(titleBar, 0);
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
        Hover(-1);
        ClosePick();
        _shown = "";
        Refresh();
    }

    /// <summary>Hides the window.</summary>
    public void Close()
    {
        Hover(-1);
        ClosePick();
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
        Hover(-1); // the rows the pointer was on are gone (no exit event for a freed node)
        var crew = _crew();
        foreach (var part in parts)
        {
            var groupPart = part.PartIndex;
            var title = UiKit.Text($"{_displayName(part.PartName)}  ({part.Capacity} seat{(part.Capacity == 1 ? "" : "s")})", UiTheme.FontBody);
            title.Name = $"SeatGroup_{groupPart}";
            title.MouseFilter = MouseFilterEnum.Pass; // a label ignores the pointer by default
            title.MouseEntered += () => Hover(groupPart);
            title.MouseExited += () => Hover(-1);
            _list.AddChild(title);
            var seats = crew.SeatsOf(part.PartIndex, part.Capacity);
            for (var seat = 0; seat < part.Capacity; seat++)
            {
                var partIndex = part.PartIndex;
                var capacity = part.Capacity;
                var seatIndex = seat;
                var button = UiKit.ActionButton(crew.Describe(seats[seat]));
                button.Name = $"Seat_{partIndex}_{seatIndex}";
                button.Pressed += () => OpenPick(partIndex, seatIndex, capacity);
                button.MouseEntered += () => Hover(partIndex);
                button.MouseExited += () => Hover(-1);
                _seatButtons[(partIndex, seatIndex)] = button;
                _list.AddChild(button);
            }
        }
        if (parts.Count == 0)
            _list.AddChild(UiKit.Text(Txt.Get("#PERI_ecw_no_seats"),UiTheme.FontBody, UiTheme.TextDim));
        UpdateStatus();
    }

    /// <summary>True while the list of who can sit in a seat is showing.</summary>
    public bool PickOpen => _pick?.Visible ?? false;

    /// <summary>The pick list's button for a choice (a name, <see cref="EditorCrewAssignment.Auto"/> or <see cref="EditorCrewAssignment.Empty"/>), or null.</summary>
    public Button? PickButton(string choice) => _pickButtons.GetValueOrDefault(choice);

    /// <summary>The choices the open pick list shows, in order.</summary>
    public IReadOnlyList<string> PickChoices => _pickButtons.Keys.ToList();

    /// <summary>Opens the list for a seat (what a press of its button does).</summary>
    public void OpenPick(int partIndex, int seatIndex, int capacity)
    {
        if (_pick is null || _pickList is null || _seatScroll is null || _pickTitle is null)
            return;
        var crew = _crew();
        foreach (var child in _pickList.GetChildren())
        {
            _pickList.RemoveChild(child);
            child.QueueFree();
        }
        _pickButtons.Clear();
        var part = partIndex < _draft().Entries.Count ? _displayName(_draft().Entries[partIndex].PartName) : Txt.Get("#PERI_ecw_seat");
        _pickTitle.Text = Txt.Get("#PERI_ecw_who_sits", part, (seatIndex + 1).ToString(CultureInfo.InvariantCulture));
        var current = crew.SeatsOf(partIndex, capacity)[seatIndex];
        foreach (var choice in crew.Options(partIndex, seatIndex))
        {
            var label = choice == EditorCrewAssignment.Auto ? Txt.Get("#PERI_ecw_default_fill") : choice == EditorCrewAssignment.Empty ? Txt.Get("#PERI_ecw_empty_seat") :crew.Describe(choice);
            var option = UiKit.ActionButton((choice == current ? "> " : "") + label);
            option.Name = "Pick_" + choice;
            var picked = choice;
            option.Pressed += () =>
            {
                crew.Set(partIndex, seatIndex, capacity, picked);
                ClosePick();
                _shown = "";
                Refresh();
            };
            _pickButtons[choice] = option;
            _pickList.AddChild(option);
        }
        _seatScroll.Visible = false;
        _pick.Visible = true;
        if (_reset is not null)
            _reset.Visible = false;
    }

    /// <summary>Scrolls the open pick list so the row of <paramref name="choice"/> shows whole.</summary>
    public void ScrollPickTo(string choice)
    {
        if (_pickScroll is not null && _pickButtons.TryGetValue(choice, out var row))
            _pickScroll.EnsureControlVisible(row);
    }

    /// <summary>Closes the pick list without a change.</summary>
    public void ClosePick()
    {
        if (_pick is null || _seatScroll is null)
            return;
        _pick.Visible = false;
        _seatScroll.Visible = true;
        Hover(-1);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var chosen = _crew().Chosen;
        if (_status is not null)
            _status.Text = chosen ? Txt.Get("#PERI_ecw_status_chosen") : Txt.Get("#PERI_ecw_status_default");
        if (_reset is not null)
            _reset.Visible = chosen;
    }
}
