// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Map;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 644's part of the <c>mission-control</c> scenario. In the hub: "View in tracking station" of an OFFERED orbit contract opens the Missions list on All with it chosen (under "Accepted only" it is not listed),
/// and of an accepted rescue focuses the stranded person's vessel and lists it. In flight: the stranded person is a dot in the map, can be targeted, and its orbit is then drawn. Screenshot: <c>mc-flight-rescue-map.png</c>.
/// </summary>
public sealed partial class MissionControlCheck
{
    private const string RescuePerson = "Harness Rescuee";
    private int _rescueOfferViewId;
    private int _rescueId;

    private Contract NewRescueContract(string home) => new()
    {
        TypeName = ContractTypes.Recovery,
        Body = home,
        Prestige = ContractPrestige.Trivial,
        TitleKey = ContractTextKeys.RescueTitle,
        TitleArgs = new() { RescuePerson, home },
        SynopsisKey = ContractTextKeys.RescueSynopsis,
        SynopsisArgs = new() { RescuePerson, home, home },
        CompleteKey = ContractTextKeys.RescueComplete,
        CompleteArgs = new() { RescuePerson, "our" },
        Parameters =
        {
            new ContractParameter { Id = 1, Kind = ParameterKind.RescuePerson, Body = home, PersonName = RescuePerson, TitleKey = ContractTextKeys.RescueParameter, TitleArgs = new() { RescuePerson } },
        },
        Rewards = new ContractRewards { AdvanceFunds = 1000, RewardFunds = 5000, RewardReputation = 5, FailureReputation = 2 },
    };

    /// <summary>Hub: an offered orbit contract viewed in the station, then an accepted rescue.</summary>
    private void BuildRescueStationSteps()
    {
        Do(() =>
        {
            var contract = NewOrbitContract(HomeBody().Name ?? "");
            _rescueOfferViewId = Offer(contract); // offered, never accepted
            Check(Flight.Hub!.View.OpenMissionControl(Session, true) is not null, "Mission Control must open");
            Window!.ShowTab(MissionControlTab.Available);
        });
        WaitSeconds(0.5);
        Do(() => Window!.Select(_rescueOfferViewId));
        WaitSeconds(0.5);
        Do(() =>
        {
            Check(Window!.ViewInStationButton.Visible, "an offered orbit contract must offer View in tracking station");
            Flight.Tracking!.SetWaypointFilter(WaypointFilter.Accepted); // the player's last choice
            Press(Window.ViewInStationButton);
        });
        WaitUntil(() => Flight.TrackingActive && Flight.StationMap is { Active: true }, 30, "the tracking station on the offered orbit");
        WaitSeconds(1.0);
        Do(() =>
        {
            var tracking = Flight.Tracking!;
            var listed = tracking.View.MissionButtons.Any(b => b.Name.ToString().StartsWith("MissionOrbit_" + _rescueOfferViewId + "_", StringComparison.Ordinal));
            _report["offeredView"] = new { filter = tracking.WaypointFilter.ToString(), listed, selected = tracking.SelectedOrbit is { } s ? s.Contract : 0 };
            Check(tracking.WaypointFilter == WaypointFilter.All, $"viewing an offer must open the list on All (read {tracking.WaypointFilter})");
            Check(listed, "the viewed offer must be listed under All");
            Check(tracking.SelectedOrbit is { } sel && sel.Contract == _rescueOfferViewId, "the viewed offer must be selected");
            tracking.SetWaypointFilter(WaypointFilter.Accepted);
            tracking.Refresh(true);
            tracking.HighlightContract(0);
            var stillListed = tracking.View.MissionButtons.Any(b => b.Name.ToString().StartsWith("MissionOrbit_" + _rescueOfferViewId + "_", StringComparison.Ordinal));
            _report["offeredUnderAccepted"] = stillListed;
            Check(!stillListed, "Accepted only must not list an offered contract");
            Flight.LeaveTrackingStation();
            Check(Session.Contracts!.Decline(_rescueOfferViewId, Session.UniversalTime) is null, "the viewed offer must be declined again");
        });
        WaitSeconds(0.5);

        // An accepted rescue: View in tracking station focuses the stranded person.
        Do(() =>
        {
            _rescueId = Offer(NewRescueContract(HomeBody().Name ?? ""));
            Check(Session.AcceptContract(_rescueId) is null, "the rescue must be accepted");
            Window!.ShowTab(MissionControlTab.Active);
        });
        WaitSeconds(0.5);
        Do(() => Window!.Select(_rescueId));
        WaitSeconds(0.5);
        Do(() =>
        {
            Check(Window!.ViewInStationButton.Visible, "an accepted rescue must offer View in tracking station");
            Flight.Tracking!.SetWaypointFilter(WaypointFilter.Accepted);
            Press(Window.ViewInStationButton);
        });
        WaitUntil(() => Flight.TrackingActive && Flight.StationMap is { Active: true }, 30, "the tracking station on the rescue");
        WaitSeconds(1.0);
        Do(() =>
        {
            var tracking = Flight.Tracking!;
            var map = Flight.StationMap!;
            var index = Session.StrandedVesselIndex(_rescueId);
            var row = tracking.View.MissionButtons.FirstOrDefault(b => b.Name.ToString().StartsWith("MissionVessel_" + _rescueId + "_", StringComparison.Ordinal));
            _report["rescueView"] = new { index, focusVessel = map.FocusVesselIndex, listed = row is not null, vesselName = index >= 0 ? Session.World.Vessels[index].Vessel.Name : null, missions = tracking.View.MissionButtons.Select(b => b.Text).ToList() };
            Check(index >= 0, "an accepted rescue must have its stranded vessel");
            Check(map.FocusVesselIndex == index, $"View in tracking station must focus the stranded vessel (focus {map.FocusVesselIndex}, vessel {index})");
            Check(row is not null, "the Missions list must hold the rescue");

            // Plan 750: the person is also a row of the vessel list (All and Crew), selectable, with Fly offered.
            tracking.SetFilter(TrackingFilter.All);
            tracking.Refresh(true);
            var person = index >= 0 ? tracking.Rows.FirstOrDefault(r => r.Index == index) : null;
            var key = person is null ? null : TrackingStationModel.Keys(Session.VesselList())[person.Index];
            var listed = key is not null && tracking.View.RowButtons.ContainsKey(key);
            var counts = TrackingStationModel.Counts(tracking.Rows);
            var selected = key is not null && tracking.Select(key);
            tracking.Refresh(true);
            _report["rescueList"] = new
            {
                rows = tracking.Rows.Select(r => r.Name + ":" + r.Kind + ":" + r.TypeName).ToList(),
                key, listed, crewCount = counts[(int)TrackingFilter.Crew], selected, selectedIndex = tracking.SelectedIndex, focus = map.FocusVesselIndex,
                fly = tracking.View.FlyButton.Disabled ? "disabled" : "enabled", pill = key is not null && tracking.View.RowButtons.TryGetValue(key, out var pillButton) ? pillButton.Text : null,
            };
            Check(person is not null && listed, "the stranded person must be a row of the station's vessel list");
            Check(counts[(int)TrackingFilter.Crew] >= 1, "the Crew filter must count the stranded person");
            Check(selected && tracking.SelectedIndex == index && map.FocusVesselIndex == index, "the stranded person must be selectable and focused from the list");
            // Plan 814: a stranded person is not the player's until one of the player's vessels comes near, so Fly is refused with the reason.
            Check(tracking.View.FlyButton.Disabled && tracking.View.FlyButton.TooltipText == DemoFreePlaySession.StrandedRefusal, "Fly must be refused for the stranded person: " + tracking.View.FlyButton.TooltipText);
            _flow.SaveShot(Path.Combine(_outDir, "rescue-tracking-station.png"));
            Flight.LeaveTrackingStation();
            Check(Session.CancelContract(_rescueId) is null, "the rescue must be given up again");
        });
        WaitSeconds(0.5);
    }

    /// <summary>Flight: the stranded person in the map, targetable, with its orbit.</summary>
    private void BuildRescueMapSteps()
    {
        Do(() =>
        {
            _rescueId = Offer(NewRescueContract(HomeBody().Name ?? ""));
            Check(Session.AcceptContract(_rescueId) is null, "the rescue must be accepted in flight");
            Flight.FlightHud!.ContractTracker!.Visible = false;
            var map = Flight.MapViewNode!;
            map.SetShown(true);
            var body = HomeBody();
            map.FocusBody(body.Id);
            map.Camera.OrbitMetres = (body.EquatorialRadius ?? 600_000) * 5.0;
            map.Camera.Pitch = 0.5;
        });
        DoThenWait(() => { }, 12);
        Do(() =>
        {
            var map = Flight.MapViewNode!;
            var index = Session.StrandedVesselIndex(_rescueId);
            var key = MapView.OtherVesselKey(index);
            var dot = map.Markers.Screen.TryGetValue(key, out var at) ? at : new Vector2(float.NaN, float.NaN);
            var label = map.Markers.Texts.TryGetValue(key, out var text) ? text : null;
            _report["rescueMap"] = new { index, dot = dot.ToString(), label, vessels = Session.World.Vessels.Count, pick = Session.World.Vessels.Select(v => v.Vessel.Name + ":" + v.Kind).ToList() };
            Check(index >= 0, "the rescue's vessel must exist in flight");
            Check(!double.IsNaN(dot.X), "the stranded person must be a dot in the flight map");
            Check(label == RescuePerson, $"the dot must carry the person's name (read '{label}')");
            Session.SetTarget(index);
            Check(Session.TargetVesselIndex == index, "the stranded person must be targetable");
        });
        DoThenWait(() => { }, 12);
        Do(() =>
        {
            var map = Flight.MapViewNode!;
            var index = Session.StrandedVesselIndex(_rescueId);
            var line = map.LastSet.Lines.FirstOrDefault(l => l.Kind == OrbitLineKind.Vessel && l.OwnerId == index);
            _report["rescueOrbit"] = line is not null;
            Check(line is not null, "the targeted stranded person's orbit must be drawn");
            Shot("mc-flight-rescue-map.png");
            Flight.MapViewNode?.SetShown(false);
            Session.ClearTarget();
            Check(Session.CancelContract(_rescueId) is null, "the rescue must be given up again");
        });
        DoThenWait(() => { }, 3);
    }
}
