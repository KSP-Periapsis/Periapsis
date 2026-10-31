// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>atmosphere</c> (plan 283): the sky from the ground to space, read from the rendered picture. Run with
/// <c>-site pad</c> and a sun that is up (<c>-sun-elevation</c>; the default start is daylight). The camera is placed over the pad at 15 m, 5, 20, 40 and 70 km
/// (inside the air) and 150 km (above it), each time looking away from the sun at three pitches (45 degrees up, level, 10 degrees down: the heights and pitches
/// of the Unity head's <c>CaptureSky</c> set), then at the limb of the home body from 2.2 outer radii, at right angles to the sun. Each picture is saved
/// and read in three horizontal bands (top, middle, bottom third), mean display colour 0..1. The numbers the rules give for the same camera (the sky brightness
/// overhead, the star brightness, the sunlight colour) go beside them. Last, the frame cost with the sun's shadows off and on, at the default pad camera.
/// <para>Held values (sun at least 30 degrees up): the sky brightness falls with height and is 0 above the air; looking up at 15 m the top of the picture is
/// blue (blue over red); looking up from 150 km the sky is black with stars (some pixels lit, the mean below 0.05) and under a bright sky none show; the limb is
/// brighter on the lit side than on the dark one.</para>
/// </summary>
public sealed class AtmosphereCheck
{
    /// <summary>The scenario's own sun elevation when none is given (plan 283 measured at 70; plan 304 keeps it fixed instead of the start time's sun).</summary>
    public const double DefaultSunElevationDegrees = 70.0;

    /// <summary>Camera heights over the pad, metres. The last is above the top of the air.</summary>
    public static readonly double[] Heights = { 15.0, 5_000.0, 20_000.0, 40_000.0, 70_000.0, 150_000.0 };

    /// <summary>Pitch below the level, degrees, per view name: up 45, level, down 10 (the Unity set's own).</summary>
    public static readonly (string Name, double PitchDegrees)[] Views = { ("up", -45.0), ("level", 0.0), ("down", 10.0) };

    /// <summary>Distance of the limb camera from the body's centre, in outer radii.</summary>
    public const double LimbDistanceFactor = 2.2;

    private const int SettleFrames = 4;
    private const int FrameTimeFrames = 120;
    private const double BuildTimeoutMs = 240_000;

    private readonly SpaceCentreNodes _site;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera _camera;
    private readonly SunLight _sun;
    private readonly Hud _hud;
    private readonly AtmosphereNodes _atmosphere;
    private readonly Func<(Node3D? Node, double RadiusMetres, double OuterRatio)> _home;
    private readonly string _outDir;
    private readonly Func<Image> _grab;
    private readonly Action<string> _log;
    private readonly double _sunElevationHint;
    private readonly double _startMs = Time.GetTicksMsec();

    private readonly List<Dictionary<string, object?>> _cases = new();
    private readonly List<Dictionary<string, object?>> _limbs = new();
    private readonly List<double> _zeniths = new();
    private int _frames;
    private int _caseIndex;
    private bool _built;
    private bool _done;
    private bool _failed;
    private string? _error;
    private Dictionary<string, object?>? _report;
    private Dictionary<string, object?>? _frameTime;
    private int _frameTimePhase;
    private readonly List<double> _wallMs = new();
    private readonly List<double> _gpuMs = new();
    private readonly List<double> _cpuMs = new();
    private double _lastTick;
    private double _offWall, _offGpu, _offCpu;
    private readonly List<string> _failures = new();
    private readonly Dictionary<string, double[]> _topBands = new();
    private readonly Dictionary<string, int> _starPixels = new();

    public AtmosphereCheck(
        SpaceCentreNodes site, VesselNodes vessel, OrbitCamera camera, SunLight sun, Hud hud, AtmosphereNodes atmosphere,
        Func<(Node3D? Node, double RadiusMetres, double OuterRatio)> home, double sunElevationHint, string outDir, Func<Image> grab, Action<string> log)
    {
        _site = site;
        _vessel = vessel;
        _camera = camera;
        _sun = sun;
        _hud = hud;
        _atmosphere = atmosphere;
        _home = home;
        _sunElevationHint = sunElevationHint;
        _outDir = outDir;
        _grab = grab;
        _log = log;
    }

    /// <summary>True when the measurements are written.</summary>
    public bool Done => _done;

    /// <summary>True when a held value is outside its limit.</summary>
    public bool Failed => _failed || _error is not null;

    /// <summary>The scenario's JSON object.</summary>
    public object? Report() => _error is not null ? new { error = _error } : _report;

    /// <summary>One frame, after the nodes were posed.</summary>
    public void Tick()
    {
        _frames++;
        if (!_built)
        {
            if (_site.Done)
            {
                _built = true;
                _frames = 0;
                _hud.Visible = false;
            }
            else if (Time.GetTicksMsec() - _startMs > BuildTimeoutMs)
            {
                _error = $"the space centre did not finish building ({_site.FacilitiesBuilt} of {_site.FacilityCount})";
                _done = true;
            }
            return;
        }

        try
        {
            if (_caseIndex < Heights.Length * Views.Length + 1)
                TickSky();
            else
                TickFrameTime();
        }
        catch (Exception ex)
        {
            _error = $"{ex.GetType().Name}: {ex.Message}";
            _done = true;
        }
    }

    // ---- the sky ---------------------------------------------------------------------------------------------------------------------

    private bool _placed;

    private void TickSky()
    {
        var skyCases = Heights.Length * Views.Length;
        if (!_placed)
        {
            if (_caseIndex < skyCases)
                PlaceSky(Heights[_caseIndex / Views.Length], Views[_caseIndex % Views.Length]);
            else
                PlaceLimb();
            _placed = true;
            _frames = 0;
            return;
        }
        if (_frames < SettleFrames)
            return;

        var image = _grab();
        if (_caseIndex < skyCases)
        {
            var height = Heights[_caseIndex / Views.Length];
            var (view, pitch) = Views[_caseIndex % Views.Length];
            RecordSky(image, height, view, pitch);
        }
        else
        {
            RecordLimb(image);
            Finish();
        }
        _caseIndex++;
        _placed = false;
    }

    /// <summary>Plan 486: the star's centre in the Godot world (set by the boot; the sun-disc view aims at it).</summary>
    public Func<Vector3?>? StarWorld { get; set; }

    private Vector3 Up() => _camera.Up.Normalized();

    private void PlaceSky(double height, (string Name, double PitchDegrees) view)
    {
        var up = Up();
        var toSun = _sun.DirectionToSun;
        var horizontal = toSun - up * toSun.Dot(up);
        if (horizontal.LengthSquared() < 1e-6)
            throw new InvalidOperationException("the sun is straight overhead; the view needs a direction away from it");
        // Looking away from the sun: its glare stays out of the picture, so the bands read the sky itself.
        var away = (-horizontal).Normalized();
        // Plan 480: PERIAPSIS_ATMO_TOWARD_SUN=1 looks at the sun instead (a low sun's glint on the sea; the band checks are for the default away view and do not hold then).
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ATMO_TOWARD_SUN") == "1")
            away = horizontal.Normalized();
        var pitch = Mathf.DegToRad(view.PitchDegrees);
        var forward = away * Mathf.Cos(pitch) - up * Mathf.Sin(pitch);
        // Plan 486: PERIAPSIS_ATMO_AT_SUN=1 aims every view straight at the sun's disc (its angular size from space; the band checks do not hold then).
        var position = _vessel.Root.GlobalPosition + up * height;
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ATMO_AT_SUN") == "1")
            forward = StarWorld?.Invoke() is { } star ? (star - position).Normalized() : toSun.Normalized();
        _camera.SetFreeView(position, position + forward * 1000.0, up);
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ATMO_AT_SUN") == "1")
            _log($"[Periapsis.Godot] atmosphere sun view: star at {StarWorld?.Invoke()?.ToString() ?? "none"}, camera at {position}, far {_camera.Far:E2}, fov {_camera.Fov:F1}");
    }

    private void PlaceLimb()
    {
        var (node, radius, ratio) = _home();
        if (node is null || radius <= 0)
            throw new InvalidOperationException("no home body node");
        var outer = radius * ratio;
        var centre = node.GlobalPosition;
        var toSun = _sun.DirectionToSun;
        var side = toSun.Cross(Vector3.Up);
        if (side.LengthSquared() < 1e-4)
            side = Vector3.Right;
        side = side.Normalized();
        var position = centre + side * (outer * LimbDistanceFactor);
        _camera.SetFreeView(position, centre, Vector3.Up);
        _limbRadius = radius;
        _limbDistance = outer * LimbDistanceFactor;
    }

    private double _limbRadius, _limbDistance;

    private static double[] BandMean(Image image, int band)
    {
        var w = image.GetWidth();
        var h = image.GetHeight();
        var rgb = (Image)image.Duplicate();
        rgb.Convert(Image.Format.Rgb8);
        var data = rgb.GetData();
        var y0 = h * band / 3;
        var y1 = h * (band + 1) / 3;
        double r = 0, g = 0, b = 0;
        long n = 0;
        for (var y = y0; y < y1; y++)
        {
            var row = y * w * 3;
            for (var x = 0; x < w; x++)
            {
                r += data[row + x * 3];
                g += data[row + x * 3 + 1];
                b += data[row + x * 3 + 2];
                n++;
            }
        }
        return new[] { Math.Round(r / n / 255.0, 4), Math.Round(g / n / 255.0, 4), Math.Round(b / n / 255.0, 4) };
    }

    /// <summary>Pixels of the top third noticeably lit (display luminance above 0.08): the stars on a black sky.</summary>
    private static int LitPixelsTopThird(Image image)
    {
        var w = image.GetWidth();
        var h = image.GetHeight();
        var rgb = (Image)image.Duplicate();
        rgb.Convert(Image.Format.Rgb8);
        var data = rgb.GetData();
        var count = 0;
        for (var y = 0; y < h / 3; y++)
        {
            var row = y * w * 3;
            for (var x = 0; x < w; x++)
            {
                var lum = (0.2126 * data[row + x * 3] + 0.7152 * data[row + x * 3 + 1] + 0.0722 * data[row + x * 3 + 2]) / 255.0;
                if (lum > 0.08)
                    count++;
            }
        }
        return count;
    }

    private void RecordSky(Image image, double height, string view, double pitch)
    {
        var name = $"atmo-{(height / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}km-{view}.png";
        image.SavePng(System.IO.Path.Combine(_outDir, name));
        var top = BandMean(image, 0);
        var mid = BandMean(image, 1);
        var bottom = BandMean(image, 2);
        var lit = LitPixelsTopThird(image);
        var key = $"{height}:{view}";
        _topBands[key] = top;
        _starPixels[key] = lit;
        _cases.Add(new Dictionary<string, object?>
        {
            ["heightMetres"] = height,
            ["view"] = view,
            ["pitchBelowLevelDegrees"] = pitch,
            ["top"] = top,
            ["middle"] = mid,
            ["bottom"] = bottom,
            ["litPixelsTopThird"] = lit,
            ["zenithBrightness"] = Math.Round(_atmosphere.ZenithBrightness, 4),
            ["starExposure"] = Math.Round(_atmosphere.StarExposure, 4),
            ["sunlight"] = new[] { Math.Round(_atmosphere.Sunlight.X, 4), Math.Round(_atmosphere.Sunlight.Y, 4), Math.Round(_atmosphere.Sunlight.Z, 4) },
            ["shot"] = name,
        });
        if (view == "up")
            _zeniths.Add(_atmosphere.ZenithBrightness);
        _log($"[Periapsis.Godot] atmosphere {height / 1000.0:0.###} km {view}: top ({top[0]:F3}, {top[1]:F3}, {top[2]:F3}) middle ({mid[0]:F3}, {mid[1]:F3}, {mid[2]:F3}) "
            + $"zenith {_atmosphere.ZenithBrightness:F3}, stars {_atmosphere.StarExposure:F2}, lit top pixels {lit}");
    }

    /// <summary>Mean display colour of the thin ring just outside the planet's disc (1.01 to 1.10 of its radius on the picture), on each half of the picture.</summary>
    private static (double[] Left, double[] Right) RimMeans(Image image, double discRadiusPx)
    {
        var w = image.GetWidth();
        var h = image.GetHeight();
        var rgb = (Image)image.Duplicate();
        rgb.Convert(Image.Format.Rgb8);
        var data = rgb.GetData();
        var sums = new double[2][] { new double[3], new double[3] };
        var counts = new long[2];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var dx = x - w * 0.5;
                var dy = y - h * 0.5;
                var d = Math.Sqrt(dx * dx + dy * dy);
                if (d < discRadiusPx * 1.01 || d > discRadiusPx * 1.10)
                    continue;
                var half = dx < 0 ? 0 : 1;
                for (var c = 0; c < 3; c++)
                    sums[half][c] += data[(y * w + x) * 3 + c];
                counts[half]++;
            }
        }
        double[] Mean(int i) => counts[i] > 0
            ? new[] { Math.Round(sums[i][0] / counts[i] / 255.0, 4), Math.Round(sums[i][1] / counts[i] / 255.0, 4), Math.Round(sums[i][2] / counts[i] / 255.0, 4) }
            : new double[] { 0, 0, 0 };
        return (Mean(0), Mean(1));
    }

    private void RecordLimb(Image image)
    {
        var name = "atmo-limb.png";
        image.SavePng(System.IO.Path.Combine(_outDir, name));
        var fov = Mathf.DegToRad(_camera.Fov);
        var discPx = image.GetHeight() * 0.5 / Math.Tan(fov * 0.5) * Math.Tan(Math.Asin(_limbRadius / _limbDistance));
        var (left, right) = RimMeans(image, discPx);
        var litRight = right.Sum() >= left.Sum();
        var lit = litRight ? right : left;
        var dark = litRight ? left : right;
        _limbs.Add(new Dictionary<string, object?>
        {
            ["distanceOuterRadii"] = LimbDistanceFactor,
            ["discRadiusPixels"] = Math.Round(discPx, 1),
            ["rimLeft"] = left,
            ["rimRight"] = right,
            ["rimLit"] = lit,
            ["rimDark"] = dark,
            ["shot"] = name,
        });
        _log($"[Periapsis.Godot] atmosphere limb: lit rim ({lit[0]:F3}, {lit[1]:F3}, {lit[2]:F3}), dark rim ({dark[0]:F3}, {dark[1]:F3}, {dark[2]:F3}), disc {discPx:F0} px");
        _litRim = lit;
        _darkRim = dark;
    }

    private double[] _litRim = new double[3], _darkRim = new double[3];

    private void Finish()
    {
        // Held values, with the sun well up.
        var noon = _sunElevationHint >= 30.0;
        if (noon)
        {
            // The sky brightness overhead falls with height (the up views) and is 0 above the air.
            for (var i = 1; i < _zeniths.Count; i++)
            {
                if (_zeniths[i] > _zeniths[i - 1] + 1e-9)
                    Fail($"the zenith brightness rises from {Heights[i - 1] / 1000.0:0.###} km ({_zeniths[i - 1]:F3}) to {Heights[i] / 1000.0:0.###} km ({_zeniths[i]:F3})");
            }
            if (_zeniths.Count == Heights.Length && _zeniths[^1] > 1e-6)
                Fail($"the zenith brightness above the air is {_zeniths[^1]:F4}, not 0");
            // Plan 304: the ground sky is held against the shared rules for the sun this run has, not a fixed brightness.
            if (_zeniths.Count > 0 && _atmosphere.RulesZenithBrightness(Heights[0], _sunElevationHint) is { } expected)
            {
                if (expected < 0.1)
                    Fail($"the rules give a dark sky at the ground for the sun at {_sunElevationHint:0.#} degrees: zenith {expected:F3}");
                else if (Math.Abs(_zeniths[0] - expected) > 0.05 * expected + 0.01)
                    Fail($"the sky at the ground is {_zeniths[0]:F3}, the rules give {expected:F3} for the sun at {_sunElevationHint:0.#} degrees");
            }
            var ground = _topBands[$"{Heights[0]}:up"];
            if (!(ground[2] > ground[0] + 0.05))
                Fail($"looking up from the ground the sky is not blue: top ({ground[0]:F3}, {ground[1]:F3}, {ground[2]:F3})");
            var orbit = _topBands[$"{Heights[^1]}:up"];
            if (!(orbit.Max() < 0.05))
                Fail($"looking up from above the air the sky is not black: top ({orbit[0]:F3}, {orbit[1]:F3}, {orbit[2]:F3})");
            if (_starPixels[$"{Heights[^1]}:up"] < 20)
                Fail($"no stars from above the air: {_starPixels[$"{Heights[^1]}:up"]} lit pixels");
            if (_starPixels[$"{Heights[0]}:up"] > 0 && _topBands[$"{Heights[0]}:up"].Max() < 0.2)
                Fail("a dark sky at the ground");
            if (!(_litRim.Sum() > _darkRim.Sum() + 0.05))
                Fail($"the limb is not brighter on the lit side: lit {_litRim.Sum():F3}, dark {_darkRim.Sum():F3}");
        }
        _frameTimePhase = 0;
        _frames = 0;
        _caseIndex++;
    }

    private void Fail(string message)
    {
        _failed = true;
        _failures.Add(message);
        _log($"[Periapsis.Godot] atmosphere check FAILED: {message}");
    }

    // ---- the frame cost --------------------------------------------------------------------------------------------------------------

    private void TickFrameTime()
    {
        var now = Time.GetTicksUsec() / 1000.0;
        var rid = _camera.GetViewport().GetViewportRid();
        switch (_frameTimePhase)
        {
            case 0:
                // The default pad camera, the HUD back on, shadows off.
                _camera.ClearFreeView();
                _hud.Visible = true;
                _sun.Shadows = false;
                RenderingServer.ViewportSetMeasureRenderTime(rid, true);
                _wallMs.Clear();
                _gpuMs.Clear();
                _cpuMs.Clear();
                _frames = 0;
                _frameTimePhase = 1;
                break;
            case 1:
            case 3:
                // Frames to settle (shaders, shadow maps), then the measured ones.
                if (_frames > 30)
                {
                    _wallMs.Add(now - _lastTick);
                    _gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
                    _cpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
                }
                if (_wallMs.Count >= FrameTimeFrames)
                {
                    if (_frameTimePhase == 1)
                    {
                        _offWall = _wallMs.Average();
                        _offGpu = _gpuMs.Average();
                        _offCpu = _cpuMs.Average();
                        _sun.Shadows = true;
                        _wallMs.Clear();
                        _gpuMs.Clear();
                        _cpuMs.Clear();
                        _frames = 0;
                        _frameTimePhase = 3;
                    }
                    else
                    {
                        _frameTime = new Dictionary<string, object?>
                        {
                            ["frames"] = FrameTimeFrames,
                            ["shadowsOff"] = new Dictionary<string, object?> { ["wallMs"] = Math.Round(_offWall, 3), ["gpuMs"] = Math.Round(_offGpu, 3), ["cpuRenderMs"] = Math.Round(_offCpu, 3) },
                            ["shadowsOn"] = new Dictionary<string, object?>
                            {
                                ["wallMs"] = Math.Round(_wallMs.Average(), 3), ["gpuMs"] = Math.Round(_gpuMs.Average(), 3), ["cpuRenderMs"] = Math.Round(_cpuMs.Average(), 3),
                                ["shadowDistanceMetres"] = _sun.ShadowDistance,
                            },
                        };
                        _log($"[Periapsis.Godot] atmosphere frame time at the pad: shadows off wall {_offWall:F2} ms, gpu {_offGpu:F2} ms; on wall {_wallMs.Average():F2} ms, gpu {_gpuMs.Average():F2} ms");
                        _sun.Shadows = false;
                        WriteReport();
                    }
                }
                break;
        }
        _lastTick = now;
    }

    private void WriteReport()
    {
        _report = new Dictionary<string, object?>
        {
            ["note"] = "The camera over the pad looks away from the sun at three pitches per height; the bands are the mean display colour (0..1) of the top, middle and bottom third. The limb is the home body from 2.2 outer radii, at right angles to the sun.",
            ["sunElevationDegrees"] = _sunElevationHint,
            ["cases"] = _cases,
            ["limb"] = _limbs,
            ["shellCount"] = _atmosphere.ShellCount,
            ["frameTime"] = _frameTime,
            ["failures"] = _failures,
        };
        _done = true;
    }
}
