// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 416: targeting in the flight map. A click on a body (its sphere), on another vessel's dot, or on the orbit line of either, opens <see cref="TargetMenu"/> (Set as target / Clear
/// target, Focus); the target is drawn in its own colour (dot, name, orbit line) and the closest approaches of the current orbit to it are marked on both orbits with their distance and time.
/// Every other vessel has a dot with its name in the flight map (the tracking station already had them); only the target's orbit is drawn besides the controlled vessel's.
/// </summary>
public sealed partial class MapView
{
    private TargetMenu _targetMenu = null!;

    /// <summary>What a click picked: a body or a vessel.</summary>
    public readonly record struct TargetPick(TargetKind Kind, int Id);

    /// <summary>The popup of a click on a body or another vessel (Plan 416).</summary>
    public TargetMenu TargetPopup => _targetMenu;

    /// <summary>The marker key of another vessel's dot in the flight map: "ov" and its index.</summary>
    public static string OtherVesselKey(int index) => "ov" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The marker key of a closest-approach marker: "ca{n}v" on the vessel's orbit, "ca{n}t" at the target.</summary>
    public static string ApproachKey(int index, bool vesselSide) => "ca" + index.ToString(CultureInfo.InvariantCulture) + (vesselSide ? "v" : "t");

    private void CreateTargetMenu()
    {
        _targetMenu = new TargetMenu();
        _menuLayer.AddChild(_targetMenu);
        _editor.MarkerPicker = position => PickTarget(position) is not null;
        _editor.MarkerUnderPointerIsDotOrSphere = position => PickTarget(position, includeLines: false) is not null;
        // Plan 571: a vessel's or waypoint's dot beats the line; a body's disc beats it only where the line's point is hidden behind that disc.
        _editor.MarkerUnderPointerIsDot = position => PickTarget(position, includeLines: false, includeBodies: false) is not null;
        _editor.PointIsHiddenByBody = HiddenByBody;
        _editor.BodyUnderPointer = position => PickTarget(position, includeLines: false) is not null;
        _editor.MarkerClicked += position =>
        {
            // Plan 705: the popup opens at once; a second click of a double click closes it (every press does) and focuses instead (OnLeftPressed).
            if (PickTarget(position) is { } pick)
                OpenTargetMenu(position, pick);
        };
    }

    /// <summary>Opens the target menu for a body or a vessel at a screen position (the harness and a click call this).</summary>
    public void OpenTargetMenu(Vector2 position, TargetPick pick)
    {
        string name;
        bool isTarget;
        Action set;
        Action focus;
        TargetMenu.Entry? switchEntry = null;
        if (pick.Kind == TargetKind.Waypoint)
        {
            var (contractId, parameterId) = WaypointIds.Unpack(pick.Id);
            if (_session.ContractWaypointFor(contractId, parameterId) is not { } waypoint)
                return;
            _menu.Close();
            _pathMenu.Close();
            _targetMenu.OpenAt(position, waypoint.NumberedTitle + ", " + waypoint.SiteText.ToLowerInvariant(),
                _session.TargetWaypoint is { } held && held.ContractId == contractId && held.ParameterId == parameterId,
                () => _session.SetTargetWaypoint(contractId, parameterId), () => _session.ClearTarget(),
                new[] { new TargetMenu.Entry(Txt.Get("#PERI_map_focus"), Txt.Get("#PERI_map_focus_body_tip"),() => FocusBody(waypoint.BodyId)) });
            return;
        }
        if (pick.Kind == TargetKind.Body)
        {
            name = BodyName(pick.Id);
            isTarget = _session.TargetBodyId == pick.Id;
            set = () => _session.SetTargetBody(pick.Id);
            focus = () => FocusBody(pick.Id);
        }
        else
        {
            if (pick.Id < 0 || pick.Id >= _session.World.Vessels.Count)
                return;
            name = string.IsNullOrEmpty(_session.World.Vessels[pick.Id].Vessel.Name) ? Txt.Get("#PERI_map_vessel_n", pick.Id.ToString(CultureInfo.InvariantCulture)) : _session.World.Vessels[pick.Id].Vessel.Name!;
            isTarget = _session.TargetVesselIndex == pick.Id;
            set = () => _session.SetTarget(pick.Id);
            focus = () => FocusVessel(pick.Id);
            // Plan 1300: the same switch the flight view's menu, the vessel list and the tracking station use; a refusal shows as a disabled entry with its reason.
            var index = pick.Id;
            var refusal = _session.SwitchRefusal(index);
            switchEntry = new TargetMenu.Entry(Txt.Get("#PERI_map_switch_to_vessel"), refusal ?? Txt.Get("#PERI_vp_switch_tip"),() => SwitchToVessel(index), refusal is null);
        }
        _menu.Close();
        _pathMenu.Close();
        var entries = new List<TargetMenu.Entry> { new(Txt.Get("#PERI_map_focus"), Txt.Get("#PERI_map_focus_this_tip"), focus) };
        if (switchEntry is { } entry)
            entries.Add(entry);
        _targetMenu.OpenAt(position, name, isTarget, set, () => _session.ClearTarget(), entries);
    }

    private void SwitchToVessel(int index)
    {
        if (_session.SwitchControlTo(index) is { } failed)
            _log("[Periapsis.Godot] cannot take control: " + failed);
    }

    private string BodyName(int bodyId)
    {
        foreach (var body in _session.World.Bodies)
        {
            if (body.Id == bodyId)
                return DemoFreePlaySession.DebugBodyName(body);
        }
        return Txt.Get("#PERI_map_body_n", bodyId.ToString());
    }

    // ---- picking ---------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The body or other vessel under a screen position, or null: another vessel's dot, a body's sphere (a moon over its planet when both are under the pointer), then, further from the
    /// pointer, the orbit line of the current target only (within <see cref="UiTheme.MapLinePickPixels"/>; plan 1506).
    /// </summary>
    public TargetPick? PickTarget(Vector2 screen, bool includeLines = true, bool includeBodies = true)
    {
        if (StationMode)
            return null;
        var dotLimit = UiTheme.Px(UiTheme.MapNodePickPixels);
        var best = double.MaxValue;
        TargetPick? pick = null;
        // Plan 484: a survey waypoint's dot is a target too.
        foreach (var (key, at) in _markers.Screen)
        {
            if (!TryWaypointKey(key, out var contractId, out var parameterId))
                continue;
            var d = at.DistanceTo(screen);
            if (d <= dotLimit && d < best)
            {
                best = d;
                pick = new TargetPick(TargetKind.Waypoint, WaypointIds.Pack(contractId, parameterId));
            }
        }
        if (pick is not null)
            return pick;
        foreach (var (key, at) in _markers.Screen)
        {
            if (!key.StartsWith("ov", StringComparison.Ordinal) || !int.TryParse(key.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                continue;
            var d = at.DistanceTo(screen);
            if (d <= dotLimit && d < best)
            {
                best = d;
                pick = new TargetPick(TargetKind.Vessel, index);
            }
        }
        if (pick is not null)
            return pick;

        // Bodies: inside the sphere as drawn, or within the click distance of its centre; the smallest on screen wins (a moon in front of its planet).
        var pixelsPerRadian = PixelsPerRadian();
        var smallest = double.MaxValue;
        foreach (var (bodyId, centre) in _bodyScreen)
        {
            if (!includeBodies || !_spheres.TryGetValue(bodyId, out var entry))
                continue;
            var distanceUnits = (entry.Root.GlobalPosition - _camera.GlobalPosition).Length();
            var radiusPixels = distanceUnits > 1e-9 ? entry.Root.Basis.Scale.X / distanceUnits * pixelsPerRadian : 0.0;
            var reach = System.Math.Max(UiTheme.Px(UiTheme.MapFocusClickPixels), radiusPixels);
            var d = centre.DistanceTo(screen);
            if (d <= reach && radiusPixels < smallest)
            {
                smallest = radiusPixels;
                pick = new TargetPick(TargetKind.Body, bodyId);
            }
        }
        if (pick is not null || !includeLines)
            return pick;
        return PickTargetLine(screen);
    }

    /// <summary>Plan 571: true when a visible body's sphere lies between the camera and a map-space point (the point is on the far side of that body).</summary>
    public bool HiddenByBody(Vector3 world)
    {
        var camera = _camera.GlobalPosition;
        var toPoint = world - camera;
        var length = toPoint.Length();
        if (length < 1e-9f)
            return false;
        var direction = toPoint / length;
        foreach (var (_, entry) in _spheres)
        {
            if (!entry.Root.Visible)
                continue;
            var radius = entry.Root.Basis.Scale.X;
            var offset = entry.Root.GlobalPosition - camera;
            var along = offset.Dot(direction);
            if (along <= 0f)
                continue;
            var miss2 = offset.LengthSquared() - along * along;
            var half2 = radius * radius - miss2;
            if (half2 <= 0f)
                continue;
            // The sphere's near surface along the ray is before the point.
            if (along - Mathf.Sqrt(half2) < length)
                return true;
        }
        return false;
    }

    /// <summary>The body orbit line or other vessel's orbit line nearest to a screen position within the line pick distance, or null.</summary>
    private TargetPick? PickTargetLine(Vector2 screen)
    {
        var limit = UiTheme.Px(UiTheme.MapLinePickPixels);
        var best = (double)limit;
        TargetPick? pick = null;
        var primary = DemoFreePlaySession.PrimaryVesselIndex;
        // Plan 1506 (as the original): only the current target's line is clickable (its menu clears the target); no other object's line picks or highlights.
        var targetBody = _session.TargetBodyId;
        var targetVessel = _session.TargetVesselIndex;
        foreach (var line in _set.Lines)
        {
            TargetPick candidate;
            switch (line.Kind)
            {
                case OrbitLineKind.Body when line.Alpha >= 0.5f && targetBody == line.OwnerId:
                    candidate = new TargetPick(TargetKind.Body, line.OwnerId);
                    break;
                case OrbitLineKind.Vessel or OrbitLineKind.Patch or OrbitLineKind.Escape when line.OwnerId != primary && targetVessel == line.OwnerId:
                    candidate = new TargetPick(TargetKind.Vessel, line.OwnerId);
                    break;
                default:
                    continue;
            }
            var d = DistanceToLine(line, screen, best);
            if (d < best)
            {
                best = d;
                pick = candidate;
            }
        }
        return pick;
    }

    private double DistanceToLine(Periapsis.Sim.Presentation.OrbitLine line, Vector2 screen, double stopBelow)
    {
        var best = double.MaxValue;
        Vector2? previous = null;
        var count = line.Count;
        for (var i = 0; i <= count; i++)
        {
            if (i == count && !line.Closed)
                break;
            var world = MapPosition(line.Points[i % count]);
            if (_camera.IsPositionBehind(world))
            {
                previous = null;
                continue;
            }
            var point = _camera.UnprojectPosition(world);
            if (previous is { } from)
            {
                var d = DistanceToSegment(screen, from, point);
                if (d < best)
                    best = d;
                if (best < stopBelow * 0.1)
                    break;
            }
            previous = point;
        }
        return best;
    }

    private static double DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var length2 = ab.LengthSquared();
        if (length2 < 1e-9f)
            return p.DistanceTo(a);
        var t = Mathf.Clamp((p - a).Dot(ab) / length2, 0f, 1f);
        return p.DistanceTo(a + ab * t);
    }

    // ---- drawn -----------------------------------------------------------------------------------------------------------------------

    /// <summary>A vessel's name shows only when it is in the sphere of influence of the body the view is about (the focused vessel's body, else the focused body); else the marker has a tooltip only.</summary>
    internal bool VesselNameShown(Periapsis.Sim.World.World world, int index) =>
        index == FocusVesselIndex || world.Vessels[index].Vessel.DominantBodyId == LodBodyId(world);

    /// <summary>Plan 1565: true when vessel <paramref name="index"/> is left out of the map because the camera is so far out that its parent body's sphere is a few pixels wide (<paramref name="keep"/>: the target or the selected vessel stays). One body lookup, no patch scan.</summary>
    internal bool FarVesselHidden(Periapsis.Sim.World.World world, int index, bool keep)
    {
        var dominant = world.Vessels[index].Vessel.DominantBodyId;
        if (keep || dominant == OrbitLines.StarBodyId)
            return false;
        return OrbitLines.HideVesselAtFarZoom(true, false, false, OrbitLines.SoiApparentPixels(world, dominant, _origin, _camera.OrbitMetres, PixelsPerRadian()));
    }

    /// <summary>Other vessels' dots and the closest-approach markers; called between the markers' begin and end of the flight map.</summary>
    private void PlaceTargetMarkers(Periapsis.Sim.World.World world)
    {
        var primary = DemoFreePlaySession.PrimaryVesselIndex;
        for (var i = 0; i < world.Vessels.Count; i++)
        {
            var entry = world.Vessels[i];
            if (i == primary || entry.Kind == VesselKind.GroundFixture || !_session.TryVesselInertialPosition(i, out var inertial))
                continue;
            if (!_session.SpaceObjectKnown(i))
                continue; // plan 772: not detected at this station level
            var isTarget = _session.TargetVesselIndex == i;
            // Plan 688: an asteroid nobody tracks is not marked in the flight map (it is an unknown object until it is tracked), unless it is the target.
            if (entry.Kind == VesselKind.SpaceObject && entry.SpaceObject is not { IsTracked: true } && !isTarget)
                continue;
            var debris = VesselTypes.Effective(entry.Kind, entry.Vessel.Name, entry.TypeName) == VesselTypes.Debris;
            var name = debris && !isTarget ? "" : string.IsNullOrEmpty(entry.Vessel.Name) ? Txt.Get("#PERI_map_vessel_n", i.ToString()) : entry.Vessel.Name!;
            if (!isTarget && !Ui.VesselTypeFilterStore.Filter.Shows(entry.Kind, entry.Vessel.Name, entry.TypeName))
                continue; // plan 1426: a kind the game's type filter hides (flags included) is not marked, unless it is the target
            if (FarVesselHidden(world, i, isTarget))
                continue; // plan 1565
            var near = isTarget || VesselNameShown(world, i);
            _markers.Place(OtherVesselKey(i), MapPosition(inertial - _origin), _camera, isTarget ? UiTheme.MapTarget : UiTheme.MapOtherVessel, near ? name : "",
                dot: true, pill: false, dotPixels: isTarget ? UiTheme.MapDotSize * 1.4f : null);
            _markers.SetTooltip(OtherVesselKey(i), near ? "" : name);
        }

        // Plan 435: the planned path's closest approach when there is a node, none for a body target the path meets, and a body's distance is to its surface.
        var approaches = _session.MapTargetApproaches;
        for (var n = 0; n < approaches.Count; n++)
        {
            var a = approaches[n];
            if (!world.BodyPositions.TryGetValue(a.ReferenceBodyId, out var centre))
                continue;
            var label = "CA " + FlightToolText.Distance(a.LabelDistanceMetres) + "  " + FlightToolText.Countdown(a.UniversalTime - world.UniversalTime);
            _markers.Place(ApproachKey(n, true), MapPosition(centre + a.VesselPosition - _origin), _camera, UiTheme.MapClosestApproach, label, dot: true, pill: true);
            _markers.Place(ApproachKey(n, false), MapPosition(centre + a.TargetPosition - _origin), _camera, UiTheme.MapClosestApproach, "", dot: true, pill: false);
        }
    }
}
