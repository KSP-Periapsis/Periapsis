// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 337: terraces on open ground west and south-west of the space centre. For a set of spots (a bearing and a distance from the
/// levelled site's centre) the camera is put 2 m over the ground, the terrain settles, and rays are cast straight down through the
/// drawn triangles at 1 m spacing along 240 m of the line through the spot. Reported per spot: the largest height change between
/// neighbouring metres in the drawn mesh and in the sampler, and the largest gap between mesh and sampler. A screenshot is saved
/// along the line from the camera.
/// </summary>
public sealed class TerraceCheck
{
    /// <summary>
    /// (bearing in degrees, distance from the site centre in metres): 0 is north, 90 due west, 180 south (west is the longitude-increasing side of the
    /// sampler). The first six are where the old decal rule made its steepest steps (found on a 3 m grid dump, slope 1.1 to 3.1); the last three are
    /// open ground west and south-west of the site.
    /// </summary>
    private static readonly (double Bearing, double Distance)[] Places =
    {
        (42.0, 4033.0), (30.0, 3466.0), (48.0, 4510.0), (36.0, 3505.0), (60.0, 4057.0), (141.0, 3693.0),
        (90.0, 3100.0), (112.5, 3600.0), (135.0, 1750.0),
    };
    private const double LineHalfLengthMetres = 120.0;
    private const double CameraAboveMetres = 2.0;
    private const double RayStartAboveMetres = 400.0;
    private const int MinSettleFrames = 10;
    private const double SettleTimeoutMs = 120_000;

    /// <summary>The largest allowed gap between the drawn surface and the sampler (what a craft rests on), metres.</summary>
    public const double HeldGapMetres = 0.3;

    /// <summary>The largest allowed height change between neighbouring metres of the drawn surface, metres (about 37 degrees; real slopes here stay far under).</summary>
    public const double HeldStepMetres = 0.75;

    private enum Phase { Settle, Shot, Done }

    public sealed record SpotResult(
        string Name, double MaxDrawnStepMetres, double MaxSamplerStepMetres, double MaxGapMetres, double MeanGapMetres, int Misses,
        int HitLevelAtCamera, int StepsOver, string Profile);

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly BodyElevationSampler _sampler;
    private readonly int _bodyId;
    private readonly double _radius;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly string _prefix;
    private readonly List<SpotResult> _results = new();
    private readonly List<(string Name, double Bearing, double Distance)> _spots = new();

    private Phase _phase = Phase.Settle;
    private int _index;
    private int _phaseFrames;
    private double _phaseStartMs = Time.GetTicksMsec();
    private string? _error;
    private readonly double _centreLat;
    private readonly double _centreLon;

    public TerraceCheck(BodyNodes bodies, OrbitCamera camera, BodyElevationSampler sampler, int bodyId, double radius, string outDir,
        Action<string> saveShot, Action<string> log, string prefix = "terrace")
    {
        _bodies = bodies;
        _camera = camera;
        _sampler = sampler;
        _bodyId = bodyId;
        _radius = radius;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
        _prefix = prefix;
        var flatten = sampler.SiteFlattens.FirstOrDefault(f => f.BodyId == bodyId);
        _centreLat = flatten?.LatitudeRadians ?? 0.0;
        _centreLon = flatten?.LongitudeRadians ?? 0.0;
        foreach (var (b, d) in Places)
            _spots.Add(($"bearing {b:F1} at {d:F0} m", b, d));
    }

    public bool Done => _phase == Phase.Done;
    public bool Failed => _error is not null || _results.Any(r => r.MaxDrawnStepMetres > HeldStepMetres || r.MaxGapMetres > HeldGapMetres || r.Misses > 0);

    public void Begin() => Start();

    private (double Lat, double Lon) Offset(double bearingDegrees, double alongMetres)
    {
        var th = bearingDegrees * Math.PI / 180.0;
        return (_centreLat + Math.Cos(th) * alongMetres / _radius,
            _centreLon + Math.Sin(th) * alongMetres / (_radius * Math.Max(1e-6, Math.Cos(_centreLat))));
    }

    private static Vector3 Dir(double lat, double lon) =>
        new((float)(Math.Cos(lat) * Math.Sin(lon)), (float)Math.Sin(lat), (float)(-Math.Cos(lat) * Math.Cos(lon)));

    private double Expected(double lat, double lon) => _sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var e) ? e : 0.0;

    private void Start()
    {
        var (_, bearing, distance) = _spots[_index];
        var (lat, lon) = Offset(bearing, distance);
        _bodies.TerrainCameraOverrideBodyLocal = Dir(lat, lon) * (float)(_radius + Expected(lat, lon) + CameraAboveMetres);
        _camera.ClearFreeView();
        Next(Phase.Settle);
    }

    private void Next(Phase phase)
    {
        _phase = phase;
        _phaseFrames = 0;
        _phaseStartMs = Time.GetTicksMsec();
    }

    public void Tick()
    {
        if (_phase == Phase.Done)
            return;
        var terrain = _bodies.TerrainFor(_bodyId);
        var root = _bodies.NodeFor(_bodyId);
        if (terrain is null || root is null)
        {
            _error = "no terrain or body node";
            _phase = Phase.Done;
            return;
        }
        _phaseFrames++;
        if (Time.GetTicksMsec() - _phaseStartMs > SettleTimeoutMs)
        {
            _error = $"terrain did not settle at spot {_index}";
            _phase = Phase.Done;
            return;
        }
        var (name, bearing, distance) = _spots[_index];
        switch (_phase)
        {
            case Phase.Settle:
                if (terrain.IsSettled && _phaseFrames >= MinSettleFrames)
                {
                    Measure(terrain, name, bearing, distance);
                    PlaceShotCamera(root, bearing, distance);
                    Next(Phase.Shot);
                }
                break;
            case Phase.Shot:
                if (_phaseFrames >= 4 && terrain.IsSettled)
                {
                    _saveShot(Path.Combine(_outDir, $"{_prefix}-{_index}.png"));
                    _index++;
                    if (_index >= _spots.Count)
                    {
                        _bodies.TerrainCameraOverrideBodyLocal = null;
                        _camera.ClearFreeView();
                        Next(Phase.Done);
                    }
                    else
                        Start();
                }
                break;
        }
    }

    private void Measure(TerrainNodes terrain, string name, double bearing, double distance)
    {
        double maxDrawn = 0, maxSampler = 0, maxGap = 0, sumGap = 0;
        int misses = 0, over = 0, n = 0, cameraLevel = -1;
        double prevDrawn = double.NaN, prevSampler = double.NaN;
        var profile = new System.Text.StringBuilder();
        for (var k = -(int)LineHalfLengthMetres; k <= (int)LineHalfLengthMetres; k++)
        {
            var (lat, lon) = Offset(bearing, distance + k);
            var expected = Expected(lat, lon);
            var dir = Dir(lat, lon);
            if (!terrain.TryRayCast(dir * (float)(_radius + expected + RayStartAboveMetres), -dir, out var hit, out var level))
            {
                misses++;
                prevDrawn = double.NaN;
                continue;
            }
            if (k == 0)
                cameraLevel = level;
            var drawn = hit.Length() - _radius;
            var gap = Math.Abs(drawn - expected);
            maxGap = Math.Max(maxGap, gap);
            sumGap += gap;
            n++;
            if (!double.IsNaN(prevDrawn))
            {
                var step = Math.Abs(drawn - prevDrawn);
                maxDrawn = Math.Max(maxDrawn, step);
                if (step > HeldStepMetres) over++;
                maxSampler = Math.Max(maxSampler, Math.Abs(expected - prevSampler));
            }
            prevDrawn = drawn;
            prevSampler = expected;
            if (k % 10 == 0)
                profile.Append(drawn.ToString("F2")).Append('/').Append(expected.ToString("F2")).Append(' ');
        }
        var result = new SpotResult(name, Math.Round(maxDrawn, 3), Math.Round(maxSampler, 3), Math.Round(maxGap, 3),
            Math.Round(n > 0 ? sumGap / n : 0, 3), misses, cameraLevel, over, profile.ToString().TrimEnd());
        _results.Add(result);
        _log($"[Periapsis.Godot] terrace {name}: drawn max step {result.MaxDrawnStepMetres} m, sampler max step {result.MaxSamplerStepMetres} m, "
            + $"max gap {result.MaxGapMetres} m (mean {result.MeanGapMetres}), misses {misses}, level at camera {cameraLevel}, steps over {HeldStepMetres} m: {over}");
    }

    private void PlaceShotCamera(Node3D root, double bearing, double distance)
    {
        var (lat, lon) = Offset(bearing, distance);
        var up = Dir(lat, lon);
        var origin = up * (float)(_radius + Expected(lat, lon) + CameraAboveMetres);
        var (lat2, lon2) = Offset(bearing, distance + 100.0);
        var ahead = Dir(lat2, lon2) * (float)(_radius + Expected(lat2, lon2) + CameraAboveMetres);
        var direction = (ahead - origin).Normalized();
        _bodies.TerrainCameraOverrideBodyLocal = origin;
        _camera.SetFreeView(root.ToGlobal(origin), root.ToGlobal(origin + direction * 100f), root.GlobalBasis * up);
    }

    public object Report() => new
    {
        error = _error,
        heldStepMetres = HeldStepMetres,
        heldGapMetres = HeldGapMetres,
        spots = _results,
        allHeld = _error is null && _results.Count == _spots.Count && !Failed,
    };
}
