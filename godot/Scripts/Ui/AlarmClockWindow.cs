// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Periapsis.Sim.Alarms;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The alarm clock window (plan 1391), the counterpart of the original's alarm clock app: the game's alarms in time order (type, title, countdown, date, vessel) with Switch (take control of the
/// alarm's vessel), Dismiss (acknowledge a fired one), Edit and Delete, and a form to make one: a manual alarm (a time and a title, optionally a vessel), a manoeuvre alarm (a node, a margin, the margin from
/// the burn's start or from the node), or a sphere-of-influence, apoapsis or periapsis alarm for any vessel. It reads and changes <see cref="DemoFreePlaySession.Alarms"/> only; the words and rules are the
/// sim's (<see cref="AlarmTexts"/>, <see cref="AlarmClock"/>). A movable window (<see cref="DraggablePanel"/>, key <c>alarms</c>) shared by the flight's tool rail (flight and map) and the tracking station.
/// </summary>
public sealed partial class AlarmClockWindow : DraggablePanel
{
    /// <summary>Tallest the list grows before it scrolls, in unscaled pixels. [H] our choice (the messages list's own 420).</summary>
    public const float MaxListHeight = 300f;

    /// <summary>Height reserved per row when sizing the list, in unscaled pixels. [H] our choice.</summary>
    public const float RowHeightEstimate = 96f;

    private static readonly AlarmType[] FlightFormTypes = { AlarmType.Raw, AlarmType.Maneuver, AlarmType.Soi, AlarmType.Apoapsis, AlarmType.Periapsis, AlarmType.TransferWindow };

    // Plan 1566: every scene's form can set a transfer-window alarm (home body to another planet); the space centre (the window with a Warp to handler) has no vessel or plan to make the others from.
    private static readonly AlarmType[] HubFormTypes = { AlarmType.Raw, AlarmType.TransferWindow };

    private readonly AlarmType[] FormTypes;
    private readonly OptionButton _destination;
    private readonly HBoxContainer _destinationRow;
    private readonly List<int> _destinationIds = new();

    private readonly DemoFreePlaySession _session;
    private readonly Func<int, string?> _switchTo;
    private readonly bool _outsideFlight;
    private readonly Func<Alarm, string?>? _warpTo;
    private readonly Dictionary<long, Button> _warpButtons = new();
    private readonly Label _header;
    private readonly Label _empty;
    private readonly VBoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private readonly HBoxContainer _typeRow;
    private readonly LineEdit _title;
    private readonly LineEdit _time;
    private readonly Label _timeCaption;
    private readonly OptionButton _vessel;
    private readonly OptionButton _node;
    private readonly CheckBox _burn;
    private readonly Button _add;
    private readonly Button _cancelEdit;
    private readonly Label _status;
    private readonly Label _formHeading;
    private readonly HBoxContainer _vesselRow;
    private readonly HBoxContainer _nodeRow;
    private readonly List<long> _ids = new();
    private readonly List<int> _vesselIndices = new();
    private readonly Dictionary<long, (Label Count, Button? Switch, Button? Dismiss, Button Edit, Button Delete, Label Title)> _widgets = new();
    private AlarmType _type = AlarmType.Raw;
    private long _editing;
    private string _shown = "";
    private bool _dirty = true;
    private double _sinceTick;

    private AlarmClock Clock => _session.Alarms;

    /// <param name="session">The session whose clock, vessels and manoeuvre plan the window shows.</param>
    /// <param name="switchTo">What the Switch button does with a vessel index: take control of it (flight) or select it (the station); returns why not, or null.</param>
    /// <param name="warpTo">Plan 1566: when given (the space centre), each alarm that has not fired gets a Warp to button that calls it with the alarm; returns why not, or null.</param>
    /// <param name="outsideFlight">Plan 1654: the window is at the space centre or the tracking station, where no craft is flown: Switch to the last flown craft goes to its flight.</param>
    public AlarmClockWindow(DemoFreePlaySession session, Func<int, string?> switchTo, Func<Alarm, string?>? warpTo = null, bool outsideFlight = false)
    {
        _session = session;
        _switchTo = switchTo;
        _outsideFlight = outsideFlight;
        _warpTo = warpTo;
        FormTypes = warpTo is null ? FlightFormTypes : HubFormTypes;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "alarms"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "AlarmClockWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_al_alarm_clock"), out _));
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        _empty = UiKit.Text(Txt.Get("#PERI_al_no_alarms"), UiTheme.FontBody, UiTheme.TextDim);
        _empty.Name = "Empty";
        column.AddChild(_empty);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(RowHeightEstimate));
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        column.AddChild(UiKit.HorizontalDivider());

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
        _title = new LineEdit { Name = "AlarmTitle", PlaceholderText = Txt.Get("#PERI_al_title"), MaxLength = 80, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _title.TextSubmitted += _ => OnAdd();
        column.AddChild(_title);
        _time = new LineEdit { Name = "AlarmTime", SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = Txt.Get("#PERI_al_seconds_or_like_5m_1h_30m_2d") };
        _time.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _time.TextSubmitted += _ => OnAdd();
        var timeRow = UiKit.FormRow(Txt.Get("#PERI_al_in"), _time);
        _timeCaption = (Label)timeRow.GetChild(0);
        column.AddChild(timeRow);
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
        _burn = new CheckBox { Name = "AlarmBurnMargin", Text = Txt.Get("#PERI_al_margin_from_the_burn_s_start"), ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = "On: the margin counts back from when the burn starts (half the burn before the node). Off: from the node." };
        column.AddChild(_burn);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Warning);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding), 0);
        column.AddChild(_status);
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

    public override void _EnterTree()
    {
        base._EnterTree();
        _session.Alarms.Changed += OnChanged;
        _dirty = true;
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        _session.Alarms.Changed -= OnChanged;
    }

    private void OnChanged()
    {
        _dirty = true;
        if (Visible)
            Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _sinceTick += delta;
        if (_sinceTick < Math.Max(0.05, Clock.Settings.UiUpdatePeriod))
            return;
        _sinceTick = 0.0;
        var now = _session.UniversalTime;
        foreach (var id in _ids)
        {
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
    public string? TitleOf(long id) => _widgets.TryGetValue(id, out var w) ? w.Title.Text : null;

    /// <summary>The countdown line of a row, or null.</summary>
    public string? CountdownOf(long id) => _widgets.TryGetValue(id, out var w) ? w.Count.Text : null;

    /// <summary>The Switch button of a row (null for an alarm without a vessel), or null.</summary>
    public Button? SwitchButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Switch : null;

    /// <summary>The Warp to button of a row (null without a warp handler or once the alarm fired), or null.</summary>
    public Button? WarpButtonFor(long id) => _warpButtons.TryGetValue(id, out var b) ? b : null;

    /// <summary>The Dismiss button of a row (null unless it fired and is not acknowledged), or null.</summary>
    public Button? DismissButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Dismiss : null;

    /// <summary>The Edit button of a row.</summary>
    public Button? EditButtonFor(long id) => _widgets.TryGetValue(id, out var w) ? w.Edit : null;

    /// <summary>The Delete button of a row.</summary>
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
    public Button TypeButton(AlarmType type) => (Button)_typeRow.GetChild(Array.IndexOf(FormTypes, type));

    // ---- the form --------------------------------------------------------------------------------------------------------------------

    /// <summary>Chooses what the form makes.</summary>
    public void SetType(AlarmType type)
    {
        if (Array.IndexOf(FormTypes, type) < 0)
            type = AlarmType.Raw; // an alarm this window cannot make (edited from another scene's list)
        _type = type;
        UiKit.SetSegment(_typeRow, Array.IndexOf(FormTypes, type));
        var raw = type == AlarmType.Raw;
        _timeCaption.Text = raw ? Txt.Get("#PERI_al_in") : Txt.Get("#PERI_al_margin");
        _time.TooltipText = raw ? Txt.Get("#PERI_al_how_long_from_now_seconds_or_like_5m") : Txt.Get("#PERI_al_how_long_before_the_event_the_alarm");
        _time.Text = AlarmTexts.FormatEditable(raw ? Clock.Settings.DefaultRawTime : type == AlarmType.Maneuver ? Clock.Settings.DefaultManeuverMargin : Clock.Settings.DefaultEventMargin);
        _nodeRow.Visible = type == AlarmType.Maneuver;
        _burn.Visible = type == AlarmType.Maneuver;
        _vesselRow.Visible = type is not (AlarmType.Maneuver or AlarmType.TransferWindow);
        _destinationRow.Visible = type == AlarmType.TransferWindow;
        _status.Text = "";
        FillVessels();
        FillNodes();
        FillDestinations();
    }

    private void FillDestinations()
    {
        var selected = _destination.Selected >= 0 && _destination.Selected < _destinationIds.Count ? _destinationIds[_destination.Selected] : -1;
        _destination.Clear();
        _destinationIds.Clear();
        foreach (var id in _session.TransferDestinations())
        {
            _destination.AddItem(_session.AlarmBodyNameOf(id));
            _destinationIds.Add(id);
        }
        var at = _destinationIds.IndexOf(selected);
        if (at >= 0)
            _destination.Select(at);
        else if (_destination.ItemCount > 0)
            _destination.Select(0);
    }

    /// <summary>The destination choice of the form (a transfer-window alarm).</summary>
    public OptionButton DestinationChoice => _destination;

    private void FillVessels()
    {
        var selectedIndex = _vessel.Selected >= 0 && _vessel.Selected < _vesselIndices.Count ? _vesselIndices[_vessel.Selected] : -1;
        _vessel.Clear();
        _vesselIndices.Clear();
        if (_type == AlarmType.Raw)
        {
            _vessel.AddItem(Txt.Get("#PERI_al_no_vessel"));
            _vesselIndices.Add(-1);
        }
        foreach (var row in _session.VesselList())
        {
            if (row.Kind is Periapsis.Sim.World.VesselKind.Flag or Periapsis.Sim.World.VesselKind.GroundFixture)
                continue;
            _vessel.AddItem(row.IsControlled ? Txt.Get("#PERI_al_x_controlled", row.Name) : row.Name);
            _vesselIndices.Add(row.Index);
        }
        var at = _vesselIndices.IndexOf(selectedIndex);
        if (at >= 0)
            _vessel.Select(at);
        else if (_vessel.ItemCount > 0)
            _vessel.Select(_type == AlarmType.Raw ? 0 : Math.Min(Math.Max(0, _vesselIndices.IndexOf(DemoFreePlaySession.PrimaryVesselIndex)), _vessel.ItemCount - 1));
    }

    private void FillNodes()
    {
        var selected = _node.Selected;
        _node.Clear();
        var plan = _session.ManoeuvrePlan;
        for (var i = 0; i < plan.Count; i++)
        {
            var node = plan.Nodes[i];
            var dv = Math.Sqrt(node.DeltaVPrograde * node.DeltaVPrograde + node.DeltaVNormal * node.DeltaVNormal + node.DeltaVRadial * node.DeltaVRadial);
            _node.AddItem(Txt.Get("#PERI_al_node_line", (i + 1).ToString(CultureInfo.InvariantCulture), HudText.FormatSpan(node.UniversalTime - _session.UniversalTime), HudText.FormatSpeed(dv)));
        }
        if (_node.ItemCount > 0)
            _node.Select(Math.Clamp(selected, 0, _node.ItemCount - 1));
    }

    private int ChosenVesselIndex => _vessel.Selected >= 0 && _vessel.Selected < _vesselIndices.Count ? _vesselIndices[_vessel.Selected] : -1;

    /// <summary>Loads an alarm into the form to change (0: back to making a new one).</summary>
    public void BeginEdit(long id)
    {
        _status.Text = "";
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
        _editing = id;
        _formHeading.Text = Txt.Get("#PERI_al_edit_alarm");
        _add.Text = Txt.Get("#PERI_pause_save");
        _cancelEdit.Visible = true;
        _typeRow.Visible = false;
        _type = alarm.Type;
        _title.Text = alarm.Title;
        var raw = alarm.Type == AlarmType.Raw;
        _timeCaption.Text = raw ? Txt.Get("#PERI_al_in") : Txt.Get("#PERI_al_margin");
        _time.Text = AlarmTexts.FormatEditable(raw ? Math.Max(0.0, alarm.Ut - _session.UniversalTime) : alarm.MarginEntry);
        _nodeRow.Visible = false;
        _vesselRow.Visible = false;
        _destinationRow.Visible = false;
        _burn.Visible = alarm.Type == AlarmType.Maneuver;
        _burn.ButtonPressed = alarm.UseBurnTimeMargin;
    }

    private void OnAdd()
    {
        _status.Text = "";
        if (AlarmTexts.ParseSpan(_time.Text) is not double span)
        {
            _status.Text = Txt.Get("#PERI_al_the_time_is_not_understood_write_sec");
            return;
        }
        var now = _session.UniversalTime;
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
                made = _session.AddManualAlarm(title, span, ChosenVesselIndex);
                title = "";
                break;
        }
        if (made is null)
        {
            _status.Text = reason ?? Txt.Get("#PERI_al_choose_a_vessel_for_the_alarm");
            return;
        }
        if (title.Length > 0)
            Clock.Rename(made.Id, title);
        _title.Text = "";
        _status.Text = "";
        SetType(_type);
    }

    // ---- the list --------------------------------------------------------------------------------------------------------------------

    /// <summary>The header line: how many alarms and how many fired.</summary>
    public static string HeaderFor(int count, int fired) => count == 0
        ? Txt.Get("#PERI_al_nothing_set")
        : Txt.Get(count == 1 ? "#PERI_al_x_alarm_x_fired" : "#PERI_al_x_alarms_x_fired", count.ToString(CultureInfo.InvariantCulture), fired.ToString(CultureInfo.InvariantCulture));

    private string CountdownLine(Alarm alarm, double now) =>
        AlarmTexts.Countdown(alarm, now) + " - " + TrackingStationModel.FormatUniversalTime(alarm.Ut);

    /// <summary>Redraws from the clock: the rows when they changed.</summary>
    public void Refresh()
    {
        var alarms = Clock.Alarms;
        var fired = 0;
        var signature = new StringBuilder();
        foreach (var a in alarms)
        {
            if (a.Triggered)
                fired++;
            signature.Append(a.Id).Append(a.Triggered ? 't' : 'w').Append(a.Actioned ? 'a' : 'n').Append(a.Title).Append(a.Ut.ToString("R", CultureInfo.InvariantCulture)).Append(_session.AlarmVesselIndex(a)).Append(',');
        }
        _header.Text = HeaderFor(alarms.Count, fired);
        _empty.Visible = alarms.Count == 0;
        FillNodes();
        if (!_dirty && signature.ToString() == _shown)
            return;
        _dirty = false;
        _shown = signature.ToString();
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _ids.Clear();
        _widgets.Clear();
        _warpButtons.Clear();
        foreach (var alarm in alarms)
            AddRow(alarm);
        _scroll.Visible = alarms.Count > 0;
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(Mathf.Clamp(alarms.Count * RowHeightEstimate, RowHeightEstimate, MaxListHeight)));
        FillVessels();
        CallDeferred(Control.MethodName.ResetSize);
    }

    private void AddRow(Alarm alarm)
    {
        var id = alarm.Id;
        var now = _session.UniversalTime;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + id, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        var wrapWidth = UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding - 8f);
        var dim = alarm.Triggered;
        var title = UiKit.Text(AlarmClock.TypeLabel(alarm.Type) + ": " + alarm.Title, UiTheme.FontBody, dim ? UiTheme.TextDim : UiTheme.Text);
        title.Name = "Title";
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(wrapWidth, 0);
        box.AddChild(title);
        var count = UiKit.Text(CountdownLine(alarm, now), UiTheme.FontCaption, alarm.Triggered && !alarm.Actioned ? UiTheme.Warning : UiTheme.TextDim);
        count.Name = "Countdown";
        box.AddChild(count);
        var vesselName = _session.VesselNameOfAlarm(alarm);
        if (vesselName is not null)
        {
            var vessel = UiKit.Text(vesselName, UiTheme.FontCaption, UiTheme.TextDim);
            vessel.Name = "Vessel";
            box.AddChild(vessel);
        }
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Button? switchButton = null;
        if (alarm.VesselId is not null)
        {
            var refusal = _session.AlarmSwitchRefusal(alarm, _outsideFlight);
            switchButton = UiKit.ActionButton(Txt.Get("#PERI_al_switch"), refusal is null ? Txt.Get("#PERI_al_take_control_of_this_alarm_s_vessel") : Txt.Get("#PERI_al_cannot_switch_x", refusal));
            switchButton.Name = "SwitchBtn";
            switchButton.Disabled = refusal is not null;
            switchButton.Pressed += () =>
            {
                var index = _session.AlarmVesselIndex(alarm);
                if (index >= 0 && _switchTo(index) is { } failed)
                    _status.Text = Txt.Get("#PERI_al_cannot_switch_x", failed);
            };
            buttons.AddChild(switchButton);
        }
        if (_warpTo is not null && !alarm.Triggered)
        {
            var warpRefusal = _session.AlarmWarpRefusal(alarm);
            var warp = UiKit.ActionButton(Txt.Get("#PERI_al_warp_to"), warpRefusal is null ? Txt.Get("#PERI_al_warp_to_tip") : Txt.Get("#PERI_al_cannot_warp_x", warpRefusal));
            warp.Name = "WarpBtn";
            warp.Disabled = warpRefusal is not null;
            warp.Pressed += () =>
            {
                if (_warpTo(alarm) is { } failed)
                    _status.Text = Txt.Get("#PERI_al_cannot_warp_x", failed);
            };
            buttons.AddChild(warp);
            _warpButtons[id] = warp;
        }
        Button? dismiss = null;
        if (alarm.Triggered && !alarm.Actioned)
        {
            dismiss = UiKit.ActionButton(Txt.Get("#PERI_al_dismiss"), Txt.Get("#PERI_al_acknowledge_this_alarm"));
            dismiss.Name = "DismissBtn";
            dismiss.Pressed += () => Clock.Acknowledge(id);
            buttons.AddChild(dismiss);
        }
        var edit = UiKit.ActionButton(Txt.Get("#PERI_al_edit"), Txt.Get("#PERI_al_change_this_alarm_s_title_and_time"));
        edit.Name = "EditBtn";
        edit.Pressed += () => BeginEdit(id);
        buttons.AddChild(edit);
        var delete = UiKit.ActionButton(Txt.Get("#PERI_menu_delete"), Txt.Get("#PERI_al_delete_this_alarm"));
        delete.Name = "DeleteBtn";
        delete.Pressed += () =>
        {
            if (_editing == id)
                BeginEdit(0);
            Clock.Remove(id);
        };
        buttons.AddChild(delete);
        box.AddChild(buttons);
        box.AddChild(UiKit.HorizontalDivider());
        _rows.AddChild(box);
        _ids.Add(id);
        _widgets[id] = (count, switchButton, dismiss, edit, delete, title);
    }
}
