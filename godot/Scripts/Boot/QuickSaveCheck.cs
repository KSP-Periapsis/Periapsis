// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>quicksave</c> scenario (plan 272), run with <c>-install</c>, <c>-craft</c>, <c>-saves &lt;temp dir&gt;</c> and <c>-harness quicksave</c>. It sends the F5 and F9
/// key events through the engine's input, so the key binding is part of what is measured. Settle on the pad for 2 s, F5, fly 4 s at full throttle with
/// one stage request (the craft moves), F9. The F9 rebuilds the flight from the save point (the boot flow replaces the <see cref="Boot"/>), and in the
/// new flight, before its first step, the restored UT, vessel count and primary position are compared with what F5 saw: position within 1 cm, UT within 1 ms,
/// the vessel count equal. Writes <c>harness-quicksave.json</c> and <c>harness-quicksave.png</c>. The game written to is the sandbox game of the
/// <c>-saves</c> folder, so the player's own games are not touched.
/// </summary>
public sealed class QuickSaveCheck
{
    public const string Scenario = "quicksave";

    /// <summary>The position tolerance of the criterion, in metres.</summary>
    public const double PositionToleranceMetres = 0.01;

    /// <summary>The UT tolerance, in seconds.</summary>
    public const double UtToleranceSeconds = 1e-3;

    private const double SettleSeconds = 2.0;
    private const double MoveSeconds = 4.0;
    private const double AfterSeconds = 5.0;
    private const int FramesBeforeShot = 4;

    private enum Phase { Settle, WaitSaved, Move, WaitLoad, Verify, After, Shot, Finished }

    private readonly DemoFreePlaySession _session;
    private readonly QuickSaveExpectation? _expected;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly bool _idle;
    private Phase _phase;
    private double _time;
    private bool _stageSent;
    private int _shotFrames;
    private string? _reportJson;

    public QuickSaveCheck(
        DemoFreePlaySession session, QuickSave quick, QuickSaveExpectation? expected, string outDir, Action<string> saveShot, Action finish, Action<string> log, bool idle = false)
    {
        _idle = idle;
        _session = session;
        _expected = expected;
        _outDir = outDir;
        Directory.CreateDirectory(outDir);
        _saveShot = saveShot;
        _finish = finish;
        _log = log;
        _phase = expected is null ? Phase.Settle : Phase.Verify;
        quick.Saved += OnSaved;
        quick.LoadRequested += () =>
        {
            ReleaseKey(Key.F9);
            _loadRequested = true;
        };
    }

    /// <summary>What F5 saw, completed with how far the craft moved before F9 (null until F5). Handed to the rebuilt flight.</summary>
    public QuickSaveExpectation? Expectation { get; private set; }

    /// <summary>True when the scenario has nothing more to do in this flight.</summary>
    public bool Done => _phase == Phase.Finished || (_phase == Phase.WaitLoad && _loadRequested);

    /// <summary>True when a comparison failed (the exit code is 1).</summary>
    public bool Failed { get; private set; }

    private bool _loadRequested;

    /// <summary>Before the step of a frame. False means the session does not step this frame.</summary>
    public bool BeforeStep(bool waitingForSite)
    {
        switch (_phase)
        {
            case Phase.Verify:
                // The restored session, before any step: what the resume gave.
                Verify();
                _time = 0.0;
                _phase = _idle ? Phase.After : Phase.Shot;
                return false;
            case Phase.Shot:
                if (++_shotFrames >= FramesBeforeShot)
                {
                    _saveShot(Path.Combine(_outDir, "harness-quicksave.png"));
                    File.WriteAllText(Path.Combine(_outDir, "harness-quicksave.json"), _reportJson!);
                    _phase = Phase.Finished;
                    _finish();
                }
                return false;
            case Phase.Finished:
                return false;
            case Phase.WaitLoad:
                return !_loadRequested;
            default:
                return !waitingForSite;
        }
    }

    /// <summary>Sets the controls for the frame about to step: full throttle and one stage request while moving.</summary>
    public void DriveBeforeStep()
    {
        if (_phase != Phase.Move || _idle)
            return;
        var previous = _session.CurrentControls;
        var stage = !_stageSent;
        _stageSent = true;
        _session.SetControls(new Periapsis.Sim.Physics.FlightControls(1.0, previous.Attitude, StageRequested: stage));
    }

    /// <summary>After the step: advances the phases and sends the keys.</summary>
    public void AfterStep(double dt)
    {
        _time += dt;
        switch (_phase)
        {
            case Phase.Settle when _time >= SettleSeconds:
                PressKey(Key.F5);
                _phase = Phase.WaitSaved;
                break;
            case Phase.After when _time >= AfterSeconds:
                VerifyAfter();
                _phase = Phase.Shot;
                break;
            case Phase.Move when _time >= MoveSeconds:
                {
                    var now = Capture();
                    if (Expectation is { } saved)
                    {
                        var moved = Distance(saved.X, saved.Y, saved.Z, now.X, now.Y, now.Z);
                        Expectation = saved with { MovedMetres = moved, MovedSeconds = _time };
                    }
                    _session.SetControls(new Periapsis.Sim.Physics.FlightControls(0.0, _session.CurrentControls.Attitude));
                    PressKey(Key.F9);
                    _phase = Phase.WaitLoad;
                    break;
                }
        }
    }

    private void OnSaved()
    {
        if (_phase != Phase.WaitSaved)
            return;
        ReleaseKey(Key.F5);
        var s = Capture();
        Expectation = new QuickSaveExpectation(_session.UniversalTime, _session.World.Vessels.Count, s.X, s.Y, s.Z, 0.0, 0.0, _session.IsRestingOnPad);
        _log($"[Periapsis.Godot] quicksave scenario: F5 saw UT {Expectation.UniversalTime:F3}, {Expectation.VesselCount} vessel(s), position ({s.X:F3}, {s.Y:F3}, {s.Z:F3})");
        _time = 0.0;
        _phase = Phase.Move;
    }

    private (double X, double Y, double Z) Capture()
    {
        if (!_session.TryGetPrimaryRelativeState(out var state, out _))
            return (double.NaN, double.NaN, double.NaN);
        return (state.Position.X, state.Position.Y, state.Position.Z);
    }

    private void Verify()
    {
        var expected = _expected!;
        var now = Capture();
        var ut = _session.UniversalTime;
        var vessels = _session.World.Vessels.Count;
        var positionError = Distance(expected.X, expected.Y, expected.Z, now.X, now.Y, now.Z);
        var utError = Math.Abs(ut - expected.UniversalTime);
        var moved = _idle || expected.MovedMetres > 1.0;
        var passPosition = positionError <= PositionToleranceMetres;
        var passUt = utError <= UtToleranceSeconds;
        var passVessels = vessels == expected.VesselCount;
        Failed = !(moved && passPosition && passUt && passVessels);
        var report = new Dictionary<string, object?>
        {
            ["scenario"] = Scenario,
            ["savedUt"] = expected.UniversalTime,
            ["savedVessels"] = expected.VesselCount,
            ["savedPosition"] = new[] { expected.X, expected.Y, expected.Z },
            ["movedBeforeLoadMetres"] = expected.MovedMetres,
            ["movedBeforeLoadSeconds"] = expected.MovedSeconds,
            ["restoredUt"] = ut,
            ["restoredVessels"] = vessels,
            ["restoredPosition"] = new[] { now.X, now.Y, now.Z },
            ["utErrorSeconds"] = utError,
            ["positionErrorMetres"] = positionError,
            ["craftMovedMoreThan1m"] = moved,
            ["passUt"] = passUt,
            ["passVessels"] = passVessels,
            ["passPosition"] = passPosition,
            ["passed"] = !Failed,
        };
        _reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        _log($"[Periapsis.Godot] quicksave scenario: F9 restored UT {ut:F3} (error {utError:E2} s), {vessels} vessel(s), position error {positionError:E2} m, "
            + $"the craft had moved {expected.MovedMetres:F2} m; {(Failed ? "FAILED" : "passed")}");
    }

    /// <summary>Idle variant (plan 290): after stepping on, the height above the body's centre and the pad latch must match what F5 saw.</summary>
    private void VerifyAfter()
    {
        var expected = _expected!;
        var now = Capture();
        var savedRadius = Math.Sqrt(expected.X * expected.X + expected.Y * expected.Y + expected.Z * expected.Z);
        var radius = Math.Sqrt(now.X * now.X + now.Y * now.Y + now.Z * now.Z);
        var heightError = Math.Abs(radius - savedRadius);
        var onPad = _session.IsRestingOnPad;
        var pass = heightError <= PositionToleranceMetres && onPad == expected.RestingOnPad;
        if (!pass)
            Failed = true;
        _log($"[Periapsis.Godot] quicksave scenario (idle): after {AfterSeconds:F0} s the height error is {heightError:E2} m (saved radius {savedRadius:F3}), "
            + $"restingOnPad {expected.RestingOnPad} -> {onPad}, landed {_session.IsLanded}; {(pass ? "passed" : "FAILED")}");
        var extra = new Dictionary<string, object?>
        {
            ["afterHeightErrorMetres"] = heightError,
            ["savedRestingOnPad"] = expected.RestingOnPad,
            ["afterRestingOnPad"] = onPad,
            ["passedAfter"] = pass,
        };
        var merged = JsonSerializer.Deserialize<Dictionary<string, object?>>(_reportJson!)!;
        foreach (var (key, value) in extra)
            merged[key] = value;
        _reportJson = JsonSerializer.Serialize(merged, new JsonSerializerOptions { WriteIndented = true });
    }

    private static double Distance(double ax, double ay, double az, double bx, double by, double bz)
    {
        var dx = ax - bx;
        var dy = ay - by;
        var dz = az - bz;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static void PressKey(Key key) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });

    private static void ReleaseKey(Key key) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
}
