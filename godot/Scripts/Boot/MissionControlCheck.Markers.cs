// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Godot;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 426's part of the <c>mission-control</c> scenario: what the contracts show where they want the player to be. In the hub an offered orbit contract and an offered survey are put in the list and the tracking
/// station shows their ghost orbit and waypoint; in flight an accepted survey waypoint under the vessel shows over the ground and in the map, with an accepted orbit target as a ghost orbit with its markers and
/// its body highlighted. Screenshots: <c>mc-station-targets</c>, <c>mc-flight-waypoint</c>, <c>mc-map-waypoint</c>, <c>mc-map-orbit</c>.
/// </summary>
public sealed partial class MissionControlCheck
{
    private int _orbitOfferId;
    private int _surveyOfferId;
    private int _flightWaypointId;
    private int _flightOrbitId;

    private Contract NewOrbitContract(string home) => new()
    {
        TypeName = ContractTypes.Satellite,
        Body = home,
        Prestige = ContractPrestige.Trivial,
        TitleKey = ContractTextKeys.SatelliteSpecificTitle,
        TitleArgs = new() { home },
        SynopsisKey = ContractTextKeys.SatelliteSpecificSynopsis,
        SynopsisArgs = new() { home },
        CompleteKey = ContractTextKeys.SatelliteSpecificComplete,
        CompleteArgs = new() { home },
        Parameters =
        {
            new ContractParameter
            {
                Id = 1,
                Kind = ParameterKind.ReachOrbit,
                Body = home,
                PeriapsisAltitude = 120_000,
                ApoapsisAltitude = 140_000,
                InclinationDegrees = 0,
                AltitudeTolerance = 5,
                AngleTolerance = 9,
                TitleKey = ContractTextKeys.SatelliteOrbitParameter,
                TitleArgs = new() { home, ContractTextKeys.DeviationReasonable },
            },
        },
        Rewards = new ContractRewards { AdvanceFunds = 1000, RewardFunds = 5000, RewardReputation = 5, FailureReputation = 2 },
    };

    private Contract NewSurveyContract(string home, double latitude, double longitude) => new()
    {
        TypeName = ContractTypes.Survey,
        Body = home,
        Prestige = ContractPrestige.Trivial,
        TitleKey = ContractTextKeys.SurveyTitleOne,
        TitleArgs = new() { "#autoLOC_7001056", home },
        SynopsisKey = ContractTextKeys.SurveySynopsisOne,
        SynopsisArgs = new() { home, "#autoLOC_7001056", "#autoLOC_7001066" },
        CompleteKey = ContractTextKeys.SurveyComplete,
        CompleteArgs = new() { " #autoLOC_7001056", "#autoLOC_7001066" },
        Parameters =
        {
            new ContractParameter
            {
                Id = 1,
                Kind = ParameterKind.SurveyPoint,
                Body = home,
                Latitude = latitude,
                Longitude = longitude,
                RangeMetres = 500,
                Band = WaypointBand.Ground,
                BandThreshold = 70_000,
                ExperimentId = "evaReport",
                NeedsEva = true,
                SiteName = "@" + ContractTextKeys.SurveySite + "|#autoLOC_7001056",
                TitleKey = "#autoLOC_500093",
            },
        },
        Rewards = new ContractRewards { AdvanceFunds = 3000, RewardFunds = 8000, RewardScience = 3, RewardReputation = 4, FailureReputation = 2 },
    };

    private int Offer(Contract c)
    {
        var book = Session.Contracts!.Book;
        c.Id = book.NextId++;
        book.AssignNumber(c); // plan 484
        c.State = ContractState.Offered;
        c.Agent = Session.ContractCatalogue!.Agents.First().Name;
        c.OfferedUt = Session.UniversalTime;
        c.ExpireUt = Session.UniversalTime + 5 * 86400.0;
        c.DeadlineSeconds = 50 * 86400.0;
        book.Contracts.Add(c);
        return c.Id;
    }

    private Periapsis.Sim.Bodies.BodyRecord HomeBody() => Session.World.Bodies.First(b => b.Id == Session.PadBodyId);

    /// <summary>The camera of the map aimed so the point at <paramref name="latitude"/>, <paramref name="longitude"/> of the home body faces it.</summary>
    private void AimMapAt(double latitude, double longitude, double radii, double tilt)
    {
        var map = Flight.MapViewNode!;
        var body = HomeBody();
        var unit = BodyFixedFrame.ToCartesian(latitude * Math.PI / 180.0, longitude * Math.PI / 180.0, 1.0);
        var direction = GodotFrames.Direction(BodyFixedFrame.ToInertial(unit, body.RotationAngleAt(Session.UniversalTime))).Normalized();
        map.FocusBody(body.Id);
        map.Camera.OrbitMetres = (body.EquatorialRadius ?? 600_000) * radii;
        map.Camera.Yaw = Math.Atan2(direction.X, direction.Z);
        map.Camera.Pitch = Math.Clamp(Math.Asin(direction.Y) + tilt, -1.3, 1.3);
    }

    /// <summary>Block F1: in the hub, an offered orbit contract and an offered survey; the tracking station draws both.</summary>
    private void BuildStationSteps()
    {
        Do(() =>
        {
            var home = (HomeBody().Name ?? "");
            _orbitOfferId = Offer(NewOrbitContract(home));
            _surveyOfferId = Offer(NewSurveyContract(home, DemoFreePlaySession.StockPadLatitudeDegrees + 0.03, DemoFreePlaySession.StockPadLongitudeDegrees + 0.03));
            Flight.EnterTrackingStation();
        });
        WaitUntil(() => Flight.TrackingActive && Flight.StationMap is { Active: true }, 30, "the tracking station");
        DoThenWait(() => AimMapAt(DemoFreePlaySession.StockPadLatitudeDegrees + 0.03, DemoFreePlaySession.StockPadLongitudeDegrees + 0.03, 2.4, 0.15), 10);
        Do(() =>
        {
            var map = Flight.StationMap!;
            var targets = map.ContractTargets;
            _report["stationTargets"] = new { orbits = targets.Orbits.Count, waypoints = targets.Waypoints.Count, offered = targets.Orbits.All(o => o.Offered) && targets.Waypoints.All(w => w.Offered) };
            Check(targets.Orbits.Any(o => o.ContractId == _orbitOfferId && o.Offered), "the tracking station must show an offered orbit target");
            Check(targets.Waypoints.Any(w => w.ContractId == _surveyOfferId && w.Offered), "the tracking station must show an offered survey waypoint");
            Check(map.LastSet.Lines.Any(l => l.Kind == OrbitLineKind.Contract), "the tracking station must draw the ghost orbit");
            Check(map.Markers.Texts.Keys.Any(k => k.StartsWith("cp", StringComparison.Ordinal)) && map.Markers.Texts.Keys.Any(k => k.StartsWith("ca", StringComparison.Ordinal)), "the ghost orbit must have a periapsis and an apoapsis marker");
            // Plan 484: the label is the contract's number and the site's place in it. An offered contract's waypoint is not drawn under the default filter (accepted only).
            var surveyNumber = Session.Contracts!.Book.Find(_surveyOfferId)!.Number;
            Check(surveyNumber > 0, "an offer must carry a short number");
            Check(!map.Markers.Texts.ContainsKey(Periapsis.GodotHead.Map.MapView.WaypointKey(_surveyOfferId, 1)), "the default filter (accepted only) must hide an offered contract's waypoint");
            Flight.Tracking!.SetWaypointFilter(WaypointFilter.All);
            map.Update();
            Check(map.Markers.Texts.TryGetValue(Periapsis.GodotHead.Map.MapView.WaypointKey(_surveyOfferId, 1), out var site) && site == surveyNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-1", $"the waypoint must be labelled with its contract number and site (read '{(map.Markers.Texts.TryGetValue(Periapsis.GodotHead.Map.MapView.WaypointKey(_surveyOfferId, 1), out var t) ? t : "nothing")}', expected {surveyNumber}-1)");
            Check(Session.ContractTargets(true).BodyIds.Count == 0, "an offer must not highlight a body");
            Shot("mc-station-targets.png");
            Flight.LeaveTrackingStation();
        });
        WaitSeconds(0.5);
    }

    /// <summary>Block F2: in flight, an accepted survey waypoint under the vessel and an accepted orbit target, over the ground and in the map.</summary>
    private void BuildFlightMarkerSteps()
    {
        Do(() =>
        {
            var home = (HomeBody().Name ?? "");
            var here = Session.BuildContractObservations()[DemoFreePlaySession.PrimaryVesselIndex];
            var (latitude, longitude, _) = BodyFixedFrame.ToSpherical(here.BodyFixed!.Value);
            _flightWaypointId = Offer(NewSurveyContract(home, latitude * 180.0 / Math.PI, longitude * 180.0 / Math.PI));
            _flightOrbitId = Offer(NewOrbitContract(home));
            Check(Session.AcceptContract(_flightWaypointId) is null, "the survey must be accepted");
            Check(Session.AcceptContract(_flightOrbitId) is null, "the orbit contract must be accepted");
            Flight.FlightHud!.Waypoints!.RefreshNow();
        });
        DoThenWait(() => { }, 5);
        Do(() =>
        {
            var waypoints = Flight.FlightHud!.Waypoints!;
            _report["flightWaypointMarkers"] = waypoints.Markers.Select(m => m.Text).ToArray();
            Check(waypoints.Markers.Count == 1, $"the waypoint under the vessel must show in the flight view (read {waypoints.Markers.Count})");
            Check(waypoints.Markers.Any(m => m.Text.Contains("Site", StringComparison.Ordinal) && m.InRange), "the flight marker must carry the name and be in range");
            Shot("mc-flight-waypoint.png");
        });
        DoThenWait(() =>
        {
            Flight.FlightHud!.ContractTracker!.Visible = false; // the tracker covers the map's right side
            Flight.MapViewNode!.SetShown(true);
            var contract = Session.Contracts!.Book.Find(_flightWaypointId)!.Parameters[0];
            AimMapAt(contract.Latitude!.Value, contract.Longitude!.Value, 2.4, 0.2);
        }, 12);
        Do(() =>
        {
            var map = Flight.MapViewNode!;
            var key = Periapsis.GodotHead.Map.MapView.WaypointKey(_flightWaypointId, 1);
            _report["mapWaypointMarker"] = map.Markers.Texts.TryGetValue(key, out var text) ? text : null;
            var flightNumber = Session.Contracts!.Book.Find(_flightWaypointId)!.Number;
            Check(map.Markers.Texts.TryGetValue(key, out var shown) && shown == flightNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-1", $"the map must mark the waypoint on the globe with its contract number and site (read '{(map.Markers.Texts.TryGetValue(key, out var seen) ? seen : "nothing")}')");
            Check(map.ContractTargets.BodyIds.Contains(Session.PadBodyId) && map.Markers.Texts.ContainsKey("body" + Session.PadBodyId), "the map must name the contract's body");
            Shot("mc-map-waypoint.png");
        });
        DoThenWait(() => AimMapAt(10.0, -75.0, 5.0, 0.7), 12);
        Do(() =>
        {
            var map = Flight.MapViewNode!;
            var ghost = map.LastSet.Lines.FirstOrDefault(l => l.Kind == OrbitLineKind.Contract);
            Check(ghost is not null && ghost.Count >= 90 && ghost.Closed, "the map must draw the contract's orbit as a closed ghost line");            var labels = map.Markers.Texts.Where(kv => kv.Key.StartsWith("cp", StringComparison.Ordinal) || kv.Key.StartsWith("ca", StringComparison.Ordinal)).Select(kv => kv.Value).ToArray();
            _report["ghostLabels"] = labels;
            Check(labels.Length == 2 && labels.Any(l => l.Contains("120", StringComparison.Ordinal)) && labels.Any(l => l.Contains("140", StringComparison.Ordinal)), $"the ghost orbit must label its periapsis and apoapsis (read {string.Join(" | ", labels)})");
            Shot("mc-map-orbit.png");
            Flight.MapViewNode.SetShown(false);
        });
        DoThenWait(() => { }, 3);
        BuildWaypointTargetSteps();
    }
}
