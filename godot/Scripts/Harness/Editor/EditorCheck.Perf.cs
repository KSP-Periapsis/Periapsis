// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Diagnostics;
using Periapsis.Sim.Presentation;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-perf</c> scenario (plan 409): a large craft (<c>-perf-craft &lt;file&gt;</c>, the 600-part benchmark) opened in the assembly building, then the frame time and the profiler scopes of
/// four phases: idle, the pointer sweeping over the parts (hover), the whole craft lifted and dragged, and a part placed from the catalogue. Run with <c>PERIAPSIS_FRAME_PROF=1</c> for the scope
/// breakdown. Arguments as for <c>editor</c>. Writes <c>harness-editor-perf.json</c> (<c>perf</c>: per phase the wall frame mean, 95th percentile, and ms per frame of each scope).
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The large-craft editor frame scenario (plan 409, <c>EditorCheck.Perf.cs</c>).</summary>
    public const string PerfScenario = "editor-perf";

    private bool _perfMode;
    private string? _perfCraft;
    private readonly Dictionary<string, object?> _perf = new();
    private readonly List<double> _perfDeltas = new();
    private bool _perfRecording;
    private double _perfGpu, _perfRenderCpu;

    private void PerfFrame(double delta)
    {
        if (!_perfRecording)
            return;
        _perfDeltas.Add(delta * 1000.0);
        var rid = GetViewport().GetViewportRid();
        _perfGpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        _perfRenderCpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        FrameProfiler.Add("engine.process-time", Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
        FrameProfiler.Add("engine.render-frame-setup-cpu", RenderingServer.GetFrameSetupTimeCpu());
    }

    private void AddPerfScript()
    {
        var craft = _perfCraft ?? throw new InvalidOperationException("editor-perf needs -perf-craft <file>");
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["perf"] = _perf);
        Do(() =>
        {
            var started = Time.GetTicksUsec();
            Check(Editor.LoadFile(craft), "the craft must open");
            _perf["loadMs"] = Math.Round((Time.GetTicksUsec() - started) / 1000.0, 1);
            _perf["parts"] = Editor.Draft.Entries.Count;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        });
        Wait(3);
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_EDITOR_SKY_SHOTS") == "1")
            AddSkyShots();
        PerfPhase("idle", 240, _ => { });
        Do(() => Editor.ToolStrip.Choose(EditorHangarTool.Place));
        PerfPhase("hover", 240, i =>
        {
            var entries = Editor.Draft.Entries;
            var index = (i * 37) % entries.Count;
            var screen = Editor.Scene.Camera.UnprojectPosition(Editor.Scene.Frames.ToGodot(entries[index].AssemblyPose.Position));
            PushCursor(screen);
        });
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Aim(Entry(0).AssemblyPose.Position, Front);
        });
        Wait(0.3);
        Do(() => ClickAim());
        Wait(0.5);
        Do(() =>
        {
            _perf["lifted"] = Editor.Placement.HoldingWholeCraft;
            _toolsCursor = Editor.Placement.Cursor;
        });
        PerfPhase("drag", 240, i =>
        {
            var a = i * 0.08;
            PushCursor(_toolsCursor + new Vector2((float)Math.Cos(a) * 120f, (float)Math.Sin(a) * 60f));
        });
        Do(() => PressKey(Key.Escape));
        Wait(0.5);
        AddPerfGizmoSteps();
        Do(Finish);
    }

    private string? _perfGizmoId;
    private Vector2 _perfGrab, _perfAlong;

    /// <summary>
    /// Plan 2075: the Move gizmo on a symmetric part. A 3x (or larger) antenna is picked with the Move tool, its red arrow is pressed and the copies
    /// follow it through a drag, which the <c>gizmoDrag</c> phase measures frame by frame.
    /// </summary>
    private void AddPerfGizmoSteps()
    {
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            var entries = Editor.Draft.Entries;
            // The first 3x group's antenna; the craft has none in a 3x group, so any part of a 3x group (the landing legs) when no antenna is.
            var threeWay = entries.Where(e => e.SymmetryGroupId is not null && entries.Count(o => o.SymmetryGroupId == e.SymmetryGroupId) >= 3).ToList();
            var antennas = threeWay.Where(e => e.PartName.Contains("Antenna", StringComparison.OrdinalIgnoreCase)).ToList();
            var pick = antennas.Count > 0 ? antennas[0] : threeWay.Count > 0 ? threeWay[0] : (EditorAssemblyDraftEntry?)null;
            if (pick is not { } chosen)
                throw new InvalidOperationException("editor-perf: the craft needs a part with a 3x symmetry group");
            _perfGizmoId = chosen.EntryId;
            _perf["gizmoPart"] = chosen.PartName;
            _perf["gizmoCopies"] = entries.Count(o => o.SymmetryGroupId == chosen.SymmetryGroupId);
            Aim(chosen.AssemblyPose.Position, Front);
        });
        Wait(0.3);
        Do(() => Editor.ToolStrip.Choose(EditorHangarTool.Move));
        Wait(0.2);
        Do(() => Editor.Gizmo.Select(_perfGizmoId!));
        Wait(0.3);
        Do(() => _perf["gizmoSelected"] = Editor.Gizmo.Selected == _perfGizmoId);
        Do(() =>
        {
            var g = Editor.Gizmo.Handle(false, 0).GlobalTransform;
            var mid = Editor.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength * 0.5f, 0));
            var tip = Editor.Scene.Camera.UnprojectPosition(g * new Vector3(0, UiTheme.GizmoShaftLength, 0));
            _perfGrab = mid;
            _perfAlong = (tip - mid).Normalized();
            LeftDown(_perfGrab);
        });
        // The press is queued input, taken on a later frame: the drag state is read after a short wait (plan 2076).
        Wait(0.2);
        // With mods the press is not always taken by the handle (a mod's screen control or window can hold the grab point), so the drag is begun on the
        // handle's axis when the press did not start it: the measured frames are then the gizmo's drag in both runs (plan 2076). Recorded either way.
        Do(() =>
        {
            _perf["gizmoDragging"] = Editor.Gizmo.Dragging;
            if (!Editor.Gizmo.Dragging)
                _perf["gizmoDragForced"] = Editor.Gizmo.BeginDrag(false, 0, _perfGrab);
            _perf["gizmoDraggingAfterForce"] = Editor.Gizmo.Dragging;
        });
        PerfPhase("gizmoDrag", 240, i => LeftMove(_perfGrab + _perfAlong * (60f + 40f * (float)Math.Sin(i * 0.05))));
        Do(() =>
        {
            _perf["gizmoDraggingAtEnd"] = Editor.Gizmo.Dragging;
            LeftUp(_perfGrab + _perfAlong * 60f);
        });
        Wait(0.5);
    }

    private void PerfPhase(string name, int frames, Action<int> each)
    {
        var count = 0;
        Dictionary<string, double[]>? before = null;
        long wall0 = 0;
        (int G0, int G1, int G2, double PauseMs) gc0 = default;
        Add(() =>
        {
            if (count == 0)
            {
                gc0 = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration().TotalMilliseconds);
                _perfDeltas.Clear();
                _perfGpu = _perfRenderCpu = 0;
                RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
                _perfRecording = true;
                before = PerfLog.ProfileReportCumulative();
                wall0 = (long)Time.GetTicksUsec();
            }
            each(count);
            if (++count < frames)
                return false;
            _perfRecording = false;
            var after = PerfLog.ProfileReportCumulative();
            var sorted = _perfDeltas.OrderBy(x => x).ToList();
            var scopes = new Dictionary<string, double>();
            var counts = new Dictionary<string, double>(); // plan 2076: object and message counts per frame (they carry no time)
            foreach (var (key, value) in after)
            {
                before!.TryGetValue(key, out var b);
                var ms = (value[0] - (b?[0] ?? 0)) / frames;
                if (ms >= 0.02)
                    scopes[key] = Math.Round(ms, 3);
                var calls = (value[1] - (b?[1] ?? 0)) / frames;
                if (value[0] - (b?[0] ?? 0) == 0 && calls > 0)
                    counts[key] = Math.Round(calls, 2);
            }
            _perf[name] = new
            {
                frames,
                wallMeanMs = Math.Round(_perfDeltas.Average(), 2),
                wallMedianMs = Math.Round(sorted[sorted.Count / 2], 2),
                wallP95Ms = Math.Round(sorted[(int)(sorted.Count * 0.95)], 2),
                gpuMs = Math.Round(_perfGpu / frames, 2),
                renderCpuMs = Math.Round(_perfRenderCpu / frames, 2),
                drawCalls = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame),
                objects = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame),
                gcGen0 = GC.CollectionCount(0) - gc0.G0,
                gcGen1 = GC.CollectionCount(1) - gc0.G1,
                gcGen2 = GC.CollectionCount(2) - gc0.G2,
                gcPauseMsPerFrame = Math.Round((GC.GetTotalPauseDuration().TotalMilliseconds - gc0.PauseMs) / frames, 3),
                nodes = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount),
                scopesMsPerFrame = scopes.OrderByDescending(p => p.Value).Take(40).ToDictionary(p => p.Key, p => p.Value),
                countsPerFrame = counts.OrderByDescending(p => p.Value).Take(20).ToDictionary(p => p.Key, p => p.Value),
            };
            return true;
        });
    }

    /// <summary>Plan 409: pictures from the middle of the hall at head height looking out in four directions and up through the doors (<c>editor-sky-*.png</c>), UI hidden.</summary>
    private void AddSkyShots()
    {
        Do(() => Editor.SetUiVisible(false));
        var views = new (string Name, Vector3 Dir)[]
        {
            ("north", new Vector3(0, 0.12f, -1)), ("south", new Vector3(0, 0.12f, 1)), ("east", new Vector3(1, 0.12f, 0)), ("west", new Vector3(-1, 0.12f, 0)), ("up", new Vector3(0, 1, -0.3f)),
        };
        foreach (var (name, dir) in views)
        {
            Do(() =>
            {
                var hall = Editor.Scene.HallBounds() ?? new Aabb(new Vector3(-20, 0, -20), new Vector3(40, 30, 40));
                var centre = hall.GetCenter();
                var from = new Vector3(centre.X, (float)Editor.Scene.GroundHeight + 2f, centre.Z);
                Editor.Scene.Camera.SetFreeView(from, from + dir.Normalized() * 10f);
                Editor.Scene.Camera.Pose();
            });
            Wait(0.4);
            Do(() => Shot($"editor-sky-{name}.png"));
        }
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.SetUiVisible(true);
        });
    }
}
