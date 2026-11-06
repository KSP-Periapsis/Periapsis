// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>terrain-lod</c> scenario (plan 1499): the terrain's level of detail and culling measured at the views that cost most, in one run. Nine views, each with the sun 80 degrees over the
/// spot: the roughest badlands, the roughest mountains (both on the home body) and the roughest ground of the airless body (id 6), each at 300 m (pitch 30), 10 km (pitch 40) and 3 km
/// looking along the range (pitch 3). Per view: GPU median over 90 frames, triangles of the main viewport, draw calls, chunks drawn, in the frustum, hidden by the horizon cull, vertex spacing in
/// pixels, and a second picture with the horizon cull off (every pixel must match). Then a flight over the badlands at 30 m/s (how many chunks change level per frame) and a camera held across a split boundary
/// (a camera hovering must not rebuild chunks). The new rules are on unless <c>PERIAPSIS_TERRAIN_LOD=legacy</c> (the before run of the same build).
/// </summary>
public sealed class TerrainLodCheck
{
    public sealed record View(string Label, bool Airless, double LatDegrees, double LonDegrees, double HeightMetres, double PitchDegrees);

    private static readonly View[] Views =
    {
        new("badlands-300m", false, -29.5, 22.5, 300, 30),
        new("badlands-10km", false, -29.5, 22.5, 10_000, 40),
        new("badlands-3km-range", false, -29.5, 22.5, 3_000, 3),
        new("mountains-300m", false, 62.0, 45.0, 300, 30),
        new("mountains-10km", false, 62.0, 45.0, 10_000, 40),
        new("mountains-3km-range", false, 62.0, 45.0, 3_000, 3),
        new("airless-300m", true, -68.5, 22.5, 300, 30),
        new("airless-10km", true, -68.5, 22.5, 10_000, 40),
        new("airless-3km-range", true, -68.5, 22.5, 3_000, 3),
    };

    public const double SunElevationDegrees = 80.0;
    private const int AirlessBodyId = 6;
    private const double FlySpeed = 30.0;
    private const double FlyMetres = 1000.0;
    private const double FlyHeightMetres = 3000.0;
    private const int HysteresisFramesPerCycle = 90;
    private const int HysteresisCycles = 4;

    private enum Phase { Views, FlySettle, Fly, HystSettle, Hyst, Done }

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly BodyElevationSampler _sampler;
    private readonly int _homeBodyId;
    private readonly Func<int, double> _radiusOf;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly Action<Vector3> _setSun;
    private readonly List<object> _rows = new();
    private BodyLookCheck? _current;
    private int _viewIndex = -1;
    private Phase _phase = Phase.Views;
    private string? _error;
    private int _frames;
    private double _phaseStartMs = Time.GetTicksMsec();
    private object? _fly;
    private object? _hysteresis;
    private bool _flyStarted;

    // Fly state.
    private Vector3 _flyStart, _flyUp, _flyEast;
    private double _flyDistance;
    private ulong _lastTicks;
    private HashSet<TerrainQuadtreeKey>? _previous;
    private readonly List<int> _added = new();
    private readonly List<double> _frameMs = new(), _uploadMs = new();
    private int _maxPending;

    // Hysteresis state.
    private readonly List<int> _cycleAdds = new();
    private int _hystFrame;

    public TerrainLodCheck(BodyNodes bodies, OrbitCamera camera, BodyElevationSampler sampler, int homeBodyId, Func<int, double> radiusOf, string outDir, Action<string> saveShot, Action<string> log, Action<Vector3> setSun)
    {
        _bodies = bodies;
        _camera = camera;
        _sampler = sampler;
        _homeBodyId = homeBodyId;
        _radiusOf = radiusOf;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
        _setSun = setSun;
    }

    public bool Done => _phase == Phase.Done;
    public bool Failed => _error is not null;

    private int BodyOf(View v) => v.Airless ? AirlessBodyId : _homeBodyId;

    public void Tick()
    {
        switch (_phase)
        {
            case Phase.Views:
                TickViews();
                break;
            case Phase.FlySettle:
            case Phase.HystSettle:
                TickSettle();
                break;
            case Phase.Fly:
                TickFly();
                break;
            case Phase.Hyst:
                TickHysteresis();
                break;
        }
    }

    private void TickViews()
    {
        if (_current is null || _current.Done)
        {
            if (_current is { Failed: true })
            {
                Fail("a view failed");
                return;
            }
            if (_current is not null)
                Collect(Views[_viewIndex], _current);
            _viewIndex++;
            // The flight and the held camera run on the home body, between its views and the airless body's.
            if (_viewIndex < Views.Length && Views[_viewIndex].Airless && !_flyStarted)
            {
                _flyStarted = true;
                _current = null;
                _viewIndex--;
                BeginFlySettle();
                return;
            }
            if (_viewIndex >= Views.Length)
            {
                if (!_flyStarted)
                {
                    _flyStarted = true;
                    _current = null;
                    _viewIndex--;
                    BeginFlySettle();
                    return;
                }
                Finish();
                return;
            }
            var view = Views[_viewIndex];
            var body = BodyOf(view);
            _current = new BodyLookCheck(
                _bodies, _camera, _sampler, body, _radiusOf(body), _outDir, _saveShot, _log, _setSun,
                (view.LatDegrees * Math.PI / 180.0, view.LonDegrees * Math.PI / 180.0), SunElevationDegrees)
            {
                Tag = view.Label,
                CustomHeights = new[] { view.HeightMetres },
                CustomPitches = new[] { view.PitchDegrees },
                MeasureView = true,
                CullEquality = true,
                SkipSeamStats = true,
            };
            _log($"[Periapsis.Godot] terrain-lod view {view.Label}");
        }
        _current.Tick();
    }

    private void Collect(View view, BodyLookCheck check)
    {
        foreach (var s in check.Samples)
            _rows.Add(new { view = view.Label, body = BodyOf(view), sample = s });
    }

    private Vector3 Unit(double latDegrees, double lonDegrees)
    {
        var lat = latDegrees * Math.PI / 180.0;
        var lon = lonDegrees * Math.PI / 180.0;
        return new Vector3((float)(Math.Cos(lat) * Math.Sin(lon)), (float)Math.Sin(lat), (float)(-Math.Cos(lat) * Math.Cos(lon)));
    }

    private Vector3 SunFor(Vector3 up)
    {
        var east = up.Cross(Vector3.Up).Normalized();
        var e = SunElevationDegrees * Math.PI / 180.0;
        return up * (float)Math.Sin(e) + east * (float)Math.Cos(e);
    }

    /// <summary>Places the camera over the badlands at <paramref name="radius"/> from the body's centre, looking along <paramref name="heading"/> pitched down.</summary>
    private void PlaceCamera(Node3D root, Vector3 unit, double radius, Vector3 heading, double pitchDegrees)
    {
        var up = unit;
        var camLocal = up * (float)radius;
        var pitch = pitchDegrees * Math.PI / 180.0;
        var direction = heading * (float)Math.Cos(pitch) - up * (float)Math.Sin(pitch);
        _bodies.TerrainCameraOverrideBodyLocal = camLocal;
        _camera.SetFreeView(root.ToGlobal(camLocal), root.ToGlobal(camLocal + direction * 100f), root.GlobalBasis * up);
        _setSun(root.GlobalBasis * SunFor(up));
    }

    private void BeginFlySettle()
    {
        _phase = Phase.FlySettle;
        _frames = 0;
        _phaseStartMs = Time.GetTicksMsec();
        var home = Views[0];
        _flyUp = Unit(home.LatDegrees, home.LonDegrees);
        _flyEast = _flyUp.Cross(Vector3.Up).Normalized();
        _flyStart = _flyUp;
    }

    private void TickSettle()
    {
        _frames++;
        var root = _bodies.NodeFor(_homeBodyId);
        var terrain = _bodies.TerrainFor(_homeBodyId);
        if (root is null)
        {
            Fail("no home body node");
            return;
        }
        if (Time.GetTicksMsec() - _phaseStartMs > 120_000)
        {
            Fail($"did not settle in {_phase}");
            return;
        }
        var radius = _radiusOf(_homeBodyId);
        if (_phase == Phase.FlySettle)
            PlaceCamera(root, _flyStart, radius + FlyHeightMetres, _flyEast, 20.0);
        else
            PlaceCamera(root, _flyStart, radius + HystHeight(0), _flyEast, 40.0);
        if (terrain is null || !terrain.IsSettled || _frames < 20 || !_bodies.ReliefSettled(_homeBodyId))
            return;
        _frames = 0;
        _lastTicks = Time.GetTicksUsec();
        _previous = terrain.DrawnKeySnapshot();
        if (_phase == Phase.FlySettle)
        {
            _phase = Phase.Fly;
            _flyDistance = 0.0;
        }
        else
        {
            _phase = Phase.Hyst;
            _hystFrame = 0;
            _cycleAdds.Clear();
            _cycleAdds.Add(0);
        }
    }

    private void TickFly()
    {
        var root = _bodies.NodeFor(_homeBodyId)!;
        var terrain = _bodies.TerrainFor(_homeBodyId);
        if (terrain is null)
        {
            Fail("home terrain vanished during the flight");
            return;
        }
        var now = Time.GetTicksUsec();
        var dt = (now - _lastTicks) / 1e6;
        _lastTicks = now;
        _flyDistance += FlySpeed * dt;
        var radius = _radiusOf(_homeBodyId);
        // Along the east axis, on the sphere at a constant radius.
        var angle = _flyDistance / (radius + FlyHeightMetres);
        var unit = (_flyStart * (float)Math.Cos(angle) + _flyEast * (float)Math.Sin(angle)).Normalized();
        var heading = (_flyEast * (float)Math.Cos(angle) - _flyStart * (float)Math.Sin(angle)).Normalized();
        PlaceCamera(root, unit, radius + FlyHeightMetres, heading, 20.0);
        var keys = terrain.DrawnKeySnapshot();
        if (_previous is not null)
            _added.Add(keys.Count(k => !_previous.Contains(k)));
        _previous = keys;
        _frameMs.Add(dt * 1000.0);
        _uploadMs.Add(terrain.LastUploadMs);
        _maxPending = Math.Max(_maxPending, terrain.PendingChunkCount);
        if (_flyDistance < FlyMetres)
            return;
        var sorted = _frameMs.OrderBy(x => x).ToList();
        _fly = new
        {
            speedMetresPerSecond = FlySpeed,
            metres = FlyMetres,
            frames = _added.Count,
            framesWithMoreThan40ChunksChanged = _added.Count(a => a > 40),
            framesWithMoreThan10ChunksChanged = _added.Count(a => a > 10),
            maxChunksChangedInAFrame = _added.Count == 0 ? 0 : _added.Max(),
            totalChunkChanges = _added.Sum(),
            maxPendingBuilds = _maxPending,
            frameMsMedian = Math.Round(sorted[sorted.Count / 2], 2),
            frameMsWorst = Math.Round(sorted[^1], 2),
            uploadMsMax = Math.Round(_uploadMs.Max(), 2),
        };
        _log($"[Periapsis.Godot] terrain-lod fly: {System.Text.Json.JsonSerializer.Serialize(_fly)}");
        _phase = Phase.HystSettle;
        _frames = 0;
        _phaseStartMs = Time.GetTicksMsec();
    }

    // The height swings between 3000 and 3450 m over the badlands (15 %): the nodes that split on the way down hold on until they are 20 % under their target.
    private static double HystHeight(double t) => 3000.0 + 225.0 * (1.0 - Math.Cos(t * 2.0 * Math.PI));

    private void TickHysteresis()
    {
        var root = _bodies.NodeFor(_homeBodyId)!;
        var terrain = _bodies.TerrainFor(_homeBodyId);
        if (terrain is null)
        {
            Fail("home terrain vanished during the held camera");
            return;
        }
        _hystFrame++;
        var cycle = (_hystFrame - 1) / HysteresisFramesPerCycle;
        var t = (_hystFrame % HysteresisFramesPerCycle) / (double)HysteresisFramesPerCycle;
        var radius = _radiusOf(_homeBodyId);
        PlaceCamera(root, _flyStart, radius + HystHeight(t), _flyEast, 40.0);
        var keys = terrain.DrawnKeySnapshot();
        var added = _previous is null ? 0 : keys.Count(k => !_previous.Contains(k));
        _previous = keys;
        while (_cycleAdds.Count <= cycle)
            _cycleAdds.Add(0);
        _cycleAdds[cycle] += added;
        if (_hystFrame < HysteresisFramesPerCycle * HysteresisCycles)
            return;
        _hysteresis = new
        {
            cycleFrames = HysteresisFramesPerCycle,
            heightRangeMetres = new[] { 3000, 3450 },
            chunkChangesPerCycle = _cycleAdds.ToArray(),
            chunkChangesAfterTheFirstCycle = _cycleAdds.Skip(1).Sum(),
            targetSpacingPixels = terrain.TargetSpacingPixelsInForce,
        };
        _log($"[Periapsis.Godot] terrain-lod hysteresis: {System.Text.Json.JsonSerializer.Serialize(_hysteresis)}");
        // On to the airless body's views.
        _bodies.TerrainCameraOverrideBodyLocal = null;
        _camera.ClearFreeView();
        _phase = Phase.Views;
        _current = null;
    }

    private void Finish()
    {
        _bodies.TerrainCameraOverrideBodyLocal = null;
        _camera.ClearFreeView();
        _phase = Phase.Done;
    }

    private void Fail(string message)
    {
        _error = message;
        _phase = Phase.Done;
    }

    public object Report() => new
    {
        terrainLod = new
        {
            error = _error,
            legacy = TerrainNodes.LegacyLod,
            sunElevationDegrees = SunElevationDegrees,
            views = _rows,
            fly = _fly,
            hysteresis = _hysteresis,
        },
    };
}
