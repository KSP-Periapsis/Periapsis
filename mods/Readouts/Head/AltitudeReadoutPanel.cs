// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Mod.Readouts.Head;

/// <summary>
/// Plan 2082: the altitude box of the flight (moved out of <c>FlightReadouts</c>, where it was the top-left box beside the centre clear region). It sits left of the
/// centre, under the status panel at the top left (or at the top margin when the screen is wide enough), and shows three lines: the radar altitude, the sea-level
/// altitude and the situation line (landed, flying, orbiting and so on). Same rows, sizes, fonts, placement and text rules as before the move: the texts come from
/// <see cref="HudText"/>, the placement from <see cref="UiTheme.CentreClearRegion"/> and the status panel's rectangle the layout passes in.
/// </summary>
public sealed class AltitudeReadoutPanel : IModFlightPanel
{
    /// <summary>The panel's name across mods: the mod's id and the panel's own name.</summary>
    public const string PanelKey = ReadoutsMod.ModId + "/altitude";

    /// <summary>The panel's box (the flight's altitude box, as it was drawn before the move).</summary>
    private readonly PanelContainer _panel;

    /// <summary>The radar altitude's value label.</summary>
    private readonly Label _radar;

    /// <summary>The sea-level altitude's value label.</summary>
    private readonly Label _sea;

    /// <summary>The situation line (centred, under the two rows).</summary>
    private readonly Label _situation;

    /// <summary>The texts last written to each label, so an unchanged text is not written again (plan 391: a text write relays the label out).</summary>
    private readonly Dictionary<Label, string> _shown = new();

    /// <summary>The layout the box was last placed with, so its own first frame places it the same way.</summary>
    private FlightPanelLayout _layout;

    /// <summary>Builds the box with its two altitude rows and the situation line. Nothing is placed yet: <see cref="Place"/> does that when the layout runs.</summary>
    public AltitudeReadoutPanel()
    {
        // Step 1: the two altitude rows (the kit's row: a caption and a value) and the situation line under them.
        var altitude = new VBoxContainer { MouseFilter = Godot.Control.MouseFilterEnum.Ignore };
        var (radarRow, radar) = UiKit.Row(Txt.Get("#PERI_hud_radar_altitude"), "0 m");
        var (seaRow, sea) = UiKit.Row(Txt.Get("#PERI_hud_sea_level"), "0 m");
        _radar = radar;
        _sea = sea;
        _situation = UiKit.Text("", UiTheme.FontCaption, UiTheme.Accent);
        _situation.HorizontalAlignment = HorizontalAlignment.Center;
        altitude.AddChild(radarRow);
        altitude.AddChild(seaRow);
        altitude.AddChild(_situation);
        // Step 2: the box is as wide as the flight's column of boxes (the orbit box matches it), and it takes the flight's panel look.
        altitude.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.AltitudePanelWidth), 0);
        _panel = UiKit.Panel(altitude);
        _panel.Name = "AltitudePanel";
        // Step 3: on its first frame the box places itself with the layout it was last given (the flight places it again on every layout).
        _panel.Ready += () => Callable.From(() => Place(_layout)).CallDeferred();
    }

    /// <inheritdoc />
    public string Key => PanelKey;

    /// <inheritdoc />
    public Control Control => _panel;

    /// <inheritdoc />
    public bool RightOfCentre => false;

    /// <inheritdoc />
    public bool LeftOfCentre => true;

    /// <summary>The box's place and size (the harness and the layout read them).</summary>
    public Control Box => _panel;

    /// <summary>The texts the box shows now: radar altitude, sea-level altitude and the situation line (the harness compares them with the snapshot's own texts).</summary>
    public readonly record struct AltitudeTexts(string Radar, string Sea, string Situation);

    /// <summary>The texts as drawn.</summary>
    public AltitudeTexts Texts => new(_radar.Text, _sea.Text, _situation.Text);

    /// <inheritdoc />
    /// <remarks>
    /// The box lies left of the centre clear region, and when the screen is too narrow for it beside the status panel it goes under the status panel (still left of the
    /// clear region). Nothing else moves it: the flight's signal pill may push it down after this, as it always did.
    /// </remarks>
    public void Place(in FlightPanelLayout layout)
    {
        _layout = layout;
        // Step 1: the viewport and the same margin and gap the flight's layout uses (UiTheme, scaled by the UI scale).
        var size = _panel.GetViewportRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        var gap = UiTheme.Px(UiTheme.Gap);
        // Step 2: the screen centre stays clear (plan 321): the box ends just left of the clear region.
        var centre = UiTheme.CentreClearRegion(size);
        _panel.ResetSize();
        double top = margin;
        var left = centre.Position.X - gap - _panel.Size.X;
        // Step 3: a narrow screen: the box would land on the status panel, so it goes under it (still left of the clear region).
        if (left < layout.TopLeft.End.X + gap)
            top = layout.TopLeft.End.Y + gap;
        _panel.Position = new Vector2(left, (float)top);
    }

    /// <inheritdoc />
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        // Step 1: each line is the same text the flight drew before the move (HudText is the one rule for every readout).
        Put(_radar, HudText.FormatDistance(snapshot.RadarAltitudeMetres));
        Put(_sea, HudText.FormatDistance(snapshot.SeaLevelAltitudeMetres));
        Put(_situation, HudText.SituationLine(snapshot));
    }

    /// <summary>Sets a label's text only when it is not what the label already shows (plan 391).</summary>
    private void Put(Label label, string text)
    {
        if (_shown.TryGetValue(label, out var current) && string.Equals(current, text, StringComparison.Ordinal))
            return;
        _shown[label] = text;
        label.Text = text;
    }
}
