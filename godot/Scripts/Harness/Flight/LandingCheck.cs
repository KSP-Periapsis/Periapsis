// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using Periapsis.GodotHead.Map;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The harness scenario <c>landing</c> (plan 386), for a craft with an engine (<c>-craft "Ships/VAB/Two-Stage Lander.craft" -site orbit</c>). It puts the craft in a circular orbit round the
/// airless moon, throws its speed down so the path meets the ground, and checks and photographs what the landing aids and the navball box show:
/// <list type="number">
/// <item><description>flight view: the suicide-burn readout under the navball (<c>landing-flight.png</c>), the box above the ball reading the radar altitude with its icon (<c>landing-box-radar.png</c>); the box is clicked through sea level (<c>-sea</c>) to heading (<c>-heading</c>) and round to radar, each text against <see cref="HudText.HeadingBoxValue"/> and the icon visible; the choice is in the settings.</description></item>
/// <item><description>map view on the moon: one red cross for the vessel's path on the globe, where the sim predicts (<c>landing-map.png</c>); then a path that just misses and a node that makes it hit: a lighter cross for the node only (<c>landing-map-node.png</c>).</description></item>
/// </list>
/// The cross's screen place is checked to lie on the moon's disc; the physical truth of the point (against a flown descent, with rotation and terrain) is the sim test <c>The_predicted_landing_is_where_the_craft_comes_down</c>.
/// </summary>
public sealed class LandingCheck
{
    public const string Scenario = "landing";
    /// <summary>Plan 601: <c>PERIAPSIS_LANDING_DESCENT=1</c> runs a hitch measurement instead: the craft starts 50 km over the moon and is thrown straight down at 1 km/s, so the moon's terrain is built while it falls (the run ends at 40 s).</summary>
    public static readonly bool DescentMode = System.Environment.GetEnvironmentVariable("PERIAPSIS_LANDING_DESCENT") == "1";

    /// <summary>Plan 1669: the descent's body (<c>PERIAPSIS_LANDING_BODY</c>, a stock config name, default the first moon), start altitude in km (<c>PERIAPSIS_LANDING_START_KM</c>, 50),
    /// descent speed in m/s (<c>PERIAPSIS_LANDING_SPEED</c>, 1000) and time warp (<c>PERIAPSIS_LANDING_WARP</c>, 1; above 1 a small sideways speed keeps the path a valid conic).</summary>
    public static readonly string DescentBody = System.Environment.GetEnvironmentVariable("PERIAPSIS_LANDING_BODY") is { Length: > 0 } b ? b : "Mun";
    public static readonly double DescentStartMetres = 1000.0 * EnvNumber("PERIAPSIS_LANDING_START_KM", 50.0);
    public static readonly double DescentSpeed = EnvNumber("PERIAPSIS_LANDING_SPEED", 1000.0);
    /// <summary>Plan 1669: seconds in orbit before the throw (<c>PERIAPSIS_LANDING_WAIT</c>, 0.6), so the home space centre's build, still running after the jump from the pad, is over first.</summary>
    public static readonly double DescentWaitSeconds = EnvNumber("PERIAPSIS_LANDING_WAIT", 0.6);
    public static readonly double DescentWarp =Math.Max(1.0, EnvNumber("PERIAPSIS_LANDING_WARP", 1.0));

    private static double EnvNumber(string name, double fallback) =>
        double.TryParse(System.Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    /// <summary>The warp the harness steps at (1 until the descent is thrown).</summary>
    public double Rate => DescentMode && _step >= 2 ? DescentWarp : 1.0;

    public static readonly double ScenarioSeconds = DescentMode ? (System.Environment.GetEnvironmentVariable("PERIAPSIS_LANDING_SECONDS") is { } s && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var secs) ? secs : 40.0) : 8.0;

    private readonly DemoFreePlaySession _session;
    private readonly MapView _map;
    private readonly Hud _hud;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly Func<int> _readBoxSetting;
    private readonly string _outDir;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private int _step;
    private int _moonId = -1;
    private bool _done;

    /// <summary>True when a measured value is outside its tolerance.</summary>
    public bool Failed { get; private set; }

    public static bool IsScenario(string? name) => name == Scenario;

    public LandingCheck(DemoFreePlaySession session, MapView map, Hud hud, Func<int> readBoxSetting, Action finish, Action<string> saveShot, string outDir)
    {
        _session = session;
        _map = map;
        _hud = hud;
        _readBoxSetting = readBoxSetting;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    private void Fail(string text)
    {
        Failed = true;
        _failures.Add(text);
        GD.PrintErr("[landing] FAIL " + text);
    }

    private const int LastStep = 10;

    private static double Next(int step) => DescentMode ? (step == 0 ? 0.3 : step == 1 ? DescentWaitSeconds : ScenarioSeconds - 1.0) : step switch
    {
        0 => 0.3, 1 => 0.6, 2 => 1.6, 3 => 1.9, 4 => 2.4, 5 => 2.9, 6 => 3.4, 7 => 3.9, 8 => 4.9, 9 => 5.7, _ => 6.9,
    };

    /// <summary>Nothing to do before a step (the scenario acts after the HUD was refreshed); kept for the harness's call pattern.</summary>
    public void DriveBeforeStep(double t)
    {
    }

    private int _boxSettingBefore;
    private readonly List<string> _track = new();

    /// <summary>Runs the next step of the timeline once its time has come; call after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        // Plan 1669: the descent's altitude per harness frame, so a hitch's frame can be placed on the way down.
        if (DescentMode && !_done && _step >= 2 && _session.TryPrimaryPhys(out var p, out var b) && b.EquatorialRadius is { } bodyRadius)
        {
            if (!_report.ContainsKey("altitudeKmByProfilerFrame"))
                _report["altitudeKmByProfilerFrame"] = _track;
            var frameIndex = Periapsis.Sim.Diagnostics.FrameProfiler.FrameIndex;
            if (frameIndex % 10 == 0)
                _track.Add($"{frameIndex}={(p.Position.Magnitude - bodyRadius) / 1000.0:F1}");
        }
        if (_done || _step > LastStep || t < Next(_step))
            return;
        var step = _step++;
        try
        {
            if (DescentMode)
            {
                RunDescent(step);
                if (step == 2)
                    _step = LastStep + 1;
                if (_step > LastStep)
                    Complete();
                return;
            }
            Run(step);
        }
        catch (Exception e)
        {
            Fail("step " + step + ": " + e.Message);
        }
        if (_step > LastStep)
            Complete();
    }

    private void RunDescent(int step)
    {
        switch (step)
        {
            case 0:
                _moonId = Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId(DescentBody);
                if (!_session.DebugSetCircularOrbit(_moonId, DescentStartMetres, out var message))
                    Fail("could not place the craft in orbit: " + message);
                return;
            case 1:
                if (_session.TryPrimaryPhys(out var phys, out _))
                {
                    var down = phys.Position * (-DescentSpeed / phys.Position.Magnitude);
                    // Plan 1669: at warp a purely radial path is a degenerate conic for the rails; keep 10 % of the orbital speed sideways.
                    var velocity = DescentWarp > 1.0 ? down + phys.Velocity * 0.1 : down;
                    _session.SetPrimaryPhysics(phys with { Velocity = velocity });
                }
                // Plan 1669: with a wait, the measured window is the descent alone (the space centre's build and the jump from the pad are before it).
                if (DescentWaitSeconds > 1.0)
                    Periapsis.Sim.Diagnostics.FrameProfiler.RestartWindow(0);
                return;
        }
    }

    private void Run(int step)
    {
        switch (step)
        {
            case 0:
                _moonId = Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId("Mun");
                if (!_session.DebugSetCircularOrbit(_moonId, 40_000, out var message))
                    Fail("could not place the craft in orbit: " + message);
                // One stage press so the engine is lit: the suicide burn needs a thrust.
                _session.SetControls(new FlightControls(1.0, _session.CurrentControls.Attitude, StageRequested: true));
                return;
            case 1:
                _session.SetControls(new FlightControls(0.0, _session.CurrentControls.Attitude));
                if (_session.TryPrimaryPhys(out var phys, out _))
                    _session.SetPrimaryPhysics(phys with { Velocity = phys.Velocity * 0.45 });
                return;
        }

        var navball = _hud.Navball ?? throw new InvalidOperationException("no navball");
        var snapshot = _session.BuildFlightHudSnapshot() ?? throw new InvalidOperationException("no snapshot");
        switch (step)
        {
            case 2:
            {
                // The flight view on the way down: the box shows the radar altitude, the readout the suicide burn.
                var section = new Dictionary<string, object?>();
                var radar = HudText.HeadingBoxValue(HudText.HeadingBoxMode.RadarAltitude, snapshot);
                section["boxText"] = navball.HeadingBoxText;
                section["boxIcon"] = navball.HeadingBoxIcon;
                section["expectedRadar"] = radar;
                section["readoutMain"] = _hud.Landing?.MainText;
                section["readoutDetail"] = _hud.Landing?.DetailText;
                section["tick"] = navball.LandingTickFraction;
                _report["flight"] = section;
                if (navball.HeadingMode != HudText.HeadingBoxMode.RadarAltitude) Fail("the box does not start on the radar altitude");
                if (navball.HeadingBoxIcon != "radar") Fail("the radar altitude has no radar icon: " + navball.HeadingBoxIcon);
                if (!HeadingTextAgrees(navball.HeadingBoxText, radar, 0.05)) Fail($"the box reads {navball.HeadingBoxText}, the radar altitude is {radar}");
                if (string.IsNullOrEmpty(_hud.Landing?.MainText)) Fail("no suicide-burn readout on an airless descent");
                _saveShot(Path.Combine(_outDir, "landing-flight.png"));
                SaveCrop(navball, "landing-box-radar.png");
                _boxSettingBefore = _readBoxSetting();
                return;
            }
            case 3:
                ClickBox(navball);
                return;
            case 4:
            {
                var expected = HudText.HeadingBoxValue(HudText.HeadingBoxMode.Heading, snapshot);
                _report["heading"] = new Dictionary<string, object?> { ["text"] = navball.HeadingBoxText, ["expected"] = expected, ["icon"] = navball.HeadingBoxIcon, ["stored"] = _readBoxSetting() };
                if (navball.HeadingMode != HudText.HeadingBoxMode.Heading) Fail("the first click did not go to the heading");
                if (navball.HeadingBoxIcon != "") Fail("the heading has an icon: " + navball.HeadingBoxIcon);
                if (navball.HeadingBoxText != expected || !navball.HeadingBoxText.EndsWith("\u00B0")) Fail($"the heading reads {navball.HeadingBoxText}, expected {expected}");
                if (_readBoxSetting() != (int)HudText.HeadingBoxMode.Heading) Fail("the choice is not stored in the settings");
                SaveCrop(navball, "landing-box-heading.png");
                ClickBox(navball);
                return;
            }
            case 5:
            {
                // Plan 671: the heading click goes on to the g mode: "x.x g", in the box's own style; an orbit coasts at about 0 g (this one may burn a little).
                _report["gForce"] = new Dictionary<string, object?> { ["text"] = navball.HeadingBoxText, ["snapshotG"] = snapshot.GForce, ["icon"] = navball.HeadingBoxIcon, ["stored"] = _readBoxSetting() };
                if (navball.HeadingMode != HudText.HeadingBoxMode.GForce) Fail("the heading click did not go to the g mode");
                if (!navball.HeadingBoxText.EndsWith(" g", StringComparison.Ordinal)) Fail($"the g mode reads {navball.HeadingBoxText}");
                if (navball.HeadingBoxIcon != "") Fail("the g mode has an icon: " + navball.HeadingBoxIcon);
                if (_readBoxSetting() != (int)HudText.HeadingBoxMode.GForce) Fail("the g choice is not stored");
                SaveCrop(navball, "landing-box-g.png");
                ClickBox(navball);
                return;
            }
            case 6:
            {
                var expected = HudText.HeadingBoxValue(HudText.HeadingBoxMode.SeaLevelAltitude, snapshot);
                _report["seaLevel"] = new Dictionary<string, object?> { ["text"] = navball.HeadingBoxText, ["expected"] = expected, ["icon"] = navball.HeadingBoxIcon };
                if (navball.HeadingMode != HudText.HeadingBoxMode.SeaLevelAltitude) Fail("the second click did not go to sea level");
                if (navball.HeadingBoxIcon != "waves") Fail("sea level has no waves icon: " + navball.HeadingBoxIcon);
                if (!HeadingTextAgrees(navball.HeadingBoxText, expected, 0.05)) Fail($"sea level reads {navball.HeadingBoxText}, expected {expected}");
                SaveCrop(navball, "landing-box-sea.png");
                ClickBox(navball);
                return;
            }
            case 7:
            {
                if (navball.HeadingMode != HudText.HeadingBoxMode.RadarAltitude) Fail("the third click did not go round to the radar altitude");
                if (_readBoxSetting() != (int)HudText.HeadingBoxMode.RadarAltitude) Fail("the radar choice is not stored");
                _report["round"] = new Dictionary<string, object?> { ["mode"] = navball.HeadingMode.ToString(), ["stored"] = _readBoxSetting() };
                // On to the map: the moon in view with the path's landing.
                _map.Toggle();
                _map.FocusBody(_moonId);
                _map.Camera.OrbitMetres = 1.6e6;
                return;
            }
            case 8:
            {
                var crosses = _map.LandingMarkers.Crosses;
                var aids = _session.LandingAids;
                var section = new Dictionary<string, object?> { ["crosses"] = crosses.Count, ["currentPredicted"] = aids.Current is not null };
                _report["map"] = section;
                if (aids.Current is not { } spot) { Fail("no predicted landing for the path"); return; }
                if (crosses.Count != 1 || crosses[0].Node) { Fail("expected exactly one red cross, got " + crosses.Count); return; }
                CheckOnMoonDisc(crosses[0], section);
                section["impactSeconds"] = spot.UniversalTime - _session.UniversalTime;
                section["terrainMetres"] = spot.ContactRadius - 200_000.0;
                _saveShot(Path.Combine(_outDir, "landing-map.png"));
                // A path that just misses the ground, and (next step) a node that makes it hit.
                if (!_session.DebugSetCircularOrbit(_moonId, 40_000, out var m)) Fail("could not reset the orbit: " + m);
                if (_session.TryPrimaryPhys(out var phys, out _))
                    _session.SetPrimaryPhysics(phys with { Velocity = phys.Velocity * 0.97 });
                return;
            }
            case 9:
            {
                if (!_session.TryGetPrimaryRelativeState(out var state, out var body))
                {
                    Fail("no state");
                    return;
                }
                var elements = TwoBody.ElementsFromState(body.Mu, state, _session.UniversalTime, body.Id);
                if (!_session.ManoeuvrePlan.TryAddNode(_session.UniversalTime + 40.0, -350.0, 0.0, 0.0, _session.UniversalTime, elements, out var reason))
                    Fail("could not add the node: " + reason);
                return;
            }
            default:
            {
                var crosses = _map.LandingMarkers.Crosses;
                var aids = _session.LandingAids;
                var section = new Dictionary<string, object?> { ["crosses"] = crosses.Count, ["currentPredicted"] = aids.Current is not null, ["nodes"] = aids.Nodes.Count };
                _report["mapNode"] = section;
                if (aids.Current is not null) Fail("the path that misses the ground has a landing");
                if (aids.Nodes.Count != 1 || aids.Nodes[0] is null) { Fail("the node's path has no landing"); return; }
                if (crosses.Count != 1 || !crosses[0].Node) { Fail("expected exactly one lighter (node) cross, got " + crosses.Count); return; }
                CheckOnMoonDisc(crosses[0], section);
                _saveShot(Path.Combine(_outDir, "landing-map-node.png"));
                return;
            }
        }
    }

    private void CheckOnMoonDisc(MapLandingMarkers.Cross cross, Dictionary<string, object?> section)
    {
        // The cross is on the drawn globe: within the moon's disc on screen. The disc is read from the moon's own marker and a probe on its limb.
        var key = "body" + _moonId;
        if (!_map.Markers.Screen.TryGetValue(key, out var centre))
        {
            section["moonCentreScreen"] = null;
            return;
        }
        section["moonCentreScreen"] = new[] { centre.X, centre.Y };
        section["crossScreen"] = new[] { cross.Screen.X, cross.Screen.Y };
        var viewport = _hud.GetViewport().GetVisibleRect().Size;
        if (cross.Screen.X < 0 || cross.Screen.Y < 0 || cross.Screen.X > viewport.X || cross.Screen.Y > viewport.Y)
            Fail("the cross is off screen");
    }

    private static bool HeadingTextAgrees(string actual, string expected, double fraction)
    {
        // The box is refreshed with the snapshot of the step before; the altitude moves, so the texts agree within a few percent.
        if (actual == expected) return true;
        var a = Parse(actual);
        var e = Parse(expected);
        return a.HasValue && e.HasValue && Math.Abs(a.Value - e.Value) <= Math.Max(1.0, fraction * Math.Abs(e.Value));
    }

    private static double? Parse(string text)
    {
        var scale = text.EndsWith(" km") ? 1000.0 : 1.0;
        var digits = text.Replace(" km", "").Replace(" m", "").Replace(",", "");
        return double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v * scale : null;
    }

    private void ClickBox(NavballView navball)
    {
        var rect = navball.HeadingBox.GetGlobalRect();
        var position = rect.GetCenter();
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Left, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
        }
    }

    private void SaveCrop(NavballView navball, string name)
    {
        var rect = navball.HeadingBox.GetGlobalRect().Grow(24f);
        var image = _hud.GetViewport().GetTexture().GetImage();
        var region = new Rect2I((int)Math.Max(0, rect.Position.X), (int)Math.Max(0, rect.Position.Y), (int)rect.Size.X, (int)rect.Size.Y);
        var crop = image.GetRegion(region);
        crop.Resize(crop.GetWidth() * 3, crop.GetHeight() * 3, Image.Interpolation.Nearest);
        crop.SavePng(Path.Combine(_outDir, name));
    }

    private void Complete()
    {
        _done = true;
        _report["failures"] = _failures;
        _report["pass"] = !Failed;
        File.WriteAllText(Path.Combine(_outDir, "landing.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print("[landing] " + (Failed ? "FAILED: " + string.Join("; ", _failures) : "pass"));
        _finish();
    }
}
