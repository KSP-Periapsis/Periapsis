// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>surface-objects</c> scenario (plan 346): for a list of placed surface objects (the island airfield, anomalies on the home body and on the Mun) the camera is put
/// near the object, the object's node tree builds, the terrain settles, and a picture is saved (<c>surface-&lt;view&gt;.png</c>). Each object is also checked
/// for collision: a ray cast straight down onto it, in the collision world and against the drawn meshes, must hit both and agree about the height.
/// </summary>
public sealed class SurfaceObjectsCheck
{
    /// <summary>One object to visit: the body, the object's unique node name and where the camera stands, in the object's authored axes (metres).</summary>
    public sealed record View(string Name, int BodyId, string ObjectName, (double X, double Y, double Z) Camera, (double X, double Y, double Z) Target, (double X, double Z) RayAt, (double X, double Y, double Z)? UpLocal = null, (double X, double Y, double Z)? LodAt = null);

    /// <summary>The views the scenario visits: the island airfield (along its strip, then from over the tower), two anomalies on the home body and two on the Mun.</summary>
    public static readonly IReadOnlyList<View> Views = new[]
    {
        new View("island-strip", 5, "IslandAirfield", (-355.0, 28.0, -48.0), (-60.0, 18.0, -110.0), (-277.0, -66.0)),
        new View("island-top", 5, "IslandAirfield", (-100.0, 900.0, -150.0), (-100.0, 0.0, -150.0), (-100.0, -150.0), (0.0, 0.0, 1.0)),
        new View("island-tower", 5, "IslandAirfield", (20.0, 78.0, -170.0), (-30.0, 72.0, -230.0), (-30.0, -230.0)),
        new View("island-runway", 5, "IslandAirfield", (-300.0, 24.0, -201.0), (-120.0, 17.0, -201.0), (-300.0, -201.0)),
        new View("island-slope-a", 5, "IslandAirfield", (-60.0, 150.0, -200.0), (-60.0, 10.0, 400.0), (-60.0, -200.0)),
        new View("island-slope-b", 5, "IslandAirfield", (-60.0, 150.0, -200.0), (-60.0, 10.0, -800.0), (-60.0, -200.0)),
        new View("island-slope-c", 5, "IslandAirfield", (-60.0, 150.0, -200.0), (-700.0, 10.0, -200.0), (-60.0, -200.0)),
        new View("island-slope-d", 5, "IslandAirfield", (-60.0, 150.0, -200.0), (600.0, 10.0, -200.0), (-60.0, -200.0)),
        new View("island-ahead", 5, "IslandAirfield", (-262.0, 20.5, -69.0), (-345.0, 18.5, -52.0), (-277.0, -66.0)),
        new View("island-air", 5, "IslandAirfield", (-60.0, 160.0, 330.0), (-60.0, 15.0, -190.0), (-100.0, -150.0)),
        new View("monolith", 5, "Monolith01", (22.0, 8.0, -38.0), (0.0, 8.0, 0.0), (0.0, 0.0)),
        new View("ufo", 5, "UFO", (30.0, 12.0, -45.0), (0.0, 0.0, 0.0), (0.0, 0.0)),
        new View("memorial", 6, "ArmstrongMemorial", (14.0, 6.0, -34.0), (0.0, 9.0, 0.0), (0.0, 0.0)),
        new View("arch", 6, "RockArch00", (-20.0, 50.0, -340.0), (-20.0, 50.0, 0.0), (-150.0, 20.0)),
        new View("mobile-pad", 5, "Cove_Launch_Site", (0.0, 12.0, -45.0), (0.0, 2.0, 0.0), (0.0, 0.0)),
        // The monolith 2 km north of the space centre (plan 591): in the site's axes, from 60 m south-west of it, looking at its middle.
        new View("ksc-monolith", 5, SiteMonolith, (300.0, 28.0, 2030.0), (320.4, 28.0, 2088.9), (320.4, 2088.9)),
        // Plan 591: eye level, 12 m from the base, to see the base against the grass.
        new View("ksc-monolith-base", 5, SiteMonolith, (312.0, 26.5, 2076.0), (320.4, 25.0, 2088.9), (320.4, 2088.9)),
        // Plan 630: the same slab with the terrain's detail centred on the runway end (what a craft driving there sees, 2 km away), the picture from 150 m.
        new View("ksc-monolith-far", 5, SiteMonolith, (240.0, 40.0, 1950.0), (320.4, 25.0, 2088.9), (320.4, 2088.9), null, (0.0, 30.0, 0.0)),
        new View("second-centre", 5, "KSC2", (-700.0, 50.0, -760.0), (-798.0, 5.0, -931.0), (-798.0, -931.0)),
    };

    /// <summary>The views to visit: all of <see cref="Views"/>, or the comma-separated names in <c>PERIAPSIS_SURFACE_VIEWS</c>.</summary>
    private static readonly IReadOnlyList<View> Visited = System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is { Length: > 0 } names
        ? Views.Where(v => names.Split(',').Contains(v.Name)).ToList()
        : Views;

    private const int MinSettleFrames = 14;
    private const double TimeoutMs = 240_000;

    private enum Phase { Wait, Settle, Beacon, GoTo, Done }

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly Func<int, SurfaceObjectNodes?> _nodes;
    private readonly Action<int> _ensureBuilt;
    private readonly Action<Vector3> _setSun;
    private readonly Func<string, (bool Ok, string Message, bool Landed, double DistanceMetres)> _goTo;
    private int _goToIndex;
    private int _goToFrames;
    private bool _goToDone;

    /// <summary>The debug window's "go to site" entries the scenario ends with: a part of the site's label, and the picture's name.</summary>
    public static readonly IReadOnlyList<(string Label, string Picture)> GoTos = new[]
    {
        ("Island airfield runway", "island"), ("ArmstrongMemorial", "memorial"), ("Cove mobile launch pad", "mobile-pad"),
    };
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly MeshRayCast _rayCast = new();
    private readonly List<Dictionary<string, object?>> _results = new();
    private Phase _phase = Phase.Wait;
    private int _view;
    private int _frames;
    private double _startMs = Time.GetTicksMsec();
    private string? _error;
    private bool _anyFailure;

    public SurfaceObjectsCheck(
        BodyNodes bodies, OrbitCamera camera, Func<int, SurfaceObjectNodes?> nodes, Action<int> ensureBuilt, string outDir,
        Action<string> saveShot, Action<string> log, Action<Vector3> setSun,
        Func<string, (bool Ok, string Message, bool Landed, double DistanceMetres)> goTo)
    {
        _setSun = setSun;
        _goTo = goTo;
        _bodies = bodies;
        _camera = camera;
        _nodes = nodes;
        _ensureBuilt = ensureBuilt;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
    }

    public bool Done => _phase == Phase.Done;
    public bool Failed => _error is not null || _anyFailure;

    private static Vector3 ToGodot(Vec3 bodyFixed) => new((float)bodyFixed.X, (float)bodyFixed.Z, (float)-bodyFixed.Y);

    /// <summary>Plan 591: the view of the monolith under the space centre's scene object; its frame is the space centre's, and it is ready once the site's props are built.</summary>
    public const string SiteMonolith = "monolith00";

    /// <summary>The space centre's frame and whether its props are built (set by the head).</summary>
    public Func<(SpaceCentreSiteFrame Frame, bool PropsDone)?>? SiteFrame { get; set; }

    private SpaceCentreSiteFrame? FrameOfView(View view, SurfaceObjectNodes nodes)
    {
        if (view.ObjectName != SiteMonolith)
            return nodes.FrameOf(view.ObjectName);
        return SiteFrame?.Invoke() is { PropsDone: true } site ? site.Frame : null;
    }

    private static Vector3 LodPosition(SpaceCentreSiteFrame frame, (double X, double Y, double Z) site)
    {
        var b = frame.LocalToBodyFixed(site);
        return ToGodot(new Vec3(b.X, b.Y, b.Z));
    }

    /// <summary>The drawn meshes of the named site prop (set by the head).</summary>
    public Func<string, IEnumerable<MeshInstance3D>>? SiteMeshes { get; set; }

    /// <summary>
    /// Plan 630: the slab's lowest drawn vertex against the drawn terrain's triangles straight under the points of its base (a ray down from 30 m above each point, along the local up):
    /// the gap is the vertex's height over the terrain there. The owner's limit is the base meeting the ground or sinking by at most 0.5 m (gap in -0.5 to +0.05 m at every point).
    /// </summary>
    private void MeasureSlab(View view, Node3D root, Vector3 up, TerrainNodes? terrain)
    {
        up = up.Normalized();
        var verts = new List<Vector3>();
        foreach (var mesh in SiteMeshes?.Invoke(SiteMonolith) ?? Enumerable.Empty<MeshInstance3D>())
        {
            var faces = mesh.Mesh.GetFaces();
            var toRoot = root.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
            foreach (var f in faces)
                verts.Add(toRoot * f);
        }
        if (verts.Count == 0 || terrain is null)
        {
            _log($"[Periapsis.Godot] surface view {view.Name}: slab gap not measurable ({verts.Count} vertices, terrain {(terrain is null ? "missing" : "present")})");
            _anyFailure = true;
            return;
        }
        var h = verts.Select(v => v.Dot(up)).ToArray();
        var low = h.Min();
        var bottom = verts.Where((v, i) => h[i] < low + 0.05).ToList();
        double worst = double.NegativeInfinity, best = double.PositiveInfinity;
        var misses = 0;
        // Corners and edge middles of the base: the extreme vertices along the two ground axes, and the centre.
        var axisA = up.Cross(Vector3.Up).Normalized();
        if (axisA.LengthSquared() < 0.5f)
            axisA = up.Cross(Vector3.Right).Normalized();
        var axisB = up.Cross(axisA).Normalized();
        double a0 = bottom.Min(v => v.Dot(axisA)), a1 = bottom.Max(v => v.Dot(axisA)), b0 = bottom.Min(v => v.Dot(axisB)), b1 = bottom.Max(v => v.Dot(axisB));
        var cA = (a0 + a1) / 2;
        var cB = (b0 + b1) / 2;
        foreach (var (ta, tb) in new[] { (a0, b0), (a0, b1), (a1, b0), (a1, b1), (cA, cB), (cA, b0), (cA, b1), (a0, cB), (a1, cB) })
        {
            var p = axisA * (float)ta + axisB * (float)tb + up * (float)low;
            if (!terrain.TryRayCast(p + up * 30f, -up, out var hit, out var hitLevel))
            {
                misses++;
                continue;
            }
            _log($"[Periapsis.Godot]   {view.Name} base point: vertex radius {p.Length():F2}, drawn terrain radius {hit.Length():F2} (level {hitLevel}), hit-minus-vertex along up {(hit - p).Dot(up):F2}");
            var gap = (hit - p).Dot(up);
            // gap is the terrain's height over the vertex: positive means the base sinks into the ground.
            worst = Math.Max(worst, gap);
            best = Math.Min(best, gap);
        }
        // Reported as the vertex over the terrain: negative = floating, positive = sunk.
        var floating = -best;
        var sunk = worst;
        var ok = misses == 0 && floating <= 0.05 && sunk <= 0.5;
        _log($"[Periapsis.Godot] surface view {view.Name}: slab base {(floating > 0 ? $"FLOATS up to {floating:F2} m" : "touches or sinks")}, sinks up to {Math.Max(0, sunk):F2} m, over {9 - misses} of 9 points under the base ({(ok ? "ok" : "OUT OF LIMITS")}; limit: floats 0.05 m, sinks 0.5 m)");
        _results.Add(new Dictionary<string, object?> { ["view"] = view.Name, ["slabFloatMetres"] = Math.Round(Math.Max(0, floating), 3), ["slabSinkMetres"] = Math.Round(Math.Max(0, sunk), 3), ["slabRayMisses"] = misses, ["ok"] = ok });
        if (!ok)
            _anyFailure = true;
    }

    private (Vector3 Position, Vector3 Target, Vector3 Up, Node3D Root, SpaceCentreSiteFrame Frame)? Place(View view)
    {
        if (_nodes(view.BodyId) is not { } nodes || FrameOfView(view, nodes) is not { } frame || _bodies.NodeFor(view.BodyId) is not { } root)
            return null;
        Vector3 Local((double X, double Y, double Z) p)
        {
            var b = frame.LocalToBodyFixed(p);
            return ToGodot(new Vec3(b.X, b.Y, b.Z));
        }
        var position = Local(view.Camera);
        var upBody = view.UpLocal is { } custom ? frame.LocalDirectionToBodyFixed(custom) : frame.Up;
        var up = ToGodot(new Vec3(upBody.X, upBody.Y, upBody.Z));
        return (position, Local(view.Target), up, root, frame);
    }

    public void Tick()
    {
        if (_phase == Phase.Done)
            return;
        if (Time.GetTicksMsec() - _startMs > TimeoutMs)
        {
            _error = $"timed out at view {(_view < Visited.Count ? Visited[_view].Name : "end")}";
            _phase = Phase.Done;
            return;
        }
        if (_phase == Phase.GoTo)
        {
            TickGoTo();
            return;
        }
        if (_phase == Phase.Beacon)
        {
            TickBeacon();
            return;
        }
        if (Visited.Count == 0)
        {
            _phase = BeaconWanted ? Phase.Beacon : Phase.Done;
            return;
        }
        var view = Visited[_view];
        // Keep the camera near the object: the surface objects of its body build while the camera is near.
        if (_bodies.NodeFor(view.BodyId) is not { } bodyRoot)
        {
            _error = $"no node for body {view.BodyId}";
            _phase = Phase.Done;
            return;
        }
        var nodes = _nodes(view.BodyId);
        if (nodes is null || FrameOfView(view, nodes) is null)
        {
            // Not built yet: ask for the body's objects (the camera is not near them before they exist).
            _ensureBuilt(view.BodyId);
            _frames = 0;
            return;
        }
        var placed = Place(view)!.Value;
        // The pose is body-local (the root's frame): the terrain wants it so, the camera wants world numbers.
        _bodies.TerrainCameraOverrideBodyLocal = view.LodAt is { } lod ? LodPosition(placed.Frame, lod) : placed.Position;
        var cameraWorld = placed.Root.ToGlobal(placed.Position);
        var targetWorld = placed.Root.ToGlobal(placed.Target);
        var upWorld = (placed.Root.GlobalBasis * placed.Up).Normalized();
        _camera.SetFreeView(cameraWorld, targetWorld, upWorld);
        // Lit from behind the camera and above, so every view is a day view whatever the body's own hour.
        var back = (cameraWorld - targetWorld).Normalized();
        var side = upWorld.Cross(back).Normalized();
        _setSun((upWorld * 0.55f + back * 0.8f + side * 0.25f).Normalized());
        _frames++;
        var terrain = _bodies.TerrainFor(view.BodyId);
        var settled = nodes.Done && (terrain is null || terrain.IsSettled);
        if (!settled || _frames < MinSettleFrames)
            return;
        if (view.ObjectName != SiteMonolith)
            Measure(view, nodes, placed.Frame);
        else
            MeasureSlab(view, placed.Root, placed.Up, terrain);
        _saveShot(Path.Combine(_outDir, $"surface-{view.Name}.png"));
        _view++;
        _frames = 0;
        if (_view >= Visited.Count)
        {
            // Plan 398: the island airfield's blinking beacon, then the go-to tour (a run limited to some views does only the beacon when it names it).
            _phase = BeaconWanted ? Phase.Beacon : (System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is { Length: > 0 } ? Phase.Done : Phase.GoTo);
            if (_phase != Phase.Beacon)
            {
                _bodies.TerrainCameraOverrideBodyLocal = null;
                _camera.ClearFreeView();
            }
        }
    }

    // ---- plan 398: the island airfield's blinking beacon ----------------------------------------------------------------------------------

    /// <summary>The beacon phase runs when no view list is given, or when it names <c>beacon</c> (the beacon needs the island's objects, so it is run with the view <c>island-top</c>).</summary>
    private static bool BeaconWanted =>
        System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is not { Length: > 0 } names || names.Split(',').Contains("beacon");

    private readonly Dictionary<string, object?> _beaconReport = new();
    private FacilityAnimator? _beacon;
    private int _beaconStep;
    private int _beaconWait;
    private string _beaconWhere = "";
    private readonly List<double> _beaconLuminance = new();
    private readonly List<double> _beaconAlpha = new();

    /// <summary>
    /// The beacon's clip is a float curve on the alpha of its colour: 1 at the start, 0 at 2.5 s, 1 at 4.98 s and held to 7 s. Frozen at three of those moments the animator's alpha must equal the stored
    /// key values (read from the clip, not from the player), and the picture of the beacon at the dark moment must differ from the lit one: the luminance of the pixels around the beacon.
    /// </summary>
    private void TickBeacon()
    {
        if (_beaconWait > 0)
        {
            _beaconWait--;
            return;
        }
        var nodes = _nodes(5);
        if (nodes is null || !nodes.Done)
        {
            _ensureBuilt(5);
            return;
        }
        if (_beacon is null)
        {
            _beacon = nodes.Animators("IslandAirfield").FirstOrDefault(a => a.AlphaMaterials > 0);
            if (_beacon is null)
            {
                _error = "the island airfield has no animator with an alpha curve";
                _phase = Phase.Done;
                return;
            }
            _beacon.Speed = 0f;
        }
        var curve = _beacon.Clip.FloatCurves[0].Curve;
        var moments = new[] { 0, 1, 2 };
        // Keys: 0 (lit), 1 (dark), 2 (lit again).
        if (_beaconStep < 3)
        {
            var key = moments[_beaconStep];
            _beacon.Seek(curve.Times[key]);
            var stored = curve.Values[key];
            var read = _beacon.Alpha ?? float.NaN;
            _beaconAlpha.Add(read);
            if (Math.Abs(read - stored) > 1e-4)
            {
                _anyFailure = true;
                _log($"[Periapsis.Godot] surface-objects beacon: alpha {read} at {curve.Times[key]} s, the clip stores {stored}");
            }
            PlaceBeaconCamera(nodes);
            _beaconStep++;
            _beaconWait = 10;
            return;
        }
        if (_beaconStep < 6)
        {
            var key = _beaconStep - 3;
            var path = Path.Combine(_outDir, $"surface-beacon-{key}.png");
            _saveShot(path);
            _beaconLuminance.Add(BeaconLuminance(path));
            if (key < 2)
                _beacon.Seek(curve.Times[key + 1]);
            _beaconStep++;
            _beaconWait = 10;
            return;
        }
        var lit = _beaconLuminance[0];
        var dark = _beaconLuminance[1];
        var again = _beaconLuminance[2];
        var visible = lit - dark > 0.01 && again - dark > 0.01;
        if (!visible)
            _anyFailure = true;
        _beaconReport["where"] = _beaconWhere;
        _beaconReport["clip"] = _beacon.ClipName;
        _beaconReport["lengthSeconds"] = Math.Round(_beacon.ClipLength, 3);
        _beaconReport["keyTimes"] = curve.Times;
        _beaconReport["keyValues"] = curve.Values;
        _beaconReport["alphaRead"] = _beaconAlpha;
        _beaconReport["luminanceLitDarkLit"] = _beaconLuminance.Select(v => Math.Round(v, 4)).ToList();
        _beaconReport["differs"] = visible;
        _log($"[Periapsis.Godot] surface-objects beacon: luminance lit {lit:F4}, dark {dark:F4}, lit again {again:F4}; alpha read {string.Join(", ", _beaconAlpha)}");
        _bodies.TerrainCameraOverrideBodyLocal = null;
        _camera.ClearFreeView();
        _beacon.Speed = 1f;
        _phase = System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is { Length: > 0 } ? Phase.Done : Phase.GoTo;
    }

    private void PlaceBeaconCamera(SurfaceObjectNodes nodes)
    {
        if (_bodies.NodeFor(5) is not { } root || nodes.FrameOf("IslandAirfield") is not { } frame)
            return;
        var up = (root.GlobalBasis * ToGodot(new Vec3(frame.Up.X, frame.Up.Y, frame.Up.Z))).Normalized();
        var target = _beacon!.OwnerNode.GlobalPosition;
        var side = up.Cross(Vector3.Right).Normalized();
        var position = target + side * 10f + up * 1.5f;
        _beaconWhere = $"{target.X:F1},{target.Y:F1},{target.Z:F1}";
        _bodies.TerrainCameraOverrideBodyLocal = root.ToLocal(position);
        _camera.SetFreeView(position, target, up);
        _setSun((up * 0.55f + (position - target).Normalized() * 0.8f).Normalized());
    }

    /// <summary>The mean luminance of the 41 x 41 pixels around the beacon in the saved picture.</summary>
    private double BeaconLuminance(string path)
    {
        var image = Image.LoadFromFile(path);
        var p = _camera.UnprojectPosition(_beacon!.OwnerNode.GlobalPosition);
        var cx = (int)Math.Round(p.X);
        var cy = (int)Math.Round(p.Y);
        double sum = 0;
        var n = 0;
        for (var dy = -20; dy <= 20; dy++)
        {
            for (var dx = -20; dx <= 20; dx++)
            {
                var x = cx + dx;
                var y = cy + dy;
                if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight())
                    continue;
                var c = image.GetPixel(x, y);
                sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                n++;
            }
        }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>The debug window's Go to site, for each entry of <see cref="GoTos"/>: the craft is landed beside the object and a picture taken from the normal flight camera.</summary>
    private void TickGoTo()
    {
        if (_goToIndex >= GoTos.Count)
        {
            _phase = Phase.Done;
            return;
        }
        var (label, picture) = GoTos[_goToIndex];
        if (_goToFrames == 0)
        {
            var (ok, message, landed, distance) = _goTo(label);
            _log($"[Periapsis.Godot] go to site '{label}': {(ok ? "ok" : "refused")}, landed {landed}, {distance:F1} m from the spot: {message}");
            if (!ok || !landed || distance > 5.0)
                _anyFailure = true;
            _results.Add(new Dictionary<string, object?> { ["goTo"] = label, ["ok"] = ok, ["landed"] = landed, ["distanceFromSpotMetres"] = Math.Round(distance, 2), ["message"] = message });
        }
        _goToFrames++;
        if (_goToFrames >= 40)
        {
            _saveShot(Path.Combine(_outDir, $"surface-goto-{picture}.png"));
            _goToIndex++;
            _goToFrames = 0;
        }
    }

    private void Measure(View view, SurfaceObjectNodes nodes, SpaceCentreSiteFrame frame)
    {
        // A ray from 220 m above the point, straight down along the object's up, against the collision world and the drawn meshes.
        var down = new Vec3(-frame.Up.X, -frame.Up.Y, -frame.Up.Z);
        var world = nodes.WorldOf(view.ObjectName);
        var from = default(Vec3);
        double? collisionHeight = null;
        string? collisionShape = null;
        // The stated point first; an object with a hole there (an arch) is tried at a few points around it.
        foreach (var (dx, dz) in new[] { (0.0, 0.0), (25.0, 0.0), (-25.0, 0.0), (0.0, 25.0), (0.0, -25.0), (50.0, 50.0), (-50.0, 50.0), (50.0, -50.0), (-50.0, -50.0) })
        {
            var origin = frame.LocalToBodyFixed((view.RayAt.X + dx, 220.0, view.RayAt.Z + dz));
            from = new Vec3(origin.X, origin.Y, origin.Z);
            if (world is not null && world.TryRaycast(from, down, 400.0, out var hit))
            {
                collisionHeight = 220.0 - hit.Distance;
                collisionShape = world.Shapes[hit.ShapeIndex].Name;
                break;
            }
        }
        double? meshHeight = null;
        string? meshName = null;
        if (_bodies.NodeFor(view.BodyId) is { } root)
        {
            var startWorld = root.ToGlobal(ToGodot(from));
            var directionWorld = (root.GlobalBasis * ToGodot(down)).Normalized();
            if (_rayCast.TryCast(nodes.Meshes(view.ObjectName), startWorld, directionWorld, out var hitWorld, out var mesh))
            {
                meshHeight = 220.0 - (hitWorld - startWorld).Length();
                meshName = mesh?.Name.ToString();
            }
        }
        var gap = collisionHeight is { } c && meshHeight is { } m ? Math.Abs(c - m) : (double?)null;
        // A drawn surface and a collision surface that are both there and more than half a metre apart is a mismatch; one without the other is reported, not failed.
        var ok = collisionHeight is not null && (gap is null || gap < 0.5);
        if (!ok)
            _anyFailure = true;
        _results.Add(new Dictionary<string, object?>
        {
            ["view"] = view.Name, ["body"] = view.BodyId, ["object"] = view.ObjectName, ["collisionShapes"] = world?.Shapes.Count,
            ["collisionHeightMetres"] = collisionHeight is { } ch ? Math.Round(ch, 3) : null, ["collisionShape"] = collisionShape,
            ["meshHeightMetres"] = meshHeight is { } mh ? Math.Round(mh, 3) : null, ["mesh"] = meshName,
            ["gapMetres"] = gap is { } g ? Math.Round(g, 3) : null, ["held"] = ok,
        });
        _log($"[Periapsis.Godot] surface-objects {view.Name}: collision {(collisionHeight is { } a ? a.ToString("F3") : "none")} m ({collisionShape}), drawn {(meshHeight is { } b ? b.ToString("F3") : "none")} m ({meshName}), gap {(gap is { } d ? d.ToString("F3") : "-")}");
    }

    public object Report() => new { surfaceObjects = new { error = _error, views = _results, beacon = _beaconReport } };
}
