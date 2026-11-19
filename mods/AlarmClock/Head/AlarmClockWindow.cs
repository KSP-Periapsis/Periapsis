// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Periapsis.Mod.AlarmClock;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The alarm clock window (plan 1391), the counterpart of the original's alarm clock app: the game's alarms in time order (type, title, countdown, date, vessel) with Switch (take control of the
/// alarm's vessel), Dismiss (acknowledge a fired one), Edit and Delete, and a form to make one: a manual alarm (a time and a title, optionally a vessel), a manoeuvre alarm (a node, a margin, the margin from
/// the burn's start or from the node), or a sphere-of-influence, apoapsis or periapsis alarm for any vessel. It reads and changes <see cref="AlarmClockSession.Alarms"/> only; the words and rules are the
/// sim's (<see cref="AlarmTexts"/>, <see cref="AlarmClock"/>). A movable window (<see cref="DraggablePanel"/>, key <c>alarms</c>) shared by the flight's tool rail (flight and map) and the tracking station.
/// <para>
/// This window is also the reference for how a mod's window is built (plan 1808 pass B). It is a Godot control made by the mod's head (<see cref="AlarmClockHead"/>), once per screen; it reads
/// the mod's state through the mod's own accessors and never through a core field. Each part of the window says what it does and why, so a mod author can copy the pattern.
/// </para>
/// </summary>
public sealed partial class AlarmClockWindow : DraggablePanel
{
    /// <summary>Tallest the list grows before it scrolls, in unscaled pixels. [H] our choice (the messages list's own 420).</summary>
    public const float MaxListHeight = 300f;

    /// <summary>Height reserved per row when sizing the list, in unscaled pixels. [H] our choice.</summary>
    public const float RowHeightEstimate = 96f;

    /// <summary>The alarm types the flight's form offers (every type: a manual alarm, a manoeuvre, a sphere-of-influence change, an apsis and a transfer window).</summary>
    private static readonly AlarmType[] FlightFormTypes = { AlarmType.Raw, AlarmType.Maneuver, AlarmType.Soi, AlarmType.Apoapsis, AlarmType.Periapsis, AlarmType.TransferWindow };

    // Plan 1566: every scene's form can set a transfer-window alarm (home body to another planet); the space centre (the window with a Warp to handler) has no vessel or plan to make the others from.
    /// <summary>The alarm types the space centre's form offers: a manual alarm and a transfer window (the two that need no vessel or plan).</summary>
    private static readonly AlarmType[] HubFormTypes = { AlarmType.Raw, AlarmType.TransferWindow };

    /// <summary>The types this window's form offers (<see cref="FlightFormTypes"/> or <see cref="HubFormTypes"/>), chosen once in the constructor.</summary>
    private readonly AlarmType[] FormTypes;

    /// <summary>The destination choice of the transfer-window form (the planets the window can lead to).</summary>
    private readonly OptionButton _destination;

    /// <summary>The row that holds <see cref="_destination"/> (shown only for a transfer-window alarm).</summary>
    private readonly HBoxContainer _destinationRow;

    /// <summary>The body id of each entry of <see cref="_destination"/>, in the same order (a choice is read back as an id).</summary>
    private readonly List<int> _destinationIds = new();

    /// <summary>The flight session the window reads and changes (its clock, its vessels, its manoeuvre plan).</summary>
    private readonly DemoFreePlaySession _session;

    /// <summary>What the Switch button does with a vessel index (the screen's own rule: take control in flight, select at the station).</summary>
    private readonly Func<int, string?> _switchTo;

    /// <summary>True when the window sits outside the flight (the space centre or the station): Switch then goes to the last flown craft's flight.</summary>
    private readonly bool _outsideFlight;

    /// <summary>Warps the clock to an alarm (the space centre only); null where the screen has no warp, and then no row gets a Warp to button.</summary>
    private readonly Func<Alarm, string?>? _warpTo;

    /// <summary>The Warp to button of each row that has one, by alarm id (rebuilt with the rows).</summary>
    private readonly Dictionary<long, Button> _warpButtons = new();

    /// <summary>The header line above the list: how many alarms and how many fired.</summary>
    private readonly Label _header;

    /// <summary>The line shown when there are no alarms at all.</summary>
    private readonly Label _empty;

    /// <summary>The column of rows inside <see cref="_scroll"/>.</summary>
    private readonly VBoxContainer _rows;

    /// <summary>The scroll box the rows sit in (it grows with the list, up to <see cref="MaxListHeight"/>).</summary>
    private readonly ScrollContainer _scroll;

    /// <summary>The row of type buttons (a segmented control) that chooses what the form makes.</summary>
    private readonly HBoxContainer _typeRow;

    /// <summary>The title box of the form.</summary>
    private readonly LineEdit _title;

    /// <summary>The time box of the form (a delay for a manual alarm, a margin for the others).</summary>
    private readonly LineEdit _time;

    /// <summary>The caption before the time box ("In" or "Margin"), which changes with the type.</summary>
    private readonly Label _timeCaption;

    /// <summary>The vessel choice of the form (the vessel the alarm is about).</summary>
    private readonly OptionButton _vessel;

    /// <summary>The manoeuvre node choice of the form (the nodes of the plan).</summary>
    private readonly OptionButton _node;

    /// <summary>The "margin from the burn's start" check box of the form (a manoeuvre alarm only).</summary>
    private readonly CheckBox _burn;

    /// <summary>The Add (or, while editing, Save) button.</summary>
    private readonly Button _add;

    /// <summary>The button that stops an edit and goes back to making a new alarm (shown only while editing).</summary>
    private readonly Button _cancelEdit;

    /// <summary>The line under the form that says why an alarm was not made.</summary>
    private readonly Label _status;

    /// <summary>The heading of the form ("NEW ALARM" or "EDIT ALARM").</summary>
    private readonly Label _formHeading;

    /// <summary>The row that holds <see cref="_vessel"/> (hidden for the types that have no vessel).</summary>
    private readonly HBoxContainer _vesselRow;

    /// <summary>The row that holds <see cref="_node"/> (shown only for a manoeuvre alarm).</summary>
    private readonly HBoxContainer _nodeRow;

    /// <summary>The ids of the rows as drawn, in the order they are drawn (time order).</summary>
    private readonly List<long> _ids = new();

    /// <summary>The session's vessel index of each entry of <see cref="_vessel"/>, in the same order (-1 for "no vessel").</summary>
    private readonly List<int> _vesselIndices = new();

    /// <summary>The widgets of each row by alarm id: the countdown, the Switch and Dismiss buttons (null when the row has none), Edit, Delete and the title.</summary>
    private readonly Dictionary<long, (Label Count, Button? Switch, Button? Dismiss, Button Edit, Button Delete, Label Title)> _widgets = new();

    /// <summary>The type the form makes now (also the type of the alarm being edited, while editing).</summary>
    private AlarmType _type = AlarmType.Raw;

    /// <summary>The id of the alarm being edited, or 0 when the form makes a new one.</summary>
    private long _editing;

    /// <summary>The signature of the rows last drawn; a refresh that finds the same signature redraws nothing.</summary>
    private string _shown = "";

    /// <summary>True when the rows must be rebuilt at the next refresh (the clock changed, or the window was just shown).</summary>
    private bool _dirty = true;

    /// <summary>Seconds since the countdown texts were last updated (the throttle of <see cref="_Process"/>).</summary>
    private double _sinceTick;

    /// <summary>The clock of the session (the mod's state, read through the mod's accessor, never a core field).</summary>
    private AlarmClock Clock => _session.Alarms();

    /// <summary>
    /// Makes the window for one screen. The screen decides three things: which types the form offers (the warp handler selects the space centre's short list), whether Switch takes
    /// control (flight) or only selects (station), and whether there is a Warp to button (the space centre).
    /// </summary>
    /// <param name="session">The session whose clock, vessels and manoeuvre plan the window shows.</param>
    /// <param name="switchTo">What the Switch button does with a vessel index: take control of it (flight) or select it (the station); returns why not, or null.</param>
    /// <param name="warpTo">Plan 1566: when given (the space centre), each alarm that has not fired gets a Warp to button that calls it with the alarm; returns why not, or null.</param>
    /// <param name="outsideFlight">Plan 1654: the window is at the space centre or the tracking station, where no craft is flown: Switch to the last flown craft goes to its flight.</param>
    public AlarmClockWindow(DemoFreePlaySession session, Func<int, string?> switchTo, Func<Alarm, string?>? warpTo = null, bool outsideFlight = false)
    {
        // Step 1: keep the callbacks the screen gave. The window calls them on a button press and never knows which screen it is on.
        _session = session;
        _switchTo = switchTo;
        _outsideFlight = outsideFlight;
        _warpTo = warpTo;
        // Step 2: the screen with a warp handler gets the short list of types (the space centre has no vessel or plan to make the others from).
        FormTypes = warpTo is null ? FlightFormTypes : HubFormTypes;
        // Step 3: the window is a panel that takes the mouse (so a click on it does not reach the scene under it), and starts hidden; the head shows it when the player opens it.
        MouseFilter = MouseFilterEnum.Stop;
        // Step 4: the key the movable window keeps its place under, per game (plan 363), and the name the harness finds it by.
        WindowKey = "alarms"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "AlarmClockWindow";
        // Step 5: the shared panel look and the width every window has; the height follows the content.
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth), 0);

        // Step 6: the content is one column, from the title bar down to the buttons, in the order the player reads it.
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_al_alarm_clock"), out _));
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        _empty = UiKit.Text(Txt.Get("#PERI_al_no_alarms"), UiTheme.FontBody, UiTheme.TextDim);
        _empty.Name = "Empty";
        column.AddChild(_empty);
        // Step 7: the list of rows sits in a scroll box, so a long list scrolls instead of pushing the form off the screen.
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(RowHeightEstimate));
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        column.AddChild(UiKit.HorizontalDivider());

        // Step 8: the form: a heading, then the type buttons (one per type the screen offers), then the fields the type needs.
        _formHeading = UiKit.Section(Txt.Get("#PERI_al_new_alarm"));
        _formHeading.Name = "FormHeading";
        column.AddChild(_formHeading);
        var labels = new List<string>();
        foreach (var type in FormTypes)
            labels.Add(AlarmClock.TypeLabel(type));
        _typeRow = UiKit.Segmented(labels, 0, i => SetType(FormTypes[i]));
        _typeRow.Name = "TypeRow";
        _typeRow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_typeRow);
        // Step 9: the title box. Enter in it adds the alarm, the same as the Add button.
        _title = new LineEdit { Name = "AlarmTitle", PlaceholderText = Txt.Get("#PERI_al_title"), MaxLength = 80, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _title.TextSubmitted += _ => OnAdd();
        column.AddChild(_title);
        // Step 10: the time box and its caption share a form row; the caption changes with the type (see SetType).
        _time = new LineEdit { Name = "AlarmTime", SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = Txt.Get("#PERI_al_seconds_or_like_5m_1h_30m_2d") };
        _time.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _time.TextSubmitted += _ => OnAdd();
        var timeRow = UiKit.FormRow(Txt.Get("#PERI_al_in"), _time);
        _timeCaption = (Label)timeRow.GetChild(0);
        column.AddChild(timeRow);
        // Step 11: the vessel, destination and node choices each sit in their own row; SetType shows only the rows the type uses.
        _vessel = new OptionButton { Name = "AlarmVessel", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, ClipText = true, TooltipText = Txt.Get("#PERI_al_the_vessel_the_alarm_is_about") };
        _vesselRow = UiKit.FormRow(Txt.Get("#PERI_al_vessel"), _vessel);
        column.AddChild(_vesselRow);
        _destination = new OptionButton { Name = "AlarmDestination", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, ClipText = true, TooltipText = Txt.Get("#PERI_al_the_planet_the_transfer_window_leads_to") };
        _destinationRow = UiKit.FormRow(Txt.Get("#PERI_al_destination"), _destination);
        _destinationRow.Visible = false;
        column.AddChild(_destinationRow);
        _node = new OptionButton { Name = "AlarmNode", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, ClipText = true, TooltipText = Txt.Get("#PERI_al_the_manoeuvre_node_of_the_plan") };
        _nodeRow = UiKit.FormRow(Txt.Get("#PERI_al_node"), _node);
        column.AddChild(_nodeRow);
        // Step 12: the burn check. Its tooltip is a literal English line in the code, not a string key (the one text of the window that does not go through the table).
        _burn = new CheckBox { Name = "AlarmBurnMargin", Text = Txt.Get("#PERI_al_margin_from_the_burn_s_start"), ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = "On: the margin counts back from when the burn starts (half the burn before the node). Off: from the node." };
        column.AddChild(_burn);
        // Step 13: the status line under the form wraps (a long reason must not run past the window's edge).
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Warning);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding), 0);
        column.AddChild(_status);
        // Step 14: the buttons: Add, and a Cancel that only shows while an edit is open.
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _add = UiKit.ActionButton(Txt.Get("#PERI_al_add_alarm"), Txt.Get("#PERI_al_set_the_alarm"));
        _add.Name = "AddAlarm";
        _add.Pressed += OnAdd;
        _cancelEdit = UiKit.ActionButton("Cancel", Txt.Get("#PERI_al_stop_editing"));
        _cancelEdit.Name = "CancelEdit";
        _cancelEdit.Visible = false;
        _cancelEdit.Pressed += () => BeginEdit(0);
        buttons.AddChild(_add);
        buttons.AddChild(_cancelEdit);
        column.AddChild(buttons);
        AddChild(column);

        // Step 15: the form starts as a new raw (manual) alarm; and each time the window is shown, its rows are rebuilt from the clock (the clock may have changed while hidden).
        SetType(AlarmType.Raw);
        VisibilityChanged += () =>
        {
            if (Visible)
            {
                _dirty = true;
                Refresh();
            }
        };
    }

    /// <summary>
    /// Godot calls this when the window joins the scene tree. The window subscribes to the clock's change event here (not in the constructor), so a window that is built but never shown
    /// listens to nothing; <see cref="_ExitTree"/> takes the subscription back.
    /// </summary>
    public override void _EnterTree()
    {
        // Step 1: the base class does the scene-tree bookkeeping first.
        base._EnterTree();
        // Step 2: listen for changes to the clock (an alarm added, fired, edited or removed), so the rows follow it.
        _session.Alarms().Changed += OnChanged;
        // Step 3: the next refresh rebuilds the rows, since the clock may have changed since the window was last in the tree.
        _dirty = true;
    }

    /// <summary>
    /// Godot calls this when the window leaves the scene tree. It removes the subscription made in <see cref="_EnterTree"/>, so the clock does not keep a window that was freed.
    /// </summary>
    public override void _ExitTree()
    {
        // Step 1: the base class does the scene-tree bookkeeping first.
        base._ExitTree();
        // Step 2: stop listening; a freed window must not be called back by the clock.
        _session.Alarms().Changed -= OnChanged;
    }

    /// <summary>The clock's change event: the rows are stale. Redraws now when the window is shown, otherwise at its next show.</summary>
    private void OnChanged()
    {
        // Step 1: mark the rows stale whether or not the window is visible.
        _dirty = true;
        // Step 2: a hidden window redraws when it is next shown (the visibility handler), so only a visible one redraws now.
        if (Visible)
            Refresh();
    }

    /// <summary>
    /// Godot calls this every frame. It updates the countdown texts of the rows, but only every so often: a countdown shows whole seconds (or coarser), so a frame-rate update would
    /// only cost time. The period is the clock's own UI update period, never less than 0.05 s.
    /// </summary>
    /// <param name="delta">The seconds since the last frame.</param>
    public override void _Process(double delta)
    {
        // Step 1: a hidden window has nothing to show, so it costs nothing.
        if (!Visible)
            return;
        // Step 2: add the frame time and wait until the update period has passed (the clock's period, but at least 0.05 s).
        _sinceTick += delta;
        if (_sinceTick < Math.Max(0.05, Clock.Settings.UiUpdatePeriod))
            return;
        _sinceTick = 0.0;
        // Step 3: the countdown of each row is recomputed from the universal time now (the rows are not rebuilt, only their countdown text changes).
        var now = _session.UniversalTime;
        foreach (var id in _ids)
        {
            // Step 3a: a row whose alarm is gone (removed since the last redraw) is skipped; the next refresh drops the row.
            if (Clock.Find(id) is { } alarm && _widgets.TryGetValue(id, out var w))
                w.Count.Text = CountdownLine(alarm, now);
        }
    }

    // ---- what the harness reads ------------------------------------------------------------------------------------------------------

    /// <summary>The header line as drawn.</summary>
    public string HeaderText => _header.Text;

    /// <summary>How many rows are drawn.</summary>
    public int RowCount => _ids.Count;

    /// <summary>The ids of the rows as drawn, in time order.</summary>
    public IReadOnlyList<long> RowIds => _ids;

    /// <summary>The title line of a row, or null.</summary>
    /// <param name="id">The alarm's id.</param>
    public string? TitleOf(long id) => _widgets.TryGetValue(id, out var w) ? w.Title.Text : null;

    /// <summary>The countdown line of a row, or null.</summary>
    /// <param name="id">The alarm's id.</param>
    public string? CountdownOf(long id) => _widgets.TryGetValue(id, out var w) ? w.Count.Text : null;

    /// <summary>The Switch button of a row (null for an alarm without a vessel), or null.</summary>
    /// <param name="id">The alarm's id.</param>
    public Button? SwitchButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Switch : null;

    /// <summary>The Warp to button of a row (null without a warp handler or once the alarm fired), or null.</summary>
    /// <param name="id">The alarm's id.</param>
    public Button? WarpButtonFor(long id) => _warpButtons.TryGetValue(id, out var b) ? b : null;

    /// <summary>The Dismiss button of a row (null unless it fired and is not acknowledged), or null.</summary>
    /// <param name="id">The alarm's id.</param>
    public Button? DismissButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Dismiss : null;

    /// <summary>The Edit button of a row.</summary>
    /// <param name="id">The alarm's id.</param>
    public Button? EditButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Edit : null;

    /// <summary>The Delete button of a row.</summary>
    /// <param name="id">The alarm's id.</param>
    public Button? DeleteButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Delete : null;

    /// <summary>The title box of the form.</summary>
    public LineEdit TitleField => _title;

    /// <summary>The time box of the form (a delay for a manual alarm, a margin for the others).</summary>
    public LineEdit TimeField => _time;

    /// <summary>The vessel choice of the form.</summary>
    public OptionButton VesselChoice => _vessel;

    /// <summary>The manoeuvre node choice of the form.</summary>
    public OptionButton NodeChoice => _node;

    /// <summary>The "margin from the burn's start" box of the form.</summary>
    public CheckBox BurnCheck => _burn;

    /// <summary>The Add (or Save) button.</summary>
    public Button AddButton => _add;

    /// <summary>The line under the form (why an alarm was not made).</summary>
    public string StatusText => _status.Text;

    /// <summary>The type the form makes.</summary>
    public AlarmType FormType => _type;

    /// <summary>The id of the alarm being edited, or 0.</summary>
    public long EditingId => _editing;

    /// <summary>The type buttons of the form, in <see cref="AlarmType"/> order.</summary>
    /// <param name="type">The type whose button is wanted (the buttons follow the screen's own list of types).</param>
    public Button TypeButton(AlarmType type) => (Button)_typeRow.GetChild(Array.IndexOf(FormTypes, type));

    // ---- the form --------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Chooses what the form makes. It shows the fields that type needs (a node for a manoeuvre, a destination for a transfer window, a vessel for the rest but a manual alarm
    /// without one), sets the default time for the type, and refills the choices.
    /// </summary>
    /// <param name="type">The type to make; a type this screen does not offer falls back to a manual alarm.</param>
    public void SetType(AlarmType type)
    {
        // Step 1: a type this screen cannot make (an alarm edited from another scene's list) falls back to the manual alarm, so the form is always valid.
        if (Array.IndexOf(FormTypes, type) < 0)
            type = AlarmType.Raw; // an alarm this window cannot make (edited from another scene's list)
        _type = type;
        // Step 2: the segmented control shows the chosen type as selected (the index in this screen's list, not in AlarmType).
        UiKit.SetSegment(_typeRow, Array.IndexOf(FormTypes, type));
        // Step 3: the time caption and tooltip say what the number means for this type: a delay from now for a manual alarm, a margin before the event otherwise.
        var raw = type == AlarmType.Raw;
        _timeCaption.Text = raw ? Txt.Get("#PERI_al_in") : Txt.Get("#PERI_al_margin");
        _time.TooltipText = raw ? Txt.Get("#PERI_al_how_long_from_now_seconds_or_like_5m") : Txt.Get("#PERI_al_how_long_before_the_event_the_alarm");
        // Step 4: the time box starts with the clock's default for this type (the settings hold one default per kind of alarm).
        _time.Text = AlarmTexts.FormatEditable(raw ? Clock.Settings.DefaultRawTime : type == AlarmType.Maneuver ? Clock.Settings.DefaultManeuverMargin : Clock.Settings.DefaultEventMargin);
        // Step 5: show only the rows this type uses (the manoeuvre rows for a manoeuvre, a destination for a window, a vessel for all but these two).
        _nodeRow.Visible = type == AlarmType.Maneuver;
        _burn.Visible = type == AlarmType.Maneuver;
        _vesselRow.Visible = type is not (AlarmType.Maneuver or AlarmType.TransferWindow);
        _destinationRow.Visible = type == AlarmType.TransferWindow;
        // Step 6: an old reason from the last try does not stay under the new form.
        _status.Text = "";
        // Step 7: refill the three choices from the session now, since the vessels, nodes and destinations change while the window is open.
        FillVessels();
        FillNodes();
        FillDestinations();
    }

    /// <summary>Refills the destination choice with the planets a transfer window can lead to, keeping the chosen one when it is still offered.</summary>
    private void FillDestinations()
    {
        // Step 1: remember which planet was chosen, so a refill does not move the choice.
        var selected = _destination.Selected >= 0 && _destination.Selected < _destinationIds.Count ? _destinationIds[_destination.Selected] : -1;
        _destination.Clear();
        _destinationIds.Clear();
        // Step 2: one entry per destination the session offers, with its body's name; the id is kept beside it (the entry's text is not an id).
        foreach (var id in _session.TransferDestinations())
        {
            _destination.AddItem(_session.AlarmBodyNameOf(id));
            _destinationIds.Add(id);
        }
        // Step 3: select the old choice when it is still there, else the first planet (so the box never shows nothing).
        var at = _destinationIds.IndexOf(selected);
        if (at >= 0)
            _destination.Select(at);
        else if (_destination.ItemCount > 0)
            _destination.Select(0);
    }

    /// <summary>The destination choice of the form (a transfer-window alarm).</summary>
    public OptionButton DestinationChoice => _destination;

    /// <summary>
    /// Refills the vessel choice: "no vessel" for a manual alarm, then every vessel of the flight (a flag or a ground fixture is left out). The choice keeps the vessel it had when
    /// that vessel is still listed, and otherwise picks the craft the player flies.
    /// </summary>
    private void FillVessels()
    {
        // Step 1: remember the vessel the player chose (by its session index, not by its row), so the refill keeps it.
        var selectedIndex = _vessel.Selected >= 0 && _vessel.Selected < _vesselIndices.Count ? _vesselIndices[_vessel.Selected] : -1;
        _vessel.Clear();
        _vesselIndices.Clear();
        // Step 2: a manual alarm may name no vessel, so the first entry is "no vessel" (index -1); the other types must name one.
        if (_type == AlarmType.Raw)
        {
            _vessel.AddItem(Txt.Get("#PERI_al_no_vessel"));
            _vesselIndices.Add(-1);
        }
        // Step 3: the vessels of the flight, except the flags and the ground fixtures (they have no orbit to alarm on). A craft the player controls says so in its name.
        foreach (var row in _session.VesselList())
        {
            if (row.Kind is Periapsis.Sim.World.VesselKind.Flag or Periapsis.Sim.World.VesselKind.GroundFixture)
                continue;
            _vessel.AddItem(row.IsControlled ? Txt.Get("#PERI_al_x_controlled", row.Name) : row.Name);
            _vesselIndices.Add(row.Index);
        }
        // Step 4: put the choice back on the old vessel when it is still listed; else on the primary craft (or the first entry for a manual alarm).
        var at = _vesselIndices.IndexOf(selectedIndex);
        if (at >= 0)
            _vessel.Select(at);
        else if (_vessel.ItemCount > 0)
            _vessel.Select(_type == AlarmType.Raw ? 0 : Math.Min(Math.Max(0, _vesselIndices.IndexOf(DemoFreePlaySession.PrimaryVesselIndex)), _vessel.ItemCount - 1));
    }

    /// <summary>Refills the node choice with the manoeuvre nodes of the plan: each line gives its number, the time to it and its delta-v. The choice keeps its place.</summary>
    private void FillNodes()
    {
        // Step 1: remember the chosen node by its position; the plan's nodes are kept in time order, so a position is stable while the plan is unchanged.
        var selected = _node.Selected;
        _node.Clear();
        var plan = _session.ManoeuvrePlan;
        // Step 2: one line per node: its number, how far off it is, and the size of its burn (the magnitude of the three delta-v parts).
        for (var i = 0; i < plan.Count; i++)
        {
            var node = plan.Nodes[i];
            var dv = Math.Sqrt(node.DeltaVPrograde * node.DeltaVPrograde + node.DeltaVNormal * node.DeltaVNormal + node.DeltaVRadial * node.DeltaVRadial);
            _node.AddItem(Txt.Get("#PERI_al_node_line", (i + 1).ToString(CultureInfo.InvariantCulture), HudText.FormatSpan(node.UniversalTime - _session.UniversalTime), HudText.FormatSpeed(dv)));
        }
        // Step 3: keep the old position when there is still a node there (clamped to the list), so a plan that shrank does not leave the choice past the end.
        if (_node.ItemCount > 0)
            _node.Select(Math.Clamp(selected, 0, _node.ItemCount - 1));
    }

    /// <summary>The session's vessel index of the chosen vessel, or -1 when no vessel is chosen (a manual alarm with "no vessel").</summary>
    private int ChosenVesselIndex => _vessel.Selected >= 0 && _vessel.Selected < _vesselIndices.Count ? _vesselIndices[_vessel.Selected] : -1;

    /// <summary>Loads an alarm into the form to change (0: back to making a new one).</summary>
    /// <param name="id">The alarm to edit, or 0 to make a new one.</param>
    public void BeginEdit(long id)
    {
        // Step 1: an edit starts with no reason line.
        _status.Text = "";
        // Step 2: no alarm to edit (0, or one that is gone): back to the new-alarm form, with the type the player last chose.
        if (id == 0 || Clock.Find(id) is not { } alarm)
        {
            _editing = 0;
            _formHeading.Text = "NEW ALARM";
            _add.Text = Txt.Get("#PERI_al_add_alarm");
            _cancelEdit.Visible = false;
            _typeRow.Visible = true;
            _title.Text = "";
            SetType(_type);
            return;
        }
        // Step 3: an edit keeps the alarm's own type; the type buttons are hidden, since a type cannot be changed by editing.
        _editing = id;
        _formHeading.Text = Txt.Get("#PERI_al_edit_alarm");
        _add.Text = Txt.Get("#PERI_pause_save");
        _cancelEdit.Visible = true;
        _typeRow.Visible = false;
        _type = alarm.Type;
        _title.Text = alarm.Title;
        // Step 4: the time box shows the alarm's own time: the time left for a manual alarm, its margin for the others (the margin the player typed, not a recomputed one).
        var raw = alarm.Type == AlarmType.Raw;
        _timeCaption.Text = raw ? Txt.Get("#PERI_al_in") : Txt.Get("#PERI_al_margin");
        _time.Text = AlarmTexts.FormatEditable(raw ? Math.Max(0.0, alarm.Ut - _session.UniversalTime) : alarm.MarginEntry);
        // Step 5: the rows that do not apply to an edit are hidden; only the burn check shows, and only for a manoeuvre alarm.
        _nodeRow.Visible = false;
        _vesselRow.Visible = false;
        _destinationRow.Visible = false;
        _burn.Visible = alarm.Type == AlarmType.Maneuver;
        _burn.ButtonPressed = alarm.UseBurnTimeMargin;
    }

    /// <summary>
    /// Adds the alarm the form describes, or saves the one being edited. The time is read first: a time the form cannot read is refused with its reason, and nothing changes.
    /// </summary>
    private void OnAdd()
    {
        // Step 1: a new try starts with no reason line.
        _status.Text = "";
        // Step 2: the time must parse (seconds, or 5m, 1h 30m, 2d); a time that does not parse stops here with the refusal, and no alarm is changed.
        if (AlarmTexts.ParseSpan(_time.Text) is not double span)
        {
            _status.Text = Txt.Get("#PERI_al_the_time_is_not_understood_write_sec");
            return;
        }
        var now = _session.UniversalTime;
        // Step 3: an edit changes the existing alarm: the title if one was typed, then the time (a raw alarm moves to a new universal time, the others get a new margin).
        if (_editing != 0)
        {
            if (Clock.Find(_editing) is not { } alarm)
            {
                BeginEdit(0);
                return;
            }
            if (_title.Text.Trim().Length > 0)
                Clock.Rename(_editing, _title.Text.Trim());
            if (alarm.Type == AlarmType.Raw)
                Clock.Reschedule(_editing, now + span, now);
            else
                Clock.SetMargin(_editing, span, alarm.Type == AlarmType.Maneuver ? _burn.ButtonPressed : null, now);
            BeginEdit(0);
            return;
        }
        // Step 4: a new alarm is made by the session for the chosen type; each path returns the alarm, or the reason it could not be made.
        Alarm? made;
        string? reason = null;
        var title = _title.Text.Trim();
        switch (_type)
        {
            case AlarmType.Maneuver:
                made = _session.AddManoeuvreAlarm(_node.Selected, span, _burn.ButtonPressed, out reason);
                break;
            case AlarmType.TransferWindow:
                made = _destination.Selected < 0 || _destination.Selected >= _destinationIds.Count
                    ? null
                    : _session.AddTransferWindowAlarm(_destinationIds[_destination.Selected], span, out reason);
                break;
            case AlarmType.Soi:
                made = ChosenVesselIndex < 0 ? null : _session.AddSoiAlarm(ChosenVesselIndex, span, out reason);
                break;
            case AlarmType.Apoapsis:
            case AlarmType.Periapsis:
                made = ChosenVesselIndex < 0 ? null : _session.AddApsisAlarm(ChosenVesselIndex, _type == AlarmType.Apoapsis, span, out reason);
                break;
            default:
                // A manual alarm takes its title in the call itself; the rename below must not run a second time for it.
                made = _session.AddManualAlarm(title, span, ChosenVesselIndex);
                title = "";
                break;
        }
        // Step 5: nothing made means a reason to show (or the default "choose a vessel" line); the form keeps what the player typed.
        if (made is null)
        {
            _status.Text = reason ?? Txt.Get("#PERI_al_choose_a_vessel_for_the_alarm");
            return;
        }
        // Step 6: the other types get their title after they are made (the session's add call does not take one); then the form is cleared for the next alarm.
        if (title.Length > 0)
            Clock.Rename(made.Id, title);
        _title.Text = "";
        _status.Text = "";
        SetType(_type);
    }

    // ---- the list --------------------------------------------------------------------------------------------------------------------

    /// <summary>The header line: how many alarms and how many fired.</summary>
    /// <param name="count">The number of alarms.</param>
    /// <param name="fired">How many of them have fired.</param>
    public static string HeaderFor(int count, int fired) => count == 0
        ? Txt.Get("#PERI_al_nothing_set")
        : Txt.Get(count == 1 ? "#PERI_al_x_alarm_x_fired" : "#PERI_al_x_alarms_x_fired", count.ToString(CultureInfo.InvariantCulture), fired.ToString(CultureInfo.InvariantCulture));

    /// <summary>The countdown line of a row: the time left (or since it fired), then the alarm's own date.</summary>
    /// <param name="alarm">The alarm.</param>
    /// <param name="now">The universal time now.</param>
    private string CountdownLine(Alarm alarm, double now) =>
        AlarmTexts.Countdown(alarm, now) + " - " + TrackingStationModel.FormatUniversalTime(alarm.Ut);

    /// <summary>
    /// Redraws from the clock: the header and the form's choices always, the rows only when they changed. A signature of the rows (each alarm's id, state, title, time and vessel) tells
    /// whether the rows would look the same; a refresh with nothing new costs a string compare.
    /// </summary>
    public void Refresh()
    {
        // Step 1: the header counts every alarm and the fired ones, and the empty line shows when there are none.
        var alarms = Clock.Alarms;
        var fired = 0;
        var signature = new StringBuilder();
        foreach (var a in alarms)
        {
            if (a.Triggered)
                fired++;
            // Step 1a: each row's signature is everything the row draws that can change (state, title, time, vessel), so a change of any of them rebuilds the rows.
            signature.Append(a.Id).Append(a.Triggered ? 't' : 'w').Append(a.Actioned ? 'a' : 'n').Append(a.Title).Append(a.Ut.ToString("R", CultureInfo.InvariantCulture)).Append(_session.AlarmVesselIndex(a)).Append(',');
        }
        _header.Text = HeaderFor(alarms.Count, fired);
        _empty.Visible = alarms.Count == 0;
        // Step 2: the node choice is refilled every refresh, since the plan's nodes move as the craft burns.
        FillNodes();
        // Step 3: nothing changed (same signature, not dirty): the rows stay as they are.
        if (!_dirty && signature.ToString() == _shown)
            return;
        _dirty = false;
        _shown = signature.ToString();
        // Step 4: free the old rows. Each is removed from the tree first, then queued for freeing, so a button under the pointer is not freed in the middle of a click.
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _ids.Clear();
        _widgets.Clear();
        _warpButtons.Clear();
        // Step 5: one row per alarm, in the clock's order (time order), then the scroll box is sized to the list up to its maximum height.
        foreach (var alarm in alarms)
            AddRow(alarm);
        _scroll.Visible = alarms.Count > 0;
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(Mathf.Clamp(alarms.Count * RowHeightEstimate, RowHeightEstimate, MaxListHeight)));
        FillVessels();
        // Step 6: the window's size is recomputed after the frame, once the new rows have their size (a size set now would use the old rows).
        CallDeferred(Control.MethodName.ResetSize);
    }

    /// <summary>
    /// Builds one row: the title (its type and name), the countdown and date, the vessel, then the buttons: Switch (when the alarm has a vessel), Warp to (on the space centre, before
    /// it fires), Dismiss (once fired and not acknowledged), Edit and Delete.
    /// </summary>
    /// <param name="alarm">The alarm the row shows.</param>
    private void AddRow(Alarm alarm)
    {
        // Step 1: the row is one column of text and a row of buttons; the alarm's id names the row's controls (the harness finds them by it).
        var id = alarm.Id;
        var now = _session.UniversalTime;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + id, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        var wrapWidth = UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding - 8f);
        // Step 2: the title line is dimmed once the alarm has fired (it is history then), and wraps inside the window.
        var dim = alarm.Triggered;
        var title = UiKit.Text(AlarmClock.TypeLabel(alarm.Type) + ": " + alarm.Title, UiTheme.FontBody, dim ? UiTheme.TextDim : UiTheme.Text);
        title.Name = "Title";
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(wrapWidth, 0);
        box.AddChild(title);
        // Step 3: the countdown line is warning-coloured while a fired alarm waits to be acknowledged; the text is refreshed by _Process.
        var count = UiKit.Text(CountdownLine(alarm, now), UiTheme.FontCaption, alarm.Triggered && !alarm.Actioned ? UiTheme.Warning : UiTheme.TextDim);
        count.Name = "Countdown";
        box.AddChild(count);
        // Step 4: the vessel's name, when the alarm is about a vessel (a manual alarm with no vessel has no such line).
        var vesselName = _session.VesselNameOfAlarm(alarm);
        if (vesselName is not null)
        {
            var vessel = UiKit.Text(vesselName, UiTheme.FontCaption, UiTheme.TextDim);
            vessel.Name = "Vessel";
            box.AddChild(vessel);
        }
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Button? switchButton = null;
        // Step 5: Switch appears only for an alarm with a vessel; it is disabled with its reason when the switch cannot happen now (the session decides, not the window).
        if (alarm.VesselId is not null)
        {
            var refusal = _session.AlarmSwitchRefusal(alarm, _outsideFlight);
            switchButton = UiKit.ActionButton(Txt.Get("#PERI_al_switch"), refusal is null ? Txt.Get("#PERI_al_take_control_of_this_alarm_s_vessel") : Txt.Get("#PERI_al_cannot_switch_x", refusal));
            switchButton.Name = "SwitchBtn";
            switchButton.Disabled = refusal is not null;
            // Step 5a: a press finds the alarm's vessel by its current index (the index can change when vessels are added), then asks the screen to switch to it.
            switchButton.Pressed += () =>
            {
                var index = _session.AlarmVesselIndex(alarm);
                if (index >= 0 && _switchTo(index) is { } failed)
                    _status.Text = Txt.Get("#PERI_al_cannot_switch_x", failed);
            };
            buttons.AddChild(switchButton);
        }
        // Step 6: Warp to appears on the space centre, for an alarm that has not fired; a refused warp is disabled with its reason, and the button is remembered for the harness.
        if (_warpTo is not null && !alarm.Triggered)
        {
            var warpRefusal = _session.AlarmWarpRefusal(alarm);
            var warp = UiKit.ActionButton(Txt.Get("#PERI_al_warp_to"), warpRefusal is null ? Txt.Get("#PERI_al_warp_to_tip") : Txt.Get("#PERI_al_cannot_warp_x", warpRefusal));
            warp.Name = "WarpBtn";
            warp.Disabled = warpRefusal is not null;
            // Step 6a: a press hands the alarm to the screen's warp (the space centre's own rule); a refusal it returns is shown under the form.
            warp.Pressed += () =>
            {
                if (_warpTo(alarm) is { } failed)
                    _status.Text = Txt.Get("#PERI_al_cannot_warp_x", failed);
            };
            buttons.AddChild(warp);
            _warpButtons[id] = warp;
        }
        // Step 7: Dismiss appears once the alarm has fired and nobody has acknowledged it; acknowledging it stops the warning colour (the clock raises Changed).
        Button? dismiss = null;
        if (alarm.Triggered && !alarm.Actioned)
        {
            dismiss = UiKit.ActionButton(Txt.Get("#PERI_al_dismiss"), Txt.Get("#PERI_al_acknowledge_this_alarm"));
            dismiss.Name = "DismissBtn";
            dismiss.Pressed += () => Clock.Acknowledge(id);
            buttons.AddChild(dismiss);
        }
        // Step 8: Edit always appears; it loads the alarm into the form (see BeginEdit).
        var edit = UiKit.ActionButton(Txt.Get("#PERI_al_edit"), Txt.Get("#PERI_al_change_this_alarm_s_title_and_time"));
        edit.Name = "EditBtn";
        edit.Pressed += () => BeginEdit(id);
        buttons.AddChild(edit);
        // Step 9: Delete always appears. Deleting the alarm being edited first ends the edit, so the form does not refer to an alarm that is gone.
        var delete = UiKit.ActionButton(Txt.Get("#PERI_menu_delete"), Txt.Get("#PERI_al_delete_this_alarm"));
        delete.Name = "DeleteBtn";
        delete.Pressed += () =>
        {
            if (_editing == id)
                BeginEdit(0);
            Clock.Remove(id);
        };
        buttons.AddChild(delete);
        // Step 10: the row is added to the list, with a divider under it, and its widgets are kept by id for the countdown and the harness.
        box.AddChild(buttons);
        box.AddChild(UiKit.HorizontalDivider());
        _rows.AddChild(box);
        _ids.Add(id);
        _widgets[id] = (count, switchButton, dismiss, edit, delete, title);
    }
}
