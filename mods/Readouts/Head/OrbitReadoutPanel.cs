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
/// Plan 2029: the orbit and thrust box of the flight (moved out of <c>FlightReadouts</c>, where it was plan 308's box). It sits in the right-hand column beside the
/// centre clear region, under the top margin, and shows five rows: apoapsis and periapsis (the orbit), thrust-to-weight and total delta-v (the craft's thrust and
/// stages), and the latitude and longitude row (shown when the graphics setting asks for it, plan 337). Same rows, names, sizes, fonts, placement and text rules as
/// before the move: the texts come from <see cref="HudText"/>, the placement from <see cref="UiTheme.CentreClearRegion"/>.
/// </summary>
public sealed class OrbitReadoutPanel : IModFlightPanel
{
    /// <summary>The panel's name across mods: the mod's id and the panel's own name.</summary>
    public const string PanelKey = ReadoutsMod.ModId + "/orbit";

    /// <summary>The panel's box (the scene node <c>DataPanel</c>, as the flight had it).</summary>
    private readonly PanelContainer _panel;

    /// <summary>The apoapsis row's value label (written only when the text changes; see <see cref="Put"/>).</summary>
    private readonly Label _apoapsis;

    /// <summary>The periapsis row's value label.</summary>
    private readonly Label _periapsis;

    /// <summary>The thrust-to-weight row's value label.</summary>
    private readonly Label _twr;

    /// <summary>The total delta-v row's value label.</summary>
    private readonly Label _totalDeltaV;

    /// <summary>The position row's value label (latitude and longitude).</summary>
    private readonly Label _coordinates;

    /// <summary>The position row (latitude and longitude), kept to show or hide it.</summary>
    private readonly Control _coordinateRow;

    /// <summary>The texts last written to each label, so an unchanged text is not written again (plan 391: a text write relays the label out).</summary>
    private readonly Dictionary<Label, string> _shown = new();

    /// <summary>Builds the box with its five rows. Nothing is placed yet: <see cref="Place"/> does that when the layout runs.</summary>
    public OrbitReadoutPanel()
    {
        // Step 1: the box's content is a column of rows, each a caption and a value (the kit's row, as the flight's other boxes use it).
        var data = new VBoxContainer { MouseFilter = Godot.Control.MouseFilterEnum.Ignore };
        var (apRow, ap) = UiKit.Row(Txt.Get("#PERI_hud_apoapsis"), "—");
        var (peRow, pe) = UiKit.Row(Txt.Get("#PERI_hud_periapsis"), "0 m");
        var (twrRow, twr) = UiKit.Row(Txt.Get("#PERI_hud_twr"), "0.00");
        // Owner, 2026-11-02: no attitude, height-over-terrain or biome rows (the navball has the height, the situation line the biome).
        var (dvRow, dv) = UiKit.Row(Txt.Get("#PERI_hud_delta_v"), "—");
        var (posRow, pos) = UiKit.Row(Txt.Get("#PERI_hud_lat_lon"), "0.000  0.000");
        _apoapsis = ap;
        _periapsis = pe;
        _twr = twr;
        _totalDeltaV = dv;
        _coordinates = pos;
        _coordinateRow = posRow;
        // Step 2: the rows keep the names the flight's harness and tests read (ApoapsisRow, PeriapsisRow, TwrRow, DeltaVRow, CoordinatesRow).
        apRow.Name = "ApoapsisRow";
        peRow.Name = "PeriapsisRow";
        twrRow.Name = "TwrRow";
        dvRow.Name = "DeltaVRow";
        posRow.Name = "CoordinatesRow";
        data.AddChild(apRow);
        data.AddChild(peRow);
        data.AddChild(twrRow);
        data.AddChild(dvRow);
        data.AddChild(posRow);
        // Step 3: the box is as wide as the altitude box (the two columns of the top band match), and it takes the flight's panel look.
        data.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.AltitudePanelWidth), 0);
        _panel = UiKit.Panel(data);
        _panel.Name = "DataPanel";
        // Step 4: on its first frame the box places itself, as the flight's readouts did (a deferred call, after the layout has sized it).
        _panel.Ready += () => Callable.From(() => Place(new FlightPanelLayout())).CallDeferred();
    }

    /// <inheritdoc />
    public string Key => PanelKey;

    /// <inheritdoc />
    public Control Control => _panel;

    /// <inheritdoc />
    public bool RightOfCentre => true;

    /// <summary>The box's place and size (the harness and the layout read them).</summary>
    public Control Box => _panel;

    /// <summary>
    /// Plan 337: shows or hides the latitude and longitude row (the graphics setting). A change re-fits the box.
    /// </summary>
    public void SetCoordinatesVisible(bool visible)
    {
        if (_coordinateRow.Visible == visible)
            return;
        _coordinateRow.Visible = visible;
        _panel.ResetSize();
    }

    /// <summary>The coordinates text as drawn, and whether its row shows (plan 337; the harness reads it).</summary>
    public (string Coordinates, bool Visible) CoordinateTexts => (_coordinates.Text, _coordinateRow.Visible);

    /// <summary>What the value rows show now (the harness compares them with the snapshot's own texts).</summary>
    public readonly record struct DataTexts(string Apoapsis, string Periapsis, string Twr, string TotalDeltaV);

    /// <summary>The value rows' texts as drawn.</summary>
    public DataTexts Data => new(_apoapsis.Text, _periapsis.Text, _twr.Text, _totalDeltaV.Text);

    /// <inheritdoc />
    /// <remarks>The box needs nothing of the core's layout beyond the centre clear region, so the layout it is given is not read.</remarks>
    public void Place(in FlightPanelLayout layout)
    {
        // Step 1: the viewport and the same margin and gap the flight's layout uses (UiTheme, scaled by the UI scale).
        var size = _panel.GetViewportRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        var gap = UiTheme.Px(UiTheme.Gap);
        // Step 2: the box starts just right of the screen's clear centre, at the top margin (plan 321: the centre stays clear for the craft and the map).
        var centre = UiTheme.CentreClearRegion(size);
        _panel.ResetSize();
        _panel.Position = new Vector2(centre.End.X + gap, margin);
    }

    /// <inheritdoc />
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        // Step 1: each value is the same text the flight drew before the move (HudText is the one rule for every readout).
        Put(_apoapsis, HudText.ApoapsisValue(snapshot));
        Put(_periapsis, HudText.PeriapsisValue(snapshot));
        Put(_twr, HudText.TwrValue(snapshot));
        Put(_totalDeltaV, HudText.TotalDeltaVValue(snapshot.CraftTotalDeltaV));
        Put(_coordinates, HudText.CoordinatesValue(snapshot));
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
