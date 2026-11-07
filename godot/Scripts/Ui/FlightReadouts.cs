// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Txt =Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The flight readouts around the navball (plan 266): altitude (radar and sea level) with the situation line, the stability-assist hold
/// buttons (the modes of the Unity <c>BuildStabilityHoldPanel</c>, drawn by the shared <see cref="HudText.HoldButton"/> rule and set on
/// the session the same way), and a small status panel (stage, UT, warp). Text rules are <see cref="HudText"/>.
/// </summary>
public sealed partial class FlightReadouts : Control
{
    private static readonly (StabilityHoldMode Mode, NavballSymbols.Symbol? Symbol, string Text, string Tooltip)[] HoldButtons =
    {
        (StabilityHoldMode.Current, null, "SAS", "#PERI_hud_hold_current"),
        (StabilityHoldMode.Prograde, NavballSymbols.Symbol.Prograde, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Prograde)),
        (StabilityHoldMode.Retrograde, NavballSymbols.Symbol.Retrograde, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Retrograde)),
        (StabilityHoldMode.Normal, NavballSymbols.Symbol.Normal, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Normal)),
        (StabilityHoldMode.AntiNormal, NavballSymbols.Symbol.AntiNormal, "", NavballSymbols.NameOf(NavballSymbols.Symbol.AntiNormal)),
        (StabilityHoldMode.RadialOut, NavballSymbols.Symbol.RadialOut, "", NavballSymbols.NameOf(NavballSymbols.Symbol.RadialOut)),
        (StabilityHoldMode.RadialIn, NavballSymbols.Symbol.RadialIn, "", NavballSymbols.NameOf(NavballSymbols.Symbol.RadialIn)),
        (StabilityHoldMode.Up, null, "", "#PERI_hud_hold_up"),
        (StabilityHoldMode.Target, NavballSymbols.Symbol.Target, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Target)),
        (StabilityHoldMode.AntiTarget, NavballSymbols.Symbol.AntiTarget, "", NavballSymbols.NameOf(NavballSymbols.Symbol.AntiTarget)),
        (StabilityHoldMode.Manoeuvre, NavballSymbols.Symbol.Manoeuvre, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Manoeuvre)),
    };

    private readonly Dictionary<StabilityHoldMode, Button> _buttons = new();
    private readonly Label _radarValue;
    private readonly Label _seaValue;
    private readonly Label _situation;
    private readonly Label _stage;
    private readonly Label _ut;
    private readonly Label _warp;
    private Button? _rcsButton;
    private Button? _brakeButton, _gearButton, _lightsButton;
    private readonly PanelContainer _altitudePanel;
    private readonly PanelContainer _dataPanel;
    private readonly Label _apoapsis;
    private readonly Label _periapsis;
    private readonly Label _twr;
    private readonly Label _totalDeltaV;
    private readonly Label _coordinates;
    private readonly Control[] _coordinateRows;
    private readonly PanelContainer _holdPanel;
    private readonly PanelContainer _statusPanel;

    /// <summary>Builds the readouts. <paramref name="setHoldMode"/> sets the session's hold mode (a click on a hold button).</summary>
    public FlightReadouts(Action<StabilityHoldMode> setHoldMode, Action? clickAssist = null, Action? clickRcs = null,
        Action? clickBrake = null, Action? clickGear = null, Action? clickLights = null)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);

        // Altitude (top, left of the centre) with the situation line.
        var altitude = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var (radarRow, radar) = UiKit.Row(Txt.Get("#PERI_hud_radar_altitude"),"0 m");
        var (seaRow, sea) = UiKit.Row(Txt.Get("#PERI_hud_sea_level"),"0 m");
        _radarValue = radar;
        _seaValue = sea;
        _situation = UiKit.Text("", UiTheme.FontCaption, UiTheme.Accent);
        _situation.HorizontalAlignment = HorizontalAlignment.Center;
        altitude.AddChild(radarRow);
        altitude.AddChild(seaRow);
        altitude.AddChild(_situation);
        altitude.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.AltitudePanelWidth), 0);
        _altitudePanel = UiKit.Panel(altitude);
        AddChild(_altitudePanel);

        // Plan 308: the orbit, thrust and attitude readouts under the altitude (Ap/Pe, thrust-to-weight, heading/pitch/roll, the craft's total delta-v), the texts of HudText.
        var data = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var (apRow, ap) = UiKit.Row(Txt.Get("#PERI_hud_apoapsis"),"—");
        var (peRow, pe) = UiKit.Row(Txt.Get("#PERI_hud_periapsis"),"0 m");
        var (twrRow, twr) = UiKit.Row(Txt.Get("#PERI_hud_twr"),"0.00");
        // Owner, 2026-11-02: no attitude, height-over-terrain or biome rows (the navball has the height, the situation line the biome).
        var (dvRow, dv) = UiKit.Row(Txt.Get("#PERI_hud_delta_v"),"—");
        var (posRow, pos) = UiKit.Row(Txt.Get("#PERI_hud_lat_lon"),"0.000  0.000");
        _coordinates = pos;
        _coordinateRows = new Control[] { posRow };
        posRow.Name = "CoordinatesRow";
        _apoapsis = ap;
        _periapsis = pe;
        _twr = twr;
        _totalDeltaV = dv;
        apRow.Name = "ApoapsisRow";
        peRow.Name = "PeriapsisRow";
        twrRow.Name = "TwrRow";
        dvRow.Name = "DeltaVRow";
        data.AddChild(apRow);
        data.AddChild(peRow);
        data.AddChild(twrRow);
        data.AddChild(dvRow);
        data.AddChild(posRow);
        data.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.AltitudePanelWidth), 0);
        _dataPanel = UiKit.Panel(data);
        _dataPanel.Name = "DataPanel";
        AddChild(_dataPanel);

        // Hold buttons (left column).
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var (mode, symbol, text, tooltip) in HoldButtons)
        {
            var glyph = symbol is { } s ? NavballSymbols.Get(s) : mode == StabilityHoldMode.Up ? NavballSymbols.GetUp() : null;
            var button = UiKit.IconButton(glyph, text, tooltip.StartsWith('#') ? Txt.Get(tooltip) : tooltip);
            button.Name = mode.ToString();
            var captured = mode;
            if (mode == StabilityHoldMode.Current && clickAssist is not null)
                button.Pressed += clickAssist;
            else
                button.Pressed += () => setHoldMode(captured);
            _buttons[mode] = button;
            if (mode == StabilityHoldMode.Current)
            {
                // Plan 327: the RCS switch sits next to SAS, the same kind of button (lit while on); R and a click both toggle it.
                var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                top.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
                _rcsButton = UiKit.IconButton(null, "RCS", Txt.Get("#PERI_hud_rcs_tip"));
                _rcsButton.Name = "RcsButton";
                UiKit.WithHotkey(_rcsButton, "flight.toggle_rcs", inText: false);
                if (clickRcs is not null)
                    _rcsButton.Pressed += clickRcs;
                top.AddChild(button);
                top.AddChild(_rcsButton);
                column.AddChild(top);
                // Plan 340: the brake, gear and light switches in the same style, in a row of their own (B / G / U; lit = on, a click does what the key does).
                var switches = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                switches.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
                _brakeButton = UiKit.IconButton(null, "BRK", Txt.Get("#PERI_hud_brake_tip"));
                _brakeButton.Name = "BrakeButton";
                _gearButton = UiKit.IconButton(null, "GEAR", Txt.Get("#PERI_hud_gear_tip"));
                _gearButton.Name = "GearButton";
                _lightsButton = UiKit.IconButton(null, "LGT", Txt.Get("#PERI_hud_lights_tip"));
                _lightsButton.Name = "LightsButton";
                UiKit.WithHotkey(_brakeButton, "flight.brake", inText: false);
                UiKit.WithHotkey(_gearButton, "flight.gear", inText: false);
                UiKit.WithHotkey(_lightsButton, "flight.lights", inText: false);
                if (clickBrake is not null)
                    _brakeButton.Pressed += clickBrake;
                if (clickGear is not null)
                    _gearButton.Pressed += clickGear;
                if (clickLights is not null)
                    _lightsButton.Pressed += clickLights;
                switches.AddChild(_brakeButton);
                switches.AddChild(_gearButton);
                switches.AddChild(_lightsButton);
                column.AddChild(switches);
            }
            else
            {
                column.AddChild(button);
            }
        }
        _holdPanel = UiKit.Panel(column);
        AddChild(_holdPanel);

        // Status (top left).
        var status = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var (stageRow, stage) = UiKit.Row(Txt.Get("#PERI_hud_stage"),"0");
        var (utRow, ut) = UiKit.Row(Txt.Get("#PERI_hud_date"),"Year 1, Day 1, 00:00:00");
        var (warpRow, warp) = UiKit.Row(Txt.Get("#PERI_hud_warp"),"1x");
        _stage = stage;
        _ut = ut;
        _warp = warp;
        status.AddChild(stageRow);
        status.AddChild(utRow);
        status.AddChild(warpRow);
        status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StatusPanelWidth), 0);
        _statusPanel = UiKit.Panel(status);
        // Plan 1486: the panel carries the tick-health tooltip (actual against chosen rate), so it must see the mouse.
        _statusPanel.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_statusPanel);
    }

    public override void _Ready() => CallDeferred(nameof(PlacePanels));

    /// <summary>Plan 337: shows or hides the latitude, longitude and height-over-terrain rows (the graphics setting).</summary>
    public void SetCoordinatesVisible(bool visible)
    {
        if (_coordinateRows[0].Visible == visible)
            return;
        foreach (var row in _coordinateRows)
            row.Visible = visible;
        _dataPanel.ResetSize();
    }

    /// <summary>The coordinates text as drawn (plan 337).</summary>
    public (string Coordinates, bool Visible) CoordinateTexts => (_coordinates.Text, _coordinateRows[0].Visible);

    /// <summary>The orbit, thrust and attitude panel (the harness reads its place and size).</summary>
    public Control DataPanel => _dataPanel;

    /// <summary>What the data rows show now (the harness compares it with the snapshot's own texts).</summary>
    public readonly record struct DataTexts(string Apoapsis, string Periapsis, string Twr, string TotalDeltaV);

    /// <summary>The data rows' texts as drawn.</summary>
    public DataTexts Data => new(_apoapsis.Text, _periapsis.Text, _twr.Text, _totalDeltaV.Text);

    /// <summary>Puts the panels where they go for the viewport's size (the first frame, and again when it changes).</summary>
    public void PlacePanels()
    {
        var size = GetViewportRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        var gap = UiTheme.Px(UiTheme.Gap);
        // Plan 321: the screen centre stays clear. The altitude box ends just left of the clear region, the orbit, thrust and attitude box starts just right of it.
        var centre = UiTheme.CentreClearRegion(size);
        _statusPanel.ResetSize();
        _statusPanel.Position = new Vector2(margin, margin);
        _altitudePanel.ResetSize();
        double altitudeTop = margin;
        var altitudeLeft = centre.Position.X - gap - _altitudePanel.Size.X;
        // A narrow screen: the box would land on the status panel, so it goes under it (still left of the clear region).
        if (altitudeLeft < _statusPanel.Position.X + _statusPanel.Size.X + gap)
            altitudeTop = _statusPanel.Position.Y + _statusPanel.Size.Y + gap;
        _altitudePanel.Position = new Vector2(altitudeLeft, altitudeTop);
        _dataPanel.ResetSize();
        _dataPanel.Position = new Vector2(centre.End.X + gap, margin);
        _holdPanel.ResetSize();
        // Plan 960: the bottom-left strip belongs to the version label; the window ends a gap above it, not on it.
        _holdPanel.Position = new Vector2(margin, size.Y - margin - gap - _holdPanel.Size.Y);
    }

    /// <summary>The altitude and situation box (the harness reads its place and size).</summary>
    public Control AltitudePanel => _altitudePanel;

    /// <summary>The status panel (stage, UT, warp).</summary>
    public Control StatusPanel => _statusPanel;

    /// <summary>The hold-button column.</summary>
    public Control HoldPanel => _holdPanel;

    /// <summary>The RCS switch button next to SAS (plan 327; the harness reads its look).</summary>
    public Button RcsButton => _rcsButton!;

    /// <summary>The brake, gear and light buttons (plan 340; the harness reads their look and clicks them).</summary>
    public Button BrakeButton => _brakeButton!;
    public Button GearButton => _gearButton!;
    public Button LightsButton => _lightsButton!;

    /// <summary>The hold button of a mode (harness reads its look).</summary>
    public Button HoldButton(StabilityHoldMode mode) => _buttons[mode];

    /// <summary>Plan 831: the hover text of a hold button as it reads in the given view ("hold Prograde (target)", "hold Target").</summary>
    public static string HoldTooltip(StabilityHoldMode mode, Periapsis.Sim.Presentation.FlightViewMode view)
    {
        foreach (var (m, symbol, _, tooltip) in HoldButtons)
        {
            if (m != mode)
                continue;
            return symbol is { } s ? Txt.Get("#PERI_nav_hold_marker", Periapsis.Sim.Presentation.HudText.NavMarkerName(NavballSymbols.TitleOf(s), view)) : tooltip.StartsWith('#') ? Txt.Get(tooltip) : tooltip;
        }
        return "";
    }

    /// <summary>Updates the readouts from one snapshot.</summary>
    private readonly Dictionary<Label, string> _shown = new();

    /// <summary>Plan 391: sets a label's text only when it is not what the label shows (a text write marshals the string and relays out the label even when it is unchanged).</summary>
    private void Put(Label label, string text)
    {
        if (_shown.TryGetValue(label, out var current) && string.Equals(current, text, StringComparison.Ordinal))
            return;
        _shown[label] = text;
        label.Text = text;
    }

    private TickHealthState _tickState = TickHealthState.Normal;
    private bool _tickShown;
    private int _tickActual10 = int.MinValue;
    private int _tickTarget10 = int.MinValue;

    /// <summary>The colour state of the date and warp marker (plan 1486).</summary>
    public TickHealthState TickState => _tickState;

    /// <summary>The colour of the date and warp texts as drawn (the harness reads it).</summary>
    public Color MarkerColour => TickColour(_tickState);

    /// <summary>The marker's tooltip as set (the harness reads it).</summary>
    public string MarkerTooltip => _statusPanel.TooltipText;

    private static Color TickColour(TickHealthState state) => state switch
    {
        TickHealthState.Stretched => UiTheme.Warning,
        TickHealthState.Slowed => UiTheme.Danger,
        _ => UiTheme.Text,
    };

    /// <summary>
    /// Plan 1486: colours the date and warp texts (normal, yellow while ticks are stretched, red while time runs slow) and writes the tooltip with the actual rate against the chosen one.
    /// A node is written only when the state or the one-decimal rates change; this runs every frame.
    /// </summary>
    public void SetTickHealth(TickHealthState state, double actualRate, double targetRate)
    {
        var changed = !_tickShown || state != _tickState;
        var actual10 = (int)System.Math.Round(actualRate * 10.0);
        var target10 = (int)System.Math.Round(targetRate * 10.0);
        if (!changed && actual10 == _tickActual10 && target10 == _tickTarget10)
            return;
        if (changed)
        {
            _tickShown = true;
            _tickState = state;
            var colour = TickColour(state);
            _ut.AddThemeColorOverride("font_color", colour);
            _warp.AddThemeColorOverride("font_color", colour);
        }
        _tickActual10 = actual10;
        _tickTarget10 = target10;
        var key = state switch
        {
            TickHealthState.Stretched => "#PERI_hud_tick_stretched",
            TickHealthState.Slowed => "#PERI_hud_tick_slowed",
            _ => "#PERI_hud_tick_ok",
        };
        _statusPanel.TooltipText = Txt.Get(key,
            (actual10 / 10.0).ToString("0.#", CultureInfo.InvariantCulture),
            (target10 / 10.0).ToString("0.#", CultureInfo.InvariantCulture));
    }

    public void Refresh(in FlightHudSnapshot snapshot, int stage, double universalTime, double warp)
    {
        Put(_radarValue, HudText.FormatDistance(snapshot.RadarAltitudeMetres));
        Put(_seaValue, HudText.FormatDistance(snapshot.SeaLevelAltitudeMetres));
        Put(_situation, HudText.SituationLine(snapshot));
        Put(_stage, stage.ToString(CultureInfo.InvariantCulture));
        Put(_ut, Periapsis.Sim.Presentation.TrackingStationModel.FormatUniversalTime(universalTime));
        Put(_warp, warp.ToString("0", CultureInfo.InvariantCulture) + "x");
        Put(_apoapsis, HudText.ApoapsisValue(snapshot));
        Put(_periapsis, HudText.PeriapsisValue(snapshot));
        Put(_twr, HudText.TwrValue(snapshot));
        Put(_totalDeltaV, HudText.TotalDeltaVValue(snapshot.CraftTotalDeltaV));
        Put(_coordinates, HudText.CoordinatesValue(snapshot));

        foreach (var (mode, button) in _buttons)
        {
            var state = HudText.HoldButton(mode, snapshot);
            // Plan 327: with the assist off nothing is held, so no hold button may look armed (the shared rule keeps the armed mode lit; the SAS button was lit with SAS off).
            if (!snapshot.StabilityAssistEnabled && state == HudText.HoldButtonState.Active)
                state = HudText.HoldButtonState.Greyed;
            var look = state switch
            {
                HudText.HoldButtonState.Active => UiKit.ButtonLook.Active,
                HudText.HoldButtonState.Greyed => UiKit.ButtonLook.Dim,
                HudText.HoldButtonState.Unavailable => UiKit.ButtonLook.Disabled,
                _ => UiKit.ButtonLook.Idle,
            };
            UiKit.SetButtonLook(button, look);
            // Plan 408: no pilot and no SAS part: every assist button says why it is off.
            if (!snapshot.SasAvailable)
            {
                button.TooltipText = Txt.Get("#PERI_hud_sas_refusal", snapshot.SasRefusal ?? "");
                button.SetMeta("sas_tip", true);
            }
            else
            {
                // Plan 831: the button's hover text names the marker it arms, with the speed frame for prograde and retrograde.
                var tip = HoldTooltip(mode, snapshot.EffectiveViewMode);
                if (button.TooltipText != tip)
                    button.TooltipText = tip;
                if (button.HasMeta("sas_tip"))
                    button.RemoveMeta("sas_tip");
            }
        }
        if (_rcsButton is not null)
            UiKit.SetButtonLook(_rcsButton, snapshot.RcsEnabled ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Dim);
        // Plan 340: lit = on; a craft with no gear or no lights shows the switch as unavailable.
        if (_brakeButton is not null)
            UiKit.SetButtonLook(_brakeButton, snapshot.BrakesOn ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Dim);
        if (_gearButton is not null)
            UiKit.SetButtonLook(_gearButton, snapshot.GearDown is not { } g ? UiKit.ButtonLook.Disabled : g ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Dim);
        if (_lightsButton is not null)
            UiKit.SetButtonLook(_lightsButton, snapshot.LightsOn is not { } l ? UiKit.ButtonLook.Disabled : l ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Dim);
    }
}
