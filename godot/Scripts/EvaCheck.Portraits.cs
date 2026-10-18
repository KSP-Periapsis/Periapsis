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
    private int _hiddenFrames;
    private double _closedMs, _openMs;
    private int _redrawStart;
    private string _closedInfo = "";

    private static string RenderInfo() =>
        $"draws={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} objects={RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame)} process={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0:0.0}ms";
    private string _calmFaces = "";
    private string _calmHeads = "";

    private int Redraws() => _hud.Crew!.Tiles.Sum(t => t.Redraws);

    private double MeanFrameMs()
    {
        var mean = _frameMs.Count == 0 ? 0.0 : _frameMs.Average();
        _frameMs.Clear();
        return Math.Round(mean, 2);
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
            case "p_pre":
                // The background decode of the figures' textures takes the cores for some seconds: frame times are measured after it.
                if (!CrewFigureLibrary.PrefetchBusy && InStage > 3.0 || InStage > 600.0)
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
                    _hud.Rail!.ButtonFor(Ui.ToolRail.CrewId).EmitSignal(BaseButton.SignalName.Pressed);
                    Go("p_wait");
                }
                break;
            case "p_wait":
                if (PortraitsBuilt() && InStage > 1.0)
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
                    _saveShot(System.IO.Path.Combine(_outDir, "crew-portraits-details.png"));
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
                    Go("end");
                }
                break;
        }
    }
}
