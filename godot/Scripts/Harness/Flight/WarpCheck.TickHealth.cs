// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The tick-health phases of the <c>warp</c> scenario (plan 1486), run with <c>-harness warp -site orbit -tick-health</c>. The harness feeds the physics clock a real frame time of its own per phase
/// (<see cref="StepDelta"/>) instead of one tick, so the clock's two bad states happen for real, and the date and warp marker of the HUD is read as the player sees it:
/// <list type="number">
/// <item>1x, one tick a frame: normal colour;</item>
/// <item>5x with 30 ms frames (more ticks than the cap allows, so each tick is stretched): yellow;</item>
/// <item>5x with 60 ms frames (more than even stretched ticks hold, so time is dropped): red, actual rate under the chosen one;</item>
/// <item>back to 1x: still red a third of a second later (the hold), normal after a second.</item>
/// </list>
/// A photo of the HUD is taken in each of the three colours.
/// </summary>
public sealed partial class WarpCheck
{
    private const double HealthPhaseSeconds = 1.0;
    private const double HealthSettleSeconds = 0.9;

    private readonly bool _health;
    private double _healthRate = 1.0;
    private double _healthDelta = Harness.FixedStepSeconds;
    private int _healthPhase;
    private double _healthPhaseStart;
    private bool _healthDone;
    private bool _earlyChecked;
    private readonly List<Dictionary<string, object?>> _healthReadings = new();

    /// <summary>The real frame time the next harness step feeds the physics clock.</summary>
    public double StepDelta => _health ? _healthDelta : Harness.FixedStepSeconds;

    private void DriveHealth()
    {
        if (_healthDone)
            return;
        // Phase changes happen in SampleHealth; here only the rate and frame time of the current phase are in force.
        (_healthRate, _healthDelta) = _healthPhase switch
        {
            1 => (5.0, 0.03),
            2 => (5.0, 0.06),
            _ => (1.0, Harness.FixedStepSeconds),
        };
    }

    private void SampleHealth(double t)
    {
        if (_healthDone || _hud.Readouts is not { } readouts)
            return;
        var elapsed = t - _healthPhaseStart;
        // The early reading of the last phase: 0.3 s after the return to 1x the marker must still be red.
        if (_healthPhase == 3 && !_earlyChecked && elapsed >= 0.3)
        {
            _earlyChecked = true;
            var stillRed = readouts.TickState == TickHealthState.Slowed;
            Failed |= !stillRed;
            _healthReadings.Add(new Dictionary<string, object?> { ["phase"] = "recover-early", ["state"] = readouts.TickState.ToString(), ["expected"] = "Slowed", ["pass"] = stillRed });
        }
        var length = _healthPhase == 3 ? HealthSettleSeconds : HealthPhaseSeconds;
        if (elapsed < length)
            return;

        var (expected, colour, name) = _healthPhase switch
        {
            0 => (TickHealthState.Normal, Periapsis.GodotHead.Ui.UiTheme.Text, "normal"),
            1 => (TickHealthState.Stretched, Periapsis.GodotHead.Ui.UiTheme.Warning, "stretched"),
            2 => (TickHealthState.Slowed, Periapsis.GodotHead.Ui.UiTheme.Danger, "slowed"),
            _ => (TickHealthState.Normal, Periapsis.GodotHead.Ui.UiTheme.Text, "recovered"),
        };
        var state = readouts.TickState;
        var colourOk = readouts.MarkerColour.IsEqualApprox(colour);
        var tooltip = readouts.MarkerTooltip;
        var actual = _session.PhysicsActualRate;
        var target = _session.PhysicsTargetRate;
        // The tooltip must give both rates; the slowed phase must show an actual rate clearly under the chosen one (the smoothed value lags, so the bound is loose).
        var tooltipOk = tooltip.Length > 0 && !tooltip.StartsWith("#", StringComparison.Ordinal) && !tooltip.Contains("<<", StringComparison.Ordinal);
        var rateOk = _healthPhase != 2 || actual < target * 0.9;
        var pass = state == expected && colourOk && tooltipOk && rateOk;
        Failed |= !pass;
        _healthReadings.Add(new Dictionary<string, object?>
        {
            ["phase"] = name,
            ["state"] = state.ToString(),
            ["expectedState"] = expected.ToString(),
            ["colourOk"] = colourOk,
            ["tooltip"] = tooltip,
            ["actualRate"] = Math.Round(actual, 2),
            ["targetRate"] = target,
            ["rawStretched"] = _session.PhysicsTicksStretched,
            ["rawSlowed"] = _session.PhysicsTimeSlowed,
            ["pass"] = pass,
        });
        if (_healthPhase is 0 or 1 or 2)
            _saveShot(System.IO.Path.Combine(_outDir, "tick-health-" + name + ".png"));

        _healthPhase++;
        _healthPhaseStart = t;
        if (_healthPhase > 3)
        {
            _healthDone = true;
            _finish();
        }
    }

    private object HealthReport() => new Dictionary<string, object?>
    {
        ["site"] = _site,
        ["tickHealth"] = _healthReadings,
        ["pass"] = !Failed && _healthDone,
    };
}
