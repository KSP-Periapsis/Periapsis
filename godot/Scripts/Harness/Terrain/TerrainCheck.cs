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
/// The harness <c>terrain</c> scenario's measurements (plan 261 block 4). Driven frame by frame by <see cref="Boot"/> after the
/// pad scenario's 3 s of sim time:
/// <list type="number">
/// <item>wait until the terrain at the pad has settled, then save <c>terrain-west.png</c> (pad, looking west);</item>
/// <item>record 180 frames of main-thread time with the terrain drawn (the steady-state frame time);</item>
/// <item>move the camera 20 km up and 20 km east of the pad, settle, save <c>terrain-high.png</c>;</item>
/// <item>for three known points, give the quadtree a camera 30 m above the point so the finest chunks are built there, settle,
/// cast a ray straight down through the drawn triangles and compare the hit radius with the sampler.</item>
/// </list>
/// </summary>
/// <remarks>
/// The three points are chosen from the sampler, so they are the same on every run with the same install: the centre of the
/// space-centre flatten (the levelled site), the highest drawn elevation in a ring 2 to 10 km outside the flatten (a hill off the
/// flatten), and the lowest in that ring (sea floor, a negative elevation). Their lat/lon go into the report.
/// <para><b>Tolerance.</b> The mesh is a linear interpolation between vertices spaced at most h apart, where h is
/// <see cref="FinestSpacingMetres"/> (the level-12 face-centre value; the spacing shrinks toward cube edges) doubled for every
/// level the hit chunk is short of the finest. The error of linear interpolation is at most
/// (h²/2)·|f″| per axis, so each point's tolerance is half the sum of the sampler's second differences along the two ground axes
/// at that spacing, plus 0.05 m for float32 vertex offsets. It is stated, not fitted: a hill or the procedural relief raises it
/// where the surface curves.</para>
/// </remarks>
public sealed class TerrainCheck
{
    /// <summary>Largest vertex spacing at the finest level: one level-12 cell at the face centre over 32 quads.</summary>
    public static readonly double FinestSpacingMetres = 2.0 / (1 << TerrainNodes.MaxLevel) / 32.0 * 600_000.0;

    private const int SteadyFrames = 180;

    /// <summary>A camera change reaches the quadtree on the next frame, so "settled" is not believed before this many frames.</summary>
    private const int MinSettleFrames = 10;
    private const double SettleTimeoutMs = 180_000;
    private const double PointHeightMetres = 30.0;
    private const double RayStartAboveMetres = 3_000.0;
    private const double FloatToleranceMetres = 0.05;

    private enum Phase { SettleWest, ShotWest, Frames, CoastSettle, CoastShot,SettleHigh, ShotHigh, ProbeHigh, SettleLow, ProbeLow, PointSettle, PointCast, Shading, Terraces, DiffOn, DiffOff, Done }

    public sealed record PointResult(
        string Name, double LatitudeDegrees, double LongitudeDegrees, double ExpectedMetres, double? MeasuredMetres,
        double? DiffMetres, double ToleranceMetres, bool Within, int HitLevel);

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly BodyElevationSampler _sampler;
    private readonly int _bodyId;
    private readonly double _radius;
    private readonly string _outDir;
    private readonly Func<(Vector3 Up, Vector3 East)> _padFrame;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly Action<bool> _probe;
    private readonly List<(string Name, double Lat, double Lon)> _points;
    private readonly List<double> _steadyMs = new();
    private readonly List<PointResult> _results = new();

    private Phase _phase = Phase.SettleWest;
    private double _phaseStartMs = Time.GetTicksMsec();
    private int _pointIndex;
    private int _phaseFrames;
    private double _settleWestSeconds = double.NaN;
    private double _settleHighSeconds = double.NaN;
    private double _uploadMaxMs;
    private int _padDrawn;
    private int _padCached;
    private int _padDeepest;
    private int _highDrawn;
    private int _highDeepest;
    private string? _error;
    private TerrainShadingCheck? _shading;
    private TerraceCheck? _terraces;
    private bool _shadingProbeOn;
    private int _crackPixels = -1;
    private int _silhouettePixels;
    private int _crackPixelsRidge = -1;
    private int _silhouettePixelsRidge;
    private int _lowDrawn;
    private int _lowDeepest;
    private List<(string Name, Vector3 Eye, Vector3 Target)>? _coastViews;
    private int _coastIndex;

    public TerrainCheck(
        BodyNodes bodies, OrbitCamera camera, BodyElevationSampler sampler, int bodyId, double radiusMetres, string outDir,
        Func<(Vector3 Up, Vector3 East)> padFrame, Action<string> saveShot, Action<string> log, Action<bool> probe)
    {
        _bodies = bodies;
        _camera = camera;
        _sampler = sampler;
        _bodyId = bodyId;
        _radius = radiusMetres;
        _outDir = outDir;
        _padFrame = padFrame;
        _saveShot = saveShot;
        _log = log;
        _probe = probe;
        _points = ChoosePoints();
    }

    /// <summary>
    /// <c>PERIAPSIS_COAST_VIEWS="name:eastKm,northKm,upKm:lookEastKm,lookNorthKm,lookUpKm;..."</c> (plan 1435): extra pictures <c>coast-&lt;name&gt;.png</c>
    /// from camera positions given relative to the pad (km east, north, up), taken between the steady frames and the 20 km view.
    /// </summary>
    private List<(string Name, Vector3 Eye, Vector3 Target)> CoastViews()
    {
        if (_coastViews is not null)
            return _coastViews;
        _coastViews = new();
        var text = System.Environment.GetEnvironmentVariable("PERIAPSIS_COAST_VIEWS");
        if (string.IsNullOrWhiteSpace(text))
            return _coastViews;
        var (up, east) = _padFrame();
        var north = up.Cross(east);
        Vector3 At(string s)
        {
            var p = s.Split(',').Select(v => (float)double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return (east * p[0] + north * p[1] + up * p[2]) * 1000f;
        }
        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split(':');
            _coastViews.Add((parts[0], At(parts[1]), At(parts[2])));
        }
        return _coastViews;
    }

    public bool Done =>_phase == Phase.Done;
    public bool Failed => _error is not null || (_phase == Phase.Done && (_results.Any(r => !r.Within) || _crackPixels != 0 || _crackPixelsRidge != 0 || _shading is { Failed: true } || _terraces is { Failed: true }));

    /// <summary>One frame. <paramref name="frameMs"/> is the main-thread time of the frame that just ran.</summary>
    public void Tick(double frameMs)
    {
        var terrain = _bodies.TerrainFor(_bodyId);
        if (terrain is null)
        {
            _error = "the home body has no terrain (no height map, or the camera is outside the terrain distance)";
            _phase = Phase.Done;
            return;
        }
        _uploadMaxMs = Math.Max(_uploadMaxMs, terrain.LastUploadMs);
        if (terrain.LastError is { } err)
        {
            _error = $"terrain build failed: {err.Message}";
            _phase = Phase.Done;
            return;
        }

        _phaseFrames++;
        var elapsedMs = Time.GetTicksMsec() - _phaseStartMs;
        if (_phase is Phase.SettleWest or Phase.SettleHigh or Phase.PointSettle && elapsedMs > SettleTimeoutMs)
        {
            _error = $"terrain did not settle within {SettleTimeoutMs / 1000:F0} s in phase {_phase} "
                + $"(pending {terrain.PendingChunkCount}, drawn {terrain.DrawnChunkCount})";
            _phase = Phase.Done;
            return;
        }

        switch (_phase)
        {
            case Phase.DiffOn:
                // The picture again once the view has settled (a probe or a camera change before it needs a few frames to reach the screen), then the full ground shader on every chunk.
                if (_phaseFrames >= 4)
                {
                    _saveShot(Path.Combine(_outDir, _diffName + ".png"));
                    terrain.Bake?.SetEnabled(false);
                    Next(Phase.DiffOff);
                }
                break;
            case Phase.DiffOff:
                // The picture with the full ground shader on every chunk (a few frames for the swap to reach the screen), then back to the baked ground.
                if (_phaseFrames >= 4)
                {
                    var onPath = Path.Combine(_outDir, _diffName + ".png");
                    var offPath = Path.Combine(_outDir, _diffName + "-nobake.png");
                    _saveShot(offPath);
                    _bakeDiffs[_diffName] = ImageCompare.Compare(onPath, offPath, Path.Combine(_outDir, _diffName + "-diff-x16.png"));
                    terrain.Bake?.SetEnabled(true);
                    var then = _diffThen;
                    _diffThen = null;
                    then?.Invoke();
                }
                break;
            case Phase.SettleWest:
                if (terrain.IsSettled && BakeSettled(terrain) && _phaseFrames >= MinSettleFrames)
                {
                    _settleWestSeconds = elapsedMs / 1000.0;
                    _padDrawn = terrain.DrawnChunkCount;
                    _padCached = terrain.CachedChunkCount;
                    _padDeepest = terrain.DeepestDrawnLevel;
                    _log($"[Periapsis.Godot] terrain settled at the pad in {_settleWestSeconds:F1} s: {_padDrawn} drawn, "
                        + $"{_padCached} cached, deepest level {_padDeepest}");
                    Next(Phase.ShotWest);
                }
                break;
            case Phase.ShotWest:
                _saveShot(Path.Combine(_outDir, "terrain-west.png"));
                if (BakeDiffOn)
                    BeginDiff("terrain-west", () => Next(Phase.Frames));
                else
                    Next(Phase.Frames);
                break;
            case Phase.Frames:
                // The first sample is the previous frame's time, which saved the screenshot; leave it out.
                if (_phaseFrames > 1)
                    _steadyMs.Add(frameMs);
                if (_steadyMs.Count >= SteadyFrames && CoastViews().Count > 0)
                {
                    _coastIndex = 0;
                    var first = CoastViews()[0];
                    _camera.SetFreeView(first.Eye, first.Target, _padFrame().Up);
                    Next(Phase.CoastSettle);
                }
                else if (_steadyMs.Count >= SteadyFrames)
                {
                    var (up, east) = _padFrame();
                    _camera.SetFreeView(up * 20_000.0 + east * 20_000.0, Vector3.Zero, up);
                    Next(Phase.SettleHigh);
                }
                break;
            case Phase.CoastSettle:
                if (terrain.IsSettled && BakeSettled(terrain) && _phaseFrames >= MinSettleFrames + 20)
                {
                    _saveShot(Path.Combine(_outDir, "coast-" + CoastViews()[_coastIndex].Name + ".png"));
                    Next(Phase.CoastShot);
                }
                break;
            case Phase.CoastShot:
                if (_phaseFrames >= 3)
                {
                    if (++_coastIndex < CoastViews().Count)
                    {
                        var view = CoastViews()[_coastIndex];
                        _camera.SetFreeView(view.Eye, view.Target, _padFrame().Up);
                        Next(Phase.CoastSettle);
                    }
                    else
                    {
                        var (up, east) = _padFrame();
                        _camera.SetFreeView(up * 20_000.0 + east * 20_000.0, Vector3.Zero, up);
                        Next(Phase.SettleHigh);
                    }
                }
                break;
            case Phase.SettleHigh:
                if (terrain.IsSettled && BakeSettled(terrain) && _phaseFrames >= MinSettleFrames)
                {
                    _settleHighSeconds = elapsedMs / 1000.0;
                    _highDrawn = terrain.DrawnChunkCount;
                    _highDeepest = terrain.DeepestDrawnLevel;
                    _log($"[Periapsis.Godot] terrain settled at 20 km in {_settleHighSeconds:F1} s: {_highDrawn} drawn, "
                        + $"deepest level {_highDeepest}");
                    Next(Phase.ShotHigh);
                }
                break;
            case Phase.ShotHigh:
                _saveShot(Path.Combine(_outDir, "terrain-high.png"));
                if (BakeDiffOn)
                {
                    BeginDiff("terrain-high", () =>
                    {
                        _probe(true);
                        Next(Phase.ProbeHigh);
                    });
                }
                else
                {
                    _probe(true);
                    Next(Phase.ProbeHigh);
                }
                break;
            case Phase.ProbeHigh:
                // Two frames for the background and the hidden backing to reach the screen, then count the pixels where nothing is drawn.
                if (_phaseFrames == 3)
                {
                    var probePath = Path.Combine(_outDir, "terrain-high-probe.png");
                    _saveShot(probePath);
                    (_crackPixels, _silhouettePixels) = CountCracks(probePath);
                    _log($"[Periapsis.Godot] terrain crack probe (20 km up): {_crackPixels} background pixels inside the silhouette of {_silhouettePixels}");
                }
                else if (_phaseFrames > 3)
                {
                    // The second view: 2.5 km up at the pad looking west over the hills, so the far ridges are seen at a grazing angle.
                    _probe(false);
                    var (up, east) = _padFrame();
                    _camera.SetFreeView(up * 2_500.0 + east * 3_000.0, -east * 30_000.0 - up * 500.0, up);
                    Next(Phase.SettleLow);
                }
                break;
            case Phase.SettleLow:
                if (terrain.IsSettled && BakeSettled(terrain) && _phaseFrames >= MinSettleFrames)
                {
                    _lowDrawn = terrain.DrawnChunkCount;
                    _lowDeepest = terrain.DeepestDrawnLevel;
                    _probe(true);
                    Next(Phase.ProbeLow);
                }
                break;
            case Phase.ProbeLow:
                if (_phaseFrames == 3)
                {
                    var probePath = Path.Combine(_outDir, "terrain-ridge-probe.png");
                    _saveShot(probePath);
                    (_crackPixelsRidge, _silhouettePixelsRidge) = CountCracks(probePath);
                    _log($"[Periapsis.Godot] terrain crack probe (ridge view): {_crackPixelsRidge} background pixels inside the silhouette of {_silhouettePixelsRidge}, {_lowDrawn} chunks, deepest level {_lowDeepest}");
                }
                else if (_phaseFrames > 3)
                {
                    _probe(false);
                    _saveShot(Path.Combine(_outDir, "terrain-ridge.png"));
                    void Continue()
                    {
                        _camera.ClearFreeView();
                        _pointIndex = 0;
                        BeginPoint();
                        Next(Phase.PointSettle);
                    }
                    if (BakeDiffOn)
                        BeginDiff("terrain-ridge", Continue);
                    else
                        Continue();
                }
                break;
            case Phase.PointSettle:
                if (terrain.IsSettled && _phaseFrames >= MinSettleFrames)
                    Next(Phase.PointCast);
                break;
            case Phase.Shading:
                _shading!.Tick(frameMs, terrain, SetShadingModes);
                if (_shading.Done)
                {
                    if (_shadingProbeOn)
                        _probe(false);
                    _shadingProbeOn = false;
                    _terraces = new TerraceCheck(_bodies, _camera, _sampler, _bodyId, _radius, _outDir, _saveShot, _log);
                    _terraces.Begin();
                    Next(Phase.Terraces);
                }
                break;
            case Phase.Terraces:
                _terraces!.Tick();
                if (_terraces.Done)
                    Next(Phase.Done);
                break;
            case Phase.PointCast:
                CastPoint(terrain);
                _pointIndex++;
                if (_pointIndex >= _points.Count)
                {
                    // Plan 316: the shading measurements, on the hills.
                    _shading = new TerrainShadingCheck(_bodies, _camera, _sampler, _bodyId, _radius, _outDir, _saveShot, _log);
                    _shading.Begin();
                    Next(_shading.Done ? Phase.Done : Phase.Shading);
                }
                else
                {
                    BeginPoint();
                    Next(Phase.PointSettle);
                }
                break;
        }
    }

    /// <summary>
    /// The crack metric (plan 296): in a probe shot (magenta background, backing sphere and shells hidden) every column's terrain starts at its
    /// topmost non-magenta pixel; the magenta pixels below that are holes in the terrain's silhouette. Returns (holes, silhouette pixels).
    /// </summary>
    private static (int Cracks, int Silhouette) CountCracks(string path)
    {
        var image = Image.LoadFromFile(path);
        if (image is null)
            return (-1, 0);
        int cracks = 0, silhouette = 0;
        for (var x = 0; x < image.GetWidth(); x++)
        {
            var seen = false;
            for (var y = 0; y < image.GetHeight(); y++)
            {
                var c = image.GetPixel(x, y);
                var background = c.R > 0.8f && c.G < 0.25f && c.B > 0.8f;
                if (!background)
                    seen = true;
                if (!seen)
                    continue;
                silhouette++;
                if (background)
                    cracks++;
            }
        }
        return (cracks, silhouette);
    }

    private void SetShadingModes(bool probeOn, bool albedoOnly, bool detail, bool smoothing)
    {
        if (probeOn != _shadingProbeOn)
        {
            _probe(probeOn);
            _shadingProbeOn = probeOn;
        }
        if (_bodies.TerrainMaterialFor(_bodyId) is { } material)
            TerrainShader.SetModes(material, albedoOnly, detail, smoothing);
        // Plan 501: the baked chunks' material follows the full one every few frames; a mode change is drawn from the next frame on.
        _bodies.TerrainFor(_bodyId)?.Bake?.Sync();
    }

    /// <summary>Plan 501: the terrain's ground bake has nothing queued or being made (true when there is none), so a picture shows the settled ground.</summary>
    private static bool BakeSettled(TerrainNodes terrain) => terrain.Bake?.IsIdle ?? true;

    private static readonly bool BakeDiffOn = System.Environment.GetEnvironmentVariable("PERIAPSIS_TERRAIN_BAKE_DIFF") == "1";
    private readonly Dictionary<string, object> _bakeDiffs = new();
    private string _diffName = "";
    private Action? _diffThen;

    /// <summary>Plan 501 (<c>PERIAPSIS_TERRAIN_BAKE_DIFF=1</c>): after the picture <paramref name="name"/>.png, the same view with the baked ground off (<paramref name="name"/>-nobake.png) and how they differ.</summary>
    private void BeginDiff(string name, Action then)
    {
        _diffName = name;
        _diffThen = then;
        Next(Phase.DiffOn);
    }

    private void Next(Phase phase)
    {
        _phase = phase;
        _phaseFrames = 0;
        _phaseStartMs = Time.GetTicksMsec();
    }

    /// <summary>The report object for <c>Harness.WriteReport</c>.</summary>
    public object Report()
    {
        var sorted = _steadyMs.OrderBy(x => x).ToList();
        double? mean = sorted.Count > 0 ? Math.Round(sorted.Average(), 3) : null;
        double? p95 = sorted.Count > 0 ? Math.Round(sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.95))], 3) : null;
        double? max = sorted.Count > 0 ? Math.Round(sorted.Max(), 3) : null;
        return new
        {
            maxLevel = TerrainNodes.MaxLevel,
            finestSpacingMetres = Math.Round(FinestSpacingMetres, 2),
            error = _error,
            padDrawnChunks = _padDrawn,
            padCachedChunks = _padCached,
            padDeepestLevel = _padDeepest,
            padSettleSeconds = double.IsFinite(_settleWestSeconds) ? Math.Round(_settleWestSeconds, 1) : (double?)null,
            highDrawnChunks = _highDrawn,
            highDeepestLevel = _highDeepest,
            highSettleSeconds = double.IsFinite(_settleHighSeconds) ? Math.Round(_settleHighSeconds, 1) : (double?)null,
            crackPixels = _crackPixels,
            silhouettePixels = _silhouettePixels,
            ridgeCrackPixels = _crackPixelsRidge,
            ridgeSilhouettePixels = _silhouettePixelsRidge,
            ridgeDrawnChunks = _lowDrawn,
            ridgeDeepestLevel = _lowDeepest,
            bakeDiffs = _bakeDiffs.Count == 0 ? null : _bakeDiffs,
            uploadMaxMs = Math.Round(_uploadMaxMs, 3),
            steadyFrames = sorted.Count,
            steadyFrameMeanMs = mean,
            steadyFrameP95Ms = p95,
            steadyFrameMaxMs = max,
            points = _results,
            shading = _shading?.Report(),
            terraces = _terraces?.Report(),
            allWithinTolerance = _results.Count == _points.Count && _results.All(r => r.Within),
            noCracks = _crackPixels == 0 && _crackPixelsRidge == 0,
        };
    }

    private void BeginPoint()
    {
        var (_, lat, lon) = _points[_pointIndex];
        var elevation = Expected(lat, lon);
        _bodies.TerrainCameraOverrideBodyLocal = Direction(lat, lon) * (_radius + elevation + PointHeightMetres);
    }

    private void CastPoint(TerrainNodes terrain)
    {
        var (name, lat, lon) = _points[_pointIndex];
        var expected = Expected(lat, lon);
        var direction = Direction(lat, lon);
        double? measured = null;
        var hitLevel = -1;
        if (terrain.TryRayCast(direction * (_radius + expected + RayStartAboveMetres), -direction, out var hit, out hitLevel))
            measured = hit.Length() - _radius;
        var tolerance = ToleranceAt(lat, lon, hitLevel >= 0 ? hitLevel : TerrainNodes.MaxLevel);
        double? diff = measured is { } m ? m - expected : null;
        var within = diff is { } d && Math.Abs(d) <= tolerance;
        _results.Add(new PointResult(
            name, Math.Round(lat * 180.0 / Math.PI, 6), Math.Round(lon * 180.0 / Math.PI, 6), Math.Round(expected, 3),
            measured is { } mm ? Math.Round(mm, 3) : null, diff is { } dd ? Math.Round(dd, 3) : null,
            Math.Round(tolerance, 3), within, hitLevel));
        _log($"[Periapsis.Godot] terrain height {name}: lat {lat * 180.0 / Math.PI:F5} lon {lon * 180.0 / Math.PI:F5} expected "
            + $"{expected:F3} m, measured {(measured is { } v ? v.ToString("F3") : "no hit")} m, tolerance {tolerance:F3} m, chunk level {hitLevel}, within {within}");
    }

    private double Expected(double lat, double lon) =>
        _sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var e) ? e : 0.0;

    /// <summary>Unit direction in the body's local Godot space for a sampler lat/lon: mesh space (cos lat sin lon, sin lat,
    /// cos lat cos lon) with Z negated, the terrain's one frame map.</summary>
    private static Vector3 Direction(double lat, double lon) =>
        new(Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat), -Math.Cos(lat) * Math.Cos(lon));

    private double ToleranceAt(double lat, double lon, int chunkLevel)
    {
        // The chunk the ray hit sets the vertex spacing: it doubles for every level the quadtree stopped short of the finest
        // (a camera above a hill or over the sea floor is far from the sea-level chunk centres the split rule measures to).
        var step = FinestSpacingMetres * (1 << (TerrainNodes.MaxLevel - chunkLevel)) / _radius;
        var cosLat = Math.Max(1e-6, Math.Cos(lat));
        var centre = Expected(lat, lon);
        var north = Math.Abs(Expected(lat + step, lon) - 2.0 * centre + Expected(lat - step, lon));
        var east = Math.Abs(Expected(lat, lon + step / cosLat) - 2.0 * centre + Expected(lat, lon - step / cosLat));
        return 0.5 * (north + east) + FloatToleranceMetres;
    }

    private List<(string, double, double)> ChoosePoints()
    {
        var flatten = _sampler.SiteFlattens.FirstOrDefault(f => f.BodyId == _bodyId);
        var centreLat = flatten?.LatitudeRadians ?? 0.0;
        var centreLon = flatten?.LongitudeRadians ?? 0.0;
        var outer = flatten?.OuterRadiusMetres ?? 0.0;

        (double Lat, double Lon, double Elevation)? hill = null;
        (double Lat, double Lon, double Elevation)? seabed = null;
        foreach (var distance in new[] { outer + 2_000.0, outer + 4_000.0, outer + 6_000.0, outer + 8_000.0, outer + 10_000.0 })
        {
            for (var bearing = 0; bearing < 24; bearing++)
            {
                var angle = bearing * Math.PI / 12.0;
                var lat = centreLat + distance / _radius * Math.Cos(angle);
                var lon = centreLon + distance / _radius * Math.Sin(angle) / Math.Max(1e-6, Math.Cos(centreLat));
                var elevation = Expected(lat, lon);
                if (hill is null || elevation > hill.Value.Elevation)
                    hill = (lat, lon, elevation);
                if (seabed is null || elevation < seabed.Value.Elevation)
                    seabed = (lat, lon, elevation);
            }
        }

        return new List<(string, double, double)>
        {
            ("site centre (levelled)", centreLat, centreLon),
            ("hill off the flatten", hill!.Value.Lat, hill.Value.Lon),
            ("sea floor", seabed!.Value.Lat, seabed.Value.Lon),
        };
    }
}
