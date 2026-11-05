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
/// The measurements of the harness scenario <c>warp</c> (plan 267, reworked for the plan 321 bar: step-back, a rate label, step-forward and nothing else): clicks on the
/// bar's two buttons (a button's <c>pressed</c> signal, so the real handlers run), and what the session did with them. At <c>-site orbit</c>: step forward from 1x to 2, 3, 4, 5, 10x,
/// then back to 5x; after each the warp in force must equal the expected rate, the label must read it (<c>WARP 10x</c>), and the universal time must advance at that rate per simulated second
/// (measured over <see cref="MeasureSeconds"/>). At <c>-site pad</c> (throttle up, so the session refuses rails warp near the ground): step forward to 5x, then once more: 10x
/// must be refused (the session drops the warp to 1, the label flashes <c>10x refused</c>), and a step forward to 2x is accepted and clears it. Every reading also holds the bar to its size limit
/// (<see cref="UiTheme.WarpBarMaxWidth"/>), to exactly its two buttons, and to buttons that do not move when the label changes.
/// </summary>
public sealed partial class WarpCheck
{
    public const double MeasureSeconds = 1.5;
    private const double RateTolerance = 0.05;
    private const double SettleSeconds = 0.3;

    private enum Kind { StepForward, StepBack }

    private readonly record struct Phase(Kind Kind, double ExpectedRate, bool ExpectRefusal, double RefusedRate = 0.0);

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
    private (double Back, double Forward) _buttonsBefore;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>True once every phase has been measured.</summary>
    public bool Done => _done;

    // Plan 631 (-warp-descent, at -site orbit): 10x from 75 km on a descent toward the top of the atmosphere; warp must fall to 1x at the line, not below 69.5 km.
    private readonly bool _descent;
    private bool _descentPlaced;
    private bool _descentDone;
    private double _descentStart;
    private double _atmosphereTop;
    private double _minAltitude = double.MaxValue;
    private double? _altitudeWhenDropped;
    private double? _utWhenDropped;
    private double _maxWarpSeen = 1.0;
    private double _startAltitude;
    private double? _railsGrantedInAir;
    private double? _physicsGrantedInAir;

    public WarpCheck(DemoFreePlaySession session, Hud hud, FlightInput input, string site, Action finish, Action<string> saveShot, string outDir, bool descent = false, bool health = false)
        : this(session, hud, input, site, finish, saveShot, outDir)
    {
        _descent = descent;
        _health = health;
    }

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
                new Phase(Kind.StepForward, 2, false), new Phase(Kind.StepForward, 3, false), new Phase(Kind.StepForward, 4, false),
                new Phase(Kind.StepForward, 5, false), new Phase(Kind.StepForward, 10, false), new Phase(Kind.StepBack, 5, false),
            }
            : new[]
            {
                new Phase(Kind.StepForward, 2, false), new Phase(Kind.StepForward, 3, false), new Phase(Kind.StepForward, 4, false),
                new Phase(Kind.StepForward, 5, false), new Phase(Kind.StepForward, 1, true, 10), new Phase(Kind.StepForward, 2, false),
            };
    }

    /// <summary>The warp rate the next harness step runs at.</summary>
    public double Rate => _health ? _healthRate : _input.Warp;

    /// <summary>Drives the session before a step: on the pad the throttle is up (rails warp is refused while it is).</summary>
    public void DriveBeforeStep(double t)
    {
        if (_health)
        {
            DriveHealth();
            return;
        }
        if (_descent)
        {
            DriveDescent(t);
            return;
        }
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
        var button = phase.Kind == Kind.StepForward ? bar.Step(1) : bar.Step(-1);
        _clickReading = new Dictionary<string, object?>
        {
            ["button"] = button.Name.ToString(),
            ["rateBefore"] = _input.Warp,
        };
        _buttonsBefore = (bar.Step(-1).GlobalPosition.X, bar.Step(1).GlobalPosition.X);
        button.EmitSignal(BaseButton.SignalName.Pressed);
        _utAtMeasure = _session.UniversalTime;
        _simAtMeasure = t;
        _measuring = true;
    }

    /// <summary>Samples after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_health)
        {
            SampleHealth(t);
            return;
        }
        if (_descent)
        {
            SampleDescent(t);
            return;
        }
        if (_done || !_measuring || _hud.WarpBar is not { } bar)
            return;
        var phase = _phases[_phase];
        if (t - _simAtMeasure < MeasureSeconds)
            return;

        // Universal time per simulated second over the window, at the rate the steps ran at.
        var ratio = (_session.UniversalTime - _utAtMeasure) / (t - _simAtMeasure);
        var rateOk = Math.Abs(_input.Warp - phase.ExpectedRate) < 1e-9;
        var barRateOk = Math.Abs(bar.Rate - phase.ExpectedRate) < 1e-9;
        var expectedLabel = phase.ExpectRefusal ? phase.RefusedRate.ToString("0", CultureInfo.InvariantCulture) + "x refused" : TimeWarpBar.RateLabel(phase.ExpectedRate);
        var labelOk = bar.StateText == expectedLabel;
        var refusalOk = bar.ShowsRefusal == phase.ExpectRefusal && _input.RefusedRate.HasValue == phase.ExpectRefusal;
        var ratioOk = Math.Abs(ratio - phase.ExpectedRate) <= RateTolerance * phase.ExpectedRate;
        var widthOk = bar.Size.X <= UiTheme.Px(UiTheme.WarpBarMaxWidth) + 0.5f;
        var buttons = CountButtons(bar);
        var buttonsOk = buttons == 2;
        // The buttons stay where they were while the label changes (the label has a fixed width).
        var stableOk = Math.Abs(bar.Step(-1).GlobalPosition.X - _buttonsBefore.Back) < 0.5f && Math.Abs(bar.Step(1).GlobalPosition.X - _buttonsBefore.Forward) < 0.5f;
        var pass = rateOk && barRateOk && labelOk && refusalOk && ratioOk && widthOk && buttonsOk && stableOk;
        Failed |= !pass;
        var reading = _clickReading ?? new Dictionary<string, object?>();
        reading["expectedRate"] = phase.ExpectedRate;
        reading["warpInForce"] = _input.Warp;
        reading["refusedRate"] = _input.RefusedRate;
        reading["barRate"] = bar.Rate;
        reading["barText"] = bar.StateText;
        reading["expectedText"] = expectedLabel;
        reading["barWidthPx"] = bar.Size.X;
        reading["barWidthLimitPx"] = UiTheme.Px(UiTheme.WarpBarMaxWidth);
        reading["buttonCount"] = buttons;
        reading["buttonsStayedPut"] = stableOk;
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

    private static int CountButtons(Node node)
    {
        var n = node is BaseButton ? 1 : 0;
        foreach (var child in node.GetChildren())
            n += CountButtons(child);
        return n;
    }

    private void DriveDescent(double t)
    {
        if (_descentDone)
            return;
        if (!_descentPlaced)
        {
            if (!_session.TryGetPrimaryRelativeState(out var state, out var body) || body.EquatorialRadius is not double radius)
                return;
            _atmosphereTop = body.AtmosphereTopAltitude ?? 0.0;
            var up = state.Position.Normalized;
            var along = Periapsis.Sim.Math.Vec3.Cross(Periapsis.Sim.Math.Vec3.Cross(state.Position, state.Velocity), state.Position).Normalized;
            var position = up * (radius + 75_000.0);
            var velocity = up * -300.0 + along * (System.Math.Sqrt(body.Mu / (radius + 75_000.0)) * 0.2);
            var mass = _session.TryPrimaryPhys(out var phys, out _) ? phys.Mass : 1000.0;
            _session.SetPrimaryPhysics(new PhysicsState(body.Id, position, velocity, _session.UniversalTime, mass));
            _descentPlaced = true;
            _descentStart = t;
            _startAltitude = 75_000.0;
            _input.RequestWarp(10.0);
            _maxWarpSeen = _input.Warp;
        }
        else
        {
            // The player's loop clamps the held rate every frame (FlightInput.Apply); the harness step does not call it, so this does.
            _input.Apply(Harness.FixedStepSeconds);
        }
    }

    private void SampleDescent(double t)
    {
        if (!_descentPlaced || _descentDone || !_session.TryGetPrimaryRelativeState(out var state, out var body) || body.EquatorialRadius is not double radius)
            return;
        var altitude = state.Position.Magnitude - radius;
        _minAltitude = System.Math.Min(_minAltitude, altitude);
        _maxWarpSeen = System.Math.Max(_maxWarpSeen, _input.Warp);
        var dropped = _maxWarpSeen >= 10.0 - 1e-9 && _input.Warp <= 1.0 + 1e-9;
        if (dropped && _altitudeWhenDropped is null)
        {
            _altitudeWhenDropped = altitude;
            _utWhenDropped = _session.UniversalTime;
            // In the air now: ask again for a rails rate (refused) and for the physics rate (allowed).
            _railsGrantedInAir = _session.ClampWarpRate(10.0);
            _physicsGrantedInAir = _session.ClampWarpRate(4.0);
        }
        if (_altitudeWhenDropped is not null || t - _descentStart > 600.0)
        {
            _descentDone = true;
            _finish();
        }
    }

    private bool DescentPass => _descentDone && _maxWarpSeen >= 10.0 - 1e-9 && _altitudeWhenDropped is double a && a >= _atmosphereTop - 500.0 && _minAltitude >= 69_500.0
        && _railsGrantedInAir is double rails && rails <= 1.0 + 1e-9 && _physicsGrantedInAir is double physics && physics >= 4.0 - 1e-9;

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        if (_health)
            return HealthReport();
        if (_descent)
        {
            return new Dictionary<string, object?>
            {
                ["site"] = _site,
                ["descent"] = new Dictionary<string, object?>
                {
                    ["startAltitudeMetres"] = _startAltitude,
                    ["atmosphereTopMetres"] = _atmosphereTop,
                    ["maxWarpSeen"] = _maxWarpSeen,
                    ["warpNow"] = _input.Warp,
                    ["altitudeWhenWarpDroppedMetres"] = _altitudeWhenDropped is double d ? Math.Round(d, 1) : null,
                    ["lowestAltitudeMetres"] = Math.Round(_minAltitude, 1),
                    ["railsRateGrantedInAir"] = _railsGrantedInAir,
                    ["physicsRateGrantedInAir"] = _physicsGrantedInAir,
                },
                ["pass"] = DescentPass,
            };
        }
        return new Dictionary<string, object?>
        {
            ["site"] = _site,
            ["clicks"] = _results,
            ["pass"] = !Failed && _done,
        };
    }
}
