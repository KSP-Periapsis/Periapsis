// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 426: a small filled triangle beside a value that shows which way it last moved: up in the good colour, down in the bad one, nothing for none. Drawn as a polygon, so it needs no glyph of the font.
/// </summary>
public sealed partial class TrendArrow : Control
{
    private int _direction;

    public TrendArrow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(UiTheme.Px(12f), UiTheme.Px(16f));
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>1 up, -1 down, 0 none.</summary>
    public int Direction
    {
        get => _direction;
        set
        {
            var clamped = System.Math.Sign(value);
            if (clamped == _direction)
                return;
            _direction = clamped;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_direction == 0)
            return;
        var w = Size.X;
        var h = Size.Y;
        var up = _direction > 0;
        var margin = UiTheme.Px(2f);
        var points = up
            ? new[] { new Vector2(w * 0.5f, margin), new Vector2(w - margin, h - margin), new Vector2(margin, h - margin) }
            : new[] { new Vector2(margin, margin), new Vector2(w - margin, margin), new Vector2(w * 0.5f, h - margin) };
        DrawColoredPolygon(points, up ? UiTheme.Good : UiTheme.Bad);
    }
}
