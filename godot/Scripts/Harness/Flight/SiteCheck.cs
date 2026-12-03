// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The harness <c>site</c> scenario's measurements (plan 262 block 5), taken after the scenario's sim time once the facilities are
/// built and the camera has been placed for the shot:
/// <list type="number">
/// <item><b>Deck gap.</b> The point that must stand on the facility under it, against that facility's drawn surface: a ray straight
/// down through the drawn triangles to the first one. On the pad the point is the sim's own rest point (the vessel root less
/// <c>PadRestClearanceMetres</c>); the rendered engine bells hang below it through the deck's grate, so the lowest vertex is reported
/// separately. On the runway the wheels are the lowest geometry, so the point is the lowest vertex. Positive: the point is above
/// the surface.</item>
/// <item><b>Runway threshold.</b> The runway facility's <c>End09</c> spawn marker object as drawn (its world position turned back
/// into body-fixed numbers) against <see cref="DemoFreePlaySession.ResolveRunwayBodyFixedPosition"/>, which is computed from body
/// data and knows nothing of the model. Differences are given along local east, north and up. The vertical one contains the
/// plane/sphere curvature of the flat site (about 2.5 m at the threshold) and the sim's 0.5 m spawn clearance, so only east and
/// north are held to a tolerance.</item>
/// <item><b>Runway heading.</b> The direction from the drawn <c>End09</c> to <c>End27</c> markers, as a compass heading from the
/// local east and north at the threshold (taken from the pole and the radial here, not from the site frame), against 090°.</item>
/// </list>
/// Then one screenshot (<c>site-pad.png</c> or <c>site-runway.png</c>) from a camera placed for it.
/// </summary>
public sealed class SiteCheck
{
    /// <summary>Held tolerances: deck gap, threshold east/north, heading.</summary>
    public const double DeckGapToleranceMetres = 0.1;

    /// <summary>How close the pad contact must be to <c>DemoFreePlaySession.PadMarkerAboveDeckMetres</c> over the deck (plan 294).</summary>
    public const double PadDeckExpectationToleranceMetres = 0.005;
    public const double ThresholdToleranceMetres = 5.0;
    /// <summary>Plan 320: how far under the deck's edge vertex the base top may sit for the ray cast down from the edge.</summary>
    public const double PadBaseToleranceMetres = 0.5;
    public const double HeadingToleranceDegrees = 0.5;

    /// <summary>Plan 286: the ground plane's up (the camera's up) against the site's up, degrees. The runway is 2.4 km from the pad on a 600 km sphere (0.23 deg of curvature), so 1 deg is far inside.</summary>
    public const double GroundUpToleranceDegrees = 1.0;

    private const int SettleFrames = 20;
    private const double BuildTimeoutMs = 240_000;

    private enum Phase { WaitBuild, Settle, Shot, Done }

    private readonly SpaceCentreNodes _site;
    private readonly VesselNodes _vessel;
    private readonly Node3D _bodyNode;
    private readonly OrbitCamera _camera;
    private readonly DemoFreePlaySession _session;
    private readonly BodyRecord _body;
    private readonly Periapsis.Data.Scene.BodyElevationSampler? _sampler;
    private readonly string _siteName;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly double _startMs = Time.GetTicksMsec();

    private Phase _phase = Phase.WaitBuild;
    private int _frames;
    private string? _error;
    private Dictionary<string, object?>? _report;
    private bool _failed;
    private readonly Func<Vector3>? _groundUp;

    public SiteCheck(
        SpaceCentreNodes site, VesselNodes vessel, Node3D bodyNode, OrbitCamera camera, DemoFreePlaySession session, BodyRecord body,
        Periapsis.Data.Scene.BodyElevationSampler? sampler, string siteName, string outDir, Action<string> saveShot, Action<string> log, Func<Vector3>? groundUp = null)
    {
        _groundUp = groundUp;
        _site = site;
        _vessel = vessel;
        _bodyNode = bodyNode;
        _camera = camera;
        _session = session;
        _body = body;
        _sampler = sampler;
        _siteName = siteName;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
    }

    public bool Done => _phase == Phase.Done;
    public bool Failed => _failed || _error is not null;

    /// <summary>The scenario's JSON object (null until the measurements are taken).</summary>
    public object? Report() => _error is not null ? new { error = _error } : _report;

    /// <summary>One frame, after the nodes were posed.</summary>
    public void Tick()
    {
        _frames++;
        switch (_phase)
        {
            case Phase.WaitBuild:
                if (_site.Done)
                {
                    PlaceCamera();
                    _frames = 0;
                    _phase = Phase.Settle;
                }
                else if (Time.GetTicksMsec() - _startMs > BuildTimeoutMs)
                {
                    _error = $"the space centre did not finish building ({_site.FacilitiesBuilt} of {_site.FacilityCount})";
                    _phase = Phase.Done;
                }
                break;
            case Phase.Settle:
                if (_frames >= SettleFrames)
                {
                    Measure();
                    _phase = Phase.Shot;
                }
                break;
            case Phase.Shot:
                _saveShot(System.IO.Path.Combine(_outDir, $"site-{_siteName}.png"));
                _phase = Phase.Done;
                break;
        }
    }

    /// <summary>
    /// World up at the site. The site node's children live in the import space F·p = M·S·p, so the Unity +Y axis is F·(0, 1, 0) =
    /// (0, 0, −1) there, not the node's own Y.
    /// </summary>
    private Vector3 SiteUp() => (_site.SiteRoot.GlobalBasis * new Vector3(0, 0, -1)).Normalized();

    /// <summary>Camera for the shot: the pad with the assembly building behind it, or the runway from behind the plane.</summary>
    private void PlaceCamera()
    {
        var up = SiteUp();
        // East is the Unity +X axis, which is F·(1, 0, 0) = (−1, 0, 0) in the site node's children space.
        var east = (_site.SiteRoot.GlobalBasis * new Vector3(-1, 0, 0)).Normalized();
        var vessel = _vessel.Root.GlobalPosition;
        if (_siteName == "runway")
        {
            // Behind the plane (west of it), looking east along the strip.
            var position = vessel - east * 45.0 + up * 9.0;
            _camera.SetFreeView(position, vessel + east * 120.0 + up * 3.0, up);
        }
        else
        {
            // East of the pad, looking west past the craft to the assembly building.
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "crawler")
            {
                // Plan 320: from the crawlerway side (west), high, looking at the deck over the ramp: the owner's view.
                _camera.SetFreeView(vessel - east * 62.0 + up * 34.0, vessel - up * 4.0, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "bell")
            {
                // Plan 329: low and close beside the engine bells, level with the deck, to see whether they stand on it.
                var contact = vessel - up * _session.PadRestClearanceMetres;
                _camera.SetFreeView(contact + east * 9.0 + up * 1.2, contact + up * 1.5, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "clamp")
            {
                // Plan 410: beside the launch clamp towers, mid-height, to see the lattice sections.
                var contact = vessel - up * _session.PadRestClearanceMetres;
                _camera.SetFreeView(contact + east * 16.0 + up * 9.0, contact + up * 8.0, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "cable")
            {
                // Plan 1765: beside the pad's craft and a second one 4 m east of it (the KAS cable between them), low and level with the link.
                var mid = vessel + east * 2.0;
                var side = up.Cross(east).Normalized();
                _camera.SetFreeView(mid + side * 9.0 + up * 3.5, mid + up * 1.0, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "1")
            {
                // Plan 287: close and high over the deck, the pad's own geometry filling the frame.
                _camera.SetFreeView(vessel + east * 55.0 + up * 30.0, vessel - up * 8.0, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "tank")
            {
                // Plan 1778: close beside the craft on the pad, level with its middle, so a tank's diameter reads in the picture.
                var contact = vessel - up * _session.PadRestClearanceMetres;
                _camera.SetFreeView(contact + east * 3.2 + up * 1.4, contact + up * 1.0, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "tank-high")
            {
                // Plan 1780: the same, from slightly above, so the tank's top end is seen.
                var contact = vessel - up * _session.PadRestClearanceMetres;
                _camera.SetFreeView(contact + east * 3.0 + up * 3.4, contact + up * 1.2, up);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SITE_CLOSE") == "tank-top")
            {
                // Plan 1780: straight down on the tank's top end.
                var contact = vessel - up * _session.PadRestClearanceMetres;
                _camera.SetFreeView(contact + east * 0.6 + up * 4.0, contact + up * 1.2, up);
                return;
            }
            var position = vessel + east * 140.0 + up * 22.0;
            _camera.SetFreeView(position, vessel - east * 400.0 + up * 25.0, up);
        }
    }

    private void Measure()
    {
        try
        {
            _report = new Dictionary<string, object?>
            {
                ["site"] = _siteName,
                ["facilitiesBuilt"] = _site.FacilitiesBuilt,
                ["facilityCount"] = _site.FacilityCount,
                ["deck"] = MeasureDeck(),
                ["runway"] = MeasureRunway(),
                ["padBase"] = _siteName == "runway" ? null : MeasurePadBase(),
                ["groundUp"] = MeasureGroundUp(),
                ["colliders"] = MeasureSiteColliders(),
            };
        }
        catch (Exception ex)
        {
            _error = $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>
    /// Plan 286: <see cref="PadGround.UpNormal"/> (what the camera's up and the harness shots take) against the site's up. It was 166 degrees off on the runway: the plane was
    /// calibrated from the first frame of a craft whose first frames stood a whole spin angle from the place the first step put it.
    /// </summary>
    private object MeasureGroundUp()
    {
        if (_groundUp is null)
            return new { measured = false };
        Vector3 ground = _groundUp().Normalized();
        var site = SiteUp();
        var degrees = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(ground.Dot(site), -1f, 1f)));
        var ok = degrees <= GroundUpToleranceDegrees;
        _failed |= !ok;
        _log($"[Periapsis.Godot] ground up against site up ({_siteName}): {degrees:F3} deg (limit {GroundUpToleranceDegrees} deg) {(ok ? "ok" : "FAILED")}");
        return new { measured = true, degrees = Math.Round(degrees, 4), toleranceDegrees = GroundUpToleranceDegrees, pass = ok };
    }

    /// <summary>
    /// Plan 734: every drawn object that has a mesh collider of its own against that collider. Up to <see cref="ColliderSamples"/> triangle centres of the drawn mesh are taken to body-fixed numbers and the
    /// nearest point of the collision world's shape of the same name is asked for; a collider that is where the mesh is is within <see cref="ColliderToleranceMetres"/> of all of them. Reports the worst
    /// objects and the whole count.
    /// </summary>
    public static (object Report, bool BridgesWithin) MeasureColliders(SpaceCentreNodes site, Action<string> log)
    {
        const double maxSearch = 400.0;
        var world = site.CollisionWorld;
        var bodyNode = site.SiteRoot.GetParent<Node3D>();
        Vec3 ToBodyFixed(Vector3 w)
        {
            var local = bodyNode.ToLocal(w);
            return new Vec3(local.X, -local.Z, local.Y);
        }
        var shapeNames = new HashSet<string>();
        foreach (var shape in world.Shapes)
        {
            if (shape.Kind == Periapsis.Sim.Collision.CollisionShapeKind.Mesh)
                shapeNames.Add(shape.Name);
        }
        var rows = new List<(string Facility, string Object, int Samples, int Matched, double Worst, double Mean)>();
        foreach (var facilityName in site.BuiltFacilityNames)
        {
            if (site.Facility(facilityName) is not { } holder)
                continue;
            foreach (var node in AllNodes(holder))
            {
                if (!shapeNames.Contains("col_" + node.Name))
                    continue;
                if (node.GetChildren().OfType<MeshInstance3D>().FirstOrDefault(m => m.Mesh is not null) is not { } instance)
                    continue;
                var faces = instance.Mesh.GetFaces();
                var triangles = faces.Length / 3;
                if (triangles == 0)
                    continue;
                var stride = Math.Max(1, triangles / ColliderSamples);
                var toWorld = instance.GlobalTransform;
                var samples = 0;
                var matched = 0;
                double worst = 0, sum = 0;
                for (var t = 0; t < triangles; t += stride)
                {
                    var centre = (faces[t * 3] + faces[t * 3 + 1] + faces[t * 3 + 2]) / 3f;
                    var p = ToBodyFixed(toWorld * centre);
                    samples++;
                    // The nearest point of any collider: the drawn triangle's centre is on the surface of its own collider when the collider is where the mesh is.
                    var nearest = world.TryClosestPoint(p, maxSearch, out var hit) ? hit.Distance : maxSearch;
                    worst = Math.Max(worst, nearest);
                    sum += nearest;
                    if (nearest <= ColliderToleranceMetres)
                        matched++;
                }
                rows.Add((facilityName, node.Name, samples, matched, worst, sum / samples));
            }
        }
        var bad = rows.Where(r => r.Matched < r.Samples).OrderByDescending(r => r.Worst).ToList();
        foreach (var r in bad.Take(12))
            log($"[Periapsis.Godot] collider far from its mesh: {r.Facility}/{r.Object}: {r.Matched} of {r.Samples} drawn triangles within {ColliderToleranceMetres} m of its collider, worst {r.Worst:F2} m");
        log($"[Periapsis.Godot] colliders against drawn meshes: {rows.Count} objects, {bad.Count} with a triangle farther than {ColliderToleranceMetres} m from the collider of its name");
        var bridges = rows.Where(r => r.Object.Contains("ridg", StringComparison.OrdinalIgnoreCase)).Select(r => new { r.Facility, r.Object, r.Samples, r.Matched, worst = Math.Round(r.Worst, 3) }).ToList();
        var within = bridges.Count > 0 && bridges.All(b => b.Matched == b.Samples);
        return (new
        {
            objects = rows.Count,
            toleranceMetres = ColliderToleranceMetres,
            objectsWithMisplacedTriangles = bad.Count,
            worst = bad.Take(12).Select(r => new { r.Facility, r.Object, r.Samples, r.Matched, worst = Math.Round(r.Worst, 3), mean = Math.Round(r.Mean, 3) }).ToList(),
            bridges,
            bridgesWithinTolerance = within,
        }, within);
    }

    /// <summary>Plan 734: triangle centres sampled per drawn mesh, and how close the collider must be to each.</summary>
    public const int ColliderSamples = 120;

    private object MeasureSiteColliders()
    {
        var (report, bridgesWithin) = MeasureColliders(_site, _log);
        // The walkway bridges of the buildings built at this level are drawn where they collide (plan 734).
        _failed |= !bridgesWithin;
        return report;
    }
    public const double ColliderToleranceMetres = 0.05;

    private static IEnumerable<Node3D> AllNodes(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Node3D n)
            {
                yield return n;
                foreach (var deeper in AllNodes(n))
                    yield return deeper;
            }
        }
    }

    private object MeasureDeck()
    {
        var up = SiteUp();
        var lowest = Vector3.Zero;
        var lowestHeight = double.PositiveInfinity;
        MeshInstance3D? lowestInstance = null;
        // Plan 329: the lowest vertex of anything that is not a launch clamp (the clamps' trusses are stretched to the deck; the engines are what must not sink).
        var lowestFree = Vector3.Zero;
        var lowestFreeHeight = double.PositiveInfinity;
        MeshInstance3D? lowestFreeInstance = null;
        foreach (var instance in AllMeshes(_vessel.Root))
        {
            var toWorld = instance.GlobalTransform;
            var isClamp = PartOf(instance)?.StartsWith("launchClamp", StringComparison.OrdinalIgnoreCase) == true;
            foreach (var v in instance.Mesh.GetFaces())
            {
                var w = toWorld * v;
                var h = w.Dot(up);
                if (!isClamp && h < lowestFreeHeight)
                {
                    lowestFreeHeight = h;
                    lowestFree = w;
                    lowestFreeInstance = instance;
                }
                if (h < lowestHeight)
                {
                    lowestHeight = h;
                    lowest = w;
                    lowestInstance = instance;
                }
            }
        }

        var lowestPart = lowestInstance is null ? null : PartOf(lowestInstance);
        var facility = _siteName == "runway" ? "Runway" : "LaunchPad";
        var root = _vessel.Root.GlobalPosition;
        var onPad = _siteName != "runway";

        // The point that must stand on the surface. On the pad it is the sim's own contact point, the vessel root less the
        // clearance the sim rests a landed craft by (PadRestClearanceMetres: the lowest part box, launch clamps left out). The
        // rendered engine bells hang below it, through the deck's grate, so the lowest vertex is not the contact there. On the
        // runway the wheels are the lowest geometry, so the lowest vertex is.
        var contact = onPad ? root - up * _session.PadRestClearanceMetres : lowest;
        var origin = contact + up * 3.0;
        var hit = _site.TryRayCast(origin, -up, out var hitWorld, out var mesh, facility);
        double? gap = hit ? (contact - hitWorld).Dot(up) : null;
        // The pad's contact stands where the install's spawn marker puts it, PadMarkerAboveDeckMetres over the drawn deck plate
        // (plan 294); the runway's lowest vertex is held to the surface itself.
        var expectedGap = onPad ? DemoFreePlaySession.PadMarkerAboveDeckMetres : 0.0;
        var tolerance = onPad ? PadDeckExpectationToleranceMetres : DeckGapToleranceMetres;
        var within = gap is { } g && Math.Abs(g - expectedGap) < tolerance;
        _failed |= !within;

        // The lowest rendered vertex against the same deck: negative when geometry hangs below it.
        double? vertexAboveDeck = hit ? (lowest - hitWorld).Dot(up) : null;
        // Plan 329: the lowest non-clamp vertex against the deck surface directly under it.
        double? freeAboveDeck = null;
        string? freeDeckObject = null;
        if (lowestFreeInstance is not null && _site.TryRayCast(lowestFree + up * 6.0, -up, out var freeHit, out var freeMesh, facility))
        {
            freeAboveDeck = (lowestFree - freeHit).Dot(up);
            freeDeckObject = freeMesh?.GetParent()?.Name.ToString();
        }
        _log($"[Periapsis.Godot] deck gap ({facility}): contact ({(onPad ? "sim rest point" : "lowest vertex")}) above deck "
            + $"{(gap is { } gv ? gv.ToString("F4") : "no deck")} m (expected {expectedGap:F4} m, within {tolerance} m), deck on '{mesh?.GetParent()?.Name}'; "
            + $"lowest rendered vertex above deck {(vertexAboveDeck is { } va ? va.ToString("F3") : "n/a")} m (part {lowestPart})");
        return new
        {
            facility,
            contactKind = onPad ? "sim rest point (root less PadRestClearanceMetres)" : "lowest rendered vertex",
            gapMetres = gap is { } gm ? Math.Round(gm, 4) : (double?)null,
            expectedGapMetres = expectedGap,
            toleranceMetres = tolerance,
            within,
            deckObject = mesh?.GetParent()?.Name.ToString(),
            lowestVertexPart = lowestPart,
            lowestVertexAboveDeckMetres = vertexAboveDeck is { } vm ? Math.Round(vm, 4) : (double?)null,
            simRootRadiusMinusPadRestRadius = _session.TryGetPrimaryRelativeState(out var rs, out _) ? Math.Round(rs.Position.Magnitude - _session.PadRestBodyFixedPosition.Magnitude, 4) : (double?)null,
            standingOnPadDeck = _session.StandingOnPadDeck,
            lowestNonClampPart = lowestFreeInstance is null ? null : PartOf(lowestFreeInstance),
            lowestNonClampAboveDeckMetres = freeAboveDeck is { } fm ? Math.Round(fm, 4) : (double?)null,
            lowestNonClampDeckObject = freeDeckObject,
            vesselLowestPointMetresFromRoot = Math.Round(_vessel.LowestPointMetres, 4),
            simRestClearanceMetres = Math.Round(_session.PadRestClearanceMetres, 4),
        };
    }

    /// <summary>
    /// Plan 320: the pad's base. The deck plate's edge is the extreme top vertices of the drawn <c>obj_pad</c> mesh along the site's east and north axes; a ray cast down from just
    /// inside each must hit the base top within <see cref="PadBaseToleranceMetres"/> of that vertex (before the fix the whole base was cut away and the ray fell to the
    /// ground, or hit nothing under the deck plate). No surface of the base meshes may be alpha-cut: the geometry was always drawn, and the base was cut away by the draw mode (a cutout rule read off a stray <c>_Cutoff</c> value), so the
    /// ray cast alone passes with or without the fix.
    /// </summary>
    private object MeasurePadBase()
    {
        var up = SiteUp();
        var east = (_site.SiteRoot.GlobalBasis * new Vector3(-1, 0, 0)).Normalized();
        var north = up.Cross(east).Normalized();
        var pad = _site.Facility("LaunchPad");
        var holder = pad is null ? null : Find(pad, "obj_pad");
        var instance = holder?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
        if (instance?.Mesh is null)
        {
            _failed = true;
            return new { error = "no drawn obj_pad mesh in the launch pad" };
        }

        var world = new List<Vector3>();
        var toWorld = instance.GlobalTransform;
        foreach (var v in instance.Mesh.GetFaces())
            world.Add(toWorld * v);
        var top = world.Max(w => w.Dot(up));
        var bottom = world.Min(w => w.Dot(up));
        var topVertices = world.Where(w => w.Dot(up) > top - 0.05).ToList();
        var centre = topVertices.Aggregate(Vector3.Zero, (a, w) => a + w) / topVertices.Count;
        var edges = new (string Name, Vector3 Dir, Vector3 Vertex)[]
        {
            ("east", east, topVertices.OrderByDescending(w => w.Dot(east)).First()),
            ("west", -east, topVertices.OrderBy(w => w.Dot(east)).First()),
            ("north", north, topVertices.OrderByDescending(w => w.Dot(north)).First()),
            ("south", -north, topVertices.OrderBy(w => w.Dot(north)).First()),
        };

        var results = new List<object>();
        var allOk = true;
        foreach (var (name, dir, vertex) in edges)
        {
            var inside = vertex + (centre - vertex).Normalized() * 0.5f;
            var hit = _site.TryRayCast(inside + up * 3.0f, -up, out var hitWorld, out var hitMesh, "LaunchPad");
            double? drop = hit ? (vertex - hitWorld).Dot(up) : null;
            var ok = drop is { } d && Math.Abs(d) <= PadBaseToleranceMetres;
            allOk &= ok;
            results.Add(new
            {
                edge = name,
                edgeVertexAboveBaseTopMetres = drop is { } dv ? Math.Round(dv, 4) : (double?)null,
                hitObject = hitMesh?.GetParent()?.Name.ToString(),
                pass = ok,
            });
        }

        // The geometry was always there: what cut the base away was the draw mode. No surface of the pad's own meshes may be alpha-cut.
        var cutSurfaces = new List<string>();
        foreach (var name in new[] { "obj_pad", "launchpad_shoulders", "launchpad_ramps" })
        {
            var node = Find(pad!, name);
            if (node?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault() is not { Mesh: { } mesh })
                continue;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                if (mesh.SurfaceGetMaterial(i) is BaseMaterial3D { Transparency: not BaseMaterial3D.TransparencyEnum.Disabled })
                    cutSurfaces.Add($"{name}[{i}]");
        }
        allOk &= cutSurfaces.Count == 0;
        _failed |= !allOk;
        _log($"[Periapsis.Godot] pad base: alpha-cut surfaces [{string.Join(", ", cutSurfaces)}]; pad base: deck top to base bottom {top - bottom:F3} m; edge vertex above the base top: "
            + string.Join(", ", edges.Zip(results, (e, r) => $"{e.Name} {r.GetType().GetProperty("edgeVertexAboveBaseTopMetres")!.GetValue(r)}"))
            + $" (limit {PadBaseToleranceMetres} m) {(allOk ? "ok" : "FAILED")}");
        return new { deckTopToBaseBottomMetres = Math.Round(top - bottom, 3), toleranceMetres = PadBaseToleranceMetres, edges = results, alphaCutSurfaces = cutSurfaces, pass = allOk };
    }

    private object MeasureRunway()
    {
        var runway = _site.Facility("Runway");
        var end09 = runway is null ? null : Find(runway, "End09");
        var end27 = runway is null ? null : Find(runway, "End27");
        var spawn09 = end09 is null ? null : Find(end09, "SpawnPoint");
        var spawn27 = end27 is null ? null : Find(end27, "SpawnPoint");
        if (spawn09 is null || spawn27 is null)
        {
            _failed = true;
            return new { error = "no End09/End27 spawn markers in the drawn runway" };
        }

        var threshold = ToBodyFixed(spawn09.GlobalPosition);
        var farEnd = ToBodyFixed(spawn27.GlobalPosition);

        // Local east, north and up at the threshold, from the pole and the radial (not from the site frame).
        var upDir = threshold.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, upDir).Normalized;
        var north = Vec3.Cross(upDir, east);

        var simThreshold = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(_body, _sampler);
        var d = threshold - simThreshold;
        var dEast = Vec3.Dot(d, east);
        var dNorth = Vec3.Dot(d, north);
        var dUp = Vec3.Dot(d, upDir);

        var axis = farEnd - threshold;
        var heading = Math.Atan2(Vec3.Dot(axis, east), Vec3.Dot(axis, north)) * 180.0 / Math.PI;
        if (heading < 0) heading += 360.0;
        var simNose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(simThreshold);
        var simHeading = Math.Atan2(Vec3.Dot(simNose, east), Vec3.Dot(simNose, north)) * 180.0 / Math.PI;
        if (simHeading < 0) simHeading += 360.0;

        // How far the drawn surface stands above the marker the sim takes as the ground there.
        var markerUp = SiteUp();
        var surfaceHit = _site.TryRayCast(spawn09.GlobalPosition + markerUp * 5.0, -markerUp, out var surfaceWorld, out var surfaceMesh, "Runway");
        double? surfaceAboveMarker = surfaceHit ? (surfaceWorld - spawn09.GlobalPosition).Dot(markerUp) : null;

        var thresholdOk = Math.Abs(dEast) < ThresholdToleranceMetres && Math.Abs(dNorth) < ThresholdToleranceMetres;
        var headingOk = Math.Abs(heading - 90.0) < HeadingToleranceDegrees;
        _failed |= !thresholdOk || !headingOk;
        _log($"[Periapsis.Godot] runway threshold, drawn vs sim: east {dEast:F3} m, north {dNorth:F3} m, up {dUp:F3} m; "
            + $"surface above marker {(surfaceAboveMarker is { } sa ? sa.ToString("F3") : "n/a")} m; length {axis.Magnitude:F2} m; heading {heading:F4} deg (sim axis {simHeading:F4})");
        return new
        {
            thresholdDiffEastMetres = Math.Round(dEast, 4),
            thresholdDiffNorthMetres = Math.Round(dNorth, 4),
            thresholdDiffUpMetres = Math.Round(dUp, 4),
            thresholdToleranceMetres = ThresholdToleranceMetres,
            thresholdWithin = thresholdOk,
            surfaceAboveMarkerMetres = surfaceAboveMarker is { } sam ? Math.Round(sam, 4) : (double?)null,
            surfaceObject = surfaceMesh?.GetParent()?.Name.ToString(),
            lengthMetres = Math.Round(axis.Magnitude, 3),
            headingDegrees = Math.Round(heading, 4),
            simAxisHeadingDegrees = Math.Round(simHeading, 4),
            headingToleranceDegrees = HeadingToleranceDegrees,
            headingWithin = headingOk,
        };
    }

    /// <summary>A Godot world position back to the sim's body-fixed numbers: the body node's local space is M·bodyFixed.</summary>
    private Vec3 ToBodyFixed(Vector3 world)
    {
        var local = _bodyNode.ToLocal(world);
        return new Vec3(local.X, -local.Z, local.Y);
    }

    /// <summary>The part name of the holder (a direct child of the vessel root) a mesh hangs under, from the snapshot's part order.</summary>
    private string? PartOf(Node node)
    {
        while (node.GetParent() is { } parent && parent != _vessel.Root)
            node = parent;
        var index = node is Node3D holder ? _vessel.PartNodes.ToList().IndexOf(holder) : -1;
        var frame = _session.CaptureFrame();
        return index >= 0 && frame.Vessels.Count > 0 && frame.Vessels[0].Parts is { } parts && index < parts.Count
            ? parts[index].PartName
            : node.Name;
    }

    private static Node3D? Find(Node root, string name)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Node3D node && node.Name == name)
                return node;
            if (Find(child, name) is { } deeper)
                return deeper;
        }
        return null;
    }

    private static IEnumerable<MeshInstance3D> AllMeshes(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh is not null && mi.IsVisibleInTree())
                yield return mi;
            foreach (var deeper in AllMeshes(child))
                yield return deeper;
        }
    }
}
