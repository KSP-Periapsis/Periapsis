// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 426: what the contracts show on the map and in the tracking station. An orbit target is a ghost orbit (sampled by <see cref="OrbitLines"/> as a <see cref="OrbitLineKind.Contract"/> line, amber, green while
/// the vessel meets it) with its periapsis and apoapsis marked and labelled; a survey waypoint is a dot with its label on the globe of its body (not on the far side, and not while the globe is a speck); the body an
/// accepted contract is about has its name in the contract colour. A flight's map shows the accepted contracts; the tracking station adds the offered ones (the install's <c>DisplayOfferedOrbits</c> and <c>DisplayOfferedWaypoints</c>).
/// Plan 484: a waypoint's label is its contract's number and its place in it ("7-2"); the station filters waypoints (<see cref="WaypointFilter"/>), outlines the chosen contract's in cyan
/// (<see cref="HighlightContract"/>) and marks the launch sites on the home body.
/// </summary>
public sealed partial class MapView
{
    private ContractTargetSet _contractTargets = ContractTargetSet.Empty;

    /// <summary>A globe this many pixels across (radius) or more shows its waypoints; a smaller one is a dot and its waypoints would sit on it.</summary>
    public const double WaypointMinGlobePixels = 24.0;

    /// <summary>Plan 484: a globe this many pixels (radius) or more, zoomed in on, also shows the names of its launch sites; below it the sites are dots (the names of the home body's would overlap each other and the waypoints').</summary>
    public const double LaunchSiteLabelGlobePixels = 400.0;

    /// <summary>The targets of the last update (for the harness).</summary>
    public ContractTargetSet ContractTargets => _contractTargets;

    /// <summary>Plan 484: which waypoints the tracking station draws (the flight's map always draws its accepted ones). The chosen contract's are drawn whatever this says.</summary>
    public WaypointFilter WaypointFilter { get; set; } = WaypointFilter.Accepted;

    /// <summary>Plan 484: the contract whose waypoints are outlined (and drawn whatever the filter says), or 0 for none.</summary>
    public int HighlightedContractId { get; private set; }

    /// <summary>Plan 484: outlines the waypoints of contract <paramref name="contractId"/> (0 clears it).</summary>
    public void HighlightContract(int contractId) => HighlightedContractId = contractId;

    /// <summary>The camera distance, in the orbit's apoapsis radii, that frames a whole contract orbit (plan 636). [H]</summary>
    public const double AimOrbitRadii = 3.0;

    /// <summary>Plan 636: focuses the body of a contract orbit and pulls the camera out to show the whole orbit, tilted so its plane reads.</summary>
    public void AimAtOrbit(ContractOrbitTarget orbit)
    {
        Periapsis.Sim.Bodies.BodyRecord? record = null;
        foreach (var body in _session.World.Bodies)
        {
            if (body.Id == orbit.BodyId)
                record = body;
        }
        if (record is not { } found)
            return;
        FocusBody(orbit.BodyId);
        _camera.OrbitMetres = ((found.EquatorialRadius ?? 600_000.0) + orbit.ApoapsisAltitude) * AimOrbitRadii;
        _camera.Pitch = 0.6;
    }

    /// <summary>Plan 484: raised in station mode with the contract and parameter ids of the waypoint a click picked.</summary>
    public event Action<int, int>? WaypointPicked;

    private void PrepareContractQuery(ref OrbitLineQuery query)
    {
        _contractTargets = _session.ContractTargets(StationMode);
        query.ContractOrbits = _contractTargets.Orbits;
    }

    /// <summary>The marker key of a waypoint: "wp", the contract and the parameter.</summary>
    public static string WaypointKey(int contractId, int parameterId) =>
        "wp" + contractId.ToString(CultureInfo.InvariantCulture) + "_" + parameterId.ToString(CultureInfo.InvariantCulture);

    private static bool TryWaypointKey(string key, out int contractId, out int parameterId)
    {
        contractId = parameterId = 0;
        if (!key.StartsWith("wp", StringComparison.Ordinal))
            return false;
        var parts = key.Substring(2).Split('_');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out contractId)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out parameterId);
    }

    /// <summary>The marker key of a launch site in the station: "ls" and its place in the list.</summary>
    public static string LaunchSiteKey(int index) => "ls" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>Plan 484: the waypoint whose dot is under a screen position (within the node pick distance), or null.</summary>
    public (int ContractId, int ParameterId)? PickWaypoint(Vector2 screen)
    {
        var limit = UiTheme.Px(UiTheme.MapNodePickPixels);
        var best = double.MaxValue;
        (int, int)? pick = null;
        foreach (var (key, at) in _markers.Screen)
        {
            if (!TryWaypointKey(key, out var contractId, out var parameterId))
                continue;
            var d = at.DistanceTo(screen);
            if (d <= limit && d < best)
            {
                best = d;
                pick = (contractId, parameterId);
            }
        }
        return pick;
    }

    /// <summary>The point on a body's globe (map units) over a body-fixed direction, and the globe's radius in pixels; false when the globe is not in the scene or the point faces away from the camera.</summary>
    private bool TryGlobePoint(Periapsis.Sim.World.World world, int bodyId, Vec3 bodyFixedUnit, double pixelsPerRadian, out Vector3 point, out double globePixels, double heightMetres = 0.0)
    {
        point = default;
        globePixels = 0.0;
        if (!_spheres.TryGetValue(bodyId, out var entry))
            return false;
        Periapsis.Sim.Bodies.BodyRecord? record = null;
        foreach (var body in world.Bodies)
        {
            if (body.Id == bodyId)
                record = body;
        }
        if (record is not { } found)
            return false;
        var direction = GodotFrames.Direction(BodyFixedFrame.ToInertial(bodyFixedUnit, found.RotationAngleAt(world.UniversalTime))).Normalized();
        var radius = entry.Root.Basis.Scale.X;
        var lift = heightMetres > 0.0 && (found.EquatorialRadius ?? 0.0) > 0.0 ? 1.0 + (heightMetres / found.EquatorialRadius!.Value) : 1.0; // plan 587: a flying waypoint hangs above the globe
        point = entry.Root.Position + (direction * (radius * (float)lift));
        if (_camera.IsPositionBehind(point) || (point - entry.Root.Position).Dot(_camera.GlobalPosition - point) < 0f)
            return false;
        var distance = (_camera.GlobalPosition - entry.Root.Position).Length();
        if (distance <= 0f)
            return false;
        globePixels = radius / distance * pixelsPerRadian;
        return globePixels >= WaypointMinGlobePixels;
    }

    /// <summary>Places the ghost orbits' markers, the waypoints and, in the station, the launch sites (between the markers' begin and end).</summary>
    private void PlaceContractMarkers(Periapsis.Sim.World.World world)
    {
        foreach (var marker in _set.ContractMarkers)
        {
            var colour = marker.Matched ? UiTheme.MapContractMatched : UiTheme.MapContract;
            if (marker.Kind == ContractMarkerKind.Direction)
            {
                // Plan 636: the way the orbit is travelled, a chevron on the line (no text).
                _markers.PlaceChevron(marker.Key, MapPosition(marker.Position), GodotFrames.Direction(marker.Direction), _camera, colour, UiTheme.MapChevronPixels);
                continue;
            }
            _markers.Place(marker.Key, MapPosition(marker.Position), _camera, marker.Matched ? UiTheme.MapContractMatched : UiTheme.MapContract, marker.Label, dot: true, pill: true);
        }
        var pixelsPerRadian = PixelsPerRadian();
        if (StationMode)
            PlaceLaunchSiteMarkers(world, pixelsPerRadian);
        if (_contractTargets.Waypoints.Count == 0)
            return;
        var target = _session.TargetWaypoint;
        foreach (var waypoint in _contractTargets.Waypoints)
        {
            var highlighted = StationMode && HighlightedContractId == waypoint.ContractId;
            if (StationMode && !TrackingWaypointRules.Visible(WaypointFilter, waypoint.Offered, highlighted))
                continue;
            if (!TryGlobePoint(world, waypoint.BodyId, waypoint.BodyFixedUnit, pixelsPerRadian, out var point, out _, waypoint.MarkerAltitudeMetres ?? 0.0))
                continue;
            var isTarget = target is { } t && t.ContractId == waypoint.ContractId && t.ParameterId == waypoint.ParameterId;
            var colour = isTarget ? UiTheme.MapTarget : waypoint.Offered ? UiTheme.MapContractOffered : UiTheme.MapContract;
            var dot = highlighted ? UiTheme.MapDotSize * 1.9f : isTarget ? UiTheme.MapDotSize * 1.4f : (float?)null;
            _markers.Place(WaypointKey(waypoint.ContractId, waypoint.ParameterId), point, _camera, colour, waypoint.Label, dot: true, pill: true,
                dotPixels: dot, outline: highlighted ? UiTheme.MapWaypointHighlight : null);
        }
    }

    /// <summary>Plan 484: the launch sites of the home body as dots with their picker names (the names only while the globe is large enough to tell them apart).</summary>
    private void PlaceLaunchSiteMarkers(Periapsis.Sim.World.World world, double pixelsPerRadian)
    {
        var sites = _session.StationLaunchSites;
        for (var i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            if (!TryGlobePoint(world, site.BodyId, site.BodyFixedUnit, pixelsPerRadian, out var point, out var globePixels))
                continue;
            _markers.Place(LaunchSiteKey(i), point, _camera, UiTheme.MapLaunchSite, globePixels >= LaunchSiteLabelGlobePixels ? site.Label : "", dot: true, pill: true,
                dotPixels: UiTheme.MapDotSize * 0.9f);
        }
    }
}
