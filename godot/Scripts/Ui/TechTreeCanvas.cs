// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The tech tree drawn as a node graph (plan 407): every node at the position the install's tree file gives it, a tile with its icon, title and cost, and a line from each parent to the node (bright when the
/// parent is researched). The canvas pans by dragging and zooms with the wheel around the pointer; a click on a tile selects it. Only what the model says is drawn: statuses, costs and links are
/// <see cref="TechTreeModel"/>'s. Tiles outside the view are skipped, so a zoomed-in tree costs only what is on screen.
/// </summary>
public sealed partial class TechTreeCanvas : Control
{
    /// <summary>Width of a node tile in the file's own units (nodes sit at least 51 units apart vertically in a column, so the tile is shorter than that).</summary>
    public const float TileWidth = 140f;

    /// <summary>Height of a node tile in the file's units.</summary>
    public const float TileHeight = 46f;

    /// <summary>Smallest zoom.</summary>
    public const float MinZoom = 0.35f;

    /// <summary>Largest zoom.</summary>
    public const float MaxZoom = 2.2f;

    /// <summary>The zoom a new view starts at: a tile is about 100 px wide, so its text reads.</summary>
    public const float StartZoom = 0.85f;

    private const float ClickSlop = 5f;

    private readonly TechIcons? _icons;
    private TechTreeModel _model = new(false, 0, Array.Empty<TechNodeView>(), Array.Empty<TechEdgeView>());
    private readonly Dictionary<string, TechNodeView> _byId = new(StringComparer.Ordinal);
    private (double MinX, double MinY, double MaxX, double MaxY) _bounds;
    private Vector2 _pan = new(20, 20);
    private float _zoom = StartZoom;
    private bool _pressing;
    private bool _dragging;
    private Vector2 _pressAt;
    private Vector2 _panAtPress;
    private int _drawnTiles;

    public TechTreeCanvas(TechIcons? icons)
    {
        _icons = icons;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(UiTheme.Px(300), UiTheme.Px(200));
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Name = "TechTreeCanvas";
        Resized += QueueRedraw;
    }

    /// <summary>The selected node's id, or null.</summary>
    public string? Selected { get; private set; }

    /// <summary>Raised with the id of the tile a click selected.</summary>
    public event Action<string>? NodeClicked;

    /// <summary>The current zoom.</summary>
    public float Zoom => _zoom;

    /// <summary>How many tiles the last draw painted (the ones in view).</summary>
    public int DrawnTiles => _drawnTiles;

    /// <summary>True while the pointer is dragging the view.</summary>
    public bool Dragging => _dragging;

    /// <summary>The model drawn now.</summary>
    public TechTreeModel Model => _model;

    /// <summary>Replaces the model (statuses changed or a new game) and redraws; the view stays where it is.</summary>
    public void SetModel(TechTreeModel model)
    {
        var first = _byId.Count == 0;
        _model = model;
        _byId.Clear();
        foreach (var n in model.Nodes)
            _byId[n.Id] = n;
        _bounds = model.Bounds();
        if (first && model.Nodes.Count > 0)
            ShowStart();
        QueueRedraw();
    }

    /// <summary>Selects a node (null clears it) and redraws.</summary>
    public void Select(string? id)
    {
        Selected = id != null && _byId.ContainsKey(id) ? id : null;
        QueueRedraw();
    }

    /// <summary>Puts the left end of the tree (the start node) at the left of the view, at the starting zoom.</summary>
    public void ShowStart()
    {
        _zoom = StartZoom;
        var margin = UiTheme.Px(16);
        _pan = new Vector2(margin + TileWidth * 0.5f * _zoom, Mathf.Max(margin, (Size.Y - (float)(_bounds.MaxY - _bounds.MinY + TileHeight) * _zoom) * 0.5f) + TileHeight * 0.5f * _zoom);
        QueueRedraw();
    }

    /// <summary>Zooms out until the whole tree is in view.</summary>
    public void FitAll()
    {
        var margin = UiTheme.Px(16) * 2f;
        var w = (float)(_bounds.MaxX - _bounds.MinX) + TileWidth;
        var h = (float)(_bounds.MaxY - _bounds.MinY) + TileHeight;
        if (w <= 0 || h <= 0 || Size.X <= margin || Size.Y <= margin)
            return;
        _zoom = Mathf.Clamp((float)System.Math.Min((Size.X - margin) / w, (Size.Y - margin) / h), MinZoom, MaxZoom);
        _pan = new Vector2((Size.X - w * _zoom) * 0.5f + TileWidth * 0.5f * _zoom, (Size.Y - h * _zoom) * 0.5f + TileHeight * 0.5f * _zoom);
        QueueRedraw();
    }

    /// <summary>Moves the view so the node's tile is centred (what selecting from elsewhere does).</summary>
    public void CentreOn(string id)
    {
        if (!_byId.TryGetValue(id, out var n))
            return;
        var at = ToScreen(n);
        _pan += Size * 0.5f - at;
        QueueRedraw();
    }

    /// <summary>The centre of a node's tile in this control's own coordinates, or null for an unknown id (the harness clicks there).</summary>
    public Vector2? TileCentre(string id) => _byId.TryGetValue(id, out var n) ? ToScreen(n) : null;

    /// <summary>The rectangle of a node's tile in this control's own coordinates.</summary>
    public Rect2? TileRect(string id) => _byId.TryGetValue(id, out var n) ? RectOf(n) : null;

    private Vector2 ToScreen(TechNodeView n) => new(_pan.X + (float)(n.X - _bounds.MinX) * _zoom, _pan.Y + (float)(_bounds.MaxY - n.Y) * _zoom);

    private Rect2 RectOf(TechNodeView n)
    {
        var c = ToScreen(n);
        var size = new Vector2(TileWidth, TileHeight) * _zoom;
        return new Rect2(c - size * 0.5f, size);
    }

    private string? HitTest(Vector2 at)
    {
        string? hit = null;
        foreach (var n in _model.Nodes)
            if (RectOf(n).HasPoint(at))
                hit = n.Id;
        return hit;
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                {
                    _pressing = true;
                    _dragging = false;
                    _pressAt = button.Position;
                    _panAtPress = _pan;
                }
                else
                {
                    if (_pressing && !_dragging && HitTest(button.Position) is { } id)
                    {
                        Select(id);
                        NodeClicked?.Invoke(id);
                    }
                    _pressing = false;
                    _dragging = false;
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _pressing:
                if (!_dragging && motion.Position.DistanceTo(_pressAt) > UiTheme.Px(ClickSlop))
                    _dragging = true;
                if (_dragging)
                {
                    _pan = _panAtPress + (motion.Position - _pressAt);
                    QueueRedraw();
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel when wheel.Pressed:
                ZoomAt(wheel.Position, wheel.ButtonIndex == MouseButton.WheelUp ? 1.12f : 1f / 1.12f);
                AcceptEvent();
                break;
        }
    }

    /// <summary>Scales the view by <paramref name="factor"/> about a point of this control (the wheel, and the harness).</summary>
    public void ZoomAt(Vector2 about, float factor)
    {
        var next = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
        var ratio = next / _zoom;
        _pan = about + (_pan - about) * ratio;
        _zoom = next;
        QueueRedraw();
    }

    /// <summary>Moves the view by a pixel offset (the harness pans without a mouse).</summary>
    public void PanBy(Vector2 offset)
    {
        _pan += offset;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var view = new Rect2(Vector2.Zero, Size);
        DrawRect(view, new Color(0.02f, 0.03f, 0.05f, 0.9f));
        var font = GetThemeDefaultFont();
        _drawnTiles = 0;
        if (_model.Nodes.Count == 0)
            return;

        // Links first, under the tiles. A line leaves the parent's right edge, runs to the middle and enters the node's left edge (the file's lineFrom RIGHT, lineTo LEFT on every link).
        var width = Mathf.Max(1.5f, 2.2f * _zoom);
        foreach (var edge in _model.Edges)
        {
            if (!_byId.TryGetValue(edge.From, out var from) || !_byId.TryGetValue(edge.To, out var to))
                continue;
            var a = ToScreen(from) + new Vector2(TileWidth * 0.5f * _zoom, 0);
            var b = ToScreen(to) - new Vector2(TileWidth * 0.5f * _zoom, 0);
            var box = new Rect2(new Vector2(Mathf.Min(a.X, b.X), Mathf.Min(a.Y, b.Y)), new Vector2(Mathf.Abs(a.X - b.X), Mathf.Abs(a.Y - b.Y))).Grow(4f);
            if (!view.Intersects(box))
                continue;
            var mid = (a.X + b.X) * 0.5f;
            var color = edge.Lit ? UiTheme.Accent : new Color(0.38f, 0.45f, 0.53f, 0.75f);
            DrawPolyline(new[] { a, new Vector2(mid, a.Y), new Vector2(mid, b.Y), b }, color, width, true);
        }

        var cornerFont = Mathf.Clamp(Mathf.RoundToInt(UiTheme.Px(12) * Mathf.Sqrt(_zoom)), 8, 24);
        foreach (var n in _model.Nodes)
        {
            var rect = RectOf(n);
            if (!view.Intersects(rect))
                continue;
            _drawnTiles++;
            DrawTile(n, rect, font, cornerFont);
        }
    }

    private void DrawTile(TechNodeView n, Rect2 rect, Font font, int fontSize)
    {
        var researched = n.Status == TechNodeStatus.Researched;
        var locked = n.Status == TechNodeStatus.Locked;
        Color border = researched ? UiTheme.Good : locked ? UiTheme.TextDisabled : n.Affordable ? UiTheme.Accent : UiTheme.Warning;
        var fill = researched ? new Color(0.08f, 0.2f, 0.12f, 0.95f) : locked ? new Color(0.07f, 0.09f, 0.12f, 0.95f) : new Color(0.08f, 0.14f, 0.2f, 0.95f);
        DrawRect(rect, fill);
        var selected = n.Id == Selected;
        DrawRect(rect, selected ? UiTheme.Text : border, false, selected ? Mathf.Max(2.5f, 3f * _zoom) : Mathf.Max(1.5f, 1.6f * _zoom));
        var pad = Mathf.Max(2f, 3f * _zoom);
        var iconSize = rect.Size.Y - pad * 2f;
        var iconRect = new Rect2(rect.Position + new Vector2(pad, pad), new Vector2(iconSize, iconSize));
        if (_icons?.Get(n.Icon) is { } icon)
            DrawTextureRect(icon, iconRect, false, locked ? new Color(1, 1, 1, 0.45f) : UiTheme.NoModulate);
        else
            DrawRect(iconRect, new Color(0.2f, 0.25f, 0.3f), false, 1.5f);
        var textColor = locked ? UiTheme.TextDim : UiTheme.Text;
        var textX = iconRect.End.X + pad * 1.5f;
        var textWidth = (float)(rect.End.X - textX - pad);
        if (rect.Size.X > 60f)
        {
            DrawMultilineString(font, new Vector2(textX, rect.Position.Y + pad + fontSize), n.Title, HorizontalAlignment.Left, textWidth, fontSize, 2, textColor);
            // The cost (or, once researched, a check mark) sits on a small dark badge in the corner of the icon, so it never runs into the title.
            var badgeFont = Mathf.Max(8, fontSize - 2);
            if (researched)
            {
                // A check mark, drawn so no font has to carry the glyph.
                var s = badgeFont * 0.9f;
                var badge = new Rect2(iconRect.End - new Vector2(s * 1.5f, s * 1.3f), new Vector2(s * 1.5f, s * 1.3f));
                DrawRect(badge, new Color(0.03f, 0.1f, 0.05f, 0.9f));
                var o = badge.Position + new Vector2(s * 0.2f, s * 0.7f);
                DrawPolyline(new[] { o, o + new Vector2(s * 0.35f, s * 0.35f), o + new Vector2(s * 1.0f, -s * 0.5f) }, UiTheme.Good, Mathf.Max(1.5f, 2f * _zoom), true);
            }
            else
            {
                var cost = n.Cost.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                var size = font.GetStringSize(cost, HorizontalAlignment.Left, -1, badgeFont);
                var badge = new Rect2(iconRect.End - new Vector2(size.X + 4f, size.Y + 1f), new Vector2(size.X + 4f, size.Y + 1f));
                DrawRect(badge, new Color(0.02f, 0.03f, 0.05f, 0.88f));
                DrawString(font, badge.Position + new Vector2(2f, size.Y * 0.82f), cost, HorizontalAlignment.Left, -1, badgeFont, n.Affordable || locked ? textColor : UiTheme.Warning);
            }
        }
    }
}
