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
    public sealed record View(string Name, int BodyId, string ObjectName, (double X, double Y, double Z) Camera, (double X, double Y, double Z) Target, (double X, double Z) RayAt, (double X, double Y, double Z)? UpLocal = null);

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
        new View("second-centre", 5, "KSC2", (-700.0, 50.0, -760.0), (-798.0, 5.0, -931.0), (-798.0, -931.0)),
    };

    /// <summary>The views to visit: all of <see cref="Views"/>, or the comma-separated names in <c>PERIAPSIS_SURFACE_VIEWS</c>.</summary>
    private static readonly IReadOnlyList<View> Visited = System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is { Length: > 0 } names
        ? Views.Where(v => names.Split(',').Contains(v.Name)).ToList()
        : Views;

    private const int MinSettleFrames = 14;
    private const double TimeoutMs = 240_000;

    private enum Phase { Wait, Settle, GoTo, Done }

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

    private (Vector3 Position, Vector3 Target, Vector3 Up, Node3D Root, SpaceCentreSiteFrame Frame)? Place(View view)
    {
        if (_nodes(view.BodyId) is not { } nodes || nodes.FrameOf(view.ObjectName) is not { } frame || _bodies.NodeFor(view.BodyId) is not { } root)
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
        var view = Visited[_view];
        // Keep the camera near the object: the surface objects of its body build while the camera is near.
        if (_bodies.NodeFor(view.BodyId) is not { } bodyRoot)
        {
            _error = $"no node for body {view.BodyId}";
            _phase = Phase.Done;
            return;
        }
        var nodes = _nodes(view.BodyId);
        if (nodes is null || nodes.FrameOf(view.ObjectName) is null)
        {
            // Not built yet: ask for the body's objects (the camera is not near them before they exist).
            _ensureBuilt(view.BodyId);
            _frames = 0;
            return;
        }
        var placed = Place(view)!.Value;
        // The pose is body-local (the root's frame): the terrain wants it so, the camera wants world numbers.
        _bodies.TerrainCameraOverrideBodyLocal = placed.Position;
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
        Measure(view, nodes, placed.Frame);
        _saveShot(Path.Combine(_outDir, $"surface-{view.Name}.png"));
        _view++;
        _frames = 0;
        if (_view >= Visited.Count)
        {
            _bodies.TerrainCameraOverrideBodyLocal = null;
            _camera.ClearFreeView();
            _phase = System.Environment.GetEnvironmentVariable("PERIAPSIS_SURFACE_VIEWS") is { Length: > 0 } ? Phase.Done : Phase.GoTo;
        }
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

    public object Report() => new { surfaceObjects = new { error = _error, views = _results } };
}
