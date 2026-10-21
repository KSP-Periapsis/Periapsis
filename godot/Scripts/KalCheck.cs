// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>kal</c> scenario (plan 459, robotics step 7): the KAL-1000 controller as a player meets it, on the install's own <c>Kerbodyne Rotodyne</c> (three KALs, 4 rotors' rpm and 12 blades' deploy angles programmed). The part
/// window of the KAL with the rpm program names it (a KAL line, the program's tracks), its "open KAL editor" button opens the KAL window, which lists the tracks on its timeline; a track is added from the picker, a key frame is
/// added, typed, moved (the timeline's drag), copied, pasted and deleted, the mode and speed are chosen, and the playback bar plays, pauses and stops the program in the session, then plays it through (the rotors' targets end on the
/// last key values). Every control is pressed through its own signal, so the handlers a click runs are the ones exercised. Screenshots at the resolution the run was started at (<c>--resolution</c>); run at two.
/// </summary>
public sealed class KalCheck
{
    public const string Scenario = "kal";
    public const double ScenarioSeconds = 60.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private readonly List<(string Name, Func<int> Run)> _script = new();
    private int _next;
    private int _wait;
    private bool _done;
    private double _t;
    private double _stepStart;
    private string _kal = "", _rotor = "";
    private int _tracksBefore;
    private double _headBefore;
    private readonly Dictionary<string, object?> _facts = new();

    /// <summary>True when a check failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public KalCheck(DemoFreePlaySession session, Hud hud, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _session = session;
        _hud = hud;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
        BuildScript();
    }

    /// <summary>Runs the next step of the script when its wait is over. Called once per frame after the HUD was refreshed.</summary>
    public void Sample(double t)
    {
        _t = t;
        if (_done || t < 1.0)
            return;
        if (_wait > 0)
        {
            _wait--;
            return;
        }
        if (_next >= _script.Count)
        {
            _done = true;
            _finish();
            return;
        }
        var (name, run) = _script[_next++];
        try
        {
            _wait = run();
        }
        catch (Exception ex)
        {
            Check(name, false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void Check(string name, bool ok, string detail)
    {
        _steps.Add(new Dictionary<string, object?> { ["step"] = name, ["ok"] = ok, ["detail"] = detail, ["t"] = Math.Round(_t, 2) });
        if (!ok)
        {
            Failed = true;
            _log($"[Periapsis.Godot] kal: {name} FAILED: {detail}");
        }
    }

    private static void Press(Button? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private void Shot(string name) => _saveShot(System.IO.Path.Combine(_outDir, "kal-" + name + ".png"));

    private KalWindow Window => _hud.Windows!.Kal!;

    private KalProgram Program => _session.GetKalState(0, _kal)!.Program;

    private KalInfo Info => _session.GetKalInfo(0, _kal)!.Value;

    private static void Select(OptionButton choice, int index)
    {
        choice.Selected = index;
        choice.EmitSignal(OptionButton.SignalName.ItemSelected, index);
    }

    private static void Submit(LineEdit field, string text)
    {
        field.Text = text;
        field.EmitSignal(LineEdit.SignalName.TextSubmitted, text);
    }

    private Button Playback(string name) => Window.PlaybackButtons.First(b => b.Name == name);

    private int PollUntil(string name, Func<bool> done, double timeoutSeconds, Func<string> detail)
    {
        if (_stepStart <= 0)
            _stepStart = _t;
        if (!done() && _t - _stepStart < timeoutSeconds)
        {
            _next--; // run this step again
            return 10;
        }
        Check(name, done(), detail() + $" after {_t - _stepStart:F1} s");
        _stepStart = 0;
        return 0;
    }

    private void BuildScript()
    {
        _script.Add(("find the KALs", () =>
        {
            var parts = _session.World.Vessels[0].AssemblyParts!;
            var kals = parts.Where(p => _session.IsKalPart(p.PartName)).Select(p => p.PartInstanceId).ToList();
            Check("the Rotodyne has its 3 KALs", kals.Count == 3, $"{kals.Count} KAL parts");
            // The one that programs rotors' rpm: it has a Target track on a rotor part.
            var targets = _session.GetKalTargets(0).ToDictionary(t => t.PartId, StringComparer.Ordinal);
            _kal = kals.FirstOrDefault(id => _session.GetKalState(0, id)!.Program.Tracks.Any(t => t.Field == KalField.Target && targets.TryGetValue(t.PartId, out var target) && target.Spec is not null)) ?? "";
            Check("one KAL programs rotor rpm", _kal.Length > 0, "kal " + _kal);
            _rotor = _kal.Length == 0 ? "" : Program.Tracks.First(t => t.Field == KalField.Target).PartId;
            _facts["kalTracks"] = _kal.Length == 0 ? 0 : Program.Tracks.Count;
            _facts["targets"] = targets.Count;
            return 0;
        }));
        _script.Add(("the KAL's part window", () =>
        {
            var window = _hud.Windows!.Open(0, _kal, new Vector2(60, 140)) == "opened" ? _hud.Windows.Find(0, _kal) : null;
            Check("the part window opens", window is not null, "");
            var line = window?.InfoLines.FirstOrDefault(l => l.Key == "KAL").Value ?? "";
            Check("it says what the KAL is doing", line.StartsWith("KAL: stopped", StringComparison.Ordinal) && line.Contains("tracks") && line.Contains("once"), line);
            _facts["windowLine"] = line;
            var ids = window?.ButtonIds ?? Array.Empty<string>();
            Check("it offers play, direction, stop, loop mode and the editor", new[]
            {
                DemoFreePlaySession.ActionKalToggle, DemoFreePlaySession.ActionKalPlayForward, DemoFreePlaySession.ActionKalPlayReverse, DemoFreePlaySession.ActionKalStop,
                DemoFreePlaySession.ActionKalToggleLoopMode, DemoFreePlaySession.ActionKalOpenEditor,
            }.All(ids.Contains), string.Join(",", ids));
            Press(window?.ButtonFor(DemoFreePlaySession.ActionKalOpenEditor));
            return 4;
        }));
        _script.Add(("the KAL window", () =>
        {
            var w = _hud.Windows!.Kal;
            Check("the KAL window opened", w is { Visible: true }, "");
            if (w is null)
                return 0;
            Check("its timeline has a lane per track", w.TrackCount == Program.Tracks.Count, $"{w.TrackCount} lanes, {Program.Tracks.Count} tracks");
            var targets = _session.GetKalTargets(0);
            Check("the picker lists the vessel's servos, rotors and blades", w.PartChoice.ItemCount == targets.Count && targets.Count > 4, $"{w.PartChoice.ItemCount} of {targets.Count}");
            Check("a rotor offers rpm, torque, brake, motor and direction; a blade its deploy angle", targets.Any(t => t.Spec is not null && t.Fields.Count == 5) && targets.Any(t => t.IsBlade && t.Fields.Count == 1), "");
            var rect = w.GetGlobalRect();
            var view = w.GetViewport().GetVisibleRect();
            Check("the window sits inside the screen, clear of the top bar", rect.Position.X >= -1 && rect.Position.Y >= UiTheme.Px(UiTheme.WindowTopInset) - 2 && rect.End.X <= view.Size.X + 1 && rect.End.Y <= view.Size.Y + 1,
                $"{rect} in {view.Size}");
            _facts["windowRect"] = rect.ToString();
            _facts["resolution"] = view.Size.ToString();
            Check("playback is on in flight", w.PlaybackButtons.All(b => !b.Disabled) && w.PlayText == "Play", w.TimeText);
            return 3;
        }));
        _script.Add(("shot of the program", () =>
        {
            Window.Timeline.Select(0, 1);
            Shot("window");
            return 1;
        }));
        _script.Add(("add a track", () =>
        {
            var w = Window;
            _tracksBefore = w.TrackCount;
            var targets = _session.GetKalTargets(0).ToList();
            var rotorIndex = targets.FindIndex(t => t.Spec is { Kind: Periapsis.Data.Robotics.RoboticKind.Rotor });
            Select(w.PartChoice, rotorIndex);
            var fields = targets[rotorIndex].Fields.ToList();
            var field = fields.IndexOf(KalField.TorqueLimit);
            Select(w.FieldChoice, field);
            Press(w.AddTrackButton);
            var program = Program;
            Check("a track was added", w.TrackCount == _tracksBefore + 1 && program.Tracks.Count == _tracksBefore + 1, $"{w.TrackCount} lanes");
            var added = program.Tracks[^1];
            Check("it is the torque limit of that rotor, one key at 0 holding the part's setting", added.Field == KalField.TorqueLimit && added.PartId == targets[rotorIndex].PartId && added.Keys.Count == 1
                && Math.Abs(added.Keys[0].Value - _session.KalFieldValue(0, added.PartId, KalField.TorqueLimit)) < 1e-9, $"{added.Field} {added.PartId} {added.Keys.Count} keys, {added.Keys[0].Value}");
            Press(w.AddTrackButton);
            Check("the same track is not added twice", w.TrackCount == _tracksBefore + 1, w.StatusText);
            return 2;
        }));
        _script.Add(("edit key frames", () =>
        {
            var w = Window;
            var track = w.TrackCount - 1;
            w.Timeline.Select(track, 0);
            Press(w.AddKeyButton);
            var keys = Program.Tracks[track].Keys;
            Check("a key frame was added after the one at the start", keys.Count == 2 && keys[1].Time > 0, string.Join("; ", keys.Select(k => $"{k.Time:0.##}:{k.Value:0.##}")));
            Check("the new key is selected", w.Timeline.SelectedTrack == track && w.Timeline.SelectedKey == 1, $"{w.Timeline.SelectedTrack}/{w.Timeline.SelectedKey}");
            Submit(w.KeyTimeField, "3");
            Submit(w.KeyValueField, "40");
            keys = Program.Tracks[track].Keys;
            Check("a typed time and value are the key's", keys.Count == 2 && Math.Abs(keys[1].Time - 3.0) < 1e-12 && Math.Abs(keys[1].Value - 40.0) < 1e-12, string.Join("; ", keys.Select(k => $"{k.Time:0.##}:{k.Value:0.##}")));
            var middle = KalPlayback.Evaluate(Program.Tracks[track], 1.5)!.Value;
            var expected = (keys[0].Value + 40.0) / 2.0;
            Check("the keys are joined by a straight line", Math.Abs(middle - expected) < 1e-9, $"{middle} vs {expected}");
            // The timeline's drag: the key goes to 2 s.
            var index = w.Timeline.MoveKey!(track, 1, 2.0);
            Check("dragging a key moves it in time", Math.Abs(Program.Tracks[track].Keys[index].Time - 2.0) < 1e-12, $"index {index}");
            // Typing a value out of range is clamped to the field's range (a torque share is 0 to 100).
            w.Timeline.Select(track, index);
            Submit(w.KeyValueField, "250");
            Check("a typed value is held to the field's range", Math.Abs(Program.Tracks[track].Keys[index].Value - 100.0) < 1e-12, Program.Tracks[track].Keys[index].Value.ToString());
            // A double click on a lane adds a key there.
            w.Timeline.AddKeyAt!(track, 4.0);
            Check("a double click on a lane adds a key frame", Program.Tracks[track].Keys.Count == 3, Program.Tracks[track].Keys.Count + " keys");
            Press(w.CopyKeyButton);
            Check("paste is offered once a key is copied", !w.PasteKeyButton.Disabled, "");
            Press(w.PasteKeyButton);
            Check("pasting adds a key frame", Program.Tracks[track].Keys.Count == 4, Program.Tracks[track].Keys.Count + " keys");
            w.Timeline.Select(track, 3);
            Press(w.DeleteKeyButton);
            Check("deleting removes it", Program.Tracks[track].Keys.Count == 3, Program.Tracks[track].Keys.Count + " keys");
            w.Timeline.Select(track, 1);
            return 4;
        }));
        _script.Add(("shot of the edited program", () =>
        {
            Shot("window-edited");
            return 1;
        }));
        _script.Add(("mode and speed", () =>
        {
            var w = Window;
            Press((Button)w.ModeRow.GetChild(1));
            Check("the mode buttons set repeat", Program.Mode == KalMode.Loop, Program.Mode.ToString());
            Press((Button)w.ModeRow.GetChild(2));
            Check("and ping-pong", Program.Mode == KalMode.PingPong, Program.Mode.ToString());
            Press((Button)w.ModeRow.GetChild(0));
            Press((Button)w.SpeedRow.GetChild(2));
            Check("the speed buttons set a share of full speed", Math.Abs(Program.Speed - 0.5) < 1e-12 && Program.Mode == KalMode.Once, $"{Program.Speed} {Program.Mode}");
            Press((Button)w.SpeedRow.GetChild(3));
            Check("100 percent is full", Math.Abs(Program.Speed - 1.0) < 1e-12, Program.Speed.ToString());
            Submit(w.LengthField, "6");
            Check("the length is typed", Math.Abs(Program.Length - 6.0) < 1e-12, Program.Length.ToString());
            Submit(w.LengthField, "5");
            return 1;
        }));
        _script.Add(("play", () =>
        {
            Press(Playback("PlayForward"));
            return 60;
        }));
        _script.Add(("playing", () =>
        {
            var info = Info;
            Check("the KAL plays from the playback bar", info.Run == KalRun.Playing && info.PlayHead > 0.5, $"{info.Run} at {info.PlayHead:0.00}");
            Check("the window says so and the play button became pause", Window.TimeText.Contains("playing") && Window.PlayText == "Pause", Window.TimeText + " / " + Window.PlayText);
            Check("the KAL draws its charge", info.EcPerSecond > 0, info.EcPerSecond.ToString("0.00"));
            _headBefore = info.PlayHead;
            Press(Playback("PlayPause"));
            return 30;
        }));
        _script.Add(("paused", () =>
        {
            var info = Info;
            Check("pause holds the play head", info.Run == KalRun.Paused && Math.Abs(info.PlayHead - _headBefore) < 0.05, $"{info.Run} at {info.PlayHead:0.00}, was {_headBefore:0.00}");
            Press(Playback("Stop"));
            return 6;
        }));
        _script.Add(("stopped", () =>
        {
            var info = Info;
            Check("stop sends the play head back to the start", info.Run == KalRun.Stopped && info.PlayHead == 0.0, $"{info.Run} at {info.PlayHead:0.00}");
            Window.Timeline.Select(0, 0);
            Press(Playback("PlayForward"));
            return 5;
        }));
        _script.Add(("play through", () => PollUntil("the program ends", () => Info.Run == KalRun.Stopped && Info.PlayHead > 4.9, 12.0, () => $"{Info.Run} at {Info.PlayHead:0.00}")));
        _script.Add(("the rotors stand on the last keys", () =>
        {
            var checkedTracks = 0;
            foreach (var track in Program.Tracks.Where(t => t.Field == KalField.Target))
            {
                var ok = _session.TryGetServoState(0, track.PartId, out var state, out _);
                var want = track.Keys[^1].Value;
                Check("a rotor's rpm target is the program's last key", ok && Math.Abs(state.Settings.Target!.Value - want) < 1e-6, $"{track.PartId}: {(ok ? state.Settings.Target : null)} vs {want}");
                checkedTracks++;
            }
            Check("the program has rpm tracks to check", checkedTracks > 0, checkedTracks.ToString());
            _facts["rpmTracksChecked"] = checkedTracks;
            return 4;
        }));
        _script.Add(("shot after the run", () =>
        {
            Shot("window-played");
            return 1;
        }));
    }

    /// <summary>The scenario's report: every step with its detail, the facts and the verdict.</summary>
    public object Report()
    {
        var finished = _done && _next >= _script.Count;
        if (!finished)
            Failed = true;
        var pass = !Failed && finished;
        Failed |= !pass;
        return new Dictionary<string, object?> { ["finished"] = finished, ["facts"] = _facts, ["steps"] = _steps, ["pass"] = pass };
    }
}
