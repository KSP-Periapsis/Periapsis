// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 429 (commnet steps 05 to 08): the network in the map and on the HUD, run alone with <c>PERIAPSIS_MAP_PHASE=network</c> (<c>-harness map -site orbit</c>; steps 200 to 219). The setup is
/// a <b>fixture</b>, not the game: the network is switched on for this run, the ground stations get a made-up DSN power (the install holds none and none is recorded: the figure is derived from the
/// antennas so that the links come out at a mid strength, and every report and shot says so), and three copies of the active craft (relays at other places) are added around the home body so
/// there are links to draw. The active craft is put behind the body from the home station, so its direct link is blocked and its path home is through a relay.
/// <list type="number">
/// <item><description>Setup, then 3.5 s for the solve to settle. The HUD: the signal indicator is shown, lit bars follow the strength, its text is the install's own, it overlaps no other HUD
/// control. <c>network-hud.png</c> (the flight view).</description></item>
/// <item><description>The map, the active vessel's mode: lines are drawn, at least one on the path (thicker), the blocked direct link drawn dashed and dim, the caption carries the summary with the
/// path. <c>network-map-active.png</c>. The button cycles the mode: all links (more lines, <c>network-map-all.png</c>), then off (no line and no station dot), then back.</description></item>
/// <item><description>The DSN power is taken away: after the hold the HUD says no signal and partial control (the install's text), the stage stack is dimmed, no link reaches a station, the control
/// state is partial. <c>network-map-nosignal.png</c> and <c>network-hud-nosignal.png</c>.</description></item>
/// </list>
/// </summary>
public sealed partial class MapCheck
{
    /// <summary>True when only the network phase runs (<c>PERIAPSIS_MAP_PHASE=network</c>).</summary>
    public static bool NetworkOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PHASE") == "network";

    /// <summary>The HUD (set by the host; the network phase reads the signal indicator).</summary>
    public Hud? Hud { get; set; }

    /// <summary>The mode the settings file holds (set by the host), read back after the button was pressed.</summary>
    public Func<NetworkOverlayMode?>? StoredNetworkMode { get; set; }

    /// <summary>The install root (set by the host), for the install's own words.</summary>
    public string? InstallRoot { get; set; }

    private readonly Dictionary<string, object?> _nw = new();
    private int _nwActiveSegments;
    private int _nwAllSegments;
    private int _nwModeChanges;

    private static FacilityLimitsTable NetworkFixtureTable(double metres)
    {
        var text = FormattableString.Invariant($"TrackingStation 1 dsnPower {metres}\nTrackingStation 2 dsnPower {metres}\nTrackingStation 3 dsnPower {metres}\n");
        var table = FacilityLimitsTable.Parse(text, "[H] harness fixture, not a game value", out var problems);
        if (problems.Count > 0)
            throw new InvalidOperationException(string.Join("; ", problems));
        return table;
    }

    private void SetCircular(int bodyId, double mu, double radius, double angle, int index, double mass)
    {
        var position = new Vec3(radius * Math.Cos(angle), radius * Math.Sin(angle), 0.0);
        var speed = Math.Sqrt(mu / radius);
        var velocity = new Vec3(-speed * Math.Sin(angle), speed * Math.Cos(angle), 0.0);
        if (index == DemoFreePlaySession.PrimaryVesselIndex)
        {
            _session.SetPrimaryPhysics(new PhysicsState(bodyId, position, velocity, _session.UniversalTime, mass));
            return;
        }
        throw new InvalidOperationException("only the primary is placed under physics");
    }

    private void AddRelayCopy(string name, int bodyId, double mu, double radius, double angle)
    {
        var primary = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        var position = new Vec3(radius * Math.Cos(angle), radius * Math.Sin(angle), 0.0);
        var speed = Math.Sqrt(mu / radius);
        var velocity = new Vec3(-speed * Math.Sin(angle), speed * Math.Cos(angle), 0.0);
        var elements = TwoBody.ElementsFromState(mu, new StateVector(position, velocity), _session.UniversalTime, bodyId);
        // Plan 691: since plan 444 two craft with only direct or built-in antennas never link and only a craft with a relay antenna passes a signal on, so each relay copy
        // carries a fixed relay antenna (RelayAntenna5, not deployable) beside the craft's own parts.
        var parts = new List<CraftAssemblyPart>(primary.AssemblyParts ?? Array.Empty<CraftAssemblyPart>())
        {
            new CraftAssemblyPart("relay-fixture-" + name, RelayAntennaPart, Pose.Identity, 0.0),
        };
        _session.World.AddVessel(new RailsVessel(bodyId, elements, _session.UniversalTime, name: name), primary.Inventory, primary.PartNames, null, parts);
    }

    private const string RelayAntennaPart = "RelayAntenna5";

    private void NetworkDrive(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 200:
            {
                if (!_session.TryPrimaryPhys(out var phys, out var body) || _session.GroundStations.Home is not { } home)
                {
                    Fail("the network phase needs a vessel under physics (-site orbit) and a home station");
                    _done = true;
                    _finish();
                    return;
                }
                var radius = body.EquatorialRadius ?? 600_000.0;
                var ut = _session.UniversalTime;
                var station = home.InertialPosition(body, ut);
                var phi = Math.Atan2(station.Y, station.X);
                // The fixture: three relay copies and the active craft behind the body from the station.
                AddRelayCopy("Relay B", body.Id, body.Mu, 4.0 * radius, phi + 60.0 * Math.PI / 180.0);
                AddRelayCopy("Relay C", body.Id, body.Mu, 1.8 * radius, phi + 20.0 * Math.PI / 180.0);
                AddRelayCopy("Relay D", body.Id, body.Mu, 5.5 * radius, phi - 80.0 * Math.PI / 180.0);
                SetCircular(body.Id, body.Mu, 1.7 * radius, phi + 160.0 * Math.PI / 180.0, DemoFreePlaySession.PrimaryVesselIndex, phys.Mass);
                var summary = _session.AntennaSummaryOf(DemoFreePlaySession.PrimaryVesselIndex);
                var best = summary.BestCombinedMetres;
                // Antennas scaled so the active craft (its own antennas) reaches a relay (the relay antenna) at 7 Mm (a link's range is the geometric mean of its two ends' powers), the DSN to
                // 4.5 Mm against a relay: figures made up for the picture, derived from the antennas.
                var relayPower = _session.AntennaSummaryOf(_session.World.Vessels.Count - 1).Relay.CombinedMetres;
                var multiplier = 7_000_000.0 * 7_000_000.0 / Math.Max(1.0, best * relayPower);
                var dsn = 4_500_000.0 * 4_500_000.0 / Math.Max(1.0, multiplier * relayPower);
                _session.GameMode = "Career"; // a career game, so the HUD carries its career bar at the top centre as it does in play
                var difficulty = DifficultyPresets.ForMode("Career");
                difficulty.CommNet.Enabled = true;
                difficulty.CommNet.RangeMultiplier = multiplier;
                difficulty.CommNet.ExtraGroundStations = false; // one station, so the geometry below decides the path
                _session.Difficulty = difficulty;
                var state = CareerState.ForNewGame("Career", difficulty);
                _session.Facilities = new FacilityLevels("Career", state, 3, FacilityPrices.None, null, null, NetworkFixtureTable(dsn));
                _session.UpgradeAllFacilities(); // the buildings at their top level: patched conics and nodes, so the map carries no upgrade notes
                _nwNote = $"FIXTURE: DSN power {AntennaUnits.Format(dsn)} and range x{multiplier:0.#####} are made up for this picture, not game values";
                ShowFixtureNote();
                _nw["fixture"] = new Dictionary<string, object?>
                {
                    ["label"] = "FIXTURE, not game values: the install records no DSN power",
                    ["dsnPowerMetres"] = Math.Round(dsn, 1), ["rangeMultiplier"] = multiplier, ["craftBestAntennaMetres"] = best,
                    ["relays"] = new[] { "Relay B 4.0 R +60 deg", "Relay C 1.8 R +20 deg", "Relay D 5.5 R -80 deg" }, ["activeCraft"] = "1.7 R, +160 deg from the home station (behind the body)",
                };
                _nextAt = t + 3.6;
                _step = 201;
                break;
            }
            case 202:
            {
                Key(Godot.Key.M);
                _nextAt = t + 0.6;
                _step = 203;
                break;
            }
            case 203:
            {
                ShowFixtureNote();
                _map.FocusBody(Home().Id); // the home body in the middle of the picture, clear of the navball
                _map.Camera.OrbitMetres = 7.5e6;
                _map.Camera.Pitch = 1.0;
                // Seen from over the home station's side of the body, so its dot is on the near side.
                if (_session.GroundStations.Home is { } station)
                {
                    var toStation = GodotFrames.Position(station.InertialPosition(Home(), _session.UniversalTime));
                    _map.Camera.Yaw = Math.Atan2(toStation.X, toStation.Z);
                }
                _map.NetworkModeChanged += _ => _nwModeChanges++;
                _nextAt = t + 0.6;
                _step = 204;
                break;
            }
            case 206:
            {
                ShowFixtureNote();
                _map.Overlays.Find(MapView.NetworkOverlayId)!.Toggle();
                _nextAt = t + 0.6;
                _step = 207;
                break;
            }
            case 208:
            {
                _map.Overlays.Find(MapView.NetworkOverlayId)!.Toggle(); // off
                _nextAt = t + 0.6;
                _step = 209;
                break;
            }
            case 210:
            {
                ShowFixtureNote();
                _map.Overlays.Find(MapView.NetworkOverlayId)!.Toggle(); // back to this vessel's links
                // The network goes away: a facility table with no DSN power row. Plan 691: dropping the facilities (null) falls back to the shipped table, which has had a DSN power
                // for every tracking station level since plan 444, so the craft would still be connected.
                // Plan 691: a crewed command module keeps full control without a signal (plan 444), and the Kerbal X is flown with a crew, so the probe case needs it uncrewed.
                _session.World.SetCrew(DemoFreePlaySession.PrimaryVesselIndex, null);
                var noDsn = new FacilityLimitsTable(Array.Empty<FacilityLimitRow>()); // no rows at all: no DSN power (Parse would lay the text over the default's wiki figures)
                _session.Facilities = new FacilityLevels("Career", CareerState.ForNewGame("Career", _session.Difficulty), 3, FacilityPrices.None, null, null, noDsn);
                _nextAt = t + 4.0;
                _step = 211;
                break;
            }
            case 213:
            {
                _nwNote = "FIXTURE removed: no DSN power is recorded, so no craft reaches a station";
                ShowFixtureNote();
                Key(Godot.Key.M);
                _nextAt = t + 0.5;
                _step = 214;
                break;
            }
        }
    }

    private string _nwNote = "";

    private void ShowFixtureNote()
    {
        // On the map itself while it is shown (a toast would sit on the network button), else as a toast on the flight view.
        _map.CaptionSuffix = _nwNote;
        if (!_map.Active)
            Hud?.Messages?.Show(_nwNote);
    }

    private void NetworkSample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        switch (_step)
        {
            case 201:
            {
                ReadNetworkHud(t);
                _nextAt = t + 0.3;
                _step = 202;
                break;
            }
            case 204:
            {
                // Plan 880: the default is the active link only, exactly the hops of the solver's path home and nothing else.
                if (_map.NetworkMode != NetworkOverlayMode.ActivePath)
                    Fail("the default mode is not the active link (" + _map.NetworkMode + ")");
                ReadNetworkMap("activeLink", expectBlocked: false);
                var hops = _session.CommNetConnectionOf(DemoFreePlaySession.PrimaryVesselIndex)?.Hops ?? 0;
                var drawn = _map.NetworkModel.Links;
                var pathLines = _map.Network.Segments.Count;
                ((Dictionary<string, object?>)_nw["activeLink"]!)["pathHops"] = hops;
                if (drawn.Count != hops || drawn.Any(l => !l.OnActivePath || l.Blocked) || pathLines > hops || _map.Network.Segments.Any(s => s.Dashed || !s.OnPath))
                    Fail($"the active link mode draws {drawn.Count} links ({pathLines} on screen) for a {hops}-hop path, or one off the path");
                _saveShot(System.IO.Path.Combine(_outDir, "network-map-active-link.png"));
                _map.Overlays.Find(MapView.NetworkOverlayId)!.Toggle(); // this vessel's links
                _nextAt = t + 0.6;
                _step = 205;
                break;
            }
            case 205:
            {
                if (_map.NetworkMode != NetworkOverlayMode.ActiveVessel)
                    Fail("the button did not move the mode to this vessel's links (" + _map.NetworkMode + ")");
                ReadNetworkMap("active", expectBlocked: true);
                _nwActiveSegments = _map.Network.Segments.Count;
                CheckLabels("network-map-active");
                _saveShot(System.IO.Path.Combine(_outDir, "network-map-active.png"));
                _nextAt = t + 0.2;
                _step = 206;
                break;
            }
            case 207:
            {
                if (_map.NetworkMode != NetworkOverlayMode.All)
                    Fail("the button did not move the mode to all links (" + _map.NetworkMode + ")");
                ReadNetworkMap("all", expectBlocked: true);
                _nwAllSegments = _map.Network.Segments.Count;
                if (_nwAllSegments <= _nwActiveSegments)
                    Fail($"all links draw {_nwAllSegments} lines, no more than this vessel's {_nwActiveSegments}");
                _saveShot(System.IO.Path.Combine(_outDir, "network-map-all.png"));
                _nextAt = t + 0.2;
                _step = 208;
                break;
            }
            case 209:
            {
                if (_map.NetworkMode != NetworkOverlayMode.Off)
                    Fail("the button did not turn the overlay off (" + _map.NetworkMode + ")");
                var dots = _map.Markers.Screen.Keys.Count(k => k.StartsWith("net-", StringComparison.Ordinal));
                if (_map.Network.Segments.Count != 0 || dots != 0)
                    Fail($"the overlay is off but draws {_map.Network.Segments.Count} lines and {dots} station dots");
                _nw["off"] = new Dictionary<string, object?> { ["lines"] = _map.Network.Segments.Count, ["stationDots"] = dots, ["button"] = _map.NetworkModeText };
                _nextAt = t + 0.2;
                _step = 210;
                break;
            }
            case 211:
            {
                if (_map.NetworkMode != NetworkOverlayMode.ActivePath)
                    Fail("the button did not come round to the active link (" + _map.NetworkMode + ")");
                if (_nwModeChanges != 4)
                    Fail("the button raised " + _nwModeChanges + " mode changes, expected 4");
                if (StoredNetworkMode?.Invoke() is { } stored && stored != _map.NetworkMode)
                    Fail("the mode was not stored as a setting (" + stored + ")");
                _nw["storedMode"] = StoredNetworkMode?.Invoke()?.ToString();
                ReadNoSignal(t);
                _nwNote = "FIXTURE removed: no DSN power is recorded, so no craft reaches a station";
                ShowFixtureNote();
                _nextAt = t + 0.3;
                _step = 212;
                break;
            }
            case 212:
            {
                CheckLabels("network-map-nosignal");
                _saveShot(System.IO.Path.Combine(_outDir, "network-map-nosignal.png"));
                _nextAt = t + 0.1;
                _step = 213;
                break;
            }
            case 214:
            {
                _saveShot(System.IO.Path.Combine(_outDir, "network-hud-nosignal.png"));
                _report["network"] = _nw;
                if (_map.Active)
                    Fail("the map is still shown after the second M");
                _done = true;
                _finish();
                break;
            }
        }
    }

    private void ReadNetworkHud(double t)
    {
        var state = _session.CommNetHud();
        var signal = Hud?.Signal;
        var section = new Dictionary<string, object?>
        {
            ["enabled"] = state.Enabled, ["connected"] = state.Connected, ["strength"] = Math.Round(state.Strength, 3), ["bars"] = state.Bars, ["barCount"] = state.BarCount,
            ["control"] = state.Control.ToString(), ["summary"] = state.Summary, ["path"] = state.PathText,
            ["indicatorShown"] = signal?.Shown, ["indicatorText"] = signal?.Text, ["indicatorLitBars"] = signal?.LitBars, ["tooltip"] = signal?.Tooltip,
        };
        _nw["hud"] = section;
        if (!state.Enabled || !state.Connected || state.Bars <= 0)
            Fail($"the active craft should be connected through a relay (enabled {state.Enabled}, connected {state.Connected}, bars {state.Bars}, {state.Summary})");
        if (state.PathText.Length == 0 || _session.CommNetConnectionOf(DemoFreePlaySession.PrimaryVesselIndex) is not { Hops: >= 2 })
            Fail("the path home should have at least two hops (through a relay): " + state.PathText);
        if (signal is null || !signal.Shown)
        {
            Fail("the signal indicator is not shown");
            return;
        }
        if (signal.LitBars != state.Bars)
            Fail($"the indicator lights {signal.LitBars} bars, the state says {state.Bars}");
        if (!signal.Text.EndsWith(" %", StringComparison.Ordinal))
            Fail("the indicator's line should be the strength in percent: " + signal.Text);
        CheckSignalRect(section, "connected");
        _saveShot(System.IO.Path.Combine(_outDir, "network-hud.png"));
    }

    /// <summary>The signal indicator overlaps no other HUD control and stays on screen, in this state (its text and width change with the state).</summary>
    private void CheckSignalRect(Dictionary<string, object?> section, string state)
    {
        var signal = Hud?.Signal;
        if (signal is null || !signal.Shown)
            return;
        var rect = signal.PillRect;
        section["indicatorRect"] = $"[{rect.Position.X:F0},{rect.Position.Y:F0} {rect.Size.X:F0}x{rect.Size.Y:F0}]";
        var others = new List<(string Name, Control? Control)>
        {
            ("rail", Hud!.Rail), ("status", Hud.Readouts?.StatusPanel), ("altitude", Hud.Readouts?.AltitudePanel), ("data", Hud.Readouts?.DataPanel), ("heat", Hud.Heat), ("stack", Hud.Stack), ("career", Hud.Career),
        };
        var overlaps = new List<string>();
        foreach (var (name, control) in others)
        {
            if (control is null || !control.Visible)
                continue;
            var other = control.GetGlobalRect();
            if (other.Size.X > 0 && other.Size.Y > 0 && rect.Intersects(other))
                overlaps.Add(name);
        }
        section["overlaps"] = overlaps;
        if (overlaps.Count > 0)
            Fail($"the signal indicator ({state}) overlaps " + string.Join(", ", overlaps));
        if (rect.Position.X < 0 || rect.End.X > Hud!.GetViewport().GetVisibleRect().Size.X)
            Fail($"the signal indicator ({state}) is off screen: " + section["indicatorRect"]);
    }

    private void ReadNetworkMap(string mode, bool expectBlocked)
    {
        var model = _map.NetworkModel;
        var segments = _map.Network.Segments;
        var path = segments.Count(s => s.OnPath);
        var dashed = segments.Count(s => s.Dashed);
        var bands = segments.Where(s => !s.Dashed).Select(s => s.Colour).Distinct().Count();
        var stationDots = _map.Markers.Screen.Keys.Count(k => k.StartsWith("net-", StringComparison.Ordinal));
        _nw[mode] = new Dictionary<string, object?>
        {
            ["modelLinks"] = model.Links.Count, ["blockedPairs"] = model.Links.Count(l => l.Blocked), ["lines"] = segments.Count, ["pathLines"] = path, ["dashedLines"] = dashed,
            ["colours"] = bands, ["stationDots"] = stationDots, ["summary"] = _map.NetworkSummary, ["button"] = _map.NetworkModeText, ["buttonVisible"] = _map.NetworkAvailable,
        };
        if (segments.Count == 0)
            Fail($"{mode}: the map draws no link line");
        if (path == 0)
            Fail($"{mode}: no line is on the active vessel's path home");
        if (expectBlocked && dashed == 0)
            Fail($"{mode}: the blocked direct link is not drawn dashed");
        if (!_map.NetworkSummary.Contains("path via", StringComparison.Ordinal) && !_map.NetworkSummary.Contains("direct to", StringComparison.Ordinal))
            Fail($"{mode}: the caption has no path summary ({_map.NetworkSummary})");
        if (_map.Overlays.Find(MapView.NetworkOverlayId) is not { } netRow || !netRow.Available())
            Fail($"{mode}: the network is not listed in the Overlays tool");
        if (_map.NetworkInfoText != _map.NetworkSummary)
            Fail($"{mode}: the pill beside the button says '{_map.NetworkInfoText}', not the summary '{_map.NetworkSummary}'");
        if (stationDots == 0)
            Fail($"{mode}: no ground station dot is shown on the near side of the home body");
        // The button and the signal pill overlap no HUD control and stay on screen.
        var screen = Hud?.GetViewport().GetVisibleRect() ?? new Rect2(0, 0, 1280, 720);
        var mine = new[] { ("info", _map.NetworkInfoRect) };
        var hudControls = new List<(string Name, Rect2 Rect)>();
        if (Hud is { } hud)
        {
            void Add(string name, Control? c)
            {
                if (c is { Visible: true } && c.GetGlobalRect() is { Size.X: > 0, Size.Y: > 0 } r)
                    hudControls.Add((name, r));
            }
            Add("rail", hud.Rail);
            Add("status", hud.Readouts?.StatusPanel);
            Add("altitude", hud.Readouts?.AltitudePanel);
            Add("data", hud.Readouts?.DataPanel);
            Add("heat", hud.Heat);
            Add("stack", hud.Stack);
            Add("career", hud.Career);
            Add("navball", hud.Navball);
            if (hud.Signal is { Shown: true } sig)
                hudControls.Add(("signal", sig.PillRect));
        }
        var clashes = new List<string>();
        foreach (var (name, rect) in mine)
        {
            if (rect.Size.X <= 0)
                continue;
            if (rect.Position.X < 0 || rect.Position.Y < 0 || rect.End.X > screen.Size.X || rect.End.Y > screen.Size.Y)
                clashes.Add(name + " off screen");
            foreach (var (other, otherRect) in hudControls)
            {
                if (rect.Intersects(otherRect))
                    clashes.Add(name + " / " + other);
            }
        }
        ((Dictionary<string, object?>)_nw[mode]!)["overlaps"] = clashes;
        if (clashes.Count > 0)
            Fail($"{mode}: the network button or pill clashes with the HUD: " + string.Join(", ", clashes));
    }

    private void ReadNoSignal(double t)
    {
        var state = _session.CommNetHud();
        var texts = InstallRoot is null ? null : CommNetTexts.Load(InstallRoot);
        var signal = Hud?.Signal;
        var toStation = _map.NetworkModel.Links.Count(l => l.A.StartsWith("station-", StringComparison.Ordinal) || l.B.StartsWith("station-", StringComparison.Ordinal));
        var section = new Dictionary<string, object?>
        {
            ["connected"] = state.Connected, ["bars"] = state.Bars, ["control"] = state.Control.ToString(), ["summary"] = state.Summary, ["indicatorText"] = signal?.Text,
            ["linksToStations"] = toStation, ["stackAlpha"] = Hud?.Stack?.Modulate.A, ["lines"] = _map.Network.Segments.Count,
        };
        _nw["noSignal"] = section;
        CheckSignalRect(section, "no signal");
        if (state.Connected || state.Bars != 0)
            Fail("without a DSN power the craft should have no connection");
        if (state.Control != ControlState.Partial)
            Fail("an uncrewed craft without a connection and without the require-signal option should have partial control, not " + state.Control);
        if (texts is not null && signal is not null && signal.Text != texts.Get(CommNetTexts.PartialControlKey))
            Fail($"the indicator should say the install's partial control text, not '{signal.Text}'");
        if (toStation != 0)
            Fail("no link may reach a station when no DSN power is recorded");
        if (Hud?.Stack is { } stack && stack.Modulate.A >= 0.99f)
            Fail("the stage stack is not dimmed while the vessel has partial control");
        if (_session.ManeuverFacilityRefusal() is not null && state.Control != ControlState.None)
            _nw["noteNodeRefusal"] = _session.ManeuverFacilityRefusal();
    }
}
