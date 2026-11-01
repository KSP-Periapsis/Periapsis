// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 740: a small pink dot on the target vessel in the flight view, with its distance beside it, while the target is between
/// <see cref="MinRangeMetres"/> and <see cref="MaxRangeMetres"/>. Projected through the flight camera once a frame (one vessel, no per-part work);
/// hidden with no vessel target, when the target is behind the camera or off screen, or outside the range.
/// </summary>
public sealed partial class FlightTargetMarker : Control
{
    /// <summary>The marker is shown up to this distance, metres [owner, 2026-10-29].</summary>
    public const double MaxRangeMetres = 1000.0;

    /// <summary>Closer than this the craft itself is visible and the marker is hidden, metres [owner, 2026-10-29].</summary>
    public const double MinRangeMetres = 100.0;

    private readonly DemoFreePlaySession _session;
    private Vector2 _screen;
    private string _text = "";
    private bool _shown;

    public FlightTargetMarker(DemoFreePlaySession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>True while the marker is drawn (for the harness).</summary>
    public bool Shown => _shown;

    /// <summary>The marker's screen position at the last update.</summary>
    public Vector2 Screen => _screen;

    /// <summary>The distance text at the last update.</summary>
    public string Text => _text;

    /// <summary>True when a target at <paramref name="metres"/> is in the marked range.</summary>
    public static bool InRange(double metres) => metres >= MinRangeMetres && metres <= MaxRangeMetres;

    /// <summary>Places the marker for this frame.</summary>
    public void Update(Camera3D camera, RenderFrameSnapshot frame)
    {
        var shown = false;
        var screen = Vector2.Zero;
        var text = "";
        if (_session.TargetKind == TargetKind.Vessel && _session.TargetVesselIndex is int index && index < frame.Vessels.Count
            && _session.TryGetTargetRelativeMotion(out var delta, out _) && InRange(delta.Magnitude))
        {
            var world = GodotFrames.Position(frame.Vessels[index]);
            if (_session.TargetPortGeometry() is { } port)
                world += GodotFrames.Direction(port.Offset); // plan 1350: the marker sits on the targeted docking port
            var size = GetViewportRect().Size;
            if (!camera.IsPositionBehind(world))
            {
                screen = camera.UnprojectPosition(world);
                shown = screen.X >= 0 && screen.Y >= 0 && screen.X <= size.X && screen.Y <= size.Y;
                text = delta.Magnitude.ToString("0", CultureInfo.InvariantCulture) + " m";
            }
        }
        if (shown == _shown && text == _text && screen.IsEqualApprox(_screen))
            return;
        _shown = shown;
        _text = text;
        _screen = screen;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_shown)
            return;
        var colour = UiTheme.MapTarget;
        var dark = new Color(0f, 0f, 0f, 0.65f);
        var radius = UiTheme.Px(4f);
        DrawCircle(_screen, radius + UiTheme.Px(1.5f), dark);
        DrawCircle(_screen, radius, colour);
        var font = ThemeDB.FallbackFont;
        var fontSize = UiTheme.PxI(UiTheme.FontBody);
        var at = _screen + new Vector2(radius + UiTheme.Px(6f), fontSize * 0.35f);
        DrawString(font, at + new Vector2(1, 1), _text, HorizontalAlignment.Left, -1, fontSize, dark);
        DrawString(font, at, _text, HorizontalAlignment.Left, -1, fontSize, colour);
    }
}
