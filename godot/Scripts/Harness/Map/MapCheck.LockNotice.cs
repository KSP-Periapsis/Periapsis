// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1482: the map in a career game with every building at level 1, run alone with <c>PERIAPSIS_MAP_PHASE=locknotice</c> (<c>-site orbit</c>; steps 300 to 309). The map carries no standing
/// upgrade line (its caption is the focus name only); a left click on the vessel's own path, which would open the node menu, posts one "Locked on the map" notice that names the buildings,
/// their levels and the level that opens patched conics; a second click inside the debounce window posts none more; the menu's Add manoeuvre node button is off and says why as its tooltip.
/// <c>map-locknotice.png</c> is taken with the notice on screen.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the lock notice phase runs (<c>PERIAPSIS_MAP_PHASE=locknotice</c>).</summary>
    public static bool LockNoticeOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "locknotice";

    private Vector2 _lnPoint;

    /// <summary>A screen point of the vessel's own path that is in the middle of the picture, in front of the body and under no marker or HUD control: a click there is a path click.</summary>
    private bool TryOwnPathClick(out Vector2 screen)
    {
        screen = default;
        var size = Viewport.GetVisibleRect().Size;
        var inView = new Rect2(size.X * 0.3f, size.Y * 0.15f, size.X * 0.4f, size.Y * 0.45f);
        var best = double.MaxValue;
        var found = false;
        foreach (var path in _map.LastSet.PickPaths)
        {
            if (path.Index != 0)
                continue;
            foreach (var p in path.Points)
            {
                var world = GodotFrames.Position(path.Centre + p.Relative) * MapView.MapScale;
                if (_map.Camera.IsPositionBehind(world) || _map.HiddenByBody(world))
                    continue;
                var at = _map.Camera.UnprojectPosition(world);
                if (!inView.HasPoint(at) || _map.PickTarget(at, includeLines: false) is not null)
                    continue;
                var score = at.DistanceTo(size * 0.5f);
                if (score < best)
                {
                    best = score;
                    screen = at;
                    found = true;
                }
            }
        }
        return found;
    }

    private int LockNoticeMessages() => _session.Messages.NewestFirst().Count(m => m.Title == DemoFreePlaySession.MapLockTitle);

    private void LockNoticeDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 300:
            {
                var home = Home();
                var r = (home.EquatorialRadius ?? 0) + 150_000.0;
                SetEllipse(r, r, 0.7);
                var difficulty = DifficultyPresets.ForMode("Career");
                _session.GameMode = "Career";
                _session.Difficulty = difficulty;
                _session.Facilities = new FacilityLevels("Career", CareerState.ForNewGame("Career", difficulty), 3, FacilityPrices.None);
                _report["lockLevels"] = new Dictionary<string, object?>
                {
                    ["trackingStation"] = _session.Facilities.LevelOf(FacilityBuildings.TrackingStation),
                    ["missionControl"] = _session.Facilities.LevelOf(FacilityBuildings.MissionControl),
                    ["patchedConicsAllowed"] = _session.PatchedConicsAllowed,
                };
                if (_session.PatchedConicsAllowed || _session.MapLockNotice() is null)
                    Fail("a new career game's level 1 does not lock patched conics and nodes");
                Key(Godot.Key.M);
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 3.0 * r;
                _map.Camera.Pitch = 0.6;
                _nextAt = t + 1.0;
                _step = 301;
                break;
            }
            case 301:
            {
                if (!TryOwnPathClick(out _lnPoint))
                {
                    Fail("no clear point on the vessel's path to click");
                    _done = true;
                    _finish();
                    return;
                }
                _report["lockCaption"] = _map.CaptionText;
                if (_map.CaptionText.Contains("upgrade", System.StringComparison.OrdinalIgnoreCase) || _map.CaptionText.Contains("only the current orbit", System.StringComparison.OrdinalIgnoreCase))
                    Fail("the map still carries a standing upgrade line: " + _map.CaptionText);
                ClickAt(_lnPoint);
                _nextAt = t + 0.4;
                _step = 302;
                break;
            }
            case 302:
            {
                var menu = _map.PathMenu;
                _report["lockAfterFirstClick"] = new Dictionary<string, object?>
                {
                    ["noticesPosted"] = _map.LockNoticesPosted, ["messages"] = LockNoticeMessages(), ["menuVisible"] = menu.Visible,
                    ["addNodeDisabled"] = menu.AddNodeButton.Disabled, ["addNodeTooltip"] = menu.AddNodeButton.TooltipText,
                };
                if (_map.LockNoticesPosted != 1 || LockNoticeMessages() != 1)
                    Fail("a click on the path of a locked map must post exactly one notice (posted " + _map.LockNoticesPosted + ", messages " + LockNoticeMessages() + ")");
                if (!menu.Visible || !menu.AddNodeButton.Disabled || menu.AddNodeButton.TooltipText.Length == 0)
                    Fail("the path menu must open with Add manoeuvre node off and its reason as the tooltip");
                // The notice's text: names the buildings, the levels and the level that opens patched conics.
                var text = _session.Messages.NewestFirst().FirstOrDefault(m => m.Title == DemoFreePlaySession.MapLockTitle)?.Body ?? "";
                _report["lockNoticeText"] = text;
                if (!text.Contains("Tracking Station") || !text.Contains("Mission Control") || !text.Contains("level 2"))
                    Fail("the notice does not name the buildings and the level: " + text);
                ClickAt(_lnPoint);
                _nextAt = t + 0.4;
                _step = 303;
                break;
            }
            case 303:
            {
                _report["lockAfterSecondClick"] = new Dictionary<string, object?> { ["noticesPosted"] = _map.LockNoticesPosted, ["messages"] = LockNoticeMessages() };
                if (_map.LockNoticesPosted != 1 || LockNoticeMessages() != 1)
                    Fail("a second click inside the debounce window must post no more (posted " + _map.LockNoticesPosted + ")");
                _nextAt = t + 0.3;
                _step = 304;
                break;
            }
        }
    }

    private void LockNoticeSample(double t)
    {
        if (_step != 304 || t < _nextAt - 1e-9)
            return;
        _saveShot(System.IO.Path.Combine(_outDir, "map-locknotice.png"));
        Key(Godot.Key.M);
        _done = true;
        _finish();
    }
}
