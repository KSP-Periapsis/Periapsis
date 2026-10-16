// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>precision</c> scenario (plan 300): how much does the drawn world jitter, with the camera-local float32 snapshot or with float64 positions end to end?
/// Run on the pad (<c>-site pad</c>) and in a circular orbit (<c>-site orbit</c>, 600 km), once per <c>-precision</c> mode (<c>float</c>, <c>double</c>, <c>float-abs</c>, <c>double-abs</c>).
/// <para>
/// Two markers, both unlit and drawn without a depth test so no craft part hides them: one at a vertex of a part mesh (a child of the vessel root, the outermost vertex
/// along the world +X of the root) and one body-fixed ground point (a child of the home body's node; on the pad 8 m to the screen-right of the craft's root, in orbit the surface
/// point under the craft, re-anchored every frame). Three readings, each against an ideal computed here from the snapshot's float64 positions and the body's rotation angle:
/// (1) metres: the ground point and the vessel root against where they should be, and the vector between the markers against its ideal; (2) screen pixels, CPU: the same
/// vector error through <c>Camera3D.UnprojectPosition</c>; (3) screen pixels, GPU: the centroid of each marker in the rendered image (read back one frame late, so compared
/// with the projection of the frame before) against that projection. The centroid residual is the picture's real jitter: the CPU readings stop at the scene graph.
/// </para>
/// </summary>
public sealed class PrecisionCheck
{
    public const string Scenario = "precision";

    /// <summary>Scenario seconds before the measurement starts (the craft settles on the pad; the orbit is a rails coast).</summary>
    public const double SettleSeconds = 2.0;

    /// <summary>Frames measured. The scenario ends right after.</summary>
    public static int MeasureFrames { get; set; } = 240;

    public static double ScenarioSeconds => SettleSeconds + (MeasureFrames + 2) * Harness.FixedStepSeconds;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private const double MarkerPixelRadius = 7.0;
    private const double SearchPixelRadius = 24.0;

    private readonly VesselNodes _vessel;
    private readonly OrbitCamera _camera;
    private readonly Func<int, Node3D?> _bodyNode;
    private readonly int _bodyId;
    private readonly string _mode;
    private readonly string _site;
    private readonly bool _readback;
    private readonly Func<Image> _getImage;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;

    private MeshInstance3D? _vesselMarker;
    private MeshInstance3D? _groundMarker;
    private Node3D? _body;
    private Vector3 _groundLocal;
    private readonly bool _orbit;
    private int _measured;
    private double _surfaceRadius;

    private readonly List<double> _groundErr = new(), _vesselErr = new(), _relErr = new(), _relPx = new(), _poseMs = new();
    private readonly List<Vector2> _residualVessel = new(), _residualGround = new();
    private readonly List<Vector2> _residualRel = new(), _rawGroundMinusPart = new();
    private Vector2? _prevVesselPx, _prevGroundPx;
    private bool _shotSaved;
    private double _sceneOriginMetres, _vesselFromSceneOriginMetres;
    private int _missedVessel, _missedGround;

    public bool Failed { get; private set; }

    public PrecisionCheck(VesselNodes vessel, OrbitCamera camera, Func<int, Node3D?> bodyNode, int bodyId, string mode, string site, bool readback,
        Func<Image> getImage, Action<string> saveShot, string outDir)
    {
        _vessel = vessel;
        _camera = camera;
        _bodyNode = bodyNode;
        _bodyId = bodyId;
        _mode = mode;
        _site = site;
        _readback = readback;
        _getImage = getImage;
        _saveShot = saveShot;
        _outDir = outDir;
        _orbit = site == "orbit";
    }

    /// <summary>The time the frame's pose took (the transforms the snapshot becomes), recorded once the measurement runs.</summary>
    public void RecordPose(double seconds, double milliseconds)
    {
        if (seconds >= SettleSeconds && _measured < MeasureFrames)
            _poseMs.Add(milliseconds);
    }

    public void Sample(double seconds, RenderFrameSnapshot frame)
    {
        if (seconds < SettleSeconds || _measured >= MeasureFrames || frame.Vessels.Count == 0)
            return;
        _body ??= _bodyNode(_bodyId);
        if (_body is null)
            return;
        RenderBodySnapshot? home = null;
        foreach (var b in frame.Bodies)
        {
            if (b.Id == _bodyId)
                home = b;
        }
        if (home is not { } hb)
            return;
        var vessel = frame.Vessels[0];
        if (_vesselMarker is null)
            Setup(hb);

        // The ideal, from float64 values only.
        var bodyExact = GodotFrames.Position(hb.CameraLocalPositionExact);
        var vesselExact = GodotFrames.Position(vessel.CameraLocalPositionExact);
        var idealOrigin = _mode.EndsWith("-abs", StringComparison.Ordinal) ? -bodyExact : Vector3.Zero;
        if (_orbit)
        {
            var d = _body!.ToLocal(_vessel.Root.GlobalPosition).Normalized();
            _groundLocal = d * _surfaceRadius;
            _groundMarker!.Position = _groundLocal;
        }
        var spin = new Basis(Vector3.Up, hb.RotationAngle);
        var groundIdeal = idealOrigin + bodyExact + spin * _groundLocal;
        var vesselIdeal = idealOrigin + vesselExact;

        var vm = _vesselMarker!.GlobalPosition;
        var gm = _groundMarker!.GlobalPosition;
        var dActual = gm - vm;
        var dIdeal = (bodyExact - vesselExact) + spin * _groundLocal - _vessel.Root.GlobalBasis * _vesselMarker.Position;
        _groundErr.Add((gm - groundIdeal).Length());
        _vesselErr.Add((_vessel.Root.GlobalPosition - vesselIdeal).Length());
        _relErr.Add((dActual - dIdeal).Length());
        _sceneOriginMetres = GodotFrames.SceneOrigin.Length();
        _vesselFromSceneOriginMetres = _vessel.Root.GlobalPosition.Length();

        // CPU screen: the ground marker where it is drawn against where the ideal vector puts it, from the same vessel marker.
        if (!_camera.IsPositionBehind(vm + dActual) && !_camera.IsPositionBehind(vm + dIdeal))
            _relPx.Add((_camera.UnprojectPosition(vm + dActual) - _camera.UnprojectPosition(vm + dIdeal)).Length());

        // GPU screen: the image on show now is the frame before; compare it with that frame's projection.
        if (_readback)
        {
            if (_prevVesselPx is { } pv)
            {
                var image = _getImage();
                var cv = Centroid(image, pv);
                if (cv is { } c1)
                    _residualVessel.Add(c1 - pv);
                else
                    _missedVessel++;
                if (!_orbit && _prevGroundPx is { } pg)
                {
                    var cg = Centroid(image, pg);
                    if (cg is { } c2)
                    {
                        _residualGround.Add(c2 - pg);
                        if (cv is { } c1b)
                        {
                            _residualRel.Add((c2 - pg) - (c1b - pv));
                            _rawGroundMinusPart.Add(c2 - c1b);
                        }
                    }
                    else
                        _missedGround++;
                }
                if (!_shotSaved && _measured >= MeasureFrames / 2)
                {
                    _shotSaved = true;
                    _saveShot(System.IO.Path.Combine(_outDir, $"precision-{_mode}-{_site}.png"));
                }
            }
            _prevVesselPx = _camera.IsPositionBehind(vm) ? null : _camera.UnprojectPosition(vm);
            _prevGroundPx = _orbit || _camera.IsPositionBehind(gm) ? null : _camera.UnprojectPosition(gm);
        }
        _measured++;
    }

    private void Setup(RenderBodySnapshot home)
    {
        _surfaceRadius = home.RadiusMetres;
        var root = _vessel.Root;
        // The outermost vertex of any part mesh along the world +X of the root, in root space.
        var rootInverse = root.GlobalTransform.AffineInverse();
        var best = double.NegativeInfinity;
        var vertex = new Vector3(2, 0, 0);
        foreach (var mi in AllMeshes(root))
        {
            if (mi.Mesh is not { } mesh || !mi.IsVisibleInTree())
                continue;
            var toRoot = rootInverse * mi.GlobalTransform;
            for (var s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arrays = mesh.SurfaceGetArrays(s);
                if (arrays.Count == 0 || arrays[(int)Mesh.ArrayType.Vertex].VariantType != Variant.Type.PackedVector3Array)
                    continue;
                foreach (var v in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                {
                    var p = toRoot * v;
                    if (p.X > best)
                    {
                        best = p.X;
                        vertex = p;
                    }
                }
            }
        }
        var distance = Math.Max(1.0, _camera.GlobalPosition.DistanceTo(root.GlobalPosition));
        var pixelsPerMetreAtOne = _camera.GetViewport().GetVisibleRect().Size.Y / (2.0 * Math.Tan(Mathf.DegToRad(_camera.Fov) / 2.0));
        var radius = Math.Max(0.02, MarkerPixelRadius * distance / pixelsPerMetreAtOne);
        _vesselMarker = MakeMarker(radius);
        _vesselMarker.Name = "precision-part-vertex";
        root.AddChild(_vesselMarker);
        _vesselMarker.Position = vertex;

        _groundMarker = MakeMarker(radius);
        _groundMarker.Name = "precision-ground-point";
        _body!.AddChild(_groundMarker);
        var rootLocal = _body.ToLocal(root.GlobalPosition);
        var down = rootLocal.Normalized();
        if (_orbit)
            _groundLocal = down * _surfaceRadius;
        else
        {
            // A body-fixed point 8 m to the right of the craft's root on screen (clear of the HUD), at the root's height.
            _groundLocal = _body.ToLocal(root.GlobalPosition + _camera.GlobalBasis.X * 8.0);
        }
        _groundMarker.Position = _groundLocal;
    }

    private static MeshInstance3D MakeMarker(double radius) => new()
    {
        Mesh = new SphereMesh { Radius = (float)radius, Height = (float)(radius * 2.0), RadialSegments = 24, Rings = 12 },
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0f, 1f),
            NoDepthTest = true,
            DisableFog = true,
        },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static IEnumerable<MeshInstance3D> AllMeshes(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is MeshInstance3D mi)
                yield return mi;
            foreach (var d in AllMeshes(c))
                yield return d;
        }
    }

    /// <summary>The weighted centroid of marker-coloured pixels within the search radius of <paramref name="expected"/>, or null when there are none.</summary>
    private static Vector2? Centroid(Image image, Vector2 expected)
    {
        if (image.GetFormat() != Image.Format.Rgb8 && image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgb8);
        var bpp = image.GetFormat() == Image.Format.Rgba8 ? 4 : 3;
        var data = image.GetData();
        var w = image.GetWidth();
        var h = image.GetHeight();
        var x0 = Math.Max(0, (int)(expected.X - SearchPixelRadius));
        var x1 = Math.Min(w - 1, (int)(expected.X + SearchPixelRadius));
        var y0 = Math.Max(0, (int)(expected.Y - SearchPixelRadius));
        var y1 = Math.Min(h - 1, (int)(expected.Y + SearchPixelRadius));
        double sw = 0, sx = 0, sy = 0;
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                var o = (y * w + x) * bpp;
                int r = data[o], g = data[o + 1], b = data[o + 2];
                var weight = Math.Clamp((Math.Min(r, b) - g - 64) / 128.0, 0.0, 1.0);
                if (weight <= 0)
                    continue;
                sw += weight;
                sx += weight * (x + 0.5);
                sy += weight * (y + 0.5);
            }
        }
        return sw < 4.0 ? null : new Vector2((float)(sx / sw), (float)(sy / sw));
    }

    private static object Stat(IReadOnlyList<double> v, int digits = 6)
    {
        if (v.Count == 0)
            return new { n = 0 };
        var sorted = v.OrderBy(x => x).ToList();
        var mean = v.Average();
        var rms = Math.Sqrt(v.Select(x => x * x).Average());
        return new
        {
            n = v.Count,
            mean = Math.Round(mean, digits),
            median = Math.Round(sorted[sorted.Count / 2], digits),
            rms = Math.Round(rms, digits),
            p95 = Math.Round(sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.95))], digits),
            max = Math.Round(sorted[^1], digits),
        };
    }

    /// <summary>The standard deviation and the spread of a residual's two axes, pixels (the mean is the projection's own constant offset, not jitter).</summary>
    private static object Spread(IReadOnlyList<Vector2> v)
    {
        if (v.Count == 0)
            return new { n = 0 };
        var mx = v.Average(p => (double)p.X);
        var my = v.Average(p => (double)p.Y);
        var dev = v.Select(p => Math.Sqrt((p.X - mx) * (p.X - mx) + (p.Y - my) * (p.Y - my))).ToList();
        var sd = Math.Sqrt(v.Average(p => (p.X - mx) * (p.X - mx) + (p.Y - my) * (p.Y - my)));
        return new
        {
            n = v.Count,
            meanOffsetPx = new[] { Math.Round(mx, 4), Math.Round(my, 4) },
            stdDevPx = Math.Round(sd, 5),
            maxDeviationPx = Math.Round(dev.Max(), 5),
            rangeXPx = Math.Round(v.Max(p => (double)p.X) - v.Min(p => (double)p.X), 5),
            rangeYPx = Math.Round(v.Max(p => (double)p.Y) - v.Min(p => (double)p.Y), 5),
        };
    }

    /// <summary>Nanoseconds per call of the two snapshot-to-scene position conversions, for a body-sized and a vessel-sized batch (a frame has a few dozen at most).</summary>
    private static object ConversionBenchmark()
    {
        const int n = 4_000_000;
        var f = new Periapsis.Sim.Math.Float3(1.25f, -2.5f, 3.75f);
        var d = new Periapsis.Sim.Math.Vec3(1.25, -2.5, 3.75);
        var sink = Vector3.Zero;
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < n; i++)
            sink += GodotFrames.Position(f);
        var t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < n; i++)
            sink += GodotFrames.WorldFromLocal(d);
        var t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        var perSecond = System.Diagnostics.Stopwatch.Frequency;
        return new
        {
            float32Path = Math.Round((t1 - t0) * 1e9 / perSecond / n, 3),
            float64Path = Math.Round((t2 - t1) * 1e9 / perSecond / n, 3),
            ignore = sink.X > 1e30,
        };
    }

    public object Report()
    {
        Failed = _measured < MeasureFrames / 2;
        return new
        {
            mode = _mode,
            site = _site,
            readback = _readback,
            framesMeasured = _measured,
            sceneOriginMetres = Math.Round(_sceneOriginMetres, 1),
            vesselFromSceneOriginMetres = Math.Round(_vesselFromSceneOriginMetres, 1),
            groundPointErrorMetres = Stat(_groundErr),
            vesselRootErrorMetres = Stat(_vesselErr),
            groundToPartVectorErrorMetres = Stat(_relErr),
            groundToPartVectorErrorCpuPixels = Stat(_relPx, 5),
            gpuPartVertexResidual = Spread(_residualVessel),
            gpuGroundPointResidual = Spread(_residualGround),
            gpuGroundMinusPartResidual = Spread(_residualRel),
            gpuGroundMinusPartRaw = Spread(_rawGroundMinusPart),
            conversionNanoseconds = ConversionBenchmark(),
            gpuMarkersNotFound = new { vessel = _missedVessel, ground = _missedGround },
            poseMilliseconds = Stat(_poseMs, 4),
        };
    }
}
