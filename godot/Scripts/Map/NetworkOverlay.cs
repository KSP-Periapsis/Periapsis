// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The map's link lines (plan 429, commnet step 07): a flat 2D overlay, like the burn arrows, that draws a line between the screen positions of the two ends of each link, coloured by the
/// strength band (<see cref="UiTheme.NetBand"/>), thicker on the active vessel's path home, dashed and dim for a pair a body blocks. What to draw is the shared
/// <c>NetworkOverlayModel</c>; this control only projects (the head clips every line to the viewport, so two points a very large distance apart cannot overflow) and draws. It is redrawn only
/// when a line moved.
/// </summary>
public sealed partial class NetworkOverlay : Control
{
    /// <summary>One line as drawn: screen ends, colour, width, dashed.</summary>
    public readonly record struct Segment(Vector2 From, Vector2 To, Color Colour, float Width, bool Dashed, bool OnPath);

    private readonly List<Segment> _segments = new();
    private readonly List<Segment> _drawn = new();

    public NetworkOverlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Name = "NetworkOverlay";
    }

    /// <summary>The lines placed this frame, as screen positions.</summary>
    public IReadOnlyList<Segment> Segments => _segments;

    /// <summary>Starts a frame: no lines.</summary>
    public void Begin() => _segments.Clear();

    /// <summary>
    /// Adds a line from <paramref name="from"/> to <paramref name="to"/> (screen pixels, either may be far off screen), clipped to the viewport; nothing is added when none of it is on screen.
    /// </summary>
    public bool Add(Vector2 from, Vector2 to, Color colour, float width, bool dashed, bool onPath)
    {
        var rect = new Rect2(Vector2.Zero, GetViewportRect().Size);
        if (!ClipToRect(rect, ref from, ref to))
            return false;
        _segments.Add(new Segment(from, to, colour, width, dashed, onPath));
        return true;
    }

    /// <summary>Ends a frame: redraws when a line changed.</summary>
    public void End()
    {
        var same = _segments.Count == _drawn.Count;
        for (var i = 0; same && i < _segments.Count; i++)
            same = _segments[i] == _drawn[i];
        if (same)
            return;
        _drawn.Clear();
        _drawn.AddRange(_segments);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var s in _drawn)
        {
            var width = UiTheme.Px(s.Width);
            if (!s.Dashed)
            {
                DrawLine(s.From, s.To, s.Colour, width, antialiased: true);
                continue;
            }
            var length = s.From.DistanceTo(s.To);
            if (length < 1e-3f)
                continue;
            var dash = UiTheme.Px(UiTheme.NetDash);
            var direction = (s.To - s.From) / length;
            for (var at = 0f; at < length; at += dash * 2f)
                DrawLine(s.From + direction * at, s.From + direction * Math.Min(length, at + dash), s.Colour, width);
        }
    }

    /// <summary>Liang-Barsky: clips the segment to <paramref name="rect"/>; false when none of it is inside.</summary>
    public static bool ClipToRect(Rect2 rect, ref Vector2 a, ref Vector2 b)
    {
        double t0 = 0.0, t1 = 1.0;
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double[] p = { -dx, dx, -dy, dy };
        double[] q = { a.X - rect.Position.X, rect.End.X - a.X, a.Y - rect.Position.Y, rect.End.Y - a.Y };
        for (var i = 0; i < 4; i++)
        {
            if (Math.Abs(p[i]) < 1e-12)
            {
                if (q[i] < 0)
                    return false;
                continue;
            }
            var t = q[i] / p[i];
            if (p[i] < 0)
            {
                if (t > t1)
                    return false;
                t0 = Math.Max(t0, t);
            }
            else
            {
                if (t < t0)
                    return false;
                t1 = Math.Min(t1, t);
            }
        }
        var from = new Vector2((float)(a.X + t0 * dx), (float)(a.Y + t0 * dy));
        var to = new Vector2((float)(a.X + t1 * dx), (float)(a.Y + t1 * dy));
        a = from;
        b = to;
        return true;
    }
}
