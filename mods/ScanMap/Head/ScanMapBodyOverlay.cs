// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// Plan 1414 (S5 of plan 1400), plan 2030 (a mod's map layer): the scanned ground drawn on the map's bodies. One layer at a time (altimetry, slope, biome, or one resource) is laid over a body that has any coverage for it,
/// only where the scan covered the cell; the rest stays clear. The rows are listed by the rail's Overlays tool (the map's <see cref="OverlayRegistry"/>, no buttons of their own). A resource layer replaces the
/// stock abundance overlay while it is on, and a body surveyed from orbit for that resource (plan 685) shows it everywhere, as a full scan. The ground of a body is sampled once on a worker
/// (<see cref="ScanMapBase"/>, shared with the big map's code), the picture redrawn on a worker only when the layer or the coverage changed (looked at twice a second), never per frame.
/// The map gives it what it draws on through <see cref="IModMapHost"/>; it names no field of the map.
/// </summary>
public sealed class ScanMapBodyOverlay : IModMapLayer
{
    /// <summary>The map this layer draws on (set by <see cref="Attach"/>).</summary>
    private IModMapHost _map = null!;

    /// <summary>The session the map shows (set by <see cref="Attach"/>).</summary>
    private DemoFreePlaySession _session = null!;

    /// <summary>The id of a scanned layer's row in the Overlays tool (<c>scan:altimetry</c>, <c>scan:slope</c>, <c>scan:biome</c>, <c>scan:resource:Ore</c>).</summary>
    public static string ScanOverlayId(ScanMapLayer layer, string? resource = null) => layer == ScanMapLayer.Resource ? "scan:resource:" + resource : "scan:" + layer.ToString().ToLowerInvariant();

    /// <summary>The opacity of a scanned cell (of 255) [H].</summary>
    public const byte ScanOverlayAlpha = 215;

    /// <summary>The spatial shader that draws a scanned picture unshaded over a body's sphere, with its alpha, flipped to match the body's texture.</summary>
    private const string ScanShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_back, depth_draw_never;
uniform sampler2D scanned : source_color, filter_nearest;
void fragment() {
    vec2 uv = vec2(0.5 - UV.x, 1.0 - UV.y);
    vec4 c = texture(scanned, uv);
    ALBEDO = c.rgb;
    ALPHA = c.a;
}
";

    /// <summary>The shader, made once and shared by every body's overlay.</summary>
    private static Shader? _scanShader;

    /// <summary>One body's overlay: its sphere and texture, the picture on it, the picture being made, and the worker jobs that make its ground and picture.</summary>
    private sealed class ScanOverlayNode
    {
        /// <summary>The sphere the picture is drawn on, one shell above the body.</summary>
        public MeshInstance3D Mesh = null!;
        /// <summary>The texture the picture is uploaded into.</summary>
        public ImageTexture Texture = null!;
        /// <summary>The layer, resource, coverage signature and survey flag of the picture on the sphere, null until a picture is shown.</summary>
        public (ScanMapLayer Layer, string? Resource, long Signature, bool Surveyed)? Drawn;
        /// <summary>The same key for the picture being made on the worker.</summary>
        public (ScanMapLayer Layer, string? Resource, long Signature, bool Surveyed)? Rendering;
        /// <summary>The worker task that makes the picture's pixels, null when none is running.</summary>
        public Task<byte[]>? Render;
        /// <summary>The worker task that makes the body's ground, null when none is running.</summary>
        public Task<ScanMapBase>? Job;
        /// <summary>The body's ground once built, which its pictures are drawn from.</summary>
        public ScanMapBase? Ground;
    }

    /// <summary>The overlay of each body, by body id.</summary>
    private readonly Dictionary<int, ScanOverlayNode> _scan = new();
    /// <summary>The Overlays row ids this layer has already registered.</summary>
    private readonly HashSet<string> _scanRegistered = new(StringComparer.Ordinal);
    /// <summary>The scanned layer on the bodies, or null for none.</summary>
    private ScanMapLayer? _scanLayer;
    /// <summary>The resource of the resource layer, or null.</summary>
    private string? _scanResource;
    /// <summary>True when a resource layer switched the stock abundance overlay off, so that it is switched back on when the scanned layer goes.</summary>
    private bool _scanReplacedStock;
    /// <summary>Seconds since the last coverage check, starting at one second so the first update checks at once.</summary>
    private double _scanSince = 1.0;
    /// <summary>The clock reading of the last update, or minus one before the first.</summary>
    private double _scanClock = -1.0;
    /// <summary>The layers that have coverage on some body, read at each check, for the availability of the rows.</summary>
    private readonly HashSet<ScanMapLayer> _scanAvailable = new();
    /// <summary>The resources that have coverage on some body, read at each check, for the availability of the rows.</summary>
    private readonly HashSet<string> _scanResourceAvailable = new(StringComparer.Ordinal);

    /// <summary>The layer on the map's bodies, or null for none.</summary>
    public ScanMapLayer? ScanLayerOn => _scanLayer;

    /// <summary>The resource of the resource layer.</summary>
    public string? ScanResourceOn => _scanResource;

    /// <summary>The overlay sphere of a body (null when it has none), for the harness.</summary>
    public MeshInstance3D? ScanMeshOf(int bodyId) => _scan.TryGetValue(bodyId, out var n) ? n.Mesh : null;

    /// <summary>The texture of a body's overlay, for the harness.</summary>
    public ImageTexture? ScanTextureOf(int bodyId) => _scan.TryGetValue(bodyId, out var n) && n.Drawn is not null ? n.Texture : null;

    /// <summary>How many times a body's picture was made (the harness checks it stays still while nothing changes).</summary>
    public int ScanRedraws { get; private set; }

    /// <summary>Plan 2030: attaches the layer to the map: it keeps the map and its session, and lists its altimetry, slope and biome rows (the resource rows come with the coverage).</summary>
    public void Attach(IModMapHost host)
    {
        _map = host;
        _session = host.Session;
        foreach (var layer in new[] { ScanMapLayer.Altimetry, ScanMapLayer.Slope, ScanMapLayer.Biome })
            RegisterScanRow(layer, null);
    }

    /// <summary>Registers one Overlays row for a layer or a resource, once: its label, availability, on-off state, toggle and detail text.</summary>
    private void RegisterScanRow(ScanMapLayer layer, string? resource)
    {
        var id = ScanOverlayId(layer, resource);
        if (!_scanRegistered.Add(id))
            return;
        var label = layer switch
        {
            ScanMapLayer.Altimetry => Txt.Get("#PERI_map_scan_altimetry"),
            ScanMapLayer.Slope => Txt.Get("#PERI_map_scan_slope"),
            ScanMapLayer.Biome => Txt.Get("#PERI_map_scan_biomes"),
            _ => Txt.Get("#PERI_map_scan_resource", resource ?? ""),
        };
        _map.Overlays.Register(new OverlayEntry
        {
            Id = id,
            Group = Txt.Get("#PERI_map_group_scanned"),
            Label = label,
            Available = () => layer == ScanMapLayer.Resource ? resource is not null && _scanResourceAvailable.Contains(resource) : _scanAvailable.Contains(layer),
            IsOn = () => _scanLayer == layer && (layer != ScanMapLayer.Resource || _scanResource == resource),
            Toggle = () => SetScanLayer(_scanLayer == layer && (layer != ScanMapLayer.Resource || _scanResource == resource) ? null : layer, resource),
            Detail = () => ScanDetail(layer, resource),
        });
    }

    /// <summary>Switches the scanned layer (one at a time; null for none). A resource layer takes the stock abundance overlay's place while it is on.</summary>
    public void SetScanLayer(ScanMapLayer? layer, string? resource = null)
    {
        _scanLayer = layer;
        _scanResource = layer == ScanMapLayer.Resource ? resource : null;
        if (layer == ScanMapLayer.Resource)
        {
            if (_map.StockAbundanceOn)
            {
                _map.StockAbundanceOn = false;
                _scanReplacedStock = true;
            }
        }
        else if (_scanReplacedStock)
        {
            _map.StockAbundanceOn = true;
            _scanReplacedStock = false;
        }
        _scanSince = 1.0;
    }

    /// <summary>The row's detail line: the focused body's name and the share of it that the layer's scans cover, or empty when the layer is off or the body has no overlay.</summary>
    private string ScanDetail(ScanMapLayer layer, string? resource)
    {
        if (_scanLayer != layer || (layer == ScanMapLayer.Resource && _scanResource != resource))
            return "";
        var id = _scan.ContainsKey(_map.FocusBodyId) ? _map.FocusBodyId : _scan.Keys.FirstOrDefault();
        if (!_scan.ContainsKey(id))
            return "";
        var name = "";
        foreach (var b in _session.World.Bodies)
            if (b.Id == id)
                name = b.Name ?? "";
        if (name.Length == 0)
            return "";
        var bits = layer switch
        {
            ScanMapLayer.Altimetry => ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes,
            ScanMapLayer.Slope => ScanBits.AltimetryHiRes,
            ScanMapLayer.Biome => ScanBits.Biome,
            _ => ScanBits.ResourceLoRes | ScanBits.ResourceHiRes,
        };
        return name + ": " + _session.ScanPercent(name, bits).ToString("0.0", CultureInfo.InvariantCulture) + " % scanned";
    }

    /// <summary>A shader material that shows the texture on a sphere at the overlay's render priority.</summary>
    private static ShaderMaterial ScanMaterialFor(ImageTexture texture)
    {
        _scanShader ??= new Shader { Code = ScanShaderCode };
        var material = new ShaderMaterial { Shader = _scanShader, RenderPriority = 2 };
        material.SetShaderParameter("scanned", texture);
        return material;
    }

    /// <summary>True when a layer has coverage at one of the resolutions it reads (altimetry low or high, slope high, biome, or a resource low or high).</summary>
    private static bool ScanLayerHasCoverage(ScanCoverageStoreView v, ScanMapLayer layer) => layer switch
    {
        ScanMapLayer.Altimetry => v.AltLo > 0 || v.AltHi > 0,
        ScanMapLayer.Slope => v.AltHi > 0,
        ScanMapLayer.Biome => v.Biome > 0,
        _ => v.ResLo > 0 || v.ResHi > 0,
    };

    /// <summary>The sample counts of the coverage store for one body, by scan type, as the overlay reads them at a check.</summary>
    private readonly record struct ScanCoverageStoreView(int AltLo, int AltHi, int Biome, int ResLo, int ResHi);

    /// <summary>
    /// Twice a second: which layers have coverage anywhere (the rows' availability), a ground build for every body with coverage of the layer on, a redraw when the layer or the coverage changed;
    /// every frame: a finished picture goes into its texture and the spheres follow the layer's switch.
    /// </summary>
    public void Update(Periapsis.Sim.World.World world)
    {
        var now = Time.GetTicksMsec() / 1000.0;
        _scanSince += _scanClock < 0.0 ? 1.0 : Math.Min(now - _scanClock, 1.0);
        _scanClock = now;
        var store = _session.ScanMaps;
        var check = _scanSince >= 0.5;
        if (check)
        {
            _scanSince = 0.0;
            _scanAvailable.Clear();
            _scanResourceAvailable.Clear();
        }
        foreach (var body in world.Bodies)
        {
            if (body.Name is not { Length: > 0 } name || _map.BodyRoot(body.Id) is not { } root)
                continue;
            _scan.TryGetValue(body.Id, out var node);
            if (check)
            {
                var view = new ScanCoverageStoreView(
                    store.Find(name, ScanBits.AltimetryLoRes)?.Count ?? 0, store.Find(name, ScanBits.AltimetryHiRes)?.Count ?? 0, store.Find(name, ScanBits.Biome)?.Count ?? 0,
                    store.Find(name, ScanBits.ResourceLoRes)?.Count ?? 0, store.Find(name, ScanBits.ResourceHiRes)?.Count ?? 0);
                foreach (var layer in new[] { ScanMapLayer.Altimetry, ScanMapLayer.Slope, ScanMapLayer.Biome })
                    if (ScanLayerHasCoverage(view, layer))
                        _scanAvailable.Add(layer);
                var resourceNames = _session.ScanMapSourcesFor(name)?.Resources.Select(r => r.Name).ToList() ?? new List<string>();
                foreach (var r in resourceNames)
                    if (ScanLayerHasCoverage(view, ScanMapLayer.Resource) || _session.IsSurveyed(name, r))
                    {
                        RegisterScanRow(ScanMapLayer.Resource, r);
                        _scanResourceAvailable.Add(r);
                    }
            }
            if (_scanLayer is not { } layerOn)
            {
                if (node is not null && node.Mesh.Visible)
                    node.Mesh.Visible = false;
                continue;
            }
            var resource = _scanResource;
            var surveyed = layerOn == ScanMapLayer.Resource && resource is not null && _session.IsSurveyed(name, resource);
            var has = surveyed || ScanLayerHasCoverage(new ScanCoverageStoreView(
                store.Find(name, ScanBits.AltimetryLoRes)?.Count ?? 0, store.Find(name, ScanBits.AltimetryHiRes)?.Count ?? 0, store.Find(name, ScanBits.Biome)?.Count ?? 0,
                store.Find(name, ScanBits.ResourceLoRes)?.Count ?? 0, store.Find(name, ScanBits.ResourceHiRes)?.Count ?? 0), layerOn);
            if (!has)
            {
                if (node is not null && node.Mesh.Visible)
                    node.Mesh.Visible = false;
                continue;
            }
            if (node is null)
            {
                var image = Image.CreateFromData(ScanMapBase.Width, ScanMapBase.Height, false, Image.Format.Rgba8, new byte[ScanMapBase.Width * ScanMapBase.Height * 4]);
                var texture = ImageTexture.CreateFromImage(image);
                var mesh = new MeshInstance3D
                {
                    Name = "ScanOverlay",
                    Mesh = new SphereMesh { Radius = _map.ShellScale + 0.002f, Height = 2f * (_map.ShellScale + 0.002f), RadialSegments = 96, Rings = 48 },
                    Layers = _map.LayerMask,
                    MaterialOverride = ScanMaterialFor(texture),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Visible = false,
                };
                root.AddChild(mesh);
                node = new ScanOverlayNode { Mesh = mesh, Texture = texture };
                _scan[body.Id] = node;
            }
            // A finished ground build, then a finished picture.
            if (node.Job is { IsCompleted: true } job)
            {
                node.Ground = job.IsCompletedSuccessfully ? job.Result : node.Ground;
                node.Job = null;
            }
            if (node.Render is { IsCompleted: true } done)
            {
                node.Render = null;
                if (done.IsCompletedSuccessfully)
                {
                    node.Texture.Update(Image.CreateFromData(ScanMapBase.Width, ScanMapBase.Height, false, Image.Format.Rgba8, done.Result));
                    node.Drawn = node.Rendering;
                    ScanRedraws++;
                }
            }
            if (node.Ground is null && node.Job is null)
            {
                var sources = _session.ScanMapSourcesFor(name);
                if (sources is not null)
                    node.Job = Task.Run(() => ScanMapBase.Build(sources));
            }
            if (check && node.Ground is { } ground && node.Render is null)
            {
                var signature = ScanMapCoverage.Signature(store, name);
                var wanted = (layerOn, resource, signature, surveyed);
                if (node.Drawn != wanted)
                {
                    var snapshot = ScanMapCoverage.Snapshot(store, name);
                    if (surveyed)
                        snapshot = new ScanMapCoverage { AltimetryLoRes = snapshot.AltimetryLoRes, AltimetryHiRes = snapshot.AltimetryHiRes, Biome = snapshot.Biome, ResourceLoRes = ScanMapRenderer.FullCoverage(), ResourceHiRes = snapshot.ResourceHiRes };
                    node.Rendering = wanted;
                    node.Render = Task.Run(() => ScanMapRenderer.DrawOnSphere(ground, layerOn, resource, snapshot, ScanOverlayAlpha));
                }
            }
            var visible = node.Drawn is { } d && d.Layer == layerOn && d.Resource == resource;
            if (node.Mesh.Visible != visible)
                node.Mesh.Visible = visible;
        }
    }
}
