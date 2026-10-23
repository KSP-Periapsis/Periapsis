// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 362: everything the Crew window and the EVA press need on the main thread, done ahead of the press and spread over frames. <see cref="CrewFigureLibrary.Prefetch"/> reads the prefabs and
/// decodes the textures on a background thread; what is left is engine work that cannot leave the main thread: uploading each texture and building each material, building the walking
/// figure of each sex (a skeleton of some 240 nodes and its meshes), drawing it once so its shaders compile, creating the Crew window's portrait tiles and building and drawing each portrait
/// once. This node does one small step at a time under a time budget per frame (a step is one texture, one figure or one portrait), starting when the prefetch is done, so no frame carries the
/// lot and the press itself finds it all built. A press before it is done shows placeholders (the tiles) or builds as it always did (the EVA figure).
/// </summary>
public sealed partial class CrewWarmup : Node
{
    /// <summary>Main-thread milliseconds one frame may spend on warm-up steps (a step that is bigger runs alone).</summary>
    public const double BudgetMilliseconds = 4.0;

    private static int _pending;

    /// <summary>True while a warm-up is still working (the harness waits for it before measuring a press).</summary>
    public static bool Busy => _pending > 0;

    private readonly string _dataDirectory;
    private readonly List<bool> _sexes;
    private readonly Func<CrewPanel?> _panel;
    private readonly Action<string> _log;
    private readonly Queue<Action> _steps = new();
    private bool _planned;
    private bool _finished;
    private int _waitFrames;
    private int _idleFrames;
    private SubViewport? _warmView;
    private Node3D? _warmed;
    private double _totalMs;
    private double _worstStepMs;
    private int _stepCount;

    /// <param name="dataDirectory">The install's <c>KSP_x64_Data</c> folder.</param>
    /// <param name="sexes">The sexes of the crew aboard (a figure of each is built).</param>
    /// <param name="panel">The Crew window, whose portraits are built ahead; may return null.</param>
    /// <param name="log">Log sink.</param>
    public CrewWarmup(string dataDirectory, IEnumerable<bool> sexes, Func<CrewPanel?> panel, Action<string> log)
    {
        _dataDirectory = dataDirectory;
        _sexes = new List<bool>(new HashSet<bool>(sexes));
        _panel = panel;
        _log = log;
        Name = "CrewWarmup";
        _pending++;
    }

    public override void _ExitTree()
    {
        // Plan 534: the scene is going away while the figure is in the warm-up viewport: take it out first so it is not freed with the viewport.
        if (_warmed is { } held && GodotObject.IsInstanceValid(held) && held.GetParent() is { } holder)
            holder.RemoveChild(held);
        _warmed = null;
        if (_warmView is { } view && GodotObject.IsInstanceValid(view))
            view.QueueFree();
        _warmView = null;
        if (!_finished)
        {
            _finished = true;
            _pending--;
        }
    }

    /// <summary>
    /// Plan 367: the flight now has people aboard (a craft was launched from the hub, where the warm-up began with no crew): make and build the Crew window's tiles. The figures and materials
    /// were done in the hub; this is the part that needs the crew.
    /// </summary>
    public void RequestTiles()
    {
        _steps.Enqueue(MakeTiles);
        Reopen();
    }

    private void Reopen()
    {
        _idleFrames = 0;
        if (!_finished)
            return;
        _finished = false;
        _pending++;
    }

    public override void _Process(double delta)
    {
        if (_finished)
        {
            // Plan 367: idle, but a person who went outside took the prebuilt figure: build the next one (shaders are compiled already, so no draw step).
            // It waits a second first: the frames after a person goes outside are busy enough.
            _idleFrames = CrewFigureLibrary.PrebuildPending ? _idleFrames + 1 : 0;
            if (_planned && _idleFrames > 60 && CrewFigureLibrary.TakePrebuildRequest(out var wanted))
            {
                _steps.Enqueue(() => CrewFigureLibrary.Prebuild(_dataDirectory, wanted, _log));
                Reopen();
            }
            return;
        }
        if (_sexes.Count == 0)
        {
            Finish();
            return;
        }
        if (!_planned)
        {
            // Plan 367: wait for the background read of every figure this warm-up builds (asking starts it when nobody has: the planning below reads the prefabs, which must never be on a frame).
            foreach (var female in _sexes)
            {
                if (!CrewFigureLibrary.Ready(_dataDirectory, female, cockpit: false) | !CrewFigureLibrary.Ready(_dataDirectory, female, cockpit: true))
                    return;
            }
        }
        if (!_planned)
        {
            _planned = true;
            PerfLog.Event("crew warm-up started");
            Plan();
        }
        if (_waitFrames > 0)
        {
            _waitFrames--;
            return;
        }
        var frameStarted = Time.GetTicksUsec();
        while (_steps.Count > 0 && _waitFrames == 0)
        {
            var started = Time.GetTicksUsec();
            using (PerfLog.Begin("warmup-step"))
                _steps.Dequeue()();
            var ms = (Time.GetTicksUsec() - started) / 1000.0;
            _totalMs += ms;
            _stepCount++;
            _worstStepMs = Math.Max(_worstStepMs, ms);
            if ((Time.GetTicksUsec() - frameStarted) / 1000.0 >= BudgetMilliseconds)
                break;
        }
        if (_steps.Count == 0 && _waitFrames == 0)
            Finish();
    }

    private void Finish()
    {
        _finished = true;
        _pending--;
        PerfLog.Event($"crew warm-up done ({_stepCount} steps, {_totalMs:0} ms)");
        _log($"[Periapsis.Godot] crew warm-up done: {_stepCount} steps, {_totalMs:0} ms of main thread in all, the largest step {_worstStepMs:0} ms");
    }

    private void Plan()
    {
        foreach (var female in _sexes)
        {
            foreach (var cockpit in new[] { false, true })
            {
                foreach (var step in CrewFigureLibrary.MaterialSteps(_dataDirectory, female, cockpit, _log))
                    _steps.Enqueue(step);
            }
        }
        foreach (var female in _sexes)
        {
            var sex = female;
            _steps.Enqueue(() => CrewFigureLibrary.Prebuild(_dataDirectory, sex, _log));
            _steps.Enqueue(() => DrawOnce(sex));
        }
        // The window's tiles (hidden: they do nothing while hidden), then each portrait built and drawn once.
        _steps.Enqueue(MakeTiles);
    }

    private void MakeTiles()
    {
        if (_panel() is not { } panel)
            return;
        if (!panel.Prewarm())
        {
            // One tile is made per call: come back for the rest.
            _steps.Enqueue(MakeTiles);
            return;
        }
        foreach (var tile in panel.Tiles)
        {
            var t = tile;
            _steps.Enqueue(() => t.Prebuild());
        }
    }

    /// <summary>
    /// Draws the held walking figure of a sex once in a small viewport of its own, so its shaders compile now. The step that takes it out again is queued behind a wait of two frames
    /// (the draw happens, the pipelines build), and the steps after it wait for that.
    /// </summary>
    private void DrawOnce(bool female)
    {
        if (CrewFigureLibrary.Held(female) is not { } actor || actor.GetParent() is not null)
            return;
        _warmView = new SubViewport
        {
            Name = "WarmView",
            Size = new Vector2I(64, 64),
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
            AudioListenerEnable3D = false,
        };
        _warmView.AddChild(new WorldEnvironment { Environment = new Godot.Environment { AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.7f, 0.7f, 0.7f) } });
        _warmView.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-40f, 30f, 0f) });
        var camera = new Camera3D { Fov = 110f, Far = 50f, Near = 0.05f };
        _warmView.AddChild(camera);
        _warmView.AddChild(actor);
        AddChild(_warmView);
        camera.Position = new Vector3(0f, 2.5f, 0f);
        camera.LookAt(Vector3.Zero, Vector3.Right);
        _warmed = actor;
        _waitFrames = 2;
        // The queue is FIFO and this runs from inside a step: put the take-out at the front by rebuilding the queue.
        var rest = _steps.ToArray();
        _steps.Clear();
        _steps.Enqueue(EndDraw);
        foreach (var step in rest)
            _steps.Enqueue(step);
    }

    private void EndDraw()
    {
        if (_warmed is { } actor && GodotObject.IsInstanceValid(actor) && actor.GetParent() is { } parent)
            parent.RemoveChild(actor);
        _warmed = null;
        _warmView?.QueueFree();
        _warmView = null;
    }
}
