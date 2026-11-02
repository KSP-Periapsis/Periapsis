// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The big scan map (plan 1404, S4 of plan 1400; the counterpart of the SCANsat mod's big map): an equirectangular map of a chosen body showing only what the scanners have covered, per layer
/// (altimetry, slope, biome, one resource), unscanned cells dark, with the coverage per scan type, the vessels, the controlled vessel's ground track, grid lines every 30 degrees, zoom (wheel) and pan (drag).
/// It reads <see cref="DemoFreePlaySession.ScanMaps"/> and <see cref="DemoFreePlaySession.ScanMapSourcesFor"/> only. The picture is made off the main thread: the ground of a body once
/// (<see cref="ScanMapBase"/>), then the coloured scanned cells when the coverage, the layer or the body changed, checked twice a second, never per frame; the texture is updated only then.
/// A movable window (key <c>scanmap</c>) shared by the flight's tool rail (flight and map view) and the tracking station.
/// </summary>
public sealed partial class ScanMapWindow : DraggablePanel
{
    /// <summary>Seconds between two looks at what changed. [H] our choice (the brief: 1 to 2 Hz).</summary>
    public const double RefreshSeconds = 0.5;

    private static readonly (string Label, ScanMapLayer Layer)[] Layers =
    {
        ("Altimetry", ScanMapLayer.Altimetry), ("Slope", ScanMapLayer.Slope), ("Biome", ScanMapLayer.Biome), ("Resource", ScanMapLayer.Resource),
    };

    private readonly DemoFreePlaySession _session;
    private readonly OptionButton _body;
    private readonly OptionButton _resource;
    private readonly HBoxContainer _layerRow;
    private readonly Label _coverage;
    private readonly Label _status;
    private readonly ScanMapCanvas _canvas;
    private readonly Dictionary<string, ScanMapBase> _bases = new();
    private readonly Dictionary<string, Task<ScanMapBase>> _baseJobs = new();
    private readonly List<string> _bodyNames = new();
    private List<string> _resourceNames = new();
    private Task<byte[]>? _render;
    private (string Body, ScanMapLayer Layer, string? Resource, long Signature, object Store) _rendering;
    private (string Body, ScanMapLayer Layer, string? Resource, long Signature, object Store)? _drawn;
    private ImageTexture? _texture;
    private ScanMapLayer _layer = ScanMapLayer.Altimetry;
    private double _since = RefreshSeconds;
    private string? _chosenBody;
    private readonly Stopwatch _renderClock = new();

    /// <summary>The picture was made this many times (texture uploads); the harness reads it.</summary>
    public int RebuildCount { get; private set; }

    /// <summary>Milliseconds the last picture took on its worker thread, and the last ground build.</summary>
    public double LastRenderMs { get; private set; }

    public double LastBaseMs { get; private set; }

    /// <summary>The body shown.</summary>
    public string? Body => _chosenBody;

    /// <summary>The layer shown.</summary>
    public ScanMapLayer Layer => _layer;

    /// <summary>The coverage text under the map as drawn.</summary>
    public string CoverageText => _coverage.Text;

    /// <summary>The map canvas (the harness reads its view and the texture).</summary>
    public ScanMapCanvas Canvas => _canvas;

    /// <summary>The ground a body's picture is built from, once built.</summary>
    public ScanMapBase? BaseOf(string body) => _bases.GetValueOrDefault(body);

    /// <summary>True while a worker is still making the ground or the picture.</summary>
    public bool Busy => _render is not null || _baseJobs.Count > 0;

    public OptionButton BodyChooser => _body;

    public OptionButton ResourceChooser => _resource;

    public HBoxContainer LayerRow => _layerRow;

    public ScanMapWindow(DemoFreePlaySession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "scanmap";
        Visible = false;
        Name = "ScanMapWindow";
        CloseOnEscape = true;
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, "SCAN MAP", out _));

        var controls = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        controls.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _body = new OptionButton { Name = "ScanBody", FocusMode = FocusModeEnum.None, TooltipText = "The body to show", CustomMinimumSize = new Vector2(UiTheme.Px(150f), 0) };
        _body.ItemSelected += index => ChooseBody(index >= 0 && index < _bodyNames.Count ? _bodyNames[(int)index] : null);
        controls.AddChild(_body);
        _layerRow = UiKit.Segmented(Layers.Select(l => l.Label).ToList(), 0, i => ChooseLayer(Layers[i].Layer));
        _layerRow.Name = "ScanLayers";
        controls.AddChild(_layerRow);
        _resource = new OptionButton { Name = "ScanResource", FocusMode = FocusModeEnum.None, TooltipText = "The resource of the Resource layer", Visible = false };
        _resource.ItemSelected += _ => Refresh(true);
        controls.AddChild(_resource);
        column.AddChild(controls);

        _canvas = new ScanMapCanvas { Name = "ScanCanvas", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(_canvas);
        _coverage = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
        _coverage.Name = "Coverage";
        column.AddChild(_coverage);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        column.AddChild(_status);
        AddChild(column);
        VisibilityChanged += () =>
        {
            if (Visible)
            {
                Fit();
                Refresh(true);
            }
        };
    }

    /// <summary>Sizes the window to the screen (a share of it, the map two to one).</summary>
    public void Fit()
    {
        var view = GetViewport().GetVisibleRect().Size;
        var width = Mathf.Clamp(view.X * 0.72f, UiTheme.Px(640f), UiTheme.Px(1500f));
        var height = width * 0.5f + UiTheme.Px(170f);
        FitToScreen(new Vector2(width, height), new Vector2(UiTheme.Px(560f), UiTheme.Px(420f)));
    }

    private void ChooseLayer(ScanMapLayer layer)
    {
        _layer = layer;
        _resource.Visible = layer == ScanMapLayer.Resource;
        Refresh(true);
    }

    private void ChooseBody(string? body)
    {
        _chosenBody = body;
        _canvas.ResetView();
        Refresh(true);
    }

    /// <summary>Shows a body, a layer and (for the Resource layer) a resource, as the player's choices would (the harness uses it).</summary>
    public void Show(string body, ScanMapLayer layer, string? resource = null)
    {
        EnsureBodies();
        var index = _bodyNames.IndexOf(body);
        if (index >= 0)
            _body.Select(index);
        _chosenBody = body;
        _layer = layer;
        for (var i = 0; i < Layers.Length; i++)
            if (Layers[i].Layer == layer)
                UiKit.SetSegment(_layerRow, i);
        _resource.Visible = layer == ScanMapLayer.Resource;
        Refresh(true);
        if (resource is not null)
        {
            var r = _resourceNames.IndexOf(resource);
            if (r >= 0)
                _resource.Select(r);
        }
    }

    private void EnsureBodies()
    {
        var names = _session.ScanMapBodies();
        if (names.SequenceEqual(_bodyNames))
            return;
        _bodyNames.Clear();
        _bodyNames.AddRange(names);
        _body.Clear();
        foreach (var n in _bodyNames)
            _body.AddItem(n);
        if (_chosenBody is null || !_bodyNames.Contains(_chosenBody))
            _chosenBody = _session.ScanMapDefaultBody() ?? (_bodyNames.Count > 0 ? _bodyNames[0] : null);
        if (_chosenBody is not null)
            _body.Select(_bodyNames.IndexOf(_chosenBody));
    }

    /// <summary>Counts time; looks at what changed twice a second while the window is shown.</summary>
    public void Tick(double deltaSeconds)
    {
        if (!Visible)
            return;
        _since += deltaSeconds;
        if (_since < RefreshSeconds)
            return;
        Refresh(false);
    }

    private string? SelectedResource => _resource.Visible && _resource.ItemCount > 0 && _resource.Selected >= 0 && _resource.Selected < _resourceNames.Count ? _resourceNames[_resource.Selected] : null;

    /// <summary>Takes in a finished worker's result, starts the next one when something changed, and updates the text and the markers.</summary>
    public void Refresh(bool force)
    {
        _since = 0;
        EnsureBodies();
        if (_chosenBody is not { } body)
            return;
        // A finished ground build.
        foreach (var done in _baseJobs.Where(j => j.Value.IsCompleted).ToList())
        {
            _baseJobs.Remove(done.Key);
            if (done.Value.IsCompletedSuccessfully)
                _bases[done.Key] = done.Value.Result;
        }
        var sources = _session.ScanMapSourcesFor(body);
        if (sources is null)
            return;
        var names = sources.Resources.Select(r => r.Name).ToList();
        if (!names.SequenceEqual(_resourceNames))
        {
            _resourceNames = names;
            _resource.Clear();
            foreach (var n in names)
                _resource.AddItem(n);
            if (names.Count > 0)
                _resource.Select(0);
        }
        if (!_bases.ContainsKey(body) && !_baseJobs.ContainsKey(body))
        {
            var started = Stopwatch.StartNew();
            _baseJobs[body] = Task.Run(() =>
            {
                var built = ScanMapBase.Build(sources);
                LastBaseMs = started.Elapsed.TotalMilliseconds;
                return built;
            });
        }
        var store = _session.ScanMaps;
        var resource = SelectedResource;
        // A finished picture.
        if (_render is { IsCompleted: true } finished)
        {
            _render = null;
            if (finished.IsCompletedSuccessfully)
            {
                var image = Image.CreateFromData(ScanMapBase.Width, ScanMapBase.Height, false, Image.Format.Rgba8, finished.Result);
                if (_texture is null)
                {
                    _texture = ImageTexture.CreateFromImage(image);
                    _canvas.Texture = _texture;
                }
                else
                {
                    _texture.Update(image);
                }
                RebuildCount++;
                _drawn = _rendering;
            }
        }
        var wanted = (body, _layer, resource, ScanMapCoverage.Signature(store, body), (object)store);
        if (_render is null && _bases.TryGetValue(body, out var ground) && (force || _drawn is not { } d || d != wanted))
        {
            if (_drawn is not { } already || already != wanted)
            {
                var snapshot = ScanMapCoverage.Snapshot(store, body);
                var layer = _layer;
                _rendering = wanted;
                _render = Task.Run(() =>
                {
                    var clock = Stopwatch.StartNew();
                    var pixels = ScanMapRenderer.Draw(ground, layer, resource, snapshot);
                    LastRenderMs = clock.Elapsed.TotalMilliseconds;
                    return pixels;
                });
            }
        }
        _canvas.Markers = _session.ScanMapVessels(body);
        _canvas.Anomalies = _session.ScanMapAnomalies(body);
        _canvas.Track = _session.ScanGroundTrack(DemoFreePlaySession.PrimaryVesselIndex);
        _coverage.Text = CoverageLine(body);
        _status.Text = _bases.ContainsKey(body) ? (ground0(body) ? "" : "This body has no surface data for this layer.") : "Reading the ground...";
        _canvas.QueueRedraw();
    }

    private bool ground0(string body) => _bases[body] is var g && _layer switch
    {
        ScanMapLayer.Altimetry or ScanMapLayer.Slope => g.Heights is not null,
        ScanMapLayer.Biome => g.Biomes is not null,
        _ => g.Resources.Count > 0,
    };

    private string CoverageLine(string body)
    {
        string P(int bits) => _session.ScanPercent(body, bits).ToString("0.0", CultureInfo.InvariantCulture) + " %";
        var layerBits = _layer switch
        {
            ScanMapLayer.Altimetry => ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes,
            ScanMapLayer.Slope => ScanBits.AltimetryHiRes,
            ScanMapLayer.Biome => ScanBits.Biome,
            _ => ScanBits.ResourceLoRes | ScanBits.ResourceHiRes,
        };
        return Layers.First(l => l.Layer == _layer).Label + " " + P(layerBits)
            + "    Altimetry lo " + P(ScanBits.AltimetryLoRes) + ", hi " + P(ScanBits.AltimetryHiRes)
            + "    Biome " + P(ScanBits.Biome)
            + "    Resource lo " + P(ScanBits.ResourceLoRes) + ", hi " + P(ScanBits.ResourceHiRes);
    }
}

/// <summary>The drawing area of the big scan map: the picture, the grid, the ground track and the vessels, with wheel zoom and drag pan. The picture is a texture handed in; the rest is drawn here per frame (a few lines).</summary>
public sealed partial class ScanMapCanvas : Control
{
    private const float MaxZoom = 16f;
    private Vector2 _centre = Vector2.Zero; // longitude, latitude in degrees
    private bool _dragging;

    public Texture2D? Texture { get; set; }

    public float Zoom { get; private set; } = 1f;

    public IReadOnlyList<ScanMapMarker> Markers { get; set; } = Array.Empty<ScanMapMarker>();

    public IReadOnlyList<(double Latitude, double Longitude)> Track { get; set; } = Array.Empty<(double, double)>();

    /// <summary>The anomalies the scans revealed: a "?" for a known one, its name for a detailed one (plan 1406).</summary>
    public IReadOnlyList<ScanMapAnomaly> Anomalies { get; set; } = Array.Empty<ScanMapAnomaly>();

    public ScanMapCanvas()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        CustomMinimumSize = new Vector2(UiTheme.Px(480f), UiTheme.Px(240f));
    }

    /// <summary>Back to the whole body.</summary>
    public void ResetView()
    {
        Zoom = 1f;
        _centre = Vector2.Zero;
        QueueRedraw();
    }

    /// <summary>The visible span in degrees: the picture fitted to the control (two to one), shown at the zoom.</summary>
    private (double Lon, double Lat, Vector2 Origin, double Scale) View()
    {
        var fit = Mathf.Min(Size.X / 360f, Size.Y / 180f);
        var scale = fit * Zoom; // pixels per degree
        var spanLon = Size.X / scale;
        var spanLat = Size.Y / scale;
        return (spanLon, spanLat, new Vector2(_centre.X - spanLon * 0.5f, _centre.Y + spanLat * 0.5f), scale);
    }

    private Vector2 Project(double latitude, double longitude)
    {
        var (_, _, origin, scale) = View();
        return new Vector2((longitude - origin.X) * scale, (origin.Y - latitude) * scale);
    }

    /// <summary>The screen place of a point of the body (the harness checks a marker against the sim's position).</summary>
    public Vector2 ScreenOf(double latitude, double longitude) => Project(latitude, longitude);

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                ZoomBy(1.25f);
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                ZoomBy(0.8f);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _dragging = button.Pressed;
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragging:
                var (_, _, _, scale) = View();
                _centre += new Vector2(-motion.Relative.X, motion.Relative.Y) / scale;
                Clamp();
                QueueRedraw();
                AcceptEvent();
                break;
        }
    }

    /// <summary>Zooms about the centre (the harness uses it as a wheel notch does).</summary>
    public void ZoomBy(float factor)
    {
        Zoom = Mathf.Clamp(Zoom * factor, 1f, MaxZoom);
        Clamp();
        QueueRedraw();
    }

    private void Clamp()
    {
        var (spanLon, spanLat, _, _) = View();
        _centre.X = spanLon >= 360f ? 0f : Mathf.Clamp(_centre.X, -180f + spanLon * 0.5f, 180f - spanLon * 0.5f);
        _centre.Y = spanLat >= 180f ? 0f : Mathf.Clamp(_centre.Y, -90f + spanLat * 0.5f, 90f - spanLat * 0.5f);
    }

    public override void _Draw()
    {
        var back = new Color(0.05f, 0.06f, 0.08f);
        DrawRect(new Rect2(Vector2.Zero, Size), back);
        var (_, _, _, scale) = View();
        if (Texture is { } texture)
        {
            DrawTextureRect(texture, new Rect2(Project(90, -180), new Vector2(360f * scale, 180f * scale)), false);
        }
        // The grid: every 30 degrees (the published map's grid is every 30 as well).
        var grid = new Color(1f, 1f, 1f, 0.28f);
        var font = ThemeDB.FallbackFont;
        var fontSize = UiTheme.PxI(UiTheme.FontCaption);
        for (var lon = -180; lon <= 180; lon += 30)
        {
            var x = Project(0, lon).X;
            if (x < 0 || x > Size.X)
                continue;
            DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), grid, 1f);
            DrawString(font, new Vector2(x + 3f, Size.Y - 4f), lon.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Left, -1, fontSize, new Color(1, 1, 1, 0.7f));
        }
        for (var lat = -90; lat <= 90; lat += 30)
        {
            var y = Project(lat, 0).Y;
            if (y < 0 || y > Size.Y)
                continue;
            DrawLine(new Vector2(0, y), new Vector2(Size.X, y), grid, 1f);
            DrawString(font, new Vector2(4f, y - 3f), lat.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Left, -1, fontSize, new Color(1, 1, 1, 0.7f));
        }
        // The ground track of the controlled vessel (split where it wraps round the edge).
        if (Track.Count > 1)
        {
            var segment = new List<Vector2>();
            for (var i = 0; i < Track.Count; i++)
            {
                if (i > 0 && System.Math.Abs(Track[i].Longitude - Track[i - 1].Longitude) > 90.0)
                {
                    if (segment.Count > 1)
                        DrawPolyline(segment.ToArray(), new Color(1f, 0.85f, 0.25f, 0.95f), 2f, true);
                    segment.Clear();
                }
                segment.Add(Project(Track[i].Latitude, Track[i].Longitude));
            }
            if (segment.Count > 1)
                DrawPolyline(segment.ToArray(), new Color(1f, 0.85f, 0.25f, 0.95f), 2f, true);
        }
        foreach (var anomaly in Anomalies)
        {
            var p = Project(anomaly.LatitudeDegrees, anomaly.LongitudeDegrees);
            var ring = UiTheme.Px(5f);
            DrawArc(p, ring, 0f, Mathf.Tau, 16, new Color(1f, 0.9f, 0.3f), 2f, true);
            DrawString(font, p + new Vector2(ring + 3f, 4f), anomaly.Detailed ? anomaly.Name : "?", HorizontalAlignment.Left, -1, fontSize, new Color(1f, 0.9f, 0.3f));
        }
        foreach (var marker in Markers)
        {
            var p = Project(marker.LatitudeDegrees, marker.LongitudeDegrees);
            var r = UiTheme.Px(marker.Primary ? 6f : 4f);
            var colour = marker.Primary ? new Color(1f, 0.3f, 0.2f) : new Color(0.4f, 0.8f, 1f);
            DrawColoredPolygon(new[] { p + new Vector2(0, -r), p + new Vector2(r, 0), p + new Vector2(0, r), p + new Vector2(-r, 0) }, colour);
            DrawPolyline(new[] { p + new Vector2(0, -r), p + new Vector2(r, 0), p + new Vector2(0, r), p + new Vector2(-r, 0), p + new Vector2(0, -r) }, Colors.Black, 1f);
            if (marker.Primary || Zoom > 2f)
                DrawString(font, p + new Vector2(r + 3f, 4f), marker.Name, HorizontalAlignment.Left, -1, fontSize, Colors.White);
        }
    }
}
