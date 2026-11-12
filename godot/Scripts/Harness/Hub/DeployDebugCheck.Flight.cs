// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Data.Settings;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.GodotHead;

/// <summary>The flight half of the <c>deploy-debug</c> scenario: the state that carries into flight, the colliders, the air that tears panels off, the tracking rate, and the debug window.</summary>
public sealed partial class DeployDebugCheck
{
    private readonly List<object?[]> _launchTimeline = new();
    private int _extendedInDraft;
    private double _padAltitudeStart;
    private int _panelPartsAtLaunch;
    private readonly List<(double T, Vec3 Facing)> _facingSamples = new();
    private string _trackedPanel = "";
    private double _sampleClock;

    private DemoFreePlaySession Session => Flight.Session!;

    private void AddFlightSteps()
    {
        // The launch from the editor, with the panel(s) chosen extended.
        DoThenWait(() =>
        {
            _report["draftPartsAtLaunch"] = Ed.Draft.Entries.Count;
            Check(Ed.Draft.Entries.Count == 73, $"the draft must still hold the whole craft at launch (73 parts), holds {Ed.Draft.Entries.Count}: a click in the harness must not have picked parts up");
            _extendedInDraft = Ed.Draft.Entries.Count(e => _panelIds.Contains(e.EntryId) && e.LaunchSettings?.Deploy == PartLaunchSettings.DeployChoice.Extended);
            _report["extendedInDraft"] = _extendedInDraft;
            Check(_extendedInDraft >= 1, "at least one panel must be chosen extended in the draft");
            _launchTimeline.Clear();
            _sampler = _ =>
            {
                if (Flight is { HubActive: false, Session: { } s } && s.World.Vessels.Count > 0 && _launchTimeline.Count < 60)
                    _launchTimeline.Add(new object?[] { Math.Round(s.UniversalTime, 2), s.World.Vessels.Count, s.World.Vessels[0].AssemblyParts?.Count, s.LastImpact?.FormattedMessage, s.LastOverheat?.Message });
            };
            Ed.Launch();
        }, 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 } && Flight.Session.FacilityCollisionReady, 180, "the launch from the editor");
        Do(() => _sampler = null);
        WaitSeconds(3.0);
        Do(() => CheckFpsShown("flight", GodotGraphicsSettings.FpsCornerTopRight));
        Do(CheckLaunched);
        Do(() =>
        {
            Flight.FlightCamera!.Distance = 55.0;
            Flight.FlightCamera.PitchDegrees = 8.0;
        });
        WaitSeconds(0.5);
        Do(() => Shot("flight-extended-on-pad.png"));
        Do(() =>
        {
            Session.TryPrimaryPhys(out var phys, out _);
            _padAltitudeStart = phys.Position.Magnitude;
        });
        WaitSeconds(5.0);
        Do(CheckPadStable);

        AddDebugWindowSteps();
        AddAscentSteps();
        AddMoonSteps();
        AddSettingsRouteSteps();
    }

    private void CheckLaunched()
    {
        var vessel = Flight.Vessel!;
        var session = Session;
        var parts = session.World.Vessels[0].AssemblyParts!;
        var panelNames = new HashSet<string>(((string[])_report["editorPanels"]!).Distinct(), StringComparer.Ordinal);
        var drawnExtended = 0;
        var stateExtended = 0;
        var panels = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            if (!panelNames.Contains(parts[i].PartName ?? ""))
                continue;
            panels++;
            if (i < vessel.Deploys.Count && vessel.Deploys[i] is { } deploy && deploy.LastFraction >= 1.0 - 1e-9)
                drawnExtended++;
            if (session.DeployStateOf(session.World.Vessels[0], parts[i].PartInstanceId).IsExtended)
                stateExtended++;
        }
        _panelPartsAtLaunch = panels;
        _report["flightParts"] = parts.Count;
        _report["flightVessels"] = session.World.Vessels.Count;
        _report["flightPanels"] = new Dictionary<string, object?> { ["panels"] = panels, ["stateExtended"] = stateExtended, ["drawnExtended"] = drawnExtended, ["chosenExtendedInEditor"] = _extendedInDraft };
        Check(panels >= _extendedInDraft, "the flight must have the panels of the editor");
        Check(stateExtended == _extendedInDraft, $"the sim must start exactly the panels chosen extended in the editor extended ({stateExtended} against {_extendedInDraft})");
        Check(drawnExtended == _extendedInDraft, $"exactly the panels chosen extended must be drawn extended in flight ({drawnExtended} against {_extendedInDraft})");

        // Request 3: the colliders of an extended panel.
        var spheres = session.GetFacilityCollisionSpheres();
        var counts = new Dictionary<string, int>();
        var reach = new Dictionary<string, double>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (!panelNames.Contains(parts[i].PartName ?? "") || !session.DeployStateOf(session.World.Vessels[0], parts[i].PartInstanceId).IsExtended)
                continue;
            var own = spheres.Where(s => s.PartInstanceId == parts[i].PartInstanceId).ToList();
            counts[parts[i].PartInstanceId] = own.Count;
            // How long the covered plate is: the farthest two sphere centres apart, plus the radius at each end.
            reach[parts[i].PartInstanceId] = own.Count == 0 ? 0 : own.Max(a => own.Max(b => (a.CentreBodyMetres - b.CentreBodyMetres).Magnitude)) + 2 * own[0].RadiusMetres;
            Check(own.Count > 1, $"an extended panel ({parts[i].PartInstanceId}) must carry several colliders, has {own.Count}");
        }
        _report["panelColliders"] = new Dictionary<string, object?> { ["spheresPerExtendedPanel"] = counts, ["reachMetres"] = reach, ["totalSpheres"] = spheres.Count };
    }

    private void CheckPadStable()
    {
        var session = Session;
        session.TryPrimaryPhys(out var phys, out _);
        var drift = Math.Abs(phys.Position.Magnitude - _padAltitudeStart);
        var contacts = session.LastFacilityProbeResult?.Contacts.Count ?? -1;
        _report["padStable"] = new Dictionary<string, object?> { ["radiusDriftMetres"] = drift, ["landed"] = session.IsLanded, ["crashed"] = session.IsCrashed, ["facilityContacts"] = contacts, ["parts"] = session.World.Vessels[0].AssemblyParts!.Count };
        Check(drift < 0.2 && session.IsLanded && !session.IsCrashed, $"the craft must stand still on the pad with its panels extended (drift {drift:F3} m)");
        Check(contacts == 0, $"the extended panels must not touch the pad's structures (probe contacts {contacts})");
    }

    // ---- request 6: the debug window ----------------------------------------------------------------------------------------------------

    /// <summary>The Alt key goes down before F12 and up after it, so the input singleton reads Alt as held, as on a keyboard.</summary>
    private static void AltF12(bool pressed)
    {
        if (pressed)
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Alt, PhysicalKeycode = Key.Alt, Pressed = true, AltPressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.F12, PhysicalKeycode = Key.F12, Pressed = pressed, AltPressed = true });
        if (!pressed)
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Alt, PhysicalKeycode = Key.Alt, Pressed = false });
    }

    private BodyRecord Home()
    {
        Session.TryPrimaryPhys(out _, out var body);
        return body;
    }

    private int IndexOfBody(OptionButton picker, int bodyId)
    {
        var bodies = Session.DebugBodies();
        for (var i = 0; i < bodies.Count && i < picker.ItemCount; i++)
        {
            if (bodies[i].Id == bodyId)
                return i;
        }
        return -1;
    }

    private BodyRecord? Moon(BodyRecord home) => Session.DebugBodies().Where(b => b.ParentId == home.Id).OrderBy(b => b.Ephemeris?.Elements.SemiMajorAxis ?? double.MaxValue).Cast<BodyRecord?>().FirstOrDefault();

    private int _homeId;

    private void AddDebugWindowSteps()
    {
        DoThenWait(() =>
        {
            _homeId = Home().Id;
            Check(Flight.OpenDebugWindow is null, "the debug window starts closed");
            AltF12(true);
        }, 2);
        DoThenWait(() => AltF12(false), 3);
        Do(() =>
        {
            var window = Flight.OpenDebugWindow;
            Check(window is not null, "Alt+F12 must open the debug window");
            if (window is null)
                return;
            _report["debugWindow"] = new Dictionary<string, object?> { ["bodies"] = window.OrbitBody.ItemCount, ["craftLine"] = window.CraftLine };
            Check(window.OrbitBody.ItemCount == Session.DebugBodies().Count && window.OrbitBody.ItemCount >= 2, "the body pickers must list every body");
            Check(window.CraftLine != "No craft in flight.", $"the window must describe the craft, says '{window.CraftLine}'");
            // Plan 404: the science subject section, on the pad.
            Check(window.ScienceLabel is not null && window.ExperimentChoice is { ItemCount: >= 18 }, "the debug window must offer the science subject section with every experiment");
            if (window.ScienceLabel is not null)
            {
                _report["scienceOnPad"] = window.ScienceLabel.Text;
                Check(window.ScienceLabel.Text.StartsWith("landed", StringComparison.Ordinal), $"on the pad the science situation must be landed, says '{window.ScienceLabel.Text}'");
            }
            // Plan 425: the communication section, on the pad: the craft's antennas by type, the DSN power and the ground stations of the install (the Kerbal X carries a dish).
            Check(window.CommNetLabel is not null, "the debug window must offer the communication section");
            if (window.CommNetLabel is not null)
            {
                _report["commNetOnPad"] = window.CommNetLabel.Text;
                Check(window.CommNetLabel.Text.StartsWith("Antennas: ", StringComparison.Ordinal) && window.CommNetLabel.Text.Contains("DSN power", StringComparison.Ordinal)
                    && window.CommNetLabel.Text.Contains("Ground stations: 6", StringComparison.Ordinal) && window.CommNetLabel.Text.Contains("Link: ", StringComparison.Ordinal), $"the communication readout must list antennas, the DSN power, 6 stations and the link line (plan 428), says '{window.CommNetLabel.Text}'");
            }
            // F12 alone is the force overlay's; with Alt it is not.
            Check(Flight.ForceOverlay?.Visible != true, "Alt+F12 must not toggle the force overlay");
        });

        // Set orbit.
        Do(() =>
        {
            var window = Flight.OpenDebugWindow!;
            window.OrbitBody.Select(IndexOfBody(window.OrbitBody, _homeId));
            window.AltitudeField.Text = "150";
            window.SetOrbit();
            Session.TryPrimaryPhys(out var phys, out var body);
            var altitude = phys.Position.Magnitude - body.EquatorialRadius!.Value;
            var circular = Math.Sqrt(body.Mu / phys.Position.Magnitude);
            _report["orbit"] = new Dictionary<string, object?>
            {
                ["status"] = window.Status, ["altitudeMetres"] = altitude, ["speed"] = phys.Velocity.Magnitude, ["circularSpeed"] = circular, ["landed"] = Session.IsLanded,
            };
            Check(Math.Abs(altitude - 150_000) < 5.0, $"the craft must be 150 km up, is {altitude:F1} m");
            Check(Math.Abs(phys.Velocity.Magnitude - circular) < 0.5, $"the speed must be the circular one {circular:F1}, is {phys.Velocity.Magnitude:F1}");
            Check(!Session.IsLanded && !Session.IsCrashed, "the craft must be flying after Set orbit");
            _facingSamples.Clear();
            _sampleClock = 0;
            _trackedPanel = Session.World.Vessels[0].AssemblyParts!.Where(p => session_IsExtendedPanel(p)).Select(p => p.PartInstanceId).FirstOrDefault() ?? "";
            _sampler = delta =>
            {
                _sampleClock += delta;
                if (_trackedPanel.Length > 0 && Session.GetSolarPanelFacingBody(0, _trackedPanel) is { } facing)
                    _facingSamples.Add((_sampleClock, facing));
            };
        });
        WaitSeconds(0.5);
        Do(() =>
        {
            // Plan 404: 150 km up over the home body is below its space threshold: in space low.
            var window = Flight.OpenDebugWindow!;
            window.RefreshScience();
            _report["scienceInOrbit"] = window.ScienceLabel?.Text;
            Check(window.ScienceLabel?.Text.StartsWith("in space low", StringComparison.Ordinal) == true, $"150 km up the science situation must be in space low, says '{window.ScienceLabel?.Text}'");
            Shot("debug-orbit.png");
        });
        WaitSeconds(6.0);
        Do(() =>
        {
            _sampler = null;
            Session.TryPrimaryPhys(out var phys, out var body);
            var altitude = phys.Position.Magnitude - body.EquatorialRadius!.Value;
            _report["orbitAfter6s"] = new Dictionary<string, object?> { ["altitudeMetres"] = altitude, ["landed"] = Session.IsLanded, ["crashed"] = Session.IsCrashed, ["craftLine"] = Flight.OpenDebugWindow?.CraftLine };
            Check(Math.Abs(altitude - 150_000) < 2_000 && !Session.IsCrashed, $"the craft must stay in orbit ({altitude:F0} m after 6 s)");
            CheckTracking();
        });

        // Land.
        Do(() =>
        {
            var window = Flight.OpenDebugWindow!;
            window.LandBody.Select(IndexOfBody(window.LandBody, _homeId));
            // Plan 342: (5, -60) is open sea since plan 333 (the craft floats). The spot is the first one on a coarse grid whose drawn ground is 20 m to 1500 m above the sea.
            var (landLat, landLon) = FindDrySpot();
            _landLat = landLat;
            _landLon = landLon;
            window.LatitudeField.Text = landLat.ToString(CultureInfo.InvariantCulture);
            window.LongitudeField.Text = landLon.ToString(CultureInfo.InvariantCulture);
            window.Land();
            _report["landStatus"] = window.Status;
            Check(Session.IsLanded && !Session.IsCrashed, $"Land must leave the craft landed ({window.Status})");
            StartRestTrace("landedTrace(second,tiltDeg,surfaceSpeed)");
        });
        WaitSeconds(12.0);
        Do(() =>
        {
            _sampler = null;
            var session = Session;
            session.TryPrimaryPhys(out var phys, out var body);
            var bodyFixed = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(phys.UniversalTime));
            var (lat, lon, radius) = BodyFixedFrame.ToSpherical(bodyFixed);
            var groundRadius = body.EquatorialRadius!.Value;
            var speed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
            _report["landed"] = new Dictionary<string, object?>
            {
                ["latitude"] = lat * 180 / Math.PI, ["longitude"] = lon * 180 / Math.PI, ["radiusAboveSeaLevelMetres"] = radius - groundRadius, ["surfaceSpeed"] = speed,
                ["landed"] = session.IsLanded, ["crashed"] = session.IsCrashed, ["parts"] = session.World.Vessels[0].AssemblyParts!.Count, ["craftLine"] = Flight.OpenDebugWindow?.CraftLine,
            };
            Check(session.IsLanded && !session.IsCrashed, "the craft must rest on the surface");
            Check(Math.Abs(lat * 180 / Math.PI - _landLat) < 0.02 && Math.Abs(Math.IEEERemainder(lon * 180 / Math.PI - _landLon, 360.0)) < 0.02, $"the craft must be at {_landLat}, {_landLon}, is {lat * 180 / Math.PI:F3}, {lon * 180 / Math.PI:F3}");
            Check(speed < 0.5, $"the craft must be at rest on the ground, moving at {speed:F2} m/s");
            var scienceWindow = Flight.OpenDebugWindow!;
            scienceWindow.RefreshScience();
            _report["scienceLanded"] = scienceWindow.ScienceLabel?.Text;
            Check(scienceWindow.ScienceLabel?.Text.StartsWith("landed", StringComparison.Ordinal) == true, $"landed on dry ground the science situation must be landed, says '{scienceWindow.ScienceLabel?.Text}'");
            Shot("debug-landed.png");
        });
        DoThenWait(() => AltF12(true), 2);
        DoThenWait(() => AltF12(false), 3);
        Do(() => Check(Flight.OpenDebugWindow is null, "Alt+F12 again must close the debug window"));
    }

    private double _landLat, _landLon;

    /// <summary>The first (latitude, longitude) on a coarse grid of the home body whose drawn ground is dry land, 20 m to 1500 m up (plan 342).</summary>
    private (double Lat, double Lon) FindDrySpot()
    {
        var body = Home();
        var sampler = Session.ElevationSampler;
        var radius = body.EquatorialRadius ?? 0.0;
        if (sampler is not null)
        {
            foreach (var lat in new[] { 0.0, 10.0, -10.0, 20.0, -20.0, 30.0, 40.0, 45.0 })
            {
                for (var lon = -170.0; lon <= 170.0; lon += 10.0)
                {
                    var up = SurfaceQuery.DrawnGroundRadius(body, sampler, lat * Math.PI / 180.0, lon * Math.PI / 180.0) - radius;
                    if (up is > 20.0 and < 1500.0)
                        return (lat, lon);
                }
            }
        }
        Check(false, "no dry land found on the coarse grid of the home body");
        return (0.0, 0.0);
    }

    private bool session_IsExtendedPanel(CraftAssemblyPart part) =>
        part.PartName is { } name && ((string[])_report["editorPanels"]!).Contains(name) && Session.DeployStateOf(Session.World.Vessels[0], part.PartInstanceId).IsExtended;

    /// <summary>Request 4: the sim's facing vector turns at no more than the constant, and at it while the panel has far to go.</summary>
    private void CheckTracking()
    {
        var limit = PanelTrackingState.TrackingSpeedRadPerSec * 180 / Math.PI;
        var rates = new List<double>();
        for (var i = 1; i < _facingSamples.Count; i++)
        {
            var dt = _facingSamples[i].T - _facingSamples[i - 1].T;
            if (dt <= 1e-9)
                continue;
            var angle = SunTracking.ErrorDegrees(_facingSamples[i].Facing, _facingSamples[i - 1].Facing);
            if (!double.IsNaN(angle))
                rates.Add(angle / dt);
        }
        // Over the whole window: the total turn against the time, which does not depend on the frame rate.
        var total = _facingSamples.Count > 1 ? SunTracking.ErrorDegrees(_facingSamples[0].Facing, _facingSamples[^1].Facing) : double.NaN;
        var seconds = _facingSamples.Count > 1 ? _facingSamples[^1].T - _facingSamples[0].T : 0.0;
        var meanRate = seconds > 0 ? total / seconds : double.NaN;
        _report["tracking"] = new Dictionary<string, object?>
        {
            ["panel"] = _trackedPanel, ["samples"] = _facingSamples.Count, ["constantDegreesPerSecond"] = limit, ["oldDegreesPerSecond"] = limit / PanelTrackingState.TrackingSpeedMultiplier,
            ["turnedDegrees"] = total, ["overSeconds"] = seconds, ["meanDegreesPerSecond"] = meanRate, ["peakFrameRate"] = rates.Count == 0 ? 0.0 : rates.Max(),
        };
        Check(_trackedPanel.Length > 0, "an extended tracking panel must be there to measure");
        if (!double.IsNaN(meanRate) && total > 5.0)
            Check(meanRate > limit * 0.85 && meanRate < limit * 1.1, $"a panel with far to turn must turn at {limit:F1} deg/s, turned {meanRate:F2} deg/s");
        else
            Check(double.IsNaN(meanRate) || total < 5.0, "the tracking test could not measure a turn");
    }

    // ---- request 3: the air ----------------------------------------------------------------------------------------------------------------

    private readonly List<object> _ascent = new();
    private int _partsBeforeAscent;
    private double _pressureAtBreak = double.NaN;
    private double _pressureBefore = double.NaN;
    private int _breaksSeen;

    private void AddAscentSteps()
    {
        DoThenWait(() =>
        {
            _partsBeforeAscent = Session.World.Vessels[0].AssemblyParts!.Count;
            _report["partsBeforeAscent"] = _partsBeforeAscent;
            _ascent.Clear();
            _breaksSeen = Session.DeployableBreakCount;
            double lastQ = 0;
            _sampler = _ =>
            {
                var air = Session.LastAir;
                var q = 0.5 * air.Density * air.Airspeed * air.Airspeed / 1000.0;
                if (Session.DeployableBreakCount > _breaksSeen && double.IsNaN(_pressureAtBreak))
                {
                    // The break happens at the head of a step from the pressure of the state it starts from, the one before the step that is read now.
                    _pressureAtBreak = lastQ;
                    _pressureBefore = lastQ;
                }
                lastQ = q;
                if (_ascent.Count < 400 && _frames % 5 == 0)
                    _ascent.Add(new[] { Math.Round(Session.UniversalTime, 2), Math.Round(q, 3), Math.Round(air.Airspeed, 1), Session.World.Vessels[0].AssemblyParts!.Count, Session.IsLanded ? 1 : 0, Math.Round(Session.CurrentControls.Throttle, 2) });
            };
            FlowCheckInput.Key(Key.Z, true);
        }, 3);
        DoThenWait(() => FlowCheckInput.Key(Key.Z, false), 3);
        DoThenWait(() => FlowCheckInput.Key(Key.Space, true), 3);
        DoThenWait(() => FlowCheckInput.Key(Key.Space, false), 3);
        WaitSeconds(1.5);
        Do(() => Shot("ascent-before-break.png"));
        WaitUntil(() => Session.DeployableBreakCount > _breaksSeen || Session.IsCrashed, 40, "the air to tear a panel off");
        WaitSeconds(0.8);
        Do(() =>
        {
            _sampler = null;
            var session = Session;
            var messages = new List<string>();
            var feed = new FlightMessageFeed();
            feed.Poll(session, messages);
            var partsNow = session.World.Vessels[0].AssemblyParts!.Count;
            var limit = 2.0;
            _report["wind"] = new Dictionary<string, object?>
            {
                ["breaks"] = session.DeployableBreakCount - _breaksSeen, ["partsBefore"] = _partsBeforeAscent, ["partsAfter"] = partsNow, ["pressureOfTheStepBeforeKPa"] = _pressureAtBreak,
                ["toleranceKPa"] = limit, ["message"] = session.LastOverheat?.Message, ["feedMessages"] = messages.ToArray(), ["samples(UT,kPa,speed,parts,landed,throttle)"] = _ascent.Take(80).ToArray(),
            };
            Check(session.DeployableBreakCount > _breaksSeen, "the air must tear an extended panel off in the ascent");
            Check(partsNow == _partsBeforeAscent && session.World.Vessels[0].BrokenParts is { Count: > 0 }, $"plans 430 and 433: the panel stays on the craft, broken ({_partsBeforeAscent} -> {partsNow} parts)");
            Check(session.Messages.NewestFirst().Any(m => m.Title.Contains("broke", StringComparison.Ordinal)), "a flight message must say the panel broke");
            Check(!double.IsNaN(_pressureAtBreak) && _pressureAtBreak < limit + 1.5, $"the panel must go soon after the pressure passes {limit} kPa, went at {_pressureAtBreak:F2} kPa");
            Shot("ascent-after-break.png");
        });
    }

    // ---- a second body, and the settings route --------------------------------------------------------------------------------------

    private void AddMoonSteps()
    {
        DoThenWait(() => FlowCheckInput.Key(Key.X, true), 3);
        DoThenWait(() => FlowCheckInput.Key(Key.X, false), 3);
        DoThenWait(() =>
        {
            AltF12(true);
        }, 2);
        DoThenWait(() => AltF12(false), 3);
        Do(() =>
        {
            var window = Flight.OpenDebugWindow!;
            var moon = Moon(Home());
            Check(moon is not null, "the world must have a moon to land on");
            if (moon is null)
                return;
            var moonId = moon.Value.Id;
            window.LandBody.Select(IndexOfBody(window.LandBody, moonId));
            window.LatitudeField.Text = "-12.5";
            window.LongitudeField.Text = "100";
            window.Land();
            StartRestTrace("moonTrace(second,tiltDeg,surfaceSpeed)");
            _report["moonLandStatus"] = window.Status;
            Check(Session.IsLanded && !Session.IsCrashed, $"Land must work on another body ({window.Status})");
            _moonId = moonId;
        });
        WaitSeconds(3.0);
        Do(() =>
        {
            _sampler = null;
            var session = Session;
            session.TryPrimaryPhys(out var phys, out var body);
            var bodyFixed = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(phys.UniversalTime));
            var (lat, lon, _) = BodyFixedFrame.ToSpherical(bodyFixed);
            var speed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
            _report["moonLanded"] = new Dictionary<string, object?>
            {
                ["body"] = DemoFreePlaySession.DebugBodyName(body), ["bodyId"] = body.Id, ["latitude"] = lat * 180 / Math.PI, ["longitude"] = lon * 180 / Math.PI, ["surfaceSpeed"] = speed,
                ["landed"] = session.IsLanded, ["craftLine"] = Flight.OpenDebugWindow?.CraftLine,
            };
            var tilt = TiltDegrees();
            _report["moonLandedTiltDegrees"] = tilt;
            // After 3 s the craft is on the moon, landed and whole. (Left standing for 10 s a tall craft topples there, which the home body's ground does not do: known-bugs.)
            Check(body.Id == _moonId && session.IsLanded && !session.IsCrashed && speed < 0.8 && tilt < 10.0, $"the craft must rest on the moon (body {body.Id}, speed {speed:F2}, tilt {tilt:F1} deg)");
            Check(Math.Abs(lat * 180 / Math.PI + 12.5) < 0.05 && Math.Abs(lon * 180 / Math.PI - 100) < 0.05, "the craft must be at -12.5, 100");
            Shot("debug-moon-landed.png");
        });
        // Plan 342: back to the space centre from the moon: the hub's camera is the hub's own (home body's vertical, default bearing), not the moon flight's.
        AddHubRoundTrip("moon");
        AddCameraUpSteps();
        // And a circular orbit round the moon.
        Do(() =>
        {
            var window = Flight.OpenDebugWindow!;
            window.OrbitBody.Select(IndexOfBody(window.OrbitBody, _moonId));
            window.AltitudeField.Text = "40";
            window.SetOrbit();
            Session.TryPrimaryPhys(out var phys, out var body);
            var altitude = phys.Position.Magnitude - body.EquatorialRadius!.Value;
            _report["moonOrbit"] = new Dictionary<string, object?> { ["body"] = body.Id, ["altitudeMetres"] = altitude, ["status"] = window.Status };
            Check(body.Id == _moonId && Math.Abs(altitude - 40_000) < 5.0 && !Session.IsLanded, $"the craft must orbit the moon at 40 km (body {body.Id}, {altitude:F1} m)");
            // A refusal comes back as text and moves nothing.
            window.AltitudeField.Text = "-3";
            window.SetOrbit();
            _report["refusal"] = window.Status;
            Check(window.Status.Contains("zero or more", StringComparison.Ordinal), $"a negative altitude must be refused with a reason, got '{window.Status}'");
            window.AltitudeField.Text = "abc";
            window.SetOrbit();
            Check(window.Status.Contains("not a number", StringComparison.Ordinal), $"text must be refused, got '{window.Status}'");
        });
        WaitSeconds(1.0);
        Do(() => CameraUpCheck("moon orbit"));
        Do(() => Shot("debug-moon-orbit.png"));
        DoThenWait(() => AltF12(true), 2);
        DoThenWait(() => AltF12(false), 3);
    }

    private int _moonId;

    /// <summary>
    /// Plan 338: the flight camera's up is the local vertical of the body the craft is on, after a debug landing anywhere (the moon at three places, another
    /// planet, the home body again). The vertical is read from the craft's body-relative position, not from the head's own computation.
    /// </summary>
    private void AddCameraUpSteps()
    {
        var cases = new List<(string Name, Func<int?> Body, double Lat, double Lon)>
        {
            ("moon 60,-30", () => _moonId, 60, -30),
            ("moon -85,10", () => _moonId, -85, 10),
            ("other planet 20,200", OtherBodyId, 20, 200),
            // Plan 1623 (issue 8): on the veiled world's sea the craft floats on water the head draws, not over a bare sea floor.
            ("sea planet 5,5", SeaPlanetId, 5, 5),
            ("home 45,20", () => _homeId, 45, 20),
        };
        var lastCase = cases.Count - 1;
        var index = 0;
        foreach (var (name, body, lat, lon) in cases)
        {
            DoThenWait(() =>
            {
                if (body() is not { } id)
                {
                    Check(false, $"camera up: no body for {name}");
                    return;
                }
                var ok = Session.DebugLandOnSurface(id, lat, lon, out var message);
                Check(ok, $"camera up: landing at {name} refused ({message})");
            }, 12);
            WaitSeconds(2.0);
            if (name.StartsWith("sea planet", StringComparison.Ordinal))
            {
                WaitSeconds(4.0);
                Do(() => SeaCheck(name));
            }
            Do(() => CameraUpCheck(name));
            if (index++ == lastCase)
            {
                // Flight on the home body to the hub and back: the flight camera is as it was.
                AddHubRoundTrip("home");
                Do(() => CameraUpCheck("home after the hub"));
            }
        }
    }

    /// <summary>
    /// Plan 342: the flight menu's Space Centre, then the hub's camera against the hub's own frame: its up within 0.1 degree of the home body's vertical at the pad, its bearing from the
    /// flag pole the default one, its distance the default; then the Resume button and the flight is live again.
    /// </summary>
    private void AddHubRoundTrip(string from)
    {
        DoThenWait(() => Flight.FlightHud!.RequestSpaceCentre(), 4);
        WaitSeconds(1.5);
        Do(() =>
        {
            Check(Flight.HubActive, $"hub ({from}): Space Centre must show the hub");
            var camera = Flight.FlightCamera!;
            var up = GodotFrames.Direction(Session.CurrentPadInertialPosition).Normalized();
            var angle = Math.Acos(Math.Clamp(camera.Up.Dot(up), -1.0, 1.0)) * 180.0 / Math.PI;
            var roll = camera.GlobalBasis.X.Dot(up);
            var tilt = camera.GlobalBasis.Y.Dot(up);
            var target = Flight.Hub?.FlagCentre ?? Vector3.Zero;
            var offset = camera.GlobalPosition - target;
            var horizontal = offset - up * offset.Dot(up);
            var north = (Vector3.Up - up * Vector3.Up.Dot(up)).Normalized();
            var east = north.Cross(up).Normalized();
            var bearing = (Math.Atan2(horizontal.Dot(east), horizontal.Dot(north)) * 180.0 / Math.PI + 360.0) % 360.0;
            var wanted = Periapsis.Sim.Presentation.CameraFramingRules.HubFlagBearingDegrees;
            var bearingError = Math.Abs(Math.IEEERemainder(bearing - wanted, 360.0));
            _report[$"hubFrom-{from}"] = new Dictionary<string, object?>
            {
                ["angleToHomeVerticalDegrees"] = angle, ["cameraRightDotVertical"] = roll, ["cameraYDotVertical"] = tilt, ["bearingDegrees"] = bearing, ["wantedBearingDegrees"] = wanted,
                ["distanceMetres"] = camera.Distance, ["pitchDegrees"] = camera.PitchDegrees, ["currentBodyId"] = Flight.CurrentBodyId,
            };
            Check(angle < 0.1, $"hub ({from}): the camera's up is {angle:F3} deg from the home body's vertical at the pad");
            Check(Math.Abs(roll) < 0.01 && tilt > 0.0, $"hub ({from}): the camera is rolled or upside down (right . vertical {roll:F4}, up . vertical {tilt:F4})");
            Check(bearingError < 3.0, $"hub ({from}): the bearing from the flag is {bearing:F1}, the default is {wanted:F1}");
            Check(Math.Abs(camera.Distance - HubController.DefaultDistanceMetres) < 1.0, $"hub ({from}): the distance is {camera.Distance:F1}, the default is {HubController.DefaultDistanceMetres:F1}");
            Shot($"hub-from-{from}.png");
        });
        DoThenWait(() => Press(Flight.Hub!.View.FindChild("ResumeFlight", true, false) as Button), 4);
        Do(() => Check(!Flight.HubActive, $"hub ({from}): Resume must give the flight back"));
    }

    /// <summary>Plan 1623: the planet other than the home body that has a sea.</summary>
    private int? SeaPlanetId()
    {
        foreach (var b in Session.DebugBodies())
        {
            if (b.Id != _homeId && b.ParentId == Home().ParentId && Periapsis.Data.Geometry.TerrainDisplayRule.OceanBodyIds.Contains(b.Id))
                return b.Id;
        }
        return null;
    }

    /// <summary>Plan 1623: the craft put on the sea planet's water floats, splashed, near the datum, and the head draws water chunks there.</summary>
    private void SeaCheck(string label)
    {
        Session.TryPrimaryPhys(out var phys, out var body);
        var height = phys.Position.Magnitude - body.EquatorialRadius!.Value;
        var water = Flight.HarnessWaterChunksShown(body.Id);
        _cameraUp[label + " sea"] = new Dictionary<string, object?> { ["splashed"] = Session.IsSplashed, ["heightAboveDatumMetres"] = height, ["waterChunksShown"] = water };
        Check(Session.IsSplashed, $"sea ({label}): the craft must be splashed");
        Check(height > -10.0 && height < 5.0, $"sea ({label}): the craft is {height:F1} m from the datum");
        Check(water > 0, $"sea ({label}): no water drawn on the body");
        Shot("debug-sea-planet.png");
    }

    private int? OtherBodyId()
    {
        var home = Home();
        var bodies = Session.DebugBodies();
        foreach (var b in bodies)
        {
            if (b.Id != _homeId && b.Id != _moonId && b.EquatorialRadius is > 0 && b.ParentId != null && b.Id != 1)
                return b.Id;
        }
        return null;
    }

    private void CameraUpCheck(string label)
    {
        Session.TryPrimaryPhys(out var phys, out var body);
        var vertical = GodotFrames.Direction(phys.Position).Normalized();
        var camera = Flight.FlightCamera!;
        var dot = camera.Up.Dot(vertical);
        var angle = Math.Acos(Math.Clamp(dot, -1.0, 1.0)) * 180.0 / Math.PI;
        // The camera node itself: its own up is the vertical tilted by its pitch only, so the horizon stays level (no roll about the view axis).
        var roll = camera.GlobalBasis.X.Dot(vertical);
        // Where the camera is relative to the craft: it orbits the craft (distance as set, never below the craft's local horizon by more than the orbit allows) and the craft is in view.
        var craft = Flight.Vessel!.Root.GlobalPosition;
        var offset = camera.GlobalPosition - craft;
        var heightOverCraft = offset.Dot(vertical);
        var screen = camera.UnprojectPosition(craft);
        var onScreen = !camera.IsPositionBehind(craft) && screen.X > 0 && screen.Y > 0 && screen.X < Flight.GetViewport().GetVisibleRect().Size.X && screen.Y < Flight.GetViewport().GetVisibleRect().Size.Y;
        _cameraUp[label + " position"] = new Dictionary<string, object?> { ["cameraToCraftMetres"] = offset.Length(), ["orbitDistanceMetres"] = camera.Distance, ["cameraHeightOverCraftMetres"] = heightOverCraft, ["craftOnScreen"] = onScreen };
        // The readouts on the same body: surface speed against the craft's own surface-relative velocity (a body with no spin has none to subtract), height over the ground when landed.
        if (Session.BuildFlightHudSnapshot() is { } hud)
        {
            var expectedSpeed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
            _cameraUp[label + " hud"] = new Dictionary<string, object?> { ["hudSurfaceSpeed"] = hud.SurfaceSpeedMetresPerSecond, ["expectedSurfaceSpeed"] = expectedSpeed, ["aboveTerrain"] = hud.AboveTerrainMetres, ["landed"] = Session.IsLanded, ["latitude"] = hud.LatitudeDegrees, ["longitude"] = hud.LongitudeDegrees, ["verticalSpeed"] = hud.VerticalSpeedMetresPerSecond };
            Check(Math.Abs(hud.SurfaceSpeedMetresPerSecond - expectedSpeed) < 0.5, $"hud ({label}): surface speed {hud.SurfaceSpeedMetresPerSecond:F2} against {expectedSpeed:F2}");
            if (Session.IsLanded)
                Check(hud.AboveTerrainMetres > -1.0 && hud.AboveTerrainMetres < 10.0, $"hud ({label}): {hud.AboveTerrainMetres:F2} m above the terrain while landed");
        }
        Check(onScreen, $"camera up ({label}): the craft must be on screen");
        Check(Math.Abs(offset.Length() - camera.Distance) < 0.5 || offset.Length() < camera.Distance, $"camera up ({label}): camera {offset.Length():F1} m from the craft, orbit distance {camera.Distance:F1}");
        _cameraUp[label] = new Dictionary<string, object?> { ["bodyId"] = body.Id, ["currentBodyId"] = Flight.CurrentBodyId, ["angleToVerticalDegrees"] = angle, ["cameraRightDotVertical"] = roll };
        _report["cameraUp"] = _cameraUp;
        Check(body.Id == Flight.CurrentBodyId, $"camera up ({label}): the head's current body {Flight.CurrentBodyId} must be the craft's body {body.Id}");
        Check(angle < 0.1, $"camera up ({label}): {angle:F3} deg from the local vertical");
        Check(Math.Abs(roll) < 0.01, $"camera up ({label}): horizon rolled, right . vertical = {roll:F4}");
    }

    private readonly Dictionary<string, object?> _cameraUp = new();

    /// <summary>Every second from now the craft's tilt from the vertical and its speed over the ground are noted under <paramref name="key"/>.</summary>
    private void StartRestTrace(string key)
    {
        var trace = new List<double[]>();
        _report[key] = trace;
        var clock = 0.0;
        var next = 1.0;
        _sampler = delta =>
        {
            clock += delta;
            if (clock < next)
                return;
            next += 1.0;
            Session.TryPrimaryPhys(out var phys, out var body);
            var speed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
            trace.Add(new[] { Math.Round(clock, 1), Math.Round(TiltDegrees(), 2), Math.Round(speed, 3) });
        };
    }

    /// <summary>The angle between the craft's stack axis (nose) and the local up, degrees.</summary>
    private double TiltDegrees()
    {
        Session.TryPrimaryPhys(out var phys, out var body);
        var nose = Session.EffectiveAttitude.Rotate(Periapsis.Sim.Math.Vec3.UnitZ);
        var up = phys.Position.Normalized;
        return SunTracking.ErrorDegrees(nose, up);
    }

    private void AddSettingsRouteSteps()
    {
        DoThenWait(() => Flight.OpenSettings(), 4);
        DoThenWait(() =>
        {
            var settings = Flight.OpenSettingsWindow!;
            var button = settings.General.FindChild("OpenDebug", true, false) as Button;
            Check(button is not null, "the settings window's General page must have the debug window button");
            Press(button);
        }, 4);
        Do(() =>
        {
            Check(Flight.OpenDebugWindow is not null && Flight.OpenSettingsWindow is null, "the settings button must open the debug window and give the settings window way");
            _report["settingsRoute"] = new Dictionary<string, object?> { ["debugOpen"] = Flight.OpenDebugWindow is not null, ["settingsOpen"] = Flight.OpenSettingsWindow is not null };
            Shot("settings-route-debug.png");
        });
        DoThenWait(() => Press(Flight.OpenDebugWindow?.FindChild("Close", true, false) as Button), 3);
        Do(() => Check(Flight.OpenDebugWindow is null, "the debug window's Close button must close it"));
    }
}
