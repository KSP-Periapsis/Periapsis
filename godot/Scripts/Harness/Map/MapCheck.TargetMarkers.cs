// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 739: the map with a target vessel in a slightly higher, inclined orbit, run alone with <c>PERIAPSIS_MAP_PHASE=markers739</c> (<c>-site orbit</c>; steps 240 and 241). The vessel is on a 152 by 156 km
/// orbit, the target on 152 by 160 km at 15 degrees. Both vessels' Pe and Ap markers, the controlled vessel's AN and DN (against the target) and the closest-approach markers must be shown, each Pe/Ap/AN/DN
/// label with a ring in its own orbit's colour. <c>map-markers739.png</c>.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the plan 739 marker phase runs (<c>PERIAPSIS_MAP_PHASE=markers739</c>).</summary>
    public static bool Markers739Only => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "markers739";

    private void Markers739Drive(double t)
    {
        if (t < _nextAt - 1e-9 || _step != 240)
            return;
        var home = Home();
        var radius = home.EquatorialRadius ?? 0;
        SetEllipse(radius + 152_000.0, radius + 156_000.0, 0.7);
        var a = radius + 156_000.0;
        var target = new OrbitalElements(radius + 156_000.0, (160_000.0 - 152_000.0) / (2.0 * radius + 312_000.0), 15.0 * System.Math.PI / 180.0, 0.4, 0.2, 0.9, _session.UniversalTime, home.Id);
        _session.World.AddVessel(new RailsVessel(home.Id, target, _session.UniversalTime, name: "TargetProbe"));
        _session.SetTarget(_session.World.Vessels.Count - 1);
        Key(Godot.Key.M);
        _map.FocusVessel(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
        _map.Camera.OrbitMetres = 1.2e6;
        _map.Camera.Pitch = 1.0;
        _nextAt = t + 1.5;
        _step = 241;
    }

    private void Markers739Sample(double t)
    {
        if (t < _nextAt - 1e-9 || _step != 241)
            return;
        var screen = _map.Markers.Screen;
        var rings = _map.Markers.LabelOutlines;
        var index = _session.World.Vessels.Count - 1;
        var rows = new Dictionary<string, object?>();
        foreach (var key in new[] { "pe", "ap", "an", "dn", "pe-v" + index, "ap-v" + index })
        {
            var shown = screen.ContainsKey(key);
            rows[key] = new Dictionary<string, object?> { ["shown"] = shown, ["text"] = _map.Markers.Texts.GetValueOrDefault(key), ["ring"] = rings.TryGetValue(key, out var c) ? c.ToHtml() : null };
            if (!shown)
                Fail("the marker " + key + " is not shown");
            else if (!rings.ContainsKey(key))
                Fail("the label " + key + " has no ring");
        }
        var approaches = 0;
        foreach (var key in screen.Keys)
        {
            if (key.StartsWith("ca"))
                approaches++;
        }
        rows["closestApproachMarkers"] = approaches;
        // Plan 1585: the markers sit at the crossing of the two orbit paths: the controlled vessel's marker is on the target's orbit (a few km, not far along the path), whatever the timing.
        var other = _session.World.Vessels[index].Vessel;
        var mu = Home().Mu;
        var period = TwoBody.Period(mu, other.Elements.SemiMajorAxis);
        var crossingRows = new List<object?>();
        foreach (var m in _session.MapTargetApproaches)
        {
            var nearest = double.MaxValue;
            for (var i = 0; i < 720; i++)
                nearest = System.Math.Min(nearest, (TwoBody.StateFromElements(mu, other.Elements, _session.UniversalTime + period * i / 720.0).Position - m.VesselPosition).Magnitude);
            crossingRows.Add(new Dictionary<string, object?> { ["inSeconds"] = m.UniversalTime - _session.UniversalTime, ["targetSeparationMetres"] = m.DistanceMetres, ["vesselMarkerToTargetOrbitMetres"] = nearest });
            if (nearest > 0.05 * other.Elements.SemiMajorAxis)
                Fail("the vessel's closest-approach marker is " + nearest + " m from the target's orbit: not at the crossing");
        }
        rows["crossings1585"] = crossingRows;
        if (_session.MapTargetApproaches.Count == 0)
            Fail("no closest approach between the two near circular orbits");
        _report["markers739"] = rows;
        _saveShot(System.IO.Path.Combine(_outDir, "map-markers739.png"));
        // Plan 1427: a node that turns the plane; the planned orbit gets its own AN/DN against the target, then (no target) against the equator.
        var vessel = _session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].Vessel;
        if (!_session.ManoeuvrePlan.TryAddNode(_session.UniversalTime + 600.0, 0.0, 300.0, 0.0, _session.UniversalTime, vessel.Elements, out var reason))
            Fail("could not add the node: " + reason);
        _nextAt = t + 2.0;
        _step = 242;
    }

    private void Nodes1427Sample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        var screen = _map.Markers.Screen;
        var withTarget = _step == 242;
        var rows = new Dictionary<string, object?>();
        foreach (var key in new[] { "an0", "dn0" })
        {
            var shown = screen.ContainsKey(key);
            rows[key] = new Dictionary<string, object?> { ["shown"] = shown, ["text"] = _map.Markers.Texts.GetValueOrDefault(key) };
            if (!shown)
                Fail((withTarget ? "with a target: " : "without a target: ") + "the planned marker " + key + " is not shown");
        }
        _report[withTarget ? "nodes1427Target" : "nodes1427Equator"] = rows;
        _saveShot(System.IO.Path.Combine(_outDir, withTarget ? "map-nodes1427-target.png" : "map-nodes1427-equator.png"));
        if (withTarget)
        {
            _session.ClearTarget();
            _nextAt = t + 2.0;
            _step = 243;
            return;
        }
        _done = true;
        _finish();
    }
}
