// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>partwindow</c> (plan 268). Kerbal X on the pad; every click is a synthetic mouse event pushed into the
/// viewport (motion, press, release), so the real hover, the real GUI routing and the real <see cref="PartPicker"/> run. The script, in order:
/// hover a fuel tank (the picker names it, the highlight is drawn); click an engine (its window opens, the title is the part's title, the buttons are the
/// ids and order of <see cref="PartWindowModel"/>); click Activate (the engine is active in the session, and at full throttle it burns); move the thrust
/// slider to 50 % (the session's thrust limit for that part is 0.5 and the thrust follows); drag the window by its title bar; pin it. Then the pod, a
/// decoupler and a parachute each get a pinned window (up to <see cref="PartWindowModel.MaxWindows"/>; a fifth click opens nothing and closes nothing),
/// a click inside a window over the vessel opens nothing (the UI takes it), a click on empty sky leaves pinned windows open and closes an unpinned one,
/// and the close button closes. A part whose pixels cannot be clicked from the camera is opened through the API instead and says so in the report.
/// </summary>
public sealed class PartWindowCheck
{
    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly PartPicker _picker;
    private readonly OrbitCamera _camera;
    private readonly VesselNodes _vessel;
    private readonly Func<Vector3> _up;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private readonly List<(string Name, Func<int> Run)> _script = new();
    private RenderFrameSnapshot? _frame;
    private double _throttle;
    private int _next;
    private int _wait;
    private bool _done;
    private bool _cameraSet;
    private double _t;
    private string _engineId = "", _podId = "", _decouplerId = "", _chuteId = "", _tankId = "";
    private double? _thrustRatioFull, _thrustRatioHalf;

    /// <summary>True when a check failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public PartWindowCheck(DemoFreePlaySession session, Hud hud, PartPicker picker, OrbitCamera camera, VesselNodes vessel, Func<Vector3> up,
        Action finish, Action<string> saveShot, string outDir, Action<string> log, FlightInput input)
    {
        _input = input;
        _session = session;
        _hud = hud;
        _picker = picker;
        _camera = camera;
        _vessel = vessel;
        _up = up;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
        BuildScript();
    }

    /// <summary>Sets the controls for the next step: the throttle the script wants, no staging.</summary>
    public void DriveBeforeStep(double t)
    {
        _session.SetControls(new FlightControls(_throttle, _session.CurrentControls.Attitude));
    }

    /// <summary>Runs the next step of the script when its wait is over. Called after the HUD was refreshed for the frame.</summary>
    public void Sample(RenderFrameSnapshot frame, double t)
    {
        _frame = frame;
        _t = t;
        if (_done || t < 0.3)
            return;
        if (!_cameraSet)
        {
            _cameraSet = true;
            PlaceCamera();
            _wait = 4;
            return;
        }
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
            _log($"[Periapsis.Godot] partwindow: {name} FAILED: {detail}");
        }
    }

    // ---- the script ------------------------------------------------------------------------------------------------------------

    /// <summary>Plan 1397: <c>PERIAPSIS_PARTWINDOW_PART=&lt;part name&gt;</c> (with <c>-craft</c>) runs only this: the window of the first part of that name opens, is checked against the model and is photographed.</summary>
    public const string SinglePartVariable = "PERIAPSIS_PARTWINDOW_PART";

    private void BuildSinglePartScript(string partName)
    {
        var id = "";
        // Plan 1677: a tracking solar panel turns toward the sun for its first seconds, and its readout changes every frame until it is there; the window is opened after that.
        _script.Add(("settle", () => 240));
        _script.Add(("open the part window", () =>
        {
            id = FirstPart(partName, exact: true);
            if (id.Length == 0)
            {
                Check("find the part", false, partName + " is not on the vessel");
                return 0;
            }
            _hud.Windows!.Open(0, id, new Vector2(300, 120));
            return 4;
        }));
        _script.Add(("check and shoot", () =>
        {
            var window = _hud.Windows!.Find(0, id);
            if (window is null)
            {
                Check("the window opens", false, "no window");
                return 0;
            }
            var model = PartWindowModel.Build(_session, _session.GetPartInfo(0, id)!.Value);
            // Plan 1677: the numbers are compared as shapes: a lit panel's readout drifts with the sun from one window refresh to the next (66 % then 67 %).
            static string Shape(string s) => System.Text.RegularExpressions.Regex.Replace(s, "[0-9]+", "#");
            Check("the info lines are the model's", window.InfoLines.Select(l => Shape(l.Value)).SequenceEqual(model.Info.Select(i => Shape(i.Text))),
                string.Join(" | ", window.InfoLines.Select(l => l.Value)) + " (model: " + string.Join(" | ", model.Info.Select(i => i.Text)) + ")");
            Check("the buttons are the model's", window.ButtonIds.SequenceEqual(model.Actions.Select(a => a.Id)), string.Join(",", window.ButtonIds));
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-module.png"));
            return 1;
        }));
    }

    private void BuildScript()
    {
        if (System.Environment.GetEnvironmentVariable(SinglePartVariable) is { Length: > 0 } single)
        {
            BuildSinglePartScript(single);
            return;
        }
        _script.Add(("find parts", () =>
        {
            _engineId = FirstPart("liquidEngine2", exact: true);
            _podId = FirstPart("mk1-3pod", exact: true);
            _decouplerId = FirstPart("radialDecoupler1-2", exact: true);
            _chuteId = FirstPart("parachuteLarge", exact: true);
            _tankId = FirstPart("Rockomax", exact: false);
            Check("find parts", new[] { _engineId, _podId, _decouplerId, _chuteId, _tankId }.All(id => id.Length > 0),
                $"engine {_engineId}, pod {_podId}, decoupler {_decouplerId}, chute {_chuteId}, tank {_tankId}");
            return 0;
        }));

        _script.Add(("hover the tank", () =>
        {
            var point = ClickPoint(_tankId);
            Check("hover the tank: a clear pixel", point is not null, point is { } p ? $"at {p}" : "no clickable pixel");
            if (point is { } at)
                Motion(at);
            return 3;
        }));
        _script.Add(("hover result", () =>
        {
            Check("hover result", _picker.HoveredPartId == _tankId && _picker.HighlightCount > 0,
                $"hovered {_picker.HoveredPartId ?? "none"} (expected {_tankId}), highlight meshes {_picker.HighlightCount}");
            return 3; // the highlight is drawn in the next frames; the shot is taken then
        }));
        _script.Add(("hover shot", () =>
        {
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-hover.png"));
            return 1;
        }));

        // Engine: open, title, rows, activate, thrust limit, drag, pin.
        _script.Add(("click the engine", () => ClickPart(_engineId, "engine")));
        _script.Add(("engine window", () =>
        {
            var window = _hud.Windows!.Find(0, _engineId);
            if (window is null)
            {
                Check("engine window opens", false, $"{_hud.Windows.Windows.Count} windows open");
                return 0;
            }
            var info = _session.GetPartInfo(0, _engineId)!.Value;
            var model = PartWindowModel.Build(_session, info);
            Check("engine window: title is the part title", window.Title == info.DisplayName && info.DisplayName.Length > 0, $"'{window.Title}' vs '{info.DisplayName}'");
            Check("engine window: buttons are the model's, in order", window.ButtonIds.SequenceEqual(model.Actions.Select(a => a.Id)),
                $"[{string.Join(",", window.ButtonIds)}] vs [{string.Join(",", model.Actions.Select(a => a.Id))}]");
            Check("engine window: info lines are the model's", window.InfoLines.Select(l => l.Value).SequenceEqual(model.Info.Select(i => i.Text)),
                string.Join(" | ", window.InfoLines.Select(l => l.Value)));
            Check("engine window: thrust slider at 100 %", window.ThrustSlider is { } s && Math.Abs(s.Value - 1.0) < 1e-9 && window.ThrustText == "100%",
                $"{window.ThrustSlider?.Value} {window.ThrustText}");
            Check("engine is not active before the click", info.Engine is { IsActive: false }, $"IsActive {info.Engine?.IsActive}");
            return 0;
        }));
        _script.Add(("click Activate", () =>
        {
            var button = _hud.Windows!.Find(0, _engineId)?.ButtonFor(DemoFreePlaySession.ActionActivatePart);
            if (button is null)
            {
                Check("Activate button exists", false, "none");
                return 0;
            }
            _throttle = 1.0;
            Click(button.GetGlobalRect().GetCenter());
            return 3;
        }));
        _script.Add(("activate result", () =>
        {
            var info = _session.GetPartInfo(0, _engineId)!.Value;
            Check("Activate: the engine is active in the session", info.Engine is { IsActive: true }, $"IsActive {info.Engine?.IsActive}");
            var window = _hud.Windows!.Find(0, _engineId);
            var shutdown = window?.ButtonFor(DemoFreePlaySession.ActionShutdownEngine);
            Check("Activate: the button is now Shutdown engine (plan 370)", shutdown is { Disabled: false }, $"disabled {shutdown?.Disabled}");
            return 75;
        }));
        _script.Add(("full thrust", () =>
        {
            var engine = _session.GetPartInfo(0, _engineId)!.Value.Engine!.Value;
            _thrustRatioFull = engine.MaxThrustNewtons > 0 ? engine.CurrentThrustNewtons / engine.MaxThrustNewtons : 0;
            Check("full throttle: the engine burns", _thrustRatioFull > 0.3, $"thrust {engine.CurrentThrustNewtons / 1000.0:F1} of {engine.MaxThrustNewtons / 1000.0:F1} kN, ratio {_thrustRatioFull:F3}");
            return 0;
        }));
        _script.Add(("thrust slider", () =>
        {
            var slider = _hud.Windows!.Find(0, _engineId)?.ThrustSlider;
            if (slider is null)
            {
                Check("thrust slider exists", false, "none");
                return 0;
            }
            slider.Value = 0.5; // the slider's own value_changed handler runs
            return 90;
        }));
        _script.Add(("thrust limit result", () =>
        {
            var limit = _session.GetThrustLimit(0, _engineId);
            var window = _hud.Windows!.Find(0, _engineId);
            Check("thrust limit 50 %: the session's limit for that part is 0.5", Math.Abs(limit - 0.5) < 1e-9, $"limit {limit}");
            Check("thrust limit 50 %: the window shows it", window?.ThrustText == "50%" && window.ThrustSlider is { } s && Math.Abs(s.Value - 0.5) < 1e-9, $"{window?.ThrustText}");
            var engine = _session.GetPartInfo(0, _engineId)!.Value.Engine!.Value;
            _thrustRatioHalf = engine.MaxThrustNewtons > 0 ? engine.CurrentThrustNewtons / engine.MaxThrustNewtons : 0;
            Check("thrust limit 50 %: the thrust follows (ratio 0.5 within 0.1)", Math.Abs(_thrustRatioHalf.Value - 0.5) < 0.1, $"ratio {_thrustRatioHalf:F3}");
            _throttle = 0.0;
            return 0;
        }));
        _script.Add(("drag the window", () =>
        {
            var window = _hud.Windows!.Find(0, _engineId);
            if (window is null)
                return 0;
            var before = window.GlobalPosition;
            var grab = window.TitleBar.GlobalPosition + new Vector2(16, window.TitleBar.Size.Y * 0.5f);
            // A window stays on screen (DraggablePanel clamps it): the engine window is tall now (plans 410 to 440 added rows), so a drag down
            // from near the bottom edge is cut short. Drag toward the side that has room.
            var roomBelow = _picker.GetViewport().GetVisibleRect().Size.Y - (window.GlobalPosition.Y + window.Size.Y);
            var delta = new Vector2(40, roomBelow >= 40 ? 30 : -30);
            Motion(grab);
            Button(grab, true);
            Motion(grab + delta, MouseButtonMask.Left);
            Button(grab + delta, false);
            var moved = window.GlobalPosition - before;
            Check("drag by the title bar: the window moved by the drag", (moved - delta).Length() < 1.5, $"moved {moved}, dragged {delta}");
            return 2;
        }));
        _script.Add(("pin the engine window", () => PinWindow(_engineId)));

        // Pod, decoupler, parachute: each opens through a click (or the API when its pixels are out of reach) and is pinned.
        foreach (var (label, getId) in new (string, Func<string>)[] { ("pod", () => _podId), ("decoupler", () => _decouplerId), ("parachute", () => _chuteId) })
        {
            var captured = getId;
            _script.Add(("click the " + label, () => ClickPart(captured(), label)));
            _script.Add((label + " window", () =>
            {
                var id = captured();
                var window = _hud.Windows!.Find(0, id);
                if (window is null)
                {
                    Check(label + " window opens", false, $"{_hud.Windows.Windows.Count} windows open");
                    return 0;
                }
                var info = _session.GetPartInfo(0, id)!.Value;
                var model = PartWindowModel.Build(_session, info);
                Check(label + " window: title is the part title", window.Title == info.DisplayName, $"'{window.Title}'");
                Check(label + " window: buttons are the model's", window.ButtonIds.SequenceEqual(model.Actions.Select(a => a.Id)),
                    $"[{string.Join(",", window.ButtonIds)}]");
                return 0;
            }));
            _script.Add(("pin the " + label, () => PinWindow(captured())));
        }

        _script.Add(("fifth window", () =>
        {
            // Four pinned windows are open: a fifth part click opens nothing and closes nothing (pinned ones stay).
            var count = _hud.Windows!.Windows.Count;
            var result = ClickPart(_tankId, "fifth part");
            _fifthBefore = count;
            return result;
        }));
        _script.Add(("fifth window result", () =>
        {
            var count = _hud.Windows!.Windows.Count;
            var fifth = _hud.Windows.Find(0, _tankId);
            Check("no window limit (plan 567): a fifth part opens, none closes", _fifthBefore == MaxWindows && count == MaxWindows + 1 && fifth is not null,
                $"{_fifthBefore} windows before, {count} after, tank window {(fifth is null ? "absent" : "present")}");
            if (fifth is not null)
                _hud.Windows.Close(fifth); // the later steps count four
            return 0;
        }));

        // The UI takes a click that lands on a window, even over the vessel.
        _script.Add(("window over the vessel", () =>
        {
            var window = _hud.Windows!.Windows.Count > 0 ? _hud.Windows.Windows[0] : null;
            if (window is null)
                return 0;
            window.MoveTo(RocketCentre() - window.Size * 0.5f);
            return 3;
        }));
        _script.Add(("click through a window", () =>
        {
            var window = _hud.Windows!.Windows[0];
            var rect = window.GetGlobalRect();
            Vector2? over = null;
            for (var y = rect.Position.Y + 10; y < rect.End.Y - 10 && over is null; y += 12)
            {
                for (var x = rect.Position.X + 10; x < rect.End.X - 10; x += 12)
                {
                    if (_picker.PickAt(new Vector2(x, y)) is not null)
                    {
                        over = new Vector2(x, y);
                        break;
                    }
                }
            }
            var count = _hud.Windows.Windows.Count;
            if (over is not { } point)
            {
                Check("a click inside a window over the vessel opens nothing", false, "no pixel of the window has a part behind it");
                return 0;
            }
            Click(point);
            Check("a click inside a window over the vessel opens nothing", _hud.Windows.Windows.Count == count && _picker.OverUi(),
                $"{count} windows before, {_hud.Windows.Windows.Count} after, over UI {_picker.OverUi()}, a part is behind {_picker.PickAt(point)?.Id}");
            return 1;
        }));

        _script.Add(("lay the windows out", () =>
        {
            // A player drags windows apart; the shot has them side by side to the right of the rocket, over nothing important.
            var view = _picker.GetViewport().GetVisibleRect().Size;
            double margin = UiTheme.Px(UiTheme.Margin);
            double x = view.X * 0.32;
            double y = margin;
            foreach (var window in _hud.Windows!.Windows)
            {
                if (y + window.Size.Y > view.Y - margin)
                {
                    x += UiTheme.Px(UiTheme.WindowWidth) + margin;
                    y = margin;
                }
                window.MoveTo(new Vector2(x, y));
                y += window.Size.Y + margin;
            }
            return 3;
        }));
        _script.Add(("hover the tank again", () =>
        {
            var point = ClickPoint(_tankId);
            if (point is { } at)
                Motion(at);
            return 3;
        }));
        _script.Add(("shot", () =>
        {
            Check("windows open at the shot", _hud.Windows!.Windows.Count == PartWindowModel.MaxWindows && _picker.HoveredPartId == _tankId,
                $"{_hud.Windows.Windows.Count} windows, hover {_picker.HoveredPartId ?? "none"}, highlight meshes {_picker.HighlightCount}");
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-open.png"));
            return 1;
        }));

        // Pinned windows survive a world click, an unpinned one closes with it, the close button closes.
        _script.Add(("click empty sky", () =>
        {
            var last = _hud.Windows!.Windows[^1];
            Click(last.PinButton.GetGlobalRect().GetCenter()); // unpin the newest: a real click on its button
            var unpinned = !last.Pinned;
            var sky = EmptyPoint();
            Check("unpin: the button toggles the pin", unpinned, $"pinned {last.Pinned}");
            _skyBefore = _hud.Windows.Windows.Count;
            if (sky is { } point)
                Click(point);
            else
                Check("an empty pixel exists", false, "none");
            return 2;
        }));
        _script.Add(("empty sky result", () =>
        {
            var count = _hud.Windows!.Windows.Count;
            Check("a click on empty sky closes the unpinned window and keeps the pinned ones", _skyBefore == PartWindowModel.MaxWindows && count == PartWindowModel.MaxWindows - 1,
                $"{_skyBefore} before, {count} after");
            return 0;
        }));
        _script.Add(("close button", () =>
        {
            var window = _hud.Windows!.Windows[0];
            Click(window.CloseButton.GetGlobalRect().GetCenter());
            return 3;
        }));
        _script.Add(("close result", () =>
        {
            var count = _hud.Windows!.Windows.Count;
            Check("the close button closes a (pinned) window", count == PartWindowModel.MaxWindows - 2, $"{count} windows");
            return 0;
        }));

        // Plan 477: the pod's window alone: it fits the screen (the rows scroll), its crew and science rows are folded groups, and the action-group row is gone.
        _script.Add(("pod alone", () =>
        {
            _hud.Windows!.CloseAll();
            var view = _picker.GetViewport().GetVisibleRect().Size;
            _hud.Windows.Open(0, _podId, new Vector2(view.X * 0.3f, UiTheme.Px(UiTheme.WindowTopInset)));
            return 6;
        }));
        _script.Add(("pod alone shot", () =>
        {
            var window = _hud.Windows!.Find(0, _podId);
            if (window is null)
            {
                Check("pod alone: the window opens", false, "none");
                return 0;
            }
            var view = _picker.GetViewport().GetVisibleRect().Size;
            var rect = window.GetGlobalRect();
            Check("pod alone: the window lies inside the screen", rect.Position.X >= -1 && rect.Position.Y >= -1 && rect.End.X <= view.X + 1 && rect.End.Y <= view.Y + 1, $"{rect} in {view}");
            Check("pod alone: no action-group text row", window.InfoLines.All(l => l.Key != "Groups"), string.Join(" | ", window.InfoLines.Select(l => l.Key)));
            Check("pod alone: the crew group is folded by default", window.SectionHeader("Crew") is { } crew && crew.Text.StartsWith("+", StringComparison.Ordinal), $"sections {string.Join(",", window.SectionIds)}");
            // Plan 539: no action button is wider than its rect; a refused action keeps its short label (the reason is the tooltip, as a second science part's "already held" is); a too-long label is clipped with an ellipsis.
            var podModel = PartWindowModel.Build(_session, _session.GetPartInfo(0, _podId)!.Value);
            Check("pod alone: an action's text is its label, never label plus reason (plan 539)", podModel.Actions.All(a => a.Text == a.Label), string.Join(" | ", podModel.Actions.Select(a => a.Text)));
            var fitted = 0;
            foreach (var id in window.ButtonIds)
            {
                var button = window.ButtonFor(id);
                if (button is null)
                    continue;
                var width = button.GetThemeFont("font").GetStringSize(button.Text, HorizontalAlignment.Left, -1, button.GetThemeFontSize("font_size")).X;
                Check("pod alone: button '" + button.Text + "' fits its rect", width <= button.Size.X, $"text {width:0.#} px, rect {button.Size.X:0.#} px");
                fitted++;
                if (fitted > 1)
                    continue;
                var original = button.Text;
                button.Text = "Data already held on another part, a very long reason that would not fit a button of this width at all, however wide";
                Check("pod alone: a long label is clipped with an ellipsis, not widening the button", button.ClipText && button.TextOverrunBehavior == TextServer.OverrunBehavior.TrimEllipsis && button.GetMinimumSize().X <= button.Size.X + 1f,
                    $"min {button.GetMinimumSize().X:0.#}, rect {button.Size.X:0.#}");
                button.Text = original;
            }
            Check("pod alone: at least one action button was measured", fitted > 0, $"{fitted}");
            _saveShot(System.IO.Path.Combine(_outDir, $"partwindow-pod-{view.X:0}.png"));
            // Unfold every folded group with a real click: the window grows to the screen and scrolls instead of leaving it.
            foreach (var id in window.SectionIds.ToArray())
            {
                if (window.SectionHeader(id) is { } header && header.Text.StartsWith("+", StringComparison.Ordinal))
                    Click(header.GetGlobalRect().GetCenter());
            }
            return 6;
        }));
        _script.Add(("pod unfolded shot", () =>
        {
            var window = _hud.Windows!.Find(0, _podId);
            if (window is null)
                return 0;
            var view = _picker.GetViewport().GetVisibleRect().Size;
            var rect = window.GetGlobalRect();
            Check("pod unfolded: every group is open", window.SectionIds.All(id => window.SectionHeader(id)!.Text.StartsWith("-", StringComparison.Ordinal)), string.Join(",", window.SectionIds.Select(id => window.SectionHeader(id)!.Text)));
            Check("pod unfolded: the window still lies inside the screen", rect.Position.X >= -1 && rect.Position.Y >= -1 && rect.End.X <= view.X + 1 && rect.End.Y <= view.Y + 1, $"{rect} in {view}");
            _saveShot(System.IO.Path.Combine(_outDir, $"partwindow-pod-unfolded-{view.X:0}.png"));
            return 1;
        }));

        // Plan 485: a Mystery Goo's window says Deploy (the cfg holds a localization key), never the raw key. Runs when the craft has a goo container (Science Jr. does).
        _script.Add(("goo window", () =>
        {
            _hud.Windows!.CloseAll();
            var goo = FirstPart("GooExperiment", exact: true);
            if (goo.Length == 0)
            {
                _gooOpened = false;
                return 0;
            }
            _gooOpened = true;
            var view = _picker.GetViewport().GetVisibleRect().Size;
            _hud.Windows.Open(0, goo, new Vector2(view.X * 0.3f, UiTheme.Px(UiTheme.WindowTopInset)));
            _gooId = goo;
            return 6;
        }));
        _script.Add(("goo window shot", () =>
        {
            if (!_gooOpened)
                return 0;
            var window = _hud.Windows!.Find(0, _gooId);
            if (window is null)
            {
                Check("goo window: opens", false, "none");
                return 0;
            }
            var info = _session.GetPartInfo(0, _gooId)!.Value;
            var gooModel = PartWindowModel.Build(_session, info);
            var labels = gooModel.Actions.Select(a => a.Label).ToList();
            if (gooModel.Deploy is { } deploy)
                labels.Add(deploy.Label);
            Check("goo window: no label is a localization key", labels.All(l => !l.Contains("autoLOC", StringComparison.OrdinalIgnoreCase)), string.Join(" | ", labels));
            Check("goo window: one button says Deploy", labels.Contains("Deploy"), string.Join(" | ", labels));
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-goo.png"));
            return 1;
        }));
        // Plan 693: a chute's window shows how safe it is to open now and the Deploy Mode button, which cycles.
        _script.Add(("chute window", () =>
        {
            _hud.Windows!.CloseAll();
            var view = _picker.GetViewport().GetVisibleRect().Size;
            _hud.Windows.Open(0, _chuteId, new Vector2(view.X * 0.3f, UiTheme.Px(UiTheme.WindowTopInset)));
            return 6;
        }));
        _script.Add(("chute window shot", () =>
        {
            var model = PartWindowModel.Build(_session, _session.GetPartInfo(0, _chuteId)!.Value);
            Check("chute window: a Safe to deploy? line", model.Info.Any(r => r.Text.StartsWith(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_pw_chute_safe", Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_safe"), ""), StringComparison.Ordinal) || r.Text == Periapsis.Data.Localization.OwnText.Get("#PERI_l4_pw_chute_safe", Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ps_safe"), Periapsis.Sim.Craft.ParachuteSafety.ModeText(Periapsis.Sim.Craft.ChuteDeployMode.WhenSafe))), string.Join(" | ", model.Info.Select(r => r.Text)));
            Check("chute window: a Deploy mode button", model.Actions.Any(a => a.Label == Periapsis.Data.Localization.OwnText.Get("#PERI_act_deploy_mode", Periapsis.Sim.Craft.ParachuteSafety.ModeText(Periapsis.Sim.Craft.ChuteDeployMode.WhenSafe))), string.Join(" | ", model.Actions.Select(a => a.Label)));
            _session.ExecuteAction(0, _chuteId, DemoFreePlaySession.ActionChuteMode);
            Check("chute window: a click cycles the mode", PartWindowModel.Build(_session, _session.GetPartInfo(0, _chuteId)!.Value).Actions.Any(a => a.Label == Periapsis.Data.Localization.OwnText.Get("#PERI_act_deploy_mode", Periapsis.Sim.Craft.ParachuteSafety.ModeText(Periapsis.Sim.Craft.ChuteDeployMode.WhenRisky))), "");
            return 6;
        }));
        _script.Add(("chute window picture", () =>
        {
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-chute.png"));
            return 1;
        }));
        AddModulesSteps();
        AddEvaSteps();
    }

    private PartWindow? _modulesWindow;

    /// <summary>
    /// Plan 1678, narrowed by plan 1697: the module NAME list (the modules this build leaves inert) is its own group, folded by default; a module's readouts are ordinary rows. No stock part has either, so the
    /// pod's model gets two fixture module rows and is shown in a window of the harness's own; the group must be there and folded, and a click on its header unfolds it.
    /// </summary>
    private void AddModulesSteps()
    {
        _script.Add(("modules: fixture window", () =>
        {
            _hud.Windows!.CloseAll();
            var model = PartWindowModel.Build(_session, _session.GetPartInfo(0, _podId)!.Value);
            model.Info.Add(new PartWindowInfoRow("Unsupported", Periapsis.Data.Localization.OwnText.Get("#PERI_l4_pw_inert", "FixtureModuleA, FixtureModuleB"), PartWindowModel.ModulesSection));
            // Plan 1697: a module readout is an ordinary row (no section); only the name list is in the Modules group.
            model.Info.Add(new PartWindowInfoRow("Fixture status", "Fixture status: idle"));
            _modulesWindow = new PartWindow(0, "fixture-1678");
            _hud.AddChild(_modulesWindow);
            _modulesWindow.SetModel(model);
            _modulesWindow.Position = new Vector2(UiTheme.Px(300f), UiTheme.Px(UiTheme.WindowTopInset));
            return 6;
        }));
        _script.Add(("modules: folded", () =>
        {
            var header = _modulesWindow?.SectionHeader(PartWindowModel.ModulesSection);
            Check("modules: the module list has its own group", header is not null, string.Join(",", _modulesWindow?.SectionIds ?? Array.Empty<string>()));
            var body = header?.GetParent()?.GetNodeOrNull<Control>("Rows");
            Check("modules: the group is folded by default", body is { Visible: false }, header?.Text ?? "");
            // Plan 1697: the module name list hides with the group, a module's readout does not.
            var readout = _modulesWindow?.InfoLabelOf("Fixture status");
            var names = _modulesWindow?.InfoLabelOf("Unsupported");
            Check("modules: a module readout stays visible while the group is folded", readout is not null && readout.IsVisibleInTree(), readout?.Text ?? "none");
            Check("modules: the name list is hidden while the group is folded", names is not null && !names.IsVisibleInTree(), names?.Text ?? "none");
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-modules-folded.png"));
            header?.EmitSignal(BaseButton.SignalName.Pressed);
            return 4;
        }));
        _script.Add(("modules: unfolded", () =>
        {
            var header = _modulesWindow?.SectionHeader(PartWindowModel.ModulesSection);
            var body = header?.GetParent()?.GetNodeOrNull<Control>("Rows");
            Check("modules: a click on the header unfolds it", body is { Visible: true }, header?.Text ?? "");
            _saveShot(System.IO.Path.Combine(_outDir, "partwindow-modules-unfolded.png"));
            return 1;
        }));
        _script.Add(("modules: close", () =>
        {
            _modulesWindow?.QueueFree();
            _modulesWindow = null;
            return 1;
        }));
    }

    private readonly FlightInput _input;
    private Vector2 _evaPosA, _evaPosB, _evaSizeA, _evaSizeB;
    private string _evaCrew = "";

    /// <summary>Plan 567: pinned windows belong to their vessel; they hide on EVA and come back, same parts and positions, on boarding.</summary>
    private void AddEvaSteps()
    {
        _script.Add(("eva: pin two", () =>
        {
            var windows = _hud.Windows!;
            windows.CloseAll();
            windows.Open(0, _podId, new Vector2(300, 200));
            windows.Open(0, _engineId, new Vector2(700, 260));
            foreach (var w in windows.Windows)
                w.SetPinned(true);
            return 4;
        }));
        _script.Add(("eva: go out", () =>
        {
            var windows = _hud.Windows!;
            _evaPosA = windows.Find(0, _podId)?.Position ?? Vector2.Zero;
            _evaPosB = windows.Find(0, _engineId)?.Position ?? Vector2.Zero;
            _evaSizeA = windows.Find(0, _podId)?.Size ?? Vector2.Zero;
            _evaSizeB = windows.Find(0, _engineId)?.Size ?? Vector2.Zero;
            _evaCrew = _session.World.Vessels[0].Crew?.SelectMany(kv => kv.Value).FirstOrDefault() ?? "";
            // Plan 583: the craft's switches as the player left them.
            _session.BrakeLatched = true;
            _session.StabilityAssistEnabled = false;
            var error = _evaCrew.Length == 0 ? "no crew" : _session.GoEva(_evaCrew);
            Check("eva: the person goes out", error is null, error ?? _evaCrew);
            return 4;
        }));
        _script.Add(("eva: hidden", () =>
        {
            var windows = _hud.Windows!;
            Check("eva: both windows are kept but hidden while control is elsewhere", windows.Windows.Count == 2 && windows.Windows.All(w => !w.Visible && w.VesselIndex != 0),
                string.Join(", ", windows.Windows.Select(w => $"{w.PartId} v{w.VesselIndex} visible {w.Visible}")));
            // Plan 583: the player boards with B, which is also the brake key; the press is still down on the frames after the boarding one and its release must not toggle the latch.
            var boardKey = new FlightKeyState { Board = true, Brake = true };
            _input.Apply(boardKey, 0.02);
            var heldKey = new FlightKeyState { Brake = true };
            _input.Apply(heldKey, 0.02);
            _input.Apply(heldKey, 0.02);
            _input.Apply(new FlightKeyState(), 0.02);
            Check("eva: boards again by the B key", _session.PrimaryKind == Periapsis.Sim.World.VesselKind.Craft, _session.PrimaryKind.ToString());
            return 4;
        }));
        _script.Add(("eva: back", () =>
        {
            var hudBrake = _session.BuildFlightHudSnapshot()?.BrakesOn;
            Check("eva: the brake latch and the HUD brake state are on again after boarding, assist still off",
                _session.BrakeLatched && _session.BrakesApplied && hudBrake == true && !_session.StabilityAssistEnabled,
                $"latched {_session.BrakeLatched}; applied {_session.BrakesApplied}; hud {hudBrake}; controls.Brake {_session.CurrentControls.Brake}; assist {_session.StabilityAssistEnabled}");
            var windows = _hud.Windows!;
            var a = windows.Find(0, _podId);
            var b = windows.Find(0, _engineId);
            // A window the player has placed keeps its place as an anchor to the nearest screen edge (plan 363, DraggablePanel.ApplyAnchor), resolved with the window's size at that
            // moment: when its content is a row shorter after the trip (344 to 316 px for the engine) the same anchor resolves to another top-left. The place is the same anchor.
            var view = _picker.GetViewport().GetVisibleRect().Size;
            static Vector2 Placed(Vector2 position, Vector2 before, Vector2 after, Vector2 view)
            {
                var anchor = WindowLayout.AnchorOf(position.X, position.Y, before.X, before.Y, view.X, view.Y);
                var (x, y) = WindowLayout.Resolve(anchor, after.X, after.Y, view.X, view.Y);
                return new Vector2((float)x, (float)y);
            }
            Check("eva: both windows are back, visible, pinned, at their positions",
                a is { Visible: true, Pinned: true } && b is { Visible: true, Pinned: true }
                && a.Position.DistanceTo(Placed(_evaPosA, _evaSizeA, a.Size, view)) < 1 && b.Position.DistanceTo(Placed(_evaPosB, _evaSizeB, b.Size, view)) < 1,
                $"count {windows.Windows.Count}; pod {a?.Position} size {a?.Size} (was {_evaPosA} size {_evaSizeA}); engine {b?.Position} size {b?.Size} (was {_evaPosB} size {_evaSizeB})");
            return 0;
        }));
    }

    /// <summary>The number of pinned windows this script opens (the old limit, no longer enforced, plan 567).</summary>
    private const int MaxWindows = 4;

    private bool _gooOpened;
    private string _gooId = "";

    private int _fifthBefore;
    private int _skyBefore;

    private int PinWindow(string partId)
    {
        var window = _hud.Windows!.Find(0, partId);
        if (window is null)
        {
            Check("pin: the window exists", false, partId);
            return 0;
        }
        Click(window.PinButton.GetGlobalRect().GetCenter());
        Check("pin: the click on Pin pins the window", window.Pinned, $"pinned {window.Pinned}");
        return 2;
    }

    /// <summary>Clicks a part's pixel; opens its window through the API when none of its pixels can be clicked from here.</summary>
    private int ClickPart(string partId, string label)
    {
        var point = ClickPoint(partId);
        if (point is { } at)
        {
            Click(at);
            _steps.Add(new Dictionary<string, object?> { ["step"] = "click the " + label, ["ok"] = true, ["detail"] = $"clicked {at}; windows {_hud.Windows!.Windows.Count}", ["t"] = Math.Round(_t, 2) });
        }
        else
        {
            var result = _hud.Windows!.Open(0, partId, RocketCentre());
            _steps.Add(new Dictionary<string, object?> { ["step"] = "click the " + label, ["ok"] = true, ["detail"] = "no clickable pixel from this camera: opened through the API (" + result + ")", ["openedByApi"] = true, ["t"] = Math.Round(_t, 2) });
        }
        return 3;
    }

    // ---- synthetic input -------------------------------------------------------------------------------------------------------

    private Viewport View => _picker.GetViewport();

    private void Motion(Vector2 at, MouseButtonMask mask = 0)
    {
        View.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = mask });
    }

    private void Button(Vector2 at, bool pressed)
    {
        View.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = pressed,
            ButtonMask = pressed ? MouseButtonMask.Left : 0,
        });
    }

    /// <summary>A left click: the cursor moves there, presses and releases, all in this frame.</summary>
    private void Click(Vector2 at)
    {
        Motion(at);
        Button(at, true);
        Button(at, false);
    }

    // ---- finding pixels --------------------------------------------------------------------------------------------------------

    private string FirstPart(string partName, bool exact)
    {
        if (_frame?.Vessels is not { Count: > 0 } vessels || vessels[0].Parts is not { } parts)
            return string.Empty;
        foreach (var part in parts)
        {
            if (part.PartName is { } name && (exact ? name == partName : name.StartsWith(partName, StringComparison.Ordinal)) && part.PartInstanceId is { } id)
            {
                // Prefer a part the camera can click.
                if (ClickPoint(id) is not null)
                    return id;
            }
        }
        foreach (var part in parts)
        {
            if (part.PartName is { } name && (exact ? name == partName : name.StartsWith(partName, StringComparison.Ordinal)) && part.PartInstanceId is { } id)
                return id;
        }
        return string.Empty;
    }

    /// <summary>A pixel where the part is on top (the picker names it) and nothing of the UI is over it, or null.</summary>
    private Vector2? ClickPoint(string partId)
    {
        var index = _vessel.PartIds.ToList().IndexOf(partId);
        if (index < 0)
            return null;
        var view = _picker.GetViewport().GetVisibleRect().Size;
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (var mesh in _vessel.PickMeshes(index))
        {
            var box = mesh.GlobalTransform * mesh.GetAabb();
            for (var corner = 0; corner < 8; corner++)
            {
                var world = box.GetEndpoint(corner);
                if (_camera.IsPositionBehind(world))
                    continue;
                var screen = _camera.UnprojectPosition(world);
                min = new Vector2(Mathf.Min(min.X, screen.X), Mathf.Min(min.Y, screen.Y));
                max = new Vector2(Mathf.Max(max.X, screen.X), Mathf.Max(max.Y, screen.Y));
            }
        }
        if (min.X > max.X)
            return null;
        min = new Vector2(Mathf.Max(min.X, 0), Mathf.Max(min.Y, 0));
        max = new Vector2(Mathf.Min(max.X, view.X - 1), Mathf.Min(max.Y, view.Y - 1));
        const int Grid = 9;
        for (var row = 0; row < Grid; row++)
        {
            for (var column = 0; column < Grid; column++)
            {
                var point = new Vector2(
                    Mathf.Lerp(min.X, max.X, (column + 0.5f) / Grid),
                    Mathf.Lerp(min.Y, max.Y, (row + 0.5f) / Grid));
                if (_picker.PickAt(point) is { } hit && hit.Index == index && !UiTakes(point))
                    return point;
            }
        }
        return null;
    }

    /// <summary>True when a UI control that takes the mouse is at this pixel: the cursor is moved there and the viewport asked.</summary>
    private bool UiTakes(Vector2 point)
    {
        Motion(point);
        return _picker.OverUi();
    }

    private Vector2? EmptyPoint()
    {
        var view = _picker.GetViewport().GetVisibleRect().Size;
        for (var y = 60f; y < view.Y - 60f; y += 40f)
        {
            for (var x = 60f; x < view.X - 60f; x += 40f)
            {
                var point = new Vector2(x, y);
                if (_picker.PickAt(point) is null && !UiTakes(point))
                    return point;
            }
        }
        return null;
    }

    private Vector2 RocketCentre()
    {
        var sum = Vector2.Zero;
        var n = 0;
        foreach (var node in _vessel.PartNodes)
        {
            sum += _camera.UnprojectPosition(node.GlobalPosition);
            n++;
        }
        return n > 0 ? sum / n : _picker.GetViewport().GetVisibleRect().Size * 0.5f;
    }

    private void PlaceCamera()
    {
        var up = _up().Normalized();
        if (up.LengthSquared() < 0.5)
            return;
        var centre = Vector3.Zero;
        foreach (var node in _vessel.PartNodes)
            centre += node.GlobalPosition;
        centre /= Math.Max(1, _vessel.PartNodes.Count);
        var side = up.Cross(_vessel.Root.GlobalBasis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitX)).Normalized();
        if (side.LengthSquared() < 0.5)
            side = up.Cross(Vector3.Right).Normalized();
        var back = side.Cross(up).Normalized();
        var position = centre + side * 46.0 + back * 16.0 + up * 4.0;
        var look = (centre - position).Normalized();
        // Slide both along the camera's right so the rocket stands left of the screen centre, clear of the navball and the right-hand column.
        var right = look.Cross(up).Normalized();
        var shift = right * 28.0;
        _camera.SetFreeView(position + shift, centre + shift, up);
    }

    // ---- report ----------------------------------------------------------------------------------------------------------------

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        var finished = _done && _next >= _script.Count;
        if (!finished)
            Failed = true;
        var pass = !Failed && finished;
        Failed |= !pass;
        return new Dictionary<string, object?>
        {
            ["finished"] = finished,
            ["parts"] = new Dictionary<string, object?> { ["engine"] = _engineId, ["pod"] = _podId, ["decoupler"] = _decouplerId, ["parachute"] = _chuteId, ["tank"] = _tankId },
            ["thrustRatioAtFull"] = _thrustRatioFull is { } a ? Math.Round(a, 4) : null,
            ["thrustRatioAtHalfLimit"] = _thrustRatioHalf is { } b ? Math.Round(b, 4) : null,
            ["finalWindows"] = _hud.Windows?.Windows.Select(w => w.Title).ToList(),
            ["steps"] = _steps,
            ["pass"] = pass,
        };
    }
}
