// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// Plan 2030: the scan instruments (plan 1416, S7 of plan 1400) as a section of the scan map window, not a window of its own. It reads what the scans of the body have
/// revealed about the ground under the controlled vessel: the place and altitude always, then terrain height, slope, biome, the resources and the nearest revealed
/// anomaly, each only where the scan that gives it covers the cell (otherwise "not scanned"). It reads <see cref="DemoFreePlaySession.ScanInstrumentsOf"/> only, and
/// writes a label only when its text changed. The texts are the ones the instruments window showed (the same rules and number formats), now taken from the string keys.
/// </summary>
public sealed partial class ScanInstrumentsSection : VBoxContainer
{
    /// <summary>The rows in order: the key the harness reads them by, and the string key of the row's caption.</summary>
    public static readonly (string Key, string Label)[] Rows =
    {
        ("body", "#PERI_scan_ins_body"), ("position", "#PERI_scan_ins_position"), ("altitude", "#PERI_scan_ins_altitude"), ("terrain", "#PERI_scan_ins_terrain"),
        ("slope", "#PERI_scan_ins_slope"), ("biome", "#PERI_scan_ins_biome"), ("resources", "#PERI_scan_ins_resources"), ("anomaly", "#PERI_scan_ins_anomaly"),
    };

    /// <summary>Seconds between two readings while the window is shown (the old instruments panel read four times a second).</summary>
    public const double RefreshSeconds = 0.25;

    /// <summary>The value labels by row key, as drawn.</summary>
    private readonly Dictionary<string, Label> _values = new();

    /// <summary>Seconds since the last reading.</summary>
    private double _since = RefreshSeconds;

    /// <summary>Makes the section: a heading and the rows, four columns (caption, value, caption, value), so eight rows take four lines.</summary>
    public ScanInstrumentsSection()
    {
        Name = "ScanInstruments";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        AddChild(UiKit.Text(Txt.Get("#PERI_scan_ins_title"), UiTheme.FontCaption, UiTheme.TextDim));
        var grid = new GridContainer { Columns = 4, MouseFilter = MouseFilterEnum.Ignore, Name = "InstrumentRows" };
        grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 2f));
        grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        foreach (var (key, label) in Rows)
        {
            grid.AddChild(UiKit.Text(Txt.Get(label), UiTheme.FontCaption, UiTheme.TextDim));
            var value = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
            value.Name = "Value_" + key;
            value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            value.ClipText = true;
            _values[key] = value;
            grid.AddChild(value);
        }
        AddChild(grid);
    }

    /// <summary>The text of a row as drawn.</summary>
    public string ValueOf(string key) => _values.TryGetValue(key, out var label) ? label.Text : "";

    /// <summary>Counts time; reads the instruments every <see cref="RefreshSeconds"/> (the window calls it every frame it is shown).</summary>
    public void Tick(DemoFreePlaySession session, double deltaSeconds)
    {
        _since += deltaSeconds;
        if (_since >= RefreshSeconds)
            Refresh(session);
    }

    /// <summary>Reads the session's instruments now and writes each row whose text changed.</summary>
    public void Refresh(DemoFreePlaySession session)
    {
        _since = 0.0;
        var readout = session.ScanInstrumentsOf();
        foreach (var (key, text) in Texts(readout))
            if (_values.TryGetValue(key, out var label) && label.Text != text)
                label.Text = text;
    }

    /// <summary>The text of each row for a reading (null: no body under the vessel).</summary>
    public static IEnumerable<(string Key, string Text)> Texts(ScanInstrumentReadout? r)
    {
        var ci = CultureInfo.InvariantCulture;
        if (r is null)
        {
            foreach (var (key, _) in Rows)
                yield return (key, key == "body" ? Txt.Get("#PERI_scan_ins_no_body") : "");
            yield break;
        }
        yield return ("body", r.Body);
        yield return ("position", Degrees(r.LatitudeDegrees, Txt.Get("#PERI_scan_ins_north"), Txt.Get("#PERI_scan_ins_south")) + "  " + Degrees(r.LongitudeDegrees, Txt.Get("#PERI_scan_ins_east"), Txt.Get("#PERI_scan_ins_west")));
        yield return ("altitude", Metres(r.AltitudeMetres));
        yield return ("terrain", r.TerrainMetres is { } t ? Metres(t) : NotScanned());
        yield return ("slope", r.SlopeDegrees is { } s ? Txt.Get("#PERI_scan_ins_degrees", s.ToString("0.0", ci)) : NotScanned());
        yield return ("biome", r.Biome ?? NotScanned());
        yield return ("resources", r.Resources.Count > 0
            ? string.Join(", ", r.Resources.Select(x => Txt.Get("#PERI_scan_ins_share", x.Name, (x.Fraction * 100.0).ToString("0.0", ci))))
            : NotScanned());
        yield return ("anomaly", r.Anomaly is { } a
            ? Txt.Get("#PERI_scan_ins_anomaly_line", a.Name, Metres(a.DistanceMetres), a.BearingDegrees.ToString("0", ci))
            : Txt.Get("#PERI_scan_ins_none_revealed"));
    }

    /// <summary>The text of a row the scan does not reveal.</summary>
    private static string NotScanned() => Txt.Get("#PERI_scan_ins_not_scanned");

    /// <summary>Formats a signed angle as its absolute value to three decimals, followed by the positive or the negative word for its sign.</summary>
    private static string Degrees(double value, string positive, string negative) =>
        Math.Abs(value).ToString("0.000", CultureInfo.InvariantCulture) + " " + (value >= 0.0 ? positive : negative);

    /// <summary>Formats a height in metres: whole metres below 10 km, otherwise kilometres to one decimal.</summary>
    private static string Metres(double metres)
    {
        var ci = CultureInfo.InvariantCulture;
        return Math.Abs(metres) >= 10_000.0
            ? Txt.Get("#PERI_scan_ins_kilometres", (metres / 1000.0).ToString("0.0", ci))
            : Txt.Get("#PERI_scan_ins_metres", metres.ToString("0", ci));
    }
}
