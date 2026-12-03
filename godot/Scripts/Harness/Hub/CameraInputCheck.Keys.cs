// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The camera keys and readouts half of the <c>input</c> scenario (plan 308), run on the same pad flight after the pause checks. Every key is a synthetic event through the input singleton
/// (the flight polls <see cref="Input.IsKeyPressed(Key)"/>, the same path a keyboard takes), the double click is two mouse presses through the viewport. The keys are looked up in the
/// bindings (<c>camera.cycle_view_mode</c>, <c>camera.cycle_focus</c>, <c>camera.clear_focus</c>, <c>camera.zoom_in</c>, <c>camera.zoom_out</c>), never typed.
/// <para>Readouts: the data rows (apoapsis, periapsis, thrust-to-weight, attitude, total delta-v) must equal <see cref="HudText"/> over the snapshot, the stage stack's fuel bar must sit on
/// the row <see cref="StageStack.FuelBarRowIndex"/> picks with that row's fuel fraction. View mode: V must step the session's mode and the navball's speed caption and value must follow
/// (the shared <see cref="HudText"/> rules), Shift+V reverses, and V does nothing while the map is shown. Focus: Tab must walk bodies, craft, none as the shared cycle does (first Tab from the
/// only craft: none; then the first body), Shift+Tab reverses, Backspace clears; the camera must then orbit the focus at the distance the shared limits give. Zoom: PageDown and PageUp
/// must scale the distance by the shared multiplier (the product of the frames' factors, within 10 %) and stop at the shared limits (30 km out, 3 m in on a craft; 1.2 radii on none).
/// Double click: two presses within the shared time and distance on a craft's or body's screen position must focus it; one press must not.</para>
/// </summary>
public sealed partial class CameraInputCheck
{
    private sealed record Entry(Action Act, int MinFrames, Func<bool>? Until);

    private readonly List<Entry> _script = new();
    private int _scriptIndex;
    private int _scriptWait;
    private Func<bool>? _scriptUntil;
    private double _zoomProduct = 1.0;
    private double _zoomDirection;
    private Vector2 _switchClickAt;
    private bool _zoomHeld;
    private Dictionary<string, object?> _keys = new();

    /// <summary>Queues one action; the script waits at least <paramref name="frames"/> frames after it (and until <paramref name="until"/> holds, when given).</summary>
    private void Add(Action act, int frames = 3, Func<bool>? until = null) => _script.Add(new Entry(act, frames, until));

    private double _waitStart;
    private int _zoomFrames;

    /// <summary>Waits <paramref name="seconds"/> of wall-clock time (a double click's interval is real time).</summary>
    private void WaitSeconds(double seconds) => Add(() => _waitStart = _seconds, 1, () => _seconds - _waitStart >= seconds);

    private Key Bind(Boot flight, string action) => flight.FlightKeys!.Bindings.Resolve(action);

    /// <summary>Press, wait, release with the check in the release entry (so the flight has read the key by then).</summary>
    private void AddTap(Key key, Action verify, Key? modifier = null)
    {
        Add(() =>
        {
            if (modifier is { } m)
                Press(m);
            Press(key);
        }, 5);
        Add(() =>
        {
            Release(key);
            if (modifier is { } m)
                Release(m);
            verify();
        }, 2);
    }

    private void KeysTick(Boot flight, double delta)
    {
        if (_zoomHeld)
        {
            _zoomProduct *= MapCameraRules.KeyboardZoomMultiplier(_zoomDirection, delta, true, 1.0);
            _zoomFrames++;
        }
        if (_frames < _scriptWait || (_scriptUntil is not null && !_scriptUntil()))
        {
            if (_stepSeconds > 60.0)
                Fail($"the key script stalled at entry {_scriptIndex}");
            return;
        }
        if (_scriptIndex >= _script.Count)
        {
            _report["keys"] = _keys;
            Shot("input-keys-end.png");
            Finish();
            return;
        }
        var entry = _script[_scriptIndex++];
        entry.Act();
        _scriptWait = entry.MinFrames;
        _scriptUntil = entry.Until;
        _frames = 0;
        _stepSeconds = 0;
    }

    private void BuildKeyScript(Boot flight)
    {
        var session = flight.Session!;
        var input = flight.FlightKeys!;
        var camera = flight.FlightCamera!;
        var hud = flight.FlightHud!;
        var bodies = session.World.Bodies;
        var bodyIds = bodies.Select(b => b.Id).ToList();
        var padBody = session.PadBodyId;
        double Radius(int id) => bodies.First(b => b.Id == id).EquatorialRadius ?? 0.0;
        var view = flight.GetViewport();
        var startDistance = camera.Distance;
        _keys["startDistanceMetres"] = startDistance;
        _keys["bodyCount"] = bodies.Count;

        // ---- readouts ----
        Add(() => CheckReadouts(flight, false), 3);

        // ---- V: the view mode ----
        var vKey = Bind(flight, "camera.cycle_view_mode");
        var modes = new List<object?>();
        var vm0 = session.ViewMode;
        string surfaceSpeed = "", orbitSpeed = "";
        void ViewCheck(string what, FlightViewMode expected)
        {
            var snapshot = session.BuildFlightHudSnapshot()!.Value;
            var navball = hud.Navball!;
            var captionOk = navball.SpeedCaptionText == HudText.SpeedCaption(snapshot.EffectiveViewMode);
            var speedOk = navball.SpeedValueText == HudText.FormatSpeed(HudText.SpeedForMode(snapshot));
            var chipOk = navball.ModeText == HudText.ModeNameForDisplay(snapshot.EffectiveViewMode).ToUpperInvariant();
            modes.Add(new Dictionary<string, object?>
            {
                ["after"] = what, ["viewMode"] = session.ViewMode.ToString(), ["effective"] = snapshot.EffectiveViewMode.ToString(), ["caption"] = navball.SpeedCaptionText,
                ["speed"] = navball.SpeedValueText, ["chip"] = navball.ModeText,
            });
            Check(session.ViewMode == expected, $"{what}: the view mode must be {expected}, it is {session.ViewMode}");
            Check(captionOk && speedOk && chipOk, $"{what}: the navball must follow the view mode (caption '{navball.SpeedCaptionText}', speed '{navball.SpeedValueText}', chip '{navball.ModeText}')");
            if (expected == FlightViewMode.Surface)
                surfaceSpeed = navball.SpeedValueText;
            if (expected == FlightViewMode.Orbit)
                orbitSpeed = navball.SpeedValueText;
        }
        FlightViewMode ModeAfter(FlightViewMode from, int n) => (FlightViewMode)(((int)from + n % 5 + 5) % 5);
        AddTap(vKey, () => ViewCheck("V", ModeAfter(vm0, 1)));
        AddTap(vKey, () => ViewCheck("V again", ModeAfter(vm0, 2)));
        Add(() => Shot("input-view-orbit.png"), 2);
        AddTap(vKey, () => ViewCheck("Shift+V", ModeAfter(vm0, 1)), Key.Shift);
        AddTap(vKey, () =>
        {
            ViewCheck("Shift+V again", vm0);
            Check(surfaceSpeed != orbitSpeed, $"the surface speed '{surfaceSpeed}' and the orbital speed '{orbitSpeed}' must differ on the pad");
        }, Key.Shift);
        AddTap(Key.X, () => { }); // the Shift held for the reverse raised the throttle; cut it
        _keys["viewModes"] = modes;

        // ---- V and Tab do nothing for the flight camera while the map is shown ----
        var mapKey = Bind(flight, "camera.toggle_map");
        var tabKey = Bind(flight, "camera.cycle_focus");
        var backKey = Bind(flight, "camera.clear_focus");
        AddTap(mapKey, () => Check(flight.MapViewNode is { Active: true }, "the map key must show the map"));
        Add(() => { }, 6);
        var vmInMap = FlightViewMode.Auto;
        Add(() => vmInMap = session.ViewMode, 1);
        AddTap(vKey, () => Check(session.ViewMode == vmInMap, "V must not change the view mode while the map is shown"));
        AddTap(tabKey, () => Check(input.Focus == MapCameraRules.CameraFocus.OnCraft(0), "Tab in the map must not move the flight camera's focus"));
        AddTap(mapKey, () => Check(flight.MapViewNode is { Active: false }, "the map key must hide the map again"));
        Add(() => { }, 6);

        // ---- Tab, Shift+Tab, Backspace ----
        var focusLog = new List<object?>();
        void FocusCheck(string what, MapCameraRules.CameraFocus expected, double? expectedDistance)
        {
            var focus = flight.CameraFocus;
            var target = flight.CameraFocusTarget;
            var offset = (camera.GlobalPosition - target).Length();
            var entry = new Dictionary<string, object?>
            {
                ["after"] = what, ["vesselIndex"] = focus.VesselIndex, ["bodyId"] = focus.BodyId, ["inputVesselIndex"] = input.FocusIndex, ["inputBodyId"] = input.FocusBodyId,
                ["distanceMetres"] = camera.Distance, ["targetLengthMetres"] = target.Length(), ["cameraToTargetMetres"] = offset,
            };
            focusLog.Add(entry);
            Check(focus == expected && input.Focus == expected, $"{what}: the focus must be {expected}, the camera has {focus} and the input {input.Focus}");
            Check(Math.Abs(offset - camera.Distance) <= Math.Max(1e-3, camera.Distance * 1e-4), $"{what}: the camera must sit {camera.Distance:F1} m from its target, it sits {offset:F1} m");
            if (expectedDistance is { } d)
                Check(Math.Abs(camera.Distance - d) <= Math.Max(1.0, d * 1e-6), $"{what}: the distance must be {d:F1} m, it is {camera.Distance:F1} m");
            if (!expected.HasCraft)
            {
                var bodyId = expected.BodyId >= 0 ? expected.BodyId : flight.LastFocusBodyId;
                Check(camera.Distance >= MapCameraRules.OrbitMinMetres(false, false, Radius(bodyId)) - 1.0, $"{what}: the camera must stay outside the body ({camera.Distance:F1} m)");
            }
            if (expected == MapCameraRules.CameraFocus.None)
            {
                // No focus: the camera stays on the last body focused. Its distance from the craft is read from the sim's positions, not from the scene.
                var last = flight.LastFocusBodyId;
                var world = session.World;
                var craftAt = SimPresentationAdapter.VesselInertialPosition(world, world.Vessels[0].Vessel);
                var away = (world.BodyPositions[last] - craftAt).Magnitude;
                entry["lastBodyId"] = last;
                entry["lastBodyFromCraftMetres"] = away;
                Check(Math.Abs(target.Length() / away - 1.0) < 1e-3, $"{what}: the camera's target must be the last focused body (id {last}) {away:F0} m from the craft, it is {target.Length():F0} m");
            }
        }
        double BodyFraming(int id) => MapCameraRules.ClampOrbitMetres(CloseUpFactor.MapOrbitMetres(Radius(id)), false, false, Radius(id));
        var none = MapCameraRules.CameraFocus.None;
        AddTap(tabKey, () => FocusCheck("Tab", none, MapCameraRules.OrbitMinMetres(false, false, Radius(padBody))));
        AddTap(tabKey, () => FocusCheck("Tab 2", MapCameraRules.CameraFocus.OnBody(bodyIds[0]), BodyFraming(bodyIds[0])));
        AddTap(tabKey, () => FocusCheck("Tab 3", MapCameraRules.CameraFocus.OnBody(bodyIds[1]), BodyFraming(bodyIds[1])));
        Add(() => { }, 6);
        Add(() => Shot("input-focus-body1.png"), 2);
        AddTap(tabKey, () => FocusCheck("Shift+Tab", MapCameraRules.CameraFocus.OnBody(bodyIds[0]), BodyFraming(bodyIds[0])), Key.Shift);
        AddTap(tabKey, () => FocusCheck("Shift+Tab 2", none, null), Key.Shift);
        AddTap(tabKey, () => FocusCheck("Shift+Tab 3", MapCameraRules.CameraFocus.OnCraft(0), startDistance), Key.Shift);
        AddTap(Key.X, () => { });
        AddTap(backKey, () => FocusCheck("Backspace from the craft", none, null));
        AddTap(tabKey, () => FocusCheck("Tab to a body", MapCameraRules.CameraFocus.OnBody(bodyIds[0]), BodyFraming(bodyIds[0])));
        AddTap(backKey, () => FocusCheck("Backspace from a body", none, null));
        AddTap(tabKey, () => FocusCheck("Tab (no focus to first body)", MapCameraRules.CameraFocus.OnBody(bodyIds[0]), null), null);
        AddTap(backKey, () => FocusCheck("Backspace again", none, null));
        _keys["focus"] = focusLog;

        // ---- double click (from no focus on the pad body: the craft has been focused last) ----
        AddTap(tabKey, () => FocusCheck("Shift+Tab to the craft", MapCameraRules.CameraFocus.OnCraft(0), startDistance), Key.Shift);
        AddTap(Key.X, () => { });
        AddTap(backKey, () => FocusCheck("Backspace on the pad body", none, null));
        var clicks = new List<object?>();
        Vector2 craftAt = default;
        // Three radii out the craft is on screen (at the shortest distance it is above the top edge).
        Add(() => camera.Distance = 3.0 * Radius(flight.LastFocusBodyId), 8);
        Add(() => Shot("input-focus-none.png"), 2);
        Add(() =>
        {
            var at = flight.ScreenPositionOf(MapCameraRules.CameraFocus.OnCraft(0));
            Check(at is not null && view.GetVisibleRect().HasPoint(at.Value), $"the craft must be on screen to click, it is at {at}");
            craftAt = at ?? Vector2.Zero;
            clicks.Add(new Dictionary<string, object?> { ["craftScreen"] = new[] { craftAt.X, craftAt.Y }, ["viewport"] = new[] { view.GetVisibleRect().Size.X, view.GetVisibleRect().Size.Y } });
            FlowCheckInput.Click(view, craftAt);
        }, 3);
        // one click alone is no double click (wait out the shared interval first)
        Add(() => Check(flight.CameraFocus == none, "one click must not focus anything"), 2);
        WaitSeconds(MapCameraRules.DoubleClickSeconds * 2.0);
        Add(() => FlowCheckInput.Click(view, craftAt), 3);
        Add(() => FlowCheckInput.Click(view, craftAt), 8);
        Add(() =>
        {
            Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnCraft(0), $"a double click on the craft must focus it, the focus is {flight.CameraFocus}");
            clicks.Add(new Dictionary<string, object?> { ["afterDoubleClickOnCraft"] = flight.CameraFocus.ToString(), ["distanceMetres"] = camera.Distance });
        }, 2);
        AddTap(backKey, () => Check(flight.CameraFocus == none, "Backspace must clear the focus again"));
        Add(() =>
        {
            var centre = view.GetVisibleRect().Size * 0.5f;
            FlowCheckInput.Click(view, centre);
        }, 3);
        Add(() => FlowCheckInput.Click(view, view.GetVisibleRect().Size * 0.5f), 8);
        Add(() =>
        {
            Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnBody(padBody), $"a double click on the screen centre (the pad body's centre) must focus that body, the focus is {flight.CameraFocus}");
            clicks.Add(new Dictionary<string, object?> { ["afterDoubleClickOnBody"] = flight.CameraFocus.ToString(), ["distanceMetres"] = camera.Distance });
            Shot("input-focus-doubleclick-body.png");
        }, 3);
        // two clicks too far apart in space are no double click
        WaitSeconds(MapCameraRules.DoubleClickSeconds * 2.0);
        Add(() => FlowCheckInput.Click(view, craftAt), 3);
        Add(() => FlowCheckInput.Click(view, craftAt + new Vector2(80, 80)), 8);
        Add(() => Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnBody(padBody), $"two clicks 113 px apart must not focus the craft, the focus is {flight.CameraFocus}"), 2);
        WaitSeconds(MapCameraRules.DoubleClickSeconds * 2.0);
        Add(() => FlowCheckInput.Click(view, flight.ScreenPositionOf(MapCameraRules.CameraFocus.OnCraft(0)) ?? craftAt), 3);
        Add(() => FlowCheckInput.Click(view, flight.ScreenPositionOf(MapCameraRules.CameraFocus.OnCraft(0)) ?? craftAt), 8);
        Add(() => Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnCraft(0), $"a double click back on the craft must focus it, the focus is {flight.CameraFocus}"), 2);
        _keys["doubleClicks"] = clicks;

        // ---- the zoom keys on the craft ----
        var zoomOut = Bind(flight, "camera.zoom_out");
        var zoomIn = Bind(flight, "camera.zoom_in");
        var zoomLog = new List<object?>();
        double d0 = 0;
        void ZoomStart(Key key, double direction)
        {
            _zoomDirection = direction;
            d0 = camera.Distance;
            _zoomProduct = 1.0;
            _zoomFrames = 0;
            _zoomHeld = true;
            Press(key);
        }
        void ZoomEnd(Key key, string what, bool outward)
        {
            Release(key);
            _zoomHeld = false;
            var ratio = camera.Distance / d0;
            zoomLog.Add(new Dictionary<string, object?> { ["key"] = what, ["from"] = d0, ["to"] = camera.Distance, ["ratio"] = ratio, ["expectedProduct"] = _zoomProduct });
            Check(outward ? ratio > 1.1 : ratio < 0.9, $"{what}: the distance must {(outward ? "grow" : "shrink")}, {d0:F2} -> {camera.Distance:F2}");
            // Plan 342: the key press and release land on a frame either side of the scenario's own count, so the flight applied the multiplier on N-2 to N+2 of the frames counted here.
            // The allowance is the logarithm of two frames' worth of zoom plus 2 %, scaled to the run instead of a flat 10 % (which a short run of a fast frame rate broke).
            var perFrame = _zoomFrames > 0 ? Math.Abs(Math.Log(_zoomProduct)) / _zoomFrames : 0.0;
            var allowance = 2.0 * perFrame + 0.02;
            Check(Math.Abs(Math.Log(ratio / _zoomProduct)) < allowance, $"{what}: the distance ratio {ratio:F3} must match the shared multiplier's product {_zoomProduct:F3} within two frames' worth ({allowance:F3} in log)");
        }
        Add(() => ZoomStart(zoomOut, +1.0), 20);
        Add(() => ZoomEnd(zoomOut, "PageDown held", true), 3);
        Add(() => ZoomStart(zoomIn, -1.0), 20);
        Add(() => ZoomEnd(zoomIn, "PageUp held", false), 3);
        // limits on the craft
        Add(() => Press(zoomOut), 3, () => camera.Distance >= MapCameraRules.FlightMaxOrbitMetres - 1e-6);
        Add(() => { }, 30);
        Add(() =>
        {
            Release(zoomOut);
            zoomLog.Add(new Dictionary<string, object?> { ["pageDownHeldLong"] = camera.Distance, ["max"] = MapCameraRules.FlightMaxOrbitMetres });
            Check(Math.Abs(camera.Distance - MapCameraRules.FlightMaxOrbitMetres) < 1e-6, $"PageDown must stop at {MapCameraRules.FlightMaxOrbitMetres} m on a craft, it is {camera.Distance}");
            Shot("input-zoom-out-30km.png");
        }, 2);
        Add(() => Press(zoomIn), 3, () => camera.Distance <= 3.0 + 1e-6);
        Add(() => { }, 30);
        Add(() =>
        {
            Release(zoomIn);
            zoomLog.Add(new Dictionary<string, object?> { ["pageUpHeldLong"] = camera.Distance, ["min"] = 3.0 });
            Check(Math.Abs(camera.Distance - 3.0) < 1e-6, $"PageUp must stop at 3 m on a craft, it is {camera.Distance}");
            camera.Distance = startDistance;
        }, 2);
        // the limit on no focus: 1.2 radii
        AddTap(backKey, () => FocusCheck("Backspace before the body zoom", none, null));
        Add(() => Press(zoomOut), 40);
        Add(() => Release(zoomOut), 2);
        Add(() => Press(zoomIn), 3, () => camera.Distance <= MapCameraRules.OrbitMinMetres(false, false, Radius(padBody)) + 1.0);
        Add(() => { }, 20);
        Add(() =>
        {
            Release(zoomIn);
            var min = MapCameraRules.OrbitMinMetres(false, false, Radius(padBody));
            zoomLog.Add(new Dictionary<string, object?> { ["pageUpOnNone"] = camera.Distance, ["min1p2Radii"] = min });
            Check(Math.Abs(camera.Distance - min) < 1.0, $"PageUp on no focus must stop at 1.2 radii ({min:F0} m), it is {camera.Distance:F0}");
        }, 2);
        // back on the craft for the end picture
        AddTap(tabKey, () => { }, Key.Shift);
        Add(() => Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnCraft(0), $"Shift+Tab from no focus must land on the craft, the focus is {flight.CameraFocus}"), 3);
        _keys["zoom"] = zoomLog;

        // ---- plan 323: the time-warp keys read by key POSITION (a Nordic layout types - at the US Slash position), B brakes the craft and boards from outside ----
        var nordic = new List<object?>();
        Add(() => FlowCheckInput.PhysicalKey(Key.Period, Key.Period, true), 4);
        Add(() =>
        {
            FlowCheckInput.PhysicalKey(Key.Period, Key.Period, false);
            nordic.Add(new Dictionary<string, object?> { ["warpFasterPeriod"] = input.Warp });
            // Plan 436: the pad is in the atmosphere, where the first on-rails rate is refused: the key was read when the rate rose or was shown refused.
            Check(input.Warp > 1.0 || input.RefusedRate is > 1.0, $"the warp-faster key (the Period position) must raise the warp or show it refused, it is {input.Warp}, refused {input.RefusedRate}");
        }, 3);
        Add(() => FlowCheckInput.PhysicalKey(Key.Slash, Key.Minus, true), 4);
        Add(() =>
        {
            FlowCheckInput.PhysicalKey(Key.Slash, Key.Minus, false);
            nordic.Add(new Dictionary<string, object?> { ["warpResetNordicSlashPosition"] = input.Warp });
            Check(Math.Abs(input.Warp - 1.0) < 1e-9, $"a key at the Slash position that types a minus sign (a Nordic layout) must reset the warp, it is {input.Warp}");
        }, 3);
        var brakeKey = Bind(flight, "flight.brake");
        AddTap(Bind(flight, "camera.focus_primary_craft"), () => { });
        // Plan 360: a rocket keeps A as yaw left (the plane layout swaps it for planes only).
        var yawLeftKey = Bind(flight, "flight.yaw_negative");
        Add(() => Press(yawLeftKey), 4);
        Add(() =>
        {
            var controls = session.CurrentControls;
            Release(yawLeftKey);
            nordic.Add(new Dictionary<string, object?> { ["rocketYawLeftKey"] = new[] { controls.YawRate, controls.RollRate } });
            Check(controls.YawRate < -0.01 && Math.Abs(controls.RollRate) < 1e-9, $"A in a rocket must yaw left, yaw {controls.YawRate} roll {controls.RollRate}");
        }, 3);
        Add(() => Press(brakeKey), 4);
        Add(() =>
        {
            var brake = session.CurrentControls.Brake;
            Release(brakeKey);
            nordic.Add(new Dictionary<string, object?> { ["brakeHeldInCraft"] = brake });
            Check(brake > 0.99, $"B in the craft must brake, the brake control is {brake}");
        }, 3);
        var outKey = Bind(flight, "crew.go_outside");
        var boardKey = Bind(flight, "crew.board");
        nordic.Add(new Dictionary<string, object?> { ["brakeKey"] = brakeKey.ToString(), ["boardKey"] = boardKey.ToString(), ["goOutsideKey"] = outKey.ToString() });
        Check(brakeKey == boardKey && brakeKey == Key.B, $"the brake and the board key are both B by default ({brakeKey}, {boardKey})");
        // The pod of a rocket on the pad is a long fall above the ground and a falling person is too fast to board, so B is pressed the moment the person is outside.
        Add(() => Press(outKey), 2);
        Add(() =>
        {
            Release(outKey);
            nordic.Add(new Dictionary<string, object?> { ["afterGoOutside"] = session.PrimaryKind.ToString(), ["whyCannotBoard"] = session.WhyCannotBoard() });
            Check(session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva, $"the go-outside key must put a person outside, the controlled vessel is {session.PrimaryKind}");
            Press(boardKey);
        }, 3);
        Add(() =>
        {
            Release(boardKey);
            nordic.Add(new Dictionary<string, object?> { ["kindAfterB"] = session.PrimaryKind.ToString() });
            Check(session.PrimaryKind == Periapsis.Sim.World.VesselKind.Craft, $"B outside must board the craft again, the controlled vessel is {session.PrimaryKind}");
        }, 3);
        _keys["physicalKeysAndBoarding"] = nordic;

        // ---- a double click on another person takes control of them; on a craft it only focuses (owner, playtest) ----
        var switchLog = new List<object?>();
        var crewNames = Array.Empty<string>();
        var evaKind = Periapsis.Sim.World.VesselKind.Eva;
        int IndexOfKind(Periapsis.Sim.World.VesselKind kind, bool notControlled)
        {
            for (var i = 0; i < session.World.Vessels.Count; i++)
            {
                if (session.World.Vessels[i].Kind == kind && (!notControlled || i != DemoFreePlaySession.PrimaryVesselIndex))
                    return i;
            }
            return -1;
        }
        void DoubleClickOn(MapCameraRules.CameraFocus target, string what)
        {
            var at = flight.ScreenPositionOf(target);
            Check(at is not null && view.GetVisibleRect().HasPoint(at.Value), $"{what}: the target must be on screen to click, it is at {at}");
            switchLog.Add(new Dictionary<string, object?> { ["target"] = what, ["screen"] = at is { } p ? new[] { p.X, p.Y } : null });
            if (at is { } hit)
            {
                FlowCheckInput.Click(view, hit);
                _switchClickAt = hit;
            }
        }
        Add(() =>
        {
            crewNames = session.PrimaryCrew.Values.SelectMany(n => n).ToArray();
            switchLog.Add(new Dictionary<string, object?> { ["crew"] = string.Join(",", crewNames) });
            Check(crewNames.Length >= 2, $"the double click on a person needs two people aboard, the craft has {crewNames.Length}");
            if (crewNames.Length >= 2)
                Check(session.GoEva(crewNames[0]) is null, "the first person must go outside");
        }, 120);
        Add(() =>
        {
            if (crewNames.Length < 2)
                return;
            Check(session.SwitchControlTo(IndexOfKind(Periapsis.Sim.World.VesselKind.Craft, true)) is null, "control must go back to the craft");
        }, 5);
        Add(() =>
        {
            if (crewNames.Length >= 2)
                Check(session.GoEva(crewNames[1]) is null, "the second person must go outside");
        }, 120);
        // the first person fell to the pad, the second hangs on the pod's ladder 25 m up: the camera looks at the one on the pad (the screen centre, clear of the navball) with the other above
        Add(() =>
        {
            camera.Distance = 70.0;
            flight.FlightKeys!.Focus = MapCameraRules.CameraFocus.OnCraft(IndexOfKind(evaKind, true));
        }, 10);
        Add(() => Shot("input-person-before-doubleclick.png"), 2);
        WaitSeconds(MapCameraRules.DoubleClickSeconds * 2.0);
        Add(() =>
        {
            var other = IndexOfKind(evaKind, true);
            Check(other >= 0, "the first person must still be outside");
            DoubleClickOn(MapCameraRules.CameraFocus.OnCraft(other), "the other person");
        }, 3);
        Add(() => FlowCheckInput.Click(view, _switchClickAt), 8);
        Add(() =>
        {
            Check(session.PrimaryKind == evaKind && session.EvaPerson == crewNames[0], $"a double click on the other person must give them control, the controlled person is {session.EvaPerson}");
            Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnCraft(DemoFreePlaySession.PrimaryVesselIndex), $"the camera must follow the newly controlled person, the focus is {flight.CameraFocus}");
            switchLog.Add(new Dictionary<string, object?> { ["afterDoubleClickOnPerson"] = session.EvaPerson, ["focus"] = flight.CameraFocus.ToString() });
            Shot("input-person-after-doubleclick.png");
        }, 10);
        // a double click on the craft only focuses it
        WaitSeconds(MapCameraRules.DoubleClickSeconds * 2.0);
        Add(() => camera.Distance = 60.0, 6);
        Add(() => DoubleClickOn(MapCameraRules.CameraFocus.OnCraft(IndexOfKind(Periapsis.Sim.World.VesselKind.Craft, true)), "the craft"), 3);
        Add(() => FlowCheckInput.Click(view, _switchClickAt), 8);
        Add(() =>
        {
            Check(session.PrimaryKind == evaKind && session.EvaPerson == crewNames[0], "a double click on a craft must not move control");
            Check(flight.CameraFocus == MapCameraRules.CameraFocus.OnCraft(IndexOfKind(Periapsis.Sim.World.VesselKind.Craft, true)), $"a double click on a craft must focus it, the focus is {flight.CameraFocus}");
            switchLog.Add(new Dictionary<string, object?> { ["afterDoubleClickOnCraft"] = session.EvaPerson, ["focus"] = flight.CameraFocus.ToString() });
            _keys["doubleClickSwitch"] = switchLog;
            // the staging steps below fly the craft
            Check(session.SwitchControlTo(IndexOfKind(Periapsis.Sim.World.VesselKind.Craft, true)) is null, "control must go back to the craft");
            flight.FlightKeys!.Focus = MapCameraRules.CameraFocus.OnCraft(DemoFreePlaySession.PrimaryVesselIndex);
        }, 5);

        // ---- last: full throttle and stage (this changes the craft count, so it is after every focus check): thrust-to-weight is a number, the fuel bar sits on a burning row ----
        AddTap(Bind(flight, "flight.throttle_max"), () => { });
        AddTap(Bind(flight, "flight.stage"), () => { });
        WaitSeconds(1.5);
        Add(() => CheckReadouts(flight, true), 3);
    }

    /// <summary>The data rows and the stage stack's fuel bar against the snapshot (plan 308).</summary>
    private void CheckReadouts(Boot flight, bool afterStaging)
    {
        var session = flight.Session!;
        var hud = flight.FlightHud!;
        var snapshot = session.BuildFlightHudSnapshot()!.Value;
        // Plan 2029: the orbit box is the readouts mod's panel (found by its key; the mod's own check covers its texts).
        var orbit = Periapsis.GodotHead.Mods.ModFlightPanels.Find(Periapsis.Mod.Readouts.Head.OrbitReadoutPanel.PanelKey) as Periapsis.Mod.Readouts.Head.OrbitReadoutPanel;
        var data = orbit?.Data ?? default;
        var expected = new Periapsis.Mod.Readouts.Head.OrbitReadoutPanel.DataTexts(
            HudText.ApoapsisValue(snapshot), HudText.PeriapsisValue(snapshot), HudText.TwrValue(snapshot), HudText.TotalDeltaVValue(snapshot.CraftTotalDeltaV));
        var panel = orbit?.Box ?? hud.Readouts!.StatusPanel;
        var rect = new Rect2(panel.GlobalPosition, panel.Size);
        var inside = flight.GetViewport().GetVisibleRect().Encloses(rect);
        var rows = snapshot.StageStack;
        var fuelRow = StageStack.FuelBarRowIndex(rows);
        var cards = hud.Stack!.Cards;
        var fuelOk = rows is not null && fuelRow >= 0 && cards.Count == rows.Count;
        var fuelLog = new List<object?>();
        if (fuelOk)
        {
            for (var i = 0; i < cards.Count; i++)
            {
                var shown = cards[i].FuelBarShown;
                var cardOk = shown == (i == fuelRow) && cards[i].DeltaVText == "Δv " + HudText.FormatStageDeltaV(rows![i].DeltaVMetresPerSecond);
                if (i == fuelRow)
                    cardOk &= Math.Abs(cards[i].FuelFraction - (rows![i].DeltaVFraction ?? rows![i].FuelFraction)) < 0.002; // the bar keeps three decimals; plan 1540: it follows the Δv text
                fuelOk &= cardOk;
                fuelLog.Add(new Dictionary<string, object?> { ["stage"] = cards[i].Stage, ["shown"] = shown, ["fraction"] = cards[i].FuelFraction, ["snapshotFraction"] = rows![i].DeltaVFraction ?? rows![i].FuelFraction, ["deltaV"] = cards[i].DeltaVText });
            }
        }
        _keys[afterStaging ? "readoutsAfterStaging" : "readouts"] = new Dictionary<string, object?>
        {
            ["apoapsis"] = data.Apoapsis, ["periapsis"] = data.Periapsis, ["twr"] = data.Twr,["totalDeltaV"] = data.TotalDeltaV,
            ["snapshotApoapsisMetres"] = snapshot.ApoapsisAltitudeMetres, ["snapshotPeriapsisMetres"] = snapshot.PeriapsisAltitudeMetres, ["snapshotTwr"] = snapshot.ThrustToWeightRatio,
            ["snapshotHeading"] = snapshot.HeadingDegrees, ["snapshotPitch"] = snapshot.PitchDegrees, ["snapshotRoll"] = snapshot.RollDegrees, ["snapshotTotalDeltaV"] = snapshot.CraftTotalDeltaV,
            ["panelRect"] = new[] { rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y }, ["panelInsideViewport"] = inside, ["fuelRow"] = fuelRow, ["cards"] = fuelLog,
        };
        Check(data == expected, $"the data rows must equal the HudText over the snapshot: drawn {data}, expected {expected}");
        Check(snapshot.CraftTotalDeltaV > 0, $"Kerbal X on the pad must have delta-v ({snapshot.CraftTotalDeltaV})");
        Check(!afterStaging || snapshot.ThrustToWeightRatio > 0.5, $"after staging the engines Kerbal X must have a thrust-to-weight over 0.5 ({snapshot.ThrustToWeightRatio})");
        Check(afterStaging || snapshot.ThrustToWeightRatio >= 0, "thrust-to-weight is never negative");
        Check(inside, "the data panel must lie inside the viewport");
        Check(fuelOk, "the fuel bar must sit on the row StageStack.FuelBarRowIndex picks with that row's fuel fraction, and each card's delta-v must read the row's");
        Shot(afterStaging ? "input-readouts-staged.png" : "input-readouts.png");
    }
}
