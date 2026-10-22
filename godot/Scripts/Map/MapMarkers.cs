// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The map's 2D overlay (plan 269): the apoapsis and periapsis dots with their altitude labels, the vessel's dot and the bodies' names, each a kit
/// control (<see cref="UiKit"/>) placed at the screen position of a world point. A point behind the camera or off screen hides its control. The texts come
/// from the shared sampler (<c>OrbitLines.MarkerLabel</c> through <c>HudText</c>), the colours from <see cref="UiTheme"/>.
/// </summary>
public sealed partial class MapMarkers : Control
{
    private sealed class Item
    {
        public Panel? Dot;
        public Control Label = null!;
        public Label Text = null!;
        public bool Used;
        public Vector2 Anchor;
        public float DotSize;
        // Plan 331: what the engine controls hold now, so a frame touches one only when its value changed (every call is a round trip into the engine).
        public StyleBoxFlat? DotStyle;
        public Color? Outline;
        public Color DotColor;
        public Vector2 DotPosition = new(float.NaN, float.NaN);
        public float DotSizeSet = -1f;
        public bool DotShown, LabelShown;
        public float AlphaSet = 1f;
        public string? TextSet;
        public Color FontColor;
        public bool HaveFontColor;
        public Vector2 LabelSize;
        public Vector2 LabelPosition = new(float.NaN, float.NaN);
    }

    private readonly Dictionary<string, Item> _items = new();

    /// <summary>Screen position of every marker placed this frame, by key (for picking and for the harness).</summary>
    public Dictionary<string, Vector2> Screen { get; } = new();

    /// <summary>The label text of every marker shown this frame, by key.</summary>
    public Dictionary<string, string> Texts { get; } = new();

    /// <summary>The screen rectangle of every label shown this frame, by key, after overlap avoidance (for the harness).</summary>
    public Dictionary<string, Rect2> LabelRects { get; } = new();

    private readonly List<string> _order = new();

    public MapMarkers()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Starts a frame: every marker is hidden again unless placed.</summary>
    public void Begin()
    {
        foreach (var item in _items.Values)
            item.Used = false;
        Screen.Clear();
        Texts.Clear();
        Outlines.Clear();
        LabelRects.Clear();
        _order.Clear();
    }

    /// <summary>Places one marker at a world position: a dot (when <paramref name="dot"/>) and a label beside it.</summary>
    /// <param name="key">Stable id of the marker.</param>
    /// <param name="world">Position in the map's world space.</param>
    /// <param name="camera">The map camera.</param>
    /// <param name="color">Dot and label colour.</param>
    /// <param name="text">Label text; empty for a dot alone.</param>
    /// <param name="dot">Draw the dot.</param>
    /// <param name="pill">Draw the label as a kit pill (else plain text).</param>
    /// <param name="dotPixels">The dot's diameter in unscaled pixels (default <see cref="UiTheme.MapDotSize"/>).</param>
    /// <param name="outline">Plan 484: a ring round the dot in this colour (the waypoints of the chosen contract), or null for the thin dark edge every dot has.</param>
    /// <param name="labelShiftPixels">Plan 508: moves the label right of where it would sit (a body's name goes past the edge of its disc, not over its middle).</param>
    /// <param name="labelAlpha">Plan 515: the label's opacity, 0 to 1 (a body's name fading with its lines).</param>
    public void Place(string key, Vector3 world, Camera3D camera, Color color, string text, bool dot, bool pill, float? dotPixels = null, Color? outline = null, float labelShiftPixels = 0f, float labelAlpha = 1f)
    {
        if (camera.IsPositionBehind(world))
            return;
        var screen = camera.UnprojectPosition(world);
        var size = GetViewportRect().Size;
        if (screen.X < -50 || screen.Y < -50 || screen.X > size.X + 50 || screen.Y > size.Y + 50)
            return;
        PlaceAt(key, screen, color, text, dot, pill, dotPixels, outline, labelShiftPixels);
        var item = _items[key];
        if (System.Math.Abs(item.AlphaSet - labelAlpha) > 1e-3f)
        {
            item.Label.Modulate = new Color(1f, 1f, 1f, labelAlpha);
            item.AlphaSet = labelAlpha;
        }
    }

    /// <summary>Places a dot alone at a screen position (the preview of where a click would put a node).</summary>
    public void PlaceScreen(string key, Vector2 screen, Color color, float dotPixels) =>
        PlaceAt(key, screen, color, "", dot: true, pill: false, dotPixels);

    /// <summary>The outline each dot of this frame was placed with, by key (for the harness).</summary>
    public Dictionary<string, Color> Outlines { get; } = new();

    private void PlaceAt(string key, Vector2 screen, Color color, string text, bool dot, bool pill, float? dotPixels, Color? outline = null, float labelShiftPixels = 0f)
    {
        if (outline is { } ring)
            Outlines[key] = ring;
        else
            Outlines.Remove(key);
        if (!_items.TryGetValue(key, out var item))
        {
            item = Make(dot, pill, color);
            _items[key] = item;
        }
        item.Used = true;
        _order.Add(key);
        Screen[key] = screen;
        Texts[key] = text;
        var dotSize = UiTheme.Px(dotPixels ?? UiTheme.MapDotSize);
        item.Anchor = screen;
        item.DotSize = dotSize;
        if (item.Dot is { } d)
        {
            if (!item.DotShown)
            {
                d.Visible = true;
                item.DotShown = true;
            }
            if (item.DotSizeSet != dotSize)
            {
                d.Size = new Vector2(dotSize, dotSize);
                item.DotSizeSet = dotSize;
            }
            var dotPosition = screen - new Vector2(dotSize, dotSize) * 0.5f;
            if (dotPosition != item.DotPosition)
            {
                d.Position = dotPosition;
                item.DotPosition = dotPosition;
            }
            item.DotStyle ??= (StyleBoxFlat)d.GetThemeStylebox("panel");
            if (color != item.DotColor)
            {
                item.DotStyle.BgColor = color;
                item.DotColor = color;
            }
            if (outline != item.Outline)
            {
                item.Outline = outline;
                if (outline is { } o)
                {
                    item.DotStyle.BorderColor = o;
                    item.DotStyle.SetBorderWidthAll(Mathf.Max(2, Mathf.RoundToInt(UiTheme.Px(3f))));
                }
                else
                {
                    item.DotStyle.BorderColor = UiTheme.BezelBg;
                    item.DotStyle.SetBorderWidthAll(1);
                }
            }
        }
        var showLabel = text.Length > 0;
        if (item.LabelShown != showLabel)
        {
            item.Label.Visible = showLabel;
            item.LabelShown = showLabel;
        }
        if (showLabel)
        {
            var fontColor = pill ? UiTheme.Text : color;
            if (!item.HaveFontColor || fontColor != item.FontColor)
            {
                item.Text.AddThemeColorOverride("font_color", fontColor);
                item.FontColor = fontColor;
                item.HaveFontColor = true;
            }
            if (text != item.TextSet)
            {
                item.Text.Text = text;
                item.TextSet = text;
                item.LabelSize = item.Label.GetCombinedMinimumSize();
                item.Label.Size = item.LabelSize;
            }
            SetLabelPosition(item, screen + new Vector2((dotSize * 0.8f) + labelShiftPixels, -item.LabelSize.Y * 0.5f));
        }
    }

    private static void SetLabelPosition(Item item, Vector2 position)
    {
        if (position == item.LabelPosition)
            return;
        item.Label.Position = position;
        item.LabelPosition = position;
    }

    /// <summary>Ends a frame: hides the markers that were not placed, then moves labels off each other (first placed keeps its spot).</summary>
    public void End()
    {
        Declutter();
        foreach (var item in _items.Values)
        {
            if (item.Used)
                continue;
            if (item.Dot is not null && item.DotShown)
            {
                item.Dot.Visible = false;
                item.DotShown = false;
            }
            if (item.LabelShown)
            {
                item.Label.Visible = false;
                item.LabelShown = false;
            }
        }
    }

    private Item Make(bool dot, bool pill, Color color)
    {
        var item = new Item();
        if (dot)
        {
            var style = new StyleBoxFlat { BgColor = color };
            var radius = Mathf.RoundToInt(UiTheme.Px(UiTheme.MapDotSize));
            style.SetCornerRadiusAll(radius);
            style.SetBorderWidthAll(1);
            style.BorderColor = UiTheme.BezelBg;
            item.Dot = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            item.Dot.AddThemeStyleboxOverride("panel", style);
            AddChild(item.Dot);
        }
        if (pill)
        {
            var (p, label) = UiKit.Pill("", UiTheme.FontChip, active: false);
            item.Label = p;
            item.Text = label;
        }
        else
        {
            item.Text = UiKit.Text("", UiTheme.FontChip, color);
            item.Label = item.Text;
        }
        AddChild(item.Label);
        // Hidden until placed: the change tracking above assumes the controls start hidden.
        item.Label.Visible = false;
        if (item.Dot is not null)
            item.Dot.Visible = false;
        return item;
    }

    /// <summary>
    /// Labels are settled in the order they were placed (apsides, vessel, bodies, nodes). A label that overlaps one already settled tries the left of its dot, above, below,
    /// then steps down in label-height rows on the right, and takes the first free spot.
    /// </summary>
    private void Declutter()
    {
        _settled.Clear();
        foreach (var key in _order)
        {
            var item = _items[key];
            if (!item.LabelShown)
                continue;
            var size = item.LabelSize;
            var gap = item.DotSize * 0.8f;
            var a = item.Anchor;
            var chosen = Candidate(0, a, size, gap);
            for (var k = 0; k < 6 + 24; k++)
            {
                var candidate = Candidate(k, a, size, gap);
                if (!Overlaps(new Rect2(candidate, size), _settled))
                {
                    chosen = candidate;
                    break;
                }
            }
            SetLabelPosition(item, chosen);
            var final = new Rect2(chosen, size);
            _settled.Add(final);
            LabelRects[key] = final;
        }
    }

    private readonly List<Rect2> _settled = new();

    /// <summary>The k-th place to try for a label: right, left, above, below of its dot, then rows down and up on the right.</summary>
    private static Vector2 Candidate(int k, Vector2 a, Vector2 size, float gap)
    {
        switch (k)
        {
            case 0: return a + new Vector2(gap, -size.Y * 0.5f);
            case 1: return a + new Vector2(-gap - size.X, -size.Y * 0.5f);
            case 2: return a + new Vector2(gap, -size.Y - gap);
            case 3: return a + new Vector2(gap, gap);
            case 4: return a + new Vector2(-gap - size.X, -size.Y - gap);
            case 5: return a + new Vector2(-gap - size.X, gap);
        }
        var row = (k - 6) / 2 + 1;
        return (k - 6) % 2 == 0
            ? a + new Vector2(gap, -size.Y * 0.5f + row * size.Y)
            : a + new Vector2(gap, -size.Y * 0.5f - row * size.Y);
    }

    private static bool Overlaps(Rect2 rect, List<Rect2> others)
    {
        foreach (var other in others)
        {
            if (rect.Intersects(other))
                return true;
        }
        return false;
    }
}
