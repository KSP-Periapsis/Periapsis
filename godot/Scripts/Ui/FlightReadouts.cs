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
    private readonly Label _sas;
    private readonly Label _rcs;
    private readonly PanelContainer _altitudePanel;
    private readonly PanelContainer _holdPanel;
    private readonly PanelContainer _statusPanel;

    /// <summary>Builds the readouts. <paramref name="setHoldMode"/> sets the session's hold mode (a click on a hold button).</summary>
    public FlightReadouts(Action<StabilityHoldMode> setHoldMode)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);

        // Altitude (top centre) with the situation line.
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

        // Hold buttons (left column).
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var (mode, symbol, text, tooltip) in HoldButtons)
        {
            var button = UiKit.IconButton(symbol is { } s ? NavballSymbols.Get(s) : null, text, tooltip);
            button.Name = mode.ToString();
            var captured = mode;
            button.Pressed += () => setHoldMode(captured);
            _buttons[mode] = button;
            column.AddChild(button);
        }
        _holdPanel = UiKit.Panel(column);
        AddChild(_holdPanel);

        // Status (top left).
        var status = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var (stageRow, stage) = UiKit.Row("STAGE", "0");
        var (utRow, ut) = UiKit.Row("UT", "0 s");
        var (warpRow, warp) = UiKit.Row("WARP", "1x");
        _stage = stage;
        _ut = ut;
        _warp = warp;
        // Plan 279: the stability assist and RCS switches are shown, on in the good colour, off dim.
        var (sasRow, sas) = UiKit.Row("SAS", "ON");
        var (rcsRow, rcs) = UiKit.Row("RCS", "OFF");
        _sas = sas;
        _rcs = rcs;
        sasRow.Name = "SasRow";
        rcsRow.Name = "RcsRow";
        status.AddChild(stageRow);
        status.AddChild(utRow);
        status.AddChild(warpRow);
        status.AddChild(sasRow);
        status.AddChild(rcsRow);
        status.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.StatusPanelWidth), 0);
        _statusPanel = UiKit.Panel(status);
        AddChild(_statusPanel);
    }

    public override void _Ready() => CallDeferred(nameof(PlacePanels));

    private void PlacePanels()
    {
        var size = GetViewportRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        _statusPanel.Position = new Vector2(margin, margin);
        _altitudePanel.ResetSize();
        _altitudePanel.Position = new Vector2((size.X - _altitudePanel.Size.X) * 0.5f, margin);
        _holdPanel.ResetSize();
        _holdPanel.Position = new Vector2(margin, size.Y - margin - _holdPanel.Size.Y);
    }

    /// <summary>The stability-assist indicator's value label (the harness reads its text and colour).</summary>
    public Label SasIndicator => _sas;

    /// <summary>The RCS indicator's value label.</summary>
    public Label RcsIndicator => _rcs;

    private static void SetIndicator(Label label, bool on)
    {
        label.Text = HudText.ToggleStateText(on);
        label.AddThemeColorOverride("font_color", on ? UiTheme.Good : UiTheme.TextDim);
    }

    /// <summary>The hold button of a mode (harness reads its look).</summary>
    public Button HoldButton(StabilityHoldMode mode) => _buttons[mode];

    /// <summary>Updates the readouts from one snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot, int stage, double universalTime, double warp)
    {
        _radarValue.Text = HudText.FormatDistance(snapshot.RadarAltitudeMetres);
        _seaValue.Text = HudText.FormatDistance(snapshot.SeaLevelAltitudeMetres);
        _situation.Text = HudText.SituationLine(snapshot.Situation, snapshot.BiomeDisplayName);
        _stage.Text = stage.ToString(CultureInfo.InvariantCulture);
        _ut.Text = universalTime.ToString("#,##0.0", CultureInfo.InvariantCulture) + " s";
        _warp.Text = warp.ToString("0", CultureInfo.InvariantCulture) + "x";
        SetIndicator(_sas, snapshot.StabilityAssistEnabled);
        SetIndicator(_rcs, snapshot.RcsEnabled);

        foreach (var (mode, button) in _buttons)
        {
            var look = HudText.HoldButton(mode, snapshot) switch
            {
                HudText.HoldButtonState.Active => UiKit.ButtonLook.Active,
                HudText.HoldButtonState.Greyed => UiKit.ButtonLook.Dim,
                HudText.HoldButtonState.Unavailable => UiKit.ButtonLook.Disabled,
                _ => UiKit.ButtonLook.Idle,
            };
            UiKit.SetButtonLook(button, look);
        }
    }
}
