// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Mod.AlarmClock.Head;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Tracking;

/// <summary>One row of the station's list as the view draws it (plan 334).</summary>
/// <param name="Key">The row's stable identity (<see cref="TrackingStationModel.Keys"/>), not its index.</param>
/// <param name="Title">The vessel's name.</param>
/// <param name="Subtitle">"Body, situation" (<see cref="TrackingStationModel.SubtitleText"/>).</param>
/// <param name="ClassText">The class pill's word (<see cref="TrackingStationModel.ClassText"/>).</param>
/// <param name="Controlled">True for the vessel the player flew last.</param>
public sealed record TrackingRowView(string Key, string Title, string Subtitle, string ClassText, bool Controlled);

/// <summary>What the info panel says: the header, the lines, and what each action answers.</summary>
/// <param name="Title">The vessel's name.</param>
/// <param name="ClassText">Its class word.</param>
/// <param name="Lines">The caption and value rows (<see cref="TrackingStationModel.InfoRows"/>).</param>
/// <param name="FlyRefusal">Null when Fly is offered, else why not.</param>
/// <param name="RecoverRefusal">Null when Recover is offered, else why not.</param>
/// <param name="TerminateRefusal">Null when Terminate is offered, else why not.</param>
/// <param name="CurrentType">The craft's type name (Ship, Probe, ...) when the name and type can be edited (plan 344), else null: the type selector is hidden and the name is not editable.</param>
public sealed record TrackingInfoView(string Title, string ClassText, IReadOnlyList<(string Caption, string Value)> Lines, string? FlyRefusal, string? RecoverRefusal, string? TerminateRefusal, string? CurrentType = null, string? TargetRefusal = null, bool IsTarget = false, string? TrackText = null);

/// <summary>Plan 484: what the panel of a selected survey waypoint says.</summary>
/// <param name="Title">The contract's number and title ("#7 Survey near Highlands").</param>
/// <param name="Stars">The contract's difficulty, one to three stars.</param>
/// <param name="Site">"Site 2 of 4 (7-2)".</param>
/// <param name="Description">What to do there.</param>
/// <param name="Place">Where it is ("Highlands, 142 km W of the space centre"), or empty.</param>
/// <param name="IsTarget">The waypoint is the target now (the button reads Clear target).</param>
/// <param name="TargetRefusal">Null when Set as target is offered, else why not.</param>
public sealed record TrackingWaypointView(string Title, int Stars, string Site, string Description, string Place, bool IsTarget, string? TargetRefusal);

/// <summary>
/// What the tracking station draws over its map (plan 334), built only from <see cref="UiKit"/> and <see cref="UiTheme"/>: a top bar (the station's name, the universal time, Space Centre), a left
/// panel with the filter row and the scrolling list of vessels, a right panel with the selected vessel's numbers and its Fly, Recover and Terminate buttons, a strip of buttons for the bodies,
/// the time-warp bar and a notice line. It shows and asks; what a press does is the <see cref="TrackingStationController"/>'s. The list is rebuilt only when told to (<see cref="SetRows"/>), a press
/// on a row, a body or a filter is an event, and the numbers of the info panel are rewritten in place while their captions stay.
/// </summary>
public sealed partial class TrackingStationView : CanvasLayer
{
    private readonly PanelContainer _top;
    private readonly Label _clock;
    private readonly Button _back;
    private readonly PanelContainer _listPanel;
    private readonly HBoxContainer _filters;
    private readonly Button _clearDebris;
    private readonly ScrollContainer _scroll;
    private readonly VBoxContainer _rows;
    private readonly Label _empty;
    private readonly PanelContainer _infoPanel;
    private readonly Label _infoHint;
    private readonly VBoxContainer _infoBody;
    private readonly Label _infoTitle;
    private readonly Label _infoClass;
    private readonly LineEdit _renameEdit;
    private readonly Button _renameButton;
    private readonly ScrollContainer _infoScroll;
    private readonly VBoxContainer _infoColumn;
    private readonly VBoxContainer _typeSection;
    private readonly HFlowContainer _typeFlow;
    private readonly Dictionary<string, Button> _typeButtons = new(StringComparer.Ordinal);
    private bool _editing;
    private bool _canEdit;
    private readonly VBoxContainer _infoLines;
    private readonly Button _fly;
    private readonly Button _recover;
    private readonly Button _terminate;
    private readonly Button _target;
    private readonly Button _track; // plan 688: Track / Stop tracking, for an asteroid
    private readonly PanelContainer _bodyPanel;
    private readonly Label _bodyTitle;
    private readonly Button _bodyTarget;
    private readonly HBoxContainer _waypointFilter;
    private readonly Button _clearHighlight;
    private readonly PanelContainer _waypointPanel;
    private readonly Label _waypointTitle;
    private readonly HBoxContainer _waypointStars;
    private readonly Label _waypointSite;
    private readonly Label _waypointDescription;
    private readonly Label _waypointPlace;
    private readonly Button _waypointOpen;
    private readonly Button _waypointTarget;
    private readonly PanelContainer _bodiesPanel;
    private readonly HFlowContainer _bodies;
    private readonly TimeWarpBar _warpBar;
    private readonly FlightMessages _notice = new();
    private readonly Dictionary<string, Button> _rowButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Button> _bodyButtons = new();
    private readonly List<(string Caption, Label Value)> _lineLabels = new();
    private string _lineSignature = "";
    private string? _selectedKey;
    private Control _root = null!;
    private readonly HBoxContainer _topRow;
    /// <summary>Plan 1808 pass A: the station's mod tool windows, by the tool's key (null until <see cref="BindAlarms"/>).</summary>
    private ModToolWindows? _modWindows;

    /// <summary>Plan 1808 pass A: the top bar's button of each mod tool, by the tool's key.</summary>
    private readonly Dictionary<string, Button> _modButtons = new();

    /// <summary>Plan 1391: the alarm clock window (null until <see cref="BindAlarms"/>): the clock's window among the station's mod tools.</summary>
    public AlarmClockWindow? AlarmClock => _modWindows?.Window(AlarmClockHead.Key) as AlarmClockWindow;

    /// <summary>Plan 1391: the top bar's Alarms button (null until <see cref="BindAlarms"/>): the clock's button among the mod tool buttons.</summary>
    public Button? AlarmsButton => _modButtons.TryGetValue(AlarmClockHead.Key, out var button) ? button : null;

    /// <summary>
    /// Plan 1391 (plan 1808 pass A: the station's mod tools): adds the tools that appear on the station. The station has no tool rail: each tool is a button in the top
    /// bar that opens its window below it. Call once, after the view is in the tree.
    /// </summary>
    public void BindAlarms(Periapsis.Sim.Presentation.DemoFreePlaySession session, Func<int, string?> switchTo)
    {
        // Step 1: bound once; a second call is ignored, as before.
        if (_modWindows is not null)
            return;
        // Step 2: the station's windows take the station's switch; they sit outside the flight (plan 1654), which the window's own factory decides from the screen.
        _modWindows = new ModToolWindows(ModSurface.Station, session, switchTo);
        // Step 3: each tool gets its window in the tree, and a top-bar button before the Back button (the buttons keep the order the tools were found in).
        foreach (var tool in _modWindows.Tools)
        {
            var key = tool.Key;
            var window = _modWindows.Window(key)!;
            _root.AddChild(window);
            window.Resized += Place;
            // Step 4: the top-bar button, in the station's style (a fixed width at the shrink end of the bar).
            var button = UiKit.ActionButton(Txt.Get(tool.LabelKey), Txt.Get(tool.TooltipKey));
            button.Name = tool.ToolId + "Button";
            button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            button.CustomMinimumSize = new Vector2(UiTheme.Px(100f), UiTheme.Px(UiTheme.ActionButtonHeight));
            // Step 5: a press shows or hides the window; the button is lit while the window is open (also when a fired alarm opens it).
            button.Pressed += () =>
            {
                window.Visible = !window.Visible;
                UiKit.SetButtonLook(button, window.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
                Place();
            };
            window.VisibilityChanged += () => UiKit.SetButtonLook(button, window.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            _topRow.AddChild(button);
            _topRow.MoveChild(button, _back.GetIndex());
            _modButtons[key] = button;
        }
        Place();
    }

    /// <summary>
    /// Plan 1808 pass A: opens a mod tool's window on the station (a fired alarm asks for it); no change when it is open or when the station does not show the tool.
    /// The top-bar button is lit through its visibility handler.
    /// </summary>
    public void OpenModTool(string key)
    {
        if (_modWindows?.Window(key) is { Visible: false } window)
        {
            window.Visible = true;
            Place();
        }
    }

    public TrackingStationView()
    {
        Layer = 2;

        // Top bar.
        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _topRow = topRow;
        topRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        topRow.AddChild(UiKit.Text(Txt.Get("#PERI_ts_tracking_station"), UiTheme.FontHeading));
        _clock = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _clock.Name = "Clock";
        _clock.VerticalAlignment = VerticalAlignment.Center;
        topRow.AddChild(_clock);
        _back = UiKit.ActionButton(Txt.Get("#PERI_ts_space_centre"), Txt.Get("#PERI_ed_return_tip"));
        _back.Name = "Back";
        _back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _back.CustomMinimumSize = new Vector2(UiTheme.Px(130f), UiTheme.Px(UiTheme.ActionButtonHeight));
        topRow.AddChild(_back);
        _top = UiKit.Panel(topRow, active: true);
        _top.Name = "TopBar";

        // Left: filters and the list.
        var listColumn = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        listColumn.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        // Plan 1582: the heading row carries the compact "clear all debris" control (an icon with a tooltip, not a word).
        var headingRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var vesselsHeading = UiKit.Section(Txt.Get("#PERI_tool_vessels"));
        vesselsHeading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headingRow.AddChild(vesselsHeading);
        _clearDebris = UiKit.GlyphButton("ClearDebris", Txt.Get("#PERI_ts_clear_debris_tip"), false, (icon, _, s, tint) => UiKit.DrawTrash(icon, s, tint));
        _clearDebris.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _clearDebris.Pressed += () => ClearDebrisPressed?.Invoke();
        headingRow.AddChild(_clearDebris);
        listColumn.AddChild(headingRow);
        _filters = UiKit.Segmented(FilterLabels(new int[TrackingStationModel.FilterCount]), 0, index => FilterChosen?.Invoke((TrackingFilter)index));
        _filters.Name = "Filters";
        _filters.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foreach (var child in _filters.GetChildren())
        {
            if (child is Button b)
                b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        listColumn.AddChild(_filters);
        _rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _empty = UiKit.Text(TrackingStationModel.EmptyText, UiTheme.FontBody, UiTheme.TextDim);
        _empty.Name = "Empty";
        _rows.AddChild(_empty);
        _scroll = UiKit.Scroll(_rows);
        _scroll.Name = "List";
        _scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _scroll.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        listColumn.AddChild(_scroll);
        // Plan 484: which survey waypoints the map draws, and a way to drop the outline of the chosen contract.
        listColumn.AddChild(UiKit.HorizontalDivider());
        listColumn.AddChild(UiKit.Section(Txt.Get("#PERI_ts_missions")));
        _waypointFilter = UiKit.Segmented(new[] { TrackingWaypointRules.Label(WaypointFilter.All), TrackingWaypointRules.Label(WaypointFilter.Accepted), TrackingWaypointRules.Label(WaypointFilter.Off) },
            (int)WaypointFilter.Accepted, index => WaypointFilterChosen?.Invoke((WaypointFilter)index));
        _waypointFilter.Name = "WaypointFilter";
        _waypointFilter.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foreach (var child in _waypointFilter.GetChildren())
        {
            if (child is Button b)
                b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        listColumn.AddChild(_waypointFilter);
        // Plan 636: the contracts' places and orbits, one row each; a click focuses it.
        _missionRows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Name = "MissionRows" };
        _missionRows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        var missionScroll = UiKit.Scroll(_missionRows);
        missionScroll.Name = "MissionList";
        missionScroll.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        missionScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(110f));
        listColumn.AddChild(missionScroll);
        _clearHighlight = UiKit.ActionButton(Txt.Get("#PERI_ts_clear_highlight"), Txt.Get("#PERI_ts_stop_outlining_the_chosen_contract_s"));
        _clearHighlight.Name = "ClearHighlight";
        _clearHighlight.Visible = false;
        listColumn.AddChild(_clearHighlight);
        _listPanel = UiKit.Panel(listColumn);
        _listPanel.Name = "ListPanel";

        // Right: info.
        _infoBody = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _infoBody.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var titleRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        titleRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _infoTitle = UiKit.Text("", UiTheme.FontHeading);
        _infoTitle.Name = "InfoTitle";
        _infoTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _infoTitle.ClipText = true;
        // Plan 344: a click on the name (or the Rename button) edits it in place: Enter or a click away saves, Escape cancels.
        _infoTitle.MouseFilter = Control.MouseFilterEnum.Stop;
        _infoTitle.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _infoTitle.TooltipText = Txt.Get("#PERI_ts_click_to_rename");
        _infoTitle.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                RequestRename();
        };
        titleRow.AddChild(_infoTitle);
        _renameEdit = new LineEdit
        {
            Name = "RenameEdit",
            Visible = false,
            MaxLength = Periapsis.Sim.Presentation.VesselTypes.MaxNameLength,
            SelectAllOnFocus = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.ActionButtonHeight)),
        };
        _renameEdit.TextSubmitted += _ => EndRename(true);
        _renameEdit.FocusExited += () => EndRename(true);
        _renameEdit.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                EndRename(false);
                _renameEdit.AcceptEvent();
            }
        };
        titleRow.AddChild(_renameEdit);
        _renameButton = UiKit.ActionButton(Txt.Get("#PERI_ts_rename"), Txt.Get("#PERI_ts_rename_this_vessel"));
        _renameButton.Name = "Rename";
        _renameButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _renameButton.ClipText = false;
        _renameButton.CustomMinimumSize = new Vector2(UiTheme.Px(80f), UiTheme.Px(UiTheme.ActionButtonHeight));
        _renameButton.Pressed += RequestRename;
        titleRow.AddChild(_renameButton);
        var classPill = UiKit.Pill("", UiTheme.FontChip, active: false);
        _infoClass = classPill.Label;
        _infoClass.Name = "InfoClass";
        titleRow.AddChild(classPill.Pill);
        _infoBody.AddChild(titleRow);
        // Plan 344: the type selector, one toggle per type the player can give a craft; the chosen one is lit.
        _typeSection = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _typeSection.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _typeSection.AddChild(UiKit.Section(Txt.Get("#PERI_ts_vessel_type")));
        _typeFlow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _typeFlow.Name = "TypeSelector";
        _typeFlow.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _typeFlow.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var type in Periapsis.Sim.Presentation.VesselTypes.Choices)
        {
            var button = UiKit.ActionButton(VesselTypes.Label(type), Txt.Get("#PERI_ts_make_this_vessel_a_x", VesselTypes.Label(type)));
            button.Name = "Type_" + type;
            button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            button.ClipText = false;
            button.CustomMinimumSize = new Vector2(UiTheme.Px(66f), UiTheme.Px(UiTheme.ActionButtonHeight));
            var chosen = type;
            button.Pressed += () => TypeChosen?.Invoke(chosen);
            UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
            _typeFlow.AddChild(button);
            _typeButtons[type] = button;
        }
        _typeSection.AddChild(_typeFlow);
        _infoBody.AddChild(_typeSection);
        _infoBody.AddChild(UiKit.HorizontalDivider());
        _infoLines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _infoLines.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _infoBody.AddChild(_infoLines);
        _infoBody.AddChild(UiKit.HorizontalDivider());
        _fly = UiKit.ActionButton(Txt.Get("#PERI_ts_fly"), Txt.Get("#PERI_ts_take_control_of_this_vessel_and_go_t"));
        _fly.Name = "Fly";
        _recover = UiKit.ActionButton(Txt.Get("#PERI_ts_recover"), Txt.Get("#PERI_ts_take_the_vessel_home_its_crew_return"));
        _recover.Name = "Recover";
        _terminate = UiKit.ActionButton(Txt.Get("#PERI_ts_terminate"), Txt.Get("#PERI_ts_remove_the_vessel_from_the_game"));
        _terminate.Name = "Terminate";
        // Plan 416: the target, set from here for the vessel the player flies.
        _target = UiKit.ActionButton(Txt.Get("#PERI_ts_set_as_target"), Txt.Get("#PERI_ts_make_this_vessel_the_target_of_the_v"));
        _target.Name = "TargetBtn";
        _track = UiKit.ActionButton(Txt.Get("#PERI_ts_track"), Txt.Get("#PERI_ts_track_this_object_its_orbit_and_mass"));
        _track.Name = "TrackBtn";
        _track.Visible = false;
        _infoBody.AddChild(_fly);
        _infoBody.AddChild(_track);
        _infoBody.AddChild(_target);
        _infoBody.AddChild(_recover);
        _infoBody.AddChild(_terminate);
        _infoHint = UiKit.Text(Txt.Get("#PERI_ts_select_a_vessel_in_the_list_or_on_th"), UiTheme.FontBody, UiTheme.TextDim);
        _infoHint.Name = "InfoHint";
        _infoHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _infoHint.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StationInfoWidth - 2f * UiTheme.PanelPadding), 0);
        // Plan 1671: the column fills the panel's width whatever is shown; an unknown object (no type selector, no hint) shrank it to half the box.
        var infoColumn = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StationInfoWidth - 2f * UiTheme.PanelPadding), 0),
        };
        infoColumn.AddChild(_infoHint);
        infoColumn.AddChild(_infoBody);
        // Plan 640: the panel scrolls when the window is too short for the type selector and the buttons (plan 344/627 made it taller than a 648 px window, over the body strip and the warp bar).
        _infoColumn = infoColumn;
        _infoScroll = UiKit.Scroll(infoColumn);
        _infoPanel = UiKit.Panel(_infoScroll);
        _infoPanel.Name = "InfoPanel";
        _infoBody.Visible = false;

        // Plan 416: a body focused in the station: its name and the one thing to do with it, Set as target.
        var bodyColumn = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bodyColumn.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _bodyTitle = UiKit.Text("", UiTheme.FontHeading, UiTheme.MapTarget);
        _bodyTitle.Name = "BodyTitle";
        bodyColumn.AddChild(_bodyTitle);
        _bodyTarget = UiKit.ActionButton(Txt.Get("#PERI_ts_set_as_target"), Txt.Get("#PERI_ts_make_this_body_the_target_of_the_ves"));
        _bodyTarget.Name = "BodyTargetBtn";
        bodyColumn.AddChild(_bodyTarget);
        _bodyPanel = UiKit.Panel(bodyColumn);
        _bodyPanel.Name = "BodyPanel";
        _bodyPanel.Visible = false;

        // Plan 484: a survey waypoint selected in the station: its contract, its place in it, what to do, and the two things to do with it.
        var waypointColumn = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        waypointColumn.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _waypointTitle = UiKit.Text("", UiTheme.FontHeading, UiTheme.MapContract);
        _waypointTitle.Name = "WaypointTitle";
        _waypointTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _waypointTitle.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StationInfoWidth - 2f * UiTheme.PanelPadding), 0);
        waypointColumn.AddChild(_waypointTitle);
        _waypointStars = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Name = "WaypointStars" };
        _waypointStars.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        waypointColumn.AddChild(_waypointStars);
        _waypointSite = WaypointLine("WaypointSite", UiTheme.Text);
        waypointColumn.AddChild(_waypointSite);
        _waypointDescription = WaypointLine("WaypointDescription", UiTheme.TextDim);
        waypointColumn.AddChild(_waypointDescription);
        _waypointPlace = WaypointLine("WaypointPlace", UiTheme.TextDim);
        waypointColumn.AddChild(_waypointPlace);
        waypointColumn.AddChild(UiKit.HorizontalDivider());
        _waypointOpen = UiKit.ActionButton(Txt.Get("#PERI_ts_open_in_mission_control"), Txt.Get("#PERI_ts_go_to_this_contract_in_mission_contr"));
        _waypointOpen.Name = "WaypointOpen";
        waypointColumn.AddChild(_waypointOpen);
        _waypointTarget = UiKit.ActionButton(Txt.Get("#PERI_ts_set_as_target"), Txt.Get("#PERI_ts_make_this_waypoint_the_target_of_the"));
        _waypointTarget.Name = "WaypointTargetBtn";
        waypointColumn.AddChild(_waypointTarget);
        _waypointPanel = UiKit.Panel(waypointColumn);
        _waypointPanel.Name = "WaypointPanel";
        _waypointPanel.Visible = false;

        // Bottom: the bodies and the warp bar.
        _bodies = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _bodies.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _bodies.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _bodiesPanel = UiKit.Panel(_bodies);
        _bodiesPanel.Name = "BodiesPanel";
        _warpBar = new TimeWarpBar(rate => WarpRequested?.Invoke(rate));
        // Plan 692: the map's overlay switches, in the right-hand column under the info panels (the station has no tool rail).
        // Plan 1671 (owner): the station's top-right panel no longer offers the scanned-ground layers (the "Scanned Ore" globe toggle); the flight
        // map's rail lists them.
        Overlays = new OverlaysPanel { WindowKey = "overlays-station", Visible = false, Shows = e => !e.Id.StartsWith("scan:", StringComparison.Ordinal) };
    }

    /// <summary>Plan 692: the overlay switches (the same panel as the rail's Overlays tool); shown only while the map offers an overlay.</summary>
    public OverlaysPanel Overlays { get; }

    /// <summary>Raised when Space Centre is pressed.</summary>
    public event Action? BackRequested;

    /// <summary>Raised with the key of the row pressed.</summary>
    public event Action<string>? RowPressed;

    /// <summary>Raised with the filter pressed.</summary>
    public event Action<TrackingFilter>? FilterChosen;

    /// <summary>Raised with the id of the body pressed.</summary>
    public event Action<int>? BodyPressed;

    /// <summary>Plan 1582: raised when the clear-all-debris button is pressed.</summary>
    public event Action? ClearDebrisPressed;

    /// <summary>Plan 1582: the clear-all-debris button (the harness presses it).</summary>
    public Button ClearDebrisButton => _clearDebris;

    /// <summary>Raised with the text typed when a rename is saved (Enter or a click away); the controller decides whether it changes anything.</summary>
    public event Action<string>? RenameSubmitted;

    /// <summary>Raised with the type name (Ship, Probe, ...) a type button asks for.</summary>
    public event Action<string>? TypeChosen;

    /// <summary>Raised by the three action buttons.</summary>
    public event Action? FlyPressed;
    public event Action? RecoverPressed;
    public event Action? TerminatePressed;

    /// <summary>Plan 416: Set as target / Clear target was pressed, for the vessel (<see cref="TargetPressed"/>) or the focused body (<see cref="BodyTargetPressed"/>).</summary>
    public event Action? TargetPressed;

    /// <summary>Plan 688: Track / Stop tracking was pressed for the selected asteroid.</summary>
    public event Action? TrackPressed;

    /// <summary>Plan 688: the Track button (visible for an asteroid only).</summary>
    public Button TrackButton => _track;
    public event Action? BodyTargetPressed;

    /// <summary>Raised with the rate a step button of the warp bar asks for.</summary>
    public event Action<double>? WarpRequested;

    /// <summary>Plan 484: the waypoint filter's choice, the outline's Clear highlight, and the selected waypoint's two buttons.</summary>
    public event Action<WaypointFilter>? WaypointFilterChosen;
    public event Action? HighlightClearPressed;
    public event Action? OpenContractPressed;
    public event Action? WaypointTargetPressed;

    /// <summary>Plan 484: the waypoint panel's buttons and rows (the harness presses and reads them).</summary>
    public Button WaypointOpenButton => _waypointOpen;

    public Button WaypointTargetButton => _waypointTarget;

    public Button ClearHighlightButton => _clearHighlight;

    public HBoxContainer WaypointFilterRow => _waypointFilter;

    public bool WaypointPanelVisible => _waypointPanel.Visible;

    public PanelContainer WaypointPanel => _waypointPanel;

    /// <summary>The waypoint panel's lines as drawn (title, site, description, place), or empty while it is hidden.</summary>
    public IReadOnlyList<string> WaypointLines => _waypointPanel.Visible
        ? new[] { _waypointTitle.Text, _waypointSite.Text, _waypointDescription.Text, _waypointPlace.Text }
        : Array.Empty<string>();

    /// <summary>Stars drawn in the waypoint panel.</summary>
    public int WaypointStarCount { get; private set; }

    private Label WaypointLine(string name, Color colour)
    {
        var label = UiKit.Text("", UiTheme.FontCaption, colour);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StationInfoWidth - 2f * UiTheme.PanelPadding), 0);
        return label;
    }

    private VBoxContainer _missionRows = null!;
    private string _missionSignature = "\0";
    private readonly List<Button> _missionButtons = new();

    /// <summary>Plan 636: a row of the Missions list: a survey waypoint or a target orbit of a contract.</summary>
    public sealed record MissionRow(string Text, bool Orbit, int ContractId, int ParameterId, bool Selected, bool Vessel = false);

    /// <summary>Plan 636: raised with the row a click chose.</summary>
    public event Action<MissionRow>? MissionPicked;

    /// <summary>The buttons of the Missions list as drawn (for the harness).</summary>
    public IReadOnlyList<Button> MissionButtons => _missionButtons;

    /// <summary>Plan 636: shows the Missions list (rebuilt only when what it says changed).</summary>
    public void SetMissions(IReadOnlyList<MissionRow> rows)
    {
        var signature = string.Join("\n", rows.Select(r => (r.Selected ? "*" : "") + r.Text + "|" + r.ContractId + "|" + r.ParameterId));
        if (signature == _missionSignature)
            return;
        _missionSignature = signature;
        foreach (var child in _missionRows.GetChildren())
        {
            _missionRows.RemoveChild(child);
            child.QueueFree();
        }
        _missionButtons.Clear();
        if (rows.Count == 0)
        {
            _missionRows.AddChild(UiKit.Text(Txt.Get("#PERI_ts_no_contract_places_or_orbits"), UiTheme.FontCaption, UiTheme.TextDim));
            return;
        }
        foreach (var row in rows)
        {
            var button = UiKit.ActionButton((row.Selected ? "> " : "") + row.Text, row.Vessel ? Txt.Get("#PERI_ts_show_this_contract_s_stranded_vessel") : row.Orbit ? Txt.Get("#PERI_ts_show_this_contract_s_target_orbit") : Txt.Get("#PERI_ts_show_this_contract_s_waypoint"));
            button.ClipText = true;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            button.Alignment = HorizontalAlignment.Left;
            button.Name = (row.Vessel ? "MissionVessel_" : row.Orbit ? "MissionOrbit_" : "MissionWaypoint_") + row.ContractId + "_" + row.ParameterId;
            var captured = row;
            button.Pressed += () => MissionPicked?.Invoke(captured);
            _missionRows.AddChild(button);
            _missionButtons.Add(button);
        }
    }

    /// <summary>Plan 484: marks <paramref name="filter"/> chosen and shows Clear highlight while a contract is outlined.</summary>
    public void SetWaypointFilter(WaypointFilter filter, bool highlighted)
    {
        UiKit.SetSegment(_waypointFilter, (int)filter);
        _clearHighlight.Visible = highlighted;
    }

    /// <summary>Plan 484: shows the selected waypoint's panel (null hides it).</summary>
    public void SetWaypointPanel(TrackingWaypointView? view)
    {
        _waypointPanel.Visible = view is not null;
        if (view is null)
        {
            CallDeferred(nameof(Place));
            return;
        }
        _waypointTitle.Text = view.Title;
        _waypointSite.Text = view.Site;
        _waypointDescription.Text = view.Description;
        _waypointPlace.Text = view.Place;
        _waypointPlace.Visible = view.Place.Length > 0;
        if (WaypointStarCount != view.Stars || _waypointStars.GetChildCount() == 0)
        {
            foreach (var child in _waypointStars.GetChildren())
            {
                _waypointStars.RemoveChild(child);
                child.QueueFree();
            }
            _waypointStars.AddChild(UiKit.Stars(view.Stars, Periapsis.Sim.Contracts.ContractPrestigeRules.MaxStars, UiTheme.FontBody));
            WaypointStarCount = view.Stars;
        }
        _waypointTarget.Text = view.IsTarget ? Txt.Get("#PERI_ts_clear_target") : Txt.Get("#PERI_ts_set_as_target");
        SetAction(_waypointTarget, Txt.Get("#PERI_ts_make_this_waypoint_the_target_of_the"), view.TargetRefusal);
        CallDeferred(nameof(Place));
    }

    public Button BackButton => _back;
    public LineEdit RenameEdit => _renameEdit;
    public Button RenameButton => _renameButton;
    public Label InfoTitleLabel => _infoTitle;
    public IReadOnlyDictionary<string, Button> TypeButtons => _typeButtons;

    /// <summary>True while the name is being edited.</summary>
    public bool Editing => _editing;

    /// <summary>True while the type selector is shown.</summary>
    public bool TypeSelectorShown => _typeSection.Visible;

    /// <summary>The type whose button is lit, or null.</summary>
    public string? TypeLit { get; private set; }
    public Button FlyButton => _fly;

    /// <summary>Plan 416: the vessel's target button and the focused body's.</summary>
    public Button TargetButton => _target;

    public Button BodyTargetButton => _bodyTarget;

    /// <summary>The body panel's title as drawn, or "" while it is hidden.</summary>
    public string BodyPanelTitle => _bodyPanel.Visible ? _bodyTitle.Text : "";

    /// <summary>Plan 416: shows the focused body's panel (<paramref name="name"/> not null) with its target button, or hides it.</summary>
    public void SetBodyTarget(string? name, bool isTarget, string? refusal)
    {
        _bodyPanel.Visible = name is not null;
        if (name is null)
            return;
        _bodyTitle.Text = name;
        _bodyTarget.Text = isTarget ? Txt.Get("#PERI_ts_clear_target") : Txt.Get("#PERI_ts_set_as_target");
        SetAction(_bodyTarget, Txt.Get("#PERI_ts_make_this_body_the_target_of_the_ves"), refusal);
        CallDeferred(nameof(Place));
    }
    public Button RecoverButton => _recover;
    public Button TerminateButton => _terminate;
    public TimeWarpBar WarpBar => _warpBar;
    public ScrollContainer ListScroll => _scroll;
    public HBoxContainer FilterRow => _filters;
    public FlightMessages Notice => _notice;

    /// <summary>The body buttons by body id (the harness presses them).</summary>
    public IReadOnlyDictionary<int, Button> BodyButtons => _bodyButtons;

    /// <summary>The panels (the harness checks they neither clip nor overlap).</summary>
    public IReadOnlyList<Control> Panels => new Control[] { _top, _listPanel, _infoPanel, _bodiesPanel };

    /// <summary>The key of the row drawn as selected, or null.</summary>
    public string? SelectedKey => _selectedKey;

    /// <summary>The rows drawn, in order, with the button of each.</summary>
    public IReadOnlyDictionary<string, Button> RowButtons => _rowButtons;

    /// <summary>How many times the list was rebuilt (the harness checks it moves only on a change).</summary>
    public int RowRebuilds { get; private set; }

    /// <summary>The list's empty text while it shows one, else null.</summary>
    public string? EmptyText => _empty.Visible ? _empty.Text : null;

    /// <summary>The texts of the filter buttons, in order.</summary>
    public IReadOnlyList<string> FilterTexts
    {
        get
        {
            var texts = new List<string>();
            foreach (var child in _filters.GetChildren())
            {
                if (child is Button b)
                    texts.Add(b.Text);
            }
            return texts;
        }
    }

    /// <summary>The info panel's lines as drawn, caption to value.</summary>
    public IReadOnlyList<(string Caption, string Value)> InfoLinesShown
    {
        get
        {
            var shown = new List<(string, string)>();
            foreach (var (caption, label) in _lineLabels)
                shown.Add((caption, label.Text));
            return shown;
        }
    }

    /// <summary>The info panel's header, or null while no vessel is selected.</summary>
    public string? InfoTitleShown => _infoBody.Visible ? _infoTitle.Text : null;

    private static string[] FilterLabels(int[] counts)
    {
        var labels = new string[TrackingStationModel.FilterCount];
        for (var i = 0; i < labels.Length; i++)
            labels[i] = TrackingStationModel.FilterLabel((TrackingFilter)i, counts[i]);
        return labels;
    }

    public override void _Ready()
    {
        _root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _root.AddChild(_listPanel);
        _root.AddChild(_infoPanel);
        _root.AddChild(_bodyPanel);
        _root.AddChild(_waypointPanel);
        _root.AddChild(_bodiesPanel);
        _root.AddChild(Overlays);
        Overlays.Resized += Place;
        _root.AddChild(_top);
        _notice.ZIndex = 20; // plan 427: a toast is over the windows
        _root.AddChild(_notice);
        _root.AddChild(_warpBar);
        _back.Pressed += () => BackRequested?.Invoke();
        _fly.Pressed += () => FlyPressed?.Invoke();
        _recover.Pressed += () => RecoverPressed?.Invoke();
        _terminate.Pressed += () => TerminatePressed?.Invoke();
        _target.Pressed += () => TargetPressed?.Invoke();
        _track.Pressed += () => TrackPressed?.Invoke();
        _bodyTarget.Pressed += () => BodyTargetPressed?.Invoke();
        _clearHighlight.Pressed += () => HighlightClearPressed?.Invoke();
        _waypointOpen.Pressed += () => OpenContractPressed?.Invoke();
        _waypointTarget.Pressed += () => WaypointTargetPressed?.Invoke();
        _root.Resized += Place;
        foreach (var control in new Control[] { _top, _infoPanel, _bodyPanel, _waypointPanel, _bodiesPanel, _warpBar })
            control.Resized += Place;
        CallDeferred(nameof(Place));
    }

    /// <summary>Starts editing the name in place; nothing when the selected vessel cannot be renamed.</summary>
    public event Action? RenameRequested;

    /// <summary>Plan 627: the Rename button and a click on the name open the shared rename dialog (the controller's); with none listening, the name is edited in place.</summary>
    public void RequestRename()
    {
        if (!_canEdit || !_infoBody.Visible)
            return;
        if (RenameRequested is null)
            BeginRename();
        else
            RenameRequested.Invoke();
    }

    public void BeginRename()
    {
        if (!_canEdit || _editing || !_infoBody.Visible)
            return;
        _editing = true;
        _renameEdit.Text = _infoTitle.Text;
        _renameEdit.Visible = true;
        _infoTitle.Visible = false;
        _renameButton.Visible = false;
        _renameEdit.GrabFocus();
        _renameEdit.SelectAll();
    }

    /// <summary>Ends the edit: <paramref name="save"/> raises <see cref="RenameSubmitted"/> with the text, else the name is left as it was.</summary>
    public void EndRename(bool save)
    {
        if (!_editing)
            return;
        _editing = false;
        var text = _renameEdit.Text;
        _renameEdit.Visible = false;
        _infoTitle.Visible = true;
        _renameButton.Visible = _canEdit;
        if (_renameEdit.HasFocus())
            _renameEdit.ReleaseFocus();
        if (save)
            RenameSubmitted?.Invoke(text);
    }

    /// <summary>A click outside the name field while it is edited saves the name (a press on a button does not take the focus, so the field would never lose it by itself).</summary>
    public override void _Input(InputEvent @event)
    {
        if (_editing && @event is InputEventMouseButton { Pressed: true } press && !_renameEdit.GetGlobalRect().HasPoint(press.Position))
            EndRename(true);
    }

    /// <summary>Shows the universal time (the date line).</summary>
    public void SetClock(string text) => _clock.Text = text;

    /// <summary>Shows a notice for a few seconds.</summary>
    public void ShowNotice(string text) => _notice.Show(text, seconds: HubView.HubNoticeSeconds);

    /// <summary>Counts time for the notice.</summary>
    public void Tick(double deltaSeconds)
    {
        _notice.Tick(deltaSeconds);
        ScanMap?.Tick(deltaSeconds);
    }

    /// <summary>Plan 1404: the big scan map window (null until <see cref="BindScanMap"/>).</summary>
    public ScanMapWindow? ScanMap { get; private set; }

    /// <summary>Plan 1404: the top bar's Scan map button (null until <see cref="BindScanMap"/>).</summary>
    public Button? ScanMapButton { get; private set; }

    /// <summary>Plan 1404: adds the big scan map to the station (a button in the top bar opens the window, like the alarm clock's). Call once, after the view is in the tree.</summary>
    public void BindScanMap(Periapsis.Sim.Presentation.DemoFreePlaySession session)
    {
        if (ScanMap is not null)
            return;
        ScanMap = new ScanMapWindow(session) { DefaultToHomeBody = true }; // plan 1482: from the station the body list starts on the home body
        _root.AddChild(ScanMap);
        var button = UiKit.ActionButton(Txt.Get("#PERI_tool_scan_map"), Txt.Get("#PERI_ts_scan_map_what_the_scanners_have_cove"));
        button.Name = "ScanMapButton";
        button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(100f), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Pressed += () => ScanMap.Visible = !ScanMap.Visible;
        ScanMap.VisibilityChanged += () => UiKit.SetButtonLook(button, ScanMap.Visible ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        ScanMapButton = button;
        _topRow.AddChild(button);
        _topRow.MoveChild(button, _back.GetIndex());
        Place();
    }

    /// <summary>Writes the counts into the filter buttons and selects <paramref name="filter"/>.</summary>
    public void SetFilter(TrackingFilter? filter, int[] counts)
    {
        var labels = FilterLabels(counts);
        var i = 0;
        foreach (var child in _filters.GetChildren())
        {
            if (child is Button b && i < labels.Length)
                b.Text = labels[i++];
        }
        UiKit.SetSegment(_filters, filter is { } f ? (int)f : -1); // plan 1426: none lit when the Vessels window turned on several kinds
    }

    /// <summary>Rebuilds the list from <paramref name="rows"/> (already ordered and filtered); the row with <paramref name="selectedKey"/> is drawn selected.</summary>
    /// <param name="emptyText">What the list says when it has no rows.</param>
    public void SetRows(IReadOnlyList<TrackingRowView> rows, string? selectedKey, string emptyText)
    {
        RowRebuilds++;
        foreach (var button in _rowButtons.Values)
        {
            _rows.RemoveChild(button);
            button.QueueFree();
        }
        _rowButtons.Clear();
        _empty.Text = emptyText;
        _empty.Visible = rows.Count == 0;
        foreach (var row in rows)
        {
            var button = MakeRow(row);
            _rows.AddChild(button);
            _rowButtons[row.Key] = button;
        }
        _selectedKey = null;
        SetSelected(selectedKey);
    }

    private Button MakeRow(TrackingRowView row)
    {
        var button = UiKit.ActionButton("");
        button.Name = "Row_" + row.Key;
        button.ClipText = false;
        button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.StationRowHeight));
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var side = UiTheme.PxI(UiTheme.Gap * 1.5f);
        margin.AddThemeConstantOverride("margin_left", side);
        margin.AddThemeConstantOverride("margin_right", side);
        margin.AddThemeConstantOverride("margin_top", UiTheme.PxI(UiTheme.Gap * 0.5f));
        margin.AddThemeConstantOverride("margin_bottom", UiTheme.PxI(UiTheme.Gap * 0.5f));
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var title = UiKit.Text(row.Title, UiTheme.FontBody);
        title.Name = "Title";
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.ClipText = true;
        head.AddChild(title);
        if (row.Controlled)
        {
            var flying = UiKit.Pill(Txt.Get("#PERI_sim_controlled"), UiTheme.FontCaption, active: true);
            flying.Pill.Name = "ControlledPill";
            head.AddChild(flying.Pill);
        }
        var cls = UiKit.Pill(row.ClassText, UiTheme.FontCaption, active: false);
        cls.Pill.Name = "ClassPill";
        head.AddChild(cls.Pill);
        column.AddChild(head);
        var subtitle = UiKit.Text(row.Subtitle, UiTheme.FontCaption, UiTheme.TextDim);
        subtitle.Name = "Subtitle";
        column.AddChild(subtitle);
        margin.AddChild(column);
        button.AddChild(margin);
        var key = row.Key;
        button.Pressed += () => RowPressed?.Invoke(key);
        UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
        return button;
    }

    /// <summary>Draws the row with <paramref name="key"/> as selected (no event); null or a key that is not in the list selects none.</summary>
    public void SetSelected(string? key)
    {
        if (_selectedKey is { } old && _rowButtons.TryGetValue(old, out var oldButton))
            UiKit.SetButtonLook(oldButton, UiKit.ButtonLook.Idle);
        _selectedKey = key is not null && _rowButtons.ContainsKey(key) ? key : null;
        if (_selectedKey is { } now)
        {
            UiKit.SetButtonLook(_rowButtons[now], UiKit.ButtonLook.Active);
            ScrollTo(_rowButtons[now]);
        }
    }

    private void ScrollTo(Button button)
    {
        // Deferred: a row added this frame has no place until the container has laid out.
        Callable.From(() =>
        {
            // The list may have been rebuilt before this runs: a row that left the scroll container has nowhere to scroll to.
            if (!IsInstanceValid(button) || !IsInstanceValid(_scroll) || !_scroll.IsAncestorOf(button))
                return;
            _scroll.EnsureControlVisible(button);
        }).CallDeferred();
    }

    /// <summary>One button per body, in the order given, indented by depth (a moon under its planet).</summary>
    public void SetBodies(IReadOnlyList<(int Id, string Name, int Depth)> bodies)
    {
        foreach (var button in _bodyButtons.Values)
        {
            _bodies.RemoveChild(button);
            button.QueueFree();
        }
        _bodyButtons.Clear();
        foreach (var (id, name, depth) in bodies)
        {
            var button = UiKit.ActionButton((depth > 1 ? "· " : "") + name, Txt.Get("#PERI_ts_focus_x", name));
            button.Name = "Body_" + name;
            button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            button.ClipText = false;
            button.CustomMinimumSize = new Vector2(UiTheme.Px(70f), UiTheme.Px(UiTheme.ActionButtonHeight));
            var bodyId = id;
            button.Pressed += () => BodyPressed?.Invoke(bodyId);
            UiKit.SetButtonLook(button, UiKit.ButtonLook.Idle);
            _bodies.AddChild(button);
            _bodyButtons[id] = button;
        }
        CallDeferred(nameof(Place));
    }

    /// <summary>Draws the body with <paramref name="bodyId"/> as focused (-1: none).</summary>
    public void SetFocusedBody(int bodyId)
    {
        foreach (var pair in _bodyButtons)
            UiKit.SetButtonLook(pair.Value, pair.Key == bodyId ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>Writes the info panel, or shows the hint when <paramref name="info"/> is null.</summary>
    public void SetInfo(TrackingInfoView? info)
    {
        _infoBody.Visible = info is not null;
        _infoHint.Visible = info is null;
        // Plan 627: every vessel can be renamed; only a craft has a type to choose. Plan 699: an untracked rock ("Unknown Object", its button says Track) has no name to change
        // (the original renames a rock once it is tracked), and its Rename button cut the title off.
        _canEdit = info is not null && info.TrackText != "Track";
        if (!_canEdit && _editing)
            EndRename(false);
        _renameButton.Visible = _canEdit && !_editing;
        _infoTitle.MouseDefaultCursorShape = _canEdit ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        _infoTitle.TooltipText = _canEdit ? Txt.Get("#PERI_ts_click_to_rename") : "";
        _typeSection.Visible = info?.CurrentType is not null;
        TypeLit = info?.CurrentType;
        foreach (var pair in _typeButtons)
            UiKit.SetButtonLook(pair.Value, pair.Key == info?.CurrentType ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        if (info is null)
        {
            CallDeferred(nameof(Place));
            return;
        }
        _infoTitle.Text = info.Title;
        _infoClass.Text = info.ClassText;
        var signature = string.Join("|", info.Lines.Select(l => l.Caption));
        if (signature != _lineSignature)
        {
            _lineSignature = signature;
            foreach (var child in _infoLines.GetChildren())
            {
                _infoLines.RemoveChild(child);
                child.QueueFree();
            }
            _lineLabels.Clear();
            foreach (var (caption, value) in info.Lines)
            {
                Control row;
                Label label;
                if (caption == "Crew")
                {
                    // Plan 749: the crew is one long text (16+ names). Stacked and wrapped inside the panel's width, a single line widened the panel past the window.
                    var stack = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                    stack.AddChild(UiKit.Text(caption, UiTheme.FontCaption, UiTheme.TextDim));
                    label = UiKit.Text(value, UiTheme.FontBody, UiTheme.Text);
                    label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StationInfoWidth - 2f * UiTheme.PanelPadding), 0);
                    stack.AddChild(label);
                    row = stack;
                }
                else
                    (row, label) = UiKit.Row(caption, value);
                _infoLines.AddChild(row);
                _lineLabels.Add((caption, label));
            }
            CallDeferred(nameof(Place));
        }
        else
        {
            for (var i = 0; i < info.Lines.Count; i++)
            {
                if (_lineLabels[i].Value.Text != info.Lines[i].Value)
                {
                    _lineLabels[i].Value.Text = info.Lines[i].Value;
                    if (info.Lines[i].Caption == Txt.Get("#PERI_sim_ts_i_crew"))
                        CallDeferred(nameof(Place));
                }
            }
        }
        _track.Visible = info.TrackText is not null;
        if (info.TrackText is not null && _track.Text != info.TrackText)
            _track.Text = info.TrackText;
        _target.Text = info.IsTarget ? Txt.Get("#PERI_ts_clear_target") : Txt.Get("#PERI_ts_set_as_target");
        SetAction(_target, Txt.Get("#PERI_ts_make_this_vessel_the_target_of_the_v"), info.TargetRefusal);
        SetAction(_fly, Txt.Get("#PERI_ts_take_control_of_this_vessel_and_go_t"), info.FlyRefusal);
        SetAction(_recover, Txt.Get("#PERI_ts_take_the_vessel_home_its_crew_return"), info.RecoverRefusal);
        SetAction(_terminate, Txt.Get("#PERI_ts_remove_the_vessel_from_the_game"), info.TerminateRefusal);
    }

    private static void SetAction(Button button, string tooltip, string? refusal)
    {
        var look = refusal is null ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Disabled;
        UiKit.SetButtonLook(button, look);
        button.TooltipText = refusal ?? tooltip;
    }

    /// <summary>The panels' places: top bar and list on the left, info on the right, bodies and the warp bar along the bottom.</summary>
    public void Place()
    {
        if (_root is null || !IsInsideTree() || _placing)
            return;
        _placing = true;
        try
        {
            PlacePanels();
        }
        finally
        {
            _placing = false;
        }
    }

    private bool _placing;

    private void PlacePanels()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        var gap = UiTheme.Px(UiTheme.Gap);
        _top.Position = new Vector2(margin, margin);
        _top.Size = new Vector2(UiTheme.Px(UiTheme.StationPanelWidth), _top.GetCombinedMinimumSize().Y);

        _warpBar.Position = new Vector2(size.X - margin - _warpBar.Size.X, size.Y - margin - _warpBar.Size.Y);

        var bodiesWidth = Mathf.Max(UiTheme.Px(200f), size.X - _warpBar.Size.X - 3f * margin);
        _bodiesPanel.Size = new Vector2(bodiesWidth, 0);
        var bodiesHeight = _bodiesPanel.GetCombinedMinimumSize().Y;
        // A flow container's height depends on its width: ask again with the width fixed.
        _bodies.CustomMinimumSize = new Vector2(bodiesWidth - 2f * UiTheme.Px(UiTheme.PanelPadding), 0);
        bodiesHeight = Mathf.Max(bodiesHeight, _bodiesPanel.GetCombinedMinimumSize().Y);
        _bodiesPanel.Size = new Vector2(bodiesWidth, bodiesHeight);
        _bodiesPanel.Position = new Vector2(margin, size.Y - margin - bodiesHeight);

        var listTop = _top.Position.Y + _top.Size.Y + gap;
        var listBottom = _bodiesPanel.Position.Y - gap;
        _listPanel.Position = new Vector2(margin, listTop);
        _listPanel.Size = new Vector2(UiTheme.Px(UiTheme.StationPanelWidth), Mathf.Max(UiTheme.Px(120f), listBottom - listTop));

        var infoWidth = UiTheme.Px(UiTheme.StationInfoWidth);
        // Plan 692: the overlay switches are the top of the right-hand column (unless the player moved the window); the vessel panels sit under them and give up that height.
        var columnTop = margin;
        if (Overlays.Visible && !Overlays.Moved)
        {
            Overlays.Size = new Vector2(infoWidth, 0);
            Overlays.Size = new Vector2(infoWidth, Overlays.GetCombinedMinimumSize().Y);
            Overlays.Position = new Vector2(size.X - margin - infoWidth, margin);
            columnTop = (float)(margin + Overlays.Size.Y + gap);
        }
        // Plan 1391: the alarm clock window, left of the right-hand column (unless the player moved it).
        // Plan 1808 pass A: every mod window of the station (the clock's among them) gets the same placement, when it is shown and the player has not moved it.
        if (_modWindows is not null)
        {
            foreach (var window in _modWindows.Windows)
            {
                if (window is not DraggablePanel { Visible: true, Moved: false } alarmWindow)
                    continue;
                alarmWindow.Size = new Vector2(alarmWindow.Size.X, 0);
                alarmWindow.Position = new Vector2(size.X - margin - infoWidth - gap - alarmWindow.Size.X, margin);
            }
        }
        _infoScroll.CustomMinimumSize = Vector2.Zero;
        _infoPanel.Size = new Vector2(infoWidth, 0);
        var chrome = _infoPanel.GetCombinedMinimumSize().Y - _infoScroll.GetCombinedMinimumSize().Y;
        var contentHeight = _infoColumn.GetCombinedMinimumSize().Y;
        var room = _bodiesPanel.Position.Y - gap - columnTop - chrome;
        _infoScroll.CustomMinimumSize = new Vector2(0, Mathf.Max(UiTheme.Px(120f), Mathf.Min(contentHeight, room)));
        _infoPanel.Size = new Vector2(infoWidth, 0);
        _infoPanel.Size = new Vector2(infoWidth, _infoPanel.GetCombinedMinimumSize().Y);
        _infoPanel.Position = new Vector2(size.X - margin - infoWidth, columnTop);
        _bodyPanel.Size = new Vector2(infoWidth, 0);
        _bodyPanel.Size = new Vector2(infoWidth, _bodyPanel.GetCombinedMinimumSize().Y);
        _bodyPanel.Position = new Vector2(size.X - margin - infoWidth, columnTop + _infoPanel.Size.Y + gap);
        _waypointPanel.Size = new Vector2(infoWidth, 0);
        _waypointPanel.Size = new Vector2(infoWidth, _waypointPanel.GetCombinedMinimumSize().Y);
        _waypointPanel.Position = new Vector2(size.X - margin - infoWidth, columnTop + _infoPanel.Size.Y + gap);

        // Plan 477: the bottom left corner, above the body strip (it was the middle of the bottom edge).
        _notice.GrowUp = true;
        _notice.Position = new Vector2(margin, size.Y - margin - bodiesHeight - gap);
    }
}
