// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 710: a click on a manoeuvre node's dot opens its menu, run alone with <c>PERIAPSIS_MAP_PHASE=nodemenu</c> (<c>-site orbit</c>; steps 160 to 169). A node is placed 1200 s ahead on a
/// 150 km circular orbit and read through the real input: a left click on its dot opens the menu (Warp to node, Edit node, Delete node, Execute; <c>node-menu.png</c>); Edit node closes it
/// and asks the host for the manoeuvre panel; Warp to node must leave the clock between the burn start and the warp's stop lead (plus the node stop's window) short of it, having run faster than
/// 1x; Delete node must remove the node and close the menu.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the node-menu phase runs (<c>PERIAPSIS_MAP_PHASE=nodemenu</c>).</summary>
    public static bool NodeMenuOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "nodemenu";

    private int _nmEditRequests;
    private double _nmStartUt;
    private double _nmBurnStartUt;
    private double _nmLastUt;
    private double _nmMaxStep;
    private double _nmDeadline;

    private Vector2 NodeMenuDot() =>
        _map.Markers.Screen.TryGetValue(ManoeuvreEditor.NodeKey(0), out var at) ? at : new Vector2(float.NaN, float.NaN);

    private void NodeMenuFail(string message)
    {
        Fail(message);
        _done = true;
        _finish();
    }

    private void NodeMenuDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 160:
            {
                var home = Home();
                var r = (home.EquatorialRadius ?? 0) + 150_000.0;
                SetEllipse(r, r, 0.7);
                Key(Godot.Key.M);
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 3.0 * r;
                _map.Camera.Pitch = 1.2;
                _map.NodePlaced += () => _nmEditRequests++;
                _nextAt = t + 0.6;
                _step = 161;
                break;
            }
            case 161:
            {
                if (!_session.TryAddManoeuvreNodeAtUt(_session.UniversalTime + 1200.0, out var reason))
                {
                    NodeMenuFail("no node could be added: " + reason);
                    return;
                }
                _session.SetManoeuvreNodeDeltaV(50.0, 0.0, 0.0);
                _nmBurnStartUt = _session.ManoeuvreBurnStartUt(_session.ManoeuvrePlan.Nodes[0]);
                _nextAt = t + 0.8;
                _step = 162;
                break;
            }
            case 162:
            {
                var dot = NodeMenuDot();
                if (double.IsNaN(dot.X))
                {
                    NodeMenuFail("the dot of the node is not on the map");
                    return;
                }
                _session.SelectManoeuvreNodeIndex(-1);
                ClickAt(dot);
                _nextAt = t + 0.3;
                _step = 163;
                break;
            }
            case 165:
            {
                // Edit node was chosen above; the menu opens again, now for Warp to node.
                var menu = _map.Menu;
                if (!menu.Visible || menu.WarpButton.Disabled)
                {
                    NodeMenuFail("the menu is not open with Warp to node enabled for the second click");
                    return;
                }
                _nmStartUt = _session.UniversalTime;
                _nmLastUt = _nmStartUt;
                _nmMaxStep = 0;
                _nmDeadline = t + 40.0;
                ClickAt(CentreOfControl(menu.WarpButton));
                _nextAt = t + 0.05;
                _step = 166;
                break;
            }
            case 167:
            {
                var dot = NodeMenuDot();
                if (double.IsNaN(dot.X))
                {
                    NodeMenuFail("the dot of the node is not on the map after the warp");
                    return;
                }
                ClickAt(dot);
                _nextAt = t + 0.3;
                _step = 168;
                break;
            }
        }
    }

    private void NodeMenuSample(double t)
    {
        if (_step == 166)
        {
            NodeMenuWarpWatch(t);
            return;
        }
        if (t < _nextAt - 1e-9)
            return;
        var menu = _map.Menu;
        switch (_step)
        {
            case 163:
            {
                var section = new Dictionary<string, object?>
                {
                    ["visible"] = menu.Visible, ["selectedIndex"] = _session.ManoeuvrePlan.SelectedIndex,
                    ["warp"] = menu.WarpButton.Text, ["edit"] = menu.EditButton.Text, ["delete"] = menu.DeleteButton.Text,
                    ["warpEnabled"] = !menu.WarpButton.Disabled,
                };
                _report["nodeMenu"] = section;
                if (!menu.Visible) Fail("a left click on the dot of the node did not open the menu");
                if (_session.ManoeuvrePlan.SelectedIndex != 0) Fail("the click did not select the node");
                if (menu.WarpButton.Disabled) Fail("Warp to node is disabled for a node 1200 s ahead");
                _saveShot(System.IO.Path.Combine(_outDir, "node-menu.png"));
                if (!menu.Visible)
                {
                    NodeMenuFail("no menu to read");
                    return;
                }
                ClickAt(CentreOfControl(menu.EditButton));
                _nextAt = t + 0.2;
                _step = 164;
                break;
            }
            case 164:
            {
                var section = (Dictionary<string, object?>)_report["nodeMenu"]!;
                section["editRequests"] = _nmEditRequests;
                section["menuClosedAfterEdit"] = !menu.Visible;
                if (_nmEditRequests != 1) Fail($"Edit node asked for the manoeuvre panel {_nmEditRequests} times, expected 1");
                if (menu.Visible) Fail("the menu stayed open after Edit node");
                ClickAt(NodeMenuDot());
                _nextAt = t + 0.3;
                _step = 165;
                break;
            }
            case 168:
            {
                var section = new Dictionary<string, object?> { ["visible"] = menu.Visible, ["nodesBefore"] = _session.ManoeuvrePlan.Count };
                _report["nodeMenuDelete"] = section;
                if (!menu.Visible)
                {
                    NodeMenuFail("the menu did not open for the delete click");
                    return;
                }
                ClickAt(CentreOfControl(menu.DeleteButton));
                section["nodesAfter"] = _session.ManoeuvrePlan.Count;
                section["menuClosedAfter"] = !menu.Visible;
                if (_session.ManoeuvrePlan.Count != 0) Fail($"{_session.ManoeuvrePlan.Count} nodes after Delete node, expected 0");
                if (menu.Visible) Fail("the menu stayed open after Delete node");
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
            }
        }
    }

    private void NodeMenuWarpWatch(double t)
    {
        var ut = _session.UniversalTime;
        _nmMaxStep = Math.Max(_nmMaxStep, ut - _nmLastUt);
        _nmLastUt = ut;
        var armed = _session.WarpTargetUt is not null;
        if (armed && t < _nmDeadline)
            return;
        var before = _nmBurnStartUt - ut;
        var section = new Dictionary<string, object?>
        {
            ["startUt"] = _nmStartUt, ["burnStartUt"] = _nmBurnStartUt, ["finalUt"] = ut, ["secondsBeforeBurnStart"] = before,
            ["largestFrameStepSeconds"] = _nmMaxStep, ["stillArmed"] = armed,
        };
        _report["nodeMenuWarp"] = section;
        if (armed) Fail("the warp to the node did not finish in 40 s");
        if (before < 0.0) Fail($"the warp passed the burn start by {-before:F1} s");
        if (before > DemoFreePlaySession.WarpStopLeadSeconds + 15.0) Fail($"the warp stopped {before:F1} s before the burn start");
        if (ut - _nmStartUt < 0.9 * (_nmBurnStartUt - _nmStartUt)) Fail("the warp covered less than 90 % of the way");
        if (_nmMaxStep < 0.5) Fail($"the clock never ran faster than {_nmMaxStep:F1} s a frame: no warp");
        _nextAt = t + 0.2;
        _step = 167;
    }
}
