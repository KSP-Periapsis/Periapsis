// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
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
            case 68:
                Plan508Drive(t);
                break;
        }
    }

    // ---- plan 508: body names, the lines outside the focused system, the closest zoom -----------------------------------------------

    private int _sub508;

    private void Plan508Drive(double t)
    {
        var extent = OrbitLines.SystemExtentMetres(_session.World, _homeId);
        _map.FocusBody(_homeId);
        _map.Camera.Pitch = 0.9;
        switch (_sub508)
        {
            case 0:
                _map.Camera.OrbitMetres = 2.0 * extent; // the system fills the view
                break;
            case 1:
                _map.Camera.OrbitMetres = 8.0 * extent; // pulled back
                break;
            case 2:
                _map.Camera.OrbitMetres = 1.0; // one wheel notch in from nothing lands on the closest zoom
                _map.Zoom(+1);
                break;
        }
        _nextAt = t + 0.5;
        _step = 69;
    }

    private void Plan508Read(double t)
    {
        var home = Home();
        var radius = home.EquatorialRadius ?? 1.0;
        var extent = OrbitLines.SystemExtentMetres(_session.World, _homeId);
        float starOrbits = 0f, otherMoons = 0f;
        var homeStarOrbit = 0f;
        foreach (var line in _map.LastSet.Lines)
        {
            if (line.Kind != OrbitLineKind.Body)
                continue;
            if (line.AttractorId == StarId)
            {
                starOrbits = Math.Max(starOrbits, line.Alpha);
                if (line.OwnerId == _homeId)
                    homeStarOrbit = line.Alpha;
            }
            else if (line.AttractorId != _homeId)
            {
                otherMoons = Math.Max(otherMoons, line.Alpha);
            }
        }
        var names = new Dictionary<string, object?>();
        foreach (var pair in _map.BodyNames)
            names[pair.Key.ToString(CultureInfo.InvariantCulture)] = pair.Value;
        // Plan 515: a body whose lines are faded out has no name and no icon; no name sits under a nearer body's disc.
        int fadedNamed = 0, fadedIconsShown = 0, coveredNamed = 0, faded = 0;
        foreach (var body in _session.World.Bodies)
        {
            var named = _map.BodyNames.TryGetValue(body.Id, out var shown) && shown.Length > 0;
            if (_map.BodyLinesFade(body) <= 0.003f)
            {
                faded++;
                if (named)
                    fadedNamed++;
                if (_map.SphereRoot(body.Id).Visible)
                    fadedIconsShown++;
            }
            if (named && _map.IsCoveredByNearerBody(body.Id, _map.SphereRoot(body.Id)))
                coveredNamed++;
        }
        var section = new Dictionary<string, object?>
        {
            ["bodiesWithLinesFadedOut"] = faded,
            ["fadedOutBodiesNamed"] = fadedNamed,
            ["fadedOutBodiesWithIcon"] = fadedIconsShown,
            ["namedBodiesUnderANearerDisc"] = coveredNamed,
            ["cameraMetres"] = _map.Camera.OrbitMetres,
            ["cameraRadii"] = _map.Camera.OrbitMetres / radius,
            ["systemExtentMetres"] = extent,
            ["maxAlphaOfPlanetOrbitsRoundTheStar"] = starOrbits,
            ["alphaOfHomeOrbitRoundTheStar"] = homeStarOrbit,
            ["maxAlphaOfOtherSystemsMoonOrbits"] = otherMoons,
            ["homeDiscRadiusPixels"] = _map.BodyDiscPixels(_map.SphereRoot(_homeId)),
            ["bodyNames"] = names,
        };
        var key = "plan508-" + _sub508.ToString(CultureInfo.InvariantCulture);
        _report[key] = section;
        switch (_sub508)
        {
            case 0:
                if (starOrbits > 0.01f || otherMoons > 0.01f)
                    Fail($"plan 508: lines outside the system still drawn with the system filling the view (planets {starOrbits:F2}, other moons {otherMoons:F2})");
                break;
            case 1:
                if (homeStarOrbit < 0.99f || starOrbits < 0.99f)
                    Fail($"plan 508: the planets' orbits must be back in full when pulled back ({starOrbits:F2})");
                break;
            case 2:
                if (_map.Camera.OrbitMetres / radius > 1.06)
                    Fail($"plan 508: the closest zoom is {_map.Camera.OrbitMetres / radius:F3} radii, expected 1.05");
                if (_map.BodyNames.TryGetValue(_homeId, out var name) && name.Length > 0)
                    Fail("plan 508: the home body is named over its disc at the closest zoom");
                break;
        }
        if (_sub508 == 0 && faded == 0)
            Fail("plan 515: no body has its lines faded out with the system filling the view");
        if (fadedNamed > 0 || fadedIconsShown > 0)
            Fail($"plan 515: {fadedNamed} faded-out bodies still named, {fadedIconsShown} with an icon ({key})");
        if (coveredNamed > 0)
            Fail($"plan 515: {coveredNamed} names drawn under a nearer body's disc ({key})");
        _saveShot(System.IO.Path.Combine(_outDir, key + ".png"));
        _nextAt = t + 0.1;
        _sub508++;
        _step = _sub508 < 3 ? 68 : 70;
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
                _step = 68;
                break;
            }
            case 69:
                Plan508Read(t);
                break;
        }
    }
}
