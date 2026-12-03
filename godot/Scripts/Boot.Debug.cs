// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The debug window's place in the flight (plan 332): Alt+F12 (or the settings window's button) opens <see cref="DebugWindow"/> over the flight, and its two placements act
/// on the active craft through the session's <c>DebugSetCircularOrbit</c> and <c>DebugLandOnSurface</c>. After a placement the nodes that were calibrated to where the craft
/// was (the ground plane, the smoke and puffs behind it) start over, as after a launch from the hub.
/// </summary>
public partial class Boot
{
    private DebugWindow? _debugWindow;
    private CanvasLayer? _debugLayer;

    /// <summary>Plan 1715: the debug window's "Show solar rays" toggle. Session only (not saved); off, the flight computes and draws nothing for it.</summary>
    private bool _showSolarRays;
    private SolarRayOverlay? _solarRayOverlay;
    private double _solarRayClock;

    /// <summary>Plan 1715: the rays are redrawn this often (seconds of real time); the panels turn slowly, so 10 Hz reads as live.</summary>
    private const double SolarRayRedrawSeconds = 0.1;

    /// <summary>
    /// Plan 1715: draws each solar panel's shade rays on the active craft while the debug window's toggle is on (the same drawing as the harness's solar-shade
    /// scenario). Off, it only checks the flag, and clears the rays once when they were drawn.
    /// </summary>
    private void UpdateSolarRays(double delta)
    {
        if (!_showSolarRays || _session is null || _hubActive || _session.Frozen || _vessel?.Root is not { } root || !GodotObject.IsInstanceValid(root)
            || _session.World.Vessels.Count <= DemoFreePlaySession.PrimaryVesselIndex)
        {
            if (_solarRayOverlay is { Drawn: true } drawn && GodotObject.IsInstanceValid(drawn.Node))
                drawn.Clear();
            return;
        }
        _solarRayClock -= delta;
        if (_solarRayClock > 0.0)
            return;
        _solarRayClock = SolarRayRedrawSeconds;
        if (_solarRayOverlay is { } old && !GodotObject.IsInstanceValid(old.Node))
            _solarRayOverlay = null; // its root was freed (a new craft): a new overlay under the new root
        _solarRayOverlay ??= new SolarRayOverlay();
        _solarRayOverlay.AttachTo(root);
        _solarRayOverlay.Draw(_session.PanelShadeRays(SolarRayOverlay.RayLength), _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts,
            _session.PrimaryCentreOfMassBodyFrame);
    }

    /// <summary>The debug window, or null while it is closed.</summary>
    public DebugWindow? OpenDebugWindow => _debugWindow;

    /// <summary>True while a number is being typed in the debug window: the flight keys are not read then.</summary>
    private bool DebugTyping => (_debugWindow is { } window && window.TypingInField) || _hud?.Manoeuvre?.TypingInField == true;

    /// <summary>Opens the debug window when it is closed and closes it when it is open (Alt+F12).</summary>
    public void ToggleDebugWindow()
    {
        if (_debugWindow is null)
            OpenDebug();
        else
            CloseDebug();
    }

    /// <summary>Opens the debug window (the settings window closes first when it is what asked).</summary>
    public void OpenDebug()
    {
        if (_debugWindow is not null || _session is null)
            return;
        if (_debugLayer is null)
        {
            _debugLayer = new CanvasLayer { Layer = 40, Name = "DebugLayer" };
            AddChild(_debugLayer);
        }
        var session = _session;
        _debugWindow = new DebugWindow(new DebugActions(
            () => session.DebugBodies().Select(b => (b.Id, DemoFreePlaySession.DebugBodyName(b))).ToList(),
            (body, altitude, allowUnsafe) => AfterDebugPlacement(session.DebugSetCircularOrbit(body, altitude, out var message, allowUnsafe), message),
            (body, latitude, longitude) => AfterDebugPlacement(session.DebugLandOnSurface(body, latitude, longitude, out var message), message),
            DescribeActiveCraft,
            () => session.TryPrimaryPhys(out _, out var current) ? current.Id : -1,
            DebugSites,
            id => session.CurrentScienceSubjectText(id),
            () => session.ScienceExperiments is { } catalogue
                ? catalogue.All.Select(e => (e.Id, e.Title)).ToList()
                : new List<(string Id, string Title)>(),
            new DebugCareerActions(() => session.TechEnabled, points => session.AddSciencePoints(points), () => session.UnlockAllTech(), session.FundsActive ? amount => session.AddFunds(amount) : null, session.FacilityLimitsActive ? () => session.UpgradeAllFacilities() : null,
                session.ReputationActive ? amount => session.AddReputation(amount) : null, session.ContractsActive ? () => session.RefreshContractOffers() : null),
            () => session.CommNetReadout(DemoFreePlaySession.PrimaryVesselIndex),
            session.Facilities is { } levels
                ? new DebugFacilityActions(
                    () => Periapsis.Sim.Career.FacilityBuildings.All.Select(b => (b, HubFacilityRules.DisplayName(b), levels.LevelOf(b))).ToList(),
                    (building, level) => levels.DebugSetLevel(building, level), levels.MaxLevelOf)
                : null,
            session.Cheats,
            SolarRaysOn: () => _showSolarRays,
            SetSolarRays: on => _showSolarRays = on));
        _debugWindow.CloseRequested += CloseDebug;
        _debugLayer.AddChild(_debugWindow);
        if (_debugWindow.Moved)
            _debugWindow.ApplyAnchor();
        else
            _debugWindow.Position = new Vector2(UiTheme.Px(UiTheme.Margin), UiTheme.Px(UiTheme.Margin * 3));
        GD.Print("[Periapsis.Godot] debug window opened");
    }

    /// <summary>Closes the debug window.</summary>
    public void CloseDebug()
    {
        if (_debugWindow is null)
            return;
        _debugLayer!.RemoveChild(_debugWindow);
        _debugWindow.QueueFree();
        _debugWindow = null;
    }

    private (bool Ok, string Message) AfterDebugPlacement(bool ok, string message)
    {
        if (ok)
        {
            // What was calibrated to where the craft was: the ground plane, the effects trailing it, the keys' memory.
            _smoke?.Clear();
            _jetTrails?.Clear();
            _rcsPuffs?.Clear();
            _ground?.Reset();
            _input?.Reset();
        }
        GD.Print($"[Periapsis.Godot] debug placement: {(ok ? "ok" : "refused")}: {message}");
        return (ok, message);
    }

    /// <summary>"Craft name: Landed on Body" or "Flying, 85.2 km above Body", or "no craft in flight" (the hub, a crashed craft, a crew member).</summary>
    private string DescribeActiveCraft()
    {
        if (_session is null || _session.Frozen || _hubActive || _session.World.Vessels.Count <= DemoFreePlaySession.PrimaryVesselIndex
            || !_session.TryPrimaryPhys(out var phys, out var body))
            return "No craft in flight.";
        var name = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name;
        var bodyName = DemoFreePlaySession.DebugBodyName(body);
        var altitude = (body.EquatorialRadius is { } radius ? phys.Position.Magnitude - radius : phys.Position.Magnitude) / 1000.0;
        var where = _session.IsCrashed ? "crashed on " + bodyName
            : _session.IsLanded ? "landed on " + bodyName
            : altitude.ToString("F1", CultureInfo.InvariantCulture) + " km above " + bodyName;
        return string.IsNullOrEmpty(name) ? where : name + ": " + where;
    }

    /// <summary>Alt+F12: reads the key event; true when it was the debug window's key.</summary>
    private bool HandleDebugKey(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false, AltPressed: true } key
            || (key.Keycode != Key.F12 && key.PhysicalKeycode != Key.F12))
            return false;
        ToggleDebugWindow();
        GetViewport().SetInputAsHandled();
        return true;
    }
}
