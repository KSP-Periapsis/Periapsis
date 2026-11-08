// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 416: targeting in the map, run alone with <c>PERIAPSIS_MAP_PHASE=targeting</c> (<c>-site orbit</c>; steps 100 to 119). Every click is a synthetic event.
/// <list type="number">
/// <item><description>The vessel goes onto a 120 by 800 km ellipse, the map opens high over the home body. A click on the moon's sphere opens the target menu (after the double-click wait): its title is the moon's name,
/// its first button Set as target; pressing it makes the moon the target. The closest-approach markers must then be where the session's own approach puts them (the vessel's side on its orbit, the target's at
/// the moon at that time; 2 px), with the session's distance in the label. <c>target-map-body.png</c>.</description></item>
/// <item><description>A hover target 15 km away is placed and the map zoomed in on the vessel: a click on its dot opens the menu (title the vessel's name), Set as target makes it the vessel target and drops the body target;
/// the dot is in the target colour. <c>target-map-vessel.png</c>.</description></item>
/// <item><description>Plan 1506: a click on the moon's orbit line far from the moon does nothing while the moon is not the target; once it is, the same click opens its menu with Clear target. <c>target-map-path.png</c>.</description></item>
/// </list>
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the targeting phase runs (<c>PERIAPSIS_MAP_PHASE=targeting</c>).</summary>
    public static bool TargetingOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "targeting";

    private int _tgMoonId = -1;
    private double _tgWaitUntil;
    private double _tgClickT;
    private string _tgMoonName = "";
    private bool _tgFarHidden;
    private double _tgFarSoiPixels;

    private void TargetingDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 100:
            {
                var home = Home();
                var radius = home.EquatorialRadius ?? 0;
                SetEllipse(radius + HomePeriapsisAltitude, radius + HomeApoapsisAltitude, 0.7);
                _session.ClearTarget();
                _tgMoonId = Moon(home.Id).Id;
                _tgMoonName = DemoFreePlaySession.DebugBodyName(Moon(home.Id));
                Key(Godot.Key.M);
                _map.Camera.OrbitMetres = 4.0e7;
                _map.Camera.Pitch = 1.3;
                _nextAt = t + 0.8;
                _step = 101;
                break;
            }
            case 101:
            {
                // A click on the moon's sphere.
                if (!_map.BodyScreen.TryGetValue(_tgMoonId, out var at))
                {
                    Fail("the moon has no screen position to click");
                    _done = true;
                    _finish();
                    return;
                }
                ClickAt(at);
                _tgClickT = t;
                _tgWaitUntil = t + 6.0;
                _step = 102;
                _nextAt = t + 0.1;
                break;
            }
            case 103:
            {
                // The menu was read; press Set as target.
                var menu = _map.TargetPopup;
                if (menu.TargetButton is { } button)
                    ClickAt(CentreOfControl(button));
                _nextAt = t + 0.5;
                _step = 104;
                break;
            }
            case 105:
            {
                // A vessel target 15 km away; the map close on the vessel.
                _session.ClearTarget();
                _session.SpawnDockingTarget(15_000.0);
                _session.ClearTarget();
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                _map.Camera.OrbitMetres = 1.5e5;
                _map.Camera.Pitch = 1.0;
                _nextAt = t + 0.8;
                _step = 106;
                break;
            }
            case 106:
            {
                if (!_map.Markers.Screen.TryGetValue(MapView.OtherVesselKey(1), out var dot))
                {
                    Fail("the other vessel has no dot in the flight map");
                    _done = true;
                    _finish();
                    return;
                }
                // The vessel's name shows while the view is about its body (the focused vessel's body).
                if (string.IsNullOrEmpty(_map.Markers.Texts.GetValueOrDefault(MapView.OtherVesselKey(1))))
                    Fail("a vessel around the focused body has no name label");
                // Focus the moon: the same vessel is in another sphere of influence, so its label goes (the dot stays).
                _map.FocusBody(_tgMoonId);
                _map.Camera.OrbitMetres = 4.0e7;
                _step = 118;
                _nextAt = t + 0.8;
                break;
            }
            case 118:
            {
                if (!_map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1)))
                    Fail("with the moon focused the other vessel's dot is not drawn");
                else if (!string.IsNullOrEmpty(_map.Markers.Texts.GetValueOrDefault(MapView.OtherVesselKey(1))))
                    Fail("with the moon focused a vessel around the home body still shows its name");
                // Plan 1565: pulled far out (several planets in view) the vessel about the home body is not marked; the target is kept.
                _map.Camera.OrbitMetres = 3.0e11;
                _step = 130;
                _nextAt = t + 0.8;
                break;
            }
            case 130:
            {
                var world = _session.World;
                var home = world.Vessels[1].Vessel.DominantBodyId;
                var soiPixels = OrbitLines.SoiApparentPixels(world, home, Vec3.Zero, _map.Camera.OrbitMetres, 1300.0);
                var hidden = !_map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1));
                _session.CycleTarget();
                _nextAt = t + 0.8;
                _tgFarHidden = hidden;
                _tgFarSoiPixels = soiPixels;
                _step = 131;
                break;
            }
            case 131:
            {
                var targetKept = _map.Markers.Screen.ContainsKey(MapView.OtherVesselKey(1));
                _log($"[Periapsis.Godot] map check far zoom: orbitMetres={_map.Camera.OrbitMetres:E2} soiPixelsApprox={_tgFarSoiPixels:F2} hiddenWhenNotTarget={_tgFarHidden} keptAsTarget={targetKept}");
                if (!_tgFarHidden)
                    Fail("zoomed far out a vessel about the home body is still marked");
                if (!targetKept)
                    Fail("zoomed far out the target vessel lost its marker");
                _session.ClearTarget();
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                _map.Camera.OrbitMetres = 1.5e5;
                _step = 119;
                _nextAt = t + 0.8;
                break;
            }
            case 119:
            {
                if (!_map.Markers.Screen.TryGetValue(MapView.OtherVesselKey(1), out var dot2))
                {
                    Fail("the other vessel has no dot in the flight map");
                    _done = true;
                    _finish();
                    return;
                }
                ClickAt(dot2);
                _tgWaitUntil = t + 6.0;
                _step = 107;
                _nextAt = t + 0.1;
                break;
            }
            case 108:
            {
                var menu = _map.TargetPopup;
                // Plan 1300: a vessel's menu carries "Switch to vessel", enabled exactly when the session would accept the switch.
                var switchButton = menu.Buttons.FirstOrDefault(b => b.Text == "Switch to vessel");
                if (switchButton is null)
                    Fail("the vessel menu has no Switch to vessel entry");
                else if (switchButton.Disabled != (_session.SwitchRefusal(1) is not null))
                    Fail("the Switch to vessel entry's enabled state differs from the session's refusal");
                if (menu.TargetButton is { } button)
                    ClickAt(CentreOfControl(button));
                _nextAt = t + 0.5;
                _step = 109;
                break;
            }
            case 110:
            {
                // The moon's orbit line, far from the moon: zoomed out over the home body.
                _session.ClearTarget();
                _map.FocusBody(Home().Id);
                _map.Camera.OrbitMetres = 4.0e7;
                _map.Camera.Pitch = 1.3;
                _nextAt = t + 0.8;
                _step = 111;
                break;
            }
            case 111:
            {
                if (!TryMoonLinePoint(out var screen))
                {
                    Fail("no point of the moon's orbit line to click");
                    _done = true;
                    _finish();
                    return;
                }
                // Plan 1506: the moon is not the target, so its line neither picks nor opens a menu.
                if (_map.PickTarget(screen) is not null)
                    Fail("a click on the moon's orbit line picks something while the moon is not the target");
                ClickAt(screen);
                _step = 115;
                _nextAt = t + 0.8;
                break;
            }
            case 115:
            {
                if (_map.TargetPopup.Visible || _session.TargetBodyId is not null)
                    Fail("a click on a non-target orbit line opened the target menu or set a target");
                _report["lineClickNonTarget"] = new Dictionary<string, object?> { ["menuVisible"] = _map.TargetPopup.Visible, ["targetBody"] = _session.TargetBodyId };
                // The current target's own line stays clickable: its menu offers Clear target.
                _session.SetTargetBody(_tgMoonId);
                _nextAt = t + 0.5;
                _step = 116;
                break;
            }
            case 116:
            {
                if (!TryMoonLinePoint(out var screen))
                {
                    Fail("no point of the target moon's orbit line to click");
                    _done = true;
                    _finish();
                    return;
                }
                ClickAt(screen);
                _tgWaitUntil = t + 6.0;
                _step = 112;
                _nextAt = t + 0.1;
                break;
            }
            case 113:
            {
                var menu = _map.TargetPopup;
                if (menu.TargetButton is { } button)
                    ClickAt(CentreOfControl(button));
                _nextAt = t + 0.5;
                _step = 114;
                break;
            }
        }
    }

    /// <summary>A screen point on the moon's own orbit line, clear of every body and dot, that picks the moon.</summary>
    private bool TryMoonLinePoint(out Vector2 screen)
    {
        screen = default;
        var size = Viewport.GetVisibleRect().Size;
        foreach (var line in _map.LastSet.Lines)
        {
            if (line.Kind != Periapsis.Sim.Presentation.OrbitLineKind.Body || line.OwnerId != _tgMoonId)
                continue;
            for (var i = 0; i < line.Count; i += Math.Max(1, line.Count / 120))
            {
                var candidate = SetScreen(line.Points[i]);
                if (candidate.X < size.X * 0.15f || candidate.X > size.X * 0.85f || candidate.Y < size.Y * 0.15f || candidate.Y > size.Y * 0.6f)
                    continue;
                // Not on a sphere or a dot: the line alone.
                if (_map.PickTarget(candidate, includeLines: false) is null)
                {
                    screen = candidate;
                    return true;
                }
            }
        }
        return false;
    }

    private void TargetingSample(double t)
    {
        switch (_step)
        {
            case 102:
            case 107:
            case 112:
            {
                // Waiting for the menu: the click's double-click wait has to pass first.
                var menu = _map.TargetPopup;
                if (!menu.Visible && t < _tgWaitUntil)
                    return;
                var expectedName = _step switch
                {
                    102 or 112 => _tgMoonName,
                    _ => _session.World.Vessels.Count > 1 ? _session.World.Vessels[1].Vessel.Name ?? "" : "",
                };
                var section = new Dictionary<string, object?>
                {
                    ["visible"] = menu.Visible,
                    ["title"] = menu.TitleText,
                    ["expectedTitle"] = expectedName,
                    ["buttons"] = menu.Buttons.Select(b => b.Text).ToList(),
                };
                var key = _step switch { 102 => "targetMenuBody", 107 => "targetMenuVessel", _ => "targetMenuPath" };
                _report[key] = section;
                if (_step == 102)
                {
                    // Plan 705: the popup of a click opens at once, not after the double-click window (0.35 s).
                    section["secondsFromClickToPopup"] = t - _tgClickT;
                    if (menu.Visible && t - _tgClickT > 0.25)
                        Fail($"{key}: the popup took {t - _tgClickT:F2} s to open after the click");
                }
                if (!menu.Visible)
                    Fail(key + ": the click did not open the target menu");
                else if (menu.TitleText != expectedName)
                    Fail($"{key}: the menu is for '{menu.TitleText}', expected '{expectedName}'");
                else if (menu.TargetButton is null || menu.TargetButton.Text != Periapsis.Data.Localization.OwnText.Get(_step == 112 ? "#PERI_ts_clear_target" : "#PERI_ts_set_as_target"))
                    Fail(key + ": no " + (_step == 112 ? "Clear target" : "Set as target") + " button");
                _saveShot(System.IO.Path.Combine(_outDir, _step switch { 102 => "target-map-menu-body.png", 107 => "target-map-menu-vessel.png", _ => "target-map-menu-path.png" }));
                _nextAt = t + 0.1;
                _step = _step switch { 102 => 103, 107 => 108, _ => 113 };
                break;
            }
            case 104:
            {
                if (t < _nextAt - 1e-9)
                    return;
                ReadBodyTarget(t);
                _nextAt = t + 0.3;
                _step = 105;
                break;
            }
            case 109:
            {
                if (t < _nextAt - 1e-9)
                    return;
                var dot = _map.Markers.Screen.TryGetValue(MapView.OtherVesselKey(1), out var at) ? at : new Vector2(float.NaN, float.NaN);
                _report["vesselTarget"] = new Dictionary<string, object?>
                {
                    ["targetVesselIndex"] = _session.TargetVesselIndex, ["targetBody"] = _session.TargetBodyId, ["kind"] = _session.TargetKind.ToString(),
                    ["dot"] = new[] { dot.X, dot.Y },
                };
                if (_session.TargetVesselIndex != 1 || _session.TargetBodyId is not null)
                    Fail("Set as target on the vessel's dot did not make it the (only) target");
                _saveShot(System.IO.Path.Combine(_outDir, "target-map-vessel.png"));
                _nextAt = t + 0.1;
                _step = 110;
                break;
            }
            case 114:
            {
                if (t < _nextAt - 1e-9)
                    return;
                _report["pathTarget"] = new Dictionary<string, object?>
                {
                    ["targetBody"] = _session.TargetBodyId, ["expected"] = _tgMoonId, ["targetVesselIndex"] = _session.TargetVesselIndex,
                };
                if (_session.TargetBodyId is not null)
                    Fail("Clear target from the click on the target moon's orbit line did not clear the target");
                CheckLabels("target-map-path");
                _saveShot(System.IO.Path.Combine(_outDir, "target-map-path.png"));
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
            }
        }
    }

    private void ReadBodyTarget(double t)
    {
        var section = new Dictionary<string, object?>
        {
            ["targetBody"] = _session.TargetBodyId, ["expected"] = _tgMoonId, ["kind"] = _session.TargetKind.ToString(),
        };
        _report["bodyTarget"] = section;
        if (_session.TargetBodyId != _tgMoonId)
        {
            Fail("Set as target on the moon's menu did not target it");
            return;
        }
        var approaches = _session.MapTargetApproaches;
        section["approaches"] = approaches.Count;
        if (approaches.Count == 0 && _session.TargetApproaches.Count > 0)
        {
            // Plan 435: the path meets the moon's sphere of influence, so no closest-approach marker is drawn for it.
            section["hiddenByEncounter"] = true;
            if (_map.Markers.Screen.ContainsKey(MapView.ApproachKey(0, true)))
                Fail("a closest-approach marker is drawn for a path that meets the moon's sphere of influence");
            return;
        }
        if (approaches.Count == 0)
        {
            Fail("no closest approach to the moon from the vessel's ellipse");
            return;
        }
        var world = _session.World;
        for (var n = 0; n < approaches.Count; n++)
        {
            var a = approaches[n];
            var centre = world.BodyPositions[a.ReferenceBodyId];
            var expectedVessel = SetScreen(centre + a.VesselPosition - _map.Origin);
            var expectedTarget = SetScreen(centre + a.TargetPosition - _map.Origin);
            var haveV = _map.Markers.Screen.TryGetValue(MapView.ApproachKey(n, true), out var gotV);
            var haveT = _map.Markers.Screen.TryGetValue(MapView.ApproachKey(n, false), out var gotT);
            var label = haveV ? _map.Markers.Texts[MapView.ApproachKey(n, true)] : "";
            var expectedLabelStart = "CA " + FlightToolText.Distance(a.LabelDistanceMetres);
            section["approach" + n] = new Dictionary<string, object?>
            {
                ["distanceMetres"] = a.DistanceMetres, ["inSeconds"] = a.UniversalTime - _session.UniversalTime,
                ["vesselMarker"] = haveV ? new[] { gotV.X, gotV.Y } : null, ["expectedVessel"] = new[] { expectedVessel.X, expectedVessel.Y },
                ["targetMarker"] = haveT ? new[] { gotT.X, gotT.Y } : null, ["expectedTarget"] = new[] { expectedTarget.X, expectedTarget.Y },
                ["label"] = label, ["expectedLabelStart"] = expectedLabelStart,
            };
            if (!haveV || gotV.DistanceTo(expectedVessel) > 2.0f)
                Fail($"closest approach {n}: the vessel-side marker is {(haveV ? gotV.DistanceTo(expectedVessel).ToString("F1") : "missing")} px from where the session puts it");
            if (!haveT || gotT.DistanceTo(expectedTarget) > 2.0f)
                Fail($"closest approach {n}: the target-side marker is {(haveT ? gotT.DistanceTo(expectedTarget).ToString("F1") : "missing")} px from where the session puts it");
            if (!label.StartsWith(expectedLabelStart, StringComparison.Ordinal))
                Fail($"closest approach {n}: the label '{label}' does not start '{expectedLabelStart}'");
        }
        CheckLabels("target-map-body");
        _saveShot(System.IO.Path.Combine(_outDir, "target-map-body.png"));
    }
}
