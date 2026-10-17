// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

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
    private readonly Camera3D _camera;
    private readonly Node3D _ball;
    private readonly Dictionary<NavballSymbols.Symbol, Sprite3D> _markers = new();
    private readonly Control _overlay;
    private readonly Label _headingLabel;
    private readonly Label _speedValue;
    private readonly Label _speedCaption;
    private readonly Label _verticalValue;
    private readonly Label _throttleLabel;
    private readonly Label _modeLabel;
    private readonly float _ballPx;
    private readonly float _outerRadiusPx;
    private readonly Vector2 _centre;
    private readonly PanelContainer _headingPill;
    private readonly PanelContainer _modePill;
    private readonly Control _speedBox;
    private readonly Control _verticalBox;

    private NavballPose.NavballOrientation _orientation = new(new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
    private double _throttle;
    private double? _burnArc;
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
        _viewport = new SubViewport
        {
            Size = new Vector2I(side, side), TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = CameraSize, Position = new Vector3(0, 0, 5), Near = 0.1f, Far = 20f };
        _viewport.AddChild(_camera);
        _ball = new MeshInstance3D { Mesh = assets.BallMesh, MaterialOverride = BallMaterial(assets.Albedo), Name = "NavSphere" };
        _viewport.AddChild(_ball);
        foreach (var symbol in Enum.GetValues<NavballSymbols.Symbol>())
        {
            var sprite = new Sprite3D
            {
                Texture = NavballSymbols.Get(symbol), Shaded = false, DoubleSided = true,
                PixelSize = UiTheme.MarkerSize * BallRadius / 48f, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
                Name = symbol.ToString(), Visible = false,
            };
            _markers[symbol] = sprite;
            _viewport.AddChild(sprite);
        }
        var container = new SubViewportContainer
        {
            Stretch = true, MouseFilter = MouseFilterEnum.Ignore,
            Position = _centre - new Vector2(side, side) * 0.5f, Size = new Vector2(side, side),
        };
        container.AddChild(_viewport);
        AddChild(container);

        // The bezel is drawn by this control (behind the ball); the reticle on top by the overlay.
        _overlay = new Control { MouseFilter = MouseFilterEnum.Ignore, Size = Size };
        _overlay.Draw += DrawOverlay;
        AddChild(_overlay);

        var (headingPill, headingLabel) = UiKit.Pill("000°", UiTheme.FontHeading);
        _headingPill = headingPill;
        _headingLabel = headingLabel;
        _headingPill.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.HeadingPillWidth), 0);
        AddChild(_headingPill);

        var (modePill, modeLabel) = UiKit.Pill("SURFACE", UiTheme.FontChip, active: false);
        _modePill = modePill;
        _modeLabel = modeLabel;
        AddChild(_modePill);

        var (speedBox, speedValue) = UiKit.Readout("SURFACE VELOCITY", "0.0 m/s", HorizontalAlignment.Right);
        _speedBox = speedBox;
        _speedValue = speedValue;
        _speedCaption = (Label)speedBox.GetChild(0);
        AddChild(_speedBox);
        var (verticalBox, verticalValue) = UiKit.Readout("VERTICAL VELOCITY", "0.0 m/s", HorizontalAlignment.Left);
        _verticalBox = verticalBox;
        _verticalValue = verticalValue;
        AddChild(_verticalBox);

        _throttleLabel = UiKit.Text("THROTTLE 0%", UiTheme.FontCaption, UiTheme.TextDim);
        _throttleLabel.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(_throttleLabel);
    }

    public override void _Ready() => Layout();

    private void Layout()
    {
        // Resolved at the next frame, once the labels know their sizes.
        CallDeferred(nameof(PlaceChildren));
    }

    private void PlaceChildren()
    {
        _headingPill.ResetSize();
        _headingPill.Position = new Vector2(_centre.X - _headingPill.Size.X * 0.5f, _centre.Y - _outerRadiusPx - _headingPill.Size.Y * 0.5f);
        _modePill.ResetSize();
        _modePill.Position = new Vector2(_centre.X + _outerRadiusPx + UiTheme.Px(UiTheme.ModeChipOffset), _centre.Y - _modePill.Size.Y * 0.5f - _outerRadiusPx * UiTheme.ChipHeightFraction);
        _speedBox.ResetSize();
        _speedBox.Position = new Vector2(_centre.X - _outerRadiusPx - UiTheme.Px(UiTheme.ReadoutOffset) - _speedBox.Size.X, _centre.Y + _outerRadiusPx * UiTheme.ReadoutHeightFraction - _speedBox.Size.Y);
        _verticalBox.ResetSize();
        _verticalBox.Position = new Vector2(_centre.X + _outerRadiusPx + UiTheme.Px(UiTheme.ReadoutOffset), _centre.Y + _outerRadiusPx * UiTheme.ReadoutHeightFraction - _verticalBox.Size.Y);
        _throttleLabel.ResetSize();
        _throttleLabel.Position = new Vector2(_centre.X - _throttleLabel.Size.X * 0.5f, _centre.Y + _outerRadiusPx + UiTheme.Px(UiTheme.ThrottleLabelGap));
        QueueRedraw();
    }

    private static StandardMaterial3D BallMaterial(Texture2D? albedo)
    {
        // Unlit, on purpose: an instrument has to stay legible whatever the sun does.
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
        if (albedo is not null)
            material.AlbedoTexture = albedo;
        else
            material.AlbedoColor = UiTheme.TextDisabled;
        return material;
    }

    /// <summary>Updates the ball, markers, tab, gauge and readouts from one snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        // A degenerate attitude pair holds the previous orientation: ball and markers stay together.
        if (NavballPose.TryOrientation(snapshot.VesselForwardInFrame, snapshot.VesselUpInFrame, out var orientation))
            _orientation = orientation;
        _ball.Basis = new Basis(ToGodot(_orientation.RowX), ToGodot(_orientation.RowY), ToGodot(_orientation.RowZ)).Transposed();

        var frame = snapshot.NavReference;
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

        var heading = ((int)Math.Round(snapshot.HeadingDegrees, MidpointRounding.AwayFromZero)) % 360;
        _headingLabel.Text = heading.ToString("000", CultureInfo.InvariantCulture) + "°";
        _modeLabel.Text = HudText.ModeNameForDisplay(snapshot.EffectiveViewMode).ToUpperInvariant();
        _speedCaption.Text = HudText.SpeedCaption(snapshot.EffectiveViewMode);
        _speedValue.Text = HudText.FormatSpeed(HudText.SpeedForMode(snapshot));
        _verticalValue.Text = HudText.FormatSpeed(snapshot.VerticalSpeedMetresPerSecond);
        _throttle = Math.Clamp(snapshot.Throttle, 0.0, 1.0);
        _throttleLabel.Text = "THROTTLE " + Math.Round(_throttle * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%";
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
        sprite.Position = position * (BallRadius * MarkerRadius);
        sprite.Scale = new Vector3(scale, scale, scale);
        sprite.Visible = NavballPose.IsFrontHemisphere(display) && !SuppressMarkers;
    }

    private void Hide(NavballSymbols.Symbol symbol)
    {
        _display.Remove(symbol);
        _markers[symbol].Visible = false;
    }

    /// <summary>
    /// Plan 321: sets the burn-timer arc's fill (<see cref="Periapsis.Sim.Presentation.BurnInfo.TimerArcFraction"/>), or null to hide it (no manoeuvre node selected).
    /// </summary>
    public void SetBurnArc(double? fraction)
    {
        var value = fraction.HasValue ? Math.Clamp(fraction.Value, 0.0, 1.0) : (double?)null;
        if (value.HasValue == _burnArc.HasValue && (!value.HasValue || Math.Abs(value.Value - _burnArc!.Value) < 1e-6))
            return;
        _burnArc = value;
        QueueRedraw();
    }

    /// <summary>The burn-timer arc's fill as drawn, or null while it is hidden (the harness reads it).</summary>
    public double? BurnArcFraction => _burnArc;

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
                DrawArc(_centre, gaugeRadius, burnStart - span * (float)burn, burnStart, 48, UiTheme.BurnArc, UiTheme.Px(UiTheme.ThrottleArcWidth), true);
        }

        // The mode chip is joined to the bezel by a line.
        var chipY = _modePill.Position.Y + _modePill.Size.Y * 0.5f;
        var dy = chipY - _centre.Y;
        var edgeX = _centre.X + Mathf.Sqrt(Mathf.Max(0f, _outerRadiusPx * _outerRadiusPx - dy * dy));
        DrawLine(new Vector2(edgeX, chipY), new Vector2(_modePill.Position.X, chipY), UiTheme.Outline, UiTheme.Px(UiTheme.OutlineWidth), true);
    }

    private void DrawOverlay()
    {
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

    /// <summary>The heading tab's text, for example <c>090°</c>.</summary>
    public string HeadingText => _headingLabel.Text;

    /// <summary>The caption over the big speed value, "SURFACE VELOCITY", "ORBITAL VELOCITY" or "TARGET VELOCITY" (plan 308: the harness reads it after a view-mode key).</summary>
    public string SpeedCaptionText => _speedCaption.Text;

    /// <summary>The big speed value's text.</summary>
    public string SpeedValueText => _speedValue.Text;

    /// <summary>The speed-mode chip's text, "SURFACE", "ORBIT" or "DOCKING".</summary>
    public string ModeText => _modeLabel.Text;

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
        return projected - origin;
    }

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
