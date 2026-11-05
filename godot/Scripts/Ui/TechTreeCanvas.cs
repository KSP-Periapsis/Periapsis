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
/// <see cref="TechTreeModel"/>'s.
/// </summary>
/// <remarks>
/// Plan 412: built for very large (modded) trees. A grid index over the nodes and the links means a frame touches only the cells in view (tiles and lines outside it cost nothing); a tile and a line
/// draw in less detail as the zoom falls (a dot-sized tile is one rectangle, the lines are two batched draws); the view opens zoomed to fit; and pan and zoom ease toward their targets (the wheel
/// zooms about the pointer, a released drag glides, a search jump slides). A search highlights matching nodes and dims the rest.
/// </remarks>
public sealed partial class TechTreeCanvas : Control
{
    /// <summary>Width of a node tile in the file's own units (nodes sit at least 51 units apart vertically in a column, so the tile is shorter than that).</summary>
    public const double TileWidth = 140;

    /// <summary>Height of a node tile in the file's units.</summary>
    public const double TileHeight = 46;

    /// <summary>Smallest zoom of a small tree; a tree too large to fit at this zoom may go lower, down to what shows it whole (<see cref="MinZoomNow"/>).</summary>
    public const double MinZoom = 0.35f;

    /// <summary>Largest zoom.</summary>
    public const double MaxZoom = 3.0f;

    /// <summary>The zoom a view started at before plan 412 (a tile about 100 px wide); <see cref="ShowStart"/> still uses it.</summary>
    public const double StartZoom = 0.85f;

    /// <summary>Plan 1393: the smallest zoom at which a tile's title is legible (a tile about 80 px wide); the opening view never goes below it.</summary>
    public const double ReadableZoom = 0.6f;

    /// <summary>Edge of one index cell, in the file's units: a few tiles, so a cell holds a handful of nodes in a dense tree.</summary>
    private const double CellSize = 320;

    /// <summary>Per second rate of the exponential ease toward the target view (about 0.2 s to settle).</summary>
    private const double EaseRate = 14;

    private const double ClickSlop = 5;

    private readonly TechIcons? _icons;
    private TechTreeModel _model = new(false, 0, Array.Empty<TechNodeView>(), Array.Empty<TechEdgeView>());
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private (double MinX, double MinY, double MaxX, double MaxY) _bounds;
    // Positions in the view's own units: u to the right, v down, both from the top left of the tree's bounding box.
    private double[] _u = Array.Empty<double>();
    private double[] _v = Array.Empty<double>();
    private int[] _edgeFrom = Array.Empty<int>();
    private int[] _edgeTo = Array.Empty<int>();
    private bool[] _edgeLit = Array.Empty<bool>();
    private int[] _edgeStamp = Array.Empty<int>();
    private int _stamp;
    private readonly Dictionary<long, List<int>> _nodeCells = new();
    private readonly Dictionary<long, List<int>> _edgeCells = new();
    private Vector2 _pan = new(20, 20);
    private Vector2 _panTarget = new(20, 20);
    private double _zoom = StartZoom;
    private double _zoomTarget = StartZoom;
    private double _minZoomNow = MinZoom;
    private bool _pressing;
    private bool _dragging;
    private Vector2 _pressAt;
    private Vector2 _panAtPress;
    private Vector2 _velocity;
    private ulong _lastMotionMs;
    private int _drawnTiles;
    private int _drawnEdges;
    private bool _fitPending;
    private Vector2 _fitSeenSize;
    private bool _fitOnFirstModel = true;
    private HashSet<string>? _matches;
    private readonly List<int> _scratch = new();
    private readonly List<Vector2> _litLines = new();
    private readonly List<Vector2> _darkLines = new();

    public TechTreeCanvas(TechIcons? icons)
    {
        _icons = icons;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(UiTheme.Px(300), UiTheme.Px(200));
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Name = "TechTreeCanvas";
        Resized += () =>
        {
            UpdateMinZoom();
            QueueRedraw();
        };
        SetProcess(false);
    }

    /// <summary>The selected node's id, or null.</summary>
    public string? Selected { get; private set; }

    /// <summary>Raised with the id of the tile a click selected.</summary>
    public event Action<string>? NodeClicked;

    /// <summary>The zoom drawn now (it eases toward <see cref="ZoomTarget"/>).</summary>
    public double Zoom => _zoom;

    /// <summary>The zoom the view is heading for.</summary>
    public double ZoomTarget => _zoomTarget;

    /// <summary>The smallest zoom now allowed: <see cref="MinZoom"/>, or less for a tree that needs it to be seen whole.</summary>
    public double MinZoomNow => _minZoomNow;

    /// <summary>The offset of the tree's top left corner in this control, as drawn now.</summary>
    public Vector2 Pan => _pan;

    /// <summary>How many tiles the last draw painted (the ones in view).</summary>
    public int DrawnTiles => _drawnTiles;

    /// <summary>How many links the last draw painted (the ones in view).</summary>
    public int DrawnEdges => _drawnEdges;

    /// <summary>True while the view is still easing toward its target.</summary>
    public bool Animating => _zoom != _zoomTarget || _pan != _panTarget;

    /// <summary>True while the pointer is dragging the view.</summary>
    public bool Dragging => _dragging;

    /// <summary>The model drawn now.</summary>
    public TechTreeModel Model => _model;

    /// <summary>How many grid cells the index holds (nodes and links), for the harness.</summary>
    public (int NodeCells, int EdgeCells) IndexCells => (_nodeCells.Count, _edgeCells.Count);

    /// <summary>The ids highlighted by the search, or null when no search is active.</summary>
    public IReadOnlyCollection<string>? Matches => _matches;

    /// <summary>Highlights the nodes in <paramref name="ids"/> and dims the others; null ends the highlight.</summary>
    public void SetMatches(IEnumerable<string>? ids)
    {
        _matches = ids is null ? null : new HashSet<string>(ids, StringComparer.Ordinal);
        QueueRedraw();
    }

    /// <summary>Replaces the model (statuses changed or a new game) and redraws; the view stays where it is, except the first model, which opens zoomed to fit.</summary>
    public void SetModel(TechTreeModel model)
    {
        var first = _fitOnFirstModel && model.Nodes.Count > 0;
        _model = model;
        _bounds = model.Bounds();
        BuildIndex();
        UpdateMinZoom();
        if (first)
        {
            _fitOnFirstModel = false;
            RequestFit();
        }
        QueueRedraw();
    }

    private void BuildIndex()
    {
        var nodes = _model.Nodes;
        _index.Clear();
        _nodeCells.Clear();
        _edgeCells.Clear();
        _u = new double[nodes.Count];
        _v = new double[nodes.Count];
        for (var i = 0; i < nodes.Count; i++)
        {
            _index[nodes[i].Id] = i;
            _u[i] = (double)(nodes[i].X - _bounds.MinX);
            _v[i] = (double)(_bounds.MaxY - nodes[i].Y);
            AddToCell(_nodeCells, CellOf(_u[i]), CellOf(_v[i]), i);
        }
        var from = new List<int>();
        var to = new List<int>();
        var lit = new List<bool>();
        foreach (var edge in _model.Edges)
        {
            if (!_index.TryGetValue(edge.From, out var a) || !_index.TryGetValue(edge.To, out var b))
                continue;
            var id = from.Count;
            from.Add(a);
            to.Add(b);
            lit.Add(edge.Lit);
            var x0 = Mathf.Min(_u[a] + TileWidth * 0.5f, _u[b] - TileWidth * 0.5f);
            var x1 = Mathf.Max(_u[a] + TileWidth * 0.5f, _u[b] - TileWidth * 0.5f);
            var y0 = Mathf.Min(_v[a], _v[b]);
            var y1 = Mathf.Max(_v[a], _v[b]);
            for (var cx = CellOf(x0); cx <= CellOf(x1); cx++)
                for (var cy = CellOf(y0); cy <= CellOf(y1); cy++)
                    AddToCell(_edgeCells, cx, cy, id);
        }
        _edgeFrom = from.ToArray();
        _edgeTo = to.ToArray();
        _edgeLit = lit.ToArray();
        _edgeStamp = new int[_edgeFrom.Length];
        _stamp = 0;
    }

    private static int CellOf(double units) => (int)Mathf.Floor(units / CellSize);

    private static long Key(int cx, int cy) => ((long)cx << 32) | (uint)cy;

    private static void AddToCell(Dictionary<long, List<int>> cells, int cx, int cy, int item)
    {
        var key = Key(cx, cy);
        if (!cells.TryGetValue(key, out var list))
            cells[key] = list = new List<int>(4);
        list.Add(item);
    }

    /// <summary>Collects (into <paramref name="into"/>) the items of the cells a rectangle in view units overlaps. Visits every cell instead when the rectangle spans more cells than exist.</summary>
    private static void Query(Dictionary<long, List<int>> cells, double u0, double v0, double u1, double v1, List<int> into)
    {
        into.Clear();
        var cx0 = CellOf(u0);
        var cx1 = CellOf(u1);
        var cy0 = CellOf(v0);
        var cy1 = CellOf(v1);
        var span = (long)(cx1 - cx0 + 1) * (cy1 - cy0 + 1);
        if (span > cells.Count)
        {
            foreach (var (key, list) in cells)
            {
                var cx = (int)(key >> 32);
                var cy = (int)(uint)key;
                if (cx >= cx0 && cx <= cx1 && cy >= cy0 && cy <= cy1)
                    into.AddRange(list);
            }
            return;
        }
        for (var cx = cx0; cx <= cx1; cx++)
            for (var cy = cy0; cy <= cy1; cy++)
                if (cells.TryGetValue(Key(cx, cy), out var list))
                    into.AddRange(list);
    }

    /// <summary>Selects a node (null clears it) and redraws.</summary>
    public void Select(string? id)
    {
        Selected = id != null && _index.ContainsKey(id) ? id : null;
        QueueRedraw();
    }

    private double TreeWidth => (_u.Length == 0 ? 0 : (double)(_bounds.MaxX - _bounds.MinX)) + TileWidth;

    private double TreeHeight => (_u.Length == 0 ? 0 : (double)(_bounds.MaxY - _bounds.MinY)) + TileHeight;

    private double FitZoom()
    {
        var margin = UiTheme.Px(16) * 2;
        if (TreeWidth <= 0 || TreeHeight <= 0 || Size.X <= margin || Size.Y <= margin)
            return StartZoom;
        return Mathf.Min((Size.X - margin) / TreeWidth, (Size.Y - margin) / TreeHeight);
    }

    private void UpdateMinZoom() => _minZoomNow = Mathf.Min(MinZoom, FitZoom() * 0.8f);

    /// <summary>Puts the left end of the tree (the start node) at the left of the view, at the starting zoom.</summary>
    public void ShowStart(double zoom = StartZoom)
    {
        _zoom = _zoomTarget = zoom;
        var margin = UiTheme.Px(16);
        _pan = _panTarget = new Vector2(margin + TileWidth * 0.5f * _zoom, Mathf.Max(margin, (Size.Y - TreeHeight * _zoom) * 0.5f) + TileHeight * 0.5f * _zoom);
        if (_u.Length > 0 && TreeHeight * zoom > Size.Y)
        {
            // A tree taller than the view: put the start node (the leftmost) in the middle of the view's height.
            var start = 0;
            for (var i = 1; i < _u.Length; i++)
                if (_u[i] < _u[start])
                    start = i;
            _pan = _panTarget = new Vector2(_pan.X, (float)(Size.Y * 0.5 - _v[start] * zoom));
        }
        QueueRedraw();
    }

    /// <summary>Zooms until the whole tree is in view (a small tree is not blown up past <see cref="MaxZoom"/>); at once, or easing there when <paramref name="smooth"/>.</summary>
    public void FitAll(bool smooth = false)
    {
        var margin = UiTheme.Px(16) * 2;
        if (TreeWidth <= 0 || TreeHeight <= 0 || Size.X <= margin || Size.Y <= margin)
            return;
        UpdateMinZoom();
        var zoom = Mathf.Clamp(FitZoom(), _minZoomNow, MaxZoom);
        var pan = new Vector2((Size.X - TreeWidth * zoom) * 0.5f + TileWidth * 0.5f * zoom, (Size.Y - TreeHeight * zoom) * 0.5f + TileHeight * 0.5f * zoom);
        SetTarget(zoom, pan, smooth);
    }

    /// <summary>Fits the whole tree as soon as the canvas has its size (the window just opened and has not been laid out yet); the view simply opens fitted, with no easing.</summary>
    public void RequestFit()
    {
        _fitPending = true;
        _fitSeenSize = Vector2.Zero;
        SetProcess(true);
    }

    private void SetTarget(double zoom, Vector2 pan, bool smooth)
    {
        _zoomTarget = zoom;
        _panTarget = pan;
        if (!smooth)
        {
            _zoom = zoom;
            _pan = pan;
        }
        else
        {
            SetProcess(true);
        }
        QueueRedraw();
    }

    /// <summary>Moves the view so the node's tile is centred, raising the zoom to <paramref name="minZoom"/> when it is lower so the tile reads; easing there unless <paramref name="smooth"/> is false.</summary>
    public void CentreOn(string id, bool smooth = true, double minZoom = 0)
    {
        if (!_index.TryGetValue(id, out var i))
            return;
        var zoom = Mathf.Clamp(Mathf.Max(_zoomTarget, minZoom), _minZoomNow, MaxZoom);
        SetTarget(zoom, Size * 0.5f - new Vector2(_u[i], _v[i]) * zoom, smooth);
    }

    /// <summary>The centre of a node's tile in this control's own coordinates (as drawn now), or null for an unknown id (the harness clicks there).</summary>
    public Vector2? TileCentre(string id) => _index.TryGetValue(id, out var i) ? ToScreen(i) : null;

    /// <summary>The rectangle of a node's tile in this control's own coordinates (as drawn now).</summary>
    public Rect2? TileRect(string id) => _index.TryGetValue(id, out var i) ? RectOf(i) : null;

    private Vector2 ToScreen(int i) => _pan + new Vector2(_u[i], _v[i]) * _zoom;

    private Rect2 RectOf(int i)
    {
        var c = ToScreen(i);
        var size = new Vector2(TileWidth, TileHeight) * _zoom;
        return new Rect2(c - size * 0.5f, size);
    }

    private string? HitTest(Vector2 at)
    {
        var u = (at.X - _pan.X) / _zoom;
        var v = (at.Y - _pan.Y) / _zoom;
        Query(_nodeCells, u - TileWidth * 0.5f, v - TileHeight * 0.5f, u + TileWidth * 0.5f, v + TileHeight * 0.5f, _scratch);
        var hit = -1;
        foreach (var i in _scratch)
            if (RectOf(i).HasPoint(at) && i > hit)
                hit = i;
        return hit >= 0 ? _model.Nodes[hit].Id : null;
    }

    public override void _Process(double delta)
    {
        if (_fitPending)
        {
            // Wait for the container to give the canvas its size, and for it to stop changing, then open fitted.
            if (Size.X > 80 && Size.Y > 80 && Size == _fitSeenSize)
            {
                _fitPending = false;
                // Plan 1393: a tree too big to show whole with readable titles (a tree mod's 144 nodes) opens at a readable zoom at the start node; Fit still gives the overview.
                if (FitZoom() < ReadableZoom)
                    ShowStart(ReadableZoom);
                else
                    FitAll();
            }
            _fitSeenSize = Size;
        }
        if (_pressing && _dragging)
            return;
        var blend = 1 - Mathf.Exp(-EaseRate * (double)delta);
        var zoom = Mathf.Lerp(_zoom, _zoomTarget, blend);
        var pan = _pan.Lerp(_panTarget, blend);
        if (Mathf.Abs(zoom - _zoomTarget) < 1e-3 * _zoomTarget && pan.DistanceTo(_panTarget) < 0.3f)
        {
            zoom = _zoomTarget;
            pan = _panTarget;
        }
        if (zoom != _zoom || pan != _pan)
        {
            _zoom = zoom;
            _pan = pan;
            QueueRedraw();
        }
        if (!_fitPending && !Animating)
            SetProcess(false);
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Middle or MouseButton.Right } button:
                if (button.Pressed)
                {
                    _pressing = true;
                    _dragging = false;
                    _pressAt = button.Position;
                    _panAtPress = _pan;
                    _velocity = Vector2.Zero;
                    _lastMotionMs = Time.GetTicksMsec();
                    // A press stops a glide where it is.
                    _panTarget = _pan;
                    _zoomTarget = _zoom;
                }
                else
                {
                    if (_pressing && !_dragging && button.ButtonIndex == MouseButton.Left && HitTest(button.Position) is { } id)
                    {
                        Select(id);
                        NodeClicked?.Invoke(id);
                    }
                    else if (_pressing && _dragging && Time.GetTicksMsec() - _lastMotionMs < 90)
                    {
                        Fling(_velocity);
                    }
                    _pressing = false;
                    _dragging = false;
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _pressing:
                if (!_dragging && motion.Position.DistanceTo(_pressAt) > UiTheme.Px((float)ClickSlop))
                    _dragging = true;
                if (_dragging)
                {
                    var now = Time.GetTicksMsec();
                    var dt = Mathf.Max(0.001f, (now - _lastMotionMs) / 1000);
                    _velocity = _velocity.Lerp(motion.Relative / dt, 0.4f);
                    _lastMotionMs = now;
                    _pan = ClampPan(_panAtPress + (motion.Position - _pressAt), _zoom);
                    _panTarget = _pan;
                    QueueRedraw();
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel when wheel.Pressed:
                ZoomAt(wheel.Position, wheel.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f, smooth: true);
                AcceptEvent();
                break;
        }
    }

    /// <summary>Slowest release speed (px/s) that still glides; a slower drag stops where it was let go (plan 553).</summary>
    public const double FlingMinSpeed = 700;

    /// <summary>Fastest glide speed (px/s) taken from a release.</summary>
    public const double FlingMaxSpeed = 1200;

    /// <summary>Seconds of the release speed carried over as glide distance (a fast flick travels at most about 70 px).</summary>
    public const double FlingSeconds = 0.06;

    /// <summary>Lets go while moving at <paramref name="velocity"/> (px/s): a slow release does not glide, a fast one glides a short, capped distance, and the end point is kept inside the pan limits.</summary>
    public void Fling(Vector2 velocity)
    {
        var speed = velocity.Length();
        if (speed < FlingMinSpeed)
            return;
        var capped = velocity * (float)(Math.Min(speed, FlingMaxSpeed) / speed);
        _panTarget = ClampPan(_pan + capped * (float)FlingSeconds, _zoom);
        SetProcess(true);
    }

    /// <summary>Keeps some of the tree in view: a pan never carries the whole tree off the canvas.</summary>
    private Vector2 ClampPan(Vector2 pan, double zoom)
    {
        var keep = Mathf.Min(Mathf.Max(UiTheme.Px(120), Size.Length() * 0.12f), Mathf.Min(Size.X, Size.Y) * 0.4f);
        var w = TreeWidth * zoom;
        var h = TreeHeight * zoom;
        var half = new Vector2(TileWidth, TileHeight) * 0.5f * zoom;
        return new Vector2(
            Mathf.Clamp(pan.X, keep - w + half.X, Size.X - keep + half.X),
            Mathf.Clamp(pan.Y, keep - h + half.Y, Size.Y - keep + half.Y));
    }

    /// <summary>Scales the view by <paramref name="factor"/> about a point of this control (the wheel, and the harness); at once unless <paramref name="smooth"/>.</summary>
    public void ZoomAt(Vector2 about, double factor, bool smooth = false)
    {
        var next = Mathf.Clamp(_zoomTarget * factor, _minZoomNow, MaxZoom);
        var ratio = next / _zoomTarget;
        var pan = ClampPan(about + (_panTarget - about) * ratio, next);
        SetTarget(next, pan, smooth);
    }

    /// <summary>Moves the view by a pixel offset (the harness pans without a mouse).</summary>
    public void PanBy(Vector2 offset)
    {
        _pan = ClampPan(_pan + offset, _zoom);
        _panTarget = _pan;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var view = new Rect2(Vector2.Zero, Size);
        DrawRect(view, new Color(0.02f, 0.03f, 0.05f, 0.9f));
        var font = GetThemeDefaultFont();
        _drawnTiles = 0;
        _drawnEdges = 0;
        if (_model.Nodes.Count == 0)
            return;

        // The view in the tree's own units; a tile or a link outside it is never looked at.
        var u0 = -_pan.X / _zoom;
        var v0 = -_pan.Y / _zoom;
        var u1 = (Size.X - _pan.X) / _zoom;
        var v1 = (Size.Y - _pan.Y) / _zoom;

        // Links first, under the tiles. A line leaves the parent's right edge, runs to the middle and enters the node's left edge (the file's lineFrom RIGHT, lineTo LEFT on every link).
        // Two batched draws, lit and unlit; far out each link is one straight line.
        _litLines.Clear();
        _darkLines.Clear();
        Query(_edgeCells, u0 - 4, v0 - 4, u1 + 4, v1 + 4, _scratch);
        _stamp++;
        var simple = _zoom < 0.18f;
        var half = TileWidth * 0.5f;
        foreach (var e in _scratch)
        {
            if (_edgeStamp[e] == _stamp)
                continue;
            _edgeStamp[e] = _stamp;
            // Plan 1488: pixel-snapped ends, so a line keeps its place on whole pixels while zooming.
            var a = (_pan + new Vector2(_u[_edgeFrom[e]] + half, _v[_edgeFrom[e]]) * _zoom).Round();
            var b = (_pan + new Vector2(_u[_edgeTo[e]] - half, _v[_edgeTo[e]]) * _zoom).Round();
            var box = new Rect2(new Vector2(Mathf.Min(a.X, b.X), Mathf.Min(a.Y, b.Y)), new Vector2(Mathf.Abs(a.X - b.X), Mathf.Abs(a.Y - b.Y))).Grow(4);
            if (!view.Intersects(box))
                continue;
            _drawnEdges++;
            var list = _edgeLit[e] ? _litLines : _darkLines;
            if (simple)
            {
                list.Add(a);
                list.Add(b);
                continue;
            }
            var mid = Mathf.Round((a.X + b.X) * 0.5f);
            var m0 = new Vector2(mid, a.Y);
            var m1 = new Vector2(mid, b.Y);
            list.Add(a);
            list.Add(m0);
            list.Add(m0);
            list.Add(m1);
            list.Add(m1);
            list.Add(b);
        }
        // Plan 1488: lines and borders have one width in screen pixels (an even number, on snapped coordinates, not anti-aliased) at every zoom, so nothing shimmers while the view zooms.
        var width = LineWidth;
        if (_darkLines.Count > 0)
            DrawMultiline(_darkLines.ToArray(), new Color(0.38f, 0.45f, 0.53f, 0.75f), width, false);
        if (_litLines.Count > 0)
            DrawMultiline(_litLines.ToArray(), UiTheme.Accent, width, false);

        var cornerFont = Mathf.Clamp(Mathf.RoundToInt(UiTheme.Px(12) * Mathf.Sqrt(_zoom)), 8, 24);
        Query(_nodeCells, u0 - TileWidth * 0.5f, v0 - TileHeight * 0.5f, u1 + TileWidth * 0.5f, v1 + TileHeight * 0.5f, _scratch);
        // Draw in the model's order so a later tile lies over an earlier one as it always has.
        _scratch.Sort();
        foreach (var i in _scratch)
        {
            var rect = RectOf(i);
            if (!view.Intersects(rect))
                continue;
            rect = new Rect2(rect.Position.Round(), rect.Size.Round());
            _drawnTiles++;
            var n = _model.Nodes[i];
            var dim = _matches is not null && !_matches.Contains(n.Id);
            if (rect.Size.X < 6)
            {
                DrawRect(rect.Grow(0.5f), TileColour(n, dim));
            }
            else if (rect.Size.X < 26)
            {
                DrawRect(rect, TileColour(n, dim));
                DrawRect(rect, StatusBorder(n), false, 1, false);
            }
            else
            {
                DrawTile(n, rect, font, cornerFont, dim);
            }
            if (_matches is not null && !dim)
                DrawRect(rect.Grow(LineWidth * 1.5f), UiTheme.Warning, false, LineWidth, false);
        }
    }

    /// <summary>Plan 1488: the width in screen pixels of every line and border of the tree: an even whole number, the same at every zoom.</summary>
    private static float LineWidth => Mathf.Max(2f, Mathf.Round(UiTheme.Px(2f) / 2f) * 2f);

    private readonly Dictionary<string, string[]> _wrapped = new();

    /// <summary>Plan 1488: the lines a title is drawn in at every zoom (the harness compares them across a zoom sweep).</summary>
    public string[] TitleLines(string title) => WrapTitle(title, GetThemeDefaultFont());

    /// <summary>Plan 1488: the width in screen pixels of the tree's lines and borders (the harness checks it does not change with the zoom).</summary>
    public static float BorderPixelWidth => LineWidth;

    /// <summary>Plan 1488: a title's lines (at most two), wrapped once at the reference zoom 1 and kept: a label never changes between one and two lines while zooming.</summary>
    private string[] WrapTitle(string title, Font font)
    {
        if (_wrapped.TryGetValue(title, out var cached))
            return cached;
        var fontSize = Mathf.Clamp(Mathf.RoundToInt(UiTheme.Px(12)), 8, 24);
        var pad = 3f;
        var textX = pad + (TileHeight - pad * 2) + pad * 1.5f;
        var width = TileWidth - textX - pad;
        var size = fontSize;
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words)
            while (size > 8 && font.GetStringSize(word, HorizontalAlignment.Left, -1, size).X > width)
                size--;
        var first = "";
        var rest = new List<string>();
        foreach (var word in words)
        {
            if (rest.Count > 0)
            {
                rest.Add(word);
                continue;
            }
            var attempt = first.Length == 0 ? word : first + " " + word;
            if (first.Length > 0 && font.GetStringSize(attempt, HorizontalAlignment.Left, -1, size).X > width)
                rest.Add(word);
            else
                first = attempt;
        }
        var lines = rest.Count == 0 ? new[] { first } : new[] { first, string.Join(' ', rest) };
        _wrapped[title] = lines;
        return lines;
    }

    private static Color TileColour(TechNodeView n, bool dim)
    {
        var colour = n.Status == TechNodeStatus.Researched ? new Color(0.12f, 0.45f, 0.25f) : n.Status == TechNodeStatus.Locked ? new Color(0.22f, 0.27f, 0.33f) : new Color(0.15f, 0.4f, 0.6f);
        return dim ? new Color(colour, 0.25f) : colour;
    }

    private static Color StatusBorder(TechNodeView n) =>
        n.Status == TechNodeStatus.Researched ? UiTheme.Good : n.Status == TechNodeStatus.Locked ? UiTheme.TextDisabled : n.Affordable ? UiTheme.Accent : UiTheme.Warning;

    private void DrawTile(TechNodeView n, Rect2 rect, Font font, int fontSize, bool dim)
    {
        var researched = n.Status == TechNodeStatus.Researched;
        var locked = n.Status == TechNodeStatus.Locked;
        var fade = dim ? 0.3f : 1;
        var border = StatusBorder(n);
        var fill = researched ? new Color(0.08f, 0.2f, 0.12f, 0.95f) : locked ? new Color(0.07f, 0.09f, 0.12f, 0.95f) : new Color(0.08f, 0.14f, 0.2f, 0.95f);
        DrawRect(rect, new Color(fill, fill.A * (dim ? 0.6f : 1)));
        var selected = n.Id == Selected;
        DrawRect(rect, selected ? UiTheme.Text : new Color(border, fade), false, selected ? LineWidth * 2f : LineWidth, false);
        var pad = Mathf.Round(Mathf.Max(2, 3 * _zoom));
        var iconSize = Mathf.Round(rect.Size.Y - pad * 2);
        var iconRect = new Rect2(rect.Position + new Vector2(pad, pad), new Vector2(iconSize, iconSize));
        if (_icons?.Get(n.Icon) is { } icon)
            DrawTextureRect(icon, iconRect, false, locked || dim ? new Color(1, 1, 1, 0.45f * fade) : UiTheme.NoModulate);
        else
            DrawRect(iconRect, new Color(0.2f, 0.25f, 0.3f), false, 1.5f);
        var textColor = new Color(locked ? UiTheme.TextDim : UiTheme.Text, fade);
        var textX = Mathf.Round(iconRect.End.X + pad * 1.5f);
        var textWidth = (double)(rect.End.X - textX - pad);
        if (rect.Size.X > 60)
        {
            // Plan 1488: the lines of the title were worked out once, at the reference zoom (WrapTitle), and stay the same at every zoom; the type shrinks until the widest line fits the width.
            // Plan 1393: the title's longest word must fit the width ("Survivability", "Construction"), so the type shrinks a little before a word is cut.
            var lines = WrapTitle(n.Title, font);
            var titleSize = fontSize;
            foreach (var line in lines)
                while (titleSize > 6 && font.GetStringSize(line, HorizontalAlignment.Left, -1, titleSize).X > textWidth)
                    titleSize--;
            var lineHeight = font.GetHeight(titleSize);
            for (var li = 0; li < lines.Length; li++)
                DrawString(font, new Vector2(textX, Mathf.Round(rect.Position.Y + pad + titleSize + li * lineHeight)), lines[li], HorizontalAlignment.Left, -1, titleSize, textColor);
            // The cost (or, once researched, a check mark) sits on a small dark badge in the corner of the icon, so it never runs into the title.
            var badgeFont = Mathf.Max(8, fontSize - 2);
            if (researched)
            {
                // A check mark, drawn so no font has to carry the glyph.
                var s = badgeFont * 0.9f;
                var badge = new Rect2(iconRect.End - new Vector2(s * 1.5f, s * 1.3f), new Vector2(s * 1.5f, s * 1.3f));
                DrawRect(badge, new Color(0.03f, 0.1f, 0.05f, 0.9f));
                var o = badge.Position + new Vector2(s * 0.2f, s * 0.7f);
                DrawPolyline(new[] { o, o + new Vector2(s * 0.35f, s * 0.35f), o + new Vector2(s * 1.0f, -s * 0.5f) }, new Color(UiTheme.Good, fade), Mathf.Max(1.5f, 2 * _zoom), true);
            }
            else
            {
                var cost = n.Cost.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                var size = font.GetStringSize(cost, HorizontalAlignment.Left, -1, badgeFont);
                var badge = new Rect2(iconRect.End - new Vector2(size.X + 4, size.Y + 1), new Vector2(size.X + 4, size.Y + 1));
                DrawRect(badge, new Color(0.02f, 0.03f, 0.05f, 0.88f));
                DrawString(font, badge.Position + new Vector2(2, size.Y * 0.82f), cost, HorizontalAlignment.Left, -1, badgeFont, n.Affordable || locked ? textColor : new Color(UiTheme.Warning, fade));
            }
        }
    }
}
