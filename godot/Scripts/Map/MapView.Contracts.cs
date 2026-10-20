// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 426: what the contracts show on the map and in the tracking station. An orbit target is a ghost orbit (sampled by <see cref="OrbitLines"/> as a <see cref="OrbitLineKind.Contract"/> line, amber, green while
/// the vessel meets it) with its periapsis and apoapsis marked and labelled; a survey waypoint is a dot with its name on the globe of its body (not on the far side, and not while the globe is a speck); the body an
/// accepted contract is about has its name in the contract colour. A flight's map shows the accepted contracts; the tracking station adds the offered ones (the install's <c>DisplayOfferedOrbits</c> and <c>DisplayOfferedWaypoints</c>).
/// </summary>
public sealed partial class MapView
{
    private ContractTargetSet _contractTargets = ContractTargetSet.Empty;

    /// <summary>A globe this many pixels across (radius) or more shows its waypoints; a smaller one is a dot and its waypoints would sit on it.</summary>
    public const double WaypointMinGlobePixels = 24.0;

    /// <summary>The targets of the last update (for the harness).</summary>
    public ContractTargetSet ContractTargets => _contractTargets;

    private void PrepareContractQuery(ref OrbitLineQuery query)
    {
        _contractTargets = _session.ContractTargets(StationMode);
        query.ContractOrbits = _contractTargets.Orbits;
    }

    /// <summary>The marker key of a waypoint: "wp", the contract and the parameter.</summary>
    public static string WaypointKey(int contractId, int parameterId) =>
        "wp" + contractId.ToString(CultureInfo.InvariantCulture) + "_" + parameterId.ToString(CultureInfo.InvariantCulture);

    /// <summary>Places the ghost orbits' markers and the waypoints (between the markers' begin and end).</summary>
    private void PlaceContractMarkers(Periapsis.Sim.World.World world)
    {
        foreach (var marker in _set.ContractMarkers)
        {
            _markers.Place(marker.Key, MapPosition(marker.Position), _camera, marker.Matched ? UiTheme.MapContractMatched : UiTheme.MapContract, marker.Label, dot: true, pill: true);
        }
        if (_contractTargets.Waypoints.Count == 0)
            return;
        var ut = world.UniversalTime;
        var pixelsPerRadian = PixelsPerRadian();
        foreach (var waypoint in _contractTargets.Waypoints)
        {
            if (!_spheres.TryGetValue(waypoint.BodyId, out var entry))
                continue;
            Periapsis.Sim.Bodies.BodyRecord? record = null;
            foreach (var body in world.Bodies)
            {
                if (body.Id == waypoint.BodyId)
                    record = body;
            }
            if (record is not { } found)
                continue;
            var direction = GodotFrames.Direction(BodyFixedFrame.ToInertial(waypoint.BodyFixedUnit, found.RotationAngleAt(ut))).Normalized();
            var radius = entry.Root.Basis.Scale.X;
            var point = entry.Root.Position + (direction * radius);
            if (_camera.IsPositionBehind(point) || (point - entry.Root.Position).Dot(_camera.GlobalPosition - point) < 0f)
                continue;
            var distance = (_camera.GlobalPosition - entry.Root.Position).Length();
            if (distance <= 0f || radius / distance * pixelsPerRadian < WaypointMinGlobePixels)
                continue;
            _markers.Place(WaypointKey(waypoint.ContractId, waypoint.ParameterId), point, _camera, UiTheme.MapContract, waypoint.Name, dot: true, pill: true);
        }
    }
}
