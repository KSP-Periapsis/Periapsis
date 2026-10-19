// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenarios <c>shadows</c> and <c>grass</c> (plan 280), taken from the rendered picture once the space centre is built.
/// Run with <c>-site pad</c>; the sun is up (a fresh world starts at the daylight UT). The scenarios are listed in <c>godot/README.md</c>.
/// <list type="bullet">
/// <item><b>shadows.</b> A cube stands on the open ground east of the pad (a stand-in for a building: the claim is about the sun's shadow map, not about
/// one mesh). For each camera distance (2, 10, 50 and 200 m from the cube) the camera is placed beside the shadow, looking down at it. The same ground
/// points are read with the sun's shadows off and on; their luminance ratio is the shadow: below <see cref="PresentRatio"/> the shadow is present. This is
/// done with the settings window's shadow distance at its default and again at 100 m, where 200 m must show none (the distance is respected) and the nearer
/// ones must still show theirs.</item>
/// <item><b>grass.</b> The pad shot with the HUD hidden: the share of green and of grey ground pixels in the band of ground in front of the camera.
/// Both must be present: grass between the buildings and tarmac on the paved areas. Every ground splat material must have its blend mask (the masks are
/// crunched textures).</item>
/// </list>
/// </summary>
public sealed partial class LookCheck
{
    /// <summary>A shadow reads when the lit ground is darkened to below this share of its unshadowed luminance.</summary>
    public const double PresentRatio = 0.88;

    /// <summary>The shadow distance the second pass of <c>shadows</c> sets, metres.</summary>
    public const double ShortShadowDistanceMetres = 100.0;

    /// <summary>The long shadow distance the third pass of <c>shadows</c> sets (plan 329), metres.</summary>
    public const double LongShadowDistanceMetres = 20000.0;

    /// <summary>The camera distances of <c>shadows</c>, metres.</summary>
    public static readonly double[] Distances = { 2.0, 10.0, 50.0, 200.0, 1500.0, 6000.0, 15000.0 };

    private const int SettleFrames = 4;

    /// <summary>Plan 373: a light fades over about 0.4 s (2.5 brightnesses a second), so a picture of a lamp that was just switched waits this many frames.</summary>
    private const int LightFadeFrames = 36;
    private const double BuildTimeoutMs = 240_000;

    private readonly string _scenario;
    private readonly SpaceCentreNodes _site;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera _camera;
    private readonly SunLight _sun;
    private readonly Hud _hud;
    private readonly DemoFreePlaySession _session;
    private readonly string _outDir;
    private readonly Func<Image> _grab;
    private readonly Action<string> _log;
    private readonly double _defaultShadowDistance;
    private readonly double _startMs = Time.GetTicksMsec();

    private int _frames;
    private bool _built;
    private bool _done;
    private string? _error;
    private bool _failed;
    private Dictionary<string, object?>? _report;

    // shadows
    private readonly List<Dictionary<string, object?>> _cases = new();
    private int _caseIndex;
    private int _casePhase;
    private MeshInstance3D? _cube;
    private double _cubeSize;
    private Vector2[] _samples = Array.Empty<Vector2>();
    private double[] _litLuminance = Array.Empty<double>();

    public LookCheck(
        string scenario, SpaceCentreNodes site, VesselNodes vessel, OrbitCamera camera, SunLight sun, Hud hud, DemoFreePlaySession session,
        string outDir, Func<Image> grab, Action<string> log)
    {
        _scenario = scenario;
        _site = site;
        _vessel = vessel;
        _camera = camera;
        _sun = sun;
        _hud = hud;
        _session = session;
        _outDir = outDir;
        _grab = grab;
        _log = log;
        _defaultShadowDistance = sun.ShadowDistance;
    }

    /// <summary>True when the scenario's measurements are written.</summary>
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
            if (_scenario == Harness.ShadowsScenario)
                TickShadows();
            else if (_scenario == Harness.GrassScenario)
                TickGrass();
            else if (_scenario == Harness.GrassColourScenario)
                TickGrassColour();
            else if (LightsScript)
                TickLightsScript();
            else if (_scenario == Harness.GearLightsScenario)
                TickGearLights();
            else if (_scenario == Harness.DecalFightScenario)
                TickDecalFight();
            else if (AnimScript)
                TickFacilityAnimation();
        }
        catch (Exception ex)
        {
            _error = $"{ex.GetType().Name}: {ex.Message}";
            _done = true;
        }
    }

    private Vector3 SiteUp() => (_site.SiteRoot.GlobalBasis * new Vector3(0, 0, -1)).Normalized();

    private Vector3 SiteEast() => (_site.SiteRoot.GlobalBasis * new Vector3(-1, 0, 0)).Normalized();

    private static double Luminance(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;

    /// <summary>Mean luminance of the 3 x 3 pixels around <paramref name="p"/>, or NaN when it is off the picture.</summary>
    private static double Sample(Image image, Vector2 p)
    {
        var x = (int)System.Math.Round(p.X);
        var y = (int)System.Math.Round(p.Y);
        if (x < 1 || y < 1 || x >= image.GetWidth() - 1 || y >= image.GetHeight() - 1)
            return double.NaN;
        double sum = 0;
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                sum += Luminance(image.GetPixel(x + dx, y + dy));
        return sum / 9.0;
    }

    // ---- shadows -------------------------------------------------------------------------------------------------------------------------

    private void TickShadows()
    {
        var passes = new[] { _defaultShadowDistance, ShortShadowDistanceMetres, LongShadowDistanceMetres };
        var perPass = Distances.Length;
        if (_caseIndex >= passes.Length * perPass)
        {
            FinishShadows(passes);
            return;
        }

        var limit = passes[_caseIndex / perPass];
        var distance = Distances[_caseIndex % perPass];
        switch (_casePhase)
        {
            case 0:
                _sun.Shadows = false;
                _sun.ShadowDistance = limit;
                PlaceCase(distance);
                _frames = 0;
                _casePhase = 1;
                break;
            case 1:
                if (_frames >= SettleFrames)
                {
                    ProjectSamples();
                    var off = _grab();
                    _litLuminance = _samples.Select(s => Sample(off, s)).ToArray();
                    _sun.Shadows = true;
                    _frames = 0;
                    _casePhase = 2;
                }
                break;
            case 2:
                if (_frames >= SettleFrames)
                {
                    var on = _grab();
                    var ratios = new List<double>();
                    for (var i = 0; i < _samples.Length; i++)
                    {
                        var lit = _litLuminance[i];
                        var shaded = Sample(on, _samples[i]);
                        if (!double.IsNaN(lit) && !double.IsNaN(shaded) && lit > 1e-4)
                            ratios.Add(shaded / lit);
                    }
                    var ratio = ratios.Count > 0 ? ratios.Average() : double.NaN;
                    var present = ratios.Count >= _samples.Length / 2 && ratio < PresentRatio;
                    // The shadow fades out over the last fifth of the distance: beyond the distance there is none, inside 80 % of it there must be one.
                    var mustBePresent = distance <= limit * 0.85;
                    var mustBeAbsent = distance > limit;
                    var pass = mustBePresent ? present : mustBeAbsent ? !present : true;
                    _failed |= !pass;
                    var name = $"shadows-{distance:F0}m-limit{limit:F0}m.png";
                    on.SavePng(System.IO.Path.Combine(_outDir, name));
                    _cases.Add(new Dictionary<string, object?>
                    {
                        ["distanceMetres"] = distance,
                        ["shadowDistanceMetres"] = limit,
                        ["cubeSideMetres"] = System.Math.Round(_cubeSize, 3),
                        ["samples"] = ratios.Count,
                        ["shadowedOverLitLuminance"] = double.IsNaN(ratio) ? null : System.Math.Round(ratio, 4),
                        ["presentBelow"] = PresentRatio,
                        ["shadowPresent"] = present,
                        ["expected"] = mustBePresent ? "present" : mustBeAbsent ? "absent" : "either (fade band)",
                        ["pass"] = pass,
                        ["shot"] = name,
                    });
                    _log($"[Periapsis.Godot] shadow at {distance:F0} m (distance setting {limit:F0} m): shadowed/lit {ratio:F3}, present {present}, expected {(mustBePresent ? "present" : mustBeAbsent ? "absent" : "either")}, pass {pass}");
                    RemoveCube();
                    _caseIndex++;
                    _casePhase = 0;
                }
                break;
        }
    }

    private Vector3 _shadowCentre;
    private Vector3 _shadowAlong;
    private Vector3 _shadowAcross;
    private double _shadowLength;

    private void PlaceCase(double distance)
    {
        var up = SiteUp();
        var east = SiteEast();
        var toSun = _sun.DirectionToSun;
        var sinE = toSun.Dot(up);
        if (sinE < 0.2)
            throw new InvalidOperationException($"the sun is {Mathf.RadToDeg(Mathf.Asin((float)sinE)):F1} degrees above the horizon; shadows need it up");
        var tanE = sinE / System.Math.Sqrt(1 - sinE * sinE);
        var along = (-(toSun - up * sinE)).Normalized();
        var across = up.Cross(along).Normalized();

        // Open ground east of the pad.
        var groundGuess = _vessel.Root.GlobalPosition + east * 60.0;
        Vector3 ground;
        if (_site.TryRayCast(groundGuess + up * 40.0, -up, out var hit, out _))
            ground = hit;
        else
            ground = groundGuess - up * _session.PadRestClearanceMetres;

        _cubeSize = System.Math.Clamp(distance / 20.0, 2.0, 400.0);
        _shadowLength = _cubeSize / tanE;
        _shadowAlong = along;
        _shadowAcross = across;
        _shadowCentre = ground + along * (_cubeSize * 0.5 + _shadowLength * 0.5);

        _cube = new MeshInstance3D
        {
            Name = "ShadowCube",
            Mesh = new BoxMesh { Size = new Vector3((float)_cubeSize, (float)_cubeSize, (float)_cubeSize) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.8f, 0.8f), Roughness = 0.9f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
        _site.SiteRoot.AddChild(_cube);
        _cube.GlobalPosition = ground + up * (_cubeSize * 0.5);
        // Axis-aligned in the site's own axes (the up of the site is one of them), so the cube stands square on the ground.

        var pitch = Mathf.DegToRad(40.0f);
        var camera = _shadowCentre + across * (distance * System.Math.Cos(pitch)) + up * (distance * System.Math.Sin(pitch));
        _camera.SetFreeView(camera, _shadowCentre, up);
    }

    private void ProjectSamples()
    {
        var list = new List<Vector2>();
        for (var i = -2; i <= 2; i++)
        {
            for (var j = -2; j <= 2; j++)
            {
                var p = _shadowCentre + _shadowAlong * (_shadowLength * 0.18 * j) + _shadowAcross * (_cubeSize * 0.18 * i);
                if (!_camera.IsPositionBehind(p))
                    list.Add(_camera.UnprojectPosition(p));
            }
        }
        _samples = list.ToArray();
    }

    private void RemoveCube()
    {
        _cube?.QueueFree();
        _cube = null;
    }

    private void FinishShadows(double[] passes)
    {
        _sun.Shadows = true;
        _sun.ShadowDistance = _defaultShadowDistance;
        _report = new Dictionary<string, object?>
        {
            ["note"] = "A cube on the ground east of the pad stands in for a building. For each camera distance and each shadow-distance setting the same ground points are read with the sun's shadows off and on.",
            ["sunDistanceSettingsMetres"] = passes,
            ["presentBelow"] = PresentRatio,
            ["cases"] = _cases,
        };
        _done = true;
    }

    // ---- grass ---------------------------------------------------------------------------------------------------------------------------

    private int _grassPhase;

    private void TickGrass()
    {
        switch (_grassPhase)
        {
            case 0:
            {
                // The pad shot of the site scenario: east of the pad, looking west past the craft to the assembly building.
                var up = SiteUp();
                var east = SiteEast();
                var vessel = _vessel.Root.GlobalPosition;
                _camera.SetFreeView(vessel + east * 140.0 + up * 22.0, vessel - east * 400.0 + up * 25.0, up);
                _frames = 0;
                _grassPhase = 1;
                break;
            }
            case 1:
                if (_frames < 20)
                    return;
                MeasureGrass();
                _grassPhase = 2;
                break;
        }
    }

    /// <summary>Green: the grass tint. Grey: tarmac. The tests are on ratios, so they hold in sun and shade.</summary>
    internal static (bool Green, bool Grey) Classify(Color c)
    {
        var r = c.R;
        var g = c.G;
        var b = c.B;
        var max = System.Math.Max(r, System.Math.Max(g, b));
        var min = System.Math.Min(r, System.Math.Min(g, b));
        if (max < 0.04f)
            return (false, false);
        var green = g > r * 1.10f && g > b * 1.25f;
        var grey = (max - min) < 0.08f * max;
        return (green, grey);
    }

    private void MeasureGrass()
    {
        var image = _grab();
        image.SavePng(System.IO.Path.Combine(_outDir, "grass-pad.png"));
        var w = image.GetWidth();
        var h = image.GetHeight();
        // The band of ground in front of the camera: below the buildings' feet, above the bottom edge, off the left and right edges.
        var y0 = (int)(h * 0.60);
        var y1 = (int)(h * 0.95);
        var x0 = (int)(w * 0.05);
        var x1 = (int)(w * 0.95);
        long total = 0, green = 0, grey = 0;
        for (var y = y0; y < y1; y += 2)
        {
            for (var x = x0; x < x1; x += 2)
            {
                var (isGreen, isGrey) = Classify(image.GetPixel(x, y));
                total++;
                if (isGreen) green++;
                if (isGrey) grey++;
            }
        }
        var greenShare = total > 0 ? (double)green / total : 0;
        var greySharePart = total > 0 ? (double)grey / total : 0;

        var splat = 0;
        var splatWithMask = 0;
        var flatGrey = 0;
        foreach (var mesh in _site.Meshes())
        {
            for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                var material = mesh.Mesh.SurfaceGetMaterial(s);
                if (material is ShaderMaterial shader && shader.ResourceName.Length > 0 && shader.Shader?.ResourceName == "GroundSplat")
                {
                    splat++;
                    if (shader.GetShaderParameter("mask_tex").VariantType == Variant.Type.Object)
                        splatWithMask++;
                }
                else if (material is StandardMaterial3D std && std.ResourceName.Length == 0
                         && System.Math.Abs(std.AlbedoColor.R - 0.62) < 1e-3 && System.Math.Abs(std.AlbedoColor.G - 0.62) < 1e-3 && System.Math.Abs(std.AlbedoColor.B - 0.62) < 1e-3)
                {
                    flatGrey++;
                }
            }
        }

        const double MinGreen = 0.20;
        const double MinGrey = 0.10;
        var pass = greenShare >= MinGreen && greySharePart >= MinGrey && splat > 0 && splat == splatWithMask && _site.TexturesUnavailable == 0;
        _failed |= !pass;
        _report = new Dictionary<string, object?>
        {
            ["bandOfPicture"] = new[] { x0, y0, x1, y1 },
            ["pixelsRead"] = total,
            ["greenShare"] = System.Math.Round(greenShare, 4),
            ["greyShare"] = System.Math.Round(greySharePart, 4),
            ["minGreenShare"] = MinGreen,
            ["minGreyShare"] = MinGrey,
            ["groundSplatSurfaces"] = splat,
            ["groundSplatSurfacesWithBlendMask"] = splatWithMask,
            ["flatFallbackGreySurfaces"] = flatGrey,
            ["texturesWithoutLoader"] = _site.TexturesUnavailable,
            ["pass"] = pass,
        };
        _log($"[Periapsis.Godot] grass: green {greenShare:P1}, grey {greySharePart:P1} of {total} ground pixels; {splatWithMask} of {splat} ground splat surfaces have their blend mask; {_site.TexturesUnavailable} textures without a loader");
        _done = true;
    }

    // ---- grasscolour (plan 356) ---------------------------------------------------------------------------------------------------------

    private int _gcView;
    private int _gcPhase;
    private Image? _gcWithSite;
    private readonly List<Dictionary<string, object?>> _gcViews = new();

    private static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);

    private static double[] Hsv(double r, double g, double b)
    {
        var max = System.Math.Max(r, System.Math.Max(g, b));
        var min = System.Math.Min(r, System.Math.Min(g, b));
        var d = max - min;
        double h = 0;
        if (d > 1e-9)
        {
            if (max == r) h = 60.0 * (((g - b) / d) % 6.0);
            else if (max == g) h = 60.0 * ((b - r) / d + 2.0);
            else h = 60.0 * ((r - g) / d + 4.0);
            if (h < 0) h += 360.0;
        }
        return new[] { System.Math.Round(h, 1), System.Math.Round(max <= 0 ? 0 : d / max, 3), System.Math.Round(max, 3) };
    }

    private static Dictionary<string, object?> Describe(double[] srgb, double count)
    {
        var lin = srgb.Select(SrgbToLinear).ToArray();
        var lum = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2];
        return new Dictionary<string, object?>
        {
            ["pixels"] = count,
            ["srgbMean"] = srgb.Select(v => System.Math.Round(v, 4)).ToArray(),
            ["linearMean"] = lin.Select(v => System.Math.Round(v, 4)).ToArray(),
            ["luminanceLinear"] = System.Math.Round(lum, 4),
            ["hueSatValue"] = Hsv(srgb[0], srgb[1], srgb[2]),
        };
    }

    /// <summary>Mean sRGB of an image over the pixels a mask holds.</summary>
    private static (double[] Mean, int Count) MeanOver(Image image, bool[] mask, int w, int h, int stride)
    {
        double r = 0, g = 0, b = 0;
        var n = 0;
        for (var y = 0; y < h; y += stride)
            for (var x = 0; x < w; x += stride)
                if (mask[y * w + x])
                {
                    var c = image.GetPixel(x, y);
                    r += c.R; g += c.G; b += c.B; n++;
                }
        return n == 0 ? (new double[3], 0) : (new[] { r / n, g / n, b / n }, n);
    }

    private void TickGrassColour()
    {
        var up = SiteUp();
        var east = SiteEast();
        var north = up.Cross(east).Normalized();
        var vessel = _vessel.Root.GlobalPosition;
        // (name, camera, target, frames to wait for the terrain to stream in)
        var views = new (string Name, Vector3 Cam, Vector3 Target, int Wait)[]
        {
            ("edge", vessel + north * 30.0 + up * 2.5 - east * 40.0, vessel + north * 30.0 + east * 250.0, 30),
            ("mid", vessel - east * 400.0 + up * 120.0, vessel + east * 100.0, 40),
            ("2km", vessel - east * 1400.0 + up * 1400.0, vessel, 60),
        };
        if (_gcView >= views.Length)
        {
            _report = new Dictionary<string, object?>
            {
                ["note"] = "Each view is rendered with the space-centre site shown and hidden. Grass pixels (green by the grass scenario's ratio test) of the shown picture that change when the site is hidden are read in both pictures: siteGrass is the splat grass, terrainSameSpot the terrain's colour at the same pixels, terrainGrassAll every green pixel of the hidden picture.",
                ["views"] = _gcViews,
            };
            _done = true;
            return;
        }
        var v = views[_gcView];
        switch (_gcPhase)
        {
            case 0:
                _site.SiteRoot.Visible = true;
                _camera.SetFreeView(v.Cam, v.Target, up);
                _frames = 0;
                _gcPhase = 1;
                break;
            case 1:
                if (_frames < v.Wait) return;
                _gcWithSite = _grab();
                _gcWithSite.SavePng(System.IO.Path.Combine(_outDir, $"grasscolour-{v.Name}-site.png"));
                _site.SiteRoot.Visible = false;
                _frames = 0;
                _gcPhase = 2;
                break;
            case 2:
            {
                if (_frames < 20) return;
                var hidden = _grab();
                hidden.SavePng(System.IO.Path.Combine(_outDir, $"grasscolour-{v.Name}-terrain.png"));
                _site.SiteRoot.Visible = true;
                var w = hidden.GetWidth();
                var h = hidden.GetHeight();
                var site = _gcWithSite!;
                var maskSite = new bool[w * h];
                var maskTerrain = new bool[w * h];
                for (var y = (int)(h * 0.25); y < (int)(h * 0.95); y++)
                {
                    for (var x = (int)(w * 0.05); x < (int)(w * 0.95); x++)
                    {
                        var a = site.GetPixel(x, y);
                        var b = hidden.GetPixel(x, y);
                        var differs = System.Math.Abs(a.R - b.R) + System.Math.Abs(a.G - b.G) + System.Math.Abs(a.B - b.B) > 0.03f;
                        if (Classify(a).Green && differs) maskSite[y * w + x] = true;
                        if (Classify(b).Green) maskTerrain[y * w + x] = true;
                    }
                }
                var (siteMean, siteN) = MeanOver(site, maskSite, w, h, 2);
                var (sameMean, sameN) = MeanOver(hidden, maskSite, w, h, 2);
                var (allMean, allN) = MeanOver(hidden, maskTerrain, w, h, 2);
                _gcViews.Add(new Dictionary<string, object?>
                {
                    ["view"] = v.Name,
                    ["siteGrass"] = Describe(siteMean, siteN),
                    ["terrainSameSpot"] = Describe(sameMean, sameN),
                    ["terrainGrassAll"] = Describe(allMean, allN),
                });
                _log($"[Periapsis.Godot] grasscolour {v.Name}: site grass srgb {siteMean[0]:F3},{siteMean[1]:F3},{siteMean[2]:F3} ({siteN} px); terrain same spot {sameMean[0]:F3},{sameMean[1]:F3},{sameMean[2]:F3}; terrain grass all {allMean[0]:F3},{allMean[1]:F3},{allMean[2]:F3} ({allN} px)");
                _gcView++;
                _gcPhase = 0;
                break;
            }
        }
    }

    // ---- decalfight (plan 312) ----------------------------------------------------------------------------------------------------------

    /// <summary>The camera distances of <c>decalfight</c>, metres.</summary>
    public static readonly double[] DecalDistances = { 2.0, 60.0, 400.0, 2000.0 };

    private const int DecalFrames = 60;
    private const double FlipThreshold = 0.06;

    private MeshInstance3D? _decalMesh;
    private Vector3 _decalCentre;
    private int _decalCase;
    private int _decalFrame;
    private Image? _decalPrev;
    private long _decalFlips;
    private long _decalPixels;
    private double _decalWithDecal;
    private readonly List<Dictionary<string, object?>> _decalResults = new();

    private static bool IsDecal(Material? m) => m?.ResourceName?.Contains("decal", StringComparison.OrdinalIgnoreCase) == true;

    private void TickDecalFight()
    {
        if (_decalMesh is null)
        {
            // The decal vertex nearest the vessel (the pad scorch): the camera looks at a point on a decal, so even 2 m away the view is full of it.
            var origin = _vessel.Root.GlobalPosition;
            var best = double.MaxValue;
            foreach (var mesh in _site.Meshes())
            {
                for (var sIdx = 0; sIdx < mesh.Mesh.GetSurfaceCount(); sIdx++)
                {
                    if (!IsDecal(mesh.Mesh.SurfaceGetMaterial(sIdx)) && !IsDecal(mesh.GetActiveMaterial(sIdx)))
                        continue;
                    var vertices = mesh.Mesh.SurfaceGetArrays(sIdx)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    foreach (var v in vertices)
                    {
                        var world = mesh.GlobalTransform * v;
                        var d = (world - origin).Length();
                        if (d > 3.0 && d < best) { best = d; _decalMesh = mesh; _decalCentre = world; }
                    }
                }
            }
            if (_decalMesh is null)
                throw new InvalidOperationException("no decal mesh in the space centre");
            _log($"[Periapsis.Godot] decalfight: decal {_decalMesh.Name}, nearest vertex {best:F1} m from the vessel");
            _frames = 0;
            _decalFrame = -SettleFrames;
            return;
        }
        var cases = DecalDistances.Length * 2;
        if (_decalCase >= cases)
        {
            FinishDecalFight();
            return;
        }
        var distance = DecalDistances[_decalCase / 2];
        var decalOn = _decalCase % 2 == 0;
        _decalMesh.Visible = decalOn;
        var up = SiteUp();
        var east = SiteEast();
        // 20 degrees above the horizon (grazing: the worst case), drifting sideways by a twentieth of a percent of the distance per frame.
        var drift = System.Math.Max(distance * 0.0005, 0.002) * System.Math.Max(_decalFrame, 0);
        var dir = (east * System.Math.Cos(0.35) + up * System.Math.Sin(0.35)).Normalized();
        var along = up.Cross(east).Normalized();
        _camera.SetFreeView(_decalCentre + dir * distance + along * drift, _decalCentre, up);
        if (_decalFrame < 0)
        {
            _decalFrame++;
            _decalPrev = null;
            return;
        }
        var image = _grab();
        var w = image.GetWidth();
        var h = image.GetHeight();
        if (_decalPrev is not null)
        {
            for (var y = h / 3; y < h * 2 / 3; y += 2)
            {
                for (var x = w / 3; x < w * 2 / 3; x += 2)
                {
                    _decalPixels++;
                    if (System.Math.Abs(Luminance(image.GetPixel(x, y)) - Luminance(_decalPrev.GetPixel(x, y))) > FlipThreshold)
                        _decalFlips++;
                }
            }
        }
        if (_decalFrame == DecalFrames / 2)
            image.SavePng(System.IO.Path.Combine(_outDir, $"decalfight-{distance:F0}m-{(decalOn ? "decal" : "nodecal")}.png"));
        _decalPrev = image;
        _decalFrame++;
        if (_decalFrame < DecalFrames)
            return;
        var rate = _decalPixels > 0 ? (double)_decalFlips / _decalPixels : 0;
        if (decalOn)
            _decalWithDecal = rate;
        else
        {
            // The decal's own flicker: what the drift changes with it drawn, over what the drift changes without it.
            var excess = System.Math.Max(0, _decalWithDecal - rate);
            var pass = excess < 0.002;
            _failed |= !pass;
            _decalResults.Add(new Dictionary<string, object?>
            {
                ["distanceMetres"] = distance,
                ["frames"] = DecalFrames,
                ["pixelsPerFrameRegion"] = _decalPixels / (DecalFrames - 1),
                ["flipRateWithDecal"] = System.Math.Round(_decalWithDecal, 5),
                ["flipRateWithoutDecal"] = System.Math.Round(rate, 5),
                ["excessFlipRate"] = System.Math.Round(excess, 5),
                ["maxExcess"] = 0.002,
                ["pass"] = pass,
            });
            _log($"[Periapsis.Godot] decalfight at {distance:F0} m: flips with decal {_decalWithDecal:P3}, without {rate:P3}, excess {excess:P3}, pass {pass}");
        }
        _decalCase++;
        _decalFrame = -SettleFrames;
        _decalPixels = 0;
        _decalFlips = 0;
        _decalPrev = null;
    }

    private void FinishDecalFight()
    {
        _decalMesh!.Visible = true;
        _report = new Dictionary<string, object?>
        {
            ["decalBiasMetres"] = DecalShader.BiasMetres,
            ["decalBiasPerMetre"] = DecalShader.BiasPerMetre,
            ["flipThreshold"] = FlipThreshold,
            ["cases"] = _decalResults,
        };
        _done = true;
    }

    // ---- gearlights ----------------------------------------------------------------------------------------------------------------------

    /// <summary>A lamp region reads as lit when its luminance is at least this (a black box reads about 0.02).</summary>
    public const double LampMinLuminance = 0.20;

    /// <summary>The ground ahead of a lamp is lit by it when its luminance with the light on is this many times the unlit ground.</summary>
    public const double GroundMinGain = 1.15;

    private int _gearLight;
    private int _gearPhase;
    private int _gearView;
    private double _wideGain = double.NaN, _wideGround = double.NaN, _wideGroundOff = double.NaN;
    private readonly List<Light3D> _gearLights = new();
    private readonly List<Dictionary<string, object?>> _gearResults = new();
    private Vector3 _lampWorld;
    private Vector3 _flareWorld;
    private Vector3 _groundWorld;
    private bool _groundHit;
    private double _lampOff, _flareOff, _groundOff;
    private bool _gearInit;
    private int _flareAdditive, _flareCount;

    private void TickGearLights()
    {
        if (!_gearInit)
        {
            _gearInit = true;
            foreach (var lights in _vessel.Lights)
            {
                if (lights is not null)
                    _gearLights.AddRange(lights.Lights);
            }
            if (_gearLights.Count == 0)
                throw new InvalidOperationException("the craft has no part with a ModuleLight light; run with -craft Ships/SPH/Aeris 4A.craft -site runway");
            _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, false);
            _frames = 0;
            return;
        }
        if (_gearLight >= _gearLights.Count)
        {
            FinishGearLights();
            return;
        }

        var light = _gearLights[_gearLight];
        switch (_gearPhase)
        {
            case 0:
                if (_frames < LightFadeFrames)
                    return;
                PlaceGearCamera(light, _gearView == 1);
                _frames = 0;
                _gearPhase = 1;
                break;
            case 1:
                if (_frames < LightFadeFrames)
                    return;
                var off = _grab();
                _lampOff = SampleRegion(off, _lampWorld);
                _flareOff = SampleRegion(off, _flareWorld);
                _groundOff = _groundHit ? SampleRegion(off, _groundWorld) : double.NaN;
                _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, true);
                _frames = 0;
                _gearPhase = 2;
                break;
            case 2:
                if (_frames < LightFadeFrames)
                    return;
                var on = _grab();
                var lamp = SampleRegion(on, _lampWorld);
                var flare = SampleRegion(on, _flareWorld);
                var ground = _groundHit ? SampleRegion(on, _groundWorld) : double.NaN;
                _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, false);
                _frames = 0;
                _gearPhase = 0;
                if (_gearView == 0)
                {
                    // The wide view: the pool of light on the runway ahead of the lamp.
                    _wideGround = ground;
                    _wideGroundOff = _groundOff;
                    _wideGain = _groundOff > 1e-4 ? ground / _groundOff : double.NaN;
                    on.SavePng(System.IO.Path.Combine(_outDir, $"gearlights-{_gearLight}-wide.png"));
                    _gearView = 1;
                    break;
                }

                // The close view: the lamp and its flare, from half a metre in front of the lamp.
                var lampOk = lamp >= LampMinLuminance || flare >= LampMinLuminance;
                var groundOk = _groundHit && _wideGain >= GroundMinGain;
                var name = $"gearlights-{_gearLight}-close.png";
                on.SavePng(System.IO.Path.Combine(_outDir, name));
                _failed |= !(lampOk && groundOk);
                _gearResults.Add(new Dictionary<string, object?>
                {
                    ["light"] = _gearLight,
                    ["part"] = PartNameOf(light),
                    ["lampLuminanceOn"] = Round(lamp),
                    ["lampLuminanceOff"] = Round(_lampOff),
                    ["flareLuminanceOn"] = Round(flare),
                    ["flareLuminanceOff"] = Round(_flareOff),
                    ["lampMinLuminance"] = LampMinLuminance,
                    ["groundAheadHit"] = _groundHit,
                    ["groundLuminanceOn"] = Round(_wideGround),
                    ["groundLuminanceOff"] = Round(_wideGroundOff),
                    ["groundGain"] = Round(_wideGain),
                    ["groundMinGain"] = GroundMinGain,
                    ["lampLit"] = lampOk,
                    ["groundLit"] = groundOk,
                    ["shots"] = new[] { $"gearlights-{_gearLight}-wide.png", name },
                });
                _log($"[Periapsis.Godot] gear light {_gearLight} ({PartNameOf(light)}): lamp {lamp:F3} (off {_lampOff:F3}), flare {flare:F3} (off {_flareOff:F3}); ground ahead {_wideGround:F3} (off {_wideGroundOff:F3}, gain {_wideGain:F2})");
                _gearLight++;
                _gearView = 0;
                break;
        }
    }

    private static double Round(double v) => double.IsNaN(v) ? double.NaN : System.Math.Round(v, 4);

    private string PartNameOf(Light3D light)
    {
        Node node = light;
        while (node.GetParent() is { } parent && parent != _vessel.Root)
            node = parent;
        var index = node is Node3D holder ? _vessel.PartNodes.ToList().IndexOf(holder) : -1;
        var frame = _session.CaptureFrame();
        return index >= 0 && frame.Vessels.Count > 0 && frame.Vessels[0].Parts is { } parts && index < parts.Count ? parts[index].PartName : node.Name;
    }

    private void PlaceGearCamera(Light3D light, bool close)
    {
        var up = SiteUp();
        var origin = light.GlobalPosition;
        var forward = (-light.GlobalBasis.Z).Normalized();
        // The lamp mesh and its flare: the meshes of the lamp object (the light node hangs under one of its children).
        Node root = light.GetParent()?.GetParent() ?? light;
        MeshInstance3D? lamp = null, flare = null;
        foreach (var mesh in MeshesUnder(root))
        {
            if (mesh.Mesh is null || mesh.Mesh.GetSurfaceCount() == 0)
                continue;
            var additive = mesh.Mesh.SurfaceGetMaterial(0) is BaseMaterial3D { BlendMode: BaseMaterial3D.BlendModeEnum.Add };
            if (additive) flare ??= mesh; else lamp ??= mesh;
        }
        _lampWorld = lamp is not null ? lamp.GlobalTransform * lamp.GetAabb().GetCenter() : origin;
        _flareWorld = flare is not null ? flare.GlobalTransform * flare.GetAabb().GetCenter() : _lampWorld;
        if (!close) _flareCount++;
        if (flare is not null && !close) _flareAdditive++;

        _groundHit = _site.TryRayCast(origin, forward, out _groundWorld, out _, "Runway");
        var side = up.Cross(forward).Normalized();
        if (close)
        {
            // Half a metre in front of the lamp, a little to the side and above, looking at it.
            _camera.SetFreeView(_lampWorld + forward * 0.5 + side * 0.15 + up * 0.15, _lampWorld, up);
            return;
        }
        // The wide view from the outer side of the part (away from the fuselage) and high, so the airframe does not hide the pool.
        var outward = (origin - _vessel.Root.GlobalPosition).Dot(side) >= 0 ? 1.0 : -1.0;
        var target = _groundHit ? (origin + _groundWorld) * 0.5 : origin + forward * 4.0;
        _camera.SetFreeView(target + side * (6.0 * outward) + up * 5.0, target, up);
    }

    private static IEnumerable<MeshInstance3D> MeshesUnder(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi)
                yield return mi;
            foreach (var deeper in MeshesUnder(child))
                yield return deeper;
        }
    }

    private double SampleRegion(Image image, Vector3 world)
    {
        if (_camera.IsPositionBehind(world))
            return double.NaN;
        var p = _camera.UnprojectPosition(world);
        double sum = 0;
        var n = 0;
        for (var dy = -3; dy <= 3; dy += 3)
        {
            for (var dx = -3; dx <= 3; dx += 3)
            {
                var v = Sample(image, p + new Vector2(dx, dy));
                if (!double.IsNaN(v))
                {
                    sum += v;
                    n++;
                }
            }
        }
        return n > 0 ? sum / n : double.NaN;
    }

    private void FinishGearLights()
    {
        var additive = _flareCount > 0 && _flareAdditive == _flareCount;
        _failed |= !additive;
        _report = new Dictionary<string, object?>
        {
            ["lightsMeasured"] = _gearResults.Count,
            ["flareMeshesAdditive"] = $"{_flareAdditive} of {_flareCount}",
            ["lampMinLuminance"] = LampMinLuminance,
            ["groundMinGain"] = GroundMinGain,
            ["lights"] = _gearResults,
        };
        _done = true;
    }
}
