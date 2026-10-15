// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>warp</c> (plan 267): clicks on the warp bar's buttons (a button's <c>pressed</c> signal, so the
/// real handlers run), and what the session did with them. At <c>-site orbit</c>: 10x, then step-forward (20x), then step-back (10x), then
/// 5x; after each the warp in force must equal the click's rate, the bar must show it lit, and the universal time must advance at that rate
/// per simulated second (measured over <see cref="MeasureSeconds"/>). At <c>-site pad</c> (throttle up, so the session refuses rails warp
/// near the ground): 100x must be refused (warp stays 1, the bar says so), then 5x is accepted and clears the refusal.
/// </summary>
public sealed class WarpCheck
{
    public const double MeasureSeconds = 1.5;
    private const double RateTolerance = 0.05;
    private const double SettleSeconds = 0.3;

    private enum Kind { Rate, StepForward, StepBack }

    private readonly record struct Phase(Kind Kind, double Click, double ExpectedRate, bool ExpectRefusal);

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly FlightInput _input;
    private readonly string _site;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Phase[] _phases;
    private readonly List<Dictionary<string, object?>> _results = new();
    private int _phase = -1;
    private double _phaseStart;
    private double _utAtMeasure;
    private double _simAtMeasure;
    private bool _measuring;
    private bool _clicked;
    private bool _done;
    private Dictionary<string, object?>? _clickReading;
    private bool _shot;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>True once every phase has been measured.</summary>
    public bool Done => _done;

    public WarpCheck(DemoFreePlaySession session, Hud hud, FlightInput input, string site, Action finish, Action<string> saveShot, string outDir)
    {
        _session = session;
        _hud = hud;
        _input = input;
        _site = site;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _phases = site == "orbit"
            ? new[]
            {
                new Phase(Kind.Rate, 10, 10, false),
                new Phase(Kind.StepForward, 20, 20, false),
                new Phase(Kind.StepBack, 10, 10, false),
                new Phase(Kind.Rate, 5, 5, false),
            }
            : new[]
            {
                new Phase(Kind.Rate, 100, 1, true),
                new Phase(Kind.Rate, 5, 5, false),
            };
    }

    /// <summary>The warp rate the next harness step runs at.</summary>
    public double Rate => _input.Warp;

    /// <summary>Drives the session before a step: on the pad the throttle is up (rails warp is refused while it is).</summary>
    public void DriveBeforeStep(double t)
    {
        if (_site == "pad")
            _session.SetControls(new FlightControls(0.5, _session.CurrentControls.Attitude));
        if (_phase < 0 && !_done)
            StartPhase(0, t);
        else if (_phase >= 0 && !_clicked && !_done && t - _phaseStart >= SettleSeconds)
            Click(t);
    }

    private void StartPhase(int index, double t)
    {
        _phase = index;
        _phaseStart = t;
        _clicked = false;
        _measuring = false;
    }

    private void Click(double t)
    {
        var phase = _phases[_phase];
        _clicked = true;
        var bar = _hud.WarpBar!;
        var button = phase.Kind switch
        {
            Kind.StepForward => bar.Step(1),
            Kind.StepBack => bar.Step(-1),
            _ => bar.RateButton(phase.Click),
        };
        _clickReading = new Dictionary<string, object?>
        {
            ["button"] = button.Name.ToString(),
            ["rateBefore"] = _input.Warp,
        };
        button.EmitSignal(BaseButton.SignalName.Pressed);
        _utAtMeasure = _session.UniversalTime;
        _simAtMeasure = t;
        _measuring = true;
    }

    /// <summary>Samples after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_done || !_measuring || _hud.WarpBar is not { } bar)
            return;
        var phase = _phases[_phase];
        if (t - _simAtMeasure < MeasureSeconds)
            return;

        // Universal time per simulated second over the window, at the rate the steps ran at.
        var ratio = (_session.UniversalTime - _utAtMeasure) / (t - _simAtMeasure);
        var rateOk = Math.Abs(_input.Warp - phase.ExpectedRate) < 1e-9;
        var barRateOk = Math.Abs(bar.Rate - phase.ExpectedRate) < 1e-9;
        var expectedLabel = HudText.WarpLabel(phase.ExpectedRate);
        var labelOk = bar.StateText.StartsWith(expectedLabel, StringComparison.Ordinal);
        var litOk = bar.RateButton(phase.ExpectedRate).Modulate.IsEqualApprox(UiTheme.NoModulate) && bar.RateButton(phase.ExpectedRate).GetThemeStylebox("normal") is StyleBoxFlat lit
            && lit.BgColor.IsEqualApprox(UiTheme.AccentFill);
        var refusalOk = bar.ShowsRefusal == phase.ExpectRefusal && (!phase.ExpectRefusal || bar.StateText.Contains("refused", StringComparison.Ordinal));
        var ratioOk = Math.Abs(ratio - phase.ExpectedRate) <= RateTolerance * phase.ExpectedRate;
        var pass = rateOk && barRateOk && labelOk && litOk && refusalOk && ratioOk;
        Failed |= !pass;
        var reading = _clickReading ?? new Dictionary<string, object?>();
        reading["expectedRate"] = phase.ExpectedRate;
        reading["warpInForce"] = _input.Warp;
        reading["refusedRate"] = _input.RefusedRate;
        reading["barRate"] = bar.Rate;
        reading["barText"] = bar.StateText;
        reading["expectedText"] = expectedLabel;
        reading["currentButtonLit"] = litOk;
        reading["refusalShown"] = bar.ShowsRefusal;
        reading["utPerSimSecond"] = Math.Round(ratio, 3);
        reading["pass"] = pass;
        _results.Add(reading);
        if (!_shot && _site == "orbit" && Math.Abs(phase.ExpectedRate - 10) < 1e-9 || !_shot && _site == "pad" && phase.ExpectRefusal)
        {
            _shot = true;
            _saveShot(System.IO.Path.Combine(_outDir, _site == "orbit" ? "warp-10x.png" : "warp-refused.png"));
        }

        if (_phase + 1 < _phases.Length)
            StartPhase(_phase + 1, t);
        else
        {
            _done = true;
            _finish();
        }
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report() => new Dictionary<string, object?>
    {
        ["site"] = _site,
        ["clicks"] = _results,
        ["pass"] = !Failed && _done,
    };
}
