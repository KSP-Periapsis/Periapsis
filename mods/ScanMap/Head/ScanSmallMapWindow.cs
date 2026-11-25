// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Scanning;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// The small scan map (plan 1443, S8 of plan 1400; the counterpart of the SCANsat mod's small map): a compact movable window of the flight's tool rail that shows the body under the controlled vessel, one layer at a time
/// (altimetry, slope, biome, a resource), the vessel markers and its ground track, and the coverage of the layer. It shares the ground of a body and the picture pipeline with the big map
/// (<see cref="ScanMapGrounds"/>, <see cref="ScanMapPicture"/>), draws with the palette the mod's colour config gives the body, and is checked twice a second, never per frame.
/// </summary>
public sealed partial class ScanSmallMapWindow : DraggablePanel
{
    /// <summary>Seconds between two looks at what changed.</summary>
    public const double RefreshSeconds = 0.5;

    /// <summary>The layer choices of the small map with their short labels, in the order of its segmented control.</summary>
    private static readonly (string Label, ScanMapLayer Layer)[] Layers =
    {
        ("Alt", ScanMapLayer.Altimetry), ("Slope", ScanMapLayer.Slope), ("Biome", ScanMapLayer.Biome), ("Res", ScanMapLayer.Resource),
    };

    /// <summary>The session the map shows.</summary>
    private readonly DemoFreePlaySession _session;
    /// <summary>The shared grounds of the session.</summary>
    private readonly ScanMapGrounds _grounds;
    /// <summary>The picture of the body under the vessel.</summary>
    private readonly ScanMapPicture _picture = new();
    /// <summary>The segmented control that chooses the layer.</summary>
    private readonly HBoxContainer _layerRow;
    /// <summary>The title line: the body, and on the resource layer the resource too.</summary>
    private readonly Label _title;
    /// <summary>The coverage line under the map.</summary>
    private readonly Label _coverage;
    /// <summary>The map's drawing area, which is not interactive.</summary>
    private readonly ScanMapCanvas _canvas;
    /// <summary>The layer shown, altimetry at first.</summary>
    private ScanMapLayer _layer = ScanMapLayer.Altimetry;
    /// <summary>Seconds since the last look, starting at the look interval so that the first look is at once.</summary>
    private double _since = RefreshSeconds;
    /// <summary>The body shown: the one under the controlled vessel.</summary>
    private string? _body;
    /// <summary>The colour style in force, or null until the mod's files are read.</summary>
    private ScanMapStyle? _style;
    /// <summary>The palette choice in force.</summary>
    private ScanPaletteChoice _choice = ScanPaletteChoice.Builtin;
    /// <summary>The body and readiness the style was made for.</summary>
    private (string Body, bool Ready)? _styleKey;

    /// <summary>The body shown (the one under the controlled vessel).</summary>
    public string? Body => _body;

    /// <summary>The layer shown.</summary>
    public ScanMapLayer Layer => _layer;

    /// <summary>The map's drawing area.</summary>
    public ScanMapCanvas Canvas => _canvas;

    /// <summary>The segmented control that chooses the layer.</summary>
    public HBoxContainer LayerRow => _layerRow;

    /// <summary>The coverage line as drawn.</summary>
    public string CoverageText => _coverage.Text;

    /// <summary>How many pictures were uploaded to the texture, which the harness reads.</summary>
    public int RebuildCount => _picture.RebuildCount;

    /// <summary>True while a picture or a ground is being made on a worker thread.</summary>
    public bool Busy => _picture.Busy || _grounds.Busy;

    /// <summary>The palette choice in force (the body's from the colour config).</summary>
    public ScanPaletteChoice PaletteChoice => _choice;

    /// <summary>Makes the small map window for a session: a compact movable window with a layer control, the map and the coverage line, hidden until it is shown.</summary>
    public ScanSmallMapWindow(DemoFreePlaySession session)
    {
        _session = session;
        _grounds = ScanMapGrounds.For(session);
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "scansmallmap";
        Visible = false;
        Name = "ScanSmallMapWindow";
        CloseOnEscape = true;
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.TitleBar(this, "SMALL SCAN MAP", out _));
        _title = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _title.Name = "SmallMapBody";
        column.AddChild(_title);
        _layerRow = UiKit.Segmented(Layers.Select(l => l.Label).ToList(), 0, i =>
        {
            _layer = Layers[i].Layer;
            Refresh(true);
        });
        _layerRow.Name = "SmallMapLayers";
        _layerRow.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        column.AddChild(_layerRow);
        _canvas = new ScanMapCanvas { Name = "SmallMapCanvas", Interactive = false, CustomMinimumSize = new Vector2(UiTheme.Px(360f), UiTheme.Px(180f)) };
        column.AddChild(_canvas);
        _coverage = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
        _coverage.Name = "SmallMapCoverage";
        column.AddChild(_coverage);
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

    /// <summary>Sizes the window and, unless the player moved it, puts it at the lower left.</summary>
    public void Fit()
    {
        var size = new Vector2(UiTheme.Px(392f), UiTheme.Px(300f));
        FitToScreen(size, size);
        if (!Moved)
            Position = new Vector2(UiTheme.Px(UiTheme.Margin), GetViewport().GetVisibleRect().Size.Y - size.Y - UiTheme.Px(120f)).Round();
    }

    /// <summary>Shows a layer as the player's buttons would (the harness uses it).</summary>
    public void ShowLayer(ScanMapLayer layer)
    {
        _layer = layer;
        for (var i = 0; i < Layers.Length; i++)
            if (Layers[i].Layer == layer)
                UiKit.SetSegment(_layerRow, i);
        Refresh(true);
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

    /// <summary>Takes in a finished picture, starts the next one when something changed, and updates the markers and the text.</summary>
    public void Refresh(bool force)
    {
        _since = 0;
        if (_session.ScanMapDefaultBody() is not { } body)
            return;
        _body = body;
        if (_session.ScanMapSourcesFor(body) is not { } sources)
            return;
        var ready = ScanMapStyles.Ready;
        var key = (body, ready is not null);
        if (_styleKey != key)
        {
            _styleKey = key;
            _choice = ScanPaletteChoice.Builtin;
            _style = null;
            if (ready is { } r)
            {
                var wanted = ScanPaletteChoice.For(r.Config, body);
                _choice = r.Library.Find(wanted.Group, wanted.Size) is null ? ScanPaletteChoice.Builtin : wanted;
                _style = new ScanMapStyle(r.Library, r.Config, _choice, body);
            }
        }
        var resource = _layer == ScanMapLayer.Resource ? sources.Resources.FirstOrDefault()?.Name : null;
        if (_grounds.Poll(body, () => sources) is { } ground && _picture.Poll(ground, sources, _session.ScanMaps, body, _layer, resource, _style, _choice, null, 0, 0))
            _canvas.Texture = _picture.Texture;
        _canvas.Markers = _session.ScanMapVessels(body);
        _canvas.Track = _session.ScanGroundTrack(DemoFreePlaySession.PrimaryVesselIndex);
        _title.Text = body + (resource is not null ? " - " + resource : "");
        var bits = _layer switch
        {
            ScanMapLayer.Altimetry => ScanBits.AltimetryLoRes | ScanBits.AltimetryHiRes,
            ScanMapLayer.Slope => ScanBits.AltimetryHiRes,
            ScanMapLayer.Biome => ScanBits.Biome,
            _ => ScanBits.ResourceLoRes | ScanBits.ResourceHiRes,
        };
        _coverage.Text = Layers.First(l => l.Layer == _layer).Label + " " + _session.ScanPercent(body, bits).ToString("0.0", CultureInfo.InvariantCulture) + " % scanned";
        _canvas.QueueRedraw();
    }
}
