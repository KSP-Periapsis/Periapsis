// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Tracking;
using Periapsis.Sim.Time;

namespace Periapsis.GodotHead;

/// <summary>
/// The tracking station as a state of <see cref="Boot"/> beside the flight and the hub (plan 334). It is entered from the hub (a click on the building) and leaves to the hub (Back) or to the
/// flight (Fly). While it is up the session stays frozen and the clock steps exactly as the hub's does (<c>StepHubClock</c>, so the warp bar, its rates and its refusals are the hub's), the hub's
/// site, camera and overlay are put away, and the map in station mode is the scene. The frame is <see cref="RunTrackingFrame"/>.
/// </summary>
public partial class Boot
{
    private TrackingStationController? _tracking;
    private bool _trackingActive;

    /// <summary>True while the tracking station is shown.</summary>
    public bool TrackingActive => _trackingActive;

    /// <summary>The station's controller (its view, selection and actions), or null before the hub is built.</summary>
    public TrackingStationController? Tracking => _tracking;

    /// <summary>The map view (the harness reads the station's markers, lines and focus through it).</summary>
    public Map.MapView? StationMap => _map;

    /// <summary>How many frames the station has run.</summary>
    public int TrackingFrames { get; private set; }

    /// <summary>Builds the station's controller; called with the hub, once the map and the modal layer exist.</summary>
    private void BuildTracking()
    {
        _session!.GameMode = GameFolderOrOpen().ReadMode(ActiveGameSlug);
        _session.Difficulty = GameFolderOrOpen().ReadDifficulty(ActiveGameSlug);
        Ui.VesselTypeFilterStore.Use(ActiveGameSlug is null ? null : GameFolderOrOpen(), ActiveGameSlug); // plan 1426: the game's shared type filter
        _tracking =new TrackingStationController(_session!, _map!, _modalLayer!, reason => _quick is not null && _quick.Autosave(reason));
        AddChild(_tracking);
        _tracking.BackRequested += LeaveTrackingStation;
        _tracking.FlyRequested += FlyFromTrackingStation;
        _tracking.AlarmSwitch = SwitchFromAlarmOutsideFlight; // plan 1654
        _tracking.WarpRequested += RequestHubWarp;
        // Plan 484: a waypoint's panel opens its contract in Mission Control; Mission Control's "View in tracking station" opens the station on the contract.
        _tracking.OpenContractRequested += OpenMissionControlOnContract;
        _hub!.View.ViewContractInStationRequested += ViewContractInTrackingStation;
    }

    /// <summary>Plan 484: "Open in Mission Control" of the station's waypoint panel: the station closes and Mission Control shows the contract (in the list it is in).</summary>
    public void OpenMissionControlOnContract(int contractId)
    {
        if (!_trackingActive || _session is null || _hub is null)
            return;
        LeaveTrackingStation();
        _session.ContractsTickNow();
        _hub.View.OpenMissionControl(_session, true).ShowContract(contractId);
    }

    /// <summary>Plan 484: "View in tracking station" of Mission Control: the window closes, the station opens with the contract's waypoints outlined and aimed at.</summary>
    public void ViewContractInTrackingStation(int contractId)
    {
        if (!_hubActive || _trackingActive || _session is null || _hub is null || _tracking is null)
            return;
        _hub.View.OpenMissionControl(_session, false);
        EnterTrackingStation();
        _tracking.ViewContract(contractId);
    }

    /// <summary>Opens the station from the hub: the hub's overlay, picker and camera step aside, the map takes the screen.</summary>
    public void EnterTrackingStation()
    {
        if (!_hubActive || _trackingActive || _session is null || _tracking is null || _hub is null)
            return;
        _trackingActive = true;
        // The hub's clock state: a sun-button warp or a refused-rate label of the hub does not carry into the station.
        _hubSkipTargetUt = null;
        _hubRefusedRate = null;
        _hub.View.Visible = false;
        _hub.SetInputEnabled(false);
        _camera!.InputEnabled = false;
        _session.StationLaunchSites = BuildStationLaunchSites(); // plan 484
        // The hub switched the map's input off (its M key belongs to the flight); the station's map takes its clicks, drag and wheel.
        _map?.SetProcessUnhandledInput(true);
        _tracking.Enter();
        EnterModScene(Periapsis.Sim.World.ExternalScene.TrackingStation); // plan 1626
        GD.Print($"[Periapsis.Godot] tracking station: entered, {_session.VesselCount} vessel(s), UT {_session.UniversalTime.ToString("F1", CultureInfo.InvariantCulture)}");
    }

    /// <summary>Back: the station closes and the hub is shown again, its warp clean.</summary>
    public void LeaveTrackingStation()
    {
        if (!_trackingActive || _tracking is null)
            return;
        _tracking.Leave();
        _trackingActive = false;
        _map?.SetProcessUnhandledInput(false);
        _hubWarp = 1.0;
        _hubSkipTargetUt = null;
        _hubRefusedRate = null;
        _hub!.View.Visible = true;
        _hub.SetInputEnabled(_craftPicker is null && _settingsWindow is null);
        _camera!.InputEnabled = true;
        _camera.MakeCurrent();
        EnterModScene(Periapsis.Sim.World.ExternalScene.SpaceCentre); // plan 1626: back at the space centre (a Fly then leaves the mod scenes)
        GD.Print("[Periapsis.Godot] tracking station: left, back at the hub");
    }

    /// <summary>Fly: the station closes and the flight goes on with the controlled vessel (the one the controller just gave control to), the flight scene drawn anew for it.</summary>
    private void FlyFromTrackingStation()
    {
        if (!_trackingActive || _session is null || _session.VesselCount == 0)
            return;
        LeaveTrackingStation();
        EnterFlightOfPrimary();
    }

    /// <summary>Plan 1654: an alarm's Switch at the space centre or the tracking station: control moves to the alarm's vessel (unless it is the primary already) and the flight of it starts.</summary>
    public string? SwitchFromAlarmOutsideFlight(int index)
    {
        if (_session is null)
            return null;
        if (!_hubActive && !_trackingActive)
            return _session.SwitchControlTo(index);
        if (index != Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex && _session.SwitchControlTo(index) is { } failed)
            return failed;
        if (_trackingActive)
            LeaveTrackingStation();
        EnterFlightOfPrimary();
        return null;
    }

    /// <summary>Leaves the hub for the flight of the primary vessel, the flight scene drawn anew for it (the station's Fly and an alarm's Switch).</summary>
    private void EnterFlightOfPrimary()
    {
        if (_session is null)
            return;
        CloseCraftPicker();
        // The primary may be another vessel than the scene was drawn for: its parts, the input memory and the effects of the old one start over.
        _vessel!.Invalidate();
        _smoke?.Clear();
        _rcsPuffs?.Clear();
        _input?.Reset();
        _session.Frozen = false;
        LeaveHub();
        _camera!.Distance = 30.0;
        _camera.PitchDegrees = 14.0;
        _flightBearingPending = true;
        GD.Print($"[Periapsis.Godot] tracking station: fly {_session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name}, {_session.VesselCount} vessel(s)");
    }

    /// <summary>Harness fixture: adds a circular-orbit copy of a craft file at a body (the session's own developer seam, with this head's part catalogue); returns its vessel index, or -1.</summary>
    public int AddOrbitalFixture(string craftPath, int bodyId, double altitudeMetres, double meanAnomalyDegrees) =>
        _session is null || _boot?.PartCatalogue is not { } catalogue
            ? -1
            : _session.TryAddOrbitalVessel(craftPath, catalogue, _boot.ResourceDensities, bodyId, altitudeMetres, meanAnomalyDegrees);

    /// <summary>One frame of the station: the session stays frozen, the clock steps as the hub's does, the map is built, the HUD ticks.</summary>
    private void RunTrackingFrame(double delta)
    {
        _elapsed += delta;
        TrackingFrames++;
        _session!.Frozen = true;
        PollStationWarpKeys();
        StepHubClock(delta);
        _tracking!.View.WarpBar.Refresh(_hubSkipTargetUt is not null ? TimeWarp.Steps[^1] : _hubWarp, _hubRefusedRate);
        _tracking.Tick(delta);
        _tracking.View.Notice.ShowToasts(_session.TakeCareerToasts(), HubView.HubNoticeSeconds);
        PumpContractDialogs();
        _map!.Update();
        CheckShotAndRun();
    }

    /// <summary>Plan 725: the warp keys of the flight (as bound in the key settings) work in the station too (the hub's <c>PollHubWarpKeys</c>, plan 1575).</summary>
    private void PollStationWarpKeys() => PollHubWarpKeys(true);
}
