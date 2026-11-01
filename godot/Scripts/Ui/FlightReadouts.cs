// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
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
        (StabilityHoldMode.Current, null, "SAS", "assist: hold the current attitude"),
        (StabilityHoldMode.Prograde, NavballSymbols.Symbol.Prograde, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Prograde)),
        (StabilityHoldMode.Retrograde, NavballSymbols.Symbol.Retrograde, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Retrograde)),
        (StabilityHoldMode.Normal, NavballSymbols.Symbol.Normal, "", NavballSymbols.NameOf(NavballSymbols.Symbol.Normal)),
        (StabilityHoldMode.AntiNormal, NavballSymbols.Symbol.AntiNormal, "", NavballSymbols.NameOf(NavballSymbols.Symbol.AntiNormal)),
        (StabilityHoldMode.RadialOut, NavballSymbols.Symbol.RadialOut, "", NavballSymbols.NameOf(NavballSymbols.Symbol.RadialOut)),
        (StabilityHoldMode.RadialIn, NavballSymbols.Symbol.RadialIn, "", NavballSymbols.NameOf(NavballSymbols.Symbol.RadialIn)),
        (StabilityHoldMode.Up, null, "UP", "hold the local vertical, away from the body's centre (landing aid)"),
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
    private readonly Label _attitude;
    private readonly Label _totalDeltaV;
    private readonly Label _coordinates;
    private readonly Label _aboveTerrain;
    private readonly Label _biome;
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
        var (radarRow, radar) = UiKit.Row("RADAR ALTITUDE", "0 m");
        var (seaRow, sea) = UiKit.Row("SEA LEVEL", "0 m");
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
        var (apRow, ap) = UiKit.Row("APOAPSIS", "—");
        var (peRow, pe) = UiKit.Row("PERIAPSIS", "0 m");
        var (twrRow, twr) = UiKit.Row("THRUST / WEIGHT", "0.00");
        var (attRow, att) = UiKit.Row("ATTITUDE", "h 0°  p 0°  r 0°");
        var (dvRow, dv) = UiKit.Row("DELTA-V (VAC)", "—");
        var (posRow, pos) = UiKit.Row("LAT / LON", "0.000  0.000");
        var (terrainRow, terrain) = UiKit.Row("ABOVE TERRAIN", "0.0 m");
        var (biomeRow, biome) = UiKit.Row("BIOME", "\u2014");
        _coordinates = pos;
        _aboveTerrain = terrain;
        _biome = biome;
        _coordinateRows = new Control[] { posRow, terrainRow, biomeRow };
        biomeRow.Name = "BiomeRow";
        posRow.Name = "CoordinatesRow";
        terrainRow.Name = "AboveTerrainRow";
        _apoapsis = ap;
        _periapsis = pe;
        _twr = twr;
        _attitude = att;
        _totalDeltaV = dv;
        apRow.Name = "ApoapsisRow";
        peRow.Name = "PeriapsisRow";
        twrRow.Name = "TwrRow";
        attRow.Name = "AttitudeRow";
        dvRow.Name = "DeltaVRow";
        data.AddChild(apRow);
        data.AddChild(peRow);
        data.AddChild(twrRow);
        data.AddChild(attRow);
        data.AddChild(dvRow);
        data.AddChild(posRow);
        data.AddChild(terrainRow);
        data.AddChild(biomeRow);
        data.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.AltitudePanelWidth), 0);
        _dataPanel = UiKit.Panel(data);
        _dataPanel.Name = "DataPanel";
        AddChild(_dataPanel);

        // Hold buttons (left column).
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var (mode, symbol, text, tooltip) in HoldButtons)
        {
            var button = UiKit.IconButton(symbol is { } s ? NavballSymbols.Get(s) : null, text, tooltip);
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
                _rcsButton = UiKit.IconButton(null, "RCS", "reaction control system: on or off");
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
                _brakeButton = UiKit.IconButton(null, "BRK", "brakes (the key holds them; a click keeps them on)");
                _brakeButton.Name = "BrakeButton";
                _gearButton = UiKit.IconButton(null, "GEAR", "landing gear");
                _gearButton.Name = "GearButton";
                _lightsButton = UiKit.IconButton(null, "LGT", "lights");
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
        var (stageRow, stage) = UiKit.Row("STAGE", "0");
        var (utRow, ut) = UiKit.Row("Date", "Year 1, Day 1, 00:00:00");
        var (warpRow, warp) = UiKit.Row("WARP", "1x");
        _stage = stage;
        _ut = ut;
        _warp = warp;
        status.AddChild(stageRow);
        status.AddChild(utRow);
        status.AddChild(warpRow);
        status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StatusPanelWidth), 0);
        _statusPanel = UiKit.Panel(status);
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

    /// <summary>The coordinates and height-over-terrain texts as drawn (plan 337).</summary>
    public (string Coordinates, string AboveTerrain, bool Visible) CoordinateTexts => (_coordinates.Text, _aboveTerrain.Text, _coordinateRows[0].Visible);

    /// <summary>The biome row's text as drawn (plan 343).</summary>
    public string BiomeText => _biome.Text;

    /// <summary>The orbit, thrust and attitude panel (the harness reads its place and size).</summary>
    public Control DataPanel => _dataPanel;

    /// <summary>What the data rows show now (the harness compares it with the snapshot's own texts).</summary>
    public readonly record struct DataTexts(string Apoapsis, string Periapsis, string Twr, string Attitude, string TotalDeltaV);

    /// <summary>The data rows' texts as drawn.</summary>
    public DataTexts Data => new(_apoapsis.Text, _periapsis.Text, _twr.Text, _attitude.Text, _totalDeltaV.Text);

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
            return symbol is { } s ? "hold " + Periapsis.Sim.Presentation.HudText.NavMarkerName(NavballSymbols.TitleOf(s), view) : tooltip;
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
        Put(_attitude, HudText.AttitudeLine(snapshot));
        Put(_totalDeltaV, HudText.TotalDeltaVValue(snapshot.CraftTotalDeltaV));
        Put(_coordinates, HudText.CoordinatesValue(snapshot));
        Put(_aboveTerrain, HudText.AboveTerrainValue(snapshot));
        Put(_biome, HudText.BiomeValue(snapshot));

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
                button.TooltipText = "Stability assist: " + snapshot.SasRefusal;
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
