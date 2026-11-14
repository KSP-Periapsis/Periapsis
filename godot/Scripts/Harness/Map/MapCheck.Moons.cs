// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1654: the moons at far zoom, run alone with <c>PERIAPSIS_MAP_PHASE=moons</c> (<c>-site orbit</c>; steps 310 to 319). The vessel on a low orbit, the map focused on the home body.
/// Zoomed out until several planets are in view, every moon not kept (the focus, the craft's body, the target, a body the path enters) has no orbit line, no disc and no name
/// (<c>map-moons-far.png</c>); zoomed in on the home system, the home body's moons are drawn with their lines and discs again (<c>map-moons-near.png</c>).
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the moons phase runs (<c>PERIAPSIS_MAP_PHASE=moons</c>).</summary>
    public static bool MoonsOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "moons";

    private void MoonsDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 310:
            {
                var home = Home();
                var r = (home.EquatorialRadius ?? 0) + 100_000.0;
                SetEllipse(r, r, 0.0);
                Key(Godot.Key.M);
                _map.FocusBody(home.Id);
                _map.Camera.OrbitMetres = 4.0e10; // the inner planets in view
                _nextAt = t + 1.0;
                _step = 311;
                break;
            }
            case 311:
                ReadMoons("far", expectShown: false);
                _saveShot(System.IO.Path.Combine(_outDir, "map-moons-far.png"));
                _map.Camera.OrbitMetres = 8.0e7; // the home system
                _nextAt = t + 1.0;
                _step = 312;
                break;
            case 312:
                ReadMoons("near", expectShown: true);
                _saveShot(System.IO.Path.Combine(_outDir, "map-moons-near.png"));
                Key(Godot.Key.M);
                _done = true;
                _finish();
                break;
        }
    }

    private void ReadMoons(string view, bool expectShown)
    {
        var world = _session.World;
        var home = Home();
        var rows = new List<Dictionary<string, object?>>();
        foreach (var body in world.Bodies.Where(b => b.ParentId is int p && p != OrbitLines.StarBodyId))
        {
            var line = _map.LastSet.Lines.FirstOrDefault(l => l.Kind == OrbitLineKind.Body && l.OwnerId == body.Id);
            var disc = _map.SphereRoot(body.Id).Visible;
            var named = _map.BodyNames.TryGetValue(body.Id, out var name) && name.Length > 0;
            var fade = _map.LastSet.MoonFade.TryGetValue(body.Id, out var f) ? f : -1f;
            rows.Add(new Dictionary<string, object?> { ["id"] = body.Id, ["parent"] = body.ParentId, ["lineAlpha"] = line?.Alpha, ["disc"] = disc, ["named"] = named, ["fade"] = fade });
            var homeMoon = body.ParentId == home.Id;
            if (!expectShown && (line is not null || disc || named))
                Fail($"{view}: moon {body.Id} must be hidden at far zoom (line {line?.Alpha}, disc {disc}, named {named})");
            if (expectShown && homeMoon && (line is null || line.Alpha < 0.99f || !disc))
                Fail($"{view}: the home body's moon {body.Id} must be drawn zoomed in (line {line?.Alpha}, disc {disc})");
        }
        _report["moons-" + view] = new Dictionary<string, object?> { ["cameraMetres"] = _map.Camera.OrbitMetres, ["moons"] = rows };
    }
}
