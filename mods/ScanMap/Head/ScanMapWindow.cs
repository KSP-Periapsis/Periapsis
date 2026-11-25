// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// The big scan map (plan 1404, S4 of plan 1400; the counterpart of the SCANsat mod's big map): an equirectangular map of a chosen body showing only what the scanners have covered, per layer
/// (altimetry, slope, biome, one resource), unscanned cells dark, with the coverage per scan type, the vessels, the controlled vessel's ground track, grid lines every 30 degrees, zoom (wheel) and pan (drag).
/// It reads <see cref="DemoFreePlaySession.ScanMaps"/> and <see cref="DemoFreePlaySession.ScanMapSourcesFor"/> only. The picture is made off the main thread: the ground of a body once
/// (<see cref="ScanMapGrounds"/>), then the coloured scanned cells when the coverage, the layer, the palette or the body changed, checked twice a second, never per frame; the texture is updated only then.
/// A movable window (key <c>scanmap</c>) shared by the flight's tool rail (flight and map view) and the tracking station.
/// <para>
/// Plan 1443 (S8): the height palette (the mod's palette groups, size, reverse, discrete; the default for a body from the mod's colour config), a hi-def picture of the zoomed part redrawn at its own resolution once the view has
/// rested, and the export of the layer as a PNG or the scanned cells as CSV into the game's save folder.
/// </para>
/// </summary>
public sealed partial class ScanMapWindow : DraggablePanel
{
    /// <summary>Seconds between two looks at what changed. [H] our choice (the brief: 1 to 2 Hz).</summary>
    public const double RefreshSeconds = 0.5;

    /// <summary>Where an export is written (the game's save folder, <c>ScanExport</c>); set by the boot. Null: the user data folder.</summary>
    public static Func<string?>? ExportFolder { get; set; }

    /// <summary>The size of a PNG export.</summary>
    public const int ExportWidth = 1440, ExportHeight = 720;

    private static readonly (string Label, ScanMapLayer Layer)[] Layers =
    {
        (Txt.Get("#PERI_scan_altimetry"), ScanMapLayer.Altimetry), (Txt.Get("#PERI_scan_slope"), ScanMapLayer.Slope), (Txt.Get("#PERI_scan_biome"), ScanMapLayer.Biome), (Txt.Get("#PERI_scan_resource"), ScanMapLayer.Resource),
    };

    private readonly DemoFreePlaySession _session;
    private readonly ScanMapGrounds _grounds;
    private readonly ScanMapPicture _base = new();
    private readonly ScanMapPicture _detail = new();
    private readonly OptionButton _body;
    private readonly OptionButton _resource;
    private readonly OptionButton _palette;
    private readonly OptionButton _paletteSize;
    private readonly CheckBox _reverse;
    private readonly CheckBox _discrete;
    private readonly CheckBox _hiDef;
    private readonly HBoxContainer _paletteRow;
    private readonly HBoxContainer _layerRow;
    private readonly Label _coverage;
    private readonly ScanInstrumentsSection _instruments;
    private readonly Label _status;
    private readonly ScanMapCanvas _canvas;
    private readonly List<string> _bodyNames = new();
    private readonly HFlowContainer _legend;
    private string? _legendBody;

    /// <summary>Plan 1678: the legend's entries as drawn (biome names), empty while it is hidden (the harness reads them).</summary>
    public IReadOnlyList<string> LegendNames => _legend.Visible ? _legend.GetChildren().OfType<Control>().Select(c => c.TooltipText).ToList() : Array.Empty<string>();
    private List<string> _resourceNames = new();
    private ScanMapLayer _layer = ScanMapLayer.Altimetry;
    private double _since = RefreshSeconds;
    private string? _chosenBody;
    private ScanPaletteChoice _choice = ScanPaletteChoice.Builtin;
    private string? _choiceBody;
    private bool _paletteListed;
    private ScanMapStyle? _style;
    private (string Body, ScanPaletteChoice Choice, bool Ready)? _styleKey;
    private (float Zoom, Vector2 Centre, Vector2 Size)? _lastView;
    private (string Body, ScanMapLayer Layer, string? Resource, ScanPaletteChoice Choice, long Signature)? _detailContext;
    private Task<(string Path, byte[]? Png, string? Csv)>? _export;
    private bool _settingControls;

    /// <summary>The picture was made this many times (texture uploads); the harness reads it.</summary>
    public int RebuildCount => _base.RebuildCount;

    /// <summary>How many hi-def pictures of the zoomed part were made.</summary>
    public int DetailRebuildCount => _detail.RebuildCount;

    /// <summary>Milliseconds the last picture took on its worker thread, and the last ground build.</summary>
    public double LastRenderMs => _base.LastRenderMs;

    public double LastDetailMs => _detail.LastRenderMs;

    public double LastBaseMs => _grounds.LastBaseMs;

    /// <summary>The body shown.</summary>
    public string? Body => _chosenBody;

    /// <summary>Plan 1482 (owner): the window opened from the tracking station starts on the home body; opened from flight it starts on the body the vessel is at (the default).</summary>
    public bool DefaultToHomeBody { get; set; }

    /// <summary>The layer shown.</summary>
    public ScanMapLayer Layer => _layer;

    /// <summary>The height palette choice in force.</summary>
    public ScanPaletteChoice PaletteChoice => _choice;

    /// <summary>The coverage text under the map as drawn.</summary>
    public string CoverageText => _coverage.Text;

    /// <summary>Plan 2030: the scan instruments section (the ground under the vessel); the harness and the refresh read it.</summary>
    public ScanInstrumentsSection Instruments => _instruments;

    /// <summary>The status line (what is wrong, or what was exported).</summary>
    public string StatusText => _status.Text;

    /// <summary>The path of the file the last export wrote, or null.</summary>
    public string? LastExportPath { get; private set; }

    /// <summary>The files exported so far, oldest first.</summary>
    public List<string> Exported { get; } = new();

    /// <summary>The map canvas (the harness reads its view and the texture).</summary>
    public ScanMapCanvas Canvas => _canvas;

    /// <summary>The ground a body's picture is built from, once built.</summary>
    public ScanMapBase? BaseOf(string body) => _grounds.Get(body);

    /// <summary>True while a worker is still making the ground, a picture or an export.</summary>
    public bool Busy => _base.Busy || _detail.Busy || _grounds.Busy || _export is not null;

    public OptionButton BodyChooser => _body;

    public OptionButton ResourceChooser => _resource;

    public OptionButton PaletteChooser => _palette;

    public OptionButton PaletteSizeChooser => _paletteSize;

    public CheckBox ReverseCheck => _reverse;

    public CheckBox DiscreteCheck => _discrete;

    public CheckBox HiDefCheck => _hiDef;

    public HBoxContainer LayerRow => _layerRow;

    public ScanMapWindow(DemoFreePlaySession session)
    {
        _session = session;
        _grounds = ScanMapGrounds.For(session);
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "scanmap";
        Visible = false;
        Name = "ScanMapWindow";
        CloseOnEscape = true;
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_scan_scan_map"), out _));

        var controls = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        controls.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _body = new OptionButton { Name = "ScanBody", FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_body"), CustomMinimumSize = new Vector2(UiTheme.Px(150f), 0) };
        _body.ItemSelected += index => ChooseBody(index >= 0 && index < _bodyNames.Count ? _bodyNames[(int)index] : null);
        controls.AddChild(_body);
        _layerRow = UiKit.Segmented(Layers.Select(l => l.Label).ToList(), 0, i => ChooseLayer(Layers[i].Layer));
        _layerRow.Name = "ScanLayers";
        controls.AddChild(_layerRow);
        _resource = new OptionButton { Name = "ScanResource", FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_resource"), Visible = false };
        _resource.ItemSelected += _ => Refresh(true);
        controls.AddChild(_resource);
        column.AddChild(controls);

        // Plan 1443: the height palette (the mod's palette groups), shown for the altimetry layer.
        _paletteRow = new HBoxContainer { Name = "ScanPaletteRow", MouseFilter = MouseFilterEnum.Ignore };
        _paletteRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _paletteRow.AddChild(UiKit.Text(Txt.Get("#PERI_scan_palette"), UiTheme.FontCaption, UiTheme.TextDim));
        _palette = new OptionButton { Name = "ScanPalette", FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_palette"), CustomMinimumSize = new Vector2(UiTheme.Px(130f), 0) };
        _palette.ItemSelected += _ => PaletteControlsChanged(true);
        _paletteRow.AddChild(_palette);
        _paletteSize = new OptionButton { Name = "ScanPaletteSize", FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_palette_size") };
        _paletteSize.ItemSelected += _ => PaletteControlsChanged(false);
        _paletteRow.AddChild(_paletteSize);
        _reverse = new CheckBox { Name = "ScanReverse", Text = Txt.Get("#PERI_l4_sm_reverse"), FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_reverse") };
        _reverse.Toggled += _ => PaletteControlsChanged(false);
        _paletteRow.AddChild(_reverse);
        _discrete = new CheckBox { Name = "ScanDiscrete", Text = Txt.Get("#PERI_l4_sm_banded"), FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_banded") };
        _discrete.Toggled += _ => PaletteControlsChanged(false);
        _paletteRow.AddChild(_discrete);
        column.AddChild(_paletteRow);

        _canvas = new ScanMapCanvas { Name = "ScanCanvas", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        _canvas.Probe = (lat, lon) => _chosenBody is { } probeBody && _session.ScanMapProbe(probeBody, lat, lon) is { } info ? ScanMapProbeText.Lines(info) : null;
        column.AddChild(_canvas);
        // Plan 1678: the biome legend (colour and name) of the shown body, under the map while the biome layer is up.
        _legend = new HFlowContainer { Name = "ScanBiomeLegend", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _legend.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        _legend.AddThemeConstantOverride("v_separation", UiTheme.PxI(2f));
        column.AddChild(_legend);
        _coverage = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
        _coverage.Name = "Coverage";
        column.AddChild(_coverage);
        // Plan 2030: the scan instruments (plan 1416) are a section of this window, under the coverage line (the rail button they had is gone).
        _instruments = new ScanInstrumentsSection();
        column.AddChild(_instruments);

        var bottom = new HBoxContainer { Name = "ScanBottom", MouseFilter = MouseFilterEnum.Ignore };
        bottom.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _hiDef = new CheckBox { Name = "ScanHiDef", Text = Txt.Get("#PERI_l4_sm_hidef"), ButtonPressed = true, FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_hidef") };
        _hiDef.Toggled += _ => Refresh(true);
        bottom.AddChild(_hiDef);
        var png = new Button { Name = "ScanExportPng", Text = Txt.Get("#PERI_l4_sm_png"), FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_png") };
        png.Pressed += () => StartExport(true);
        bottom.AddChild(png);
        var csv = new Button { Name = "ScanExportCsv", Text = Txt.Get("#PERI_l4_sm_csv"), FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_sm_tip_csv") };
        csv.Pressed += () => StartExport(false);
        bottom.AddChild(csv);
        var open = new Button { Name = "ScanExportOpen", Text = Txt.Get("#PERI_l4_sm_open"), FocusMode = FocusModeEnum.None };
        open.Pressed += () =>
        {
            var folder = ResolveExportFolder();
            Directory.CreateDirectory(folder);
            ExternalOpen.Open(folder);
        };
        bottom.AddChild(open);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        _status.ClipText = true;
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bottom.AddChild(_status);
        column.AddChild(bottom);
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
        var height = width * 0.5f + UiTheme.Px(340f); // plan 2030: the instruments section adds its four lines under the map
        FitToScreen(new Vector2(width, height), new Vector2(UiTheme.Px(560f), UiTheme.Px(520f)));
    }

    private void ChooseLayer(ScanMapLayer layer)
    {
        _layer = layer;
        _resource.Visible = layer == ScanMapLayer.Resource;
        _paletteRow.Visible = layer == ScanMapLayer.Altimetry;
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
        _paletteRow.Visible = layer == ScanMapLayer.Altimetry;
        Refresh(true);
        if (resource is not null)
        {
            var r = _resourceNames.IndexOf(resource);
            if (r >= 0)
                _resource.Select(r);
        }
    }

    /// <summary>Chooses the height palette as the player's controls would (the harness uses it); an unknown group is ignored.</summary>
    public void SetPalette(string group, int size, bool reverse, bool discrete)
    {
        var index = Enumerable.Range(0, _palette.ItemCount).FirstOrDefault(i => _palette.GetItemText(i) == group, -1);
        if (index < 0)
            return;
        _settingControls = true;
        _palette.Select(index);
        FillSizes(group, size);
        _reverse.ButtonPressed = reverse;
        _discrete.ButtonPressed = discrete;
        _settingControls = false;
        PaletteControlsChanged(false);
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
            _chosenBody = (DefaultToHomeBody && _session.HomeBodyName.Length > 0 && _bodyNames.Contains(_session.HomeBodyName) ? _session.HomeBodyName : null) ?? _session.ScanMapDefaultBody() ?? (_bodyNames.Count > 0 ? _bodyNames[0] : null);
        if (_chosenBody is not null)
            _body.Select(_bodyNames.IndexOf(_chosenBody));
    }

    /// <summary>Counts time; looks at what changed twice a second while the window is shown, and reads the instruments section four times a second (as the old panel did).</summary>
    public void Tick(double deltaSeconds)
    {
        if (!Visible)
            return;
        _instruments.Tick(_session, deltaSeconds);
        _since += deltaSeconds;
        if (_since < RefreshSeconds)
            return;
        Refresh(false);
    }

    private string? SelectedResource => _resource.Visible && _resource.ItemCount > 0 && _resource.Selected >= 0 && _resource.Selected < _resourceNames.Count ? _resourceNames[_resource.Selected] : null;

    private void FillSizes(string group, int preferred)
    {
        _paletteSize.Clear();
        var library = ScanMapStyles.Ready?.Library;
        if (library is null || group == ScanPaletteLibrary.DefaultName)
        {
            _paletteSize.Visible = false;
            return;
        }
        var sizes = library.SizesOf(group);
        foreach (var s in sizes)
            _paletteSize.AddItem(s.ToString(CultureInfo.InvariantCulture));
        _paletteSize.Visible = sizes.Count > 1;
        var pick = sizes.Count == 0 ? -1 : sizes.Select((s, i) => (s, i)).OrderBy(p => Math.Abs(p.s - preferred)).ThenByDescending(p => p.s).First().i;
        if (pick >= 0)
            _paletteSize.Select(pick);
    }

    private void PaletteControlsChanged(bool groupChanged)
    {
        if (_settingControls || _palette.ItemCount == 0)
            return;
        var group = _palette.GetItemText(_palette.Selected);
        if (groupChanged)
            FillSizes(group, _choice.Size > 0 ? _choice.Size : 7);
        var size = _paletteSize.Visible && _paletteSize.Selected >= 0 && int.TryParse(_paletteSize.GetItemText(_paletteSize.Selected), out var s) ? s : 0;
        _choice = new ScanPaletteChoice(group, size, _reverse.ButtonPressed, _discrete.ButtonPressed);
        Refresh(true);
    }

    /// <summary>Lists the palettes once the mod's files are read, and takes the body's default choice from the colour config when the body changed.</summary>
    private void SyncPalette(string body)
    {
        if (ScanMapStyles.Ready is not { } styles)
            return;
        if (!_paletteListed)
        {
            _paletteListed = true;
            _palette.Clear();
            _palette.AddItem(ScanPaletteLibrary.DefaultName);
            foreach (var g in styles.Library.GroupNames)
                _palette.AddItem(g);
        }
        if (_choiceBody == body)
            return;
        _choiceBody = body;
        var wanted = ScanPaletteChoice.For(styles.Config, body);
        // A palette the library does not have falls back to the built-in one.
        var index = Enumerable.Range(0, _palette.ItemCount).FirstOrDefault(i => string.Equals(_palette.GetItemText(i), wanted.Group, StringComparison.OrdinalIgnoreCase), -1);
        if (index < 0)
            wanted = ScanPaletteChoice.Builtin;
        _settingControls = true;
        _palette.Select(Math.Max(0, index));
        FillSizes(_palette.GetItemText(_palette.Selected), wanted.Size);
        _reverse.ButtonPressed = wanted.Reverse;
        _discrete.ButtonPressed = wanted.Discrete;
        _settingControls = false;
        var group = _palette.GetItemText(_palette.Selected);
        var size = _paletteSize.Visible && _paletteSize.Selected >= 0 && int.TryParse(_paletteSize.GetItemText(_paletteSize.Selected), out var parsed) ? parsed : wanted.Size;
        _choice = new ScanPaletteChoice(group, group == ScanPaletteLibrary.DefaultName ? 0 : size, wanted.Reverse, wanted.Discrete);
    }

    /// <summary>The style for the body and the choice (null until the mod's files are read).</summary>
    private ScanMapStyle? StyleFor(string body)
    {
        var ready = ScanMapStyles.Ready;
        var key = (body, _choice, ready is not null);
        if (_styleKey == key)
            return _style;
        _styleKey = key;
        _style = ready is { } r ? new ScanMapStyle(r.Library, r.Config, _choice, body) : null;
        return _style;
    }

    /// <summary>Takes in a finished worker's result, starts the next one when something changed, and updates the text and the markers.</summary>
    public void Refresh(bool force)
    {
        _since = 0;
        _instruments.Refresh(_session); // plan 2030: the instruments section reads the ground under the vessel whatever body is shown
        EnsureBodies();
        FinishExport();
        if (_chosenBody is not { } body)
            return;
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
        SyncPalette(body);
        var style = StyleFor(body);
        var ground = _grounds.Poll(body, () => sources);
        var store = _session.ScanMaps;
        var resource = SelectedResource;
        if (ground is not null)
        {
            if (_base.Poll(ground, sources, store, body, _layer, resource, style, _choice, null, 0, 0))
                _canvas.Texture = _base.Texture;
            RefreshDetail(ground, sources, store, body, resource, style);
        }
        _canvas.Markers = _session.ScanMapVessels(body);
        _canvas.Anomalies = _session.ScanMapAnomalies(body);
        _canvas.Track = _session.ScanGroundTrack(DemoFreePlaySession.PrimaryVesselIndex);
        RefreshLegend(body);
        _canvas.UpdateHover();
        _coverage.Text = CoverageLine(body);
        if (_export is null && !(LastExportPath is not null && _status.Text == Txt.Get("#PERI_scan_saved_x", LastExportPath)))
            _status.Text = ground is not null ? (GroundHas(ground) ? "" : Txt.Get("#PERI_scan_this_body_has_no_surface_data_for_th")) : Txt.Get("#PERI_scan_reading_the_ground");
        _canvas.QueueRedraw();
    }

    /// <summary>The zoomed part at its own resolution: asked for only when the view has rested since the last look (twice a second) and the zoom is above 1.5.</summary>
    private void RefreshDetail(ScanMapBase ground, ScanMapSources sources, ScanCoverageStore store, string body, string? resource, ScanMapStyle? style)
    {
        var view = (_canvas.Zoom, _canvas.Centre, _canvas.Size);
        var rested = _lastView is { } last && last == view;
        _lastView = view;
        var context = (body, _layer, resource, _choice, ScanMapCoverage.Signature(store, body));
        if (!_hiDef.ButtonPressed || _canvas.Zoom < 1.5f)
        {
            _canvas.DetailTexture = null;
            return;
        }
        if (rested)
        {
            var region = _canvas.VisibleRegion();
            var width = Math.Clamp((int)_canvas.Size.X, 256, 1400);
            var height = Math.Clamp((int)Math.Round(width * (region.LatMax - region.LatMin) / Math.Max(1e-6, region.LonMax - region.LonMin)), 64, 1400);
            if (_detail.Poll(ground, sources, store, body, _layer, resource, style, _choice, region, width, height))
            {
                _detailContext = context;
                _canvas.DetailTexture = _detail.Texture;
                _canvas.DetailRegion = _detail.Region;
            }
        }
        // A picture of something else (another layer, body, palette or coverage) is not shown until the new one is in.
        if (_detailContext != context)
            _canvas.DetailTexture = null;
    }

    /// <summary>Plan 1678: shows the legend for the biome layer and rebuilds its entries when the body changed (a swatch in the map's colour and the biome's name).</summary>
    private void RefreshLegend(string body)
    {
        if (_layer != ScanMapLayer.Biome || _legendBody == body)
        {
            _legend.Visible = _layer == ScanMapLayer.Biome && _legend.GetChildCount() > 0;
            return;
        }
        _legendBody = body;
        foreach (var child in _legend.GetChildren())
        {
            _legend.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var entry in _session.ScanMapLegend(body))
        {
            var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, TooltipText = entry.Name };
            item.AddThemeConstantOverride("separation", UiTheme.PxI(4f));
            var swatch = new ColorRect
            {
                Color = Color.Color8(entry.R, entry.G, entry.B),
                CustomMinimumSize = new Vector2(UiTheme.Px(12f), UiTheme.Px(12f)),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            item.AddChild(swatch);
            item.AddChild(UiKit.Text(entry.Name, UiTheme.FontCaption, UiTheme.Text));
            _legend.AddChild(item);
        }
        _legend.Visible = _legend.GetChildCount() > 0;
    }

    private bool GroundHas(ScanMapBase g) => _layer switch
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
        return Txt.Get("#PERI_scan_stats", Layers.First(l => l.Layer == _layer).Label, P(layerBits), P(ScanBits.AltimetryLoRes), P(ScanBits.AltimetryHiRes), P(ScanBits.Biome), P(ScanBits.ResourceLoRes), P(ScanBits.ResourceHiRes));
    }

    private static string ResolveExportFolder() => ExportFolder?.Invoke() is { Length: > 0 } folder ? folder : ProjectSettings.GlobalizePath("user://ScanExport");

    /// <summary>
    /// Starts an export of the body and layer shown: a PNG of the layer over the whole body at <see cref="ExportWidth"/> by <see cref="ExportHeight"/> (the hi-def picture, palette as chosen), or the CSV of the scanned cells.
    /// The pixels and the text are made on a worker thread; the files are written when it has finished (<see cref="Refresh"/> takes it in). Nothing is opened.
    /// </summary>
    public void StartExport(bool png)
    {
        if (_export is not null)
            return;
        EnsureBodies();
        if (_chosenBody is not { } body || _grounds.Get(body) is not { } ground || _session.ScanMapSourcesFor(body) is not { } sources)
        {
            _status.Text = Txt.Get("#PERI_scan_nothing_to_export_yet");
            return;
        }
        var snapshot = ScanMapCoverage.Snapshot(_session.ScanMaps, body);
        var layer = _layer;
        var resource = SelectedResource;
        var style = StyleFor(body);
        var layerName = Layers.First(l => l.Layer == layer).Label.ToLowerInvariant() + (layer == ScanMapLayer.Resource && resource is not null ? "-" + resource.ToLowerInvariant() : "");
        var stem = SafeName(body) + "-" + (png ? layerName : "scanned") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var names = sources.Resources.Select(r => r.Name).ToList();
        _status.Text = Txt.Get("#PERI_scan_exporting");
        _export = Task.Run<(string, byte[]?, string?)>(() => png
            ? (stem + ".png", ScanMapDetail.DrawRegion(sources, ground, layer, resource, snapshot, style, ScanMapRegion.Whole, ExportWidth, ExportHeight), null)
            : (stem + ".csv", null, ScanMapDetail.Csv(ground, snapshot, names)));
    }

    private static string SafeName(string text) => new(text.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());

    private void FinishExport()
    {
        if (_export is not { IsCompleted: true } done)
            return;
        _export = null;
        if (!done.IsCompletedSuccessfully)
        {
            _status.Text = Txt.Get("#PERI_scan_the_export_failed");
            return;
        }
        try
        {
            var folder = ResolveExportFolder();
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, done.Result.Path);
            if (done.Result.Png is { } pixels)
            {
                var error = Image.CreateFromData(ExportWidth, ExportHeight, false, Image.Format.Rgba8, pixels).SavePng(path);
                if (error != Error.Ok)
                    throw new IOException(error.ToString());
            }
            else
            {
                File.WriteAllText(path, done.Result.Csv ?? "");
            }
            LastExportPath = path;
            Exported.Add(path);
            _status.Text = Txt.Get("#PERI_scan_saved_x", path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Text = Txt.Get("#PERI_scan_the_export_could_not_be_saved_x", e.Message);
        }
    }
}

/// <summary>The drawing area of the big scan map: the picture, the grid, the ground track and the vessels, with wheel zoom and drag pan. The picture is a texture handed in; the rest is drawn here per frame (a few lines).</summary>
public sealed partial class ScanMapCanvas : Control
{
    private const float MaxZoom = 16f;
    private Vector2 _centre = Vector2.Zero; // longitude, latitude in degrees
    private bool _dragging;

    public Texture2D? Texture { get; set; }

    /// <summary>Plan 1443: the hi-def picture of the zoomed part, drawn over <see cref="Texture"/> at <see cref="DetailRegion"/> (null: none).</summary>
    public Texture2D? DetailTexture { get; set; }

    public ScanMapRegion? DetailRegion { get; set; }

    /// <summary>Whether the wheel zooms and a drag pans (the small map is a still picture).</summary>
    public bool Interactive { get; set; } = true;

    public float Zoom { get; private set; } = 1f;

    /// <summary>The longitude and latitude in degrees at the middle of the view.</summary>
    public Vector2 Centre => _centre;

    public IReadOnlyList<ScanMapMarker> Markers { get; set; } = Array.Empty<ScanMapMarker>();

    public IReadOnlyList<(double Latitude, double Longitude)> Track { get; set; } = Array.Empty<(double, double)>();

    /// <summary>The anomalies the scans revealed: a "?" for a known one, its name for a detailed one (plan 1406).</summary>
    public IReadOnlyList<ScanMapAnomaly> Anomalies { get; set; } = Array.Empty<ScanMapAnomaly>();

    /// <summary>Plan 1678: what the readout under the cursor says about a point (geodetic latitude, longitude in degrees); null for nothing.</summary>
    public Func<double, double, IReadOnlyList<string>?>? Probe { get; set; }

    private Vector2? _hover;

    /// <summary>Plan 1678: the readout's lines at the cursor, empty when the cursor is off the map (the harness reads them).</summary>
    public IReadOnlyList<string> HoverLines { get; private set; } = Array.Empty<string>();

    /// <summary>The geodetic latitude and longitude in degrees of a point of the control (the inverse of <see cref="ScreenOf"/>).</summary>
    public (double Latitude, double Longitude) BodyPointOf(Vector2 point)
    {
        var (_, _, origin, scale) = View();
        return (origin.Y - point.Y / scale, origin.X + point.X / scale);
    }

    /// <summary>Puts the readout at a point of the control (null: off), as the mouse does; the harness uses it.</summary>
    public void HoverAt(Vector2? point)
    {
        _hover = point;
        UpdateHover();
    }

    /// <summary>Asks the probe again for the point under the cursor (the coverage or the view changed).</summary>
    public void UpdateHover()
    {
        HoverLines = Array.Empty<string>();
        if (_hover is { } p && Probe is { } probe)
        {
            var (lat, lon) = BodyPointOf(p);
            if (lat is >= -90.0 and <= 90.0 && lon is >= -180.0 and <= 180.0)
                HoverLines = probe(lat, lon) ?? (IReadOnlyList<string>)Array.Empty<string>();
        }
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _hover is not null)
            HoverAt(null);
    }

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

    /// <summary>The part of the body the control shows, in degrees (clipped to the body).</summary>
    public ScanMapRegion VisibleRegion()
    {
        var (spanLon, spanLat, origin, _) = View();
        return new ScanMapRegion(Math.Max(-180.0, origin.X), Math.Min(180.0, origin.X + spanLon), Math.Max(-90.0, origin.Y - spanLat), Math.Min(90.0, origin.Y));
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
        if (!Interactive)
            return;
        if (@event is InputEventMouseMotion hoverMotion && !_dragging)
            HoverAt(hoverMotion.Position);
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

    /// <summary>Zooms about a point of the body and puts that point in the middle (the harness frames a region with it).</summary>
    public void ZoomTo(float zoom, double latitude, double longitude)
    {
        Zoom = Mathf.Clamp(zoom, 1f, MaxZoom);
        _centre = new Vector2((float)longitude, (float)latitude);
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
        if (DetailTexture is { } detail && DetailRegion is { } region)
            DrawTextureRect(detail, new Rect2(Project(region.LatMax, region.LonMin), new Vector2((float)(region.LonMax - region.LonMin) * (float)scale, (float)(region.LatMax - region.LatMin) * (float)scale)), false);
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
        // Plan 1678: the readout under the cursor, a dark box beside it, kept inside the control.
        if (_hover is { } at && HoverLines.Count > 0)
        {
            var bodySize = UiTheme.PxI(UiTheme.FontBody);
            var lineHeight = bodySize * 1.35f;
            var pad = UiTheme.Px(6f);
            var width = 0.0;
            foreach (var line in HoverLines)
                width = Mathf.Max(width, font.GetStringSize(line, HorizontalAlignment.Left, -1, bodySize).X);
            var box = new Vector2(width + 2f * pad, HoverLines.Count * lineHeight + 2f * pad);
            var corner = at + new Vector2(UiTheme.Px(16f), UiTheme.Px(16f));
            if (corner.X + box.X > Size.X)
                corner.X = at.X - UiTheme.Px(8f) - box.X;
            if (corner.Y + box.Y > Size.Y)
                corner.Y = at.Y - UiTheme.Px(8f) - box.Y;
            corner = new Vector2(Mathf.Max(0f, corner.X), Mathf.Max(0f, corner.Y));
            DrawRect(new Rect2(corner, box), new Color(0.04f, 0.05f, 0.07f, 0.88f));
            DrawRect(new Rect2(corner, box), new Color(1f, 1f, 1f, 0.35f), false, 1f);
            DrawLine(at + new Vector2(-6f, 0f), at + new Vector2(6f, 0f), Colors.White, 1f);
            DrawLine(at + new Vector2(0f, -6f), at + new Vector2(0f, 6f), Colors.White, 1f);
            for (var i = 0; i < HoverLines.Count; i++)
                DrawString(font, corner + new Vector2(pad, pad + (i + 0.78f) * lineHeight), HoverLines[i], HorizontalAlignment.Left, -1, bodySize, Colors.White);
        }
    }
}
