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

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The measurements of the harness scenario <c>map</c> (plan 269), run with <c>-site orbit</c>. Every key and mouse action is a synthetic event pushed into the
/// viewport (so the real <see cref="MapView"/> input handling runs). Phases, in scenario seconds:
/// <list type="number">
/// <item><description>0.5: the vessel is put on an ellipse about the home body (periapsis 120 km, apoapsis 800 km above the surface); 1.0: M.</description></item>
/// <item><description>1.5: the drawn vessel line is read back out of the uploaded mesh (the middle of each pair of ribbon vertices, divided by the map scale, relative to the
/// attractor): its largest and smallest radius against a(1 +- e) of the sim's elements (held to 0.1 %); the Ap and Pe markers' positions the same way, and their label texts
/// against the text written out by hand from the elements; the ribbon width in pixels against the theme's. <c>map-home.png</c>.</description></item>
/// <item><description>1.8: one wheel notch (the distance must become 0.88 of what it was), a left drag (the yaw must turn by the pixels times the theme's radians per pixel).</description></item>
/// <item><description>2.0 to 2.5: the vessel is put on a transfer ellipse whose far side is where the moon will be (periapsis 100 km up, apoapsis at the moon's orbit radius, the
/// apoapsis direction taken from the moon's ephemeris half a period on): the patch line must be drawn about the moon, start at the end of the vessel's own line, and lie on and
/// inside the moon's sphere of influence about where the moon is at the crossing (taken from an independent <c>ForwardOrbitPath</c> walk). <c>map-transfer.png</c>.</description></item>
/// <item><description>3.0 on: Tab until the focus is the moon (the number of presses and every intermediate focus are known by hand from the body list order: vessel, none, body 0, 1, ...);
/// the map origin must then be the moon's position. Then double clicks on the vessel's dot and on the moon's sphere focus each. <c>map-moon.png</c> and, from higher up with the transfer in view, <c>map-patch.png</c>. M leaves the map.</description></item>
/// </list>
/// </summary>
public sealed partial class MapCheck
{
    private const double RadiusTolerance = 0.001;
    private const double WidthTolerance = 0.02;
    private const double PatchEdgeTolerance = 0.02;
    /// <summary>The home ellipse: periapsis and apoapsis altitudes above the surface (the periapsis is off 100 km so its label is not at the metre/kilometre switch).</summary>
    private const double HomePeriapsisAltitude = 120_000.0;
    private const double HomeApoapsisAltitude = 800_000.0;

    private readonly DemoFreePlaySession _session;
    private readonly MapView _map;
    private readonly OrbitCamera _flightCamera;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private readonly List<object> _tabFocus = new();

    private int _step;
    private double _nextAt = 0.5;
    private int _tabPresses;
    private int _munId = -1;
    private int _munIndex = -1;
    private int _expectedTabs;
    private double _tabUntil;
    private bool _done;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public MapCheck(DemoFreePlaySession session, MapView map, OrbitCamera flightCamera, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _session = session;
        _map = map;
        _flightCamera = flightCamera;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
    }

    private Viewport Viewport => _map.GetViewport();

    private void Key(Key key, bool shift = false)
    {
        Viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, ShiftPressed = shift });
        Viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false, ShiftPressed = shift });
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        Failed = true;
        _log("[Periapsis.Godot] map check FAILED: " + what);
    }

    /// <summary>Every pair of label rectangles shown in a shot must be disjoint (plan 296); the rectangles are recorded in the report.</summary>
    private void CheckLabels(string shot)
    {
        var rects = _map.Markers.LabelRects;
        var keys = new List<string>(rects.Keys);
        var overlaps = new List<string>();
        for (var i = 0; i < keys.Count; i++)
        {
            for (var j = i + 1; j < keys.Count; j++)
            {
                if (rects[keys[i]].Intersects(rects[keys[j]]))
                    overlaps.Add(keys[i] + "/" + keys[j]);
            }
        }
        var list = new Dictionary<string, object?>();
        foreach (var key in keys)
        {
            var r = rects[key];
            list[key] = $"{_map.Markers.Texts[key]} [{r.Position.X:F0},{r.Position.Y:F0} {r.Size.X:F0}x{r.Size.Y:F0}]";
        }
        _report["labels-" + shot] = new Dictionary<string, object?> { ["count"] = keys.Count, ["overlaps"] = overlaps.Count, ["rects"] = list };
        if (overlaps.Count > 0)
            Fail($"{shot}: label overlaps {string.Join(", ", overlaps)}");
    }

    private static string Fmt(double kilometres) => kilometres.ToString("0.0", CultureInfo.InvariantCulture);

    // ---- orbits --------------------------------------------------------------------------------------------------------------------

    /// <summary>Puts the vessel at the periapsis of an ellipse in the equatorial plane, periapsis towards <paramref name="periapsisAngle"/>.</summary>
    private void SetEllipse(double periapsisRadius, double apoapsisRadius, double periapsisAngle)
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            throw new InvalidOperationException("the map scenario needs a vessel under physics (-site orbit)");
        var a = 0.5 * (periapsisRadius + apoapsisRadius);
        var speed = Math.Sqrt(body.Mu * (2.0 / periapsisRadius - 1.0 / a));
        var c = Math.Cos(periapsisAngle);
        var s = Math.Sin(periapsisAngle);
        _session.SetPrimaryPhysics(new PhysicsState(
            phys.DominantBodyId, new Vec3(periapsisRadius * c, periapsisRadius * s, 0.0), new Vec3(-speed * s, speed * c, 0.0), _session.UniversalTime, phys.Mass));
    }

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

    private BodyRecord Moon(int homeId)
    {
        BodyRecord? best = null;
        foreach (var b in _session.World.Bodies)
        {
            if (b.ParentId == homeId && b.Ephemeris is { } eph && (best is null || eph.Elements.SemiMajorAxis < best.Value.Ephemeris!.Value.Elements.SemiMajorAxis))
                best = b;
        }
        return best ?? throw new InvalidOperationException("the home body has no moon");
    }

    // ---- driving -------------------------------------------------------------------------------------------------------------------

    /// <summary>Does what is due at scenario time <paramref name="t"/>: the orbit changes and the pushed events.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_done)
            return;
        switch (_step)
        {
            case 0 when PerfPadOnly && t >= 2.0 - 1e-9:
                // A pad frame-cost run: nothing but the perf views (the craft is left on the pad).
                _step = 40;
                PerfStart();
                break;
            case 0 when PerfPadOnly:
                break;
            case 0 when TargetingOnly && t >= 1.0 - 1e-9:
                // Plan 416: the targeting phase alone.
                _step = 100;
                break;
            case 0 when Markers739Only && t >= 1.0 - 1e-9:
                // Plan 739: the target marker phase alone.
                _step = 240;
                break;
            case 0 when Markers739Only:
                break;
            case 240:
                Markers739Drive(t);
                break;
            case 0 when NetworkOnly && t >= 1.0 - 1e-9:
                // Plan 429: the network phase alone.
                _step = 200;
                break;
            case 0 when NetworkOnly:
                break;
            case 0 when SurveyOnly && t >= 1.0 - 1e-9:
                // Plan 685: the abundance overlay alone.
                _step = 220;
                break;
            case 0 when SurveyOnly:
                break;
            case 0 when ScanMapOnly && t >= 1.0 - 1e-9:
                // Plan 1404: the big scan map alone.
                _step = 250;
                break;
            case 0 when ScanMapOnly:
                break;
            case >= 250 and < 290:
                ScanMapDrive(t);
                break;
            case 0 when TargetingOnly:
                break;
            case 0 when StartViewOnly && t >= 1.0 - 1e-9:
                // Plan 635: the start view alone.
                _step = 150;
                break;
            case 0 when StartViewOnly:
                break;
            case >= 150 and < 160:
                StartViewDrive(t);
                break;
            case 0 when LinePickOnly && t >= 1.0 - 1e-9:
                // Plan 571: the line-pick phase alone.
                _step = 140;
                break;
            case 0 when LinePickOnly:
                break;
            case >= 140 and < 150:
                LinePickDrive(t);
                break;
            case 0 when NodeMenuOnly && t >= 1.0 - 1e-9:
                // Plan 710: the node menu alone.
                _step = 160;
                break;
            case 0 when NodeMenuOnly:
                break;
            case >= 160 and < 170:
                NodeMenuDrive(t);
                break;
            case 0 when FocusHereOnly && t >= 1.0 - 1e-9:
                // Plan 1698: Focus here alone.
                _step = 450;
                break;
            case 0 when FocusHereOnly:
                break;
            case >= 450 and < 460:
                FocusHereDrive(t);
                break;
            case 0 when LockNoticeOnly && t >= 1.0 - 1e-9:
                // Plan 1482: the lock notice alone.
                _step = 300;
                break;
            case 0 when LockNoticeOnly:
                break;
            case >= 300 and < 310:
                LockNoticeDrive(t);
                break;
            case 0 when MoonsOnly && t >= 1.0 - 1e-9:
                // Plan 1654: the moons at far zoom alone.
                _step = 310;
                break;
            case 0 when MoonsOnly:
                break;
            case >= 310 and < 320:
                MoonsDrive(t);
                break;
            case 0 when CorrectionOnly && t >= 1.0 - 1e-9:
                // Plan 1658: the Transfer tool's course correction alone.
                _step = 320;
                break;
            case 0 when CorrectionOnly:
                break;
            case >= 320 and < 330:
                CorrectionDrive(t);
                break;
            case 0 when ContractsOnly && t >= 1.0 - 1e-9:
                // Plan 426: the contract orbit target alone.
                _step = 120;
                break;
            case 0 when ContractsOnly:
                break;
            case 0 when t >= 0.5 - 1e-9:
                var home = Home();
                var radius = home.EquatorialRadius ?? 0;
                SetEllipse(radius + HomePeriapsisAltitude, radius + HomeApoapsisAltitude, 0.7);
                _step = 1;
                break;
            case 1 when t >= 1.0 - 1e-9:
                Key(Godot.Key.M);
                // The whole ellipse in view: the entry framing is 2.5 radii of the body, less than the apoapsis from the vessel.
                _map.Camera.OrbitMetres = 4.0e6;
                _step = 2;
                break;
            case 3 when t >= 1.8 - 1e-9:
                InputTests();
                _step = 4;
                break;
            case 4 when t >= 2.0 - 1e-9:
                StartTransfer();
                _step = 5;
                break;
            case 6 when t >= 3.0 - 1e-9:
                StartTabs();
                _step = 7;
                break;
            case 7 when t >= _tabUntil - 1e-9 && _tabPresses < _expectedTabs:
                Key(Godot.Key.Tab);
                _tabPresses++;
                _tabUntil = t + 0.1;
                break;
            case 9 when t >= _nextAt - 1e-9:
                // Zoomed out so that the moon, the home body and the vessel are all on screen for the clicks.
                _map.Camera.OrbitMetres = ClickZooms[_zoomTry];
                _nextAt = t + 0.1;
                _step = 91;
                break;
            case 91 when t >= _nextAt - 1e-9:
                // Plan 715: at a small window the HUD (the navball) can sit over the vessel's dot, and a click there is the HUD's, rightly. Try another zoom first.
                if (_zoomTry < ClickZooms.Length - 1 && _map.Markers.Screen.TryGetValue("vessel", out var dotAt) && CoveredBy(Viewport, dotAt))
                {
                    _zoomTry++;
                    _step = 9;
                    break;
                }
                ClickTests();
                _step = 10;
                break;
            case 11 when t >= _nextAt - 1e-9:
                Key(Godot.Key.M);
                _step = 12;
                break;
            case >= 60 and < 70:
                OrbitsDrive(t);
                break;
            case >= 70 and < 80:
                EncounterDrive(t);
                break;
            case (>= 100 and < 120) or 130 or 131: // 130, 131: plan 1565's far-zoom check at the end of the targeting phase
                TargetingDrive(t);
                break;
            case >= 120 and < 140:
                ContractsDrive(t);
                break;
            case >= 200 and < 220:
                NetworkDrive(t);
                break;
            case >= 220 and < 230:
                SurveyDrive(t);
                break;
        }
    }

    /// <summary>Reads what is due at scenario time <paramref name="t"/> after the step, the pose and the map update.</summary>
    public void Sample(double t)
    {
        if (_done)
            return;
        switch (_step)
        {
            case 2 when t >= 1.5 - 1e-9:
                ReadHome();
                _nextAt = t + 0.15;
                _step = 21;
                break;
            case 21 when t >= _nextAt - 1e-9:
                CheckLabels("map-home");
                _saveShot(System.IO.Path.Combine(_outDir, "map-home.png"));
                _step = 3;
                break;
            case 5 when t >= 2.5 - 1e-9:
                ReadTransfer();
                _nextAt = t + 0.15;
                _step = 51;
                break;
            case 51 when t >= _nextAt - 1e-9:
                CheckLabels("map-transfer");
                _saveShot(System.IO.Path.Combine(_outDir, "map-transfer.png"));
                _step = 6;
                break;
            case 7:
                RecordTabFocus();
                if (_tabPresses >= _expectedTabs && t >= _tabUntil - 1e-9)
                {
                    ReadFocusResult();
                    _nextAt = t + 0.3;
                    _step = 8;
                }
                break;
            case 8 when t >= _nextAt - 1e-9:
                CheckLabels("map-moon");
                _saveShot(System.IO.Path.Combine(_outDir, "map-moon.png"));
                // Out far enough and from above that the patch, drawn about where the moon will be at the crossing, is in view.
                _map.Camera.OrbitMetres = 1.6e7;
                _map.Camera.Pitch = 1.45;
                _nextAt = t + 0.2;
                _step = 81;
                break;
            case 81 when t >= _nextAt - 1e-9:
                CheckLabels("map-patch");
                _saveShot(System.IO.Path.Combine(_outDir, "map-patch.png"));
                _nextAt = t + 0.1;
                _step = 9;
                break;
            case 10:
                ReadClicks();
                _nextAt = t + 0.2;
                _step = 30;
                break;
            case >= 30 and < 40:
                LightSample(t);
                break;
            case >= 40 and < 60:
                PerfSample(t);
                break;
            case >= 60 and < 70:
                OrbitsSample(t);
                break;
            case >= 70 and < 81:
                EncounterSample(t);
                break;
            case >= 100 and < 120:
                TargetingSample(t);
                break;
            case >= 140 and < 150:
                LinePickSample(t);
                break;
            case >= 150 and < 160:
                StartViewSample(t);
                break;
            case >= 160 and < 170:
                NodeMenuSample(t);
                break;
            case >= 300 and < 310:
                LockNoticeSample(t);
                break;
            case >= 200 and < 220:
                NetworkSample(t);
                break;
            case >= 220 and < 231:
                SurveySample(t);
                break;
            case 241:
                Markers739Sample(t);
                break;            case 242 or 243:
                Nodes1427Sample(t);
                break;
            case 12 when t >= _nextAt - 1e-9:
                ReadLeave();
                if (PerfEnabled)
                {
                    PerfStart();
                    break;
                }
                Key(Godot.Key.M);
                _nextAt = t + 0.3;
                _step = 60;
                break;
        }
    }

    // ---- phase 1: the home orbit ---------------------------------------------------------------------------------------------------

    private (double Radius, double Rp, double Ra) Elements(BodyRecord home)
    {
        var el = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Elements;
        return (home.EquatorialRadius ?? 0.0, el.SemiMajorAxis * (1 - el.Eccentricity), el.SemiMajorAxis * (1 + el.Eccentricity));
    }

    private Vector3 CentreMetres(int bodyId) =>
        GodotFrames.Position(_session.World.BodyPositions[bodyId] - _map.Origin);

    private bool CentreLineRadii(OrbitLineKind kind, int owner, out double min, out double max, out int count, out int attractor)
    {
        min = double.MaxValue;
        max = 0;
        count = 0;
        attractor = -1;
        if (!_map.LineNodes.TryReadCentreLine(kind, owner, out var points, out attractor, out _))
            return false;
        var centre = CentreMetres(attractor);
        foreach (var p in points)
        {
            var r = (p / MapView.MapScale - centre).Length();
            min = Math.Min(min, r);
            max = Math.Max(max, r);
        }
        count = points.Length;
        return true;
    }

    private void ReadHome()
    {
        var home = Home();
        var (radius, rp, ra) = Elements(home);
        var section = new Dictionary<string, object?>
        {
            ["simPeriapsisRadius"] = Math.Round(rp, 3),
            ["simApoapsisRadius"] = Math.Round(ra, 3),
            ["mapShown"] = _map.Active,
        };
        if (!_map.Active)
            Fail("the map is not shown after M");
        if (!CentreLineRadii(OrbitLineKind.Vessel, DemoFreePlaySession.PrimaryVesselIndex, out var min, out var max, out var count, out var attractor))
        {
            Fail("the vessel line is not drawn");
            _report["home"] = section;
            return;
        }
        var apError = Math.Abs(max - ra) / ra;
        var peError = Math.Abs(min - rp) / rp;
        section["drawnLinePoints"] = count;
        section["drawnApoapsisRadius"] = Math.Round(max, 3);
        section["drawnPeriapsisRadius"] = Math.Round(min, 3);
        section["apoapsisRelativeError"] = apError;
        section["periapsisRelativeError"] = peError;
        section["tolerance"] = RadiusTolerance;
        if (apError > RadiusTolerance) Fail($"drawn apoapsis radius {max:F1} vs sim {ra:F1}");
        if (peError > RadiusTolerance) Fail($"drawn periapsis radius {min:F1} vs sim {rp:F1}");

        // The markers: where the dots are, and what they say.
        var centre = CentreMetres(attractor);
        var markers = new Dictionary<string, object?>();
        foreach (var marker in _map.LastSet.Markers)
        {
            var isAp = marker.Kind == OrbitMarkerKind.Apoapsis;
            var expectedRadius = isAp ? ra : rp;
            var drawn = (GodotFrames.Position(marker.Position) - centre).Length();
            var error = Math.Abs(drawn - expectedRadius) / expectedRadius;
            var expectedText = (isAp ? "Ap " : "Pe ") + Fmt((expectedRadius - radius) / 1000.0) + " km";
            var key = isAp ? "ap" : "pe";
            _map.Markers.Texts.TryGetValue(key, out var shown);
            markers[key] = new Dictionary<string, object?>
            {
                ["radius"] = Math.Round(drawn, 3),
                ["relativeError"] = error,
                ["altitude"] = Math.Round(marker.AltitudeMetres, 3),
                ["expectedText"] = expectedText,
                ["shownText"] = shown,
            };
            if (error > RadiusTolerance) Fail($"{key} marker radius {drawn:F1} vs sim {expectedRadius:F1}");
            if (shown != expectedText) Fail($"{key} label '{shown}' vs '{expectedText}'");
        }
        if (markers.Count != 2)
            Fail($"expected 2 markers, got {markers.Count}");
        section["markers"] = markers;

        // The ribbon's width is the theme's number of pixels at its first point.
        var viewportHeight = _map.GetViewport().GetVisibleRect().Size.Y;
        if (_map.LineNodes.TryReadWidth(OrbitLineKind.Vessel, DemoFreePlaySession.PrimaryVesselIndex, _map.Camera.GlobalPosition, out var width, out var distance))
        {
            var pixels = width / (2.0 * Math.Tan(_map.Camera.Fov * Math.PI / 360.0) * distance) * viewportHeight;
            section["ribbonWidthPixels"] = Math.Round(pixels, 4);
            section["ribbonWidthExpected"] = UiTheme.Px(UiTheme.MapVesselOrbitWidth);
            if (Math.Abs(pixels - UiTheme.Px(UiTheme.MapVesselOrbitWidth)) > WidthTolerance * UiTheme.Px(UiTheme.MapVesselOrbitWidth))
                Fail($"ribbon width {pixels:F3} px vs {UiTheme.Px(UiTheme.MapVesselOrbitWidth):F3}");
        }
        section["focus"] = _map.CurrentFocusName;
        section["cameraDistanceMetres"] = _map.Camera.OrbitMetres;
        _report["home"] = section;
    }

    // ---- phase 2: wheel and drag ---------------------------------------------------------------------------------------------------

    private void InputTests()
    {
        var before = _map.Camera.OrbitMetres;
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = new Vector2(400, 300) });
        var after = _map.Camera.OrbitMetres;
        var wheelRatio = after / before;

        var yaw = _map.Camera.Yaw;
        var pitch = _map.Camera.Pitch;
        // Plan 331: the camera turns on a right drag, as in the other scenes; a left drag over empty space leaves it alone.
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(400, 300) });
        Viewport.PushInput(new InputEventMouseMotion { Position = new Vector2(420, 305), Relative = new Vector2(20, 5), ButtonMask = MouseButtonMask.Left });
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = new Vector2(420, 305) });
        var yawAfterLeft = _map.Camera.Yaw;
        var pitchAfterLeft = _map.Camera.Pitch;
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = new Vector2(400, 300) });
        Viewport.PushInput(new InputEventMouseMotion { Position = new Vector2(440, 310), Relative = new Vector2(40, 10), ButtonMask = MouseButtonMask.Right });
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = new Vector2(440, 310) });
        // After the release the camera no longer follows the pointer.
        Viewport.PushInput(new InputEventMouseMotion { Position = new Vector2(500, 330), Relative = new Vector2(60, 20) });
        var expectedYaw = yaw - 40 * UiTheme.MapRadiansPerPixel;
        var expectedPitch = pitch + 10 * UiTheme.MapRadiansPerPixel;
        _report["input"] = new Dictionary<string, object?>
        {
            ["wheelNotchRatio"] = wheelRatio,
            ["wheelNotchExpected"] = 0.88,
            ["yawBefore"] = yaw,
            ["leftDragMovedYaw"] = Math.Abs(yawAfterLeft - yaw) > 1e-9,
            ["leftDragMovedPitch"] = Math.Abs(pitchAfterLeft - pitch) > 1e-9,
            ["yawAfter"] = _map.Camera.Yaw,
            ["yawExpected"] = expectedYaw,
            ["pitchAfter"] = _map.Camera.Pitch,
            ["pitchExpected"] = expectedPitch,
        };
        if (Math.Abs(wheelRatio - 0.88) > 1e-9) Fail($"wheel notch ratio {wheelRatio}");
        if (Math.Abs(yawAfterLeft - yaw) > 1e-9 || Math.Abs(pitchAfterLeft - pitch) > 1e-9) Fail("a left drag over empty space turned the camera");
        if (Math.Abs(_map.Camera.Yaw - expectedYaw) > 1e-6) Fail($"drag yaw {_map.Camera.Yaw} vs {expectedYaw}");
        if (Math.Abs(_map.Camera.Pitch - expectedPitch) > 1e-6) Fail($"drag pitch {_map.Camera.Pitch} vs {expectedPitch}");
    }

    // ---- phase 3: the transfer -----------------------------------------------------------------------------------------------------

    private void StartTransfer()
    {
        var home = Home();
        var moon = Moon(home.Id);
        _munId = moon.Id;
        var radius = home.EquatorialRadius ?? 0;
        var rp = radius + 100_000.0;
        var ra = moon.Ephemeris!.Value.Elements.SemiMajorAxis;
        var a = 0.5 * (rp + ra);
        var halfPeriod = Math.PI * Math.Sqrt(a * a * a / home.Mu);
        var moonAtArrival = TwoBody.StateFromElements(home.Mu, moon.Ephemeris.Value.Elements, _session.UniversalTime + halfPeriod).Position;
        var apoapsisAngle = Math.Atan2(moonAtArrival.Y, moonAtArrival.X);
        SetEllipse(rp, ra, apoapsisAngle + Math.PI);
        // A view that holds the home body, the whole transfer and the moon's orbit.
        _map.Camera.OrbitMetres = 3.2 * ra;
        _map.Camera.Pitch = 1.25;
        _map.Camera.Yaw = 0.0;
    }

    private void ReadTransfer()
    {
        var world = _session.World;
        var vesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
        var vessel = world.Vessels[vesselIndex].Vessel;
        var home = Home();
        var moon = Moon(home.Id);
        var section = new Dictionary<string, object?> { ["moonId"] = moon.Id, ["moonSoiRadius"] = moon.SphereOfInfluenceRadius };

        // The independent walk: where the sim says the path crosses the moon's sphere of influence, and where the moon is then.
        var truth = ForwardOrbitPath.Sample(vessel, world.Bodies, world.BodyPositions, world.BodyVelocities, world.UniversalTime, 2048);
        section["simNextBodyId"] = truth.NextBodyId;
        if (truth.NextBodyId != moon.Id)
        {
            Fail($"the transfer orbit does not reach the moon's sphere of influence (next body {truth.NextBodyId})");
            _report["transfer"] = section;
            return;
        }
        var crossingUt = truth.Crossing?.Ut ?? truth.Current[truth.Current.Count - 1].Ut;
        var moonAtCrossing = GodotFrames.Position(
            world.BodyPositions[home.Id] - _map.Origin + TwoBody.StateFromElements(home.Mu, moon.Ephemeris!.Value.Elements, crossingUt).Position);
        section["simCrossingUt"] = crossingUt;
        section["secondsToCrossing"] = crossingUt - world.UniversalTime;

        if (!_map.LineNodes.TryReadCentreLine(OrbitLineKind.Patch, vesselIndex, out var patch, out var patchAttractor, out _))
        {
            Fail("the patch line is not drawn");
            _report["transfer"] = section;
            return;
        }
        _map.LineNodes.TryReadCentreLine(OrbitLineKind.Vessel, vesselIndex, out var current, out _, out _);
        var soi = moon.SphereOfInfluenceRadius;
        double worst = 0;
        foreach (var p in patch)
            worst = Math.Max(worst, (p / MapView.MapScale - moonAtCrossing).Length());
        var first = (patch[0] / MapView.MapScale - moonAtCrossing).Length();
        var gap = (patch[0] - current[current.Length - 1]).Length() / MapView.MapScale;
        // Plan 1587: the same gap in the sampler's own numbers (the set's pick paths, doubles), to tell the sim from the mesh's single-precision vertices.
        PickPath? ownPath = null, patchPath = null;
        foreach (var pp in _map.LastSet.PickPaths)
        {
            if (pp.Index != 0)
                continue;
            if (pp.Later) patchPath ??= pp;
            else ownPath ??= pp;
        }
        if (ownPath is not null && patchPath is not null)
            section["simPatchStartToVesselLineEndMetres"] = Math.Round(((patchPath.Centre + patchPath.Points[0].Relative) - (ownPath.Centre + ownPath.Points[ownPath.Points.Count - 1].Relative)).Magnitude, 6);
        section["mapScale"] = MapView.MapScale;
        section["patchAttractorId"] = patchAttractor;
        section["patchPoints"] = patch.Length;
        section["patchFirstPointFromMoonAtCrossing"] = Math.Round(first, 1);
        section["patchFarthestPointFromMoonAtCrossing"] = Math.Round(worst, 1);
        section["patchStartToVesselLineEndMetres"] = Math.Round(gap, 3);
        section["vesselLinePoints"] = current.Length;
        if (patchAttractor != moon.Id) Fail($"patch attractor {patchAttractor}");
        if (patch.Length < 2) Fail("patch has fewer than 2 points");
        if (Math.Abs(first - soi) / soi > PatchEdgeTolerance) Fail($"patch starts {first:F0} m from the moon, its sphere of influence is {soi:F0} m");
        if (worst > soi * (1 + PatchEdgeTolerance)) Fail($"a patch point is {worst:F0} m from the moon, outside its sphere of influence {soi:F0} m");
        // Plan 1587: a ribbon is not rebuilt while its end points have moved less than OrbitLineNodes.StillPixels from the last build (plan 1578), so the two lines' ends can be that far apart in the mesh
        // (102.9 m here, the sampler's own pick paths 2e-6 m apart): the gap is judged against twice that many pixels where it is drawn, and exactly in the sampler's numbers.
        var camera = _map.Camera;
        var perPixel = 2.0 * Math.Tan(Mathf.DegToRad(camera.Fov) * 0.5) / Math.Max(Viewport.GetVisibleRect().Size.Y, 1.0f);
        var metresPerPixel = perPixel * (camera.GlobalPosition - patch[0]).Length() / MapView.MapScale;
        var allowed = Math.Max(100.0, 2.0 * OrbitLineNodes.StillPixels * metresPerPixel);
        section["lineEndsAllowedGapMetres"] = Math.Round(allowed, 1);
        if (gap > allowed) Fail($"patch starts {gap:F1} m from the end of the vessel line (allowed {allowed:F1} m: {OrbitLineNodes.StillPixels} px of rebuild tolerance, twice)");
        if (section.TryGetValue("simPatchStartToVesselLineEndMetres", out var simGap) && simGap is double sg && sg > 1.0) Fail($"the sampler's patch starts {sg:F1} m from the end of its vessel line");
        _report["transfer"] = section;
    }

    // ---- phase 4: focus cycle ------------------------------------------------------------------------------------------------------

    private void StartTabs()
    {
        var world = _session.World;
        _munIndex = -1;
        for (var i = 0; i < world.Bodies.Count; i++)
        {
            if (world.Bodies[i].Id == _munId)
                _munIndex = i;
        }
        // Slots: bodies 0..n-1, then the one vessel, then none. From the vessel: Tab -> none, Tab -> body 0, ... so body k is reached by k + 2 presses.
        _expectedTabs = _munIndex + 2;
        _tabPresses = 0;
        _tabUntil = 0;
        _tabFocus.Clear();
    }

    private void RecordTabFocus()
    {
        if (_tabFocus.Count < _tabPresses)
            _tabFocus.Add(_map.CurrentFocusName);
    }

    private void ReadFocusResult()
    {
        var world = _session.World;
        var expectedNames = new List<string> { Periapsis.Data.Localization.OwnText.Get("#PERI_map_no_focus") };
        for (var i = 0; i <= _munIndex; i++)
            expectedNames.Add(world.Bodies[i].Name ?? Periapsis.Data.Localization.OwnText.Get("#PERI_map_body_n", world.Bodies[i].Id.ToString()));
        var moonPosition = world.BodyPositions[_munId];
        var originGap = (_map.Origin - moonPosition).Magnitude;
        var section = new Dictionary<string, object?>
        {
            ["presses"] = _tabPresses,
            ["expectedPresses"] = _expectedTabs,
            ["focusAfterEachPress"] = _tabFocus,
            ["expectedAfterEachPress"] = expectedNames,
            ["focusBodyId"] = _map.FocusBodyId,
            ["moonId"] = _munId,
            ["originToMoonMetres"] = originGap,
        };
        if (_map.FocusBodyId != _munId) Fail($"focus is body {_map.FocusBodyId} after {_tabPresses} presses, expected the moon {_munId}");
        if (_tabFocus.Count != expectedNames.Count) Fail("focus list length");
        else
        {
            for (var i = 0; i < expectedNames.Count; i++)
            {
                if ((string)_tabFocus[i] != expectedNames[i])
                    Fail($"after press {i + 1} the focus is '{_tabFocus[i]}', expected '{expectedNames[i]}'");
            }
        }
        if (originGap > 1e-6) Fail($"the map origin is {originGap} m from the moon");
        _report["focus"] = section;
    }

    // ---- phase 5: clicks and leaving -----------------------------------------------------------------------------------------------

    private static readonly double[] ClickZooms = { 4.0e7, 3.0e7, 5.5e7, 2.2e7, 7.0e7 };
    private int _zoomTry;

    /// <summary>Plan 715: true when a visible control that takes the mouse is drawn over the point.</summary>
    private static bool CoveredBy(Node node, Vector2 point)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Control control && control.IsVisibleInTree() && control.MouseFilter != Control.MouseFilterEnum.Ignore
                && control.GetGlobalRect().HasPoint(point))
                return true;
            if (child is CanvasItem { Visible: false })
                continue;
            if (CoveredBy(child, point))
                return true;
        }
        return false;
    }

    private void DoubleClick(Vector2 position)
    {
        for (var i = 0; i < 2; i++)
        {
            Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = position });
            Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = position });
        }
    }

    private void ClickTests()
    {
        // From the moon's focus: a double click on the vessel's dot, which is a few pixels from nowhere else.
        var section = new Dictionary<string, object?>();
        if (_map.Markers.Screen.TryGetValue("vessel", out var vessel))
        {
            section["vesselScreen"] = $"{vessel.X:0},{vessel.Y:0}";
            DoubleClick(vessel);
            section["afterDoubleClickOnVessel"] = _map.CurrentFocusName;
            if (_map.FocusVesselIndex != DemoFreePlaySession.PrimaryVesselIndex)
                Fail("a double click on the vessel did not focus it");
        }
        else
        {
            Fail("the vessel's dot is not on screen");
        }
        _report["clicks"] = section;
    }

    private void ReadClicks()
    {
        // Now on the vessel: a double click on the moon's sphere (the position the map projected for it).
        var section = (Dictionary<string, object?>)_report["clicks"]!;
        if (_map.BodyScreen.TryGetValue(_munId, out var moon))
        {
            DoubleClick(moon);
            section["afterDoubleClickOnMoon"] = _map.CurrentFocusName;
            section["moonFocused"] = _map.FocusBodyId == _munId;
            if (_map.FocusBodyId != _munId)
                Fail("a double click on the moon did not focus it");
            // Plan 970: double clicks at several spots inside the drawn disc (and just inside its edge) all focus it; no frame runs between them, so the projection holds.
            _map.BodyRadiusPixels.TryGetValue(_munId, out var radiusPixels);
            var size = Viewport.GetVisibleRect().Size;
            int tried = 0, focused = 0;
            foreach (var fraction in new[] { 0.0, 0.5, 0.9 })
            {
                for (var k = 0; k < 6; k++)
                {
                    var angle = k * System.Math.PI / 3.0;
                    var spot = moon + new Vector2((float)(System.Math.Cos(angle) * radiusPixels * fraction), (float)(System.Math.Sin(angle) * radiusPixels * fraction));
                    if (spot.X < 0 || spot.Y < 0 || spot.X >= size.X || spot.Y >= size.Y || (fraction == 0.0 && k > 0))
                        continue;
                    _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                    DoubleClick(spot);
                    tried++;
                    if (_map.FocusBodyId == _munId)
                        focused++;
                }
            }
            section["moonDiscRadiusPixels"] = radiusPixels;
            section["discDoubleClicks"] = $"{focused}/{tried}";
            if (focused != tried)
                Fail($"only {focused} of {tried} double clicks inside the moon's disc focused it");
        }
        else
        {
            Fail("the moon is not on screen after refocusing the vessel");
        }
    }

    private void ReadLeave()
    {
        var current = Viewport.GetCamera3D();
        var section = new Dictionary<string, object?>
        {
            ["mapShown"] = _map.Active,
            ["flightCameraCurrent"] = current == _flightCamera,
        };
        if (_map.Active) Fail("the map is still shown after the second M");
        if (current != _flightCamera) Fail("the flight camera is not current after leaving the map");
        _report["leave"] = section;
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        _report["failures"] = _failures;
        _report["pass"] = !Failed && _done;
        if (!_done)
            Failed = true;
        return _report;
    }
}
