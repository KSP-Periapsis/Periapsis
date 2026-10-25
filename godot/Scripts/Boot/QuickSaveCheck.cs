// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>quicksave</c> scenario (plan 272), run with <c>-install</c>, <c>-craft</c>, <c>-saves &lt;temp dir&gt;</c> and <c>-harness quicksave</c>. It sends the F5 and F9
/// key events through the engine's input, so the key binding is part of what is measured. Settle on the pad for 2 s, F5, fly 4 s at full throttle with
/// one stage request (the craft moves), F9. The F9 rebuilds the flight from the save point (the boot flow replaces the <see cref="Boot"/>), and in the
/// new flight, before its first step, the restored UT, vessel count and primary position are compared with what F5 saw: position within 1 cm, UT within 1 ms,
/// the vessel count equal. Writes <c>harness-quicksave.json</c> and <c>harness-quicksave.png</c>. The game written to is the sandbox game of the
/// <c>-saves</c> folder, so the player's own games are not touched.
/// <para><b>Autosave variant</b> (plan 310, <c>-quicksave-autosave 1</c>, <c>-saves</c> required): a second game is seeded as a bystander, F5 is pressed once (it makes the sandbox game, the
/// flight's game), and the craft then idles on the pad while the session steps at the fixed rate. The interval autosave must fire once the policy's interval of play time (300 s, or
/// <c>-autosave-interval</c> for a quick development run) has passed: not before, with the persistent save point of the flight's game written at that instant (its UT equal to the session's), and the
/// bystander's files untouched. <c>harness-quicksave-autosave.json</c> and <c>.png</c>.</para>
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

    private enum Phase { Settle, WaitSaved, Move, WaitLoad, Verify, After, AutoWait, AutoTail, Shot, Finished }

    private const string BystanderName = "Bystander game";
    private const string BystanderSentinel = "SENTINEL-do-not-touch";
    private const double AutoTailSeconds = 2.0;
    private const double AutoToleranceSeconds = 0.05;

    private readonly DemoFreePlaySession _session;
    private readonly QuickSaveExpectation? _expected;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly bool _idle;
    private readonly QuickSave _quick;
    private readonly bool _autosave;
    private string? _bystanderSlug;
    private double _stepClock;
    private double _autoFiredAt = double.NaN;
    private double _autoFiredUt = double.NaN;
    private string? _autoReason;
    private int _autoFires;
    private bool? _persistentBeforeInterval;
    private Phase _phase;
    private double _time;
    private bool _stageSent;
    private int _shotFrames;
    private string? _reportJson;

    public QuickSaveCheck(
        DemoFreePlaySession session, QuickSave quick, QuickSaveExpectation? expected, string outDir, Action<string> saveShot, Action finish, Action<string> log, bool idle = false,
        bool autosave = false)
    {
        _idle = idle;
        _quick = quick;
        _autosave = autosave;
        if (autosave)
        {
            // A bystander game with a sentinel persistent save point: the autosave must not touch it.
            _bystanderSlug = quick.Folder.CreateGame(BystanderName);
            quick.Folder.WriteSavePoint(_bystanderSlug, GameFolder.PersistentName, BystanderSentinel, new GameSave(1.0, 0, "Flight"));
            quick.Autosaved += OnAutosaved;
        }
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
                    var stem = _autosave ? "harness-quicksave-autosave" : "harness-quicksave";
                    _saveShot(Path.Combine(_outDir, stem + ".png"));
                    File.WriteAllText(Path.Combine(_outDir, stem + ".json"), _reportJson!);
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
        _stepClock += dt;
        switch (_phase)
        {
            case Phase.AutoWait:
                // Five seconds before the interval is due: nothing may have been autosaved yet.
                if (_persistentBeforeInterval is null && _stepClock >= _quick.AutosavePolicy.IntervalSeconds - 5.0)
                    _persistentBeforeInterval = !string.IsNullOrEmpty(_quick.Folder.ReadSavePointSfs(_quick.ActiveGame!, GameFolder.PersistentName));
                break;
            case Phase.AutoTail when _time >= AutoTailSeconds:
                VerifyAutosave();
                _phase = Phase.Shot;
                break;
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
        _phase = _autosave ? Phase.AutoWait : Phase.Move;
    }

    private void OnAutosaved(string reason)
    {
        _autoFires++;
        if (_phase != Phase.AutoWait || _autoFires > 1)
            return;
        // Raised inside the frame's tick, after the step and before this frame's AfterStep: the clock lacks this frame's step.
        _autoFiredAt = _stepClock + Harness.FixedStepSeconds;
        _autoFiredUt = _session.UniversalTime;
        _autoReason = reason;
        _time = 0.0;
        _phase = Phase.AutoTail;
        _log($"[Periapsis.Godot] autosave scenario: fired ({reason}) after {_autoFiredAt:F3} s of play, session UT {_autoFiredUt:F3}");
    }

    private void VerifyAutosave()
    {
        var folder = _quick.Folder;
        var slug = _quick.ActiveGame!;
        var interval = _quick.AutosavePolicy.IntervalSeconds;
        var point = folder.ListSavePoints(slug).FirstOrDefault(p => p.Name == GameFolder.PersistentName);
        var persistentText = folder.ReadSavePointSfs(slug, GameFolder.PersistentName);
        var games = folder.EnumerateGames().Select(g => g.Slug).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        var bystander = folder.ReadSavePointSfs(_bystanderSlug!, GameFolder.PersistentName);
        var bystanderPoints = folder.ListSavePoints(_bystanderSlug!).Select(p => p.Name).ToArray();
        var firedOnTime = Math.Abs(_autoFiredAt - interval) <= AutoToleranceSeconds;
        var utMatches = point is not null && Math.Abs(point.Meta.UniversalTime - _autoFiredUt) <= UtToleranceSeconds;
        var checks = new Dictionary<string, bool>
        {
            ["firedOnce"] = _autoFires == 1,
            ["firedAtTheInterval"] = firedOnTime,
            ["reasonIsInterval"] = _autoReason == AutosavePolicy.IntervalReason,
            ["nothingPersistentBeforeTheInterval"] = _persistentBeforeInterval == false,
            ["persistentWrittenToTheFlightsGame"] = point is not null && !string.IsNullOrEmpty(persistentText),
            ["persistentUtIsTheSessionsUt"] = utMatches,
            ["persistentHoldsTheVessel"] = point is not null && point.Meta.VesselCount == _session.World.Vessels.Count && _session.World.Vessels.Count >= 1,
            ["bystanderUntouched"] = bystander == BystanderSentinel && bystanderPoints.Length == 1,
            ["onlyTheTwoGamesExist"] = games.Length == 2,
        };
        Failed = checks.Values.Any(v => !v);
        var report = new Dictionary<string, object?>
        {
            ["scenario"] = Scenario + "-autosave",
            ["intervalSeconds"] = interval,
            ["firedAfterPlaySeconds"] = _autoFiredAt,
            ["firedSessionUt"] = _autoFiredUt,
            ["persistentUt"] = point?.Meta.UniversalTime,
            ["persistentVessels"] = point?.Meta.VesselCount,
            ["persistentBytes"] = persistentText?.Length ?? 0,
            ["flightGame"] = slug,
            ["gamesOnDisk"] = games,
            ["bystanderGame"] = _bystanderSlug,
            ["bystanderSavePoints"] = bystanderPoints,
            ["checks"] = checks,
            ["passed"] = !Failed,
        };
        _reportJson = HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        _log($"[Periapsis.Godot] autosave scenario: fired after {_autoFiredAt:F3} s (interval {interval:F0}), persistent UT {point?.Meta.UniversalTime:F3} vs session {_autoFiredUt:F3}, "
            + $"{games.Length} games; {(Failed ? "FAILED " + string.Join(", ", checks.Where(c => !c.Value).Select(c => c.Key)) : "passed")}");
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
        // Plan 649: F5 wrote the picture of the view beside the save point (on a worker; the flight went on for seconds after it), and a load list can read it.
        var thumbPath = _quick.ActiveGame is { Length: > 0 } game ? _quick.Folder.SavePointThumbnailPath(game, GameFolder.QuicksaveName) : null;
        var thumb = ThumbnailCapture.Load(thumbPath);
        var passThumbnail = thumb is not null && thumb.GetWidth() == ThumbnailCapture.Width && thumb.GetHeight() > 100 && !File.Exists(thumbPath + ".tmp");
        Failed = !(moved && passPosition && passUt && passVessels && passThumbnail);
        var report = new Dictionary<string, object?>
        {
            ["thumbnailSize"] = thumb is null ? null : new[] { thumb.GetWidth(), thumb.GetHeight() },
            ["thumbnailBytes"] = thumbPath is not null && File.Exists(thumbPath) ? new FileInfo(thumbPath).Length : 0,
            ["passThumbnail"] = passThumbnail,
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
        _reportJson = HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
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
        _reportJson = HarnessJson.Serialize(merged, new JsonSerializerOptions { WriteIndented = true });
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
