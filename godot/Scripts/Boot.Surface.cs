// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Geometry;
using GVec = Periapsis.Data.Geometry.Vec3d;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The placed surface objects in the flight (plan 346): the island airfield, the anomalies, the second space centre, the mobile pads. Built for a body
/// while the camera is near it, freed a few seconds after it leaves; each body's collision world is handed to the session while it exists. The launch sites among
/// them resolve their spawn here, from the same frames the objects are drawn with.
/// </summary>
public partial class Boot
{
    private SurfaceObjectSource? _surfaceSource;
    private readonly Dictionary<int, SurfaceObjectNodes> _surfaceNodes = new();
    private readonly Dictionary<int, ulong> _surfaceUnwantedSinceMs = new();
    private readonly Dictionary<SpawnSite, (Vec3 Surface, Vec3? Nose)?> _surfaceSpawns = new();

    /// <summary>Metres of altitude within which a body's surface objects are built (or 1.17 radii, the terrain's rule, when that is nearer): a tracking-station-distance view does not need them.</summary>
    public const double SurfaceObjectRangeMetres = 40_000.0;

    /// <summary>The <c>-site</c> arguments that start a run at a surface-object launch site (plan 346): <c>island</c> and the pads by their object names, lower case.</summary>
    public static readonly IReadOnlyDictionary<string, SpawnSite> SurfaceSiteArgs = new Dictionary<string, SpawnSite>(StringComparer.Ordinal)
    {
        ["island"] = SpawnSite.IslandRunway, ["secondary"] = SpawnSite.SecondaryPad, ["cove"] = SpawnSite.CovePad,
        ["glacierlake"] = SpawnSite.GlacierLakePad, ["mahimahi"] = SpawnSite.MahiMahiPad, ["crater"] = SpawnSite.CraterPad,
    };

    private static SpawnSite? SurfaceSiteArg(string site) => SurfaceSiteArgs.TryGetValue(site, out var s) ? s : null;

    private readonly HashSet<int> _surfaceForced = new();

    /// <summary>Asks for a body's surface objects whatever the camera does (the harness visits bodies the camera is far from).</summary>
    public void ForceSurfaceObjects(int bodyId) => _surfaceForced.Add(bodyId);

    /// <summary>The surface objects built for each body (the harness reads them).</summary>
    public IReadOnlyDictionary<int, SurfaceObjectNodes> SurfaceNodes => _surfaceNodes;

    /// <summary>The install's surface objects, or null when it has none.</summary>
    public SurfaceObjectSource? SurfaceSource => _surfaceSource;

    /// <summary>The body whose surface objects the craft's launch site belongs to (the pad's body), or null for the space centre's own pad and runway.</summary>
    private int? SurfaceLaunchBody() =>
        _session is { } s && Enum.TryParse<SpawnSite>(s.PrimaryLaunchSite, true, out var site) && site.IsSurfaceObjectSite() ? s.PadBodyId : null;

    /// <summary>Asks for objects when the camera is near a body (or a craft is launching at one's site), steps the build and attaches the finished worlds.</summary>
    private void UpdateSurfaceObjects(RenderFrameSnapshot frame)
    {
        if (_surfaceSource is null || _bodies is null || _session is null || _camera is null)
            return;
        var launchBody = SurfaceLaunchBody();
        foreach (var body in frame.Bodies)
        {
            if (body.RadiusMetres <= 0 || _bodies.NodeFor(body.Id) is not { } bodyRoot)
                continue;
            var distance = (_camera.GlobalPosition - bodyRoot.GlobalPosition).Length();
            var radius = (double)body.RadiusMetres;
            // Plan 1669: also from the moment the body's terrain is being built ahead of a descent (the owner's spike at 40 km at 10x warp was this build's frames landing on the way down).
            var wanted = launchBody == body.Id || _surfaceForced.Contains(body.Id) || distance < Math.Min(radius * TerrainDisplayRule.DefaultDistanceMultiplier, radius + SurfaceObjectRangeMetres)
                || _bodies.TerrainUnderway(body.Id);
            _surfaceNodes.TryGetValue(body.Id, out var nodes);
            if (wanted)
            {
                _surfaceUnwantedSinceMs.Remove(body.Id);
                if (nodes is null)
                {
                    if (SurfaceObjectNodes.Wanted(_surfaceSource, body.Id).Count == 0)
                        continue;
                    using var createScope = PerfLog.Begin("site.surface-create");
                    nodes = new SurfaceObjectNodes(bodyRoot, body.Id, radius, _surfaceSource, _boot?.ElevationCatalog?.Sampler, msg => GD.Print(msg));
                    _surfaceNodes[body.Id] = nodes;
                }
                using (PerfLog.Begin("site.surface-step"))
                    nodes.Step();
                if (nodes.Done && !nodes.CollisionAttached)
                {
                    using var attachScope = PerfLog.Begin("site.surface-attach-collision");
                    nodes.CollisionAttached = true;
                    foreach (var world in nodes.Worlds.Values)
                        _session.AttachSurfaceCollision(body.Id, world);
                }
            }
            else if (nodes is not null)
            {
                var now = Time.GetTicksMsec();
                if (!_surfaceUnwantedSinceMs.TryGetValue(body.Id, out var since))
                    _surfaceUnwantedSinceMs[body.Id] = since = now;
                if (now - since >= BodyNodes.FreeTerrainAfterMs)
                {
                    foreach (var world in nodes.Worlds.Values)
                        _session.DetachSurfaceCollision(world);
                    nodes.Free();
                    _surfaceNodes.Remove(body.Id);
                    _surfaceUnwantedSinceMs.Remove(body.Id);
                    GD.Print($"[Periapsis.Godot] surface objects of body {body.Id} freed");
                }
            }
        }
    }

    /// <summary>
    /// The spawn of a launch site that is a placed surface object: the marker's place in the object's frame, standing on the natural ground. A runway lies level
    /// with its nose along the strip (the marker's own x axis, the way the site's definition says); a pad spawns upright, the same place the marker is. Null when the install has no such object.
    /// </summary>
    private (Vec3 Surface, Vec3? Nose)? ResolveSurfaceSite(SpawnSite site)
    {
        if (_surfaceSpawns.TryGetValue(site, out var cached))
            return cached;
        (Vec3, Vec3?)? resolved = null;
        try
        {
            resolved = ResolveSurfaceSiteUncached(site);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Periapsis.Godot] launch site {site} could not be resolved ({ex.GetType().Name}: {ex.Message})");
        }
        _surfaceSpawns[site] = resolved;
        return resolved;
    }

    private (Vec3 Surface, Vec3? Nose)? ResolveSurfaceSiteUncached(SpawnSite site)
    {
        if (_surfaceSource is null || _session is null || SurfaceSites.Find(site) is not { } definition)
            return null;
        var body = _session.World.Bodies.FirstOrDefault(b => b.Id == _session.PadBodyId);
        if (body.EquatorialRadius is not > 0)
            return null;
        var record = _surfaceSource.Records.FirstOrDefault(r => r.Name == definition.ObjectName && r.BodyId == body.Id);
        if (record is null)
            return null;
        var frame = SurfaceSites.FrameOf(record, body.EquatorialRadius.Value, _boot?.ElevationCatalog?.Sampler);
        var result = _surfaceSource.Extract(record);
        if (frame is null || result.RootNode is null || SurfaceObjectSource.FindMarker(result.RootNode, definition.MarkerName) is not { } marker)
            return null;

        var local = (marker.Position.X * record.LocalScale.X, marker.Position.Y * record.LocalScale.Y, marker.Position.Z * record.LocalScale.Z);
        var at = frame.LocalToBodyFixed(local);
        var position = new Vec3(at.X, at.Y, at.Z);
        if (!definition.IsRunway)
            return (position, null);

        // The strip runs along the marker's x axis (docs/17 §13.5); the nose points the way the site's definition says (the longer run).
        var along = frame.LocalDirectionToBodyFixed(marker.AxisX) * definition.NoseAlongMarkerX;
        var up = position.Normalized;
        var nose = new Vec3(along.X, along.Y, along.Z);
        nose = (nose - up * Vec3.Dot(nose, up)).Normalized;
        // A half metre of settling gap above the marker (the strip's surface is at the marker's height to within 0.3 m).
        return (up * (position.Magnitude + DemoFreePlaySession.RunwaySpawnClearanceMetres), nose);
    }

    /// <summary>
    /// Plan 484: the launch sites the tracking station marks, the same list and names the craft picker offers (the space centre's pad and runway, then <see cref="SurfaceSites.LaunchSites"/>), each at the place of its
    /// placed object on the home body. A site the install does not have is left out. Cheap: it reads the object records, not the models.
    /// </summary>
    public IReadOnlyList<LaunchSiteMarker> BuildStationLaunchSites()
    {
        if (_session is null)
            return Array.Empty<LaunchSiteMarker>();
        var bodies = _session.World.Bodies;
        var home = bodies.FirstOrDefault(b => b.Id == _session.PadBodyId);
        if (home.EquatorialRadius is not > 0)
            return Array.Empty<LaunchSiteMarker>();
        Vec3? runway = DemoFreePlaySession.TryResolveRunwaySpawn(bodies, home.Id, _session.ElevationSampler, out var runwaySpawn, out _) ? runwaySpawn : null;
        var others = new List<(SurfaceLaunchSite, Vec3?)>();
        foreach (var site in SurfaceSites.LaunchSites)
        {
            Vec3? place = null;
            var record = _surfaceSource?.Records.FirstOrDefault(r => r.Name == site.ObjectName && r.BodyId == home.Id);
            if (record is not null && SurfaceSites.FrameOf(record, home.EquatorialRadius.Value, _boot?.ElevationCatalog?.Sampler) is { } frame)
                place = new Vec3(frame.AnchorBodyFixed.X, frame.AnchorBodyFixed.Y, frame.AnchorBodyFixed.Z);
            others.Add((site, place));
        }
        return LaunchSiteMarkers.Build(home.Id, _session.PadBodyFixedPosition, runway, others);
    }

    /// <summary>
    /// The sites the debug window can go to (plan 346): every placed object that is drawn, on every body, as a spot 45 m beside it on the ground (a launch site, at its spawn marker).
    /// </summary>
    private IReadOnlyList<(string Label, int BodyId, double Latitude, double Longitude)> DebugSites()
    {
        var list = new List<(string, int, double, double)>();
        if (_surfaceSource is null || _session is null)
            return list;
        foreach (var body in _session.World.Bodies)
        {
            if (body.EquatorialRadius is not > 0)
                continue;
            foreach (var record in SurfaceObjectNodes.Wanted(_surfaceSource, body.Id))
            {
                var frame = SurfaceSites.FrameOf(record, body.EquatorialRadius.Value, _boot?.ElevationCatalog?.Sampler);
                if (frame is null)
                    continue;
                (double X, double Y, double Z) local = (0, 0, -45);
                var launch = SurfaceSites.LaunchSites.FirstOrDefault(s => s.ObjectName == record.Name);
                if (launch is not null && ResolveSurfaceSite(launch.Site) is { } place)
                {
                    var p = frame.BodyFixedToLocal(new GVec(place.Surface.X, place.Surface.Y, place.Surface.Z));
                    local = (p.X, p.Y, p.Z);
                }
                var at = frame.LocalToBodyFixed(local);
                var r = at.Length;
                var label = (launch?.Label ?? record.Name) + " (" + DemoFreePlaySession.DebugBodyName(body) + ")";
                list.Add((label, body.Id, Math.Asin(at.Z / r) * 180.0 / Math.PI, Math.Atan2(at.Y, at.X) * 180.0 / Math.PI));
            }
        }
        return list;
    }

    /// <summary>
    /// The harness's use of the debug window's "Go to site" (plan 346): opens the window, picks the entry whose label contains <paramref name="labelPart"/>, presses the button, and reports whether the craft is
    /// landed and how far it is from the spot the entry names.
    /// </summary>
    private (bool Ok, string Message, bool Landed, double DistanceMetres) GoToSiteForHarness(string labelPart)
    {
        if (_session is null)
            return (false, "no session", false, double.NaN);
        OpenDebug();
        var window = _debugWindow;
        if (window?.SiteChoice is not { } choice)
            return (false, "the debug window lists no sites", false, double.NaN);
        var index = -1;
        for (var i = 0; i < choice.ItemCount; i++)
        {
            if (choice.GetItemText(i).Contains(labelPart, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }
        if (index < 0)
            return (false, $"no site named '{labelPart}'", false, double.NaN);
        var sites = DebugSites();
        var site = sites[index];
        window.GoToSite(index);
        var message = window.Status;
        _lastHarnessFrame = _session.CaptureFrame();
        var landed = _session.IsLanded;
        var distance = double.NaN;
        if (_session.TryPrimaryPhys(out var phys, out var body) && body.Id == site.BodyId)
        {
            var bodyFixed = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(_session.UniversalTime));
            var spot = Periapsis.Sim.Frames.BodyFixedFrame.ToCartesian(site.Latitude * Math.PI / 180.0, site.Longitude * Math.PI / 180.0, body.EquatorialRadius ?? 1.0);
            var a = bodyFixed.Normalized;
            var b = spot.Normalized;
            distance = Math.Acos(Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)) * (body.EquatorialRadius ?? 1.0);
        }
        CloseDebug();
        return (true, message, landed, distance);
    }
}
