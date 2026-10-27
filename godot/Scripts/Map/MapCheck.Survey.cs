// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 685 (docs/25 §11.9): the abundance overlay in the map, run alone with <c>PERIAPSIS_MAP_PHASE=survey</c> (<c>-harness map -site orbit</c>; steps 220 to 229). The setup is a
/// <b>fixture</b>: the craft is put in a polar orbit 200 km up and the home body is marked surveyed directly (the unit tests cover the survey action itself, because the harness craft carries no
/// survey scanner), with a fixed game seed so the picture repeats. Then: the map shows an overlay sphere on the surveyed body and on no other, the button names the scale, each sampled texel
/// is the field at that texel's direction, the button switches the overlay off and on. <c>survey-overlay.png</c> is the shot; <c>survey-overlay-off.png</c> the same view without it.
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the survey phase runs (<c>PERIAPSIS_MAP_PHASE=survey</c>).</summary>
    public static bool SurveyOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "survey";

    private readonly Dictionary<string, object?> _sv = new();

    /// <summary>The resource overlay's row in the Overlays tool (after a refresh of the panel), or null.</summary>
    private Button? OverlayRow()
    {
        Hud?.Overlays?.Refresh();
        return Hud?.Overlays?.ButtonFor(MapView.ResourceOverlayId(MapView.AbundanceResource));
    }

    private void SurveyDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 220:
            {
                if (!_session.TryPrimaryPhys(out var phys, out var body))
                {
                    Fail("the survey phase needs a vessel under physics (-site orbit)");
                    _done = true;
                    _finish();
                    return;
                }
                _session.SetResourceSeed(20261027);
                var r = (body.EquatorialRadius ?? 600_000.0) + 200_000.0;
                var speed = Math.Sqrt(body.Mu / r);
                _session.SetPrimaryPhysics(new PhysicsState(body.Id, new Vec3(r, 0, 0), new Vec3(0, 0, speed), _session.UniversalTime, phys.Mass)); // over the poles
                _session.MarkSurveyed(body.Name ?? "", MapView.AbundanceResource);
                _sv["fixture"] = "FIXTURE: polar orbit 200 km, " + body.Name + " marked surveyed directly, game seed 20261027";
                _nextAt = t + 0.5;
                _step = 221;
                break;
            }
            case 221:
            {
                Key(Godot.Key.M);
                _nextAt = t + 0.6;
                _step = 222;
                break;
            }
            case 222:
            {
                _map.FocusBody(Home().Id);
                // Plan 689: the overlay is switched from the rail's Overlays tool; open it for the shot.
                if (Hud?.Overlays is { Visible: false } panel)
                    Hud.TogglePanel(panel, Periapsis.GodotHead.Ui.ToolRail.OverlaysId);
                _map.Camera.OrbitMetres = 1.9e6;
                // Plan 692: look from the sun's side (a little to the left and above) so the shot shows the lit terrain, not the night side.
                var sun = _map.SunDirection;
                _map.Camera.Yaw = Math.Atan2(sun.X, sun.Z) + 0.45;
                _map.Camera.Pitch = Math.Clamp(Math.Asin(Math.Clamp(sun.Y, -1f, 1f)), 0.0, 1.0) + 0.3;
                _sv["sunDirection"] = sun.X.ToString("0.00", CultureInfo.InvariantCulture) + "," + sun.Y.ToString("0.00", CultureInfo.InvariantCulture) + "," + sun.Z.ToString("0.00", CultureInfo.InvariantCulture);
                _nextAt = t + 1.0;
                _step = 223;
                break;
            }
            case 225:
            {
                OverlayRow()?.EmitSignal(BaseButton.SignalName.Pressed); // off
                _nextAt = t + 0.6;
                _step = 226;
                break;
            }
            case 227:
            {
                OverlayRow()?.EmitSignal(BaseButton.SignalName.Pressed); // on again
                _nextAt = t + 0.6;
                _step = 228;
                break;
            }
            case 229:
            {
                Key(Godot.Key.M);
                _nextAt = t + 0.5;
                _step = 230;
                break;
            }
        }
    }

    private void SurveySample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 223:
            {
                var home = Home();
                var map = _map.AbundanceMapOf(home.Id);
                var mesh = _map.AbundanceMeshOf(home.Id);
                var others = _map.AbundanceBodies.Count(id => id != home.Id);
                var section = new Dictionary<string, object?>
                {
                    ["body"] = home.Name, ["overlayBodies"] = _map.AbundanceBodies.Count, ["otherBodiesWithOverlay"] = others,
                    ["overlayRowListed"] = OverlayRow() is not null, ["panelVisible"] = Hud?.Overlays?.Visible, ["legend"] = _map.LegendText,
                    ["rows"] = Hud?.Overlays?.RowIds.ToArray(),
                    ["meshVisible"] = mesh?.Visible, ["raster"] = map is null ? null : map.Width + "x" + map.Height,
                };
                _sv["on"] = section;
                if (map is null || mesh is null)
                {
                    Fail("the surveyed body has no overlay on the map");
                }
                else
                {
                    if (!mesh.Visible)
                        Fail("the overlay is not shown while it is on");
                    if (others != 0)
                        Fail(others + " bodies that were not surveyed carry an overlay");
                    // Each sampled texel is the field at its direction (the session's own value, difficulty multiplier included).
                    var checkedTexels = 0;
                    var worst = 0.0;
                    for (var y = 3; y < map.Height; y += 17)
                        for (var x = 5; x < map.Width; x += 23)
                        {
                            var direction = AbundanceOverlayMap.DirectionOfTexel(x, y, map.Width, map.Height);
                            var expected = _session.AbundanceAtDirection(home.Name ?? "", MapView.AbundanceResource, direction);
                            worst = Math.Max(worst, Math.Abs(expected - map.At(x, y)));
                            checkedTexels++;
                        }
                    section["texelsChecked"] = checkedTexels;
                    section["worstTexelError"] = worst;
                    if (worst > 1e-6)
                        Fail("an overlay texel differs from the field by " + worst.ToString("G3", CultureInfo.InvariantCulture));
                    section["low"] = map.LowFraction;
                    section["high"] = map.HighFraction;
                    var text = _map.LegendText;
                    if (!text.Contains("1 - 15 %", StringComparison.Ordinal))
                        Fail("the legend should name the scale 1 - 15 %: " + text);
                    if (OverlayRow() is null)
                        Fail("the Overlays tool does not list the resource overlay");
                }
                // The panel stood over the body in the shot (plan 692): the shot is of the globe, so the panel is closed for it (its row still works while hidden).
                if (Hud?.Overlays is { Visible: true } open)
                    Hud.TogglePanel(open, Periapsis.GodotHead.Ui.ToolRail.OverlaysId);
                _nextAt = t + 0.5;
                _step = 224;
                break;
            }
            case 224:
            {
                _saveShot(System.IO.Path.Combine(_outDir, "survey-overlay.png"));
                _nextAt = t + 0.2;
                _step = 225;
                break;
            }
            case 226:
            {
                var mesh = _map.AbundanceMeshOf(Home().Id);
                _sv["off"] = new Dictionary<string, object?> { ["meshVisible"] = mesh?.Visible, ["legend"] = _map.LegendText, ["on"] = _map.AbundanceOn };
                if (mesh is { Visible: true } || _map.AbundanceOn)
                    Fail("the button did not switch the overlay off");
                _saveShot(System.IO.Path.Combine(_outDir, "survey-overlay-off.png"));
                _nextAt = t + 0.2;
                _step = 227;
                break;
            }
            case 228:
            {
                if (!(_map.AbundanceMeshOf(Home().Id)?.Visible ?? false) || !_map.AbundanceOn)
                    Fail("the button did not switch the overlay on again");
                _nextAt = t + 0.2;
                _step = 229;
                break;
            }
            case 230:
            {
                _report["survey"] = _sv;
                if (_map.Active)
                    Fail("the map is still shown after the second M");
                _done = true;
                _finish();
                break;
            }
        }
    }
}
