// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 382: which moon orbits the map draws and which moons can be clicked. Steps 60..69 after the map scenario's own checks: the home planet focused at the entry framing and
/// zoomed far out, the star focused with the home planet clicked (its moons are no pick targets there), and the planet with the most moons focused with all of their orbits drawn.
/// </summary>
public sealed partial class MapCheck
{
    private int _bigId = -1;
    private int _homeId = -1;
    private const int StarId = OrbitLines.StarBodyId;

    private int MoonsOf(int parent)
    {
        var n = 0;
        foreach (var b in _session.World.Bodies)
        {
            if (b.ParentId == parent)
                n++;
        }
        return n;
    }

    private (int Full, int Faint, int Total) MoonLineStrength(int parent)
    {
        int full = 0, faint = 0, total = 0;
        foreach (var line in _map.LastSet.Lines)
        {
            if (line.Kind != OrbitLineKind.Body || line.AttractorId != parent)
                continue;
            total++;
            if (line.Alpha >= 0.99f)
                full++;
            else
                faint++;
        }
        return (full, faint, total);
    }

    /// <summary>Actions of the orbit phase.</summary>
    private void OrbitsDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 60:
                if (!_map.Active)
                    return;
                _homeId = Home().Id;
                _bigId = -1;
                var most = 0;
                foreach (var b in _session.World.Bodies)
                {
                    var n = MoonsOf(b.Id);
                    if (b.ParentId == StarId && n > most)
                    {
                        most = n;
                        _bigId = b.Id;
                    }
                }
                _map.FocusBody(_homeId);
                _nextAt = t + 0.4;
                _step = 61;
                break;
            case 62:
                _map.Camera.OrbitMetres = 2.0e9;
                _nextAt = t + 0.4;
                _step = 63;
                break;
            case 64:
                _map.FocusBody(StarId);
                _map.Camera.OrbitMetres = 1.5e11;
                _map.Camera.Pitch = 1.1;
                _nextAt = t + 0.5;
                _step = 65;
                break;
            case 66:
                _map.FocusBody(_bigId);
                _map.Camera.OrbitMetres = 4.0e8;
                _map.Camera.Pitch = 1.1;
                _nextAt = t + 0.5;
                _step = 67;
                break;
        }
    }

    /// <summary>Reads and shots of the orbit phase.</summary>
    private void OrbitsSample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        var section = new Dictionary<string, object?>();
        switch (_step)
        {
            case 61:
            {
                var s = MoonLineStrength(_homeId);
                section["moonLines"] = new[] { s.Full, s.Faint, s.Total };
                if (s.Total != MoonsOf(_homeId) || s.Full != s.Total)
                    Fail($"home focus: {s.Full} of {MoonsOf(_homeId)} moon orbits at full strength ({s.Total} drawn)");
                _saveShot(System.IO.Path.Combine(_outDir, "orbits-home-focus.png"));
                _report["orbitsHomeFocus"] = section;
                _nextAt = t + 0.1;
                _step = 62;
                break;
            }
            case 63:
            {
                var s = MoonLineStrength(_homeId);
                section["moonLines"] = new[] { s.Full, s.Faint, s.Total };
                if (s.Full != s.Total || s.Total != MoonsOf(_homeId))
                    Fail($"home focus, zoomed out: {s.Full} of {MoonsOf(_homeId)} moon orbits at full strength");
                _saveShot(System.IO.Path.Combine(_outDir, "orbits-home-far.png"));
                _report["orbitsHomeFar"] = section;
                _nextAt = t + 0.1;
                _step = 64;
                break;
            }
            case 65:
            {
                var s = MoonLineStrength(_bigId);
                section["bigPlanetMoonLines"] = new[] { s.Full, s.Faint, s.Total };
                var pickable = 0;
                foreach (var b in _session.World.Bodies)
                {
                    if (b.ParentId == _homeId && _map.BodyScreen.ContainsKey(b.Id))
                        pickable++;
                }
                section["homeMoonsPickableInSystemView"] = pickable;
                if (pickable != 0)
                    Fail($"system view: {pickable} moons of the home planet are pick targets");
                if (_map.BodyScreen.TryGetValue(_homeId, out var home))
                {
                    DoubleClick(home);
                    section["afterClickOnHomePlanet"] = _map.CurrentFocusName;
                    section["homePlanetFocused"] = _map.FocusBodyId == _homeId;
                    if (_map.FocusBodyId != _homeId)
                        Fail($"system view: clicking the home planet focused body {_map.FocusBodyId}");
                }
                else
                {
                    Fail("system view: the home planet is not on screen");
                }
                _saveShot(System.IO.Path.Combine(_outDir, "orbits-system.png"));
                _report["orbitsSystem"] = section;
                _nextAt = t + 0.1;
                _step = 66;
                break;
            }
            case 67:
            {
                var s = MoonLineStrength(_bigId);
                section["moonLines"] = new[] { s.Full, s.Faint, s.Total };
                section["moons"] = MoonsOf(_bigId);
                if (s.Total != MoonsOf(_bigId) || s.Full != s.Total)
                    Fail($"the planet with the most moons focused: {s.Full} of {MoonsOf(_bigId)} moon orbits at full strength");
                _saveShot(System.IO.Path.Combine(_outDir, "orbits-big-planet.png"));
                _report["orbitsBigPlanet"] = section;
                _nextAt = t + 0.1;
                _step = 70;
                break;
            }
        }
    }
}
