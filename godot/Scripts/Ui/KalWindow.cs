// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead.Ui;

/// <summary>What the KAL window edits and drives (plan 459): the editor's draft entry or a vessel's part in flight.</summary>
public interface IKalHost
{
    /// <summary>The KAL part's title.</summary>
    string Title { get; }

    /// <summary>The program now.</summary>
    KalProgram Program { get; }

    /// <summary>Store an edited program.</summary>
    void SetProgram(KalProgram program);

    /// <summary>The servos and rotors a track can drive.</summary>
    IReadOnlyList<KalTargetPart> Targets { get; }

    /// <summary>The ids of the parts that mirror <paramref name="partId"/> (the part itself included): the editor's symmetry set, in flight just the part.</summary>
    IReadOnlyList<string> Mirrors(string partId);

    /// <summary>The value a new track on a part's field starts with: the part's setting now.</summary>
    double InitialValue(KalTargetPart part, KalField field);

    /// <summary>Playback is possible (flight); the editor only edits.</summary>
    bool CanPlay { get; }

    /// <summary>The playback state now (flight), or null.</summary>
    KalInfo? Info { get; }

    /// <summary>A playback action of the session (<see cref="DemoFreePlaySession.ActionKalToggle"/> and its kin).</summary>
    void Command(string actionId);

    /// <summary>Move the play head (flight).</summary>
    void Seek(double time);
}

/// <summary>
/// The KAL window (plan 459, robotics step 7): the program's tracks on a timeline, an "add track" picker built from the vessel's robotic parts, key frame editing (drag, type a time or a value, copy, paste, delete, the
/// interpolation), the playback mode and speed, and in flight a playback bar (start, reverse, play or pause, forward, stop, end) and the play head. A movable window of the kit (<see cref="UiKit.TitleBar"/>,
/// <see cref="DraggablePanel.FitToScreen"/>). It decides nothing: edits are <see cref="KalEdit"/>'s, playback is the session's.
/// </summary>
public sealed partial class KalWindow : DraggablePanel
{
    /// <summary>Unscaled width of the window. <c>[H]</c> our choice.</summary>
    public const float Width = 860f;

    public const float Height = 640f;

    private readonly IKalHost _host;
    private readonly Label _status;
    private readonly Label _time;
    private readonly HSlider _position;
    private readonly Button _playPause;
    private readonly List<Button> _playButtons = new();
    private readonly HBoxContainer _mode;
    private readonly HBoxContainer _speed;
    private readonly OptionButton _partChoice;
    private readonly OptionButton _fieldChoice;
    private readonly Button _mirrors;
    private readonly Button _addTrack;
    private readonly KalTimeline _timeline;
    private readonly LineEdit _keyTime;
    private readonly LineEdit _keyValue;
    private readonly HBoxContainer _keyInterpolation;
    private readonly LineEdit _length;
    private readonly LineEdit _keyIn;
    private readonly LineEdit _keyOut;
    private readonly Button _addKey;
    private readonly Button _deleteKey;
    private readonly Button _copyKey;
    private readonly Button _pasteKey;
    private readonly Button _removeTrack;
    private KalProgram _shown = KalProgram.Empty;
    private IReadOnlyList<KalTargetPart> _targets = Array.Empty<KalTargetPart>();
    private KalKey? _clipboard;
    private bool _building;
    private bool _sliderBusy;

    public KalWindow(IKalHost host)
    {
        _host = host;
        WindowKey = "kal-window";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "KalWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_kal_kal_program_x", host.Title.ToUpperInvariant()), out _));

        // Playback.
        column.AddChild(UiKit.Section(Txt.Get("#PERI_kal_playback")));
        var play = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        play.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        Button Playback(string name, string text, string tooltip, Action act)
        {
            var b = UiKit.ActionButton(text, tooltip);
            b.Name = name;
            b.Pressed += act;
            _playButtons.Add(b);
            play.AddChild(b);
            return b;
        }
        Playback("ToStart", Txt.Get("#PERI_kal_start"), Txt.Get("#PERI_kal_move_the_play_head_to_the_start"), () => _host.Seek(0.0));
        Playback("PlayReverse", Txt.Get("#PERI_kal_reverse"), Txt.Get("#PERI_kal_play_backwards"), () => _host.Command(DemoFreePlaySession.ActionKalPlayReverse));
        _playPause = Playback("PlayPause", Txt.Get("#PERI_kal_play"), Txt.Get("#PERI_kal_play_or_pause"), () => _host.Command(DemoFreePlaySession.ActionKalToggle));
        Playback("PlayForward", Txt.Get("#PERI_kal_forward"), Txt.Get("#PERI_kal_play_forwards"), () => _host.Command(DemoFreePlaySession.ActionKalPlayForward));
        Playback("Stop", Txt.Get("#PERI_kal_stop"), Txt.Get("#PERI_kal_stop_and_go_back_to_the_start"), () => _host.Command(DemoFreePlaySession.ActionKalStop));
        Playback("ToEnd", Txt.Get("#PERI_kal_end"), Txt.Get("#PERI_kal_move_the_play_head_to_the_end"), () => _host.Seek(_host.Program.Duration));
        column.AddChild(play);

        var settings = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        settings.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        settings.AddChild(UiKit.Text(Txt.Get("#PERI_kal_mode"), UiTheme.FontBody, UiTheme.TextDim));
        _mode = UiKit.Segmented(new[] { Txt.Get("#PERI_kal_once"), Txt.Get("#PERI_kal_repeat"), Txt.Get("#PERI_kal_ping_pong") }, 0, i => Apply(_host.Program.WithMode((KalMode)i)));
        _mode.Name = "Mode";
        settings.AddChild(_mode);
        settings.AddChild(UiKit.Text(Txt.Get("#PERI_kal_speed"), UiTheme.FontBody, UiTheme.TextDim));
        _speed = UiKit.Segmented(SpeedLabels, 3, i => Apply(_host.Program.WithSpeed(SpeedValues[i])));
        _speed.Name = "Speed";
        settings.AddChild(_speed);
        _time = UiKit.Text("", UiTheme.FontBody);
        _time.Name = "Time";
        _time.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _time.HorizontalAlignment = HorizontalAlignment.Right;
        settings.AddChild(_time);
        column.AddChild(settings);

        _position = UiKit.Slider(0.0, 0.0, 1.0, 0.001);
        _position.Name = "Position";
        _position.ValueChanged += v =>
        {
            if (!_sliderBusy && _host.CanPlay)
                _host.Seek(v);
        };
        column.AddChild(_position);

        // Add a track.
        column.AddChild(UiKit.Section(Txt.Get("#PERI_kal_tracks")));
        var add = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        add.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _partChoice = new OptionButton { Name = "PartChoice", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TooltipText = Txt.Get("#PERI_l4_kal_tip_part") };
        _fieldChoice = new OptionButton { Name = "FieldChoice", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, TooltipText = Txt.Get("#PERI_l4_kal_tip_field") };
        _mirrors = UiKit.ActionButton(Txt.Get("#PERI_kal_with_mirrors"), Txt.Get("#PERI_kal_add_a_track_for_the_part_s_mirror_pa"));
        _mirrors.Name = "Mirrors";
        _mirrors.ToggleMode = true;
        _mirrors.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _mirrors.CustomMinimumSize = new Vector2(UiTheme.Px(120f), UiTheme.Px(UiTheme.ActionButtonHeight));
        _addTrack = UiKit.ActionButton(Txt.Get("#PERI_kal_add_track"), Txt.Get("#PERI_kal_add_a_track_with_a_key_frame_at_the"));
        _addTrack.Name = "AddTrack";
        _addTrack.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _addTrack.CustomMinimumSize = new Vector2(UiTheme.Px(100f), UiTheme.Px(UiTheme.ActionButtonHeight));
        add.AddChild(_partChoice);
        add.AddChild(_fieldChoice);
        add.AddChild(_mirrors);
        add.AddChild(_addTrack);
        column.AddChild(add);

        _timeline = new KalTimeline { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var scroll = UiKit.Scroll(_timeline);
        scroll.Name = "TimelineScroll";
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(150f));
        column.AddChild(scroll);

        // The selected key frame.
        column.AddChild(UiKit.Section(Txt.Get("#PERI_kal_key_frame")));
        var key = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        key.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        key.AddChild(UiKit.Text(Txt.Get("#PERI_kal_time"), UiTheme.FontBody, UiTheme.TextDim));
        _keyTime = Field("KeyTime", Txt.Get("#PERI_kal_seconds_from_the_start_enter_applies"));
        key.AddChild(_keyTime);
        key.AddChild(UiKit.Text(Txt.Get("#PERI_kal_value"), UiTheme.FontBody, UiTheme.TextDim));
        _keyValue = Field("KeyValue", Txt.Get("#PERI_kal_the_value_the_field_takes_enter_appl"));
        key.AddChild(_keyValue);
        _keyInterpolation = UiKit.Segmented(new[] { Txt.Get("#PERI_kal_linear"), Txt.Get("#PERI_kal_smooth"), Txt.Get("#PERI_kal_step") }, 0, SetTangentMode);
        _keyInterpolation.Name = "KeyInterpolation";
        key.AddChild(_keyInterpolation);
        key.AddChild(UiKit.Text(Txt.Get("#PERI_kal_in"), UiTheme.FontBody, UiTheme.TextDim));
        _keyIn = Field("KeyIn", Txt.Get("#PERI_kal_the_in_tangent_value_per_second_ente"));
        key.AddChild(_keyIn);
        key.AddChild(UiKit.Text(Txt.Get("#PERI_kal_out"), UiTheme.FontBody, UiTheme.TextDim));
        _keyOut = Field("KeyOut", Txt.Get("#PERI_kal_the_out_tangent_value_per_second_ent"));
        key.AddChild(_keyOut);
        column.AddChild(key);

        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _addKey = MakeButton("AddKey", "Add key", "Add a key frame at the play head (or at the end when the play head is at a key)");
        _copyKey = MakeButton("CopyKey", "Copy", "Copy the selected key frame");
        _pasteKey = MakeButton("PasteKey", "Paste", "Paste the copied key frame at the play head");
        _deleteKey = MakeButton("DeleteKey", "Delete key", "Delete the selected key frame");
        _removeTrack = MakeButton("RemoveTrack", Txt.Get("#PERI_kal_remove_track"), Txt.Get("#PERI_kal_remove_the_selected_track"));
        foreach (var b in new[] { _addKey, _copyKey, _pasteKey, _deleteKey, _removeTrack })
            buttons.AddChild(b);
        column.AddChild(buttons);

        var tail = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tail.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        tail.AddChild(UiKit.Text(Txt.Get("#PERI_kal_length_s"), UiTheme.FontBody, UiTheme.TextDim));
        _length = Field("Length", Txt.Get("#PERI_kal_the_program_s_length_in_seconds_the"));
        tail.AddChild(_length);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        tail.AddChild(_status);
        column.AddChild(tail);
        AddChild(column);

        _addTrack.Pressed += AddTrackPressed;
        _partChoice.ItemSelected += _ => FillFields();
        _timeline.SelectionChanged += ShowKey;
        _timeline.MoveKey = (track, k, time) =>
        {
            var key0 = _host.Program.Tracks[track].Keys[k];
            var program = KalEdit.SetKey(_host.Program, track, k, key0 with { Time = time }, out var index);
            Apply(program);
            _timeline.Select(track, index);
            return index;
        };
        _timeline.AddKeyAt = (track, time) => AddKeyAtTime(track, time);
        _timeline.SeekTo = time =>
        {
            if (_host.CanPlay)
                _host.Seek(time);
        };
        _keyTime.TextSubmitted += _ => CommitKey();
        _keyTime.FocusExited += CommitKey;
        _keyValue.TextSubmitted += _ => CommitKey();
        _keyValue.FocusExited += CommitKey;
        _keyIn.TextSubmitted += _ => CommitTangents();
        _keyIn.FocusExited += CommitTangents;
        _keyOut.TextSubmitted += _ => CommitTangents();
        _keyOut.FocusExited += CommitTangents;
        _length.TextSubmitted += _ => CommitLength();
        _length.FocusExited += CommitLength;
        _addKey.Pressed += () => AddKeyAtTime(SelectedTrackOrFirst(), HeadOrEnd());
        _copyKey.Pressed += () =>
        {
            if (SelectedKeyOf() is { } k)
            {
                _clipboard = k;
                Say(Txt.Get("#PERI_kal_key_frame_copied"));
                ShowKey();
            }
        };
        _pasteKey.Pressed += PasteKey;
        _deleteKey.Pressed += () =>
        {
            if (_timeline.SelectedTrack >= 0 && _timeline.SelectedKey >= 0)
            {
                var track = _timeline.SelectedTrack;
                Apply(KalEdit.RemoveKey(_host.Program, track, _timeline.SelectedKey));
                _timeline.Select(track, -1);
            }
        };
        _removeTrack.Pressed += () =>
        {
            if (_timeline.SelectedTrack >= 0)
            {
                Apply(KalEdit.RemoveTrack(_host.Program, _timeline.SelectedTrack));
                _timeline.Select(-1, -1);
            }
        };
        VisibilityChanged += () =>
        {
            if (Visible)
                RefreshNow();
        };
    }

    private static readonly string[] SpeedLabels = { "0 %", "25 %", "50 %", "100 %" };
    private static readonly double[] SpeedValues = { 0.0, 0.25, 0.5, 1.0 };

    private LineEdit Field(string name, string tooltip) => new()
    {
        Name = name, TooltipText = tooltip, CustomMinimumSize = new Vector2(UiTheme.Px(90f), UiTheme.Px(UiTheme.ActionButtonHeight)), SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
    };

    private static Button MakeButton(string name, string text, string tooltip)
    {
        var b = UiKit.ActionButton(text, tooltip);
        b.Name = name;
        return b;
    }

    // ── What the harness reads ───────────────────────────────────────────────────────

    /// <summary>The timeline control.</summary>
    public KalTimeline Timeline => _timeline;

    /// <summary>The track count drawn.</summary>
    public int TrackCount => _timeline.LaneCount;

    /// <summary>The status line.</summary>
    public string StatusText => _status.Text;

    /// <summary>The time label ("3.2 / 10.0 s, playing").</summary>
    public string TimeText => _time.Text;

    /// <summary>The play or pause button's text.</summary>
    public string PlayText => _playPause.Text;

    public OptionButton PartChoice => _partChoice;

    public OptionButton FieldChoice => _fieldChoice;

    public Button AddTrackButton => _addTrack;

    public Button MirrorsButton => _mirrors;

    public LineEdit LengthField => _length;

    public LineEdit KeyTimeField => _keyTime;

    public LineEdit KeyValueField => _keyValue;

    public Button AddKeyButton => _addKey;

    public Button DeleteKeyButton => _deleteKey;

    public Button RemoveTrackButton => _removeTrack;

    public Button CopyKeyButton => _copyKey;

    public Button PasteKeyButton => _pasteKey;

    public HBoxContainer ModeRow => _mode;

    public HBoxContainer SpeedRow => _speed;

    public HBoxContainer InterpolationRow => _keyInterpolation;

    /// <summary>The playback buttons by name (Start, Reverse, PlayPause, Forward, Stop, End).</summary>
    public IReadOnlyList<Button> PlaybackButtons => _playButtons;

    /// <summary>Opens or closes the window (refreshing it when it opens) and sizes it to the screen.</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
        {
            Fit();
            RefreshNow();
        }
    }

    /// <summary>Sizes the window the one way every window is sized (<see cref="DraggablePanel.FitToScreen"/>).</summary>
    public void Fit() => FitToScreen(new Vector2(UiTheme.Px(Width), UiTheme.Px(Height)), new Vector2(UiTheme.Px(520f), UiTheme.Px(420f)));

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        if (!_host.Program.Equals(_shown))
            RefreshNow();
        UpdatePlayback();
    }

    // ── Showing ──────────────────────────────────────────────────────────────────────

    /// <summary>Redraws everything from the host (the program changed, or the window opened).</summary>
    public void RefreshNow()
    {
        _building = true;
        var program = _host.Program;
        _shown = program;
        _targets = _host.Targets;
        var byId = _targets.ToDictionary(t => t.PartId, StringComparer.Ordinal);
        var labels = new List<string>();
        var ranges = new List<(double, double)>();
        foreach (var track in program.Tracks)
        {
            if (byId.TryGetValue(track.PartId, out var target))
            {
                labels.Add(target.TrackLabel(track.Field));
                ranges.Add(KalFields.IsSwitch(track.Field) ? (0.0, 1.0) : target.Range(track.Field));
            }
            else
            {
                labels.Add(Txt.Get("#PERI_kal_part_gone_x", track.Field.ToString()));
                var (lo, hi) = track.Keys.Count == 0 ? (0.0, 1.0) : (track.Keys.Min(k => k.Value), track.Keys.Max(k => k.Value));
                ranges.Add((lo, hi > lo ? hi : lo + 1.0));
            }
        }
        _timeline.SetProgram(program, labels, ranges, _host.Info?.PlayHead ?? 0.0);
        var previousPart = _partChoice.Selected;
        var previousField = _fieldChoice.Selected;
        _partChoice.Clear();
        foreach (var t in _targets)
            _partChoice.AddItem(t.Title);
        if (_targets.Count > 0)
            _partChoice.Selected = System.Math.Clamp(previousPart, 0, _targets.Count - 1);
        FillFields();
        // The picker keeps what the player chose across a redraw.
        if (previousField >= 0 && previousField < _fieldChoice.ItemCount)
            _fieldChoice.Selected = previousField;
        UiKit.SetSegment(_mode, (int)program.Mode);
        var speedIndex = Array.FindIndex(SpeedValues, v => System.Math.Abs(v - program.Speed) < 1e-9);
        UiKit.SetSegment(_speed, speedIndex);
        _length.Text = program.Length.ToString("0.###", CultureInfo.InvariantCulture);
        _position.MaxValue = System.Math.Max(0.001, program.Duration);
        ShowKey();
        var noTargets = _targets.Count == 0;
        _addTrack.Disabled = noTargets;
        _partChoice.Disabled = noTargets;
        _fieldChoice.Disabled = noTargets;
        foreach (var b in _playButtons)
            b.Disabled = !_host.CanPlay;
        _position.Editable = _host.CanPlay;
        _building = false;
        UpdatePlayback();
        if (noTargets)
            Say(Txt.Get("#PERI_kal_the_vessel_has_no_servo_or_rotor_to"));
        else if (!_host.CanPlay)
            Say(Txt.Get("#PERI_kal_playback_runs_in_flight_edit_here_pr"));
    }

    private void FillFields()
    {
        _fieldChoice.Clear();
        if (_partChoice.Selected < 0 || _partChoice.Selected >= _targets.Count)
            return;
        var target = _targets[_partChoice.Selected];
        foreach (var f in target.Fields)
            _fieldChoice.AddItem(target.Label(f));
        if (_fieldChoice.ItemCount > 0)
            _fieldChoice.Selected = 0;
    }

    private void UpdatePlayback()
    {
        var info = _host.Info;
        if (info is not { } i)
        {
            _time.Text = Txt.Get("#PERI_kal_x_s_long", _host.Program.Duration.ToString("0.0", CultureInfo.InvariantCulture));
            _playPause.Text = Txt.Get("#PERI_kal_play");
            return;
        }
        _timeline.SetPlayHead(i.PlayHead);
        var state = i.NoPower ? Txt.Get("#PERI_kal_no_power") : i.Run switch { KalRun.Playing => i.Direction < 0 ? Txt.Get("#PERI_kal_playing_in_reverse") : Txt.Get("#PERI_kal_playing"), KalRun.Paused => Txt.Get("#PERI_fx_paused"), _ => Txt.Get("#PERI_kal_stopped") };
        _time.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} s, {2}", i.PlayHead, i.Duration, state);
        _playPause.Text = i.Run == KalRun.Playing ? Txt.Get("#PERI_kal_pause") : Txt.Get("#PERI_kal_play");
        _sliderBusy = true;
        _position.Value = i.PlayHead;
        _sliderBusy = false;
    }

    private void ShowKey()
    {
        var wasBuilding = _building;
        _building = true;
        var track = _timeline.SelectedTrack;
        var key = SelectedKeyOf();
        var hasTrack = track >= 0 && track < _host.Program.Tracks.Count;
        _removeTrack.Disabled = !hasTrack;
        _addKey.Disabled = !hasTrack;
        _deleteKey.Disabled = key is null;
        _copyKey.Disabled = key is null;
        _pasteKey.Disabled = !hasTrack || _clipboard is null;
        _keyTime.Editable = key is not null;
        _keyValue.Editable = key is not null;
        _keyIn.Editable = key is not null;
        _keyOut.Editable = key is not null;
        if (key is { } k)
        {
            _keyTime.Text = k.Time.ToString("0.###", CultureInfo.InvariantCulture);
            _keyValue.Text = k.Value.ToString("0.###", CultureInfo.InvariantCulture);
            _keyIn.Text = TangentText(k.InTangent);
            _keyOut.Text = TangentText(k.OutTangent);
            // Linear, Smooth (flat tangents) and Step are the modes; a key whose tangents were typed (or came so from a file) is free: none of the three.
            UiKit.SetSegment(_keyInterpolation, k.Mode switch { KalTangents.Auto => 0, KalTangents.Flat => 1, KalTangents.Step => 2, _ => -1 });
        }
        else
        {
            _keyTime.Text = string.Empty;
            _keyValue.Text = string.Empty;
            _keyIn.Text = string.Empty;
            _keyOut.Text = string.Empty;
            UiKit.SetSegment(_keyInterpolation, -1);
        }
        _building = wasBuilding;
    }

    private static string TangentText(double tangent) => double.IsPositiveInfinity(tangent) ? "inf" : tangent.ToString("0.###", CultureInfo.InvariantCulture);

    private void Say(string text) => _status.Text = text;

    // ── Editing ──────────────────────────────────────────────────────────────────────

    private KalKey? SelectedKeyOf()
    {
        var p = _host.Program;
        var t = _timeline.SelectedTrack;
        var k = _timeline.SelectedKey;
        return t >= 0 && t < p.Tracks.Count && k >= 0 && k < p.Tracks[t].Keys.Count ? p.Tracks[t].Keys[k] : null;
    }

    private int SelectedTrackOrFirst() => _timeline.SelectedTrack >= 0 ? _timeline.SelectedTrack : (_host.Program.Tracks.Count > 0 ? 0 : -1);

    private double HeadOrEnd()
    {
        var head = _host.Info?.PlayHead ?? _host.Program.Duration;
        var track = SelectedTrackOrFirst();
        // A key already stands at the play head: the new one goes a second after the last.
        if (track >= 0 && _host.Program.Tracks[track].Keys.Any(k => System.Math.Abs(k.Time - head) < KalEdit.SameTime))
            return _host.Program.Tracks[track].EndTime + 1.0;
        return head;
    }

    private void Apply(KalProgram program)
    {
        if (program.Equals(_host.Program))
            return;
        _host.SetProgram(program);
        RefreshNow();
    }

    private (double Min, double Max) RangeOf(int track)
    {
        var t = _host.Program.Tracks[track];
        var target = _targets.FirstOrDefault(p => p.PartId == t.PartId);
        return target is null ? (double.NegativeInfinity, double.PositiveInfinity) : KalFields.IsSwitch(t.Field) ? (0.0, 1.0) : target.Range(t.Field);
    }

    private void AddTrackPressed()
    {
        if (_partChoice.Selected < 0 || _partChoice.Selected >= _targets.Count || _fieldChoice.Selected < 0)
            return;
        var target = _targets[_partChoice.Selected];
        var field = target.Fields[_fieldChoice.Selected];
        var ids = _mirrors.ButtonPressed ? _host.Mirrors(target.PartId) : new[] { target.PartId };
        var program = _host.Program;
        var before = program.Tracks.Count;
        foreach (var id in ids)
        {
            var part = _targets.FirstOrDefault(t => t.PartId == id);
            if (part is null || !part.Fields.Contains(field))
                continue;
            var (lo, hi) = KalFields.IsSwitch(field) ? (0.0, 1.0) : part.Range(field);
            program = KalEdit.AddTrack(program, id, field, System.Math.Clamp(_host.InitialValue(part, field), lo, hi));
        }
        Apply(program);
        if (program.Tracks.Count == before)
            Say(before >= KalConstants.MaxTracks ? Txt.Get("#PERI_kal_the_program_is_full") : Txt.Get("#PERI_kal_that_track_exists_already"));
        else
        {
            Say(string.Empty);
            _timeline.Select(program.Tracks.Count - 1, 0);
        }
    }

    private void AddKeyAtTime(int track, double time)
    {
        if (track < 0 || track >= _host.Program.Tracks.Count)
            return;
        var t = _host.Program.Tracks[track];
        var value = KalPlayback.Evaluate(t, time) ?? 0.0;
        var program = KalEdit.AddKey(_host.Program, track, time, value);
        if (program.Equals(_host.Program))
        {
            Say(Txt.Get("#PERI_kal_the_track_is_full"));
            return;
        }
        Apply(program);
        var index = program.Tracks[track].Keys.ToList().FindIndex(k => System.Math.Abs(k.Time - System.Math.Max(0.0, time)) < KalEdit.SameTime);
        _timeline.Select(track, index);
    }

    private void CommitKey()
    {
        if (_building || SelectedKeyOf() is not { } key)
            return;
        var track = _timeline.SelectedTrack;
        if (!double.TryParse(_keyTime.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var time)
            || !double.TryParse(_keyValue.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            ShowKey();
            return;
        }
        var (min, max) = RangeOf(track);
        var edited = key with { Time = System.Math.Max(0.0, time), Value = System.Math.Clamp(value, min, max) };
        if (edited == key)
            return;
        var program = KalEdit.SetKey(_host.Program, track, _timeline.SelectedKey, edited, out var index);
        Apply(program);
        _timeline.Select(track, index);
    }

    private void SetTangentMode(int i)
    {
        if (_building || SelectedKeyOf() is not { } key)
            return;
        var track = _timeline.SelectedTrack;
        var program = KalEdit.SetKey(_host.Program, track, _timeline.SelectedKey, KalEdit.WithMode(key, i switch { 1 => KalTangents.Flat, 2 => KalTangents.Step, _ => KalTangents.Auto }), out var index);
        Apply(program);
        _timeline.Select(track, index);
    }

    private void CommitTangents()
    {
        if (_building || SelectedKeyOf() is not { } key)
            return;
        static bool Parse(string text, out double value)
        {
            if (text.Trim().Equals("inf", StringComparison.OrdinalIgnoreCase))
            {
                value = double.PositiveInfinity;
                return true;
            }
            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value);
        }
        if (!Parse(_keyIn.Text, out var tangentIn) || !Parse(_keyOut.Text, out var tangentOut))
        {
            ShowKey();
            return;
        }
        if (System.Math.Abs(tangentIn - key.InTangent) < 1e-9 && (tangentOut == key.OutTangent || System.Math.Abs(tangentOut - key.OutTangent) < 1e-9))
            return;
        var track = _timeline.SelectedTrack;
        var program = KalEdit.SetKey(_host.Program, track, _timeline.SelectedKey, key with { InTangent = tangentIn, OutTangent = tangentOut, Mode = KalTangents.Free }, out var index);
        Apply(program);
        _timeline.Select(track, index);
    }

    private void PasteKey()
    {
        var track = SelectedTrackOrFirst();
        if (track < 0 || _clipboard is not { } copied)
            return;
        var (min, max) = RangeOf(track);
        var program = KalEdit.PasteKey(_host.Program, track, copied with { Value = System.Math.Clamp(copied.Value, min, max) }, HeadOrEnd());
        Apply(program);
    }

    private void CommitLength()
    {
        if (_building)
            return;
        if (!double.TryParse(_length.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var length))
        {
            RefreshNow();
            return;
        }
        Apply(_host.Program.WithLength(length > 0 ? length : null));
    }
}
