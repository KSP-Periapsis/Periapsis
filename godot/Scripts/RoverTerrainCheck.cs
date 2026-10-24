// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>rover-terrain</c> scenario (plan 341): the ground a rover is simulated on against the ground that is drawn under it. The craft (<c>-craft</c>, a rover) is put on
/// the moon (<c>-rt-body moon</c>, default), the home body (<c>-rt-body home</c>) or any body by id (<c>-rt-body 7</c>, plan 347) at <c>-rt-lat</c>/<c>-rt-lon</c> (default 10, 20), settles, then drives at full throttle. Every
/// frame five points under it (the centre and four 1.5 m away) are measured two ways: the sim's contact radius (<see cref="SurfaceQuery.ContactRadius"/>, what the
/// wheels rest on) and a ray cast straight down through the triangles the head has uploaded for that spot (what is drawn). The report holds the gap (median, 95th
/// percentile, largest), the shallowest quadtree level a point was drawn at, the frames the terrain was still building and the rover's top speed, for the rest and for the drive.
/// </summary>
public sealed partial class RoverTerrainCheck
{
    public const string Scenario = "rover-terrain";
    public const double PlaceAtSeconds = 0.05;
    public const double DriveFromSeconds = 3.5;
    public const double ScenarioSeconds = 22.0;

    /// <summary>The largest allowed gap between the drawn surface and the simulated one, metres.</summary>
    public const double HeldGapMetres = 0.3;

    private const double FootprintMetres = 1.5;
    private const double RayStartAboveMetres = 400.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private sealed class Stats
    {
        public readonly List<double> Gaps = new();
        public int Misses, Frames, Building, ShallowestLevel = int.MaxValue;
        public double TopSpeed;
        public int DeepestDrawn, Drawn;
        public double CameraHeight = double.NaN, CameraToCraft = double.NaN;
        public readonly List<double> Signed = new();
        public readonly List<int> CentreLevels = new();
    }

    private readonly DemoFreePlaySession _session;
    private readonly Func<BodyNodes?> _bodies;
    private readonly BodyElevationSampler? _sampler;
    private readonly FlightInput _input;
    private readonly Func<Vector3> _camera;
    private readonly Func<int, double, double, bool> _place;
    private readonly string _bodyKind;
    private readonly double _lat, _lon;
    private readonly Stats _rest = new(), _drive = new();
    private bool _placed;
    private string? _error;
    private int _bodyId = -1;
    private bool _drove;

    // Plan 341, -rt-board: at the launch site (no placement) the craft's person goes outside and comes back; the craft's height over its ground and its vertical speed are read every frame.
    private readonly bool _board;
    private const double EvaAtSeconds = 4.0, BoardFromSeconds = 6.5, BoardGiveUpSeconds = 12.0;
    private string? _evaRefusal, _boardRefusal;
    private bool _evaDone, _boarded;
    private double _radiusBefore = double.NaN, _radiusMin = double.MaxValue, _radiusMax = double.MinValue;
    private double _heightBefore = double.NaN, _heightMin = double.MaxValue, _heightMax = double.MinValue, _peakVertical;
    private int _boardFrames;
    private readonly List<string> _trace = new();
    private double _boardedAt = -1;

    public RoverTerrainCheck(DemoFreePlaySession session, Func<BodyNodes?> bodies, BodyElevationSampler? sampler, FlightInput input, Func<Vector3> camera,
        Func<int, double, double, bool> place, string bodyKind, double lat, double lon, bool board = false, string? left = null)
    {
        _board = board;
        _left = string.IsNullOrEmpty(left) ? null : left;
        _session = session;
        _bodies = bodies;
        _sampler = sampler;
        _input = input;
        _camera = camera;
        _place = place;
        _bodyKind = bodyKind;
        _lat = lat;
        _lon = lon;
    }

    public bool Failed => _error is not null || (_left is not null
        ? LeftFailed
        : (_board && (!_boarded || Math.Abs(_radiusMax - _radiusBefore) > 0.1 || Math.Abs(_radiusMin - _radiusBefore) > 0.1 || _peakVertical > 0.3)) || (!_board && _drive.Gaps.Count == 0 || _drive.Misses > 0 || Percentile(_drive.Gaps, 1.0) > HeldGapMetres || Percentile(_rest.Gaps, 1.0) > HeldGapMetres));

    /// <summary>The keys of this frame: the placement once, then full throttle.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_left is not null)
        {
            DriveLeft(t);
            return;
        }
        if (_board)
        {
            DriveBoarding(t);
            return;
        }
        if (!_placed && t >= PlaceAtSeconds)
        {
            _placed = true;
            var home = _session.PadBodyId;
            var id = home;
            if (int.TryParse(_bodyKind, out var explicitId))
            {
                id = explicitId; // plan 347: -rt-body <id> puts the rover on any body (the procedural bodies have no moon-of-home shortcut)
            }
            else if (!string.Equals(_bodyKind, "home", StringComparison.OrdinalIgnoreCase))
            {
                var moon = _session.DebugBodies().FirstOrDefault(b => b.ParentId == home);
                if (moon.EquatorialRadius is null)
                {
                    _error = "no moon of the home body";
                    return;
                }
                id = moon.Id;
            }
            _bodyId = id;
            if (!_place(id, _lat, _lon))
                _error = "the debug placement was refused";
            return;
        }
        var keys = new FlightKeyState();
        if (t >= DriveFromSeconds)
        {
            keys.ThrottleMax = !_drove;
            _drove = true;
        }
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    private (double Height, double Vertical, double Radius)? ReadHeight()
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body) || !_session.TryGetPrimaryContactRadius(out var contact))
            return null;
        var rel = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        return (phys.Position.Magnitude - contact, Vec3.Dot(rel, phys.Position.Normalized), phys.Position.Magnitude);
    }

    private void DriveBoarding(double t)
    {
        _input.Apply(new FlightKeyState(), Harness.FixedStepSeconds);
        if (!_evaDone && t >= EvaAtSeconds)
        {
            _evaDone = true;
            if (ReadHeight() is { } h)
                {
                _heightBefore = h.Height;
                _radiusBefore = h.Radius;
                }
            var crew = _session.PrimaryCrew.Values.SelectMany(n => n).FirstOrDefault();
            _session.EvaStartsOnLadder = false; // plan 420: this check drives on and walks off the rover, not down a ladder
            _evaRefusal = crew is null ? "no crew aboard" : _session.GoEva(crew);
        }
        else if (_evaDone && _evaRefusal is null && !_boarded && t >= BoardFromSeconds && t < BoardGiveUpSeconds)
        {
            _boardRefusal = _session.Board();
            if (_boardRefusal is null)
            {
                _boarded = true;
                _boardedAt = t;
            }
        }
        if (_boarded && _trace.Count < 90 && ReadHeight() is { } tr)
            _trace.Add($"{t - _boardedAt:F2}s h={tr.Height:F4} v={tr.Vertical:F4} dr={tr.Radius - _radiusBefore:F4}");
        if (_boarded && ReadHeight() is { } r)
        {
            _boardFrames++;
            _radiusMin = Math.Min(_radiusMin, r.Radius);
            _radiusMax = Math.Max(_radiusMax, r.Radius);
            _heightMin = Math.Min(_heightMin, r.Height);
            _heightMax = Math.Max(_heightMax, r.Height);
            _peakVertical = Math.Max(_peakVertical, Math.Abs(r.Vertical));
        }
    }

    private static Vector3 Dir(double lat, double lon) =>
        new((float)(Math.Cos(lat) * Math.Sin(lon)), (float)Math.Sin(lat), (float)(-Math.Cos(lat) * Math.Cos(lon)));

    public void Sample(double t)
    {
        if (_left is not null || _board || !_placed || _error is not null || _sampler is null || t < PlaceAtSeconds + 1.5)
            return;
        if (!_session.TryPrimaryPhys(out var phys, out var body) || body.Id != _bodyId || body.EquatorialRadius is not double radius)
            return;
        var terrain = _bodies()?.TerrainFor(body.Id);
        if (terrain is null)
            return;
        var stats = t >= DriveFromSeconds ? _drive : _rest;
        if (stats == _drive && t < DriveFromSeconds + 1.0)
            return;
        var fixedPosition = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(_session.UniversalTime));
        var up = fixedPosition.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        var north = Vec3.Cross(up, east);
        stats.Frames++;
        if (_bodies()?.NodeFor(body.Id) is { } bodyNode)
        {
            var cameraLocal = bodyNode.ToLocal(_camera());
            stats.CameraHeight = cameraLocal.Length() - radius;
            stats.CameraToCraft = (cameraLocal - Dir(BodyFixedFrame.ToElevationSpherical(up).LatitudeRadians, BodyFixedFrame.ToElevationSpherical(up).LongitudeRadians) * (float)(phys.Position.Magnitude)).Length();
        }
        stats.DeepestDrawn = Math.Max(stats.DeepestDrawn, terrain.DeepestDrawnLevel);
        stats.Drawn = terrain.DrawnChunkCount;
        if (!terrain.IsSettled)
            stats.Building++;
        _session.TryGetPrimaryViewSpeed(out var speed, out _);
        stats.TopSpeed = Math.Max(stats.TopSpeed, speed);
        foreach (var (dx, dy) in new[] { (0.0, 0.0), (FootprintMetres, FootprintMetres), (-FootprintMetres, FootprintMetres), (FootprintMetres, -FootprintMetres), (-FootprintMetres, -FootprintMetres) })
        {
            var direction = (up * radius + east * dx + north * dy).Normalized;
            var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(direction);
            var simulated = SurfaceQuery.ContactRadius(body, _sampler, lat, lon);
            var expected = simulated - radius;
            var dir = Dir(lat, lon);
            if (!terrain.TryRayCast(dir * (float)(radius + expected + RayStartAboveMetres), -dir, out var hit, out var level))
            {
                stats.Misses++;
                continue;
            }
            stats.ShallowestLevel = Math.Min(stats.ShallowestLevel, level);
            stats.Gaps.Add(Math.Abs(hit.Length() - simulated));
            stats.Signed.Add(hit.Length() - simulated);
            if (dx == 0.0 && dy == 0.0)
                stats.CentreLevels.Add(level);
        }
    }

    private static double Safe(double value) => double.IsFinite(value) && Math.Abs(value) < 1e12 ? Math.Round(value, 4) : 0.0;

    private static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0)
            return 0.0;
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted[Math.Min(sorted.Length - 1, (int)(p * sorted.Length))];
    }

    private static object Describe(Stats s) => new
    {
        frames = s.Frames,
        points = s.Gaps.Count,
        misses = s.Misses,
        framesTerrainBuilding = s.Building,
        shallowestLevel = s.ShallowestLevel == int.MaxValue ? -1 : s.ShallowestLevel,
        gapMedianMetres = Math.Round(Percentile(s.Gaps, 0.5), 4),
        gap95Metres = Math.Round(Percentile(s.Gaps, 0.95), 4),
        gapMaxMetres = Math.Round(Percentile(s.Gaps, 1.0), 4),
        signedMeanMetres = Math.Round(s.Signed.Count > 0 ? s.Signed.Average() : 0.0, 4),
        centreLevelMin = s.CentreLevels.Count > 0 ? s.CentreLevels.Min() : -1,
        centreLevelMedian = s.CentreLevels.Count > 0 ? s.CentreLevels.OrderBy(l => l).ElementAt(s.CentreLevels.Count / 2) : -1,
        deepestDrawnLevel = s.DeepestDrawn,
        drawnChunks = s.Drawn,
        cameraHeightAboveSphereMetres = Safe(s.CameraHeight),
        cameraToCraftMetres = Safe(s.CameraToCraft),
        topSpeed = Math.Round(s.TopSpeed, 2),
    };

    public object Report() => new
    {
        error = _error,
        body = _bodyKind,
        bodyId = _bodyId,
        latitude = _lat,
        longitude = _lon,
        heldGapMetres = HeldGapMetres,
        boarding = _board ? new { evaRefusal = _evaRefusal, boardRefusal = _boardRefusal, boarded = _boarded, boardedAtSeconds = _boardedAt, frames = _boardFrames, heightBeforeMetres = Safe(_heightBefore), heightMinMetres = Safe(_heightMin), heightMaxMetres = Safe(_heightMax), radiusChangeMinMetres = Safe(_radiusMin - _radiusBefore), radiusChangeMaxMetres = Safe(_radiusMax - _radiusBefore), peakVerticalSpeed = Math.Round(_peakVertical, 4), firstFrames = _trace.ToArray() } : null,
        leftCraft = _left is not null ? LeftReport() : null,
        atRest = Describe(_rest),
        driving = Describe(_drive),
        allHeld = !Failed,
    };
}
