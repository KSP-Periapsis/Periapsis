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
/// The <c>bodylook</c> scenario (plan 339): the ground of any body that has terrain, as pictures only. A lit ground point is chosen (about 35 degrees from the
/// sub-solar point, so relief is lit from the side), and the camera is put 2 m, 1 km and 20 km above it looking at the ground ahead, perpendicular to the sun.
/// One picture per height, <c>look-&lt;body&gt;-&lt;height&gt;.png</c>, plus the mean and spread of the ground region's luminance (a numeric check that the ground is not flat).
/// </summary>
public sealed class BodyLookCheck
{
    public static readonly double[] HeightsMetres = { 2.0, 1_000.0, 20_000.0 };

    /// <summary>Plan 347: <c>-look-heights a,b,c</c> replaces <see cref="HeightsMetres"/> (and is not held to 15 % of the radius): a height past the terrain distance draws the far globe, which is not waited for.</summary>
    public double[]? CustomHeights { get; set; }

    private double[] Heights => CustomHeights ?? (NoTerrain ? GlobeHeightsRadii.Select(r => Math.Round(r * _radius)).ToArray() : HeightsMetres);

    /// <summary>Plan 1662: a body with no terrain (a gas giant) has no ground to stand on; its pictures are of the globe from these heights (times the radius): close over the
    /// cloud tops, low orbit with the limb, and far enough out to show rings. The camera looks at the centre, so these are always far-globe pictures.</summary>
    public static readonly double[] GlobeHeightsRadii = { 0.05, 0.4, 2.5 };

    private bool NoTerrain => !_sampler.HasTerrain(_bodyId);
    private static readonly double[] DefaultPitchDegrees = { 20.0, 25.0, 40.0 };

    /// <summary>Plan 351: <c>-look-pitches a,b,c</c> replaces the camera's downward pitch per picture (degrees; a small one looks toward the horizon, a negative one above it).</summary>
    public double[]? CustomPitches { get; set; }

    /// <summary>Plan 359: <c>-look-heading &lt;deg&gt;</c> (with <c>-look-lat/-look-lon</c>, where the sun is due east): the camera's compass heading, 0 north, 90 toward the sun, 270 away from it. Unset: perpendicular to the sun.</summary>
    public double? HeadingDegrees { get; set; }

    /// <summary>Plan 359: <c>-look-real-sun 1</c>: with <c>-look-lat/-look-lon</c> keep the real star as the sun (the light points at the star sphere, as in a flight) instead of the made-up sun. Heading is then compass, with 0 north.</summary>
    public bool RealSun { get; set; }


    private double[] PitchDegrees => CustomPitches ?? DefaultPitchDegrees;
    private const int StarBodyId = 1;
    private const int MinSettleFrames = 12;
    private const double SettleTimeoutMs = 120_000;
    private const double SunAngleDegrees = 35.0;

    private enum Phase { Wait, Settle, Done }

    private readonly BodyNodes _bodies;
    private readonly OrbitCamera _camera;
    private readonly BodyElevationSampler _sampler;
    private readonly int _bodyId;
    private readonly double _radius;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action<string> _log;
    private readonly Action<Vector3> _setSun;
    private readonly (double Lat, double Lon)? _at;
    private readonly double _sunElevation;

    /// <summary>Added to the picture names (<c>look-6-border-1000m.png</c>): lets one run's pictures be told from another's.</summary>
    public string Tag { set => _tag = value.Length == 0 ? "" : "-" + value; }

    private string _tag = "";
    private readonly List<object> _results = new();
    private Phase _phase = Phase.Wait;
    private double _phaseStartMs = Time.GetTicksMsec();
    private int _phaseFrames;
    private int _height;
    private Vector3 _ground;
    private bool _haveGround;
    private Vector3 _sunLocal = Vector3.Right;
    private string? _error;
    // Plan 372: PERIAPSIS_LOOK_AB=1 measures the far globe's GPU time alternating the standard material (the old look) and the relief shader, after each far-globe picture.
    private static readonly bool AbRequested = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_AB") == "1";
    private const int AbRounds = 4;
    private const int AbBlockFrames = 40;
    private const int AbSkipFrames = 10;
    private readonly HashSet<int> _abDone = new();
    private bool _abActive;
    private int _abFrame;
    private readonly List<double>[] _abGpu = { new(), new() };
    private readonly List<object> _abResults = new();

    private object? _alignment;
    private TerrainNodes.NormalStepStats? _normalSteps;
    private readonly List<object> _farNormalSteps = new();

    public BodyLookCheck(BodyNodes bodies, OrbitCamera camera, BodyElevationSampler sampler, int bodyId, double radiusMetres, string outDir, Action<string> saveShot, Action<string> log, Action<Vector3> setSun, (double Lat, double Lon)? at = null, double sunElevationDegrees = 40.0)
    {
        _at = at;
        _sunElevation = sunElevationDegrees;
        _setSun = setSun;
        _bodies = bodies;
        _camera = camera;
        _sampler = sampler;
        _bodyId = bodyId;
        _radius = radiusMetres;
        _outDir = outDir;
        _saveShot = saveShot;
        _log = log;
    }

    public bool Done => _phase == Phase.Done;
    public bool Failed => _error is not null;

    /// <summary>
    /// Plan 1499 measurement: the roughest place on a body, for the worst case of the level of detail. Every 1.5 degrees from 70 south to 70 north the elevation spread (standard deviation of nine
    /// samples, the point and eight around it at 5 km) is taken; with a biome key, only the points of that biome count (<c>rough</c>: any). Returns the point (radians) and logs it.
    /// </summary>
    public static (double Lat, double Lon)? FindRough(BodyElevationSampler sampler, BiomeCatalogue? biomes, int bodyId, double radius, string spec, Action<string> log)
    {
        var step = 1.5 * Math.PI / 180.0;
        var around = 5000.0 / radius;
        (double Lat, double Lon)? best = null;
        var bestSpread = -1.0;
        var bestElevation = 0.0;
        var any = spec.Equals("rough", StringComparison.OrdinalIgnoreCase);
        for (var lat = -70.0 * Math.PI / 180.0; lat <= 70.0 * Math.PI / 180.0; lat += step)
        {
            for (var lon = -Math.PI; lon < Math.PI; lon += step)
            {
                if (!any && (biomes?.Lookup(bodyId, lat, lon) is not { } biome || !biome.Attribute.Key.Equals(spec, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var values = new List<double>(9);
                for (var i = -1; i <= 1; i++)
                {
                    for (var j = -1; j <= 1; j++)
                    {
                        if (sampler.TryGetRenderElevationMetres(bodyId, lat + i * around, lon + j * around / Math.Max(Math.Cos(lat), 0.2), out var e))
                            values.Add(e);
                    }
                }
                if (values.Count < 9)
                    continue;
                var mean = values.Average();
                var spread = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Count);
                if (spread > bestSpread)
                {
                    bestSpread = spread;
                    best = (lat, lon);
                    bestElevation = values[4];
                }
            }
        }
        log($"[Periapsis.Godot] bodylook find '{spec}': {(best is { } b ? $"lat {b.Lat * 180 / Math.PI:F2} lon {b.Lon * 180 / Math.PI:F2} elevation {bestElevation:F0} m, spread {bestSpread:F0} m" : "none")}");
        return best;
    }

    // Plan 1499 measurement: frames of GPU time, triangles and chunk counts taken before each picture (PERIAPSIS_LOOK_MEASURE=1), summed in the report.
    private static readonly bool MeasureRequested = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_MEASURE") == "1";

    /// <summary>Plan 1499: measure the view (the <c>terrain-lod</c> scenario sets it; <c>PERIAPSIS_LOOK_MEASURE=1</c> does for bodylook).</summary>
    public bool MeasureView { get; set; } = MeasureRequested;

    /// <summary>Plan 1499: after the measured picture, take another with the horizon cull off and count the pixels that differ (they must not).</summary>
    public bool CullEquality { get; set; }

    /// <summary>Plan 1499: leave out the chunk-edge normal statistics (they read every drawn mesh back, every frame, which a timing run must not do).</summary>
    public bool SkipSeamStats { get; set; }

    /// <summary>Plan 1499: one measured picture, for the <c>terrain-lod</c> table.</summary>
    public sealed record ViewSample(
        string Picture, double HeightMetres, double GpuMedianMs, double GpuMeanMs, double CpuRenderMedianMs, double PrimitivesK, double DrawCalls, double ChunksDrawn, double ChunksInFrustum,
        double ChunksBelowHorizonDrawn, double ChunksCulled, double WaterInFrustum, double WaterCulled, double SpacingPxMedian, double SpacingPxMax, string Levels,
        long CullOffDifferentPixels = -1, int CullOffMaxChannelDifference = -1, double CullOffPrimitivesK = 0, double OccluderDepthMetres = 0,
        long CullOffWithWaterDifferentPixels = -1, int CullOffWithWaterMaxChannelDifference = -1, long NoiseFloorDifferentPixels = -1, int NoiseFloorMaxChannelDifference = -1);

    /// <summary>Plan 1499: the measured pictures of this check, in order.</summary>
    public List<ViewSample> Samples { get; } = new();

    private double _occluderDepth;
    private bool _eqCullWas = true;
    private int _eqStage;
    private int _eqFrames;
    private double _eqOffPrimitives;
    private readonly List<double> _mCulled = new(), _mWaterCulled = new(), _mDrawn = new();
    private const int MeasureWarmup = 30;
    private const int MeasureFrames = 90;
    private int _measureFrame;
    private readonly List<double> _mGpu = new(), _mCpu = new(), _mPrim = new(), _mCalls = new(), _mFrustum = new(), _mHorizon = new(), _mWater = new(), _mMedianPx = new(), _mMaxPx = new();
    private string _mLevels = "";
    private readonly List<object> _measurements = new();
    private int _bakeWaitFrames;
    private bool _measureDone;

    // Plan 1502: PERIAPSIS_LOOK_VARIANTS="a=0,b=1|c=2||" runs the measurement as several shader-parameter variants taken in turn inside one process (an empty entry is the unchanged shader), three rounds of
    // 15 settling and 45 measured frames each, so a GPU shared with other work drifts across all variants alike; the report gives each variant's median of its round medians.
    private static readonly string[] Variants = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_VARIANTS") is { Length: > 0 } variantText ? variantText.Split('|') : Array.Empty<string>();
    private const int VariantRounds = 4, VariantSettle = 12, VariantFrames = 48;
    private int _vSlot = -1, _vFrame;
    private readonly Dictionary<string, Variant> _vDefaults = new();
    private List<double>[]? _vGpu;

    private void ApplyVariant(string text)
    {
        if (_bodies.TerrainMaterialFor(_bodyId) is not { } material)
            return;
        foreach (var (name, value) in _vDefaults)
            material.SetShaderParameter(name, value);
        // Plan 1524: bake=0 draws every chunk with the full ground shader (the baked layers stay), bake=1 as the game does.
        _bodies.TerrainFor(_bodyId)?.Bake?.SetEnabled(true);
        foreach (var pair in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=');
            if (parts.Length != 2)
                continue;
            if (parts[0] == "bake")
            {
                _bodies.TerrainFor(_bodyId)?.Bake?.SetEnabled(parts[1] != "0");
                continue;
            }
            if (!_vDefaults.ContainsKey(parts[0]))
                _vDefaults[parts[0]] = material.GetShaderParameter(parts[0]);
            var two = parts[1].Split(':');
            if (two.Length == 2 && float.TryParse(two[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                && float.TryParse(two[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
                material.SetShaderParameter(parts[0], new Vector2(x, y));
            else if (float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                material.SetShaderParameter(parts[0], v);
        }
    }

    /// <summary>True when every variant has been measured (the picture is then taken with the unchanged shader).</summary>
    private bool MeasureVariants(TerrainNodes terrain)
    {
        if (terrain.Bake is { IsIdle: false } && _bakeWaitFrames < 1200)
        {
            _bakeWaitFrames++;
            return false;
        }
        _vGpu ??= Enumerable.Range(0, Variants.Length).Select(_ => new List<double>()).ToArray();
        var total = Variants.Length * VariantRounds;
        if (_vSlot < 0 || _vFrame >= VariantSettle + VariantFrames)
        {
            if (_vSlot >= 0)
                // The 20th percentile of the frames, not the median: other work on a shared GPU only ever adds time to a frame.
                _vGpu[_vSlot % Variants.Length].Add(_vSamples.OrderBy(x => x).ElementAt(_vSamples.Count / 5));
            _vSlot++;
            _vFrame = 0;
            _vSamples.Clear();
            if (_vSlot >= total)
            {
                ApplyVariant("");
                var rows = Variants.Select((text, i) => new { variant = text.Length == 0 ? "(unchanged)" : text, p20MedianOfRoundsMs = Math.Round(_vGpu[i].OrderBy(x => x).ElementAt(_vGpu[i].Count / 2), 2), p20MinMs = Math.Round(_vGpu[i].Min(), 2), roundsMs = _vGpu[i].Select(x => Math.Round(x, 2)).ToArray() }).ToArray();
                _measurements.Add(new { heightMetres = HeightAbove(), variants = rows, bakedDrawn = terrain.Bake is null ? -1 : terrain.BakedDrawn().Baked, bakeEligible = terrain.Bake is null ? -1 : terrain.BakedDrawn().Eligible, bakeSnowyBaked = terrain.Bake?.SnowyBaked ?? -1, bakeDroppedForLayers = terrain.Bake?.DroppedForLayers ?? -1, bakeRejectedChunks = terrain.Bake?.RejectedChunks ?? -1, bakeTotalBaked = terrain.Bake?.BakedTotal ?? -1, bakeWorkerSeconds = Math.Round((terrain.Bake?.BakeMillisecondsTotal ?? 0) / 1000.0, 1) });
                _log($"[Periapsis.Godot] bodylook measure {HeightAbove():F0} m: {System.Text.Json.JsonSerializer.Serialize(_measurements[^1])}");
                _vSlot = -1;
                _vGpu = null;
                return true;
            }
            ApplyVariant(Variants[_vSlot % Variants.Length]);
        }
        _vFrame++;
        if (_vFrame > VariantSettle)
            _vSamples.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(_camera.GetViewport().GetViewportRid()));
        return false;
    }

    private readonly List<double> _vSamples = new();

    private bool Measure(TerrainNodes terrain)
    {
        if (Variants.Length > 0)
            return MeasureVariants(terrain);
        var viewport = _camera.GetViewport();
        // The ground bake (plan 501) finishes a few seconds after a view settles: a measurement before that reads the full shader on chunks the game would draw baked.
        if (terrain.Bake is { IsIdle: false } && _bakeWaitFrames < 1200)
        {
            _bakeWaitFrames++;
            _measureFrame = 0;
            return false;
        }
        _measureFrame++;
        if (_measureFrame > MeasureWarmup)
        {
            var rid = viewport.GetViewportRid();
            _mGpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
            _mCpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
            _mPrim.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame));
            _mCalls.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame));
            if (viewport.GetCamera3D() is { } camera)
            {
                var v = terrain.ViewStats(camera, 8000.0, viewport.GetVisibleRect().Size.Y);
                _mFrustum.Add(v.InFrustum);
                _mHorizon.Add(v.InFrustumBelowHorizon);
                _mWater.Add(v.WaterInFrustum);
                _mCulled.Add(v.Culled);
                _mWaterCulled.Add(v.WaterCulled);
                _mDrawn.Add(v.Drawn);
                _occluderDepth = v.OccluderDepthMetres;
                _mMedianPx.Add(v.MedianVertexSpacingPixels);
                _mMaxPx.Add(v.MaxVertexSpacingPixels);
                _mLevels = $"drawn {v.Drawn}; in frustum by level [{v.VisibleLevels}]; index steps [{v.Steps}]";
            }
        }
        if (_measureFrame < MeasureWarmup + MeasureFrames)
            return false;
        double Med(List<double> l) => l.Count == 0 ? 0 : l.OrderBy(x => x).ElementAt(l.Count / 2);
        _measurements.Add(new
        {
            heightMetres = HeightAbove(), gpuMedianMs = Math.Round(Med(_mGpu), 2), gpuMeanMs = Math.Round(_mGpu.Average(), 2), cpuRenderMedianMs = Math.Round(Med(_mCpu), 2),
            primitivesVisible = Math.Round(Med(_mPrim)), drawCalls = Math.Round(Med(_mCalls)), chunksInFrustum = Med(_mFrustum), chunksBelowHorizon = Med(_mHorizon),
            waterChunksInFrustum = Med(_mWater), vertexSpacingPxMedian = Math.Round(Med(_mMedianPx), 1), vertexSpacingPxMax = Math.Round(Med(_mMaxPx), 1), levels = _mLevels,
            bakedDrawn = terrain.Bake is null ? -1 : terrain.BakedDrawn().Baked, bakeEligible = terrain.Bake is null ? -1 : terrain.BakedDrawn().Eligible, bakeWaitFrames = _bakeWaitFrames,
            bakeSnowyBaked = terrain.Bake?.SnowyBaked ?? -1, bakeDroppedForLayers = terrain.Bake?.DroppedForLayers ?? -1, bakeTotalBaked = terrain.Bake?.BakedTotal ?? -1,
            bakeRejectedChunks = terrain.Bake?.RejectedChunks ?? -1, bakeWorkerSeconds = Math.Round((terrain.Bake?.BakeMillisecondsTotal ?? 0) / 1000.0, 1),
        });
        Samples.Add(new ViewSample(
            $"look-{_bodyId}{_tag}-{(int)Heights[_height]}m.png", HeightAbove(), Math.Round(Med(_mGpu), 2), Math.Round(_mGpu.Average(), 2), Math.Round(Med(_mCpu), 2), Math.Round(Med(_mPrim) / 1000.0, 1),
            Math.Round(Med(_mCalls)), Med(_mDrawn), Med(_mFrustum), Med(_mHorizon), Med(_mCulled), Med(_mWater), Med(_mWaterCulled), Math.Round(Med(_mMedianPx), 1), Math.Round(Med(_mMaxPx), 1), _mLevels, OccluderDepthMetres: Math.Round(_occluderDepth)));
        _log($"[Periapsis.Godot] bodylook measure {HeightAbove():F0} m: {System.Text.Json.JsonSerializer.Serialize(_measurements[^1])}");
        _measureFrame = 0;
        _mGpu.Clear(); _mCpu.Clear(); _mPrim.Clear(); _mCalls.Clear(); _mFrustum.Clear(); _mHorizon.Clear(); _mWater.Clear(); _mMedianPx.Clear(); _mMaxPx.Clear();
        _mCulled.Clear(); _mWaterCulled.Clear(); _mDrawn.Clear();
        return true;
    }

    private static (double Lat, double Lon) LatLon(Vector3 unit) => (Math.Asin(Math.Clamp(unit.Y, -1f, 1f)), Math.Atan2(unit.X, -unit.Z));

    private Vector3 Up => _ground.Normalized();

    /// <summary>Plan 347: the picture heights above the ground, held to 15 % of the body's radius so a small body's terrain is still drawn there (it is drawn out to 1.17 radii).</summary>
    private double HeightAbove() => NoTerrain ? Heights[_height] : CustomHeights is null ? Math.Min(HeightsMetres[_height], 0.15 * _radius) : Heights[_height];

    /// <summary>True when the camera at this height is past the distance terrain is drawn at, so the far globe is what the picture shows.</summary>
    private bool FarGlobe() => NoTerrain || HeightAbove() > 0.17 * _radius + 1.17 * _sampler.MaximumProceduralElevationMetres(_bodyId) + 1.0;

    /// <summary>A point given by -look-lat / -look-lon (plan 343): the sun is placed from the point itself, <c>_sunElevation</c> degrees over the horizon toward the east, so the picture does not depend on the time of day.</summary>
    private Vector3 CustomSun()
    {
        var up = _haveGround ? Up : new Vector3((float)(Math.Cos(_at!.Value.Lat) * Math.Sin(_at.Value.Lon)), (float)Math.Sin(_at.Value.Lat), (float)(-Math.Cos(_at.Value.Lat) * Math.Cos(_at.Value.Lon)));
        var east = up.Cross(Vector3.Up).Normalized();
        var e = _sunElevation * Math.PI / 180.0;
        return up * (float)Math.Sin(e) + east * (float)Math.Cos(e);
    }

    /// <summary>
    /// Plan 1662: the default pitch made to see the ground on a small, rough body. The ground's own slope along the heading (over 2 % of the height, at least 20 m) is added (ground
    /// falling away ahead tilts the camera down by as much), and the pitch is kept 8 degrees below the horizon's dip at this height. On a large body both are a fraction of a degree;
    /// on Hale (6 km radius, 0 to 7.5 km of relief from its config) the fixed 20 to 40 degrees looked past the ground into space.
    /// </summary>
    private double GroundPitch(Vector3 up, Vector3 side, double pitch)
    {
        var height = HeightAbove();
        var groundRadius = (double)_ground.Length();
        var dip = Math.Acos(Math.Clamp(groundRadius / (groundRadius + height), -1.0, 1.0));
        var step = Math.Max(20.0, 0.02 * height);
        var ahead = (up * (float)groundRadius + side * (float)step).Normalized();
        var (lat, lon) = LatLon(ahead);
        var (lat0, lon0) = LatLon(up);
        if (_sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var eAhead) && _sampler.TryGetRenderElevationMetres(_bodyId, lat0, lon0, out var eHere))
            pitch -= Math.Atan2(eAhead - eHere, step);
        return Math.Clamp(Math.Max(pitch, dip + 8.0 * Math.PI / 180.0), -80.0 * Math.PI / 180.0, 85.0 * Math.PI / 180.0);
    }

    private void Place(Node3D root)
    {
        var up = Up;
        // Heading: horizontal, perpendicular to the sun, so the sun's side lights the relief.
        var side = up.Cross(_sunLocal).Normalized();
        if (side.LengthSquared() < 1e-6f)
            side = Vector3.Up.Cross(up).Normalized();
        if (HeadingDegrees is { } heading && _at is not null)
        {
            var east = up.Cross(Vector3.Up).Normalized();
            var north = east.Cross(up).Normalized();
            side = north * (float)Math.Cos(heading * Math.PI / 180.0) + east * (float)Math.Sin(heading * Math.PI / 180.0);
        }
        var pitch = PitchDegrees[Math.Min(_height, PitchDegrees.Length - 1)] * Math.PI / 180.0;
        if (CustomPitches is null)
            pitch = GroundPitch(up, side, pitch);
        var camLocal = _ground + up * (float)HeightAbove();
        var direction = side * (float)Math.Cos(pitch) - up * (float)Math.Sin(pitch);
        _bodies.TerrainCameraOverrideBodyLocal = camLocal;
        if (FarGlobe())
        {
            // Plan 347: an orbit-height picture looks at the body (the far globe), upright about the heading.
            _camera.SetFreeView(root.ToGlobal(camLocal), root.ToGlobal(Vector3.Zero), root.GlobalBasis * side);
            return;
        }
        _camera.SetFreeView(root.ToGlobal(camLocal), root.ToGlobal(camLocal + direction * 100f), root.GlobalBasis * up);
    }

    public void Tick()
    {
        if (_phase == Phase.Done)
            return;
        if (_abActive)
        {
            StepAb();
            return;
        }
        _phaseFrames++;
        var root = _bodies.NodeFor(_bodyId);
        var star = _bodies.NodeFor(StarBodyId);
        if (root is null || star is null)
        {
            Fail("no body or star node");
            return;
        }
        if (Time.GetTicksMsec() - _phaseStartMs > SettleTimeoutMs)
        {
            Fail($"did not settle in {_phase}");
            return;
        }
        _alignment ??= GlobeAlignment(root);
        _sunLocal = _at is null || RealSun ? root.ToLocal(star.GlobalPosition).Normalized() : CustomSun();

        if (!_haveGround)
        {
            // Pick the lit point: rotate the sub-solar direction away from the sun, about a horizontal axis, by SunAngleDegrees.
            var axis = _sunLocal.Cross(Vector3.Up);
            if (axis.LengthSquared() < 1e-6f)
                axis = Vector3.Right;
            var unit = _at is { } at
                ? new Vector3((float)(Math.Cos(at.Lat) * Math.Sin(at.Lon)), (float)Math.Sin(at.Lat), (float)(-Math.Cos(at.Lat) * Math.Cos(at.Lon)))
                : _sunLocal.Rotated(axis.Normalized(), (float)(SunAngleDegrees * Math.PI / 180.0));
            var (lat, lon) = LatLon(unit);
            var elevation = _sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var e) ? e : 0.0;
            _ground = unit * (float)(_radius + elevation);
            _haveGround = true;
            _log($"[Periapsis.Godot] bodylook: body {_bodyId} point lat {lat * 180 / Math.PI:F2} lon {lon * 180 / Math.PI:F2} elevation {elevation:F0} m");
        }
        Place(root);
        // PERIAPSIS_LOOK_PARAM=name=value,name=value: float shader parameters set on the terrain material (a switch to find what draws a line: debug_albedo=1 shows the colour without lighting, relief_on=0 the mesh normal alone).
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_PARAM") is { Length: > 0 } paramText && _bodies.TerrainMaterialFor(_bodyId) is { } paramMaterial)
        {
            foreach (var pair in paramText.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=');
                var two = parts.Length == 2 ? parts[1].Split(':') : Array.Empty<string>();
                if (two.Length == 2 && float.TryParse(two[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                    && float.TryParse(two[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
                    paramMaterial.SetShaderParameter(parts[0], new Vector2(x, y)); // name=a:b sets a vec2 (relief_fade=4000:16000)
                else if (parts.Length == 2 &&float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    paramMaterial.SetShaderParameter(parts[0], v);
            }
        }
        _setSun(_at is null || RealSun ? star.GlobalPosition - root.ToGlobal(_ground) : root.GlobalBasis * _sunLocal);
        var terrain = _bodies.TerrainFor(_bodyId);
        var globe = FarGlobe();
        if (!_bodies.ReliefSettled(_bodyId))
            return; // plan 372: the globe's relief maps are baked in the background and fade in
        if (globe || BodyNodes.ForceGlobe ? _phaseFrames < MinSettleFrames : (terrain is null || !terrain.IsSettled || _phaseFrames < MinSettleFrames))
            return;

        if (_phase == Phase.Wait && terrain is not null)
        {
            // Snap the ground to the drawn surface (a ray down through the triangles), then settle at the first height.
            var up = Up;
            var snapped = terrain.TryRayCast(up * (float)(_radius + 12_000.0), -up, out var hit, out _);
            _log($"[Periapsis.Godot] bodylook: ground snap {(snapped ? $"hit at {hit.Length() - _radius:F0} m" : "missed")}, sampled {_ground.Length() - _radius:F0} m");
            if (snapped)
                _ground = hit;
            _phase = Phase.Settle;
            _phaseFrames = 0;
            _phaseStartMs = Time.GetTicksMsec();
            return;
        }

        // Plan 1502: the measurement frames come before the normal-step statistics below (those walk every chunk, and ran on every measured frame).
        if (MeasureView && terrain is not null && !_measureDone && _eqStage == 0)
        {
            if (!Measure(terrain))
                return;
            _measureDone = true;
        }
        if (_height == 0 && terrain is not null && !SkipSeamStats)
        {
            if (_bodies.TerrainMaterialFor(_bodyId) is { } material)
                _log($"[Periapsis.Godot] bodylook: crater_edge {material.GetShaderParameter("crater_edge")}, look_a {material.GetShaderParameter("look_a")}, body_radius {material.GetShaderParameter("body_radius")}, lod_bias {material.GetShaderParameter("lod_bias")}");
            // The shading seam between chunks: the normals two chunks give the same edge position within the window, against neighbouring vertices of one chunk.
            _normalSteps = terrain.NormalSteps(_ground, 1000.0);
            _log($"[Periapsis.Godot] bodylook: chunk-edge normal steps within 1000 m: {_normalSteps}");
        }
        if (terrain is not null && HeightAbove() > 2000.0 && !SkipSeamStats)
        {
            // A camera high up sees the coarse chunks: the same measure over the ground it looks at (three times the height around the point).
            var radius = 3.0 * HeightAbove();
            var cross = new List<(Vector3 Position, double Degrees)>();
            var far = terrain.NormalSteps(_ground, radius, cross);
            // Where the strongest cross-level edge steps are in the picture (viewport pixels): the seam looked at is one of them or it is not a normal step.
            var onScreen = cross.Where(c => !_camera.IsPositionBehind(root.ToGlobal(c.Position))).Select(c => (Screen: _camera.UnprojectPosition(root.ToGlobal(c.Position)), c.Degrees))
                .Where(c => c.Screen.X >= 0 && c.Screen.Y >= 0 && c.Screen.X < 1152 && c.Screen.Y < 648).OrderByDescending(c => c.Degrees).Take(14).ToList();
            _log($"[Periapsis.Godot] bodylook: strongest cross-level edge steps on screen at {HeightAbove():F0} m: {string.Join(" ", onScreen.Select(c => $"({c.Screen.X:F0},{c.Screen.Y:F0}) {c.Degrees:F1}deg"))}");
            _farNormalSteps.Add(new { heightMetres = HeightAbove(), withinMetres = radius, steps = far });
            _log($"[Periapsis.Godot] bodylook: chunk-edge normal steps within {radius:F0} m: {far}");
        }
        var name = $"look-{_bodyId}{_tag}-{(int)Heights[_height]}m.png";
        var path = Path.Combine(_outDir, name);
        if (_eqStage == 0)
            _saveShot(path);
        if (CullEquality && terrain is not null && Samples.Count > 0)
        {
            // Plan 1499: the same view with the horizon cull off. The water's waves move with the engine's clock, so the exact comparison is of the terrain alone: the water hidden, a picture with the
            // cull on (A) and one with it off (B), every pixel must match. Then the water shown with the cull off (C) against the first picture: only the waves may differ (reported, with the largest difference).
            var terrainOnlyOn = Path.Combine(_outDir, name.Replace(".png", "-terrain-cull.png"));
            var terrainOnlyOff = Path.Combine(_outDir, name.Replace(".png", "-terrain-nocull.png"));
            var withWaterOff = Path.Combine(_outDir, name.Replace(".png", "-nocull.png"));
            if (_eqStage == 0)
            {
                _eqStage = 1;
                _eqFrames = 0;
                _eqCullWas = TerrainNodes.HorizonCullEnabled;
                terrain.SetWaterVisible(false);
                return;
            }
            if (_eqStage == 1)
            {
                if (++_eqFrames < 4)
                    return;
                _saveShot(terrainOnlyOn);
                _eqStage = 6;
                _eqFrames = 0;
                return;
            }
            if (_eqStage == 6)
            {
                // The noise floor: the same picture again a few frames later with the cull still on.
                if (++_eqFrames < 4)
                    return;
                _saveShot(terrainOnlyOn.Replace("-terrain-cull.png", "-terrain-cull2.png"));
                TerrainNodes.HorizonCullEnabled = false;
                _eqStage = 2;
                _eqFrames = 0;
                return;
            }
            if (_eqStage == 2)
            {
                if (++_eqFrames < 4)
                    return;
                _eqOffPrimitives = RenderingServer.ViewportGetRenderInfo(_camera.GetViewport().GetViewportRid(), RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame) / 1000.0;
                _saveShot(terrainOnlyOff);
                terrain.SetWaterVisible(true);
                _eqStage = 3;
                _eqFrames = 0;
                return;
            }
            if (_eqStage == 3)
            {
                if (++_eqFrames < 4)
                    return;
                _saveShot(withWaterOff);
                TerrainNodes.HorizonCullEnabled = _eqCullWas;
                _eqStage = 4;
                _eqFrames = 0;
                return;
            }
            if (_eqStage == 4 && ++_eqFrames < 3)
                return;
            if (_eqStage == 4)
            {
                var (different, maxDiff) = CountDifferentPixels(terrainOnlyOn, terrainOnlyOff);
                var (withWater, withWaterMax) = CountDifferentPixels(path, withWaterOff);
                var (noise, noiseMax) = CountDifferentPixels(terrainOnlyOn, terrainOnlyOn.Replace("-terrain-cull.png", "-terrain-cull2.png"));
                var s = Samples[^1];
                Samples[^1] = s with
                {
                    NoiseFloorDifferentPixels = noise, NoiseFloorMaxChannelDifference = noiseMax,
                    CullOffDifferentPixels = different, CullOffMaxChannelDifference = maxDiff, CullOffPrimitivesK = Math.Round(_eqOffPrimitives, 1),
                    CullOffWithWaterDifferentPixels = withWater, CullOffWithWaterMaxChannelDifference = withWaterMax,
                };
                _log($"[Periapsis.Godot] bodylook cull equality {name}: terrain alone {different} pixels differ (largest channel difference {maxDiff}); with the water {withWater} (largest {withWaterMax}); primitives with the cull off {_eqOffPrimitives:F1} k");
                _eqStage = 5;
            }
        }
        if (AbRequested && globe && !_abDone.Contains(_height))
        {
            _abDone.Add(_height);
            _abActive = true;
            _abFrame = 0;
            _abGpu[0].Clear();
            _abGpu[1].Clear();
            return;
        }
        // PERIAPSIS_LOOK_COMPARE=<picture>: how this picture differs from an earlier one of the same view (the moon's seam: the picture made with PERIAPSIS_CRATER_EDGE=0), and a picture of the differences times 16.
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_COMPARE") is { Length: > 0 } other && File.Exists(other))
        {
            var diff = ImageCompare.Compare(other, path, Path.Combine(_outDir, name.Replace(".png", "-diff.png")));
            _log($"[Periapsis.Godot] bodylook: {name} against {Path.GetFileName(other)}: {string.Join(", ", diff.Select(kv => $"{kv.Key} {kv.Value}"))}");
        }
        var image = Image.LoadFromFile(path);
        image.Convert(Image.Format.Rgba8);
        var w = image.GetWidth();
        var h = image.GetHeight();
        var data = image.GetData();
        double sum = 0.0, sumSq = 0.0;
        var count = 0;
        for (var y = h * 6 / 10; y < h - h / 20; y++)
        {
            for (var x = w / 10; x < w - w / 10; x++)
            {
                var o = (y * w + x) * 4;
                var l = (0.2126 * data[o] + 0.7152 * data[o + 1] + 0.0722 * data[o + 2]) / 255.0;
                sum += l;
                sumSq += l * l;
                count++;
            }
        }
        var mean = sum / count;
        var spread = Math.Sqrt(Math.Max(0.0, sumSq / count - mean * mean));
        _results.Add(new { picture = name, heightMetres = HeightAbove(), lumaMean = Math.Round(mean, 4), lumaSpread = Math.Round(spread, 4) });
        _height++;
        _measureDone = false;
        _bakeWaitFrames = 0;
        _eqStage = 0;
        _phaseFrames = 0;
        _phaseStartMs = Time.GetTicksMsec();
        if (_height >= Heights.Length)
        {
            _bodies.TerrainCameraOverrideBodyLocal = null;
            _camera.ClearFreeView();
            _phase = Phase.Done;
        }
    }

    /// <summary>Plan 1499: how many pixels of two same-sized pictures differ in any channel, and the largest channel difference.</summary>
    public static (long Different, int MaxChannel) CountDifferentPixels(string pathA, string pathB)
    {
        var a = Image.LoadFromFile(pathA);
        var b = Image.LoadFromFile(pathB);
        if (a is null || b is null || a.GetWidth() != b.GetWidth() || a.GetHeight() != b.GetHeight())
            return (-1, -1);
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        var da = a.GetData();
        var db = b.GetData();
        long different = 0;
        var max = 0;
        for (var p = 0; p < da.Length / 3; p++)
        {
            var m = 0;
            for (var c = 0; c < 3; c++)
                m = Math.Max(m, Math.Abs(da[p * 3 + c] - db[p * 3 + c]));
            if (m > 0)
                different++;
            max = Math.Max(max, m);
        }
        return (different, max);
    }

    private void StepAb()
    {
        // Blocks alternate old (0) then new (1); the first frames of a block are skipped (the material swap and the pipeline).
        var block = _abFrame / AbBlockFrames;
        var within = _abFrame % AbBlockFrames;
        var useNew = block % 2 == 1;
        if (within == 0)
            _bodies.SetGlobeShaderOn(_bodyId, useNew);
        if (within >= AbSkipFrames)
            _abGpu[useNew ? 1 : 0].Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewportRid()));
        _abFrame++;
        if (block < AbRounds * 2)
            return;
        _bodies.SetGlobeShaderOn(_bodyId, true);
        var old = _abGpu[0].Count == 0 ? 0.0 : _abGpu[0].Average();
        var now = _abGpu[1].Count == 0 ? 0.0 : _abGpu[1].Average();
        _log($"[Periapsis.Godot] bodylook: globe GPU time at {HeightAbove():F0} m, alternating {AbRounds} x {AbBlockFrames} frames: standard material {old:F3} ms, relief shader {now:F3} ms ({(old > 0 ? now / old : 0):F3} x)");
        _abResults.Add(new { heightMetres = HeightAbove(), standardMs = Math.Round(old, 3), reliefMs = Math.Round(now, 3), ratio = Math.Round(old > 0 ? now / old : 0, 3) });
        _abActive = false;
    }

    private Rid GetViewportRid() => _camera.GetViewport().GetViewportRid();

    private void Fail(string message)
    {
        _error = message;
        _phase = Phase.Done;
    }

    public object Report() => new { bodyLook = new { error = _error, body = _bodyId, results = _results, measurements = _measurements, chunkEdgeNormalSteps = _normalSteps, farChunkEdgeNormalSteps = _farNormalSteps, globeAlignment = _alignment, globeGpuAb = _abResults } };

    private static bool IsSea(Color c) => c.B >= c.G && c.B > c.R * 1.3f;

    /// <summary>
    /// Plan 349: the far globe's colour map against the elevation sampler's land and sea. For every vertex of the drawn sphere (position and UV straight from the mesh) the colour map's
    /// sea-or-land at the UV, shifted a quarter, half and three quarters of a turn and mirrored, is compared with the sampler at the vertex's own place (rows within 70 degrees of the
    /// equator: the poles are ice either way). The drawn mapping is the row with shift 0 and no mirror; the chunks' mapping (u = longitude / 2 pi + 0.5 on the sampler's longitude) is the control.
    /// </summary>
    /// <summary>
    /// Plan 1411: for a body whose land has no sea to score (a moon with flats), the correlation of the colour map's luminance with the sampler's height at every sphere vertex, for the map as the globe draws it
    /// and as the chunks read it, each moved by 0 to 15 sixteenths of a turn and mirrored or not. A registered map has its strongest correlation at shift 0, no mirror, in both rows.
    /// </summary>
    private void LogHeightColourCorrelation(Vector3[] vertices, Vector2[] uvs, Image image, StandardMaterial3D drawn)
    {
        var w = image.GetWidth();
        var h = image.GetHeight();
        var heights = new List<double>();
        var drawnUv = new List<(double U, double V)>();
        var chunkUv = new List<(double U, double V)>();
        for (var i = 0; i < vertices.Length; i++)
        {
            var (lat, lon) = LatLon(vertices[i].Normalized());
            if (Math.Abs(lat) > 70.0 * Math.PI / 180.0 || !_sampler.TryGetRenderElevationMetres(_bodyId, lat, lon, out var e))
                continue;
            heights.Add(e);
            drawnUv.Add((uvs[i].X * drawn.Uv1Scale.X + drawn.Uv1Offset.X, uvs[i].Y));
            chunkUv.Add((lon / (2.0 * Math.PI) + 0.5, 0.5 - lat / Math.PI));
        }
        if (heights.Count < 100)
            return;
        double Lum(double u, double v, bool flipU, bool flipV, double shift)
        {
            var uu = (((flipU ? 1.0 - u : u) + shift) % 1.0 + 1.0) % 1.0;
            var vv = flipV ? 1.0 - v : v;
            var c = image.GetPixel(Math.Clamp((int)(uu * w), 0, w - 1), Math.Clamp((int)(vv * h), 0, h - 1));
            return 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
        }
        double Pearson(List<(double U, double V)> uv, bool flipU, bool flipV, double shift)
        {
            var n = heights.Count;
            double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
            for (var i = 0; i < n; i++)
            {
                var a = heights[i];
                var b = Lum(uv[i].U, uv[i].V, flipU, flipV, shift);
                sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
            }
            var cov = sab / n - sa / n * sb / n;
            var den = Math.Sqrt(Math.Max(1e-18, (saa / n - sa * sa / n / n) * (sbb / n - sb * sb / n / n)));
            return cov / den;
        }
        var lums = new List<double>();
        double floorSum = 0, upSum = 0; int floorN = 0, upN = 0;
        for (var i = 0; i < heights.Count; i++)
        {
            var l = Lum(chunkUv[i].U, chunkUv[i].V, false, false, 0.0);
            lums.Add(l);
            if (heights[i] < 0.5) { floorSum += l; floorN++; } else { upSum += l; upN++; }
        }
        lums.Sort();
        _log($"[Periapsis.Godot] bodylook: floor (below 0.5 m) share {floorN / (double)heights.Count:F3}, mean luminance floor {floorSum / Math.Max(floorN, 1):F3} above {upSum / Math.Max(upN, 1):F3}; luminance p10 {lums[lums.Count / 10]:F3} p50 {lums[lums.Count / 2]:F3} p90 {lums[lums.Count * 9 / 10]:F3}; heights max {heights.Max():F0}");
        foreach (var (name, uv) in new[] { ("drawn", drawnUv), ("chunks", chunkUv) })
        {
            var rows = new List<(double R, string Label)>();
            for (var k = 0; k < 64; k++)
            {
                var flipU = (k & 1) != 0; var flipV = (k & 2) != 0; var shift = (k >> 2) / 16.0;
                rows.Add((Pearson(uv, flipU, flipV, shift), $"mirrorU={flipU} flipV={flipV} shift={shift:F4}"));
            }
            var asDrawn = rows[0].R;
            var best = rows.OrderByDescending(r => Math.Abs(r.R)).Take(3).ToList();
            _log($"[Periapsis.Godot] bodylook: height-colour correlation body {_bodyId} {name}: {heights.Count} points, unshifted {asDrawn:F4}; strongest " + string.Join("; ", best.Select(r => $"{r.R:F4} at {r.Label}")));
        }
    }

    private object? GlobeAlignment(Node3D root)
    {
        if (root.GetNodeOrNull<MeshInstance3D>("Sphere") is not { Mesh: SphereMesh mesh } node
            || _bodies.StandardMaterialFor(_bodyId) is not { AlbedoTexture: { } texture } standard)
        {
            _log($"[Periapsis.Godot] bodylook: globe alignment: body {_bodyId} has no sphere texture to score");
            return null;
        }
        var image = texture.GetImage();
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        var drawn = standard; // plan 372: the globe shader takes its UV transform from this material
        var arrays = mesh.GetMeshArrays();
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var w = image.GetWidth();
        var h = image.GetHeight();
        var shifts = new[] { 0.0, 0.25, 0.5, 0.75 };
        // 16 readings of the picture: u as drawn or mirrored, v as drawn or flipped, u moved by a turn fraction.
        var agree = new int[16];
        var control = new int[16];
        var n = 0;
        for (var i = 0; i < vertices.Length; i++)
        {
            var unit = vertices[i].Normalized();
            var (lat, lon) = LatLon(unit);
            if (Math.Abs(lat) > 70.0 * Math.PI / 180.0 || !_sampler.TryGetElevationMetres(_bodyId, lat, lon, out var elevation))
                continue;
            var land = elevation > 1.0;
            n++;
            var du = uvs[i].X * drawn.Uv1Scale.X + drawn.Uv1Offset.X; // the UV as the material draws it
            var cu = lon / (2.0 * Math.PI) + 0.5;                      // the chunks' UV
            for (var k = 0; k < 16; k++)
            {
                var flipU = (k & 1) != 0; var flipV = (k & 2) != 0; var shift = shifts[k >> 2];
                double V(double v) => flipV ? 1.0 - v : v;
                double U(double u0) => (((flipU ? 1.0 - u0 : u0) + shift) % 1.0 + 1.0) % 1.0;
                if (IsSea(image.GetPixel(Math.Clamp((int)(U(du) * w), 0, w - 1), Math.Clamp((int)(V(uvs[i].Y) * h), 0, h - 1))) != land)
                    agree[k]++;
                if (IsSea(image.GetPixel(Math.Clamp((int)(U(cu) * w), 0, w - 1), Math.Clamp((int)(V(0.5 - lat / Math.PI) * h), 0, h - 1))) != land)
                    control[k]++;
            }
        }
        var rows = new List<object>();
        for (var k = 0; k < 16; k++)
            rows.Add(new { mirroredU = (k & 1) != 0, flippedV = (k & 2) != 0, shiftTurns = shifts[k >> 2], drawn = Math.Round(agree[k] / (double)Math.Max(n, 1), 4), chunks = Math.Round(control[k] / (double)Math.Max(n, 1), 4) });
        var bestControl = Array.IndexOf(control, control.Max());
        LogHeightColourCorrelation(vertices, uvs, image, drawn);
        _log($"[Periapsis.Godot] bodylook: globe alignment body {_bodyId}: {n} vertices, as drawn {agree[0] / (double)Math.Max(n, 1):F4}, chunk mapping {control[0] / (double)Math.Max(n, 1):F4}, best chunk reading k={bestControl} {control[bestControl] / (double)Math.Max(n, 1):F4}");
        return new { vertices = n, drawnMaterialUvScale = standard.Uv1Scale.X, candidates = rows };
    }
}
