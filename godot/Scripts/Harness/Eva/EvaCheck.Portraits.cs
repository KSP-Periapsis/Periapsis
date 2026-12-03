// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>portraits</c> script of the <c>eva</c> scenario (plan 352; <c>-site pad -eva-script portraits</c>, a crewed craft on the pad): the frame time with the crew panel closed; the panel opened
/// through the rail button (a portrait per person, each figure built from the in-cockpit prefab and redrawing); a picture of the calm portraits; the mood forced to panicked (the clips the
/// layers play, a picture of the fear faces); the first portrait clicked (details and the EVA button); the panel closed again (no portrait redraws while hidden). Frame times are wall clock
/// between harness frames, with the head at the quality the run was given.
/// </summary>
public sealed partial class EvaCheck
{
    private const int MeasureFrames = 90;

    private readonly List<double> _frameMs = new();
    private ulong _lastFrameUsec;
    private int _redrawsAtHide;
    private int _evaFiguresBefore;
    private int _hiddenFrames;
    private double _closedMs, _openMs;
    private int _redrawStart;
    private string _closedInfo = "";

    private static string RenderInfo() =>
        $"draws={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} objects={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame)} process={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0:0.0}ms";
    private string _calmFaces = "";
    private string _calmHeads = "";

    private string? _priorMode;
    private Periapsis.Sim.Career.GameDifficulty? _priorDifficulty;

    private int Redraws() => _hud.Crew!.Tiles.Sum(t => t.Redraws);

    private double MeanFrameMs()
    {
        var mean = _frameMs.Count == 0 ? 0.0 : _frameMs.Average();
        _frameMs.Clear();
        return Math.Round(mean, 2);
    }

    // Plan 362: the hitch probe. Armed around a button press, it keeps the wall time between harness frames for ProbeFrames frames: the press itself is the cost of the call, the frames after it
    // are the cost of whatever the press left to do (builds, uploads, shader compiles).
    private const int ProbeFrames = 120;
    private bool _probeOn;
    private string _probeName = "";
    private double _probePressMs;
    private double _probePressLimit = 8.0, _probeStallLimit = 40.0;
    private ulong _probeLast;
    private readonly List<double> _probeMs = new();
    /// <summary>Called once per harness frame.</summary>
    private void ProbeFrame()
    {
        PackFlagSample();
        var now = Time.GetTicksUsec();
        if (_probeOn && _probeLast != 0)
        {
            _probeMs.Add((now - _probeLast) / 1000.0);
        }
        _probeLast = now;
        if (_probeOn && _probeMs.Count >= ProbeFrames)
        {
            _probeOn = false;
            var sorted = _probeMs.OrderBy(x => x).ToList();
            var median = sorted[sorted.Count / 2];
            var max = sorted[^1];
            var first = _probeMs.Take(5).Select(x => Math.Round(x, 1));
            // The stall: what the worst frame cost over a typical frame.
            Step(_probeName, new Dictionary<string, object?>
            {
                ["pressMs"] = Math.Round(_probePressMs, 2),
                ["pressLimitMs"] = _probePressLimit,
                ["stallLimitMs"] = _probeStallLimit,
                ["maxFrameMs"] = Math.Round(max, 1),
                ["medianFrameMs"] = Math.Round(median, 1),
                ["stallMs"] = Math.Round(max - median, 1),
                ["firstFramesMs"] = string.Join("/", first),
                ["over50msFrames"] = _probeMs.Count(x => x > 50),
            }, _probePressMs <= _probePressLimit && max - median <= _probeStallLimit);
        }
    }

    /// <param name="name">The step's name.</param>
    /// <param name="button">The button pressed.</param>
    /// <param name="pressLimitMs">The most the call itself may take on the main thread.</param>
    /// <param name="stallLimitMs">The most the worst of the next frames may exceed a typical one by.</param>
    private void Press(string name, BaseButton? button, double pressLimitMs = 8.0, double stallLimitMs = 40.0)
    {
        _probePressLimit = pressLimitMs;
        _probeStallLimit = stallLimitMs;
        _probeMs.Clear();
        _probeName = name;
        _probeOn = true;
        _probeLast = Time.GetTicksUsec();
        var started = Time.GetTicksUsec();
        // PERIAPSIS_PROBE_CONTROL=1: the same window with no press, to tell what the press costs from what the scene does by itself.
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_CONTROL") != "1")
            button?.EmitSignal(BaseButton.SignalName.Pressed);
        _probePressMs = (Time.GetTicksUsec() - started) / 1000.0;
    }

    private bool TakeFrame()
    {
        var now = Time.GetTicksUsec();
        if (_lastFrameUsec != 0 && _frameMs.Count < MeasureFrames)
            _frameMs.Add((now - _lastFrameUsec) / 1000.0);
        _lastFrameUsec = now;
        return _frameMs.Count >= MeasureFrames;
    }

    private bool PortraitsBuilt()
    {
        var panel = _hud.Crew!;
        return _hud.CrewOpen && panel.Tiles.Count > 0 && panel.Tiles.All(t => (t.Figure is not null && t.Redraws >= 3));
    }

    private string TileClips() => string.Join("; ", _hud.Crew!.Tiles.Select(t =>
        $"{t.PersonName}: {t.Figure?.PortraitClips.Body}/{t.Figure?.PortraitClips.Head ?? "-"}/{t.Figure?.PortraitClips.Face ?? "-"}"));

    /// <summary>The stages of the script (called from <see cref="Sample"/>).</summary>
    private void PortraitSample()
    {
        var panel = _hud.Crew!;
        switch (_stage)
        {
            case "p_cold":
                if (!_probeOn)
                {
                    _hud.ToggleCrew();
                    Go("p_pre");
                }
                break;
            case "p_pre":
                // The background decode of the figures' textures takes the cores for some seconds, and the warm-up spends a few frames on the rest: frame times are measured after both.
                if (!CrewFigureLibrary.PrefetchBusy && !CrewWarmup.Busy && InStage > 3.0 || InStage > 600.0)
                {
                    _frameMs.Clear();
                    Go("p_measure0");
                }
                break;
            case "p_measure0":
                if (TakeFrame())
                {
                    _closedMs = MeanFrameMs();
                    _closedInfo = RenderInfo();
                    Press("openHitch", _hud.Rail!.ButtonFor(Ui.ToolRail.CrewId));
                    Go("p_wait");
                }
                break;
            case "p_wait":
                if (PortraitsBuilt() && InStage > 1.0 && !_probeOn)
                {
                    var names = _session.PrimaryCrew.Values.SelectMany(n => n).ToList();
                    Step("portraits", new Dictionary<string, object?>
                    {
                        ["aboard"] = string.Join(",", names),
                        ["tiles"] = string.Join(",", panel.Tiles.Select(t => t.PersonName)),
                        ["figures"] = panel.Tiles.Count(t => t.Figure is not null),
                        ["female"] = string.Join(",", panel.Tiles.Select(t => t.Figure?.Female)),
                        ["clips"] = TileClips(),
                        ["viewport"] = string.Join(",", panel.Tiles.Select(t => $"{t.Viewport.Size.X}x{t.Viewport.Size.Y}")),
                        ["pageSize"] = CrewPanel.PageSize,
                        ["pagerVisible"] = panel.Pager.Visible,
                    }, panel.Tiles.Count == names.Count && panel.RowNames.SequenceEqual(names) && panel.Tiles.All(t => t.Figure is not null));
                    _saveShot(System.IO.Path.Combine(_outDir, $"crew-portraits-{names.Count}.png"));
                    _frameMs.Clear();
                    _calmFaces = string.Join(",", panel.Tiles.Select(t => t.Figure?.PortraitClips.Face ?? "-"));
                    _calmHeads = string.Join(",", panel.Tiles.Select(t => t.Figure?.PortraitClips.Head ?? "-"));
                    _redrawStart = Redraws();
                    Go("p_measure1");
                }
                else if (InStage > 25.0)
                {
                    Step("portraits", new Dictionary<string, object?> { ["error"] = "portraits never built", ["tiles"] = panel.Tiles.Count, ["open"] = _hud.CrewOpen, ["figures"] = string.Join(",", panel.Tiles.Select(t => t.Figure is not null)), ["redraws"] = string.Join(",", panel.Tiles.Select(t => t.Redraws)), ["visible"] = string.Join(",", panel.Tiles.Select(t => t.IsVisibleInTree())) }, false);
                    Go("end");
                }
                break;
            case "p_measure1":
                if (TakeFrame())
                {
                    _openMs = MeanFrameMs();
                    var redraws = panel.Tiles.Sum(t => t.Redraws);
                    Step("frameCost", new Dictionary<string, object?>
                    {
                        ["closedInfo"] = _closedInfo,
                        ["openInfo"] = RenderInfo(),
                        ["closedMsPerFrame"] = _closedMs,
                        ["openMsPerFrame"] = _openMs,
                        ["deltaMs"] = Math.Round(_openMs - _closedMs, 2),
                        ["portraits"] = panel.Tiles.Count,
                        ["lastFigureUpdateUs"] = string.Join(",", panel.Tiles.Select(t => (long)t.LastUpdateMicroseconds)),
                        ["lastSkinUs"] = string.Join(",", panel.Tiles.Select(t => (long)(t.Figure?.LastTickMicroseconds ?? 0))),
                        ["viewportRenderCpuMs"] = string.Join(",", panel.Tiles.Select(t => Math.Round(t.RenderMs.Cpu, 2))),
                        ["viewportRenderGpuMs"] = string.Join(",", panel.Tiles.Select(t => Math.Round(t.RenderMs.Gpu, 2))),
                        ["redrawsInWindow"] = redraws - _redrawStart,
                        ["redrawsPerSecond"] = Math.Round((redraws - _redrawStart) / (MeasureFrames * _openMs / 1000.0), 1),
                    }, true);
                    _hud.CrewMoodOverride = CrewMood.Panicked;
                    Go("p_fear");
                }
                break;
            case "p_fear":
                if (InStage > 1.5)
                {
                    var heads = panel.Tiles.Select(t => t.Figure?.PortraitClips.Head).ToList();
                    var faces = panel.Tiles.Select(t => t.Figure?.PortraitClips.Face).ToList();
                    var malesFace = panel.Tiles.Where(t => t.Figure?.Female == false).All(t => t.Figure?.PortraitClips.Face?.StartsWith("head_faceExp_panic", StringComparison.Ordinal) == true);
                    Step("fear", new Dictionary<string, object?>
                    {
                        ["calmHeads"] = _calmHeads,
                        ["calmFaces"] = _calmFaces,
                        ["fearHeads"] = string.Join(",", heads.Select(h => h ?? "-")),
                        ["fearFaces"] = string.Join(",", faces.Select(f => f ?? "-")),
                        ["mood"] = _hud.CrewMoodNow,
                    }, heads.All(h => h == "head_rotation_panicShakeCircle") && malesFace && _hud.CrewMoodNow == CrewMood.Panicked);
                    _saveShot(System.IO.Path.Combine(_outDir, "crew-portraits-fear.png"));
                    _hud.CrewMoodOverride = null;
                    // A mood forced by the harness is not the vessel's: the next refresh follows the real load (calm on the pad).
                    Go("p_select");
                }
                break;
            case "p_select":
                if (InStage > 0.5)
                {
                    var first = panel.RowNames.First();
                    // Plan 668: a career game on Hard with experience on, the person at 20 points (level 3) and 8 g on them, so the details show level, experience and the g lines.
                    _priorMode = _session.GameMode;
                    _priorDifficulty = _session.Difficulty;
                    _session.GameMode = "Career";
                    var hard = Periapsis.Sim.Career.DifficultyPresets.Create(Periapsis.Sim.Career.DifficultyPresets.HardName);
                    hard.EnableKerbalExperience = true;
                    _session.Difficulty = hard;
                    _session.World.Roster.Update(first, m => m.WithPair("extraXP", "20"));
                    _session.CrewGLoadOverride = 8.0;
                    var tile = panel.TileFor(first)!;
                    var click = new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.Left };
                    tile.GetChild<Control>(1).EmitSignal(Control.SignalName.GuiInput, click);
                    var eva = panel.EvaButtonFor(first);
                    Step("details", new Dictionary<string, object?>
                    {
                        ["selected"] = panel.SelectedName,
                        ["evaButton"] = eva is not null,
                        ["mood"] = _hud.CrewMoodNow,
                    }, panel.SelectedName == first && eva is not null && tile.Selected);
                    Go("p_detailShot");
                }
                break;
            case "p_detailShot":
                if (InStage > 0.6)
                {
                    var detailText = panel.DetailText;
                    Step("level-and-g", new Dictionary<string, object?>
                    {
                        ["details"] = detailText,
                        ["dimming"] = _session.CrewDimming,
                    }, detailText.Contains("Level 3 ***--", StringComparison.Ordinal) && detailText.Contains("Experience: 20 points (next level at 32)", StringComparison.Ordinal)
                        && detailText.Contains("Endurance:", StringComparison.Ordinal) && detailText.Contains("% of blackout", StringComparison.Ordinal));
                    _saveShot(System.IO.Path.Combine(_outDir, "crew-portraits-details.png"));
                    _session.CrewGLoadOverride = null;
                    _session.GameMode = _priorMode ?? _session.GameMode;
                    _session.Difficulty = _priorDifficulty ?? _session.Difficulty;
                    _hud.ToggleCrew();
                    _redrawsAtHide = Redraws();
                    _hiddenFrames = 0;
                    _frameMs.Clear();
                    Go("p_hidden");
                }
                break;
            case "p_hidden":
                _hiddenFrames++;
                if (_hiddenFrames > 30 && TakeFrame())
                {
                    var after = MeanFrameMs();
                    Step("hidden", new Dictionary<string, object?>
                    {
                        ["redrawsWhileHidden"] = Redraws() - _redrawsAtHide,
                        ["frames"] = _hiddenFrames,
                        ["closedAfterMsPerFrame"] = after,
                        ["closedBeforeMsPerFrame"] = _closedMs,
                        ["openMsPerFrame"] = _openMs,
                        ["openCostMs"] = Math.Round(_openMs - (_closedMs + after) / 2.0, 2),
                    }, Redraws() == _redrawsAtHide);
                    Go("p_evaOpen");
                }
                break;
            case "p_evaOpen":
                // The owner's second report: after the Crew window, the EVA press froze the game again. Window open, first person selected, the button pressed under the probe.
                if (!_hud.CrewOpen)
                    _hud.ToggleCrew();
                if (PortraitsBuilt() && InStage > 1.0 || InStage > 20.0)
                {
                    _evaFiguresBefore = _vessel.CrewFigures.Count();
                    var first = panel.RowNames.First();
                    // The press runs the sim's switch of control (GoEva: the hatch and the part boxes, the new vessel, the index shuffle; some 25 ms the first time, JIT included) and the frame after it
                    // the first step of the new vessel and the window changing over: that is what is left once no figure, texture, shader or craft is built in it.
                    Press("evaHitch", panel.EvaButtonFor(first)!, 50.0, 100.0);
                    Go("p_evaWait");
                }
                break;
            case "p_evaWait":
                if (!_probeOn)
                {
                    Step("evaFigure", new Dictionary<string, object?> { ["before"] = _evaFiguresBefore, ["after"] = _vessel.CrewFigures.Count(), ["persons"] = Persons() }, Persons() == 1 && _vessel.CrewFigures.Any());
                    Go("end");
                }
                break;
        }
    }
}
