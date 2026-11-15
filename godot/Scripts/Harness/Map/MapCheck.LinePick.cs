// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 571: a click on the vessel's own orbit line wins over the body's disc behind it, run alone with <c>PERIAPSIS_MAP_PHASE=linepick</c> (<c>-site orbit</c>; steps 140 to 149).
/// The vessel goes on a low circular orbit, the map looks at the home body from above the plane at an angle. Three kinds of synthetic click, each read from the editor's own events:
/// a point of the near-side line over the disc (the path menu opens, no target click), a point on the disc far from every part of the line (a target click on the body), a point of the
/// far-side line seen through the disc, at least the line pick distance from every visible part of the line (a target click on the body). <c>map-linepick.png</c>.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the line-pick phase runs (<c>PERIAPSIS_MAP_PHASE=linepick</c>).</summary>
    public static bool LinePickOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "linepick";

    private string _lpLast = "";

    private void LinePickDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 140:
            {
                var home = Home();
                var r = (home.EquatorialRadius ?? 0) + 100_000.0;
                SetEllipse(r, r, 0.7);
                Key(Godot.Key.M);
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 3.0 * r;
                _map.Camera.Pitch = 0.6;
                _nextAt = t + 0.8;
                _step = 141;
                break;
            }
            case 141:
            {
                _map.Editor.PathClicked += (_, _, _, _) => _lpLast = "path";
                _map.Editor.MarkerClicked += _ => _lpLast = "marker";
                RunLinePickClicks();
                _nextAt = t + 0.3;
                _step = 142;
                break;
            }
        }
    }

    private void LinePickSample(double t)
    {
        if (_step != 142 || t < _nextAt - 1e-9)
            return;
        _saveShot(System.IO.Path.Combine(_outDir, "map-linepick.png"));
        Key(Godot.Key.M);
        _done = true;
        _finish();
    }

    private void RunLinePickClicks()
    {
        var limit = UiTheme.Px(UiTheme.MapLinePickPixels);
        var points = new List<(Vector2 Screen, bool Hidden)>();
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (path.Index != 0)
                continue;
            foreach (var p in path.Points)
            {
                var world = GodotFrames.Position(path.Centre + p.Relative) * MapView.MapScale;
                if (_map.Camera.IsPositionBehind(world))
                    continue;
                points.Add((_map.Camera.UnprojectPosition(world), _map.HiddenByBody(world)));
            }
        }
        var size = Viewport.GetVisibleRect().Size;
        var inView = new Rect2(size.X * 0.1f, size.Y * 0.1f, size.X * 0.8f, size.Y * 0.8f);
        var lines = new Dictionary<string, object?> { ["linePoints"] = points.Count, ["pickPixels"] = limit };
        _report["linePick"] = lines;

        // A: the near-side line over the disc, deepest into it.
        Vector2? near = null;
        var nearDepth = double.MaxValue;
        var home = Home();
        var centre = _map.BodyScreen.TryGetValue(home.Id, out var c) ? c : size * 0.5f;
        foreach (var (screen, hidden) in points)
        {
            if (hidden || !inView.HasPoint(screen) || _map.PickTarget(screen, includeLines: false, includeBodies: false) is not null)
                continue;
            if (_map.PickTarget(screen, includeLines: false) is not { Kind: TargetKind.Body })
                continue;
            var d = screen.DistanceTo(centre);
            if (d < nearDepth)
            {
                nearDepth = d;
                near = screen;
            }
        }
        // C: the far-side line through the disc, farthest from every visible line point.
        Vector2? far = null;
        var farGap = (double)limit + 5.0;
        foreach (var (screen, hidden) in points)
        {
            if (!hidden || !inView.HasPoint(screen) || _map.PickTarget(screen, includeLines: false) is not { Kind: TargetKind.Body })
                continue;
            var gap = double.MaxValue;
            foreach (var (other, otherHidden) in points)
            {
                if (!otherHidden)
                    gap = System.Math.Min(gap, screen.DistanceTo(other));
            }
            if (gap > farGap)
            {
                farGap = gap;
                far = screen;
            }
        }
        // B: a disc point far from every part of the line.
        Vector2? disc = null;
        var discGap = (double)limit + 5.0;
        for (var x = 0.1f; x < 0.9f; x += 0.01f)
        {
            for (var y = 0.1f; y < 0.9f; y += 0.01f)
            {
                var s = new Vector2(size.X * x, size.Y * y);
                if (_map.PickTarget(s, includeLines: false) is not { Kind: TargetKind.Body })
                    continue;
                var gap = double.MaxValue;
                foreach (var (other, _) in points)
                    gap = System.Math.Min(gap, s.DistanceTo(other));
                if (gap > discGap)
                {
                    discGap = gap;
                    disc = s;
                }
            }
        }

        CheckLinePickClick(lines, "nearSideLine", near, "path");
        CheckLinePickClick(lines, "discAwayFromLine", disc, "marker");
        CheckLinePickClick(lines, "farSideLineBehindDisc", far, "marker");
    }

    private void CheckLinePickClick(Dictionary<string, object?> lines, string name, Vector2? at, string expected)
    {
        if (at is not { } point)
        {
            Fail("linepick " + name + ": no such screen point in this view");
            return;
        }
        _lpLast = "none";
        ClickAt(point);
        lines[name] = new Dictionary<string, object?> { ["screen"] = new[] { point.X, point.Y }, ["event"] = _lpLast, ["expected"] = expected };
        if (_lpLast != expected)
            Fail($"linepick {name}: the click gave '{_lpLast}', expected '{expected}'");
    }
}
