// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The navball instrument (plan 266): the ball in a <see cref="SubViewport"/> (the install's colour map, unlit), the direction markers,
/// the nose reticle, a circular dark bezel with a cyan ring, ticks and the throttle arc, one heading tab (<c>090°</c>), a speed-mode chip
/// joined to the bezel by a line, and the flanking readouts (surface or orbital velocity per mode, vertical velocity).
/// </summary>
/// <remarks>
/// Rules come from the shared sim code: the ball turns by <see cref="NavballPose"/> (display frame +X right, +Y up, +Z toward the viewer,
/// <c>docs/23</c>); the text is <see cref="HudText"/>. The ball's mesh already carries the mesh-axis map (<see cref="NavballAssets"/>), so
/// its node basis is the orientation matrix itself: the node's rows are <c>RowX, RowY, RowZ</c>. The orthographic camera sits on +Z looking
/// down -Z, so the display axes are the screen axes.
/// </remarks>
public sealed partial class NavballView : Control
{
    private const float BallRadius = 1f;
    private const float MarkerRadius = 1.02f;
    private const float CameraSize = 2.3f;

    private readonly NavballAssets _assets;
    private readonly SubViewport _viewport;
    private readonly TextureRect _ballPicture;
    private readonly StandardMaterial3D _material;
    private readonly int _logicalSide;
    private float _pixelScale = 1f;
    private bool _sharp;
    private readonly Camera3D _camera;
    private readonly MeshInstance3D _ball;
    private readonly Dictionary<NavballSymbols.Symbol, Sprite3D> _markers = new();
    private readonly Control _overlay;
    private readonly Label _headingLabel;
    private readonly Label _speedValue;
    private readonly Label _speedCaption;
    private readonly Label _verticalValue;
    private readonly Label _modeLabel;
    private readonly float _ballPx;
    private readonly float _outerRadiusPx;
    private readonly Vector2 _centre;
    private readonly PanelContainer _headingPill;
    private readonly Control _radarIcon;
    private readonly Control _wavesIcon;
    private HudText.HeadingBoxMode _headingMode = HudText.HeadingBoxMode.RadarAltitude;
    private string _headingBoxText = string.Empty;
    private double _gSmooth;
    private ulong _gNextUpdateMsec;
    private string _headingDegreesText = "000\u00B0";
    private readonly PanelContainer _modePill;
    private readonly Control _speedBox;
    private readonly Control _verticalBox;

    private NavballPose.NavballOrientation _orientation = new(new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
    private double _throttle;
    private double? _burnArc;
    private double? _landingTick;
    private readonly Dictionary<NavballSymbols.Symbol, Vec3> _display = new();

    /// <summary>Builds the instrument. <paramref name="assets"/> is the install's ball.</summary>
    public NavballView(NavballAssets assets)
    {
        _assets = assets;
        MouseFilter = MouseFilterEnum.Ignore;

        _ballPx = UiTheme.Px(UiTheme.BallDiameter);
        _outerRadiusPx = _ballPx * 0.5f + UiTheme.Px(UiTheme.BezelWidth);
        var sideWidth = UiTheme.Px(UiTheme.NavballSideWidth);
        var topSpace = UiTheme.Px(UiTheme.NavballTopSpace);
        var bottomSpace = UiTheme.Px(UiTheme.NavballBottomSpace);
        Size = new Vector2(2f * (_outerRadiusPx + sideWidth), topSpace + 2f * _outerRadiusPx + bottomSpace);
        CustomMinimumSize = Size;
        _centre = new Vector2(Size.X * 0.5f, topSpace + _outerRadiusPx);

        // The ball: its own 3D world so the main scene never shows in it.
        var side = Mathf.RoundToInt(_ballPx * CameraSize / (2f * BallRadius));
        _logicalSide = side;
        _viewport = new SubViewport
        {
            Size = new Vector2I(side, side), TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            AnisotropicFilteringLevel = Viewport.AnisotropicFiltering.Anisotropy16X,
        };
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = CameraSize, Position = new Vector3(0, 0, 5), Near = 0.1f, Far = 20f };
        _viewport.AddChild(_camera);
        _material = BallMaterial(assets.Albedo);
        _ball = new MeshInstance3D { Mesh = assets.BallMesh, MaterialOverride = _material, Name = "NavSphere" };        _viewport.AddChild(_ball);
        foreach (var symbol in Enum.GetValues<NavballSymbols.Symbol>())
        {
            var sprite = new Sprite3D
            {
                Texture = NavballSymbols.Get(symbol), Shaded = false, DoubleSided = true,
                PixelSize = UiTheme.MarkerSize * BallRadius / (NavballSymbols.TextureSize * 0.5f), TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Name = symbol.ToString(), Visible = false,
            };
            _markers[symbol] = sprite;
            _viewport.AddChild(sprite);
        }
        // Plan 1490: the ball is drawn at the size it has on the screen (UpdateBallResolution), then shown 1:1; a container that stretched a
        // viewport of the design size, under a control scaled afterwards, enlarged a finished picture and blurred it.
        AddChild(_viewport);
        _ballPicture = new TextureRect
        {
            Texture = _viewport.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = TextureFilterEnum.Linear, MouseFilter = MouseFilterEnum.Ignore,
            Position = _centre - new Vector2(side, side) * 0.5f, Size = new Vector2(side, side), Name = "BallPicture",
        };
        AddChild(_ballPicture);

        // Plan 831: hover text for the markers on the ball (behind the pills and the other controls, so those keep their own).
        var hover = new MarkerHover(p => MarkerTooltipAt(p + _centre - new Vector2(_outerRadiusPx, _outerRadiusPx)))
        {
            Position = _centre - new Vector2(_outerRadiusPx, _outerRadiusPx), Size = new Vector2(_outerRadiusPx, _outerRadiusPx) * 2f, MouseFilter = MouseFilterEnum.Pass,
        };
        hover.Name = "MarkerHover";
        AddChild(hover);

        // The bezel is drawn by this control (behind the ball); the reticle on top by the overlay.
        _overlay = new Control { MouseFilter = MouseFilterEnum.Ignore, Size = Size };
        _overlay.Draw += DrawOverlay;
        AddChild(_overlay);

        var (headingPill, headingLabel) = UiKit.Pill("000°", UiTheme.FontHeading);
        _headingPill = headingPill;
        _headingLabel = headingLabel;
        _headingPill.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.HeadingPillWidth), 0);
        // Plan 386: the box shows the radar altitude by default; a click goes round radar altitude, sea level, heading. The two altitudes carry a small drawn icon, the heading none (its degree sign says it).
        _radarIcon = UiKit.RadarIcon(UiTheme.FontHeading * 0.8f);
        _wavesIcon = UiKit.WavesIcon(UiTheme.FontHeading * 0.8f);
        _headingPill.RemoveChild(headingLabel);
        var headingRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        headingRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.6f));
        headingRow.AddChild(_radarIcon);
        headingRow.AddChild(_wavesIcon);
        headingRow.AddChild(headingLabel);
        _headingPill.AddChild(headingRow);
        _headingPill.MouseFilter = MouseFilterEnum.Stop;
        _headingPill.MouseDefaultCursorShape = CursorShape.PointingHand;
        _headingPill.TooltipText = "click: radar altitude, sea level, heading, g";
        _headingPill.GuiInput += OnHeadingPillInput;
        AddChild(_headingPill);
        ApplyHeadingMode();

        var (modePill, modeLabel) = UiKit.Pill("SURFACE", UiTheme.FontChip, active: false);
        _modePill = modePill;
        _modeLabel = modeLabel;
        // Plan 1515: a click on the chip steps the view mode like the mode key (the owner of the session handles ModeCycleRequested).
        _modePill.MouseFilter = MouseFilterEnum.Stop;
        _modePill.MouseDefaultCursorShape = CursorShape.PointingHand;
        _modePill.TooltipText = Txt.Get("#PERI_navball_mode_tooltip");
        _modePill.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                ModeCycleRequested?.Invoke();
                AcceptEvent();
            }
        };
        AddChild(_modePill);

        var (speedBox, speedValue) = UiKit.Readout("SURFACE VELOCITY", "0.0 m/s", HorizontalAlignment.Right);
        _speedBox = speedBox;
        _speedValue = speedValue;
        _speedCaption = (Label)speedBox.GetChild(0);
        AddChild(_speedBox);
        var (verticalBox, verticalValue) = UiKit.Readout(Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_cap_vertical"), "0.0 m/s", HorizontalAlignment.Left);
        _verticalBox = verticalBox;
        _verticalValue = verticalValue;
        AddChild(_verticalBox);
    }

    public override void _Ready() => Layout();

    private void Layout()
    {
        // Resolved at the next frame, once the labels know their sizes.
        CallDeferred(nameof(PlaceChildren));
    }

    private void PlaceHeadingPill()
    {
        _headingPill.ResetSize();
        _headingPill.Position = new Vector2(_centre.X - _headingPill.Size.X * 0.5f, _centre.Y - _outerRadiusPx - _headingPill.Size.Y * 0.5f);
    }

    private void ApplyHeadingMode()
    {
        _radarIcon.Visible = _headingMode == HudText.HeadingBoxMode.RadarAltitude;
        _wavesIcon.Visible = _headingMode == HudText.HeadingBoxMode.SeaLevelAltitude;
        _headingBoxText = string.Empty; // the next Refresh rewrites the text and re-centres the pill
    }

    private void OnHeadingPillInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            SetHeadingMode(HudText.NextHeadingBoxMode(_headingMode), notify: true);
            AcceptEvent();
        }
    }

    /// <summary>Plan 386: what the box above the ball shows. Set by the owner of the settings at start and on a change; a click on the box moves it on and raises <see cref="HeadingModeChanged"/>.</summary>
    public HudText.HeadingBoxMode HeadingMode
    {
        get => _headingMode;
        set => SetHeadingMode(value, notify: false);
    }

    /// <summary>Plan 1515: raised when the mode chip is clicked; the flight scene steps the session's view mode.</summary>
    public event Action? ModeCycleRequested;

    /// <summary>Raised when a click changed <see cref="HeadingMode"/>, so the choice can be stored.</summary>
    public event Action<HudText.HeadingBoxMode>? HeadingModeChanged;

    private void SetHeadingMode(HudText.HeadingBoxMode mode, bool notify)
    {
        if (mode == _headingMode)
            return;
        _headingMode = mode;
        ApplyHeadingMode();
        if (notify)
            HeadingModeChanged?.Invoke(mode);
    }

    private void PlaceChildren()
    {
        PlaceHeadingPill();
        _modePill.ResetSize();
        _modePill.Position = new Vector2(_centre.X + _outerRadiusPx + UiTheme.Px(UiTheme.ModeChipOffset), _centre.Y - _modePill.Size.Y * 0.5f - _outerRadiusPx * UiTheme.ChipHeightFraction);
        _speedBox.ResetSize();
        _speedBox.Position = new Vector2(_centre.X - _outerRadiusPx - UiTheme.Px(UiTheme.ReadoutOffset) - _speedBox.Size.X, _centre.Y + _outerRadiusPx * UiTheme.ReadoutHeightFraction - _speedBox.Size.Y);
        _verticalBox.ResetSize();
        _verticalBox.Position = new Vector2(_centre.X + _outerRadiusPx + UiTheme.Px(UiTheme.ReadoutOffset), _centre.Y + _outerRadiusPx * UiTheme.ReadoutHeightFraction - _verticalBox.Size.Y);
        QueueRedraw();
    }

    private static StandardMaterial3D BallMaterial(Texture2D? albedo)
    {
        // Unlit, on purpose: an instrument has to stay legible whatever the sun does.
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
        if (albedo is not null)
            material.AlbedoTexture = albedo;
        else
            material.AlbedoColor = UiTheme.TextDisabled;
        return material;
    }

    /// <summary>
    /// Plan 1490: which colour map the ball wears, the one this head draws (true, the default of the setting) or the install's own. The generated
    /// map is swapped in as soon as the worker has drawn it; until then the original shows.
    /// </summary>
    public bool Sharp
    {
        get => _sharp;
        set
        {
            _sharp = value;
            ApplyMap();
        }
    }

    /// <summary>The ball's assets (plan 1536: the first-person room's navballs are drawn with the same palette and glyph field).</summary>
    public NavballAssets Assets => _assets;

    /// <summary>The harness's own attitude (frame-local forward and up) instead of the snapshot's, to photograph the ball at attitudes the pad cannot give; null in play.</summary>
    public (Vec3 Forward, Vec3 Up)? PreviewAttitude { get; set; }

    /// <summary>Plan 1512: the 3D view's blend alpha between the last two physics ticks (null: draw the snapshot as it is).</summary>
    public double? BlendAlpha { get; set; }

    /// <summary>Plan 1512: the session's tick counter, which says when a new tick arrived.</summary>
    public long TickCounter { get; set; }

    private readonly NavballSmoother _smoother = new();

    /// <summary>The ball-local direction (mesh coordinates) that lies under the reticle at the ball's present pose.</summary>
    public Vector3 BallLocalUnderReticle() => (_ball.Basis.Inverse() * Vector3.Back).Normalized();

    /// <summary>True when the ball currently shows the generated map (the harness asks).</summary>
    public bool ShowsSharpMap => _sharpMaterial is not null && ReferenceEquals(_ball.MaterialOverride, _sharpMaterial);

    private ShaderMaterial? _sharpMaterial;

    private void PollSharpMap()
    {
        if (_sharp && !ShowsSharpMap && _assets.Sharp.IsReady)
            ApplyMap();
    }

    /// <summary>Plan 1527: the sharp ball is the procedural shader (once the glyph field is ready), the original is the install's map on the plain material.</summary>
    private void ApplyMap()
    {
        Material wanted = _material;
        if (_sharp)
        {
            if (_sharpMaterial is null && _assets.Sharp.TryGetTexture() is { } glyphs)
                _sharpMaterial = NavballShader.CreateMaterial(glyphs, _assets.Sharp.Palette);
            if (_sharpMaterial is not null)
                wanted = _sharpMaterial;
        }
        if (!ReferenceEquals(_ball.MaterialOverride, wanted))
        {
            _ball.MaterialOverride = wanted;
            _ballForce = true;
        }
    }

    /// <summary>Milliseconds the worker needed for the generated map (the harness reads it).</summary>
    public double SharpGenerateMilliseconds => _assets.Sharp.GenerateMilliseconds;

    /// <summary>The ball viewport's size in screen pixels (the harness reads it).</summary>
    public Vector2I BallViewportPixels => _viewport.Size;

    /// <summary>
    /// Plan 1490: the viewport holds one texel per screen pixel of the ball, whatever the control's own scale (plan 436), the window's content
    /// scale (the player's UI scale) and the display make of it. Re-measured every refresh; the viewport is resized only when the answer changes.
    /// </summary>
    private void UpdateBallResolution()
    {
        if (!IsInsideTree())
            return;
        var onScreen = (float)(GetGlobalTransform().Scale.X * GetViewport().GetFinalTransform().Scale.X);
        if (!(onScreen > 0.05f) || float.IsInfinity(onScreen))
            return;
        var side = Mathf.Clamp(Mathf.RoundToInt(_logicalSide * onScreen), 64, 3072);
        _pixelScale = side / (float)_logicalSide;
        if (_viewport.Size.X != side)
        {
            _viewport.Size = new Vector2I(side, side);
            _ballForce = true;
        }
    }

    /// <summary>Updates the ball, markers, tab, gauge and readouts from one snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        UpdateBallResolution();
        PollSharpMap();
        // A degenerate attitude pair holds the previous orientation: ball and markers stay together.
        // Plan 1512: ball and markers are drawn between the last two physics ticks, as the 3D view is, so a low tick rate does not step them.
        var smooth = _smoother.Smooth(new NavballSmoother.Inputs(snapshot.VesselForwardInFrame, snapshot.VesselUpInFrame, snapshot.NavReference), TickCounter, PreviewAttitude is null ? BlendAlpha : null);
        var (attitudeForward, attitudeUp) = PreviewAttitude ?? (smooth.Forward, smooth.Up);
        if (NavballPose.TryOrientation(attitudeForward, attitudeUp, out var orientation))
            _orientation = orientation;
        // Plan 1487: the ball's own world is drawn when something in it changed (a craft that holds its attitude re-drew the same 4x multisampled picture every frame), and once a second whatever happened.
        _ballDirty = false;
        var ballBasis = new Basis(ToGodot(_orientation.RowX), ToGodot(_orientation.RowY), ToGodot(_orientation.RowZ)).Transposed();
        if (!_ballBasisWritten || !BasisNear(ballBasis, _lastBallBasis))
        {
            _ball.Basis = ballBasis;
            _lastBallBasis = ballBasis;
            _ballBasisWritten = true;
            _ballDirty = true;
        }

        var frame = smooth.Frame;
        _viewMode = snapshot.EffectiveViewMode;
        Place(NavballSymbols.Symbol.Prograde, frame, frame.Prograde);
        Place(NavballSymbols.Symbol.Retrograde, frame, frame.Retrograde);
        Place(NavballSymbols.Symbol.RadialOut, frame, frame.RadialOut);
        Place(NavballSymbols.Symbol.RadialIn, frame, frame.RadialIn);
        Place(NavballSymbols.Symbol.Normal, frame, frame.Normal);
        Place(NavballSymbols.Symbol.AntiNormal, frame, frame.AntiNormal);
        if (frame.TargetDirection is { } target)
        {
            Place(NavballSymbols.Symbol.Target, frame, target);
            Place(NavballSymbols.Symbol.AntiTarget, frame, -target);
        }
        else
        {
            Hide(NavballSymbols.Symbol.Target);
            Hide(NavballSymbols.Symbol.AntiTarget);
        }
        if (frame.ManoeuvreDirection is { } node)
            Place(NavballSymbols.Symbol.Manoeuvre, frame, node);
        else
            Hide(NavballSymbols.Symbol.Manoeuvre);
        var nowMsec = Time.GetTicksMsec();
        if (_ballDirty || _ballForce || nowMsec - _ballDrawnMsec >= 1000)
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _ballDrawnMsec = nowMsec;
            _ballForce = false;
        }

        _headingDegreesText = HudText.HeadingBoxValue(HudText.HeadingBoxMode.Heading, snapshot);
        // Plan 671: the g mode shows a smoothed value, taken a few times a second, in a tone that warns near the crew's limit.
        var gTone = 0;
        string boxText;
        if (_headingMode == HudText.HeadingBoxMode.GForce)
        {
            var now = Time.GetTicksMsec();
            if (_gNextUpdateMsec == 0 || now >= _gNextUpdateMsec)
            {
                _gSmooth = _gNextUpdateMsec == 0 ? snapshot.GForce : _gSmooth + (snapshot.GForce - _gSmooth) * 0.5;
                _gNextUpdateMsec = now + 250;
            }
            boxText = HudText.GForceText(_gSmooth);
            gTone = HudText.GForceTone(_gSmooth, snapshot.GToleranceG);
        }
        else
        {
            _gNextUpdateMsec = 0;
            boxText = HudText.HeadingBoxValue(_headingMode, snapshot);
        }
        var boxColour = gTone == 2 ? UiTheme.Danger : gTone == 1 ? UiTheme.Warning : UiTheme.Text;
        if (_headingLabel.GetThemeColor("font_color") != boxColour)
            _headingLabel.AddThemeColorOverride("font_color", boxColour);
        if (boxText != _headingBoxText)
        {
            _headingBoxText = boxText;
            _headingLabel.Text = boxText;
            PlaceHeadingPill();
        }
        _modeLabel.Text = HudText.ModeNameForDisplay(snapshot.EffectiveViewMode).ToUpperInvariant();
        _speedCaption.Text = HudText.SpeedCaption(snapshot.EffectiveViewMode);
        _speedValue.Text = HudText.FormatSpeed(HudText.SpeedForMode(snapshot));
        _verticalValue.Text = HudText.FormatSpeed(snapshot.VerticalSpeedMetresPerSecond);
        _throttle = Math.Clamp(snapshot.Throttle, 0.0, 1.0);
        _overlay.QueueRedraw();
        QueueRedraw();
    }

    private void Place(NavballSymbols.Symbol symbol, NavReferenceFrame frame, Vec3 direction)
    {
        var display = NavballPose.MarkerDirection(_orientation, frame, direction);
        _display[symbol] = display;
        var sprite = _markers[symbol];
        // Plan 327: a marker near the rim (its direction 90 degrees from the view axis) shrinks and is held inside the rim, so the whole icon stays visible instead of being cut in half.
        var (position, scale) = FitToDisc(display);
        var newPosition = position * (BallRadius * MarkerRadius);
        var visible = NavballPose.IsFrontHemisphere(display) && !SuppressMarkers;
        // Plan 1487: a marker that did not move is not written (a write is a change of the ball's world and a picture drawn again).
        if (sprite.Visible != visible || (newPosition - sprite.Position).LengthSquared() > 1e-10f || Math.Abs(sprite.Scale.X - scale) > 1e-6f)
        {
            sprite.Position = newPosition;
            sprite.Scale = new Vector3(scale, scale, scale);
            sprite.Visible = visible;
            _ballDirty = true;
        }
    }

    private void Hide(NavballSymbols.Symbol symbol)
    {
        _display.Remove(symbol);
        if (_markers[symbol].Visible)
        {
            _markers[symbol].Visible = false;
            _ballDirty = true;
        }
    }

    private bool _ballDirty;
    private bool _ballForce;
    private bool _ballBasisWritten;
    private Basis _lastBallBasis;
    private ulong _ballDrawnMsec;

    private static bool BasisNear(Basis a, Basis b) =>
        Math.Abs(a.X.X - b.X.X) < 1e-6f && Math.Abs(a.X.Y - b.X.Y) < 1e-6f && Math.Abs(a.X.Z - b.X.Z) < 1e-6f
        && Math.Abs(a.Y.X - b.Y.X) < 1e-6f && Math.Abs(a.Y.Y - b.Y.Y) < 1e-6f && Math.Abs(a.Y.Z - b.Y.Z) < 1e-6f
        && Math.Abs(a.Z.X - b.Z.X) < 1e-6f && Math.Abs(a.Z.Y - b.Z.Y) < 1e-6f && Math.Abs(a.Z.Z - b.Z.Z) < 1e-6f;

    /// <summary>
    /// Plan 321: sets the burn-timer arc's fill (<see cref="Periapsis.Sim.Presentation.BurnInfo.TimerArcFraction"/>), or null to hide it (no manoeuvre node selected).
    /// </summary>
    public void SetBurnArc(double? fraction, IReadOnlyList<Periapsis.Sim.Presentation.BurnBand>? bands = null)
    {
        // Plan 385: the fill is split into the stages' own colours, in proportion to their shares.
        var changed = !SameBands(_burnBands, bands);
        _burnBands = bands is { Count: > 0 } ? new List<Periapsis.Sim.Presentation.BurnBand>(bands) : null;
        if (changed)
            QueueRedraw();
        var value = fraction.HasValue ? Math.Clamp(fraction.Value, 0.0, 1.0) : (double?)null;
        if (value.HasValue == _burnArc.HasValue && (!value.HasValue || Math.Abs(value.Value - _burnArc!.Value) < 1e-6))
            return;
        _burnArc = value;
        QueueRedraw();
    }

    private List<Periapsis.Sim.Presentation.BurnBand>? _burnBands;

    private static bool SameBands(IReadOnlyList<Periapsis.Sim.Presentation.BurnBand>? a, IReadOnlyList<Periapsis.Sim.Presentation.BurnBand>? b)
    {
        var an = a?.Count ?? 0;
        if (an != (b?.Count ?? 0))
            return false;
        for (var i = 0; i < an; i++)
        {
            if (a![i].Stage != b![i].Stage || Math.Abs(a[i].Fraction - b[i].Fraction) > 1e-6)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Plan 416: where each stage's colour sits on the burn arc, as fractions of the whole arc from its bottom (0) to its top (1) (<see cref="Periapsis.Sim.Presentation.BurnBandLayout.Arc"/>): the stage
    /// that fires next at the top of the fill, which is the end that drains. Empty with no bands or no fill.
    /// </summary>
    public IReadOnlyList<(int Stage, double From, double To)> BurnArcSegments()
    {
        var list = new List<(int, double, double)>();
        if (_burnArc is not { } burn || _burnBands is null)
            return list;
        foreach (var span in Periapsis.Sim.Presentation.BurnBandLayout.Arc(_burnBands, burn))
            list.Add((span.Stage, span.From, span.To));
        return list;
    }

    /// <summary>Plan 385: the stage bands the burn arc's fill is split into (empty draws it in one colour).</summary>
    public IReadOnlyList<Periapsis.Sim.Presentation.BurnBand> BurnArcBands => _burnBands ?? (IReadOnlyList<Periapsis.Sim.Presentation.BurnBand>)Array.Empty<Periapsis.Sim.Presentation.BurnBand>();

    /// <summary>The burn-timer arc's fill as drawn, or null while it is hidden (the harness reads it).</summary>
    public double? BurnArcFraction => _burnArc;

    /// <summary>
    /// Plan 386: the suicide burn's tick on the right bezel's arc (the burn-timer arc's scale: 0 a minute out, 1 at the start), or null for none. With no node the arc's track is
    /// drawn for it.
    /// </summary>
    public void SetLandingTick(double? fraction)
    {
        var value = fraction.HasValue ? Math.Clamp(fraction.Value, 0.0, 1.0) : (double?)null;
        if (value.HasValue == _landingTick.HasValue && (!value.HasValue || Math.Abs(value.Value - _landingTick!.Value) < 1e-6))
            return;
        _landingTick = value;
        QueueRedraw();
    }

    /// <summary>Where the suicide burn's tick is on the arc, 0 to 1, or null (the harness reads it).</summary>
    public double? LandingTickFraction => _landingTick;

    /// <summary>The bezel disc's outer radius in pixels.</summary>
    public float OuterRadiusPixels => _outerRadiusPx;

    /// <summary>Hides every marker (the harness samples the bare ball); takes effect at the next <see cref="Refresh"/>.</summary>
    public bool SuppressMarkers { get; set; }

    /// <summary>The smallest scale a marker shrinks to at the rim.</summary>
    public const float MinMarkerScale = 0.45f;

    /// <summary>
    /// Where a marker is drawn and how big, for a display-frame direction (Z toward the viewer): whole and in place while its icon fits inside the ball's disc; nearer the rim the
    /// icon shrinks (to <see cref="MinMarkerScale"/>) and, if it would still cross the rim, is moved inward along its own radial line until its edge touches the rim. The position stays on
    /// the front of the sphere. (Unit sphere; the icon's half-size is half of <see cref="UiTheme.MarkerSize"/>.)
    /// </summary>
    public static (Vector3 Position, float Scale) FitToDisc(Vec3 display)
    {
        var half = UiTheme.MarkerSize * 0.5f;
        var x = (float)display.X;
        var y = (float)display.Y;
        var r = Mathf.Sqrt(x * x + y * y);
        var scale = 1f;
        var placedR = r;
        if (r > 1f - half)
        {
            scale = Mathf.Clamp((1f - r) / half, MinMarkerScale, 1f);
            placedR = Mathf.Min(r, 1f - scale * half);
        }
        var nx = r > 1e-6f ? x / r : 0f;
        var ny = r > 1e-6f ? y / r : 0f;
        return (new Vector3(nx * placedR, ny * placedR, Mathf.Sqrt(Mathf.Max(0f, 1f - placedR * placedR))), scale);
    }

    private static Vector3 ToGodot(Vec3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    // ---- drawing ----

    public override void _Draw()
    {
        // Bezel: dark disc, the accent ring, ticks every 10 degrees (longer every 30), the throttle arc. Behind the ball.
        DrawCircle(_centre, _outerRadiusPx, UiTheme.BezelBg);
        DrawArc(_centre, _outerRadiusPx - UiTheme.Px(UiTheme.OutlineWidth), 0f, Mathf.Tau, 96, UiTheme.Outline, UiTheme.Px(UiTheme.OutlineWidth * 1.5f), true);
        var ballRadiusPx = _ballPx * 0.5f;
        DrawArc(_centre, ballRadiusPx + UiTheme.Px(UiTheme.BallGlowGap), 0f, Mathf.Tau, 96, UiTheme.Glow, UiTheme.Px(UiTheme.OutlineWidth), true);
        for (var degrees = 0; degrees < 360; degrees += 10)
        {
            var angle = Mathf.DegToRad(degrees);
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var major = degrees % 30 == 0;
            var inner = _outerRadiusPx - UiTheme.Px(major ? UiTheme.TickMajorLength : UiTheme.TickMinorLength);
            var outer = _outerRadiusPx - UiTheme.Px(UiTheme.TickInset);
            DrawLine(_centre + direction * inner, _centre + direction * outer, UiTheme.BezelTick, UiTheme.Px(major ? UiTheme.TickMajorWidth : UiTheme.TickMinorWidth), true);
        }

        // Throttle arc down the left side of the bezel, bottom to top; the fill is the accent.
        var gaugeRadius = ballRadiusPx + UiTheme.Px(UiTheme.BezelWidth * 0.42f);
        var start = Mathf.Pi * 0.5f + UiTheme.ThrottleArcMarginRadians;
        var span = Mathf.Pi - 2f * UiTheme.ThrottleArcMarginRadians;
        DrawArc(_centre, gaugeRadius, start, start + span, 48, UiTheme.GaugeTrack, UiTheme.Px(UiTheme.ThrottleArcWidth), true);
        if (_throttle > 0.001)
            DrawArc(_centre, gaugeRadius, start, start + span * (float)_throttle, 48, UiTheme.Accent, UiTheme.Px(UiTheme.ThrottleArcWidth), true);

        // Plan 321: the burn-timer arc down the right side, the mirror of the throttle arc (bottom to top); shown only while a manoeuvre node is selected.
        if (_burnArc is { } burn)
        {
            var burnStart = Mathf.Pi * 0.5f - UiTheme.ThrottleArcMarginRadians;
            DrawArc(_centre, gaugeRadius, burnStart - span, burnStart, 48, UiTheme.GaugeTrack, UiTheme.Px(UiTheme.ThrottleArcWidth), true);
            if (burn > 0.001)
            {
                var total = 0.0;
                if (_burnBands is not null)
                {
                    foreach (var band in _burnBands)
                        total += band.Fraction;
                }
                if (total <= 1e-9)
                    DrawArc(_centre, gaugeRadius, burnStart - span * (float)burn, burnStart, 48, UiTheme.BurnArc, UiTheme.Px(UiTheme.ThrottleArcWidth), true);
                else
                {
                    foreach (var (stage, from, to) in BurnArcSegments())
                        DrawArc(_centre, gaugeRadius, burnStart - span * (float)to, burnStart - span * (float)from, 24, UiTheme.BurnStageColour(stage), UiTheme.Px(UiTheme.ThrottleArcWidth), true);
                }
            }
        }

        // Plan 386: the suicide burn's tick on the same arc (its track is drawn when no node draws it).
        if (_landingTick is { } tick)
        {
            var tickStart = Mathf.Pi * 0.5f - UiTheme.ThrottleArcMarginRadians;
            if (_burnArc is null)
                DrawArc(_centre, gaugeRadius, tickStart - span, tickStart, 48, UiTheme.GaugeTrack, UiTheme.Px(UiTheme.ThrottleArcWidth), true);
            var angle = tickStart - span * (float)tick;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var reach = UiTheme.Px(UiTheme.ThrottleArcWidth) * 1.4f;
            DrawLine(_centre + direction * (gaugeRadius - reach), _centre + direction * (gaugeRadius + reach), UiTheme.MapLanding, UiTheme.Px(UiTheme.ThrottleArcWidth) * 0.7f, true);
        }

        // The mode chip is joined to the bezel by a line.
        var chipY = _modePill.Position.Y + _modePill.Size.Y * 0.5f;
        var dy = chipY - _centre.Y;
        var edgeX = _centre.X + Mathf.Sqrt(Mathf.Max(0f, _outerRadiusPx * _outerRadiusPx - dy * dy));
        DrawLine(new Vector2(edgeX, chipY), new Vector2(_modePill.Position.X, chipY), UiTheme.Outline, UiTheme.Px(UiTheme.OutlineWidth), true);
    }

    /// <summary>
    /// Plan 647: for a marker on the hidden back of the ball, the screen angle (radians, +x right, +y down, as <c>Atan2</c>) of the rim point
    /// to turn toward to bring it into view; null while the marker is on the visible face. Straight behind (no sideways part) points up.
    /// </summary>
    public static float? RimArrowAngle(Vec3 display)
    {
        if (NavballPose.IsFrontHemisphere(display))
            return null;
        var x = (float)display.X;
        var screenY = -(float)display.Y;
        if (Mathf.Sqrt(x * x + screenY * screenY) < 1e-4f)
            return -(float)Math.PI * 0.5f;
        return (float)Math.Atan2(screenY, x);
    }

    private void DrawRimArrow(NavballSymbols.Symbol symbol, Color colour)
    {
        if (SuppressMarkers || !_display.TryGetValue(symbol, out var display) || RimArrowAngle(display) is not { } angle)
            return;
        var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        var perp = new Vector2(-dir.Y, dir.X);
        var baseRadius = _ballPx * 0.5f + UiTheme.Px(UiTheme.BallGlowGap) + UiTheme.Px(2f);
        var length = UiTheme.Px(11f);
        var halfWidth = UiTheme.Px(7f);
        var points = new[]
        {
            _centre + dir * (baseRadius + length),
            _centre + dir * baseRadius + perp * halfWidth,
            _centre + dir * baseRadius - perp * halfWidth,
        };
        _overlay.DrawColoredPolygon(points, colour);
        _overlay.DrawPolyline(new[] { points[0], points[1], points[2], points[0] }, new Color(0f, 0f, 0f, 0.8f), UiTheme.Px(1f), true);
    }

    private void DrawOverlay()
    {
        DrawRimArrow(NavballSymbols.Symbol.Target, UiTheme.MarkerTarget);
        DrawRimArrow(NavballSymbols.Symbol.Manoeuvre, UiTheme.MarkerManoeuvre);
        // The nose reticle: the craft's wings and a diamond, fixed at the centre of the face (the nose is always there).
        var w = UiTheme.Px(UiTheme.ReticleHalfWidth);
        var line = UiTheme.Px(UiTheme.ReticleLineWidth);
        var gap = UiTheme.Px(UiTheme.ReticleGap);
        var colour = UiTheme.Reticle;
        _overlay.DrawLine(_centre + new Vector2(-w, 0), _centre + new Vector2(-gap, 0), colour, line, true);
        _overlay.DrawLine(_centre + new Vector2(gap, 0), _centre + new Vector2(w, 0), colour, line, true);
        _overlay.DrawLine(_centre + new Vector2(-w, 0), _centre + new Vector2(-w, UiTheme.Px(UiTheme.ReticleDrop)), colour, line, true);
        _overlay.DrawLine(_centre + new Vector2(w, 0), _centre + new Vector2(w, UiTheme.Px(UiTheme.ReticleDrop)), colour, line, true);
        var d = UiTheme.Px(UiTheme.ReticleDiamond);
        _overlay.DrawPolyline(new[] { _centre + new Vector2(0, -d), _centre + new Vector2(d, 0), _centre + new Vector2(0, d), _centre + new Vector2(-d, 0), _centre + new Vector2(0, -d) }, colour, line, true);
    }

    // ---- harness readings ----

    /// <summary>The compass heading as text, for example <c>090°</c>, whatever the box above the ball shows.</summary>
    public string HeadingText => _headingDegreesText;

    /// <summary>The text of the box above the ball in its current mode (plan 386), for example <c>1,234 m</c>.</summary>
    public string HeadingBoxText => _headingLabel.Text;

    /// <summary>Plan 386: the box above the ball, for the harness (position, size, icon visibility, click).</summary>
    public Control HeadingBox => _headingPill;

    /// <summary>The visible icon of the box: "radar", "waves" or "" for the heading.</summary>
    public string HeadingBoxIcon => _radarIcon.Visible ? "radar" : _wavesIcon.Visible ? "waves" : "";

    /// <summary>The caption over the big speed value, "SURFACE VELOCITY", "ORBITAL VELOCITY" or "TARGET VELOCITY" (plan 308: the harness reads it after a view-mode key).</summary>
    public string SpeedCaptionText => _speedCaption.Text;

    /// <summary>The big speed value's text.</summary>
    public string SpeedValueText => _speedValue.Text;

    /// <summary>The speed-mode chip's text, "SURFACE", "ORBIT" or "TARGET" (Plan 416).</summary>
    public string ModeText => _modeLabel.Text;

    /// <summary>Plan 436: the player's size factor for the whole instrument (ball, bezel and its readouts), applied as the control's scale about its top-left corner.</summary>
    public float UserScale { get; private set; } = 1f;

    /// <summary>Plan 436: sets <see cref="UserScale"/>.</summary>
    public void SetUserScale(float scale)
    {
        UserScale = scale;
        PivotOffset = Vector2.Zero;
        Scale = new Vector2(scale, scale);
    }

    /// <summary>Plan 436: the size the instrument takes on screen (its size times <see cref="UserScale"/>).</summary>
    public Vector2 FootprintSize => Size * UserScale;

    /// <summary>Plan 436: the ball centre in the parent's coordinates relative to the instrument's position (scaled).</summary>
    public Vector2 ScaledBallCentre => _centre * UserScale;

    /// <summary>Plan 436: the bezel's outer radius on screen.</summary>
    public float ScaledOuterRadius => _outerRadiusPx * UserScale;

    /// <summary>The ball centre in this control's pixel coordinates.</summary>
    public Vector2 BallCentre => _centre;

    /// <summary>The ball's radius in pixels.</summary>
    public float BallRadiusPixels => _ballPx * 0.5f;

    /// <summary>
    /// Where a marker is drawn, in pixels from the ball centre (+x right, +y down), read from the rendered node through the ball camera,
    /// or null when it is hidden (far side, or no target/node). This reads the marker node, not the pose rule, so it catches a placement slip.
    /// </summary>
    public Vector2? MarkerOffsetPixels(NavballSymbols.Symbol symbol)
    {
        var sprite = _markers[symbol];
        if (!sprite.Visible)
            return null;
        var projected = _camera.UnprojectPosition(sprite.Position);
        var origin = _camera.UnprojectPosition(Vector3.Zero);
        return (projected - origin) / _pixelScale;
    }

    private Periapsis.Sim.Presentation.FlightViewMode _viewMode;

    private sealed partial class MarkerHover : Control
    {
        private readonly Func<Vector2, string> _text;

        public MarkerHover(Func<Vector2, string> text) => _text = text;

        public override string _GetTooltip(Vector2 atPosition) => _text(atPosition);
    }

    /// <summary>Plan 831: the symbol whose marker is visible and nearest to a point of this control within a marker's size, or null.</summary>
    public NavballSymbols.Symbol? MarkerAt(Vector2 position)
    {
        NavballSymbols.Symbol? best = null;
        double bestDistance = UiTheme.Px(UiTheme.MarkerSize) * 0.6;
        foreach (var symbol in Enum.GetValues<NavballSymbols.Symbol>())
        {
            if (MarkerOffsetPixels(symbol) is not { } offset)
                continue;
            double distance = (_centre + offset - position).Length();
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = symbol;
            }
        }
        return best;
    }

    /// <summary>Plan 831: the hover text of the marker under a point, "" when none.</summary>
    public string MarkerTooltipAt(Vector2 position) =>
        MarkerAt(position) is { } symbol ? Periapsis.Sim.Presentation.HudText.NavMarkerName(NavballSymbols.TitleOf(symbol), _viewMode) : "";

    /// <summary>The marker's display-frame direction as last placed, or null when hidden.</summary>
    public Vec3? MarkerDisplayDirection(NavballSymbols.Symbol symbol) => _display.TryGetValue(symbol, out var d) ? d : null;

    /// <summary>
    /// For the pad zenith check: the colour map averaged over the rows around the painted zenith pole and around the opposite pole (the pole
    /// texel is a single point where the map converges, so a row band is the colour a pixel there should show), and the mean of the 15 by 15
    /// pixels at the centre of the rendered ball.
    /// </summary>
    public (Color Zenith, Color Nadir, Color Rendered)? PoleColours()
    {
        if (_assets.Albedo?.GetImage() is not { } albedo)
            return null;
        if (albedo.IsCompressed())
            albedo.Decompress();
        var w = albedo.GetWidth();
        var h = albedo.GetHeight();
        var row = Mathf.Clamp((int)(_assets.ZenithUv.Y * h), 0, h - 1);
        const int band = 8;
        var zenithRows = row < h / 2 ? (0, band) : (h - band, h);
        var nadirRows = row < h / 2 ? (h - band, h) : (0, band);
        var image = _viewport.GetTexture().GetImage();
        var cx = image.GetWidth() / 2;
        var cy = image.GetHeight() / 2;
        return (Mean(albedo, 0, w, zenithRows.Item1, zenithRows.Item2), Mean(albedo, 0, w, nadirRows.Item1, nadirRows.Item2),
            Mean(image, cx - 7, cx + 8, cy - 7, cy + 8));
    }

    private static Color Mean(Image image, int x0, int x1, int y0, int y1)
    {
        double r = 0, g = 0, b = 0;
        var n = 0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var c = image.GetPixel(x, y);
                r += c.R;
                g += c.G;
                b += c.B;
                n++;
            }
        }
        return new Color((float)(r / n), (float)(g / n), (float)(b / n));
    }

    /// <summary>The ball's viewport image, for harness sampling.</summary>
    public Image BallImage() => _viewport.GetTexture().GetImage();
}
