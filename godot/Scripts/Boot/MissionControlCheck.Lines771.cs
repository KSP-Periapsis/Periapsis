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
