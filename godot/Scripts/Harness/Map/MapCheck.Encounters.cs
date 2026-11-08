// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 384: encounters in the map and the path menu. Steps 70..79 after the orbit phase:
/// <list type="number">
/// <item><description>70: the vessel goes onto a 100 km by 200 km orbit and the Transfer planner (the session's own <c>TryPlanHohmannTo</c>) plans the transfer to the nearest moon;
/// 72: the planned patch about the moon must be drawn with an Encounter marker, a Pe marker whose height matches the planner's own closest approach (10 %), and the markers must
/// sit on the patch (the Pe marker its radius from the patch centre). <c>encounter-planned.png</c>, then the moon focused close up: <c>encounter-flyby.png</c>, label overlaps checked.</description></item>
/// <item><description>74: the plan is cleared; a click on the vessel's own orbit line must open the path menu (Warp here, Add manoeuvre node) at that point's time; Warp here: the session must hold a warp target, the clock must reach
/// the point's time minus the stop lead (never pass it) in a few seconds, and the warp must be back at 1x. A second click and Add manoeuvre node: a node at that time.</description></item>
/// </list>
/// </summary>
public sealed partial class MapCheck
{
    private const int CostFrameCount = 90;
    private int _costFrames;
    private readonly List<double[]>[] _costPhases = { new(), new(), new(), new() };
    private ulong _costWall;

    /// <summary>Mean and worst of each part of the map's per-frame update: sampling the lines, the bodies, the line nodes, the overlay, the total (ms).</summary>
    private static Dictionary<string, object?> CostSummary(List<double[]> frames)
    {
        var names = new[] { "sample", "bodies", "lines", "overlay", "total", "wallFrame" };
        var result = new Dictionary<string, object?> { ["frames"] = frames.Count };
        for (var k = 0; k < names.Length && frames.Count > 0; k++)
        {
            double sum = 0, max = 0;
            foreach (var f in frames)
            {
                sum += f[k];
                max = Math.Max(max, f[k]);
            }
            result[names[k]] = new[] { Math.Round(sum / frames.Count, 3), Math.Round(max, 3) };
        }
        return result;
    }

    private int _targetId = -1;
    private double _warpPointUt;
    private double _warpStartUt;
    private double _warpDeadline;
    private double _warpMaxStep;
    private double _warpLastUt;
    private double _addPointUt;
    private Vector2 _pointScreen;

    /// <summary>
    /// The rate the harness steps the session at: while Warp here is running, what the session allows (the per-frame call the flight input makes), else 1.
    /// </summary>
    public double Rate => _session.WarpTargetUt is not null ? _session.ClampWarpRate(Periapsis.Sim.Time.TimeWarp.Steps[^1]) : 1.0;

    private Vector2 SetScreen(Vec3 relativeToOrigin) =>
        _map.Camera.UnprojectPosition(GodotFrames.Position(relativeToOrigin) * MapView.MapScale);

    private void ClickAt(Vector2 position)
    {
        Viewport.PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = position, GlobalPosition = position, ButtonMask = MouseButtonMask.Left });
        Viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = position, GlobalPosition = position });
    }

    private static Vector2 CentreOfControl(Control control) => control.GetGlobalRect().GetCenter();

    /// <summary>A point of the vessel's own sampled path (path index 0) a fraction of the way along it, as set-relative position and UT.</summary>
    private bool TryPathPoint(double fraction, out Vec3 position, out double ut)
    {
        position = Vec3.Zero;
        ut = 0;
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (path.Index != 0 || path.Points.Count < 4)
                continue;
            var point = path.Points[(int)(path.Points.Count * fraction)];
            position = path.Centre + point.Relative;
            ut = point.Ut;
            return true;
        }
        return false;
    }

    /// <summary>A point of the vessel's own path in the upper middle of the picture (clear of the navball and the panels), at least a tenth of the way along it.</summary>
    private bool TryClearPathPoint(out Vec3 position, out double ut)
    {
        position = Vec3.Zero;
        ut = 0;
        var size = Viewport.GetVisibleRect().Size;
        var found = false;
        var bestY = double.MaxValue;
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (path.Index != 0 || path.Points.Count < 4)
                continue;
            for (var i = path.Points.Count / 10; i < path.Points.Count; i++)
            {
                var candidate = path.Centre + path.Points[i].Relative;
                var screen = SetScreen(candidate);
                if (screen.X < size.X * 0.3f || screen.X > size.X * 0.7f || screen.Y < size.Y * 0.2f || screen.Y > size.Y * 0.5f)
                    continue;
                if (screen.Y < bestY)
                {
                    bestY = screen.Y;
                    position = candidate;
                    ut = path.Points[i].Ut;
                    found = true;
                }
            }
        }
        return found;
    }

    /// <summary>Actions of the encounter phase.</summary>
    private void EncounterDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 70:
            {
                var home = Home();
                var radius = home.EquatorialRadius ?? 0;
                _session.ManoeuvrePlan.Restore(Array.Empty<ManoeuvreNode>(), -1);
                if (EncounterPlanet)
                {
                    // Plan 1573: the owner's case: a 150 km circular orbit and the Transfer planner's node to the innermost planet, the map on the vessel.
                    if (EncounterStar)
                        PlaceNearPlanetOrbit();
                    else
                        SetEllipse(radius + 150_000.0, radius + 150_000.0, 0.3);
                    _session.TransferWaitsForInPlaneWindow = System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_INPLANE") == "1";
                    _session.TransferAsap = System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_ASAP") == "1"; // plan 1581
                    _targetId = InnermostPlanet().Id;
                    _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                    _map.Camera.OrbitMetres = 4.0e7;
                    _map.Camera.Pitch = 1.3;
                    _nextAt = t + 0.5;
                    _step = 71;
                    break;
                }
                SetEllipse(radius + 100_000.0, radius + 200_000.0, 0.3);
                _targetId = Moon(home.Id).Id;
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 4.0e7;
                _map.Camera.Pitch = 1.3;
                _nextAt = t + 0.5;
                _step = 71;
                break;
            }
            case 71:
            {
                var ok = _session.TryPlanHohmannTo(_targetId, out var reason, out var wait, out var dv);
                _session.SetTargetBody(_targetId); // plan 1190: the owner's case, the moon is the target as well
                _report["encounterPlan"] = new Dictionary<string, object?>
                {
                    ["planned"] = ok, ["reason"] = reason, ["waitSeconds"] = wait, ["deltaV"] = dv,
                    ["predictedClosestApproachMetres"] = _session.LastHohmannPlan?.PredictedClosestApproachMetres,
                };
                if (!ok)
                {
                    Fail("the transfer to the moon was refused: " + reason);
                    _done = true;
                    _finish();
                    return;
                }
                if (EncounterPlanet)
                {
                    // Wide enough to see the heliocentric path between the planets, the vessel in the middle.
                    _map.Camera.OrbitMetres = 2.5e10;
                    _map.Camera.Pitch = 1.3;
                }
                _nextAt = t + 0.8;
                _step = 72;
                break;
            }
            case 74:
            {
                // Plan 1190: the cost of a frame of the map with the moon targeted and the transfer node planned, then with the node gone (the target kept): the map's own breakdown, per frame.
                if (_costFrames < 4 * CostFrameCount)
                {
                    var phase = _costFrames / CostFrameCount;
                    if (_costFrames % CostFrameCount == 0)
                    {
                        var open = phase is 1 or 2;
                        if (phase == 2)
                            _session.ManoeuvrePlan.Restore(Array.Empty<ManoeuvreNode>(), -1);
                        if (_map.GetTree().Root.FindChild("TransferPanel", true, false) is Control panel)
                            panel.Visible = open;
                        _costWall = Time.GetTicksUsec();
                    }
                    var now = Time.GetTicksUsec();
                    var m = _map.LastUpdateMs;
                    _costPhases[phase].Add(new[] { m.Sample, m.Bodies, m.Lines, m.Overlay, m.Total, (now - _costWall) / 1000.0 });
                    _costWall = now;
                    _costFrames++;
                    _nextAt = t;
                    break;
                }
                if (_map.GetTree().Root.FindChild("TransferPanel", true, false) is Control closePanel)
                    closePanel.Visible = false;
                _report["mapFrameCostMs"] = new Dictionary<string, object?>
                {
                    ["nodeAndMoonTarget"] = CostSummary(_costPhases[0]), ["nodeMoonTargetAndTransferPanel"] = CostSummary(_costPhases[1]),
                    ["moonTargetTransferPanelNoNode"] = CostSummary(_costPhases[2]), ["moonTargetNoNode"] = CostSummary(_costPhases[3]),
                };
                // The plan goes; the vessel's own orbit in view; a click on a point of its line.
                _session.ManoeuvrePlan.Restore(Array.Empty<ManoeuvreNode>(), -1);
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                _map.Camera.OrbitMetres = 4.0e6;
                _map.Camera.Pitch = 1.3;
                _nextAt = t + 0.5;
                _step = 75;
                break;
            }
            case 75:
            {
                if (!TryClearPathPoint(out var position, out _warpPointUt))
                {
                    Fail("no sampled path of the vessel to click on");
                    _done = true;
                    _finish();
                    return;
                }
                _pointScreen = SetScreen(position);
                ClickAt(_pointScreen);
                _nextAt = t + 0.3;
                _step = 76;
                break;
            }
            case 77:
            {
                var menu = _map.PathMenu;
                if (!menu.Visible || menu.WarpButton.Disabled)
                {
                    Fail("the path menu is not open with Warp here enabled after the click");
                    _done = true;
                    _finish();
                    return;
                }
                _warpStartUt = _session.UniversalTime;
                _warpLastUt = _warpStartUt;
                _warpMaxStep = 0;
                _warpDeadline = t + 25.0;
                ClickAt(CentreOfControl(menu.WarpButton));
                _nextAt = t + 0.05;
                _step = 78;
                break;
            }
        }
    }

    /// <summary>Reads and shots of the encounter phase.</summary>
    private void EncounterSample(double t)
    {
        if (_step == 78)
        {
            WarpWatch(t);
            return;
        }
        if (_step == 79)
        {
            EncounterFinish(t);
            return;
        }
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 72 when EncounterPlanet:
            {
                var panel = _map.GetTree().Root.FindChild("TransferPanel", true, false) as Periapsis.GodotHead.Ui.TransferPanel;
                if (!_panelOpened)
                {
                    ReadPlanetEncounter("vesselFocus");
                    _saveShot(System.IO.Path.Combine(_outDir, "encounter-planet-vessel-focus.png"));
                    // Plan 1584: the Transfer panel open with the Target row in use: the ASAP option shows for the planet (and in-plane does not), a picture of it.
                    if (panel is not null)
                    {
                        _panelOpened = true;
                        panel.Visible = true;
                        panel.TargetRowButton.EmitSignal(BaseButton.SignalName.Pressed);
                        _nextAt = t + 0.6;
                        break;
                    }
                }
                else if (panel is not null)
                {
                    _report["transferPanelOptions"] = new Dictionary<string, object?>
                    {
                        ["targetRowInUse"] = panel.TargetRowSelected, ["asapVisible"] = panel.AsapCheck.Visible, ["inPlaneVisible"] = panel.InPlaneCheck.Visible,
                    };
                    if (!panel.AsapCheck.Visible || panel.InPlaneCheck.Visible)
                        Fail("the Transfer panel does not show ASAP (and hide in-plane) for a planet planned to through the Target row");
                    _saveShot(System.IO.Path.Combine(_outDir, "transfer-panel-asap.png"));
                    panel.Visible = false;
                }
                _map.FocusBody(_targetId);
                _map.Camera.OrbitMetres = 4.0e7;
                _map.Camera.Pitch = 1.2;
                _nextAt = t + 0.8;
                _step = 73;
                break;
            }
            case 73 when EncounterPlanet:
            {
                ReadPlanetEncounter("targetFocus");
                _saveShot(System.IO.Path.Combine(_outDir, "encounter-planet-target-focus.png"));
                _done = true;
                _finish();
                break;
            }
            case 72:
            {
                // Plan 1581: the phase read-out the map holds for the targeted planet (empty for a moon, whose parent is the craft's body).
                _report["transferPhaseText"] = _map.TransferPhaseText;
                ReadEncounterMarkers();
                CheckLabels("encounter-planned");
                _saveShot(System.IO.Path.Combine(_outDir, "encounter-planned.png"));
                _map.FocusBody(_targetId);
                _map.Camera.OrbitMetres = 6.0e6;
                _map.Camera.Pitch = 1.2;
                _nextAt = t + 0.6;
                _step = 73;
                break;
            }
            case 73:
            {
                CheckLabels("encounter-flyby");
                _saveShot(System.IO.Path.Combine(_outDir, "encounter-flyby.png"));
                _nextAt = t + 0.1;
                _step = 74;
                break;
            }
            case 76:
            {
                var menu = _map.PathMenu;
                var section = new Dictionary<string, object?>
                {
                    ["visible"] = menu.Visible, ["menuUt"] = menu.Ut, ["expectedUt"] = _warpPointUt,
                    ["warpEnabled"] = !menu.WarpButton.Disabled, ["nodesBefore"] = _session.ManoeuvrePlan.Count,
                    ["warpText"] = menu.WarpButton.Text, ["addText"] = menu.AddNodeButton.Text,
                };
                _report["pathMenu"] = section;
                if (!menu.Visible) Fail("a click on the orbit line did not open the path menu");
                if (Math.Abs(menu.Ut - _warpPointUt) > 30.0) Fail($"the menu is for UT {menu.Ut:F1}, the clicked point is at {_warpPointUt:F1} (30 s)");
                if (_session.ManoeuvrePlan.Count != 0) Fail("a click on the line placed a node without the menu");
                _saveShot(System.IO.Path.Combine(_outDir, "path-menu.png"));
                _nextAt = t + 0.1;
                _step = 77;
                break;
            }
        }
    }

    /// <summary>Warp here is running: watches the clock until the session ends the warp (or the deadline).</summary>
    private void WarpWatch(double t)
    {
        var ut = _session.UniversalTime;
        _warpMaxStep = Math.Max(_warpMaxStep, ut - _warpLastUt);
        _warpLastUt = ut;
        var armed = _session.WarpTargetUt is not null;
        if (armed && t < _warpDeadline)
            return;
        var stopsBefore = _warpPointUt - ut;
        var section = new Dictionary<string, object?>
        {
            ["startUt"] = _warpStartUt, ["pointUt"] = _warpPointUt, ["finalUt"] = ut, ["secondsBeforePoint"] = stopsBefore,
            ["largestFrameStepSeconds"] = _warpMaxStep, ["stillArmed"] = armed, ["timeoutSeconds"] = 25.0,
            ["stopLeadSeconds"] = DemoFreePlaySession.WarpStopLeadSeconds,
        };
        _report["warpHere"] = section;
        if (armed) Fail("the warp to the point did not finish in 25 s");
        if (stopsBefore < 0.0) Fail($"the warp passed the point by {-stopsBefore:F1} s");
        if (stopsBefore > DemoFreePlaySession.WarpStopLeadSeconds + 10.0) Fail($"the warp stopped {stopsBefore:F1} s before the point (expected within the lead of {DemoFreePlaySession.WarpStopLeadSeconds:F0} s plus 10 s)");
        if (ut - _warpStartUt < 0.9 * (_warpPointUt - _warpStartUt)) Fail("the warp covered less than 90 % of the way");
        // Plan 605: 0.5 s, not 1 s: at 100 km Kerbin's install limits (plan 602) allow 100x, not 1000x, and a fast harness frame is about 9 ms.
        if (_warpMaxStep < 0.5) Fail($"the clock never ran faster than {_warpMaxStep:F1} s a frame: no warp");
        // Add manoeuvre node through the menu at a later point.
        if (!TryPathPoint(0.85, out var position, out _addPointUt))
        {
            Fail("no path point for the Add manoeuvre node click");
            _done = true;
            _finish();
            return;
        }
        ClickAt(SetScreen(position));
        _nextAt = t + 0.3;
        _step = 79;
    }

    /// <summary>The last reads: Add manoeuvre node through the menu (input is processed at once, so the node is there when the press returns), then the end.</summary>
    private void EncounterFinish(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        var menu = _map.PathMenu;
        var section = new Dictionary<string, object?> { ["menuVisible"] = menu.Visible, ["menuUt"] = menu.Ut, ["expectedUt"] = _addPointUt, ["nodesBefore"] = _session.ManoeuvrePlan.Count };
        _report["addNodeFromMenu"] = section;
        if (!menu.Visible)
        {
            Fail("the path menu did not open for the second click");
        }
        else
        {
            ClickAt(CentreOfControl(menu.AddNodeButton));
            section["nodesAfter"] = _session.ManoeuvrePlan.Count;
            section["menuClosedAfter"] = !menu.Visible;
            if (_session.ManoeuvrePlan.Count != 1)
            {
                Fail($"{_session.ManoeuvrePlan.Count} nodes after Add manoeuvre node, expected 1");
            }
            else
            {
                var ut = _session.ManoeuvrePlan.Nodes[0].UniversalTime;
                section["nodeUt"] = ut;
                if (Math.Abs(ut - _addPointUt) > 30.0) Fail($"the node is at UT {ut:F1}, the clicked point is at {_addPointUt:F1} (30 s)");
            }
            if (menu.Visible) Fail("the path menu stayed open after Add manoeuvre node");
        }
        _done = true;
        _finish();
    }

    /// <summary>Plan 1573: <c>PERIAPSIS_MAP_ENCOUNTER=planet</c> runs the encounter phase for the Transfer planner's node from a 150 km orbit to the innermost planet (<c>PERIAPSIS_MAP_INPLANE=1</c> with the in-plane window option on).</summary>
    private bool _panelOpened;

    private static bool EncounterPlanet => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_ENCOUNTER") is "planet" or "star";

    /// <summary>
    /// Plan 1587: <c>PERIAPSIS_MAP_ENCOUNTER=star</c>: the craft is on the star's orbit beside the innermost planet's (100 Mm wider, 3 radians behind it) and the planner's phasing transfer
    /// (plan 1584) arrives several turns after the burn. The encounter patch must be drawn, with its markers, though the path after the node sees it only on a later turn.
    /// </summary>
    private static bool EncounterStar => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_ENCOUNTER") == "star";

    private void PlaceNearPlanetOrbit()
    {
        var world = _session.World;
        var planet = InnermostPlanet();
        Periapsis.Sim.Bodies.BodyRecord star = world.Bodies[0];
        foreach (var b in world.Bodies)
        {
            if (b.ParentId is null)
                star = b;
        }
        var ut = _session.UniversalTime;
        var planetElements = planet.Ephemeris!.Value.Elements;
        var el = planetElements with { SemiMajorAxis = planetElements.SemiMajorAxis + 1.0e8, MeanAnomaly = planetElements.MeanAnomaly + 3.0, BodyRefId = star.Id };
        var state = TwoBody.StateFromElements(star.Mu, el, ut);
        if (!_session.TryPrimaryPhys(out var phys, out _))
            throw new InvalidOperationException("the map scenario needs a vessel under physics (-site orbit)");
        _session.SetPrimaryPhysics(new PhysicsState(star.Id, state.Position, state.Velocity, ut, phys.Mass));
    }

    private Periapsis.Sim.Bodies.BodyRecord InnermostPlanet()
    {
        Periapsis.Sim.Bodies.BodyRecord? best = null;
        var star = _session.World.Bodies[0];
        foreach (var b in _session.World.Bodies)
        {
            if (b.ParentId is null)
                star = b;
        }
        foreach (var b in _session.World.Bodies)
        {
            if (b.ParentId == star.Id && b.Ephemeris is { } eph && (best is null || eph.Elements.SemiMajorAxis < best.Value.Ephemeris!.Value.Elements.SemiMajorAxis))
                best = b;
        }
        return best ?? throw new InvalidOperationException("the star has no planet");
    }

    /// <summary>
    /// Plan 1573: what the map holds for the planned transfer to a planet, against what the sim path holds: the planned lines by kind and the body they are about, the pick paths, the patch markers,
    /// the Encounter marker's place on the line and on the screen, and the Pe marker's height against the planner's closest approach. All of it is written to the report under <paramref name="tag"/>.
    /// </summary>
    private void ReadPlanetEncounter(string tag)
    {
        var set = _map.LastSet;
        var section = new Dictionary<string, object?>();
        var target = default(Periapsis.Sim.Bodies.BodyRecord);
        foreach (var b in _session.World.Bodies)
        {
            if (b.Id == _targetId)
                target = b;
        }
        var size = Viewport.GetVisibleRect().Size;
        var lines = new List<string>();
        var targetLines = 0;
        foreach (var line in set.Lines)
        {
            if (line.Kind is OrbitLineKind.GhostCurrent or OrbitLineKind.GhostPatch or OrbitLineKind.GhostPatchLater or OrbitLineKind.GhostTransfer)
            {
                lines.Add($"{line.Kind} owner {line.OwnerId} about {line.AttractorId}: {line.Count} points");
                if (line.AttractorId == _targetId && line.Count >= 2)
                    targetLines++;
            }
        }
        section["ghostLines"] = lines;
        var paths = new List<string>();
        foreach (var path in set.PickPaths)
        {
            if (path.Index == 1 && path.Points.Count > 0)
                paths.Add($"index {path.Index} later {path.Later} about {path.AttractorId}: {path.Points.Count} points UT {path.Points[0].Ut:F0} to {path.Points[path.Points.Count - 1].Ut:F0}");
        }
        section["planPickPaths"] = paths;
        var markers = new List<string>();
        OrbitMarker? encounter = null, pe = null;
        foreach (var m in set.PatchMarkers)
        {
            if (m.NodeIndex != 0)
                continue;
            var screen = SetScreen(m.Position);
            markers.Add($"{m.Kind} patch {m.PatchIndex}: {m.Label} at screen ({screen.X:F0}, {screen.Y:F0}) of {size.X:F0}x{size.Y:F0}");
            var firstPatch = EncounterStar ? 0 : 1;
            if (m.Kind == OrbitMarkerKind.Encounter && m.PatchIndex >= firstPatch) encounter = m;
            if (m.Kind == OrbitMarkerKind.Periapsis && m.PatchIndex >= firstPatch) pe = m;
        }
        section["patchMarkers"] = markers;
        section["planner"] = new Dictionary<string, object?>
        {
            ["node"] = _session.ManoeuvrePlan.Count > 0 ? _session.ManoeuvrePlan.Nodes[0] : null,
            ["predictedClosestApproachMetres"] = _session.LastHohmannPlan?.PredictedClosestApproachMetres,
            ["targetSphereMetres"] = target.SphereOfInfluenceRadius,
        };
        // The sim's own chain for the same node.
        var vessel = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
        if (_session.ManoeuvrePlan.Count > 0
            && _session.ManoeuvrePlan.GetChainedStates(vessel, _session.World.Bodies, _session.World.BodyPositions, _session.World.BodyVelocities) is { } states
            && _session.ManoeuvrePlan.GetChainedSegments(states, _session.World.Bodies, _session.World.BodyPositions, _session.World.BodyVelocities, OrbitLines.GhostSamplesPerSegment) is { } segments)
        {
            var simPatches = new List<string>();
            foreach (var p in segments[0].Patches)
                simPatches.Add($"body {p.BodyId} UT {p.EntryUt:F0} to {p.ExitUt?.ToString("F0") ?? "-"}: {p.Points.Count} points");
            section["simPatches"] = simPatches;
            section["simCrossingUt"] = segments[0].Crossing?.Ut;
            section["simSegmentLoop"] = segments[0].Loop;
            section["simSegmentEndUt"] = segments[0].Current[segments[0].Current.Count - 1].Ut;
            section["nodeUt"] = _session.ManoeuvrePlan.Nodes[0].UniversalTime;
            if (!System.Linq.Enumerable.Any(segments[0].Patches, p => p.BodyId == _targetId))
                Fail($"{tag}: the sim path after the node has no patch about the target");
            // Plan 1590: the drawn encounter's periapsis is above the target's surface, in the band round the wanted height, and the planner's own number is it.
            foreach (var p in segments[0].Patches)
            {
                if (p.BodyId != _targetId || !PatchGeometry.TryPeriapsis(target.Mu, p, out var drawnPe, out _, out _))
                    continue;
                var radius = target.EquatorialRadius ?? 0.0;
                section["drawnPeriapsisMetres"] = drawnPe;
                section["drawnPeriapsisAltitudeMetres"] = drawnPe - radius;
                section["safeBandMetres"] = new[] { SafeEncounter.BandLowRadius(target), SafeEncounter.BandHighRadius(target) };
                if (!SafeEncounter.InBand(target, drawnPe))
                    Fail($"{tag}: the drawn periapsis {drawnPe:F0} m (altitude {drawnPe - radius:F0} m) is outside the safe band {SafeEncounter.BandLowRadius(target):F0} to {SafeEncounter.BandHighRadius(target):F0} m");
                if (_session.LastHohmannPlan?.PredictedClosestApproachMetres is double planned && System.Math.Abs(planned - drawnPe) > 0.02 * drawnPe)
                    Fail($"{tag}: the planner says {planned:F0} m, the drawn patch has {drawnPe:F0} m");
            }
        }
        _report["planetEncounter-" + tag] = section;
        if (targetLines == 0) Fail($"{tag}: no planned line about the target planet");
        if (encounter is not { } e)
        {
            Fail($"{tag}: no Encounter marker on a patch after the star's");
        }
        else
        {
            var screen = SetScreen(e.Position);
            var onScreen = screen.X >= 0 && screen.Y >= 0 && screen.X <= size.X && screen.Y <= size.Y;
            section["encounterOnScreen"] = onScreen;
            if (tag == "targetFocus" && !onScreen) Fail($"{tag}: the Encounter marker is off the screen at ({screen.X:F0}, {screen.Y:F0})");
        }
        if (pe is null) Fail($"{tag}: no Pe marker on the encounter patch");
    }

    private void ReadEncounterMarkers()
    {
        var set = _map.LastSet;
        var section = new Dictionary<string, object?>();
        var home = Home();
        var target = default(Periapsis.Sim.Bodies.BodyRecord);
        foreach (var b in _session.World.Bodies)
        {
            if (b.Id == _targetId)
                target = b;
        }
        var radius = target.EquatorialRadius ?? 0.0;
        int ghostPatches = 0, ghostLater = 0;
        foreach (var line in set.Lines)
        {
            if (line.Kind == OrbitLineKind.GhostPatch) ghostPatches++;
            if (line.Kind == OrbitLineKind.GhostPatchLater) ghostLater++;
        }
        section["ghostPatchLines"] = ghostPatches;
        section["ghostLaterPatchLines"] = ghostLater;
        if (ghostPatches < 1) Fail("no planned patch line about the moon");

        OrbitMarker? encounter = null, pe = null;
        var labels = new List<string>();
        foreach (var m in set.PatchMarkers)
        {
            labels.Add($"{m.Kind} node {m.NodeIndex} patch {m.PatchIndex}: {m.Label}");
            if (m.NodeIndex != 0)
                continue;
            if (m.PatchIndex == 0 && m.Kind == OrbitMarkerKind.Encounter) encounter = m;
            if (m.PatchIndex == 0 && m.Kind == OrbitMarkerKind.Periapsis) pe = m;
        }
        section["patchMarkers"] = labels;
        if (encounter is null) Fail("no Encounter marker on the planned patch");
        if (pe is null) Fail("no Pe marker on the planned patch");

        // The patch the markers are on: the pick path of the planned orbit that is about the moon.
        PickPath? patch = null;
        foreach (var path in set.PickPaths)
        {
            if (path.Index == 1 && path.Points.Count > 0 && path.Points[0].AttractorId == _targetId)
                patch = path;
        }
        if (patch is null)
        {
            Fail("no planned pick path about the moon");
            _report["encounterMarkers"] = section;
            return;
        }
        if (encounter is { } e)
        {
            var d = (e.Position - (patch.Centre + patch.Points[0].Relative)).Magnitude;
            section["encounterOffPatchStartMetres"] = d;
            section["encounterLabel"] = e.Label;
            if (d > 1000.0) Fail($"the Encounter marker is {d:F0} m from the start of the patch");
            if (!e.Label.StartsWith("Encounter in ", StringComparison.Ordinal)) Fail($"Encounter label '{e.Label}'");
        }
        if (pe is { } p)
        {
            var fromCentre = (p.Position - patch.Centre).Magnitude;
            var expectedRadius = p.AltitudeMetres + radius;
            section["peRadiusFromMoonCentre"] = fromCentre;
            section["peAltitudeMetres"] = p.AltitudeMetres;
            section["peLabel"] = p.Label;
            if (Math.Abs(fromCentre - expectedRadius) > 1000.0) Fail($"the Pe marker is {fromCentre:F0} m from the moon centre, its altitude says {expectedRadius:F0} m");
            if (_session.LastHohmannPlan?.PredictedClosestApproachMetres is double predicted)
            {
                var expectedAltitude = predicted - radius;
                section["plannerAltitudeMetres"] = expectedAltitude;
                if (Math.Abs(p.AltitudeMetres - expectedAltitude) > 0.1 * Math.Max(expectedAltitude, 1000.0))
                    Fail($"the Pe marker altitude {p.AltitudeMetres:F0} m against the planner's {expectedAltitude:F0} m (10 %)");
            }
            else
            {
                Fail("the planner predicted no encounter");
            }
        }
        _ = home;
        _report["encounterMarkers"] = section;
    }
}
