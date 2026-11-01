// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>Plan 771: a station contract accepted through the normal path while the craft already flies: its lines still tick in the flight window, and the editor's window ticks them for the craft being built.</summary>
public sealed partial class MissionControlCheck
{
    private int OfferStation771()
    {
        var book = Session.Contracts!.Book;
        var home = Session.Contracts!.HomeBody ?? "Kerbin";
        var caps = new List<string> { ContractCapabilities.Antenna, ContractCapabilities.DockingPort, ContractCapabilities.Power };
        var contract = new Contract
        {
            Id = book.NextId++, TypeName = ContractTypes.Station, Body = home, State = ContractState.Offered, Prestige = ContractPrestige.Significant,
            TitleKey = ContractTextKeys.StationTitle, TitleArgs = new List<string> { home }, SynopsisKey = ContractTextKeys.StationSynopsis, SynopsisArgs = new List<string> { "1", home },
            OfferedUt = Session.UniversalTime, DeadlineSeconds = 3600.0 * 24 * 30,
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1, Kind = ParameterKind.BuildVessel, Body = home, VesselType = "Station", Goal = SituationGoal.Orbit, Count = 1, Capabilities = caps,
            TitleKey = ContractTextKeys.BuildParameter, TitleArgs = new List<string> { "orbital", "station", ContractGenerator.CapabilitiesPhrase(caps) },
        });
        book.AssignNumber(contract);
        book.Contracts.Add(contract);
        return contract.Id;
    }

    private void BuildEditorStationSteps()
    {
        var id = 0;
        Do(() =>
        {
            id = OfferStation771();
            Check(Session.AcceptContract(id) is null, "the offered station contract must be accepted");
            var editor = Flight.ActiveEditor!;
            Check(editor.Draft.Entries.Count > 0, "the editor's draft must hold a craft for this check");
            editor.ToggleContracts();
        });
        WaitSeconds(1.0);
        Do(() =>
        {
            var panel = Flight.ActiveEditor!.ContractsPanel!;
            _report["editorStationLines"] = panel.Lines.ToArray();
            _report["editorStationGreen"] = panel.GreenLines.ToArray();
            Check(panel.GreenLines.Any(l => l.Contains("Crew capacity", StringComparison.Ordinal)), "the editor's seats line must tick for the craft being built");
            Check(panel.Lines.Any(l => l.Contains("[ ]", StringComparison.Ordinal) && l.Contains("In orbit of", StringComparison.Ordinal)), "the orbit line must wait in the editor");
            Shot("editor-station-lines.png");
            Check(Session.CancelContract(id) is null, "the accepted station must be cancelled again");
            Flight.ActiveEditor!.ToggleContracts();
        });
        WaitSeconds(0.4);
    }

    /// <summary>Plan 900: a survey contract with a waypoint under the craft on the pad and one 30 degrees away: each condition is a row of its own in the flight tracker and ticks live (by numbers; one shot of the window).</summary>
    private void BuildSurveyConditionSteps()
    {
        var id = 0;
        Do(() =>
        {
            var vessel = Session.ContractObservationOfPrimary();
            Check(vessel is { BodyFixed: not null }, "the flown vessel must report where it is for the survey check");
            var (lat, lon, _) = Periapsis.Sim.Frames.BodyFixedFrame.ToSpherical(vessel!.BodyFixed!.Value);
            var book = Session.Contracts!.Book;
            var contract = new Contract
            {
                Id = book.NextId++, TypeName = ContractTypes.Survey, Body = vessel.Body, State = ContractState.Offered, Prestige = ContractPrestige.Trivial,
                TitleKey = ContractTextKeys.TestParameter, TitleArgs = new List<string> { "Survey conditions" }, SynopsisKey = ContractTextKeys.TestParameter, SynopsisArgs = new List<string> { "x" },
                OfferedUt = Session.UniversalTime, DeadlineSeconds = 3600.0 * 24 * 30,
            };
            ContractParameter Waypoint(int pid, double latitudeDegrees, double longitudeDegrees, double range) => new()
            {
                Id = pid, Kind = ParameterKind.SurveyPoint, Body = vessel.Body, Latitude = latitudeDegrees, Longitude = longitudeDegrees, RangeMetres = range, Band = WaypointBand.Ground, BandThreshold = 12000.0,
                ExperimentId = "temperatureScan", ExperimentTitle = "Thermometer", TitleKey = ContractTextKeys.TestParameter, TitleArgs = new List<string> { "Survey point " + pid },
            };
            contract.Parameters.Add(Waypoint(1, lat * 180.0 / Math.PI, lon * 180.0 / Math.PI, 20000.0));
            contract.Parameters.Add(Waypoint(2, lat * 180.0 / Math.PI + 30.0, lon * 180.0 / Math.PI, 1000.0));
            book.AssignNumber(contract);
            book.Contracts.Add(contract);
            id = contract.Id;
            Check(Session.AcceptContract(id) is null, "the survey contract must be accepted");
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Visible = true;
            tracker.Refresh();
        });
        WaitSeconds(0.8);
        Do(() =>
        {
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Refresh();
            _report["surveyLines"] = tracker.Lines.ToArray();
            _report["surveyGreen"] = tracker.GreenLines.ToArray();
            var within20 = tracker.GreenLines.Count(l => l.Contains("Within 20,000 m of the site", StringComparison.Ordinal));
            var within1 = tracker.GreenLines.Count(l => l.Contains("Within 1,000 m of the site", StringComparison.Ordinal));
            var rows = tracker.Lines.Count(l => l.Contains("Run the experiment: Thermometer", StringComparison.Ordinal));
            Check(rows == 2, $"each waypoint must show its experiment row (read {rows})");
            Check(within20 == 1, $"the waypoint under the craft must tick its range row (read {within20} green)");
            Check(within1 == 0, "the waypoint 30 degrees away must not tick its range row");
            Check(tracker.GreenLines.Count(l => l.Contains("On the ground", StringComparison.Ordinal)) == 2, "the craft on the pad must tick the ground band of both waypoints");
            Check(!tracker.GreenLines.Any(l => l.Contains("Run the experiment", StringComparison.Ordinal)), "no experiment row may tick before the experiment is run");
            Shot("survey-conditions.png");
            tracker.Visible = false;
            Check(Session.CancelContract(id) is null, "the accepted survey must be cancelled again");
        });
        WaitSeconds(0.4);
    }

    private void BuildAcceptedStationSteps()
    {
        var id = 0;
        Do(() =>
        {
            id = OfferStation771();
            Check(Session.AcceptContract(id) is null, "the offered station contract must be accepted");
            var build = Session.Contracts!.Book.Contracts.First(c => c.Id == id).Parameters[0];
            Check(build.Excluded.Count > 0, "the vessel flying at the accept must be remembered");
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Visible = true;
            tracker.Refresh();
        });
        WaitSeconds(0.8);
        Do(() =>
        {
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Refresh();
            _report["acceptedStationLines"] = tracker.Lines.ToArray();
            _report["acceptedStationGreen"] = tracker.GreenLines.ToArray();
            Check(tracker.GreenLines.Any(l => l.Contains("Crew capacity", StringComparison.Ordinal)), "the seats line must tick for the craft that flew at the accept");
            Check(tracker.Lines.Any(l => l.Contains("flying when the contract was accepted", StringComparison.Ordinal)), "a note must say a new vessel completes it");
            Shot("accepted-station-flight.png");
            tracker.Visible = false;
            Check(Session.CancelContract(id) is null, "the accepted station must be cancelled again");
        });
        WaitSeconds(0.4);
    }
}
