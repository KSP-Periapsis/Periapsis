// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The measurements of the harness scenario <c>manoeuvre</c> (plan 270), run with <c>-site orbit</c> and Kerbal X (a circular orbit 100 km up). Every click, drag and key is a
/// synthetic event pushed into the viewport (so the real <see cref="MapView"/>, <see cref="ManoeuvreEditor"/>, <see cref="ManoeuvrePanel"/> and <see cref="DeltaVHandle"/> run); the burn is
/// flown with a <see cref="FlightKeyState"/> per frame through <see cref="FlightInput.Apply(in FlightKeyState, double)"/> and the HUD's own buttons, reading the HUD and the navball only.
/// Phases, in scenario seconds:
/// <list type="number">
/// <item><description>0.5 M; 1.0 the pointer is moved to where the orbit is at T/4 ahead (the sim's own state, projected by the map camera): the preview dot must be there; 1.3 a click: the node is
/// placed, its time must be T/4 ahead (3 s), the panel opens, the dot is where the point is.</description></item>
/// <item><description>A drag from the node's dot to where the orbit is at T/2 retimes it (the time must follow, 3 s); a second drag to T/4 + T/2 with a right press cancels (the time must be back exactly).</description></item>
/// <item><description>The plus-prograde handle is pulled 120 px for 50 frames: the Δv must be 50 x DragRate(120) / 60 (written out by hand), then Shift, plain and Ctrl clicks on the handles (read off the panel's text) bring it to
/// +500 m/s. The drawn planned orbit (read back out of the uploaded mesh) must have the apoapsis of the sim's own post-burn orbit (0.1 %) and the vis-viva hand value.</description></item>
/// <item><description>A second node is placed on the planned orbit; Next and Previous walk the selection; a right click on its dot opens the menu and Delete removes it.</description></item>
/// <item><description>M back to flight: stability assist, the Manoeuvre hold button, Space; wait until the navball's node marker is centred; warp up the ladder; Z at the burn start the bar shows; Ctrl while the bar shows less than 60 m/s; X when the node is flown. The final apoapsis and periapsis are recorded.</description></item>
/// </list>
/// </summary>
public sealed class ManoeuvreCheck
{
    public const double TargetPrograde = 500.0;
    public const double PullPixels = 120.0;
    public const int PullFrames = 50;
    public const double UtToleranceSeconds = 3.0;
    public const double PixelTolerance = 3.0;
    public const double GhostTolerance = 0.001;
    public const double AlignPixels = 2.0;
    public const double AlignSeconds = 1.0;
    /// <summary>The session removes a node once less than 0.1 m/s of it is left to fly (<c>BurnExecution.RemovalThresholdMetresPerSecond</c>); the throttle is cut when the node is gone, or at this much left if it is not.</summary>
    public const double CutRemaining = 0.05;
    public const double SlowRemaining = 60.0;
    public const double SlowThrottle = 0.15;
    public const double FinalTolerance = 0.01;
    private const double BurnTimeoutSeconds = 400.0;

    private enum Burn { None, Start, Align, Coast, Throttle, Settle, Done }

    private readonly DemoFreePlaySession _session;
    private readonly MapView _map;
    private readonly Hud _hud;
    private readonly FlightInput _input;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _events = new();

    private int _step;
    private double _nextAt = 0.5;
    private double _period, _utA, _utB, _utC, _utPre;
    private double _plannedApRadius, _plannedPeRadius, _plannedApAltitude, _plannedPeAltitude;
    private RailsVessel? _post;
    private int _dragFrames;
    private double _gainBefore;
    private int _clicks;
    private int _fineStage;
    private double _fineBefore;
    private int _clickWait;
    private Burn _burn = Burn.None;
    private double _burnT0, _alignedFor, _cutT, _burnStartUt, _plannedBurnStartUt;
    private double _maxWarp = 1.0;
    private double _minRemaining = double.MaxValue;
    private bool _holdPressed, _stagePressed, _throttleStarted, _cut, _orbitStepDone, _countdownChecked;
    private FlightKeyState _previous;
    private bool _done;
    private double? _timeToBurnAtStart;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    /// <summary>The warp rate the next step runs at.</summary>
    public double Rate => _input.Warp;

    public ManoeuvreCheck(DemoFreePlaySession session, MapView map, Hud hud, FlightInput input, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _session = session;
        _map = map;
        _hud = hud;
        _input = input;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
    }

    private Viewport Viewport => _map.GetViewport();
    private ManoeuvrePlan Plan => _session.ManoeuvrePlan;

    private void Fail(string what)
    {
        _failures.Add(what);
        Failed = true;
        _log("[Periapsis.Godot] manoeuvre check FAILED: " + what);
    }

    private void Event(string text, double t) => _events.Add($"t={t:F1} ut={_session.UniversalTime:F1}: {text}");

    // ---- synthetic input -----------------------------------------------------------------------------------------------------------

    private void Key(Key key)
    {
        Viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        Viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
    }

    private void Motion(Vector2 at, MouseButtonMask mask = 0) =>
        Viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = mask });

    /// <summary>One wheel notch with the pointer over <paramref name="at"/> (plan 413).</summary>
    private void Wheel(Vector2 at, bool up, bool alt = false)
    {
        Motion(at);
        Viewport.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = up ? MouseButton.WheelUp : MouseButton.WheelDown, Pressed = true, AltPressed = alt,
        });
        // A real wheel sends the release as well; without it the viewport keeps the mouse focus on the control under the last notch and every later click is routed to that control (the second node's click never reached the map).
        Viewport.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = up ? MouseButton.WheelUp : MouseButton.WheelDown, Pressed = false, AltPressed = alt,
        });
    }

    private void Button(Vector2 at, bool pressed, MouseButton button = MouseButton.Left, bool shift = false, bool ctrl = false)
    {
        var mask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right;
        Viewport.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed, ButtonMask = pressed ? mask : 0, ShiftPressed = shift, CtrlPressed = ctrl,
        });
    }

    private Vector2 _lastClick;

    private void Click(Vector2 at, MouseButton button = MouseButton.Left, bool shift = false, bool ctrl = false)
    {
        _lastClick = at;
        Motion(at);
        Button(at, true, button, shift, ctrl);
        Button(at, false, button, shift, ctrl);
    }

    private static Vector2 CentreOf(Control control) => control.GetGlobalRect().GetCenter();

    // ---- the orbit as the sim has it ------------------------------------------------------------------------------------------------

    private BodyRecord Home()
    {
        var id = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId;
        foreach (var b in _session.World.Bodies)
        {
            if (b.Id == id)
                return b;
        }
        throw new InvalidOperationException("no home body");
    }

    private RailsVessel Vessel() => _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;

    /// <summary>Screen position of a point given relative to the home body, as the map camera projects it now.</summary>
    private Vector2 ScreenOf(Vec3 relativeToHome)
    {
        var centre = _session.World.BodyPositions[Home().Id];
        return _map.Camera.UnprojectPosition(GodotFrames.Position(centre + relativeToHome - _map.Origin) * MapView.MapScale);
    }

    /// <summary>Where the vessel's orbit is at an absolute UT (the sim's own two-body state).</summary>
    private Vec3 OrbitPositionAt(double ut) => TwoBody.StateFromElements(Home().Mu, Vessel().Elements, ut).Position;

    private Vector2 NodeDot(int index) =>
        _map.Markers.Screen.TryGetValue(ManoeuvreEditor.NodeKey(index), out var at) ? at : new Vector2(float.NaN, float.NaN);

    private static double Dist(Vector2 a, Vector2 b) => a.DistanceTo(b);

    // ---- driving -------------------------------------------------------------------------------------------------------------------

    /// <summary>Does what is due at scenario time <paramref name="t"/>: the pushed events, then (in the burn) one frame of keys.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_done)
        {
            _input.Apply(default, Harness.FixedStepSeconds);
            return;
        }
        if (_burn != Burn.None)
        {
            DriveBurn(t);
            return;
        }
        _input.Apply(default, Harness.FixedStepSeconds);
        switch (_step)
        {
            case 0 when t >= 0.5 - 1e-9:
                Key(Godot.Key.M);
                // The whole 700 km circle in view; from above-ish so it is nearly a circle.
                // 3.0e6 m, not 2.2e6: the node panel opens over the left of the screen (x up to about 410 at 1600x900) and a drag over it never reaches the map, so the whole ring must lie to the right of it.
                // Plan 460: 5.0e6 m; at 3.0e6 the far side of the ring (the craft is at the screen centre, so the ring spreads one diameter to the left) reached
                // x = 365 on the harness window, under the panel (the retime drag never reached the map).
                _map.Camera.OrbitMetres = 5.0e6;
                _map.Camera.Yaw = 0.6;
                // Plan 416: a click on a body's disk opens the body menu, not the path menu, so no part of the ring may hide behind the planet: the orbit is 100 km above a 600 km body, which is only
                // clear of the disk seen nearly from above (at 0.9 the far half was behind it and the click landed on the body).
                _map.Camera.Pitch = 1.45;
                _step = 1;
                _nextAt = t + 0.5;
                break;
            case 1 when t >= _nextAt - 1e-9:
                CheckEndKey();
                ReadEmptyTitle();
                // Plan 435: PERIAPSIS_DV_DRAG_DIRECT=1 places the node through the session (no pointer) and measures the Δv-handle drag alone.
                if (System.Environment.GetEnvironmentVariable("PERIAPSIS_DV_DRAG_DIRECT") == "1")
                {
                    _period = TwoBody.Period(Home().Mu, Vessel().Elements.SemiMajorAxis);
                    if (!_session.TryAddManoeuvreNodeAtUt(_session.UniversalTime + _period / 4.0, out var why))
                        Fail("direct node: " + why);
                    _step = 60;
                    _nextAt = t + 1.0;
                    break;
                }
                StartPlacing(t);
                _step = 2;
                _nextAt = t + 0.2;
                break;
            case 3 when t >= _nextAt - 1e-9:
                // The click: the same point, projected by the camera as it is now.
                Click(ScreenOf(OrbitPositionAt(_utA)));
                _step = 45; // 41 and 42 are the node sweep's (plan 385); plan 384's path menu steps were numbered the same and ran inside the sweep
                _nextAt = t + 0.2;
                break;
            case 45 when t >= _nextAt - 1e-9:
                // Plan 384: the click opens the path menu; Add manoeuvre node places the node.
                ChoosePathMenuAdd(t, "pathMenuFirst", "manoeuvre-pathmenu.png");
                _step = 4;
                _nextAt = t + 0.2;
                break;
            case 47 when t >= _nextAt - 1e-9:
                _report["hoverBeforeSecondClick"] = Viewport.GuiGetHoveredControl()?.GetPath().ToString() ?? "none";
                _report["focusOwnerBeforeSecondClick"] = Viewport.GuiGetFocusOwner()?.GetPath().ToString() ?? "none";
                _report["guiDraggingBeforeSecondClick"] = Viewport.GuiIsDragging();
                _report["guiDisabledBeforeSecondClick"] = Viewport.GuiDisableInput;
                _report["mapActive"] = _map.Active;
                _report["childWindows"] = Viewport.GetWindow().GetChildren().OfType<Window>().Select(w => w.GetClass() + ":" + w.Name + ":" + (w.Visible ? "visible" : "hidden")).ToArray();
                _report["embedding"] = Viewport.IsEmbeddingSubwindows();
                _report["mousePosBefore"] = new[] { Viewport.GetMousePosition().X, Viewport.GetMousePosition().Y };
                _report["processModes"] = new[] { (int)_map.ProcessMode, (int)Viewport.GetWindow().ProcessMode, Viewport.GetWindow().Visible ? 1 : 0 };
                Click(_lastClick);
                _step = 46;
                _nextAt = t + 0.2;
                break;
            case 46 when t >= _nextAt - 1e-9:
                ChoosePathMenuAdd(t, "pathMenuSecond", null);
                _step = 20;
                break;
            case 5 when t >= _nextAt - 1e-9:
                StartRetime(t);
                break;
            case 6:
                if (_dragFrames >= 4)
                {
                    var at = ScreenOf(OrbitPositionAt(_utB));
                    _report["retimeDebug"] = new Dictionary<string, object?>
                    {
                        ["retimingBeforeRelease"] = _map.Editor.Retiming, ["dot"] = new[] { NodeDot(0).X, NodeDot(0).Y }, ["target"] = new[] { at.X, at.Y }, ["nodeUt"] = Plan.Nodes[0].UniversalTime,
                        ["retimeCalls"] = _map.Editor.RetimeCalls, ["retimeHits"] = _map.Editor.RetimeHits, ["selectedIndex"] = Plan.SelectedIndex,
                        ["pickPathIndices"] = _map.LastSet.PickPaths.Select(p => p.Index).ToArray(),
                    };
                    Button(at, false);
                    _step = 7;
                }
                break;
            case 8 when t >= _nextAt - 1e-9:
                StartCancelTest();
                break;
            case 10:
                // Right press while the node is being dragged: it goes back.
                Button(ScreenOf(OrbitPositionAt(_utC)), true, MouseButton.Right);
                Button(ScreenOf(OrbitPositionAt(_utC)), false, MouseButton.Right);
                Button(ScreenOf(OrbitPositionAt(_utC)), false);
                _step = 11;
                break;
            case 12 when t >= _nextAt - 1e-9:
                StartDeltaVDrag();
                break;
            case 13:
                if (_dragFrames >= PullFrames)
                {
                    var handle = _hud.Manoeuvre!.Handle(0, +1);
                    var at = CentreOf(handle) + new Vector2((float)PullPixels, 0f);
                    Button(at, false);
                    _step = 14;
                }
                break;
            case 15 when t >= _nextAt - 1e-9:
                DoClicks(t);
                break;
            case 19 when t >= _nextAt - 1e-9:
                PlaceSecondNode(t);
                break;
            case 21 when t >= _nextAt - 1e-9:
                Click(CentreOf(_hud.Manoeuvre!.NextButton));
                _step = 22;
                break;
            case 23:
                Click(CentreOf(_hud.Manoeuvre!.PreviousButton));
                _step = 24;
                break;
            case 25:
                // Right click on the second node's dot: the menu.
                Click(NodeDot(1), MouseButton.Right);
                _step = 26;
                break;
            case 27 when t >= _nextAt - 1e-9:
                // The menu has been open for 0.2 s: the frame on the screen shows it.
                _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-menu.png"));
                Click(CentreOf(_map.Menu.DeleteButton));
                _step = 28;
                break;
            case 29 when !_orbitStepDone:
            {
                // Plan 791: the node window's orbit buttons move the selected node by the period at the node, by numbers.
                var panel = _hud.Manoeuvre!;
                var before = Plan.SelectedNode!.Value.UniversalTime;
                var period = _session.ManoeuvreNodeOrbitPeriod() ?? double.NaN;
                panel.OrbitLaterButton.EmitSignal(BaseButton.SignalName.Pressed);
                var later = Plan.SelectedNode!.Value.UniversalTime;
                panel.OrbitEarlierButton.EmitSignal(BaseButton.SignalName.Pressed);
                var back = Plan.SelectedNode!.Value.UniversalTime;
                var canGoEarlier = _session.ManoeuvreNodeOrbitStepUt(-1) is not null;
                panel.OrbitEarlierButton.EmitSignal(BaseButton.SignalName.Pressed);
                var refused = Plan.SelectedNode!.Value.UniversalTime;
                _report["orbitStep"] = new Dictionary<string, object?>
                {
                    ["period"] = Math.Round(period, 3), ["utBefore"] = Math.Round(before, 3), ["utLater"] = Math.Round(later, 3), ["utBackAgain"] = Math.Round(back, 3),
                    ["earlierEnabledAtThatTime"] = canGoEarlier, ["utAfterRefusedEarlier"] = Math.Round(refused, 3),
                };
                if (!double.IsFinite(period) || Math.Abs(later - (before + period)) > 1e-6) Fail($"one orbit later is {later:F3}, node time {before:F3} plus period {period:F3} is {before + period:F3}");
                if (Math.Abs(back - before) > 1e-6) Fail($"one orbit earlier again is {back:F3}, not the {before:F3} it started at");
                if (canGoEarlier != (before - period >= _session.UniversalTime)) Fail("the earlier step's enabled state does not follow 'not before now'");
                if (!canGoEarlier && Math.Abs(refused - before) > 1e-6) Fail($"a refused earlier step moved the node to {refused:F3}");
                _orbitStepDone = true;
                _nextAt = t + 0.3;
                break;
            }
            case 29 when t >= _nextAt - 1e-9:
                if (_report["orbitStep"] is Dictionary<string, object?> stepReport)
                {
                    stepReport["laterButtonDisabledShown"] = _hud.Manoeuvre!.OrbitLaterButton.Disabled;
                    stepReport["earlierButtonDisabledShown"] = _hud.Manoeuvre.OrbitEarlierButton.Disabled;
                }
                _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-orbit-step.png"));
                Key(Godot.Key.M);
                _burn = Burn.Start;
                _burnT0 = t;
                Event("back to flight; the burn begins", t);
                _step = 30;
                break;
        }
    }

    /// <summary>Plan 385: with a body focused (as after a double click on a moon), End puts the map camera back on the active craft.</summary>
    private void CheckEndKey()
    {
        var orbit = _map.Camera.OrbitMetres;
        _map.FocusBody(Home().Id);
        var focusedBody = _map.FocusBodyId == Home().Id && _map.FocusVesselIndex < 0;
        Key(Godot.Key.End);
        var refocused = _map.FocusVesselIndex == DemoFreePlaySession.PrimaryVesselIndex && _map.FocusBodyId < 0;
        _report["endKey"] = new Dictionary<string, object?> { ["bodyFocusedFirst"] = focusedBody, ["craftFocusedAfterEnd"] = refocused };
        if (!focusedBody || !refocused)
            Fail("End did not return the map camera to the active craft");
        _map.Camera.OrbitMetres = orbit;
    }

    private void StartPlacing(double t)
    {
        _period = TwoBody.Period(Home().Mu, Vessel().Elements.SemiMajorAxis);
        var ut0 = _session.UniversalTime;
        _utA = ut0 + _period / 4.0;
        _utB = ut0 + _period / 2.0;
        _utC = ut0 + _period * 0.75;
        _report["orbit"] = new Dictionary<string, object?>
        {
            ["semiMajorAxisMetres"] = Vessel().Elements.SemiMajorAxis,
            ["periodSeconds"] = _period,
            ["ut0"] = ut0,
            ["utA"] = _utA,
            ["utB"] = _utB,
        };
        // Hover: the pointer goes to where the orbit is at T/4 ahead.
        Motion(ScreenOf(OrbitPositionAt(_utA)));
    }

    private void StartRetime(double t)
    {
        var dot = NodeDot(0);
        if (double.IsNaN(dot.X))
        {
            Fail("node 0 has no dot on the screen");
            _step = 99;
            _finish();
            return;
        }
        Button(dot, true);
        // Three motion events towards the point at T/2.
        var target = ScreenOf(OrbitPositionAt(_utB));
        for (var i = 1; i <= 3; i++)
            Motion(dot.Lerp(target, i / 3.0f), MouseButtonMask.Left);
        _dragFrames = 0;
        _step = 6;
    }

    private void StartCancelTest()
    {
        var dot = NodeDot(0);
        _utPre = Plan.Nodes[0].UniversalTime;
        Button(dot, true);
        var target = ScreenOf(OrbitPositionAt(_utC));
        for (var i = 1; i <= 3; i++)
            Motion(dot.Lerp(target, i / 3.0f), MouseButtonMask.Left);
        _step = 9;
    }

    // ---- plan 385: a long drag of the node along the orbit, frame by frame -------------------------------------------------------------

    public const int SweepFrames = 90;
    private double _sweepStartUt, _sweepEndUt;
    private int _sweepFrame, _sweepRebuildsBefore;
    private Vector2 _sweepTarget;
    private readonly List<double> _sweepErrors = new();
    private readonly List<double> _sweepFrameMs = new();
    private readonly List<int> _sweepRebuildFrames = new();
    private int _sweepLastRebuilds;

    private void StartSweep()
    {
        var dot = NodeDot(0);
        if (double.IsNaN(dot.X))
        {
            Fail("sweep: node 0 has no dot on the screen");
            _step = 12;
            return;
        }
        _sweepStartUt = Plan.Nodes[0].UniversalTime;
        // A burn that changes the orbit, so the planned orbit is not the one the node sits on (with no Δv a stale planned orbit would hide a lagging node).
        _session.SetManoeuvreNodeDeltaV(150.0, 0.0, 0.0);
        _sweepEndUt = _sweepStartUt + _period * 0.35;
        _sweepRebuildsBefore = _map.GhostRebuilds;
        _sweepLastRebuilds = _map.GhostRebuilds;
        Button(dot, true);
        // Past the click slop at once: the drag starts on the node's dot.
        Motion(dot + new Vector2(12f, 0f), MouseButtonMask.Left);
        _sweepFrame = 0;
        _sweepErrors.Clear();
        _sweepFrameMs.Clear();
        _sweepRebuildFrames.Clear();
        _step = 41;
        _sweepTarget = new Vector2(float.NaN, float.NaN);
    }

    private void StepSweep(double t)
    {
        // What the last pushed motion produced: the node's dot against the pointer (the dot is where the plan's node is drawn).
        if (!double.IsNaN(_sweepTarget.X))
        {
            _sweepErrors.Add(NodeDot(0).DistanceTo(_sweepTarget));
            _sweepFrameMs.Add(_map.LastUpdateMs.Total);
            _sweepRebuildFrames.Add(_map.GhostRebuilds - _sweepLastRebuilds);
            _sweepLastRebuilds = _map.GhostRebuilds;
        }
        if (_sweepFrame == SweepFrames / 2)
            _saveShot(System.IO.Path.Combine(_outDir, MapView.LegacyNodeDrag ? "node-drag-mid-old.png" : "node-drag-mid.png"));
        if (_sweepFrame >= SweepFrames)
        {
            Button(_sweepTarget, false);
            _step = 42;
            _nextAt = t + 0.1;
            return;
        }
        var ut = _sweepStartUt + (_sweepEndUt - _sweepStartUt) * (_sweepFrame + 1) / SweepFrames;
        _sweepTarget = ScreenOf(OrbitPositionAt(ut));
        Motion(_sweepTarget, MouseButtonMask.Left);
        _sweepFrame++;
    }

    // ---- plan 435: a Δv handle held down, frame by frame (the panel sets the Δv every frame) ----------------------------------------------

    private int _dvFrame, _dvRebuildsBefore, _dvLastRebuilds;
    private double _dvLastTicks;
    private readonly List<int> _dvRebuilds = new();
    private readonly List<double> _dvMapMs = new();
    private readonly List<double> _dvLinesMs = new();
    private readonly List<double> _dvBodiesMs = new();
    private readonly List<double> _dvNodesMs = new();
    private readonly List<double> _dvOverlayMs = new();
    private readonly List<double> _dvAidsMs = new();
    private readonly List<double> _dvWallMs = new();

    private void StartDvSweep()
    {
        _session.SetManoeuvreNodeDeltaV(0.0, 0.0, 0.0);
        _dvFrame = 0;
        _dvRebuilds.Clear();
        _dvMapMs.Clear();
        _dvLinesMs.Clear();
        _dvBodiesMs.Clear();
        _dvNodesMs.Clear();
        _dvOverlayMs.Clear();
        _dvAidsMs.Clear();
        _dvWallMs.Clear();
        _dvRebuildsBefore = _map.GhostRebuilds;
        _dvLastRebuilds = _map.GhostRebuilds;
        _dvLastTicks = Time.GetTicksUsec();
        _session.ManoeuvreDragActive = true; // what the panel sets while a handle is held
        _step = 51;
    }

    private void StepDvSweep()
    {
        // What the last frame did.
        if (_dvFrame > 0)
        {
            _dvRebuilds.Add(_map.GhostRebuilds - _dvLastRebuilds);
            _dvLastRebuilds = _map.GhostRebuilds;
            _dvMapMs.Add(_map.LastUpdateMs.Total);
            _dvLinesMs.Add(_map.LastUpdateMs.Sample);
            _dvBodiesMs.Add(_map.LastUpdateMs.Bodies);
            _dvNodesMs.Add(_map.LastUpdateMs.Lines);
            _dvOverlayMs.Add(_map.LastUpdateMs.Overlay);
            var now = Time.GetTicksUsec();
            _dvWallMs.Add((now - _dvLastTicks) / 1000.0);
            _dvLastTicks = now;
            var t0 = Time.GetTicksUsec();
            _ = _session.LandingAids;
            _dvAidsMs.Add((Time.GetTicksUsec() - t0) / 1000.0);
        }
        if (_dvFrame >= SweepFrames)
        {
            _session.ManoeuvreDragActive = false;
            _step = 52;
            return;
        }
        _dvFrame++;
        _session.SetManoeuvreNodeDeltaV(300.0 * _dvFrame / SweepFrames, 0.0, 0.0);
    }

    private void FinishDvSweep()
    {
        double Mean(List<double> v) { var s = 0.0; foreach (var x in v) s += x; return v.Count == 0 ? 0.0 : s / v.Count; }
        double P95(List<double> v) { var c = new List<double>(v); c.Sort(); return c.Count == 0 ? 0.0 : c[(int)(c.Count * 0.95)]; }
        // The rebuild's own cost, off the frame loop: the fold of the plan and the sampling, 48 and 200 samples a segment, mean of 30 runs after a warm-up.
        double ChainCost(int samples)
        {
            var world = _session.World;
            var vessel = Vessel();
            for (var k = 0; k < 4; k++)
                _ = Plan.GetChainedSegments(Plan.GetChainedStates(vessel, world.Bodies, world.BodyPositions, world.BodyVelocities)!, world.Bodies, world.BodyPositions, world.BodyVelocities, samples);
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var k = 0; k < 30; k++)
                _ = Plan.GetChainedSegments(Plan.GetChainedStates(vessel, world.Bodies, world.BodyPositions, world.BodyVelocities)!, world.Bodies, world.BodyPositions, world.BodyVelocities, samples);
            return (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / 30.0;
        }
        _report["dvDragChainCost"] = new Dictionary<string, object?> { ["samples48Ms"] = Math.Round(ChainCost(OrbitLines.DragSamplesPerSegment), 3), ["samples200Ms"] = Math.Round(ChainCost(OrbitLines.GhostSamplesPerSegment), 3) };
        // An escape burn (interplanetary chain: the SOI exit and the transfer arc) for the heavy end.
        _session.SetManoeuvreNodeDeltaV(1800.0, 0.0, 0.0);
        ((Dictionary<string, object?>)_report["dvDragChainCost"]!)["escape48Ms"] = Math.Round(ChainCost(OrbitLines.DragSamplesPerSegment), 3);
        ((Dictionary<string, object?>)_report["dvDragChainCost"]!)["escape200Ms"] = Math.Round(ChainCost(OrbitLines.GhostSamplesPerSegment), 3);
        _session.SetManoeuvreNodeDeltaV(0.0, 0.0, 0.0);
        _report["dvDragSweep"] = new Dictionary<string, object?>
        {
            ["frames"] = _dvRebuilds.Count,
            ["rebuildsDuringDrag"] = _map.GhostRebuilds - _dvRebuildsBefore,
            ["rebuildsPerFrame"] = _dvRebuilds,
            ["rebuildCostMs"] = Math.Round(_map.GhostCostMs, 3),
            ["samplesDuringDragEnd"] = _map.GhostSamples,
            ["mapUpdateMeanMs"] = Math.Round(Mean(_dvMapMs), 3),
            ["mapUpdateP95Ms"] = Math.Round(P95(_dvMapMs), 3),
            ["linesMeanMs"] = Math.Round(Mean(_dvLinesMs), 3),
            ["linesP95Ms"] = Math.Round(P95(_dvLinesMs), 3),
            ["bodiesMeanMs"] = Math.Round(Mean(_dvBodiesMs), 3),
            ["nodesMeanMs"] = Math.Round(Mean(_dvNodesMs), 3),
            ["overlayMeanMs"] = Math.Round(Mean(_dvOverlayMs), 3),
            ["overlayP95Ms"] = Math.Round(P95(_dvOverlayMs), 3),
            ["landingAidsMeanMs"] = Math.Round(Mean(_dvAidsMs), 3),
            ["landingAidsP95Ms"] = Math.Round(P95(_dvAidsMs), 3),
            ["wallFrameMeanMs"] = Math.Round(Mean(_dvWallMs), 3),
            ["wallFrameP95Ms"] = Math.Round(P95(_dvWallMs), 3),
            ["wallFrameMaxMs"] = Math.Round(MaxOf(_dvWallMs), 3),
        };
    }

    private static double MaxOf(List<double> v) { var m = 0.0; foreach (var x in v) m = Math.Max(m, x); return m; }

    private void FinishSweep()
    {
        // Released: let the map settle for the frames this step took, then the planned orbit must be the full-quality one.
        var errors = new List<double>(_sweepErrors);
        errors.Sort();
        var frameMs = new List<double>(_sweepFrameMs);
        frameMs.Sort();
        double Mean(List<double> v) { var s = 0.0; foreach (var x in v) s += x; return v.Count == 0 ? 0.0 : s / v.Count; }
        var rebuilds = _map.GhostRebuilds - _sweepRebuildsBefore;
        var section = new Dictionary<string, object?>
        {
            ["legacyCadence"] = MapView.LegacyNodeDrag,
            ["frames"] = _sweepErrors.Count,
            ["rebuildsDuringDrag"] = rebuilds,
            ["framesWithARebuild"] = _sweepRebuildFrames.FindAll(x => x > 0).Count,
            ["handleErrorMeanPx"] = Math.Round(Mean(errors), 2),
            ["handleErrorP95Px"] = errors.Count == 0 ? 0.0 : Math.Round(errors[(int)(errors.Count * 0.95)], 2),
            ["handleErrorMaxPx"] = errors.Count == 0 ? 0.0 : Math.Round(errors[^1], 2),
            ["mapUpdateMeanMs"] = Math.Round(Mean(frameMs), 3),
            ["mapUpdateP95Ms"] = frameMs.Count == 0 ? 0.0 : Math.Round(frameMs[(int)(frameMs.Count * 0.95)], 3),
            ["mapUpdateMaxMs"] = frameMs.Count == 0 ? 0.0 : Math.Round(frameMs[^1], 3),
            ["rebuildCostMs"] = Math.Round(_map.GhostCostMs, 3),
            ["samplesAfterRelease"] = _map.GhostSamples,
            ["retimingAfterRelease"] = _map.Editor.Retiming,
            ["handleErrorSeriesPx"] = _sweepErrors.ConvertAll(e => Math.Round(e, 1)),
            ["rebuildsPerFrame"] = _sweepRebuildFrames,
            ["retimeCalls"] = _map.Editor.RetimeCalls,
            ["retimeHits"] = _map.Editor.RetimeHits,
            ["lastRetimeUt"] = _map.Editor.LastRetimeUt,
            ["lastRetimePixels"] = _map.Editor.LastRetimePixels,
            ["nodeUtAfter"] = Plan.Nodes.Count > 0 ? Plan.Nodes[0].UniversalTime : double.NaN,
            ["sweepEndUt"] = _sweepEndUt,
        };
        _report["nodeDragSweep"] = section;
        // Back to the node the rest of the scenario expects.
        _session.SetManoeuvreNodeTime(_sweepStartUt);
        _session.SetManoeuvreNodeDeltaV(0.0, 0.0, 0.0);
        if (_map.Editor.Retiming)
            Fail("sweep: still retiming after the release");
        if (!MapView.LegacyNodeDrag)
        {
            if (_map.GhostSamples != OrbitLines.GhostSamplesPerSegment)
                Fail($"sweep: the planned orbit after the release has {_map.GhostSamples} samples a segment, not the full {OrbitLines.GhostSamplesPerSegment}");
            if (_sweepErrors.Count > 0 && errors[(int)(errors.Count * 0.95)] > UiTheme.Px(6.0f))
                Fail($"sweep: the node's dot lagged the pointer by {errors[(int)(errors.Count * 0.95)]:F1} px (95th percentile)");
        }
    }

    private void StartDeltaVDrag()
    {
        var handle = _hud.Manoeuvre!.Handle(0, +1);
        var at = CentreOf(handle);
        _gainBefore = Plan.Nodes[0].DeltaVPrograde;
        Button(at, true);
        Motion(at + new Vector2((float)PullPixels, 0f), MouseButtonMask.Left);
        _dragFrames = 0;
        _step = 13;
    }

    /// <summary>One click on a handle every few frames, read off the panel's text, until the Δv is within 0.3 m/s of the target.</summary>
    private void DoClicks(double t)
    {
        if (_clickWait-- > 0)
            return;
        var panel = _hud.Manoeuvre!;
        if (!double.TryParse(panel.ValueText(0), NumberStyles.Float, CultureInfo.InvariantCulture, out var shown))
        {
            Fail("the prograde readout '" + panel.ValueText(0) + "' is not a number");
            _step = 16;
            return;
        }
        var error = TargetPrograde - shown;
        if ((Math.Abs(error) <= 0.3 || _clicks > 60 || _fineStage > 0) && _fineStage < 5)
        {
            // Plan 413: wheel steps over the handles (0.1, Alt 1.0, 0.1 down) and a typed value, read back one frame later.
            if (_fineStage == 0)
            {
                _fineBefore = Plan.Nodes[0].DeltaVPrograde;
                Wheel(CentreOf(panel.Handle(0, +1)), true);
                _fineStage = 1;
                _clickWait = 3;
                return;
            }
            // Plan 413 as built: 0.1 m/s a notch, Alt times ten (Shift and Ctrl are the throttle keys); the step is the same over either handle of the axis. One notch a stage, read back each time.
            if (_fineStage is 1 or 2)
            {
                var so_far = Plan.Nodes[0].DeltaVPrograde - _fineBefore;
                _report["wheelDebugStage" + _fineStage] = new Dictionary<string, object?> { ["panelDragging"] = panel.IsDragging, ["plusDragging"] = panel.Handle(0, +1).Dragging, ["plusPull"] = panel.Handle(0, +1).Pull, ["change"] = so_far };
                var expectedSoFar = _fineStage == 1 ? 0.1 : 1.1;
                if (Math.Abs(so_far - expectedSoFar) > 1e-9) Fail($"after the wheel notch of stage {_fineStage} the prograde Δv changed by {so_far:F6}, expected {expectedSoFar}");
                if (_fineStage == 1)
                    Wheel(CentreOf(panel.Handle(0, -1)), true, alt: true);
                else
                    Wheel(CentreOf(panel.Handle(0, +1)), false);
                _fineStage++;
                _clickWait = 3;
                return;
            }
            var scrolled = Plan.Nodes[0].DeltaVPrograde - _fineBefore;
            if (Math.Abs(scrolled - 1.0) > 1e-9) Fail($"three wheel notches (0.1, Alt 1.0, -0.1) changed the prograde Δv by {scrolled:F6}, expected 1.0");
            var typedOk = panel.SubmitTyped(0, "500");
            var typed = Plan.Nodes[0].DeltaVPrograde;
            var refused = !panel.SubmitTyped(0, "abc") && Plan.Nodes[0].DeltaVPrograde == typed;
            if (!typedOk || typed != 500.0) Fail($"typing 500 left the prograde Δv at {typed}");
            if (!refused) Fail("typing text that is not a number changed the Δv");
            _report["fineInput"] = new Dictionary<string, object?> { ["wheelChange"] = scrolled, ["wheelExpected"] = 1.0, ["typed"] = typed, ["textRefused"] = refused };
            _fineStage = 5;
            return;
        }
        if (Math.Abs(error) <= 0.3 || _clicks > 60)
        {
            _report["dvClicks"] = new Dictionary<string, object?> { ["clicks"] = _clicks, ["finalReadout"] = shown, ["target"] = TargetPrograde };
            _step = 16;
            _nextAt = t + 0.8;
            return;
        }
        var sign = error > 0 ? +1 : -1;
        var magnitude = Math.Abs(error);
        var shift = magnitude >= 100.0;
        var ctrl = !shift && magnitude < 5.0;
        Click(CentreOf(panel.Handle(0, sign)), shift: shift, ctrl: ctrl);
        _clicks++;
        _clickWait = 3;
    }

    private void PlaceSecondNode(double t)
    {
        // On the planned orbit, at its far side: where the post-burn orbit is half its period after the node.
        var post = _post!.Elements;
        var periodPost = TwoBody.Period(Home().Mu, post.SemiMajorAxis);
        // Not exactly at the far side: that is the apoapsis, whose marker sits there and takes the click (plans 384 and 416). Seven tenths of the period past the node is on the line, clear of it, and on the upper right of the screen: a click over the navball's area (where three tenths lands at 1600x900) never reaches the map.
        _utC = _utB + periodPost * 0.7;
        var position = TwoBody.StateFromElements(Home().Mu, post, _utC).Position;
        _report["secondClickAt"] = new[] { ScreenOf(position).X, ScreenOf(position).Y };
        _map.Editor.PathClicked += (ut, at, _, _) => Event($"path clicked at {ut:F1} ({at.X:F0},{at.Y:F0})", _nextAt);
        _map.Editor.MarkerClicked += at => Event($"marker clicked ({at.X:F0},{at.Y:F0})", _nextAt);
        _report["secondPreClick"] = new Dictionary<string, object?> { ["onOwnPathPx"] = _map.Editor.TryFindOnLines(ScreenOf(position), -1, out _, out _, out var px0) ? px0 : -1.0, ["pickTarget"] = _map.PickTarget(ScreenOf(position))?.ToString() };
        // The pointer arrives a frame before the click, as a hand does (the first node's click had the preview's motion before it).
        _lastClick = ScreenOf(position);
        Motion(_lastClick);
        _step = 47;
        _nextAt = t + 0.1;
    }

    /// <summary>Plan 384: the path menu must be open for the click on the orbit line (Warp here and Add manoeuvre node, the add button enabled); presses Add manoeuvre node.</summary>
    private void ChoosePathMenuAdd(double t, string key, string? shot)
    {
        var menu = _map.PathMenu;
        var section = new Dictionary<string, object?>
        {
            ["visible"] = menu.Visible, ["menuUt"] = menu.Ut, ["nodesBefore"] = Plan.Count,
            ["warpEnabled"] = !menu.WarpButton.Disabled, ["warpText"] = menu.WarpButton.Text, ["addText"] = menu.AddNodeButton.Text,
        };
        _report[key] = section;
        if (!menu.Visible)
        {
            Fail("the path menu did not open on a click on the orbit line (control under the pointer: " + (Viewport.GuiGetHoveredControl()?.GetPath().ToString() ?? "none") + "; target menu visible " + _map.TargetPopup.Visible
                + "; body menu or pick: " + (_map.PickTarget(_lastClick)?.ToString() ?? "none") + "; on own path " + _map.Editor.TryFindOnLines(_lastClick, -1, out _, out _, out var px) + " at " + px.ToString("F1") + " px)");
            _done = true;
            _finish();
            return;
        }
        if (menu.WarpButton.Disabled) Fail("Warp here is disabled for a point a quarter orbit ahead");
        if (Plan.Count != (key == "pathMenuFirst" ? 0 : 1)) Fail("a click on the line placed a node without the menu");
        if (shot is not null)
            _saveShot(System.IO.Path.Combine(_outDir, shot));
        Click(CentreOf(menu.AddNodeButton));
    }

    // ---- reading -------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads what is due at scenario time <paramref name="t"/> after the step, the HUD refresh and the map update.</summary>
    public void Sample(double t)
    {
        if (_done)
            return;
        if (_burn != Burn.None)
        {
            SampleBurn(t);
            return;
        }
        switch (_step)
        {
            case 2 when t >= _nextAt - 1e-9:
                ReadPreview();
                _step = 3;
                _nextAt = t + 0.1;
                break;
            case 4 when t >= _nextAt - 1e-9:
                ReadPlaced();
                _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-node.png"));
                _step = 5;
                _nextAt = t + 0.4;
                break;
            case 6:
                _dragFrames++;
                break;
            case 7:
                ReadRetime();
                _step = 8;
                _nextAt = t + 0.1;
                break;
            case 9:
                ReadRetimeDuringCancel();
                _step = 10;
                break;
            case 11:
                ReadCancelled();
                _step = 40;
                break;
            case 40:
                StartSweep();
                break;
            case 41:
                StepSweep(t);
                break;
            case 42:
                FinishSweep();
                // Plan 435: the Δv-handle drag (the owner's case) follows the time sweep.
                _step = 50;
                break;
            case 60 when t >= _nextAt - 1e-9:
                _step = 50;
                break;
            case 50:
                StartDvSweep();
                break;
            case 51:
                StepDvSweep();
                break;
            case 52:
                FinishDvSweep();
                // PERIAPSIS_NODE_DRAG_ONLY=1 ends the scenario here (the drag numbers without the burn that follows).
                if (System.Environment.GetEnvironmentVariable("PERIAPSIS_NODE_DRAG_ONLY") == "1")
                {
                    _done = true;
                    _finish();
                    return;
                }
                _step = 12;
                _nextAt = t + 0.2;
                break;
            case 13:
                _dragFrames++;
                break;
            case 14:
                ReadDeltaVDrag();
                _step = 15;
                _clickWait = 5;
                _nextAt = t;
                break;
            case 16 when t >= _nextAt - 1e-9:
                ReadGhost();
                _map.Camera.OrbitMetres = 7.0e6;
                _nextAt = t + 0.4;
                _step = 17;
                break;
            case 17 when t >= _nextAt - 1e-9:
                _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-ghost.png"));
                _step = 19;
                _nextAt = t + 0.1;
                break;
            case 20:
                ReadSecondNode();
                _step = 21;
                _nextAt = t + 0.1;
                break;
            case 22:
                ReadNav("next", expected: "Node 1/2");
                _step = 23;
                break;
            case 24:
                ReadNav("previous", expected: "Node 2/2");
                _step = 25;
                break;
            case 26:
                ReadMenu();
                _step = 27;
                _nextAt = t + 0.2;
                break;
            case 28:
                ReadDelete();
                _step = 29;
                break;
        }
    }

    private void ReadPreview()
    {
        var expected = ScreenOf(OrbitPositionAt(_utA));
        var section = new Dictionary<string, object?> { ["expectedScreen"] = new[] { expected.X, expected.Y }, ["expectedUt"] = _utA };
        if (_map.Editor.PreviewScreen is { } at)
        {
            var d = Dist(at, expected);
            section["previewScreen"] = new[] { at.X, at.Y };
            section["distancePixels"] = d;
            section["previewUt"] = _map.Editor.PreviewUt;
            if (d > PixelTolerance) Fail($"preview dot {d:F1} px from the point");
            if (_map.Editor.PreviewUt is { } ut && Math.Abs(ut - _utA) > UtToleranceSeconds) Fail($"preview time {ut:F1} vs {_utA:F1}");
        }
        else
        {
            Fail("no preview dot with the pointer on the orbit line");
        }
        _report["preview"] = section;
    }

    private void ReadPlaced()
    {
        var section = new Dictionary<string, object?> { ["nodeCount"] = Plan.Count, ["expectedUt"] = _utA };
        if (Plan.Count != 1)
        {
            Fail($"{Plan.Count} nodes after the click, expected 1");
            _report["placed"] = section;
            return;
        }
        var node = Plan.Nodes[0];
        var dot = NodeDot(0);
        var expected = ScreenOf(OrbitPositionAt(_utA));
        section["utSeconds"] = node.UniversalTime;
        section["utErrorSeconds"] = node.UniversalTime - _utA;
        section["selectedIndex"] = Plan.SelectedIndex;
        section["panelOpen"] = _hud.ManoeuvreOpen;
        section["dotDistancePixels"] = Dist(dot, expected);
        section["deltaV"] = new[] { node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial };
        section["markerCountInSet"] = _map.LastSet.NodeMarkers.Count;
        if (Math.Abs(node.UniversalTime - _utA) > UtToleranceSeconds) Fail($"placed node at {node.UniversalTime:F1}, expected {_utA:F1}");
        if (!_hud.ManoeuvreOpen) Fail("the panel did not open for the placed node");
        if (Dist(dot, expected) > PixelTolerance) Fail($"the node dot is {Dist(dot, expected):F1} px from the point");
        if (Plan.SelectedIndex != 0) Fail("the placed node is not selected");
        _report["placed"] = section;
    }

    private void ReadRetime()
    {
        var node = Plan.Nodes[0];
        var section = new Dictionary<string, object?>
        {
            ["expectedUt"] = _utB, ["utSeconds"] = node.UniversalTime, ["utErrorSeconds"] = node.UniversalTime - _utB, ["retimingAfterRelease"] = _map.Editor.Retiming,
        };
        if (Math.Abs(node.UniversalTime - _utB) > UtToleranceSeconds) Fail($"retimed node at {node.UniversalTime:F1}, expected {_utB:F1}");
        if (_map.Editor.Retiming) Fail("still retiming after the release");
        _report["retime"] = section;
        if (Failed)
        {
            // Every later step builds on the retimed node: stop here rather than loop through them.
            _done = true;
            _finish();
        }
    }

    private void ReadRetimeDuringCancel()
    {
        var node = Plan.Nodes[0];
        var section = new Dictionary<string, object?> { ["utBefore"] = _utPre, ["utDuringDrag"] = node.UniversalTime, ["expectedDuringDrag"] = _utC, ["retiming"] = _map.Editor.Retiming };
        if (Math.Abs(node.UniversalTime - _utC) > UtToleranceSeconds) Fail($"node dragged to {node.UniversalTime:F1}, expected {_utC:F1}");
        if (!_map.Editor.Retiming) Fail("the drag from the node's dot did not retime");
        _report["retimeCancel"] = section;
    }

    private void ReadCancelled()
    {
        var node = Plan.Nodes[0];
        var section = (Dictionary<string, object?>)_report["retimeCancel"]!;
        section["utAfterRightPress"] = node.UniversalTime;
        section["retimingAfter"] = _map.Editor.Retiming;
        if (Math.Abs(node.UniversalTime - _utPre) > 1e-6) Fail($"after the cancel the node is at {node.UniversalTime:F3}, it was at {_utPre:F3}");
        if (_map.Editor.Retiming) Fail("still retiming after the right press");
        _utB = node.UniversalTime;
    }

    private void ReadDeltaVDrag()
    {
        var gained = Plan.Nodes[0].DeltaVPrograde - _gainBefore;
        // By hand (plan 413, cubic law): 120 px of pull is 600 * (120/150)^3 = 307.2 m/s per second; PullFrames frames of one harness step
        // (plan 1507: 1/high-rate seconds since plan 1485, not 1/60; the game integrates by the frame time it is given).
        var expected = PullFrames * 307.2 * Harness.FixedStepSeconds;
        var section = new Dictionary<string, object?>
        {
            ["pullPixels"] = PullPixels, ["frames"] = PullFrames, ["ratePerSecondByHand"] = 307.2, ["gained"] = gained, ["expected"] = expected,
            ["readout"] = _hud.Manoeuvre!.ValueText(0),
        };
        if (Math.Abs(gained - expected) > 1e-6 * Math.Max(1.0, expected)) Fail($"dragged Δv {gained:F6} vs {expected:F6}");
        _report["dvDrag"] = section;
    }

    private void ReadGhost()
    {
        var node = Plan.Nodes[0];
        var home = Home();
        var vessel = Vessel();
        var world = _session.World;
        // The sim's own post-burn orbit: propagate to the node and apply the burn (not the sampler's route).
        _post = RailsPropagator.PreviewManoeuvre(vessel, world.Bodies, world.BodyPositions, node, 10.0, world.BodyVelocities);
        var el = _post.Elements;
        _plannedApRadius = el.SemiMajorAxis * (1 + el.Eccentricity);
        _plannedPeRadius = el.SemiMajorAxis * (1 - el.Eccentricity);
        var radius = home.EquatorialRadius ?? 0.0;
        _plannedApAltitude = _plannedApRadius - radius;
        _plannedPeAltitude = _plannedPeRadius - radius;
        // By hand (vis-viva): v = sqrt(mu / r), v' = v + dv, a' = 1 / (2/r - v'^2/mu), apoapsis 2a' - r.
        var r = vessel.Elements.SemiMajorAxis;
        var v = Math.Sqrt(home.Mu / r) + node.DeltaVPrograde;
        var a = 1.0 / (2.0 / r - v * v / home.Mu);
        var handApRadius = 2.0 * a - r;

        var section = new Dictionary<string, object?>
        {
            ["nodeDeltaV"] = new[] { node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial },
            ["nodeUt"] = node.UniversalTime,
            ["simPlannedApoapsisRadius"] = _plannedApRadius,
            ["simPlannedPeriapsisRadius"] = _plannedPeRadius,
            ["visVivaApoapsisRadius"] = handApRadius,
            ["tolerance"] = GhostTolerance,
        };
        if (!_map.LineNodes.TryReadCentreLine(OrbitLineKind.GhostCurrent, 0, out var points, out var attractor, out var closed))
        {
            Fail("the planned orbit is not drawn");
            _report["ghost"] = section;
            return;
        }
        var centre = GodotFrames.Position(world.BodyPositions[attractor] - _map.Origin);
        double max = 0, min = double.MaxValue;
        foreach (var p in points)
        {
            var d = (p / MapView.MapScale - centre).Length();
            max = Math.Max(max, d);
            min = Math.Min(min, d);
        }
        section["drawnPoints"] = points.Length;
        section["drawnClosed"] = closed;
        section["drawnApoapsisRadius"] = max;
        section["drawnPeriapsisRadius"] = min;
        section["apoapsisRelativeError"] = Math.Abs(max - _plannedApRadius) / _plannedApRadius;
        section["periapsisRelativeError"] = Math.Abs(min - _plannedPeRadius) / _plannedPeRadius;
        section["apoapsisVsVisViva"] = Math.Abs(max - handApRadius) / handApRadius;
        if (Math.Abs(max - _plannedApRadius) / _plannedApRadius > GhostTolerance) Fail($"drawn planned apoapsis {max:F1} vs the sim's {_plannedApRadius:F1}");
        if (Math.Abs(min - _plannedPeRadius) / _plannedPeRadius > GhostTolerance) Fail($"drawn planned periapsis {min:F1} vs the sim's {_plannedPeRadius:F1}");
        if (Math.Abs(max - handApRadius) / handApRadius > 2 * GhostTolerance) Fail($"drawn planned apoapsis {max:F1} vs vis-viva {handApRadius:F1}");
        var marker = _map.LastSet.NodeMarkers.Count > 0 ? _map.LastSet.NodeMarkers[0] : default;
        section["burnArrowDrawn"] = _map.Arrows.Arrows.Count;
        section["markerBurnDirection"] = marker.BurnDirection is { } d2 ? new[] { d2.X, d2.Y, d2.Z } : null;
        if (_map.Arrows.Arrows.Count < 1) Fail("no burn arrow is drawn for the node");
        ReadPlannedApsides(section, centre, world.BodyPositions[attractor] - _map.Origin);
        _report["ghost"] = section;
    }

    /// <summary>
    /// Plan 331: the planned orbit has its own periapsis and apoapsis markers. Their radius from the attractor against the sim's own post-burn elements (0.1 %), their label texts
    /// against the text written out by hand from those radii, and (when on screen) the labels the map shows.
    /// </summary>
    private void ReadPlannedApsides(Dictionary<string, object?> section, Vector3 centreDisplay, Vec3 attractorFromOrigin)
    {
        var radius = Home().EquatorialRadius ?? 0.0;
        var markers = new Dictionary<string, object?>();
        foreach (var kind in new[] { OrbitMarkerKind.Periapsis, OrbitMarkerKind.Apoapsis })
        {
            var isAp = kind == OrbitMarkerKind.Apoapsis;
            var expectedRadius = isAp ? _plannedApRadius : _plannedPeRadius;
            var found = false;
            foreach (var marker in _map.LastSet.PlannedMarkers)
            {
                if (marker.Kind != kind || marker.NodeIndex != 0)
                    continue;
                found = true;
                var drawn = (marker.Position - attractorFromOrigin).Magnitude;
                var error = Math.Abs(drawn - expectedRadius) / expectedRadius;
                // By hand: the altitude in kilometres with one decimal and thousands separators, "Ap 1,057.3 km".
                var expectedText = (isAp ? "Ap " : "Pe ") + ((expectedRadius - radius) / 1000.0).ToString("N1", CultureInfo.InvariantCulture) + " km";
                var key = MapView.PlannedKey(marker);
                _map.Markers.Texts.TryGetValue(key, out var shown);
                markers[isAp ? "ap0" : "pe0"] = new Dictionary<string, object?>
                {
                    ["radius"] = Math.Round(drawn, 3), ["expectedRadius"] = Math.Round(expectedRadius, 3), ["relativeError"] = error,
                    ["label"] = marker.Label, ["expectedText"] = expectedText, ["shownText"] = shown, ["onScreen"] = shown is not null,
                };
                if (error > GhostTolerance) Fail($"planned {(isAp ? "apoapsis" : "periapsis")} marker radius {drawn:F1} vs the sim's {expectedRadius:F1}");
                if (marker.Label != expectedText) Fail($"planned marker label '{marker.Label}' vs '{expectedText}'");
                if (shown is not null && shown != expectedText) Fail($"planned marker shown '{shown}' vs '{expectedText}'");
            }
            if (!found)
                Fail($"no planned {(isAp ? "apoapsis" : "periapsis")} marker for node 0");
        }
        section["plannedMarkers"] = markers;
    }

    private void ReadSecondNode()
    {
        var section = new Dictionary<string, object?> { ["nodeCount"] = Plan.Count, ["expectedUt"] = _utC };
        if (Plan.Count != 2)
        {
            Fail($"{Plan.Count} nodes after the second click, expected 2");
        }
        else
        {
            var ut = Plan.Nodes[1].UniversalTime;
            section["utSeconds"] = ut;
            section["utErrorSeconds"] = ut - _utC;
            section["selectedIndex"] = Plan.SelectedIndex;
            if (Math.Abs(ut - _utC) > 20.0) Fail($"second node at {ut:F1}, expected {_utC:F1} (20 s)");
        }
        _report["secondNode"] = section;
    }

    /// <summary>Plan 1654: with no node the panel's title is "Nodes", never the counter's raw markers.</summary>
    private void ReadEmptyTitle()
    {
        var shown = _hud.Manoeuvre?.TitleText;
        var expected = Periapsis.Sim.Presentation.ManoeuvreEditing.TitleText(-1, 0);
        _report["emptyTitle"] = new Dictionary<string, object?> { ["nodeCount"] = Plan.Count, ["shown"] = shown, ["expected"] = expected };
        if (expected != "Nodes") Fail($"the empty title reads '{expected}', expected 'Nodes'");
        if (Plan.Count == 0 && shown is not null && shown != expected) Fail($"the empty panel's title is '{shown}', expected '{expected}'");
    }

    private void ReadNav(string which, string expected)
    {
        var title = _hud.Manoeuvre!.TitleText;
        var section = _report.TryGetValue("navigation", out var existing) ? (Dictionary<string, object?>)existing! : new Dictionary<string, object?>();
        section[which] = title;
        if (title != expected) Fail($"after {which} the title is '{title}', expected '{expected}'");
        _report["navigation"] = section;
    }

    private void ReadMenu()
    {
        var section = new Dictionary<string, object?> { ["menuVisible"] = _map.Menu.Visible, ["selectedIndex"] = Plan.SelectedIndex, ["nodeCount"] = Plan.Count };
        if (!_map.Menu.Visible) Fail("the context menu did not open on a right click on the node's dot");
        if (Plan.SelectedIndex != 1) Fail("the right click did not select the node");
        _report["menu"] = section;
    }

    private void ReadDelete()
    {
        var section = (Dictionary<string, object?>)_report["menu"]!;
        section["nodeCountAfterDelete"] = Plan.Count;
        section["menuVisibleAfter"] = _map.Menu.Visible;
        section["remainingNodeUt"] = Plan.Count > 0 ? Plan.Nodes[0].UniversalTime : null;
        if (Plan.Count != 1) Fail($"{Plan.Count} nodes after Delete, expected 1");
        if (_map.Menu.Visible) Fail("the menu is still open after Delete");
        if (Plan.Count > 0 && Math.Abs(Plan.Nodes[0].DeltaVPrograde - TargetPrograde) > 0.5) Fail("Delete removed the wrong node");
    }

    // ---- the burn ------------------------------------------------------------------------------------------------------------------

    private double? MarkerOffset() => _hud.Navball?.MarkerOffsetPixels(NavballSymbols.Symbol.Manoeuvre) is { } o ? o.Length() : null;

    /// <summary>One frame of keys for the burn, from what the HUD and the navball show.</summary>
    private void DriveBurn(double t)
    {
        var keys = new FlightKeyState();
        if (_session.BuildFlightHudSnapshot() is not { } hud)
        {
            _input.Apply(keys, Harness.FixedStepSeconds);
            return;
        }
        if (t - _burnT0 > BurnTimeoutSeconds && _burn != Burn.Done)
        {
            Fail("the burn did not finish within " + BurnTimeoutSeconds + " s");
            _burn = Burn.Done;
        }
        switch (_burn)
        {
            case Burn.Start:
                // The player's first moves: assist on, the Manoeuvre hold button, Space for the engines.
                if (!hud.StabilityAssistEnabled)
                    keys.ToggleStabilityAssist = true;
                if (!_holdPressed)
                {
                    _hud.Readouts!.HoldButton(StabilityHoldMode.Manoeuvre).EmitSignal(BaseButton.SignalName.Pressed);
                    _holdPressed = true;
                }
                else if (!_stagePressed)
                {
                    keys.Stage = true;
                    _stagePressed = true;
                    _burn = Burn.Align;
                    _alignedFor = 0;
                    Event("assist on, Manoeuvre hold, stage " + _session.CurrentStage + " lit", t);
                }
                break;
            case Burn.Align:
            {
                var offset = MarkerOffset();
                _alignedFor = offset is { } o && o <= AlignPixels ? _alignedFor + Harness.FixedStepSeconds : 0;
                if (_alignedFor >= AlignSeconds)
                {
                    _burn = Burn.Coast;
                    Event($"node marker centred (offset {offset:F2} px)", t);
                    _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-hold.png"));
                    _timeToBurnAtStart = hud.BurnCountdownSeconds;
                    _plannedBurnStartUt = _session.UniversalTime + (hud.BurnCountdownSeconds ?? 0.0);
                }
                break;
            }
            case Burn.Coast:
            {
                var countdown = hud.BurnCountdownSeconds ?? 0.0;
                SteerWarp(WarpTarget(countdown), ref keys);
                var aligned = MarkerOffset() is { } o && o <= AlignPixels * 2;
                if (countdown <= 0.0 && aligned)
                {
                    keys.WarpReset = true;
                    keys.ThrottleMax = true;
                    _throttleStarted = true;
                    _burnStartUt = _session.UniversalTime;
                    _burn = Burn.Throttle;
                    Event($"throttle up; countdown {countdown:F2} s, burn text '{string.Join(" | ", _hud.Burn!.LineTexts)}'", t);
                }
                else if (countdown > 0.0 && !_countdownChecked && _hud.Burn is { Visible: true } readout && readout.LineTexts.Count > 0)
                {
                    _countdownChecked = true;
                    CheckCountdownText(hud, readout);
                }
                break;
            }
            case Burn.Throttle:
            {
                var remaining = hud.BurnRemainingDeltaV ?? hud.ManoeuvreNodeRemainingDeltaV;
                if (remaining is { } r)
                    _minRemaining = Math.Min(_minRemaining, r);
                if (hud.ManoeuvreNodeCount == 0 || (remaining is { } rem && rem <= CutRemaining))
                {
                    keys.ThrottleCut = true;
                    _cut = true;
                    _cutT = t;
                    _burn = Burn.Settle;
                    Event($"throttle cut; node flown (remaining {remaining?.ToString("F2", CultureInfo.InvariantCulture) ?? "node gone"} m/s, nodes {hud.ManoeuvreNodeCount})", t);
                }
                else if (remaining is { } slow && slow <= SlowRemaining && hud.Throttle > SlowThrottle)
                {
                    keys.ThrottleDown = true;
                }
                break;
            }
            case Burn.Settle:
                if (t - _cutT >= 1.0)
                    ReadFinal(hud, t);
                break;
        }
        _maxWarp = Math.Max(_maxWarp, _input.Warp);
        _previous = keys;
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    // Plan 321: the navball's burn-timer arc against the fraction the shared BurnInfo rule gives for the same snapshot, through the approach and the burn.
    private double _nextArcAt;
    private int _arcSamples, _arcBurningSamples, _arcApproachFilling;
    private double _arcMaxError, _arcMin = 1.0, _arcMax;
    private bool _arcShotFilling, _arcShotBurning;
    private readonly List<double[]> _arcTrace = new();

    private void SampleArc(double t)
    {
        _nextArcAt = t + 0.25;
        if (_session.BuildFlightHudSnapshot() is not { } hud || hud.ManoeuvreNodeRemainingDeltaV is null)
            return;
        var burning = hud.BurnActive && hud.BurnRemainingDeltaV.HasValue && hud.BurnOriginalDeltaV is > 0.0;
        var expected = BurnInfo.TimerArcFraction(burning, hud.BurnCountdownSeconds, hud.BurnRemainingDeltaV, hud.BurnOriginalDeltaV);
        var shown = _hud.Navball?.BurnArcFraction;
        if (shown is not { } value)
        {
            Fail("the burn arc is hidden while a node is selected");
            return;
        }
        _arcSamples++;
        if (burning)
            _arcBurningSamples++;
        else if (value > 0.0 && value < 1.0)
            _arcApproachFilling++;
        if (!_arcShotFilling && !burning && value is > 0.4 and < 0.6)
        {
            _arcShotFilling = true;
            _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-arc-filling.png"));
        }
        if (!_arcShotBurning && burning && value is > 0.4 and < 0.6)
        {
            _arcShotBurning = true;
            _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-arc-burning.png"));
        }
        _arcMaxError = Math.Max(_arcMaxError, Math.Abs(value - expected));
        _arcMin = Math.Min(_arcMin, value);
        _arcMax = Math.Max(_arcMax, value);
        if (Math.Abs(value - expected) > 1e-6)
            Fail($"the burn arc shows {value:F4}, the shared rule gives {expected:F4} (countdown {hud.BurnCountdownSeconds?.ToString("F1", CultureInfo.InvariantCulture) ?? "none"}, burning {burning})");
        if (_arcTrace.Count < 400 && _arcSamples % 4 == 1)
            _arcTrace.Add(new[] { Math.Round(t, 2), Math.Round(hud.BurnCountdownSeconds ?? -1.0, 2), Math.Round(hud.BurnRemainingDeltaV ?? -1.0, 2), Math.Round(value, 4), burning ? 1 : 0 });
    }

    private void SampleBurn(double t)
    {
        if (_burn is Burn.Align or Burn.Coast or Burn.Throttle && t >= _nextArcAt - 1e-9)
            SampleArc(t);
        if (_burn == Burn.Done && !_done && t >= _nextAt - 1e-9)
        {
            var hidden = _hud.Navball?.BurnArcFraction is null;
            if (!hidden)
                Fail("the burn arc is still shown after the node was flown");
            if (_arcSamples < 10 || _arcBurningSamples < 3 || _arcApproachFilling < 3)
                Fail($"too few arc samples (all {_arcSamples}, burning {_arcBurningSamples}, filling {_arcApproachFilling})");
            _report["burnArc"] = new Dictionary<string, object?>
            {
                ["samples"] = _arcSamples, ["burningSamples"] = _arcBurningSamples, ["fillingSamples"] = _arcApproachFilling,
                ["maxAbsErrorAgainstSharedRule"] = _arcMaxError, ["minShown"] = _arcMin, ["maxShown"] = _arcMax,
                ["hiddenAfterNodeFlown"] = hidden, ["traceTimeCountdownRemainingDvShownBurning"] = _arcTrace,
            };
            _saveShot(System.IO.Path.Combine(_outDir, "manoeuvre-final.png"));
            _done = true;
            _finish();
        }
    }

    /// <summary>The readout's countdown line, parsed, against the node time less half the burn the HUD says (by hand); the burn time line; and no strip (the navball arc is the only bar).</summary>
    private void CheckCountdownText(FlightHudSnapshot hud, BurnReadout readout)
    {
        var section = new Dictionary<string, object?> { ["lines"] = new List<string>(readout.LineTexts) };
        // Plan 416: the cues ("SHORT n m/s", "> STAGE") are above the countdown, so the countdown is the first line that starts with T-.
        var countdownAt = -1;
        for (var i = 0; i < readout.LineTexts.Count; i++)
        {
            if (readout.LineTexts[i].StartsWith("T-", StringComparison.Ordinal))
            {
                countdownAt = i;
                break;
            }
        }
        var first = readout.LineTexts[countdownAt >= 0 ? countdownAt : 0];
        if (countdownAt >= 0 && hud.ManoeuvreNodeUt is { } nodeUt && hud.BurnDurationSeconds is { } duration)
        {
            var shown = ParseDuration(first.Substring(2));
            var expected = nodeUt - duration * 0.5 - _session.UniversalTime;
            section["shownSeconds"] = shown;
            section["expectedSeconds"] = expected;
            section["burnDurationSeconds"] = duration;
            if (shown is { } s && Math.Abs(s - expected) > 0.15) Fail($"the burn text says T-{s:F1} s, node time less half the burn is {expected:F1} s");
            // The next line is "(<duration>)": the burn time.
            if (readout.LineTexts.Count > countdownAt + 1)
            {
                var expectedText = "(" + HudText.FormatDuration(duration) + ")";
                section["durationLine"] = readout.LineTexts[countdownAt + 1];
                if (readout.LineTexts[countdownAt + 1] != expectedText) Fail($"the burn text's duration line '{readout.LineTexts[countdownAt + 1]}' vs '{expectedText}'");
            }
        }
        else
        {
            Fail($"the burn text's first line is '{first}', not a countdown");
        }
        // The strip is gone: the readout has no child that draws one (its only child is the line box).
        section["readoutChildren"] = readout.GetChildCount();
        if (readout.GetChildCount() != 1) Fail($"the burn readout has {readout.GetChildCount()} children, expected only the line box");
        _report["burnText"] = section;
    }

    private static double? ParseDuration(string text)
    {
        // "1:05.0" or "12.3s"
        if (text.EndsWith('s') && double.TryParse(text.TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
            return seconds;
        var parts = text.Split(':');
        if (parts.Length == 2 && int.TryParse(parts[0], out var minutes)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var rest))
            return minutes * 60.0 + rest;
        return null;
    }

    private int _warpStepWait;

    private double WarpTarget(double countdownSeconds)
    {
        var limit = countdownSeconds / 12.0;
        var best = 1.0;
        foreach (var rate in Periapsis.Sim.Time.TimeWarp.Steps)
        {
            if (rate <= limit && _session.ClampWarpRate(rate) >= rate - 1e-9)
                best = rate;
        }
        return Math.Min(best, 100.0);
    }

    private void SteerWarp(double target, ref FlightKeyState keys)
    {
        if (_warpStepWait > 0)
        {
            _warpStepWait--;
            return;
        }
        var current = _input.Warp;
        if (target > current + 1e-9)
        {
            keys.WarpFaster = true;
            _warpStepWait = 10;
        }
        else if (target < current - 1e-9)
        {
            keys.WarpSlower = true;
            _warpStepWait = 10;
        }
    }

    private void ReadFinal(FlightHudSnapshot hud, double t)
    {
        var home = Home();
        var radius = home.EquatorialRadius ?? 0.0;
        var el = Vessel().Elements;
        var apAltitude = hud.ApoapsisAltitudeMetres;
        var peAltitude = hud.PeriapsisAltitudeMetres;
        var apRadius = el.SemiMajorAxis * (1 + el.Eccentricity);
        var peRadius = el.SemiMajorAxis * (1 - el.Eccentricity);
        var section = new Dictionary<string, object?>
        {
            ["plannedApoapsisAltitude"] = _plannedApAltitude,
            ["plannedPeriapsisAltitude"] = _plannedPeAltitude,
            ["finalApoapsisAltitudeHud"] = apAltitude,
            ["finalPeriapsisAltitudeHud"] = peAltitude,
            ["finalApoapsisRadiusElements"] = apRadius,
            ["finalPeriapsisRadiusElements"] = peRadius,
            ["finalSemiMajorAxis"] = el.SemiMajorAxis,
            ["finalEccentricity"] = el.Eccentricity,
            ["apoapsisRelativeErrorToPlan"] = Math.Abs(apRadius - _plannedApRadius) / _plannedApRadius,
            ["periapsisRelativeErrorToPlan"] = Math.Abs(peRadius - _plannedPeRadius) / _plannedPeRadius,
            ["tolerance"] = FinalTolerance,
            ["nodesLeft"] = hud.ManoeuvreNodeCount,
            ["burnStartUt"] = _burnStartUt,
            ["plannedBurnStartUt"] = _plannedBurnStartUt,
            ["cutAtUt"] = _session.UniversalTime,
            ["burnSecondsFlown"] = _session.UniversalTime - _burnStartUt,
            ["minRemainingSeen"] = _minRemaining,
            ["maxWarp"] = _maxWarp,
            ["timeToBurnStartWhenAligned"] = _timeToBurnAtStart,
            ["throttleStarted"] = _throttleStarted,
            ["cut"] = _cut,
            ["situation"] = hud.Situation.ToString(),
        };
        if (Math.Abs(apRadius - _plannedApRadius) / _plannedApRadius > FinalTolerance) Fail($"final apoapsis radius {apRadius:F0} vs planned {_plannedApRadius:F0}");
        if (Math.Abs(peRadius - _plannedPeRadius) / _plannedPeRadius > FinalTolerance) Fail($"final periapsis radius {peRadius:F0} vs planned {_plannedPeRadius:F0}");
        if (hud.ManoeuvreNodeCount != 0) Fail("the node was not flown away (" + hud.ManoeuvreNodeCount + " left)");
        _report["final"] = section;
        _log($"[Periapsis.Godot] manoeuvre: final Ap {apAltitude:F0} m Pe {peAltitude:F0} m (planned {_plannedApAltitude:F0} / {_plannedPeAltitude:F0}); node UT {_utB:F1}");
        Key(Godot.Key.M);
        // Entering the map resets the distance; the new orbit (apoapsis ~2,070 km) in view from above.
        _map.Camera.OrbitMetres = 6.0e6;
        _burn = Burn.Done;
        _nextAt = t + 0.3;
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        _report["events"] = _events;
        _report["failures"] = _failures;
        _report["finalNodeUt"] = _utB;
        _report["pass"] = !Failed && _done;
        if (!_done)
            Failed = true;
        return _report;
    }
}
