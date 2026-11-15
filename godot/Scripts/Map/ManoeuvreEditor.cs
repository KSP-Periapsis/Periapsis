// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Placing and retiming manoeuvre nodes in the map (plan 270), the counterpart of the Unity <c>ManoeuvreNodeInteraction</c>. The gestures are Unity's:
/// <list type="bullet">
/// <item><description>left click on an orbit line: the path menu (plan 384: Warp here, Add manoeuvre node); the menu option makes a node there (the time comes from the shared <see cref="ManoeuvreEditing.TryClosestOnPath"/> on the sampled path, the node
/// is created by <see cref="DemoFreePlaySession.TryAddManoeuvreNodeAtUt"/> and selected); while the pointer is near a line a preview dot shows where a click would put it;</description></item>
/// <item><description>left click on a node's dot: select it; a left drag that starts on a node's dot retimes it along its own pre-burn path (the path with that node's index in
/// <see cref="OrbitLineSet.PickPaths"/>), a right press or Escape puts it back;</description></item>
/// <item><description>right click on a node's dot: select it and ask for the context menu.</description></item>
/// </list>
/// A line counts as near within <see cref="UiTheme.MapLinePickPixels"/> of the pointer on screen, a dot within <see cref="UiTheme.MapNodePickPixels"/>. The pointer is a ray from the
/// map camera; the path is mapped to the map's scaled Godot space point by point, and the closest edge is the one that subtends the least angle at the camera.
/// </summary>
public sealed class ManoeuvreEditor
{
    private static readonly Func<Vec3, Vec3> ToMapSpace = v =>
    {
        var g = GodotFrames.Position(v) * MapView.MapScale;
        return new Vec3(g.X, g.Y, g.Z);
    };

    private readonly MapView _map;
    private readonly DemoFreePlaySession _session;
    private readonly Action<string> _log;
    private bool _leftArmed;
    private bool _leftDragged;
    private bool _suppressClick;
    private Vector2 _leftPress;
    private int _grabbed = -1;
    private bool _rightArmed;
    private bool _rightDragged;
    private Vector2 _rightPress;
    private Vector2 _mouse;
    private bool _haveMouse;
    private int _retimeIndex = -1;
    private double _preDragUt;
    private PickPath? _retimePatch;
    private double _retimeShift;
    private bool _leftHeld;
    private readonly System.Collections.Generic.List<LapCandidate> _lapCandidates = new();
    private readonly System.Collections.Generic.List<(PathHit Hit, int Index, int Attractor, Vec3 Relative)> _lapHits = new();
    private int _hitAttractorId = -1;
    private Vec3 _hitRelative;

    public ManoeuvreEditor(MapView map, DemoFreePlaySession session, Action<string> log)
    {
        _map = map;
        _session = session;
        _log = log;
    }

    /// <summary>A node was placed by a click (the host opens the manoeuvre panel).</summary>
    public event Action? NodePlaced;

    /// <summary>
    /// A click on an orbit path (plan 384): the time of the point, the pointer position (the host opens the path menu), and the point's inertial position with the id of the
    /// attractor its line is drawn about (plan 1698: the "Focus here" choice of the menu takes both).
    /// </summary>
    public event Action<double, Vector2, Vec3, int>? PathClicked;

    /// <summary>Plan 416: true when a body or another vessel (its dot, sphere or orbit line) is under a screen position; such a click is a target click, not a path click.</summary>
    public Func<Vector2, bool>? MarkerPicker { get; set; }

    /// <summary>Plan 416: a click landed on a body or another vessel (see <see cref="MarkerPicker"/>); the pointer position (the host opens the target menu).</summary>
    public event Action<Vector2>? MarkerClicked;

    /// <summary>Plan 416: true when what <see cref="MarkerPicker"/> found is a dot or a sphere (not just an orbit line).</summary>
    public Func<Vector2, bool>? MarkerUnderPointerIsDotOrSphere { get; set; }

    /// <summary>Plan 571: true when a vessel's or waypoint's dot (not a body's disc) is under a screen position.</summary>
    public Func<Vector2, bool>? MarkerUnderPointerIsDot { get; set; }

    /// <summary>Plan 571: true when a body's disc is under a screen position.</summary>
    public Func<Vector2, bool>? BodyUnderPointer { get; set; }

    /// <summary>Plan 571: true when a body's sphere lies between the camera and a map-space point.</summary>
    public Func<Vector3, bool>? PointIsHiddenByBody { get; set; }

    /// <summary>A click (left or right) on a node's dot: the node's index and the pointer position (the host opens the context menu).</summary>
    public event Action<int, Vector2>? ContextMenuRequested;

    /// <summary>Plan 385 (harness): the retime calls, how many found the path under the pointer, and the last hit's UT and distance in pixels.</summary>
    public int RetimeCalls { get; private set; }

    public int RetimeHits { get; private set; }

    public double LastRetimeUt { get; private set; }

    public double LastRetimePixels { get; private set; }

    /// <summary>True while a node is being dragged along its path.</summary>
    public bool Retiming => _retimeIndex >= 0;

    /// <summary>The index of the node being retimed, or -1.</summary>
    public int RetimeIndex => _retimeIndex;

    /// <summary>Where a click would place a node: the screen position of the point on the line, or null when no line is near the pointer.</summary>
    public Vector2? PreviewScreen { get; private set; }

    /// <summary>The time at the preview point, or null.</summary>
    public double? PreviewUt { get; private set; }

    /// <summary>The last placement or retime refusal ("Node UT is in the past.", ...), or null.</summary>
    public string? LastRefusal { get; private set; }

    // ---- picking --------------------------------------------------------------------------------------------------------------

    /// <summary>The node whose dot is nearest to a screen position within the pick distance, or -1.</summary>
    public int PickNode(Vector2 screen)
    {
        var best = -1;
        double bestDistance = UiTheme.Px(UiTheme.MapNodePickPixels);
        foreach (var marker in _map.LastSet.NodeMarkers)
        {
            if (!_map.Markers.Screen.TryGetValue(NodeKey(marker.Index), out var at))
                continue;
            var d = at.DistanceTo(screen);
            if (d <= bestDistance)
            {
                bestDistance = d;
                best = marker.Index;
            }
        }
        return best;
    }

    /// <summary>The key of a node's dot in <see cref="MapMarkers"/>.</summary>
    public static string NodeKey(int index) => "node" + index;

    /// <summary>
    /// The point of the sampled paths nearest the pointer on screen, within the pick distance: the path's index (0 the vessel's own, i + 1 the planned orbit after node i), the hit,
    /// and the pointer's distance to it in pixels. <paramref name="onlyIndex"/> limits it to one path index (a retime), -1 for all.
    /// </summary>
    public bool TryFindOnLines(Vector2 screen, int onlyIndex, out int pathIndex, out PathHit hit, out double pixels, PickPath? onlyPatchOf = null)
    {
        pathIndex = -1;
        hit = default;
        _hitAttractorId = -1;
        _hitRelative = Vec3.Zero;
        pixels = double.MaxValue;
        var camera = _map.Camera;
        var origin = camera.ProjectRayOrigin(screen);
        var direction = camera.ProjectRayNormal(screen);
        var rayOrigin = new Vec3(origin.X, origin.Y, origin.Z);
        var rayDirection = new Vec3(direction.X, direction.Y, direction.Z);
        var limit = UiTheme.Px(UiTheme.MapLinePickPixels);
        _lapCandidates.Clear();
        _lapHits.Clear();
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (onlyIndex >= 0 && path.Index != onlyIndex)
                continue;
            // Plan 1583: a retime stays on the patch the node was grabbed on (the first segment, or a later patch about the same body).
            if (onlyPatchOf is not null && (path.Later != onlyPatchOf.Later || path.AttractorId != onlyPatchOf.AttractorId))
                continue;
            if (!ManoeuvreEditing.TryClosestOnPath(path.Points, path.Centre, ToMapSpace, rayOrigin, rayDirection, out var candidate))
                continue;
            var world = new Vector3(candidate.Position.X, candidate.Position.Y, candidate.Position.Z);
            if (camera.IsPositionBehind(world))
                continue;
            var distance = camera.UnprojectPosition(world).DistanceTo(screen);
            if (distance > limit)
                continue;
            _lapCandidates.Add(new LapCandidate(candidate.Ut, distance));
            // The hit's position is in the map's display space; the inertial point (relative to the origin) is the same edge interpolated in the path's own metres.
            var edgeStart = path.Points[candidate.Segment];
            var edgeEnd = path.Points[candidate.Segment + 1];
            var relative = path.Centre + (edgeStart.Relative + (edgeEnd.Relative - edgeStart.Relative) * candidate.T);
            _lapHits.Add((candidate, path.Index, path.AttractorId, relative));
        }
        if (_lapCandidates.Count == 0)
            return false;
        // Plan 1655: laps drawn on top of each other are all under the click; a placement means the earliest still ahead (a retime keeps the nearest, on the path it follows).
        var chosen = onlyIndex < 0 ? OrbitLapRules.ChooseLap(_lapCandidates, _session.UniversalTime) : OrbitLapRules.ChooseLap(_lapCandidates, double.NegativeInfinity, 0.0);
        pixels = _lapCandidates[chosen].Pixels;
        var lap = _lapHits[chosen];
        (hit, pathIndex) = (lap.Hit, lap.Index);
        _hitAttractorId = lap.Attractor;
        _hitRelative = lap.Relative;
        return true;
    }

    /// <summary>The screen position of a path hit.</summary>
    public Vector2 ScreenOf(in PathHit hit) =>
        _map.Camera.UnprojectPosition(new Vector3(hit.Position.X, hit.Position.Y, hit.Position.Z));

    // ---- gestures -------------------------------------------------------------------------------------------------------------

    /// <summary>A left press. True when it grabbed a node's dot (so the camera does not start a drag).</summary>
    public bool OnLeftPress(Vector2 position)
    {
        _mouse = position;
        _haveMouse = true;
        _leftArmed = true;
        _leftHeld = true;
        _leftDragged = false;
        _leftPress = position;
        _grabbed = PickNode(position);
        return _grabbed >= 0;
    }

    /// <summary>The pointer moved.</summary>
    public void OnMotion(Vector2 position)
    {
        _mouse = position;
        _haveMouse = true;
        if (_rightArmed && position.DistanceTo(_rightPress) > UiTheme.Px(UiTheme.MapClickSlopPixels))
            _rightDragged = true;
        if (!_leftArmed)
            return;
        if (!_leftDragged && position.DistanceTo(_leftPress) > UiTheme.Px(UiTheme.MapClickSlopPixels))
        {
            _leftDragged = true;
            // Only a drag that began on a node's dot retimes it.
            if (_grabbed >= 0 && !Retiming)
            {
                _session.SelectManoeuvreNodeIndex(_grabbed);
                if (_session.ManoeuvrePlan.SelectedNode is { } node)
                {
                    _retimeIndex = _session.ManoeuvrePlan.SelectedIndex;
                    _preDragUt = node.UniversalTime;
                    BeginRetimePatch(node.UniversalTime);
                }
            }
        }
        if (Retiming)
            Retime(position);
    }

    /// <summary>A left release: a click on a dot selects, a click on a line places a node, the end of a drag lets go.</summary>
    public void OnLeftRelease(Vector2 position)
    {
        _mouse = position;
        _haveMouse = true;
        var wasRetime = Retiming;
        _retimeIndex = -1;
        var click = _leftArmed && !_leftDragged;
        var suppressed = _suppressClick;
        _leftArmed = false;
        _leftHeld = false;
        _leftDragged = false;
        _suppressClick = false;
        var grabbed = _grabbed;
        _grabbed = -1;
        if (!click || wasRetime || suppressed)
        {
            // Plan 1370: a release over the vessel's own path that places nothing says why (it used to do nothing, which looked like a node that could not be set).
            var why = wasRetime ? Txt.Get("#PERI_me_why_drag") : suppressed ? Txt.Get("#PERI_me_why_double") : Txt.Get("#PERI_me_why_moved");
            ReportIgnored(position, why);
            return;
        }
        if (grabbed >= 0)
        {
            // Plan 710: a click on a node's dot selects it and opens its menu (Warp, Edit, Delete), as a right click does.
            _session.SelectManoeuvreNodeIndex(grabbed);
            ContextMenuRequested?.Invoke(grabbed, position);
            return;
        }
        Place(position);
    }

    /// <summary>Marks the click in progress as not a placement (it was the second click of a double click that focused a body).</summary>
    public void SuppressClick() => _suppressClick = true;

    /// <summary>A right press: while retiming it cancels the drag, else it arms a context-menu click.</summary>
    public void OnRightPress(Vector2 position)
    {
        _mouse = position;
        _haveMouse = true;
        if (Retiming)
        {
            CancelRetime();
            return;
        }
        _rightArmed = true;
        _rightDragged = false;
        _rightPress = position;
    }

    /// <summary>A right release: a click on a node's dot selects it and asks for the menu.</summary>
    public void OnRightRelease(Vector2 position)
    {
        var click = _rightArmed && !_rightDragged;
        _rightArmed = false;
        _rightDragged = false;
        if (!click)
            return;
        var index = PickNode(position);
        if (index < 0)
            return;
        _session.SelectManoeuvreNodeIndex(index);
        ContextMenuRequested?.Invoke(index, position);
    }

    /// <summary>Puts a node being retimed back at the time it had when the drag began.</summary>
    public void CancelRetime()
    {
        if (!Retiming)
            return;
        _session.SetManoeuvreNodeTime(_preDragUt);
        _retimeIndex = -1;
        _leftArmed = false;
    }

    /// <summary>Plan 1370: logs and posts why a click on the vessel's own path placed nothing; a release away from every path says nothing.</summary>
    private void ReportIgnored(Vector2 position, string why)
    {
        if (!TryFindOnLines(position, -1, out _, out _, out _))
            return;
        LastRefusal = Txt.Get("#PERI_me_ignored_refusal", why);
        _log("[Periapsis.Godot] map click on a path ignored: " + why);
        _session.PostMessage(Periapsis.Sim.Messages.MessageCategory.General, Periapsis.Sim.Messages.MessageSeverity.Info, Txt.Get("#PERI_me_ignored_title"), Txt.Get("#PERI_me_ignored_text", why), toast: true);
    }

    private void Place(Vector2 position)
    {
        // Plan 416: a body, another vessel or one of their orbit lines under the click is a target click. The vessel's own path under it comes first for a line, so a node can still be put on
        // the path where it crosses a body's orbit line, but a dot or a sphere under the pointer is what the player aimed at.
        var markerPicked = MarkerPicker?.Invoke(position) ?? false;
        var onOwnPath = TryFindOnLines(position, -1, out _, out var hit, out _);
        var attractor = _hitAttractorId;
        if (markerPicked && !onOwnPath)
        {
            MarkerClicked?.Invoke(position);
            return;
        }
        if (!onOwnPath)
            return;
        // A dot or a sphere under the pointer (a vessel's dot sits on its own path) is a target click even over the path; a line of someone else's is not.
        // Plan 571: the line is drawn over the disc, so within its tolerance it wins over a body, unless its point is on the far side of that body.
        var hidden = PointIsHiddenByBody?.Invoke(new Vector3(hit.Position.X, hit.Position.Y, hit.Position.Z)) == true;
        if (markerPicked && (MarkerUnderPointerIsDot?.Invoke(position) == true || (hidden && BodyUnderPointer?.Invoke(position) == true)))
        {
            MarkerClicked?.Invoke(position);
            return;
        }
        // Plan 384: a click on a path no longer places a node by itself: it asks for the popup (Warp here / Add manoeuvre node).
        PathClicked?.Invoke(hit.Ut, position, MapFocusModel.Absolute(_map.LastSet.Origin, _hitRelative), attractor);
    }

    /// <summary>Adds a node at <paramref name="ut"/> (the popup option "Add manoeuvre node"; the placement a click used to do).</summary>
    public void AddNodeAt(double ut)
    {
        if (_session.TryAddManoeuvreNodeAtUt(ut, out var reason))
        {
            LastRefusal = null;
            NodePlaced?.Invoke();
        }
        else
        {
            LastRefusal = reason;
            _log("[Periapsis.Godot] manoeuvre node not placed: " + reason);
            // Plan 435: a refusal tells the player why (it used to go to the log only, so a click that did nothing looked broken).
            _session.PostMessage(Periapsis.Sim.Messages.MessageCategory.General, Periapsis.Sim.Messages.MessageSeverity.Warning, Txt.Get("#PERI_me_not_placed"), reason ?? "", toast: true);
        }
    }

    /// <summary>
    /// Plan 1583: which patch of its path the grabbed node is on (a later patch that covers its time, else the path's own first segment) and how many whole revolutions
    /// it is past the start of that loop, so the drag keeps both (the node used to fall back into the first revolution when it was dragged).
    /// </summary>
    private void BeginRetimePatch(double nodeUt)
    {
        _retimePatch = null;
        _retimeShift = 0.0;
        PickPath? main = null;
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (path.Index != _retimeIndex || path.Points.Count < 2)
                continue;
            if (path.Later)
            {
                if (path.Points[0].Ut <= nodeUt && nodeUt <= path.Points[path.Points.Count - 1].Ut)
                {
                    _retimePatch = path;
                    return;
                }
            }
            else
                main = path;
        }
        _retimePatch = main;
        if (main is { Loop: true } && _session.ManoeuvreNodeOrbitPeriod() is { } period)
            _retimeShift = ManoeuvreEditing.RevolutionShift(nodeUt, main.Points[0].Ut, period);
    }

    private void Retime(Vector2 position)
    {
        // The path the node starts from: index i is the pre-burn orbit of node i (0 the vessel's own).
        RetimeCalls++;
        if (!TryFindOnLines(position, _retimeIndex, out _, out var hit, out var hitPixels, _retimePatch))
            return;
        RetimeHits++;
        LastRetimeUt = hit.Ut + _retimeShift;
        LastRetimePixels = hitPixels;
        _session.SetManoeuvreNodeTime(ManoeuvreEditing.ClampRetimeUt(hit.Ut + _retimeShift, _session.UniversalTime));
        // The plan keeps its nodes sorted by time; the selection follows the moved node.
        _retimeIndex = _session.ManoeuvrePlan.SelectedIndex;
    }

    /// <summary>
    /// Once per frame after the map updated: the preview dot while the pointer is over a line and nothing else has the pointer (no drag, no press, not over a dot).
    /// </summary>
    /// <param name="pointerOverUi">True when a UI control is under the pointer.</param>
    public void Update(bool pointerOverUi)
    {
        if (!_haveMouse || pointerOverUi || Retiming || _leftArmed || PickNode(_mouse) >= 0 || MarkerUnderPointerIsDot?.Invoke(_mouse) == true)
        {
            PreviewScreen = null;
            PreviewUt = null;
            _previewAge = int.MaxValue;
            return;
        }
        // Plan 331: the search runs over every sampled point of every path (a coasting vessel has 2048), so it runs when the pointer moved, and otherwise every few frames:
        // the lines only creep while the pointer is still. The last result stands in between.
        if (_mouse == _previewMouse && _previewAge < PreviewEveryFrames)
        {
            _previewAge++;
            return;
        }
        _previewMouse = _mouse;
        _previewAge = 1;
        PreviewScreen = null;
        PreviewUt = null;
        if (TryFindOnLines(_mouse, -1, out _, out var hit, out _))
        {
            var covered = PointIsHiddenByBody?.Invoke(new Vector3(hit.Position.X, hit.Position.Y, hit.Position.Z)) == true && BodyUnderPointer?.Invoke(_mouse) == true;
            if (!covered)
            {
                PreviewScreen = ScreenOf(hit);
                PreviewUt = hit.Ut;
            }
        }
    }

    /// <summary>With the pointer still, the preview point is looked for again after this many frames.</summary>
    public const int PreviewEveryFrames = 6;

    private Vector2 _previewMouse = new(float.NaN, float.NaN);
    private int _previewAge = int.MaxValue;

    /// <summary>The pointer position as the editor last saw it.</summary>
    public Vector2 Mouse => _mouse;

    /// <summary>True while the left button is held after a press the editor saw.</summary>
    public bool LeftHeld => _leftHeld;
}
