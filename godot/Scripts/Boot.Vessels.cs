// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using System.IO;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The part of <see cref="Boot"/> that is about the flight's other vessels and its end (plan 286): the flight report that opens when the controlled craft is lost and the ways out of it,
/// the force-vector overlay's toggle, and the docking tool's "orbit pair" fixture.
/// </summary>
public partial class Boot
{
    /// <summary>The flight report, or null while none is open. The session is not stepped while it is.</summary>
    public FlightReportView? OpenFlightReportWindow => _report;

    /// <summary>The other vessels drawn (the harness counts them and reads their nodes).</summary>
    public OtherVesselNodes? OtherVessels => _others;

    /// <summary>The force-vector overlay (the harness reads its arrows).</summary>
    public ForceOverlayNodes? ForceOverlay => _forces;

    /// <summary>The point the camera orbits now, in the Godot world (zero for the controlled vessel).</summary>
    public Vector3 CameraFocusTarget => _focusTarget;

    /// <summary>The scene origin's world: the controlled vessel's root (the harness reads where a vessel is drawn against it).</summary>
    public Node3D? ControlledRoot => _vessel?.Root;

    /// <summary>The flight menu's "Revert to launch" went through (the harness reads it).</summary>
    public int RevertCount { get; private set; }

    // ---- the force-vector overlay ------------------------------------------------------------------------------------------------

    /// <summary>F10: shows or hides the force arrows and their note.</summary>
    public void ToggleForceOverlay()
    {
        if (_forces is null)
            return;
        _forces.Visible = !_forces.Visible;
        if (_hud?.ForceNote is { } note)
            note.Visible = _forces.Visible;
        GD.Print($"[Periapsis.Godot] force vector overlay {(_forces.Visible ? "ON" : "OFF")}");
    }

    // ---- the flight report -------------------------------------------------------------------------------------------------------

    /// <summary>Opens the report once for each flight end the session raises (a destroyed craft, a lost command part).</summary>
    private void PollFlightEnd()
    {
        if (_session is null || _session.FlightEndSerial == _flightEndShown)
            return;
        _flightEndShown = _session.FlightEndSerial;
        if (_session.LastFlightEnd is { } ended)
            OpenFlightReport(ended);
    }

    /// <summary>Opens the flight report for a flight end. The session stops stepping until it is closed.</summary>
    public void OpenFlightReport(FlightEndedEvent ended)
    {
        if (_modalLayer is null || _session is null)
            return;
        CloseFlightReport();
        var content = FlightReportModel.Build(ended, FromRunway());
        _report = new FlightReportView(content, RevertToLaunch, RevertToBuilding, ReportToHub, CloseFlightReport);
        _modalLayer.AddChild(_report);
        GD.Print($"[Periapsis.Godot] flight report: {content.Title}: {content.Cause}");
    }

    /// <summary>Closes the report and lets the flight go on (the Continue button, and every way out).</summary>
    public void CloseFlightReport()
    {
        if (_report is null)
            return;
        _modalLayer!.RemoveChild(_report);
        _report.QueueFree();
        _report = null;
    }

    /// <summary>Plan 310: the revert site is the shared <see cref="RevertRule"/>: the site saved with the flight, else the pad.</summary>
    private bool FromRunway() => RevertRule.FromRunway(_session?.PrimaryLaunchSite, SpawnSite.Pad);

    /// <summary>The report's "Revert to pad" or "Revert to runway": the craft of this flight is launched again at its site, as a hub launch does.</summary>
    private void RevertToLaunch()
    {
        CloseFlightReport();
        if (!RevertRule.TryResolve(_session?.CraftSource, _session?.PrimaryLaunchSite, SpawnSite.Pad, File.Exists, out var target, out var reason))
        {
            _hud?.Messages?.Show(reason!);
            return;
        }
        var path = target.CraftPath;
        var runway = target.Site == SpawnSite.Runway;
        var entry = new CraftListEntry(Path.GetFileNameWithoutExtension(path), path, CraftSource.Game, runway ? CraftFacility.Sph : CraftFacility.Vab, DateTime.UtcNow);
        LaunchFromHub(entry, runway ? SpawnSite.Runway : SpawnSite.Pad);
        RevertCount++;
    }

    /// <summary>The report's "Revert to VAB" or "Revert to SPH": the flight is kept behind the hub and the building's vessel editor opens.</summary>
    private void RevertToBuilding()
    {
        CloseFlightReport();
        ReturnToHub();
        if (_hubActive)
            OpenEditor(FromRunway() ? CraftFacility.Sph : CraftFacility.Vab);
    }

    private void ReportToHub()
    {
        CloseFlightReport();
        ReturnToHub();
    }

    // ---- the docking fixture -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The docking tool's "orbit pair": two copies of the docking craft (the active game's <c>dock.craft</c>, else the craft of this flight) in a 100 km circular orbit, 40 m apart, the
    /// second targeted, RCS on. The flight's vessels are replaced; the scene starts over for the new craft as a hub launch does.
    /// </summary>
    public bool SpawnDockingPair()
    {
        if (_session is null || _boot?.PartCatalogue is not { } catalogue)
            return false;
        var slug = ActiveGameSlug;
        var vab = slug is null ? null : GameFolderOrOpen().ShipsVabPath(slug);
        var path = OrbitalSpawnCraft.Resolve(vab, LastLaunchedCraft ?? _session.CraftSource);
        if (path is null)
        {
            _hud?.Messages?.Show("Docking pair: no dock.craft in the game's Ships/VAB and no craft to copy");
            return false;
        }
        return SpawnDockingPair(path);
    }

    /// <summary>Spawns the docking pair from a craft file (the harness gives its own).</summary>
    public bool SpawnDockingPair(string path)
    {
        if (_session is null || _boot?.PartCatalogue is not { } catalogue)
            return false;
        if (!_session.TrySpawnOrbitalDockingPair(path, catalogue, _boot.ResourceDensities))
        {
            _hud?.Messages?.Show("Docking pair: the spawn failed for " + Path.GetFileName(path));
            return false;
        }
        LastLaunchedCraft = path;
        _siteName = "orbit";
        _vessel!.Invalidate();
        _smoke?.Clear();
        _rcsPuffs?.Clear();
        _input?.Reset();
        if (_input is not null)
            _input.FocusIndex = DemoFreePlaySession.PrimaryVesselIndex;
        _session.Frozen = false;
        if (_hubActive)
            LeaveHub();
        _camera!.Distance = 30.0;
        GD.Print($"[Periapsis.Godot] docking pair spawned from {Path.GetFileName(path)}: {_session.VesselCount} vessel(s), target {_session.TargetVesselIndex}, UT {_session.UniversalTime.ToString("F1", CultureInfo.InvariantCulture)}");
        return true;
    }
}
