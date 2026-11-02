// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The scan instruments (plan 1416, S7 of plan 1400; the counterpart of the SCANsat mod's instruments panel): a small movable window of the flight's tool rail that reads out what the scans of the body have
/// revealed about the ground under the controlled vessel: place and altitude always, then terrain height, slope, biome, the resources and the nearest revealed anomaly, each only where the scan that gives it
/// covers the cell (otherwise "not scanned"). It reads <see cref="DemoFreePlaySession.ScanInstrumentsOf"/> only, four times a second while shown, and writes a label only when its text changed.
/// </summary>
public sealed partial class ScanInstrumentsPanel : DraggablePanel
{
    /// <summary>Seconds between two readings.</summary>
    public const double RefreshSeconds = 0.25;

    private readonly DemoFreePlaySession _session;
    private readonly Dictionary<string, Label> _values = new();
    private double _since = RefreshSeconds;

    /// <summary>The rows in order: key and label.</summary>
    public static readonly (string Key, string Label)[] Rows =
    {
        ("body", "Body"), ("position", "Position"), ("altitude", "Altitude"), ("terrain", "Terrain"), ("slope", "Slope"),
        ("biome", "Biome"), ("resources", "Resources"), ("anomaly", "Anomaly"),
    };

    public ScanInstrumentsPanel(DemoFreePlaySession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "scaninstruments";
        Visible = false;
        Name = "ScanInstrumentsPanel";
        CloseOnEscape = true;
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, "SCAN INSTRUMENTS", out _));
        var grid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore, Name = "Rows" };
        grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 2f));
        grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        foreach (var (key, label) in Rows)
        {
            grid.AddChild(UiKit.Text(label, UiTheme.FontCaption, UiTheme.TextDim));
            var value = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
            value.Name = "Value_" + key;
            value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _values[key] = value;
            grid.AddChild(value);
        }
        column.AddChild(grid);
        AddChild(column);
        VisibilityChanged += () =>
        {
            if (Visible)
            {
                Fit();
                Refresh();
            }
        };
    }

    /// <summary>Sizes the window and, unless the player moved it, puts it at the right, left of the tool rail.</summary>
    public void Fit()
    {
        var size = new Vector2(UiTheme.Px(330f), UiTheme.Px(250f));
        FitToScreen(size, size);
        if (!Moved)
            Position = new Vector2(UiTheme.Px(UiTheme.Margin), UiTheme.Px(150f)).Round(); // the free space under the status panel, left of the navball
    }

    /// <summary>The text of a row as drawn.</summary>
    public string ValueOf(string key) => _values.TryGetValue(key, out var label) ? label.Text : "";

    /// <summary>Counts time; reads the instruments four times a second while shown.</summary>
    public void Tick(double deltaSeconds)
    {
        if (!Visible)
            return;
        _since += deltaSeconds;
        if (_since >= RefreshSeconds)
            Refresh();
    }

    /// <summary>Reads the instruments now.</summary>
    public void Refresh()
    {
        _since = 0.0;
        var readout = _session.ScanInstrumentsOf();
        foreach (var (key, text) in Texts(readout))
            if (_values.TryGetValue(key, out var label) && label.Text != text)
                label.Text = text;
    }

    private const string NotScanned = "not scanned";

    private static IEnumerable<(string Key, string Text)> Texts(ScanInstrumentReadout? r)
    {
        var ci = CultureInfo.InvariantCulture;
        if (r is null)
        {
            foreach (var (key, _) in Rows)
                yield return (key, key == "body" ? "no body" : "");
            yield break;
        }
        yield return ("body", r.Body);
        yield return ("position", Degrees(r.LatitudeDegrees, "N", "S") + "  " + Degrees(r.LongitudeDegrees, "E", "W"));
        yield return ("altitude", Metres(r.AltitudeMetres));
        yield return ("terrain", r.TerrainMetres is { } t ? Metres(t) : NotScanned);
        yield return ("slope", r.SlopeDegrees is { } s ? s.ToString("0.0", ci) + " deg" : NotScanned);
        yield return ("biome", r.Biome ?? NotScanned);
        yield return ("resources", r.Resources.Count > 0
            ? string.Join(", ", r.Resources.Select(x => x.Name + " " + (x.Fraction * 100.0).ToString("0.0", ci) + " %"))
            : NotScanned);
        yield return ("anomaly", r.Anomaly is { } a
            ? a.Name + ", " + Metres(a.DistanceMetres) + ", bearing " + a.BearingDegrees.ToString("0", ci) + " deg"
            : "none revealed");
    }

    private static string Degrees(double value, string positive, string negative) =>
        Math.Abs(value).ToString("0.000", CultureInfo.InvariantCulture) + " " + (value >= 0.0 ? positive : negative);

    private static string Metres(double metres)
    {
        var ci = CultureInfo.InvariantCulture;
        return Math.Abs(metres) >= 10_000.0 ? (metres / 1000.0).ToString("0.0", ci) + " km" : metres.ToString("0", ci) + " m";
    }
}
