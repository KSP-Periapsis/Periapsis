// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>resources</c> (plan 267). The tool rail's Resources button is pressed (its <c>pressed</c> signal,
/// so the real handler opens the panel); then full throttle on the pad with one stage request at 1 s, as the launch scenario does. Every frame
/// the panel's rows are compared with a fresh <see cref="ResourceSummary"/>: same resources in the same order, the amount text is the shared
/// <see cref="ResourceRows.FormatAmount"/> of the whole-vessel numbers, the bar is the whole-vessel fraction. The report lists the liquid fuel
/// amount at intervals (it must fall while the engines burn) and the tool rail's state: Resources enabled, the others disabled with a tooltip
/// that names a roadmap step.
/// </summary>
public sealed class ResourcesCheck
{
    public const double OpenAtSeconds = 0.2;
    public const double StageAtSeconds = 1.0;
    public const double EndSeconds = 10.0;
    private const double BarTolerance = 0.001;
    private static readonly double[] SampleTimes = { 0.5, 2.0, 4.0, 6.0, 8.0, 10.0 };

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<Dictionary<string, object?>> _samples = new();
    private bool _opened;
    private bool _staged;
    private bool _shot;
    private int _frames;
    private int _mismatchFrames;
    private string? _firstMismatch;
    private bool _done;
    private Dictionary<string, object?>? _rail;
    private int _nextSample;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>True once the scenario's own end was reached.</summary>
    public bool Done => _done;

    public ResourcesCheck(DemoFreePlaySession session, Hud hud, Action finish, Action<string> saveShot, string outDir)
    {
        _session = session;
        _hud = hud;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>Sets the controls for the next step and presses the rail button once.</summary>
    public void DriveBeforeStep(double t)
    {
        if (!_opened && t >= OpenAtSeconds)
        {
            _opened = true;
            _hud.Rail!.ButtonFor(ToolRail.ResourcesId).EmitSignal(BaseButton.SignalName.Pressed);
        }
        var stage = !_staged && t >= StageAtSeconds;
        if (stage)
            _staged = true;
        _session.SetControls(new FlightControls(1.0, _session.CurrentControls.Attitude, StageRequested: stage));
    }

    /// <summary>Samples after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_done || _hud.Resources is not { Visible: true } panel)
            return;
        var summary = _session.BuildResourceSummary();
        _rail ??= ReadRail();
        _frames++;
        var problem = Compare(summary, panel.Rows);
        if (problem is not null)
        {
            _mismatchFrames++;
            _firstMismatch ??= $"t={t:F2}: {problem}";
        }

        while (_nextSample < SampleTimes.Length && t >= SampleTimes[_nextSample])
        {
            _nextSample++;
            _samples.Add(new Dictionary<string, object?>
            {
                ["t"] = Math.Round(t, 2),
                ["panel"] = panel.Rows.Select(r => new Dictionary<string, object?> { ["name"] = r.Name, ["caption"] = r.Caption, ["amount"] = r.AmountText, ["bar"] = Math.Round(r.Fraction, 4), ["rate"] = r.RateText }).ToList(),
                ["summary"] = summary.Rows.Select(r => new Dictionary<string, object?> { ["name"] = r.Name, ["amount"] = Math.Round(r.WholeAmount, 3), ["capacity"] = Math.Round(r.WholeCapacity, 3), ["fraction"] = Math.Round(r.WholeFraction, 4) }).ToList(),
            });
        }
        if (!_shot && t >= 6.0)
        {
            _shot = true;
            _saveShot(System.IO.Path.Combine(_outDir, "resources-open.png"));
        }
        if (t >= EndSeconds)
        {
            _done = true;
            _finish();
        }
    }

    private static string? Compare(ResourceSummary summary, IReadOnlyList<ResourcesPanel.RowState> rows)
    {
        if (rows.Count != summary.Rows.Count)
            return $"rows {rows.Count} vs summary {summary.Rows.Count}";
        for (var i = 0; i < rows.Count; i++)
        {
            var source = summary.Rows[i];
            var row = rows[i];
            if (row.Name != source.Name)
                return $"row {i} {row.Name} vs {source.Name}";
            var expected = ResourceRows.FormatAmount(source.WholeAmount, source.WholeCapacity);
            if (row.AmountText != expected)
                return $"row {i} ({row.Name}) '{row.AmountText}' vs '{expected}'";
            if (Math.Abs(row.Fraction - source.WholeFraction) > BarTolerance)
                return $"row {i} ({row.Name}) bar {row.Fraction} vs {source.WholeFraction}";
        }
        return null;
    }

    private Dictionary<string, object?> ReadRail()
    {
        var rail = _hud.Rail!;
        var tools = new List<Dictionary<string, object?>>();
        var pass = true;
        foreach (var id in ToolRail.ToolIds())
        {
            var button = rail.ButtonFor(id);
            // Resources works since plan 267, Manoeuvre since plan 270 and Crew since plan 285; the rest are disabled with a tooltip naming their roadmap step.
            var works = id == ToolRail.ResourcesId || id == ToolRail.ManoeuvreId || id == ToolRail.CrewId;
            var tooltipOk = works || button.TooltipText.Contains("roadmap step", StringComparison.Ordinal);
            pass &= works ? !button.Disabled : button.Disabled && tooltipOk;
            tools.Add(new Dictionary<string, object?> { ["id"] = id, ["disabled"] = button.Disabled, ["tooltip"] = button.TooltipText });
        }
        Failed |= !pass;
        return new Dictionary<string, object?> { ["tools"] = tools, ["pass"] = pass, ["panelOpenedByButton"] = _hud.ResourcesOpen };
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        double? First(string name, int index)
        {
            if (index >= _samples.Count)
                return null;
            var summary = (List<Dictionary<string, object?>>)_samples[index]["summary"]!;
            return summary.FirstOrDefault(r => (string)r["name"]! == name)?["amount"] as double?;
        }
        var fuelStart = First("LiquidFuel", 0);
        var fuelEnd = First("LiquidFuel", _samples.Count - 1);
        var fell = fuelStart is double a && fuelEnd is double b && b < a - 1e-6;
        var pass = _mismatchFrames == 0 && _frames > 0 && fell && !Failed;
        Failed |= !pass;
        return new Dictionary<string, object?>
        {
            ["framesCompared"] = _frames,
            ["framesWithMismatch"] = _mismatchFrames,
            ["firstMismatch"] = _firstMismatch,
            ["liquidFuelFirstSample"] = fuelStart,
            ["liquidFuelLastSample"] = fuelEnd,
            ["liquidFuelFell"] = fell,
            ["rail"] = _rail,
            ["samples"] = _samples,
            ["pass"] = pass,
        };
    }
}
