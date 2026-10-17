// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The burn arrows of the map's manoeuvre nodes (plan 270): for each node a line from its dot a fixed number of pixels long in the screen direction of its burn,
/// with a head, in the arrow colour of <see cref="UiTheme"/>. A flat 2D overlay: the direction is the node's burn in the orbital frame at its own epoch (the shared
/// <c>ManoeuvreNodeMarker.BurnDirection</c>) projected to the screen by the head, so the arrow reads the burn's direction in the view and not its size.
/// </summary>
public sealed partial class ManoeuvreOverlay : Control
{
    private readonly List<(Vector2 From, Vector2 To)> _arrows = new();

    public ManoeuvreOverlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>The arrows drawn now, as screen positions (from the node's dot to the arrow's tip).</summary>
    public IReadOnlyList<(Vector2 From, Vector2 To)> Arrows => _arrows;

    /// <summary>Starts a frame: no arrows.</summary>
    public void Begin() => _arrows.Clear();

    /// <summary>Adds an arrow from <paramref name="from"/> in the screen direction <paramref name="direction"/> (any length; normalised here).</summary>
    public void Add(Vector2 from, Vector2 direction)
    {
        var length = direction.Length();
        if (length < 1e-6f)
            return;
        _arrows.Add((from, from + direction / length * UiTheme.Px(UiTheme.MapBurnArrowLength)));
    }

    /// <summary>Ends a frame: redraws.</summary>
    public void End()
    {
        // Plan 331: redrawn only when an arrow moved (a canvas item redraw every frame is wasted while the map stands still).
        var same = _arrows.Count == _drawn.Count;
        for (var i = 0; same && i < _arrows.Count; i++)
            same = _arrows[i] == _drawn[i];
        if (same)
            return;
        _drawn.Clear();
        _drawn.AddRange(_arrows);
        QueueRedraw();
    }

    private readonly List<(Vector2 From, Vector2 To)> _drawn = new();

    public override void _Draw()
    {
        var width = UiTheme.Px(UiTheme.MapBurnArrowWidth);
        var head = UiTheme.Px(UiTheme.MapBurnArrowHead);
        foreach (var (from, to) in _arrows)
        {
            DrawLine(from, to, UiTheme.MapBurnArrow, width, antialiased: true);
            var back = (from - to).Normalized() * head;
            DrawLine(to, to + back.Rotated(UiTheme.MapBurnArrowHeadAngle), UiTheme.MapBurnArrow, width, antialiased: true);
            DrawLine(to, to + back.Rotated(-UiTheme.MapBurnArrowHeadAngle), UiTheme.MapBurnArrow, width, antialiased: true);
        }
    }
}
