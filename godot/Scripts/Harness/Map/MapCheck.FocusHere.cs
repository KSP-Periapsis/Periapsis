// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1698: Focus here, run alone with <c>PERIAPSIS_MAP_PHASE=focushere</c> (<c>-site orbit</c>; steps 450 to 459). A manoeuvre node is placed 1200 s ahead on a 150 km orbit and
/// its popup's Focus here must put the map's origin on it: the node's dot sits at the centre of the view (<c>nodeFocus</c>), and after a retime (the node moved along the orbit)
/// the dot is still there (<c>nodeFollowsEdit</c>). Then a click on the vessel's own orbit line away from the node opens the path popup, Focus here frames that point, which is held
/// about the body it is drawn about (<c>pointFocus</c>, the origin against the clicked point's offset from the body). Focusing the body drops the point focus, and End returns to the craft.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the Focus here phase runs (<c>PERIAPSIS_MAP_PHASE=focushere</c>).</summary>
    public static bool FocusHereOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "focushere";

    private const double FocusHereCentrePixels = 4.0;
    private Vec3 _fhPointAbsoluteMetres;
    private Vec3 _fhAttractorAtClick;

    private Vector2 FocusHereCentre() => Viewport.GetVisibleRect().Size * 0.5f;

    private double FocusHereDistanceFromCentre(Vector2 at) => at.DistanceTo(FocusHereCentre());

    private void FocusHereFail(string message)
    {
        Fail(message);
        _done = true;
        _finish();
    }

    private void FocusHereDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        var home = Home();
        var section = _report.TryGetValue("focusHere", out var existing)
            ? (Dictionary<string, object?>)existing!
            : new Dictionary<string, object?>();
        _report["focusHere"] = section;
        switch (_step)
        {
            case 450:
            {
                var r = (home.EquatorialRadius ?? 0) + 150_000.0;
                SetEllipse(r, r, 0.7);
                Key(Godot.Key.M);
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 3.0 * r;
                _map.Camera.Pitch = 1.2;
                if (!_session.TryAddManoeuvreNodeAtUt(_session.UniversalTime + 1200.0, out var reason))
                {
                    FocusHereFail("no node could be added: " + reason);
                    return;
                }
                _session.SetManoeuvreNodeDeltaV(50.0, 0.0, 0.0);
                _nextAt = t + 0.8;
                _step = 451;
                break;
            }
            case 451:
            {
                var dot = NodeMenuDot();
                if (double.IsNaN(dot.X))
                {
                    FocusHereFail("the dot of the node is not on the map");
                    return;
                }
                _session.SelectManoeuvreNodeIndex(-1);
                ClickAt(dot);
                _nextAt = t + 0.3;
                _step = 452;
                break;
            }
            case 452:
            {
                var menu = _map.Menu;
                if (!menu.Visible)
                {
                    FocusHereFail("the click on the node's dot did not open its menu");
                    return;
                }
                section["nodeMenuFocusButton"] = menu.FocusButton.Text;
                ClickAt(CentreOfControl(menu.FocusButton));
                _nextAt = t + 0.4;
                _step = 453;
                break;
            }
            case 453:
            {
                var dot = _map.Markers.Screen.TryGetValue(ManoeuvreEditor.NodeKey(0), out var at) ? at : new Vector2(float.NaN, float.NaN);
                section["nodeFocusActive"] = _map.NodeFocusActive;
                section["focusName"] = _map.CurrentFocusName;
                section["nodeDotPixelsFromCentre"] = double.IsNaN(dot.X) ? -1.0 : FocusHereDistanceFromCentre(dot);
                if (!_map.NodeFocusActive)
                    FocusHereFail("Focus here on the node did not start a node focus");
                else if (double.IsNaN(dot.X) || FocusHereDistanceFromCentre(dot) > FocusHereCentrePixels)
                    FocusHereFail($"the node is {(double.IsNaN(dot.X) ? -1.0 : FocusHereDistanceFromCentre(dot)):F1} px from the centre of the view after Focus here");
                // Retime the focused node 300 s later: it moves along the orbit, the focus must move with it.
                if (_session.ManoeuvrePlan.SelectedNode is { } node)
                    _session.SetManoeuvreNodeTime(node.UniversalTime + 300.0);
                _nextAt = t + 0.6;
                _step = 454;
                break;
            }
            case 454:
            {
                var dot = _map.Markers.Screen.TryGetValue(ManoeuvreEditor.NodeKey(0), out var at) ? at : new Vector2(float.NaN, float.NaN);
                var distance = double.IsNaN(dot.X) ? -1.0 : FocusHereDistanceFromCentre(dot);
                section["nodeFollowsEdit"] = _map.NodeFocusActive;
                section["nodeDotPixelsAfterRetime"] = distance;
                if (!_map.NodeFocusActive)
                    FocusHereFail("the node focus ended when the node was retimed");
                else if (distance < 0 || distance > FocusHereCentrePixels)
                    FocusHereFail($"the node is {distance:F1} px from the centre of the view after the retime (the focus did not follow it)");
                // A point of the vessel's own line, clear of the controls, away from the node: the click opens the path popup.
                if (!TryClearPathPoint(out var pathAt, out _))
                {
                    FocusHereFail("no point of the vessel's own orbit is clear of the panels");
                    return;
                }
                var clicked = _map.LastSet.Origin + pathAt;
                _fhPointAbsoluteMetres = clicked;
                _fhAttractorAtClick = _session.World.BodyPositions.TryGetValue(home.Id, out var centre) ? centre : Vec3.Zero;
                ClickAt(SetScreen(pathAt));
                _nextAt = t + 0.3;
                _step = 455;
                break;
            }
            case 455:
            {
                if (!_map.PathMenu.Visible)
                {
                    FocusHereFail("the click on the vessel's orbit did not open the path menu");
                    return;
                }
                section["pathMenuFocusButton"] = _map.PathMenu.FocusButton.Text;
                ClickAt(CentreOfControl(_map.PathMenu.FocusButton));
                _nextAt = t + 0.4;
                _step = 456;
                break;
            }
            case 456:
            {
                var attractorNow = _session.World.BodyPositions.TryGetValue(home.Id, out var centre) ? centre : Vec3.Zero;
                // The origin relative to the attractor against the clicked point relative to the attractor at the click: the same offset (one frame of drift at most).
                var expected = (_fhPointAbsoluteMetres - _fhAttractorAtClick);
                var actual = _map.Origin - attractorNow;
                var error = (actual - expected).Magnitude;
                var tolerance = 0.01 * ((home.EquatorialRadius ?? 0) + 150_000.0);
                section["pointFocusActive"] = _map.PointFocusActive;
                section["nodeFocusActiveAfterPoint"] = _map.NodeFocusActive;
                section["pointFocusName"] = _map.CurrentFocusName;
                section["pointOriginErrorMetres"] = error;
                section["pointOriginToleranceMetres"] = tolerance;
                if (!_map.PointFocusActive)
                    FocusHereFail("Focus here on the path did not start a point focus");
                else if (_map.NodeFocusActive)
                    FocusHereFail("the node focus was still active after the point focus");
                else if (error > tolerance)
                    FocusHereFail($"the map origin is {error:F0} m from the clicked point (tolerance {tolerance:F0} m)");
                _saveShot(System.IO.Path.Combine(_outDir, "focus-here-point.png"));
                _map.FocusBody(home.Id);
                _nextAt = t + 0.3;
                _step = 457;
                break;
            }
            case 457:
            {
                section["bodyFocusDropsPoint"] = !_map.PointFocusActive && !_map.NodeFocusActive;
                if (_map.PointFocusActive)
                    FocusHereFail("a body focus did not drop the point focus");
                Key(Godot.Key.End);
                _nextAt = t + 0.3;
                _step = 458;
                break;
            }
            case 458:
            {
                section["endReturnsToCraft"] = _map.FocusVesselIndex == DemoFreePlaySession.PrimaryVesselIndex && !_map.PointFocusActive;
                if (_map.FocusVesselIndex != DemoFreePlaySession.PrimaryVesselIndex)
                    FocusHereFail("End did not return the focus to the craft");
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
            }
        }
    }
}
