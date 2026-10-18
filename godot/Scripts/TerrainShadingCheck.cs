// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// The close-up terrain shading measurements of the harness <c>terrain</c> scenario (plan 316). On the highest ground 2 to 10 km outside the space-centre flatten
/// (the hills), the camera is put 2 m, 50 m and 2 km above the ground looking down and ahead, and five pictures are taken at each height:
/// <list type="number">
/// <item><c>lit</c>: the shading as drawn (detail textures and colour-map smoothing on); the frame time is recorded here;</item>
/// <item><c>before</c>: the colour map only, bilinear, no detail (the plan 261 look of the colour; the surface normals are the new relief ones in both, so this understates the
/// plan 261 loss of sharpness);</item>
/// <item><c>albedo</c>: the same shading with the colour as unlit emission, so lighting is out of the measurement;</item>
/// <item><c>albedo-smooth</c>: the colour map smoothed, no detail (isolates the smoothing's effect on the mean);</item>
/// <item><c>albedo-plain</c>: the colour map alone as emission (the control).</item>
/// </list>
/// Sharpness is the mean absolute difference between the luminance and its 3 x 3 box average over the ground region (display values 0..255). Colour agreement
/// compares the linear mean of the albedo picture's ground region against the colour map's linear mean at the ground points the region's pixels see (a ray
/// per grid cell of the region, cast through the drawn triangles).
/// </summary>
public sealed class TerrainShadingCheck
{
    public static readonly double[] HeightsMetres = { 2.0, 50.0, 2_000.0 };
    private static readonly double[] PitchDegrees = { 25.0, 35.0, 60.0 };

    private const double PointAboveMetres = 30.0;
    private const double RayStartAboveMetres = 3_000.0;
    private const double SettleTimeoutMs = 180_000;
    private const int MinSettleFrames = 10;
    private const int ModeFrames = 4;
    private const int FrameTimeFrames = 60;
    private const double AgreementTolerance = 0.03;

    private enum Phase { PointSettle, CameraSettle, Mode, Frames, Done }

    private static readonly (string Name, bool Albedo, bool Detail, bool Smoothing, double Yaw)[] Modes =
    {
        ("lit", false, true, true, 0.0),
        ("before", false, false, false, 0.0),
        // Four headings: a 2 m view sees only a few tiles of a 4 m texture, so one heading's mean carries sampling noise; the four are averaged.
        ("albedo-h0", true, true, true, 0.0),
        ("albedo-h90", true, true, true, 90.0),
        ("albedo-h180", true, true, true, 180.0),
        ("albedo-h270", true, true, true, 270.0),
        ("albedo-smooth", true, false, true, 0.0),
        ("albedo-plain", true, false, false, 0.0),
    };

    public sealed record ModeResult(
        string Mode, double Sharpness, double SharpnessRelative, double[] MeanLinear, double[]? ExpectedLinear, double[]? RelativeError,
        int RaysMissed, int RaysTotal, double? FrameMeanMs);

    public sealed record HeightResult(double HeightMetres, double HillLatitudeDegrees, double HillLongitudeDegrees, double GroundElevationMetres, List<ModeResult> Modes);

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly BodyElevationSampler _sampler;
    private readonly int _bodyId;
    private readonly double _radius;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly List<HeightResult> _results = new();
    private readonly List<double> _frameMs = new();

    private (double Lat, double Lon) _hill;
    private Image? _map;
    private Phase _phase = Phase.PointSettle;
    private double _phaseStartMs = Time.GetTicksMsec();
    private int _phaseFrames;
    private int _heightIndex;
    private int _modeIndex;
    private bool _groundFound;
    private Vector3 _groundLocal;
    private Vector3 _camLocal;
    private string? _error;

    public TerrainShadingCheck(
        BodyNodes bodies, OrbitCamera camera, BodyElevationSampler sampler, int bodyId, double radiusMetres, string outDir,
        Action<string> saveShot, Action<string> log)
    {
        _bodies = bodies;
        _camera = camera;
        _sampler = sampler;
        _bodyId = bodyId;
        _radius = radiusMetres;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
        _hill = ChooseHill();
    }

    public bool Done => _phase == Phase.Done;

    /// <summary>Plan 326: the ground is no longer the colour map (one flat land colour with a coast outline), so the map agreement of plan 316 is reported, not held; what is held is that the detail shows.</summary>
    public bool Failed => _error is not null
        || (_phase == Phase.Done && _results.Any(h => SharpnessGain(h) is not { } g || g < MinSharpnessGain));

    private const double MinSharpnessGain = 1.5;

    /// <summary>
    /// Plan 347: the floor under the <c>before</c> sharpness, in display units. Since plan 326 the ground colour is one flat colour and the mesh is smooth at 2 m and 50 m, so the
    /// <c>before</c> picture is perfectly uniform there (sharpness 0.000, a flat green plane in <c>terrain-shading-2m-before.png</c>); a ratio over zero is undefined and the held gain read
    /// "null" (plan 343 reported the scenario failing on exactly this). The gain is lit over the larger of <c>before</c> and this floor: 0.25 is a quarter of one display step of difference from the local mean (the noise floor of an 8-bit picture),
    /// so a lit picture at 0.375 or more still counts as detail that was not there.
    /// </summary>
    private const double SharpnessFloor = 0.25;

    private static double? SharpnessGain(HeightResult height)
    {
        var lit = height.Modes.FirstOrDefault(m => m.Mode == "lit")?.Sharpness;
        var before = height.Modes.FirstOrDefault(m => m.Mode == "before")?.Sharpness;
        return lit is { } l && before is { } b ? l / Math.Max(b, SharpnessFloor) : null;
    }

    /// <summary>Per-channel relative error of the linear mean over the four headings (the heading means against the map means at those headings), or null when a heading is missing.</summary>
    private static double[]? HeadingMeanError(HeightResult height)
    {
        var shots = height.Modes.Where(m => m.Mode.StartsWith("albedo-h") && m.ExpectedLinear is not null).ToList();
        if (shots.Count != 4)
            return null;
        return Enumerable.Range(0, 3).Select(c => shots.Average(m => m.MeanLinear[c]) / shots.Average(m => m.ExpectedLinear![c]) - 1.0).Select(v => Math.Round(v, 4)).ToArray();
    }

    public void Begin()
    {
        var material = _bodies.MaterialFor(_bodyId);
        _map = material?.AlbedoTexture?.GetImage();
        if (_map is null)
        {
            _error = "the home body has no colour map image";
            _phase = Phase.Done;
            return;
        }
        if (_map.IsCompressed())
            _map.Decompress();
        _map.Convert(Image.Format.Rgba8);
        StartHeight();
    }

    private Vector3 Local(double lat, double lon, double above) =>
        new Vector3(
            (float)(Math.Cos(lat) * Math.Sin(lon)), (float)Math.Sin(lat), (float)(-Math.Cos(lat) * Math.Cos(lon))) * (float)(_radius + above);

    private double Expected(double lat, double lon) => _sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var e) ? e : 0.0;

    private void StartHeight()
    {
        var elevation = Expected(_hill.Lat, _hill.Lon);
        _bodies.TerrainCameraOverrideBodyLocal = Local(_hill.Lat, _hill.Lon, elevation + PointAboveMetres);
        _camera.ClearFreeView();
        _groundFound = false;
        Next(Phase.PointSettle);
    }

    private void Next(Phase phase)
    {
        _phase = phase;
        _phaseFrames = 0;
        _phaseStartMs = Time.GetTicksMsec();
    }

    /// <summary>One frame; <paramref name="frameMs"/> is the main-thread time of the frame that just ran.</summary>
    public void Tick(double frameMs, TerrainNodes terrain, Action<bool, bool, bool, bool> setModes)
    {
        if (_phase == Phase.Done)
            return;
        _phaseFrames++;
        var elapsed = Time.GetTicksMsec() - _phaseStartMs;
        if (_phase is Phase.PointSettle or Phase.CameraSettle && elapsed > SettleTimeoutMs)
        {
            _error = $"terrain did not settle in phase {_phase} (pending {terrain.PendingChunkCount})";
            _phase = Phase.Done;
            return;
        }
        var root = _bodies.NodeFor(_bodyId);
        if (root is null)
        {
            _error = "no body node";
            _phase = Phase.Done;
            return;
        }

        switch (_phase)
        {
            case Phase.PointSettle:
                if (terrain.IsSettled && _phaseFrames >= MinSettleFrames)
                {
                    // The real ground under the hill point (the drawn triangles, not the sampler), then the camera above it.
                    var up = Local(_hill.Lat, _hill.Lon, 0.0).Normalized();
                    var elevation = Expected(_hill.Lat, _hill.Lon);
                    if (!terrain.TryRayCast(up * (float)(_radius + elevation + RayStartAboveMetres), -up, out var hit, out _))
                    {
                        _error = "no ground under the hill point";
                        _phase = Phase.Done;
                        return;
                    }
                    _groundLocal = hit;
                    PlaceCamera(root);
                    Next(Phase.CameraSettle);
                }
                break;
            case Phase.CameraSettle:
                PlaceCamera(root);
                if (terrain.IsSettled && _phaseFrames >= MinSettleFrames)
                {
                    _results.Add(new HeightResult(
                        HeightsMetres[_heightIndex], Math.Round(_hill.Lat * 180.0 / Math.PI, 5), Math.Round(_hill.Lon * 180.0 / Math.PI, 5),
                        Math.Round(_groundLocal.Length() - _radius, 2), new List<ModeResult>()));
                    _modeIndex = 0;
                    ApplyMode(setModes);
                    Next(Phase.Mode);
                }
                break;
            case Phase.Mode:
                PlaceCamera(root);
                if (_phaseFrames >= ModeFrames)
                {
                    if (_modeIndex <= 1)
                    {
                        _frameMs.Clear();
                        Next(Phase.Frames);
                    }
                    else
                    {
                        CaptureMode(root, null);
                        AdvanceMode(setModes);
                    }
                }
                break;
            case Phase.Frames:
                PlaceCamera(root);
                if (_phaseFrames > 1)
                    _frameMs.Add(frameMs);
                if (_frameMs.Count >= FrameTimeFrames)
                {
                    CaptureMode(root, _frameMs.Average());
                    AdvanceMode(setModes);
                }
                break;
        }
    }

    private void ApplyMode(Action<bool, bool, bool, bool> setModes)
    {
        var (_, albedo, detail, smoothing, _) = Modes[_modeIndex];
        setModes(true, albedo, detail, smoothing);
    }

    private void AdvanceMode(Action<bool, bool, bool, bool> setModes)
    {
        _modeIndex++;
        if (_modeIndex < Modes.Length)
        {
            ApplyMode(setModes);
            Next(Phase.Mode);
            return;
        }
        setModes(false, false, true, true);
        _heightIndex++;
        if (_heightIndex < HeightsMetres.Length)
        {
            StartHeight();
            return;
        }
        _bodies.TerrainCameraOverrideBodyLocal = null;
        _camera.ClearFreeView();
        Next(Phase.Done);
    }

    private Vector3 UpLocal() => _groundLocal.Normalized();

    private Vector3 EastLocal() => Vector3.Up.Cross(UpLocal()).Normalized();

    private void PlaceCamera(Node3D root)
    {
        var up = UpLocal();
        var east = EastLocal();
        var pitch = PitchDegrees[_heightIndex] * Math.PI / 180.0;
        _camLocal = _groundLocal + up * (float)HeightsMetres[_heightIndex];
        var yaw = Modes[Math.Min(_modeIndex, Modes.Length - 1)].Yaw * Math.PI / 180.0;
        var heading = east * (float)Math.Cos(yaw) + up.Cross(east) * (float)Math.Sin(yaw);
        var direction = heading * (float)Math.Cos(pitch) - up * (float)Math.Sin(pitch);
        _bodies.TerrainCameraOverrideBodyLocal = _camLocal;
        _camera.SetFreeView(root.ToGlobal(_camLocal), root.ToGlobal(_camLocal + direction * 100f), root.GlobalBasis * up);
    }

    /// <summary>The ground region of the picture: the middle 80 % across and the lower 40 % down (all ground at these views).</summary>
    private static (int X0, int X1, int Y0, int Y1) Region(int width, int height) =>
        (width / 10, width - width / 10, height * 6 / 10, height - height / 20);

    private void CaptureMode(Node3D root, double? frameMeanMs)
    {
        var mode = Modes[_modeIndex];
        var height = HeightsMetres[_heightIndex];
        var path = Path.Combine(_outDir, $"terrain-shading-{(int)height}m-{mode.Name}.png");
        _saveShot(path);
        var image = Image.LoadFromFile(path);
        image.Convert(Image.Format.Rgba8);
        var (x0, x1, y0, y1) = Region(image.GetWidth(), image.GetHeight());
        var w = image.GetWidth();
        var data = image.GetData();

        // Luminance of the region (display values) and the sharpness: mean |L - 3x3 mean|.
        var lum = new double[(x1 - x0) * (y1 - y0)];
        double[] sumLinear = new double[3];
        var rw = x1 - x0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var o = (y * w + x) * 4;
                double r = data[o], g = data[o + 1], b = data[o + 2];
                lum[(y - y0) * rw + (x - x0)] = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                sumLinear[0] += ToLinear(r / 255.0);
                sumLinear[1] += ToLinear(g / 255.0);
                sumLinear[2] += ToLinear(b / 255.0);
            }
        }
        var count = (double)lum.Length;
        double hf = 0.0, meanL = 0.0;
        var rh = y1 - y0;
        for (var y = 1; y < rh - 1; y++)
        {
            for (var x = 1; x < rw - 1; x++)
            {
                double avg = 0.0;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                        avg += lum[(y + dy) * rw + x + dx];
                avg /= 9.0;
                hf += Math.Abs(lum[y * rw + x] - avg);
            }
        }
        hf /= (rw - 2.0) * (rh - 2.0);
        meanL = lum.Average();
        var mean = new[] { sumLinear[0] / count, sumLinear[1] / count, sumLinear[2] / count };

        double[]? expected = null;
        double[]? error = null;
        var missed = 0;
        var total = 0;
        if (mode.Albedo)
        {
            expected = ExpectedMapMean(root, image.GetWidth(), image.GetHeight(), x0, x1, y0, y1, out missed, out total);
            error = new[] { mean[0] / expected[0] - 1.0, mean[1] / expected[1] - 1.0, mean[2] / expected[2] - 1.0 };
        }
        var result = new ModeResult(
            mode.Name, Math.Round(hf, 3), Math.Round(hf / Math.Max(meanL, 1e-6), 4), mean.Select(v => Math.Round(v, 4)).ToArray(),
            expected?.Select(v => Math.Round(v, 4)).ToArray(), error?.Select(v => Math.Round(v, 4)).ToArray(), missed, total,
            frameMeanMs is { } f ? Math.Round(f, 3) : null);
        _results[^1].Modes.Add(result);
        if (mode.Name == "albedo-h270" && HeadingMeanError(_results[^1]) is { } hm)
            _log($"[Periapsis.Godot] terrain shading {height:F0} m mean over four headings: error ({hm[0]:P1}, {hm[1]:P1}, {hm[2]:P1})");
        _log($"[Periapsis.Godot] terrain shading {height:F0} m {mode.Name}: sharpness {result.Sharpness:F3} ({result.SharpnessRelative:F4} of mean), mean linear "
            + $"({mean[0]:F4}, {mean[1]:F4}, {mean[2]:F4})"
            + (expected is null ? "" : $", map ({expected[0]:F4}, {expected[1]:F4}, {expected[2]:F4}), error ({error![0]:P1}, {error[1]:P1}, {error[2]:P1}), rays missed {missed}/{total}")
            + (frameMeanMs is { } fm ? $", frame {fm:F2} ms" : ""));
    }

    /// <summary>The colour map's linear mean over the ground the region's pixels see: a 24 x 12 grid of rays through the region, each looked up bilinearly in the map.</summary>
    private double[] ExpectedMapMean(Node3D root, int width, int height, int x0, int x1, int y0, int y1, out int missed, out int total)
    {
        var terrain = _bodies.TerrainFor(_bodyId)!;
        var sum = new double[3];
        var used = 0;
        missed = 0;
        total = 0;
        for (var gy = 0; gy < 12; gy++)
        {
            for (var gx = 0; gx < 24; gx++)
            {
                total++;
                var screen = new Vector2(x0 + (gx + 0.5f) * (x1 - x0) / 24f, y0 + (gy + 0.5f) * (y1 - y0) / 12f);
                var originGlobal = _camera.ProjectRayOrigin(screen);
                var directionGlobal = _camera.ProjectRayNormal(screen);
                var origin = root.ToLocal(originGlobal);
                var direction = (root.GlobalBasis.Inverse() * directionGlobal).Normalized();
                if (!terrain.TryRayCast(origin, direction, out var hit, out _))
                {
                    missed++;
                    continue;
                }
                var lat = Math.Asin(Math.Clamp(hit.Y / hit.Length(), -1.0, 1.0));
                var lon = Math.Atan2(hit.X, -hit.Z);
                var colour = SampleMap(lat, lon);
                sum[0] += ToLinear(colour.R);
                sum[1] += ToLinear(colour.G);
                sum[2] += ToLinear(colour.B);
                used++;
            }
        }
        if (used == 0)
            return new[] { double.NaN, double.NaN, double.NaN };
        return new[] { sum[0] / used, sum[1] / used, sum[2] / used };
    }

    /// <summary>Bilinear colour-map lookup (stored values) at a lat/lon, wrapping in u and clamping in v, texel centres at half-texel offsets as the sampler does.</summary>
    private Color SampleMap(double lat, double lon)
    {
        var (u, v) = EquirectMap.WrappedUv(lat, lon);
        var w = _map!.GetWidth();
        var h = _map.GetHeight();
        var fx = u * w - 0.5;
        var fy = v * h - 0.5;
        var ix = (int)Math.Floor(fx);
        var iy = (int)Math.Floor(fy);
        var tx = (float)(fx - ix);
        var ty = (float)(fy - iy);
        Color Texel(int x, int y) => _map.GetPixel(((x % w) + w) % w, Math.Clamp(y, 0, h - 1));
        var top = Texel(ix, iy).Lerp(Texel(ix + 1, iy), tx);
        var bottom = Texel(ix, iy + 1).Lerp(Texel(ix + 1, iy + 1), tx);
        return top.Lerp(bottom, ty);
    }

    private static double ToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private (double Lat, double Lon) ChooseHill()
    {
        var flatten = _sampler.SiteFlattens.FirstOrDefault(f => f.BodyId == _bodyId);
        var centreLat = flatten?.LatitudeRadians ?? 0.0;
        var centreLon = flatten?.LongitudeRadians ?? 0.0;
        var outer = flatten?.OuterRadiusMetres ?? 0.0;
        (double Lat, double Lon, double Elevation)? hill = null;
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
            }
        }
        return (hill!.Value.Lat, hill.Value.Lon);
    }

    public object Report()
    {
        double? Mean(int h, string mode) => _results.Count > h ? _results[h].Modes.FirstOrDefault(m => m.Mode == mode)?.Sharpness : null;
        return new
        {
            error = _error,
            hillLatitudeDegrees = Math.Round(_hill.Lat * 180.0 / Math.PI, 5),
            hillLongitudeDegrees = Math.Round(_hill.Lon * 180.0 / Math.PI, 5),
            agreementTolerance = AgreementTolerance,
            minSharpnessGain = MinSharpnessGain,
            sharpnessGain = _results.Select(SharpnessGain).ToArray(),
            heights = _results,
            headingMeanError = _results.Select(h => new { h.HeightMetres, error = HeadingMeanError(h) }).ToArray(),
            sharpnessLitOverBefore = _results.Select((r, i) => Mean(i, "before") is { } b && b > 0 ? Math.Round(Mean(i, "lit")!.Value / b, 3) : (double?)null).ToArray(),
        };
    }
}
