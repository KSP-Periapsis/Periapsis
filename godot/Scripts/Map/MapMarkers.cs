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
    public void Place(string key, Vector3 world, Camera3D camera, Color color, string text, bool dot, bool pill, float? dotPixels = null)
    {
        if (camera.IsPositionBehind(world))
            return;
        var screen = camera.UnprojectPosition(world);
        var size = GetViewportRect().Size;
        if (screen.X < -50 || screen.Y < -50 || screen.X > size.X + 50 || screen.Y > size.Y + 50)
            return;
        PlaceAt(key, screen, color, text, dot, pill, dotPixels);
    }

    /// <summary>Places a dot alone at a screen position (the preview of where a click would put a node).</summary>
    public void PlaceScreen(string key, Vector2 screen, Color color, float dotPixels) =>
        PlaceAt(key, screen, color, "", dot: true, pill: false, dotPixels);

    private void PlaceAt(string key, Vector2 screen, Color color, string text, bool dot, bool pill, float? dotPixels)
    {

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
            d.Visible = true;
            d.Size = new Vector2(dotSize, dotSize);
            d.Position = screen - new Vector2(dotSize, dotSize) * 0.5f;
            ((StyleBoxFlat)d.GetThemeStylebox("panel")).BgColor = color;
        }
        item.Label.Visible = text.Length > 0;
        if (text.Length > 0)
        {
            item.Text.Text = text;
            item.Text.AddThemeColorOverride("font_color", pill ? UiTheme.Text : color);
            item.Label.Size = item.Label.GetCombinedMinimumSize();
            item.Label.Position = screen + new Vector2(dotSize * 0.8f, -item.Label.Size.Y * 0.5f);
        }
    }

    /// <summary>Ends a frame: hides the markers that were not placed, then moves labels off each other (first placed keeps its spot).</summary>
    public void End()
    {
        Declutter();
        foreach (var item in _items.Values)
        {
            if (item.Used)
                continue;
            if (item.Dot is not null)
                item.Dot.Visible = false;
            item.Label.Visible = false;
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
        return item;
    }

    /// <summary>
    /// Labels are settled in the order they were placed (apsides, vessel, bodies, nodes). A label that overlaps one already settled tries the left of its dot, above, below,
    /// then steps down in label-height rows on the right, and takes the first free spot.
    /// </summary>
    private void Declutter()
    {
        var settled = new List<Rect2>();
        foreach (var key in _order)
        {
            var item = _items[key];
            if (!item.Label.Visible)
                continue;
            var size = item.Label.Size;
            var gap = item.DotSize * 0.8f;
            var a = item.Anchor;
            var candidates = new List<Vector2>
            {
                a + new Vector2(gap, -size.Y * 0.5f),
                a + new Vector2(-gap - size.X, -size.Y * 0.5f),
                a + new Vector2(gap, -size.Y - gap),
                a + new Vector2(gap, gap),
                a + new Vector2(-gap - size.X, -size.Y - gap),
                a + new Vector2(-gap - size.X, gap),
            };
            for (var row = 1; row <= 12; row++)
            {
                candidates.Add(a + new Vector2(gap, -size.Y * 0.5f + row * size.Y));
                candidates.Add(a + new Vector2(gap, -size.Y * 0.5f - row * size.Y));
            }
            var chosen = candidates[0];
            foreach (var candidate in candidates)
            {
                var rect = new Rect2(candidate, size);
                if (!Overlaps(rect, settled))
                {
                    chosen = candidate;
                    break;
                }
            }
            item.Label.Position = chosen;
            var final = new Rect2(chosen, size);
            settled.Add(final);
            LabelRects[key] = final;
        }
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
