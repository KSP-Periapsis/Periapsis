// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// One crew portrait (plan 352): the in-cockpit figure of a person (<see cref="CrewFigureLibrary.CreatePortrait"/>), head and shoulders, drawn by a camera of its own in a
/// <see cref="SubViewport"/> with a world of its own (its own light, a flat environment and a backdrop quad), shown as a small picture with the name and trait under it. The figure is built on
/// the first visible frame, one tile per frame at most (a build is some 80 ms). The picture is redrawn about 15 times a second and only while the tile is visible in the tree; a hidden tile
/// does no work at all. At most one tile redraws in a frame. A click on the picture raises <see cref="Clicked"/>.
/// </summary>
public sealed partial class CrewPortraitTile : VBoxContainer
{
    /// <summary>The portrait texture's side, pixels.</summary>
    public const int ViewportPixels = 112;

    /// <summary>Redraws per second while visible.</summary>
    public static readonly double UpdateHertz = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_PORTRAIT_HZ"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hz) && hz > 0 ? hz : 15.0;

    /// <summary>The picture's side on screen at the default scale, pixels.</summary>
    public const float DisplayPixels = 78f;

    private static long _lastBuildFrame = -1;

    /// <summary>Plan 412: snapshots already taken, by person and level text; a roster row reuses its picture until the level changes.</summary>
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> Snapshots = new();

    /// <summary>Plan 412: forgets every snapshot (a new game or install).</summary>
    public static void ClearSnapshots() => Snapshots.Clear();

    /// <summary>Plan 412: true for a tile that renders its figure once, copies the picture to a plain texture and frees the figure and viewport (the Astronaut Complex rows).</summary>
    public bool StaticSnapshot { get; init; }

    /// <summary>Plan 412: a compact tile shows the picture only (the owner draws the name and trait).</summary>
    public bool Compact { get; init; }

    /// <summary>Plan 412: the cache key of a static tile (person and level), or empty.</summary>
    public string SnapshotKey { get; init; } = "";

    /// <summary>Plan 412: the finished snapshot of a static tile, or null while it is being made.</summary>
    public Texture2D? Snapshot { get; private set; }

    private int _snapshotWait = -1;
    private static long _lastUpdateFrame = -1;
    private static readonly System.Collections.Generic.List<CrewPortraitTile> Live = new();
    private long _servedAt;

    public override void _EnterTree() => Live.Add(this);

    public override void _ExitTree() => Live.Remove(this);

    private bool Due() => _figure is not null && IsVisibleInTree() && _accumulated >= 1.0 / UpdateHertz;

    /// <summary>True when this tile is the due one that was served longest ago (the tiles take turns, so none starves when frames are slow).</summary>
    private bool MyTurn()
    {
        foreach (var other in Live)
        {
            if (other != this && other.Due() && other._servedAt < _servedAt)
                return false;
        }
        return true;
    }

    private readonly string _dataDirectory;
    private readonly bool _female;
    private readonly bool _slim; // plan 1469: the person wears the slim suit (the roster's suit), so the slim in-cockpit rig is the portrait
    private readonly Func<CrewMood> _mood;
    private readonly Action<string> _log;
    // Plan 362: made on first use (the figure's build), not with the tile, so a window opened before its figures are ready costs labels only.
    private SubViewport? _viewport;
    private TextureRect? _picture;
    private readonly Node3D _stage = new() { Name = "Stage" };
    private readonly Camera3D _camera = new() { Name = "Camera", Fov = 28f, Near = 0.05f, Far = 6f };
    private readonly PanelContainer _frame;
    private CrewFigureActor? _figure;
    private double _accumulated;
    private bool _selected;
    private bool _failed;

    /// <summary>The person's name (the roster's identity).</summary>
    public string PersonName { get; }

    /// <summary>The person's trait as shown under the name.</summary>
    public string Trait { get; }

    /// <summary>Raised with the person's name when the picture is clicked.</summary>
    public event Action<string>? Clicked;

    /// <summary>Plan 412: raised with the person and the pointer's viewport position when the portrait is right-clicked (the Crew window opens its menu).</summary>
    public event Action<string, Vector2>? ContextRequested;

    /// <summary>The figure once built (harness), else null.</summary>
    public CrewFigureActor? Figure => _figure;

    /// <summary>The picture (harness).</summary>
    public SubViewport Viewport => EnsureView();

    /// <summary>CPU and GPU milliseconds of the last render of this portrait's viewport (harness; the GPU part needs timestamp queries and may read 0).</summary>
    public (double Cpu, double Gpu) RenderMs
    {
        get
        {
            if (_viewport is null)
                return (0.0, 0.0);
            var rid = _viewport.GetViewportRid();
            return (RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid), RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
        }
    }

    /// <summary>Redraws done (harness).</summary>
    public int Redraws { get; private set; }

    /// <summary>Microseconds the last redraw's figure update took (harness).</summary>
    public ulong LastUpdateMicroseconds { get; private set; }

    public CrewPortraitTile(string personName, string trait, bool female, string dataDirectory, Func<CrewMood> mood, Action<string> log, bool slim = false)
    {
        PersonName = personName;
        Trait = trait;
        _female = female;
        _slim = slim;
        _dataDirectory = dataDirectory;
        _mood = mood;
        _log = log;
        Name = "Portrait_" + personName;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 2);

        var size = UiTheme.Px(DisplayPixels);
        var picture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            CustomMinimumSize = new Vector2(size, size),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _frame = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(size, size), TooltipText = personName };
        _frame.AddThemeStyleboxOverride("panel", UiKit.TileStyle());
        _picture = picture;
        _frame.AddChild(picture);
        _frame.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                Clicked?.Invoke(PersonName);
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } right)
                ContextRequested?.Invoke(PersonName, right.GlobalPosition);
        };
        AddChild(_frame);

        var name = UiKit.Text(personName, UiTheme.FontCaption, UiTheme.Text);
        name.Name = "NameLabel";
        name.ClipText = true;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.CustomMinimumSize = new Vector2(size, 0);
        AddChild(name);
        var traitLabel = UiKit.Text(Trait, UiTheme.FontCaption, UiTheme.TextDim);
        traitLabel.HorizontalAlignment = HorizontalAlignment.Center;
        traitLabel.Name = "TraitLabel";
        AddChild(traitLabel);
    }

    public override void _Ready()
    {
        // The init-only options are set after the constructor ran: a compact tile hides its two lines, a static one takes a snapshot already made for this person and level.
        if (Compact)
        {
            GetNodeOrNull<Control>("NameLabel")?.Hide();
            GetNodeOrNull<Control>("TraitLabel")?.Hide();
        }
        if (StaticSnapshot && SnapshotKey.Length > 0 && Snapshots.TryGetValue(SnapshotKey, out var cached))
        {
            Snapshot = cached;
            _picture!.Texture = cached;
        }
    }

    /// <summary>Shows or clears the selection outline.</summary>
    public void SetSelected(bool selected)
    {
        _selected = selected;
        _frame.AddThemeStyleboxOverride("panel", selected ? UiKit.PanelStyle(true) : UiKit.TileStyle());
    }

    public bool Selected => _selected;

    /// <summary>The viewport with its world, made on first use.</summary>
    private SubViewport EnsureView()
    {
        if (_viewport is not null)
            return _viewport;
        using var viewportScope = PerfLog.Begin("portrait-viewport");
        _viewport = new SubViewport
        {
            Name = "View",
            Size = new Vector2I(ViewportPixels, ViewportPixels),
            OwnWorld3D = true,
            TransparentBg = false,
            Msaa3D = Godot.Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            HandleInputLocally = false,
            AudioListenerEnable3D = false,
        };
        BuildStage();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport.GetViewportRid(), true);
        AddChild(_viewport);
        _picture!.Texture = _viewport.GetTexture();
        return _viewport;
    }

    private void BuildStage()
    {
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.07f, 0.09f, 0.13f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.76f, 0.86f),
            AmbientLightEnergy = 0.75f,
        };
        _viewport!.AddChild(new WorldEnvironment { Environment = environment });
        _viewport!.AddChild(_stage);
        var light = new DirectionalLight3D { Name = "Key", LightEnergy = 1.15f, ShadowEnabled = false, RotationDegrees = new Vector3(-28f, 32f, 0f) };
        _viewport!.AddChild(light);
        _viewport!.AddChild(_camera);
        _camera.Current = true;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
        {
            _accumulated = 0.0;
            return;
        }
        if (StaticSnapshot)
        {
            StepSnapshot();
            return;
        }
        if (_figure is null)
        {
            // One build per frame across all tiles: a build is some 80 ms. Plan 362: and none while the figure's prefab and textures are still being read in the background (the empty
            // frame stays as the placeholder, instead of the window stopping for the seconds that takes).
            if (_failed || _lastBuildFrame == (long)Engine.GetProcessFrames() || !CrewFigureLibrary.Ready(_dataDirectory, _female, cockpit: true, slim: _slim))
                return;
            _lastBuildFrame = (long)Engine.GetProcessFrames();
            Build();
            _accumulated = 1.0;
            if (_figure is null)
                return;
        }
        _accumulated += delta;
        // At most one portrait is redrawn per frame (they take turns when the frame rate is under 15 times the number of portraits), so a crew of six costs no more per frame than one.
        if (_accumulated < 1.0 / UpdateHertz || _lastUpdateFrame == (long)Engine.GetProcessFrames() || !MyTurn())
            return;
        _lastUpdateFrame = (long)Engine.GetProcessFrames();
        _servedAt = _lastUpdateFrame;
        var started = Time.GetTicksUsec();
        _figure.PortraitTick((float)Math.Min(_accumulated, 0.25), _mood());
        _accumulated = 0.0;
        _viewport!.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        Redraws++;
        LastUpdateMicroseconds = Time.GetTicksUsec() - started;
    }

    private void StepSnapshot()
    {
        if (Snapshot is not null || _failed)
            return;
        if (_snapshotWait < 0)
        {
            if (_lastBuildFrame == (long)Engine.GetProcessFrames() || !CrewFigureLibrary.Ready(_dataDirectory, _female, cockpit: true, slim: _slim))
                return;
            _lastBuildFrame = (long)Engine.GetProcessFrames();
            Build();
            if (_figure is null)
                return;
            _figure.PortraitTick(0.0166f, _mood());
            _viewport!.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _snapshotWait = 0;
            return;
        }
        // The picture is drawn a frame or two after the request; then it is copied and the figure and its viewport are freed.
        if (++_snapshotWait < 3)
            return;
        var image = _viewport!.GetTexture().GetImage();
        var texture = ImageTexture.CreateFromImage(image);
        Snapshot = texture;
        if (SnapshotKey.Length > 0)
            Snapshots[SnapshotKey] = texture;
        _picture!.Texture = texture;
        _viewport.QueueFree();
        _viewport = null;
        _figure = null;
    }

    /// <summary>
    /// Plan 362: builds the figure now and draws the picture once, ahead of the window's first opening (the warm-up calls it while the panel is hidden), so the shaders are compiled and the
    /// figure is there when the window opens. Returns false while the prefab or its textures are not ready, or when the figure cannot be built.
    /// </summary>
    public bool Prebuild()
    {
        if (_figure is not null)
            return true;
        if (_failed || !CrewFigureLibrary.Ready(_dataDirectory, _female, cockpit: true, slim: _slim))
            return false;
        Build();
        if (_figure is null)
            return false;
        _figure.PortraitTick(0.0166f, _mood());
        _viewport!.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        return true;
    }

    /// <summary>True once the figure is built.</summary>
    public bool HasFigure => _figure is not null;

    private void Build()
    {
        using var tileScope = PerfLog.Begin("portrait-tile-build");
        var seed = CrewFigureLibrary.SeedFor(PersonName);
        EnsureView();
        _figure = CrewFigureLibrary.CreatePortrait(_dataDirectory, _female, seed, _log, _slim);
        if (_figure is null)
        {
            _failed = true;
            return;
        }
        _stage.AddChild(_figure);
        // Frame the head and shoulders from the head bone, at the figure's rest pose.
        var head = _figure.NodeNamed("bn_headPivot_b01") ?? _figure.NodeNamed("bn_neck01");
        var target = head?.GlobalPosition ?? Vector3.Zero;
        var facing = (_figure.GlobalBasis * CrewFigureNodes.FacingLocal).Normalized();
        var up = (_figure.GlobalBasis * CrewFigureNodes.UpLocal).Normalized();
        var lookAt = target - up * 0.03f;
        _camera.Position = lookAt + facing * 0.95f + up * 0.02f;
        _camera.LookAt(lookAt, up);
        // A backdrop behind the head: a lit-from-nowhere pane a little lighter than the environment.
        var pane = new MeshInstance3D
        {
            Name = "Backdrop",
            Mesh = new QuadMesh { Size = new Vector2(3f, 3f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.16f, 0.21f, 0.30f),
            },
        };
        _stage.AddChild(pane);
        pane.Position = lookAt - facing * 0.7f;
        pane.LookAt(pane.Position - facing, up);
    }
}
