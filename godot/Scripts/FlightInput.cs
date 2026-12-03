// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// One frame of player input, as the keyboard gives it (plan 268): the keys held, and the edges (pressed this frame). The keyboard reader fills
/// it; the harness fills it by hand, so a scripted flight goes through exactly the code a player's keys do.
/// </summary>
public struct FlightKeyState
{
    // Held.
    public bool ThrottleUp, ThrottleDown;
    public bool PitchNoseDown, PitchNoseUp, YawPositive, YawNegative, RollPositive, RollNegative;
    public bool TranslateRightPositive, TranslateRightNegative, TranslateUpPositive, TranslateUpNegative;
    public bool TranslateForwardPositive, TranslateForwardNegative;
    public bool Brake;

    /// <summary>Plan 375: the A/D keys' held state whatever the layout (the wheels steer from them).</summary>
    public bool SteerPositive, SteerNegative;

    /// <summary>Plan 358: the person's own keys (the original's EVA_* actions, with the turn and strafe pairs swapped by plan 362: W/S, Q/E strafe, A/D turn, Shift/Ctrl, Space), held; read as the craft's flight keys are not while a person is outside.</summary>
    public bool EvaForward, EvaBack, EvaLeft, EvaRight, EvaYawLeft, EvaYawRight, EvaUp, EvaDown, EvaJump;

    /// <summary>Plan 375: the custom action groups pressed this frame (keys 1 to 9 and 0), bit n-1 for Custom n, and the abort key (Backspace).</summary>
    public uint CustomGroups;
    public bool Abort;

    // Pressed this frame.
    public bool ThrottleMax, ThrottleCut, Stage, ToggleRcs, ToggleStabilityAssist, Gear, Lights, WarpFaster, WarpSlower, WarpReset;

    /// <summary>Plan 436 (as the original): Alt is down with the warp keys, so they walk the physics rates; without it they walk the on-rails rates only.</summary>
    public bool WarpPhysics;

    /// <summary>Plan 285: the crew keys (go outside, board, plant a flag, take control, the person's parachute, grab or let go of a ladder), pressed this frame.</summary>
    public bool GoOutside, Board, PlantFlag, TakeControl, EvaChute, GrabLadder;

    /// <summary>Plan 358: the jetpack key (R), pressed this frame.</summary>
    public bool ToggleJetpack;

    /// <summary>Plan 395: the person's headlamp key (U), pressed this frame.</summary>
    public bool ToggleLamp;

    /// <summary>
    /// Plan 286: the docking and focus keys, pressed this frame: cycle the target (Y) or clear it (Shift+Y), dock with the target (Enter), and focus the camera on the next or
    /// previous vessel ([ and ]) or on the controlled one (0).
    /// </summary>
    public bool CycleTarget, ClearTarget, FocusNext, FocusPrevious, FocusPrimary;

    /// <summary>Plan 286: the force-vector overlay's key (F10), pressed this frame.</summary>
    public bool ToggleForceOverlay;

    /// <summary>
    /// Plan 308: the flight camera keys of the shared bindings. Pressed this frame: Tab (<see cref="CycleFocus"/>) or Shift+Tab (<see cref="CycleFocusBack"/>) walk the focus through the bodies,
    /// the craft and none; Backspace clears it; V (<see cref="CycleViewMode"/>) or Shift+V (<see cref="CycleViewModeBack"/>) step the view mode. Held: PageUp and PageDown zoom.
    /// </summary>
    public bool CycleFocus, CycleFocusBack, ClearFocus, CycleViewMode, CycleViewModeBack, ZoomIn, ZoomOut;

    /// <summary>Plan 403: the first-person view key (C), pressed this frame: external, each occupied seat in turn, external.</summary>
    public bool CycleIva;

    /// <summary>True when any key is held or pressed.</summary>
    public readonly bool Any =>
        ThrottleUp || ThrottleDown || PitchNoseDown || PitchNoseUp || YawPositive || YawNegative || RollPositive || RollNegative
        || TranslateRightPositive || TranslateRightNegative || TranslateUpPositive || TranslateUpNegative
        || TranslateForwardPositive || TranslateForwardNegative || Brake || SteerPositive || SteerNegative
        || CustomGroups != 0 || Abort || ThrottleMax || ThrottleCut || Stage || ToggleRcs || ToggleStabilityAssist || Gear || Lights || WarpFaster || WarpSlower || WarpReset
        || GoOutside || Board || PlantFlag || TakeControl || EvaChute || GrabLadder || ToggleJetpack || ToggleLamp
        || EvaForward || EvaBack || EvaLeft || EvaRight || EvaYawLeft || EvaYawRight || EvaUp || EvaDown || EvaJump
        || CycleTarget || ClearTarget || FocusNext || FocusPrevious || FocusPrimary || ToggleForceOverlay
        || CycleFocus || CycleFocusBack || ClearFocus || CycleViewMode || CycleViewModeBack || ZoomIn || ZoomOut || CycleIva;
}

/// <summary>
/// Keyboard → <see cref="FlightControls"/>, with the keys of the shared controls settings (plan 273: the player's overrides, else the defaults of
/// <c>InputActionCatalog</c>, through <see cref="KeyBindings"/>). Only the key
/// reading lives here: the throttle ramp, attitude rates, translate axes and warp ladder come from the shared
/// <see cref="FlightInputRules"/> (plan 259), the same code the Unity host calls. <see cref="Apply(in FlightKeyState, double)"/> takes the keys
/// as data, so the harness's ascent flies through the same path (plan 268).
/// </summary>
/// <remarks>
/// Default bindings (action → key): W/S pitch nose down/up, A/D yaw, Q/E roll, Shift/Ctrl throttle up/down, Z max, X cut,
/// Space stage, B brake, R toggle RCS, T toggle stability assist, G toggle the landing gear, H/N J/L I/K translate, . , / warp faster/slower/reset.
/// </remarks>
public sealed class FlightInput
{
    private readonly DemoFreePlaySession _session;
    private readonly Action<string> _log;
    private readonly Dictionary<string, bool> _previous = new();
    private KeyBindings _bindings;
    private double _throttle;
    private double _warp = TimeWarp.DefaultRate;

    public FlightInput(DemoFreePlaySession session, Action<string> log, KeyBindings? bindings = null)
    {
        _session = session;
        _log = log;
        _bindings = bindings ?? new KeyBindings(null);
        _throttle = session.CurrentControls.Throttle;
    }

    /// <summary>Plan 436: reads the "Fine low throttle" setting each frame (default on when not wired).</summary>
    public Func<bool>? FineLowThrottle { get; set; }

    /// <summary>The keys read from now on (the settings changed). Held-key memory is kept, so a key already down does not read as pressed again.</summary>
    public KeyBindings Bindings
    {
        get => _bindings;
        set => _bindings = value;
    }

    /// <summary>Starts from the session's own throttle and the unwarped rate again (a new flight began in the same session, plan 273).</summary>
    public void Reset()
    {
        _throttle = _session.CurrentControls.Throttle;
        _warp = TimeWarp.DefaultRate;
        RefusedRate = null;
    }

    /// <summary>The warp rate the next step runs at (already clamped by the session).</summary>
    public double Warp => _warp;

    /// <summary>
    /// A rate the session refused (clamped to something lower) at the last request, or null: shown by the warp bar for
    /// <see cref="Ui.UiTheme.WarpRefusedShownSeconds"/>, then cleared. A later accepted request clears it at once.
    /// </summary>
    public double? RefusedRate { get; private set; }

    private double _refusedAge;

    /// <summary>Ages the refused-rate memory by <paramref name="dt"/> seconds (the harness calls it; <see cref="Apply"/> does too).</summary>
    public void AgeRefusal(double dt)
    {
        _refusedAge += dt;
        if (RefusedRate is not null && _refusedAge >= Ui.UiTheme.WarpRefusedShownSeconds)
            RefusedRate = null;
    }

    /// <summary>
    /// Plan 384 (the map path menu, "Warp here"): warps toward <paramref name="universalTime"/> at the highest rate the session allows, easing down so the time is not passed
    /// (the session's <c>WarpTargetUt</c>). A refusal (too low to warp, a node due first) shows as a refused rate, as for the bar.
    /// </summary>
    public void WarpToUt(double universalTime)
    {
        _session.SetWarpTarget(universalTime);
        if (_session.WarpTargetUt is null)
            return;
        var top = TimeWarp.Steps[^1];
        _warp = _session.ClampWarpRate(top);
        RefusedRate = null;
        if (_warp <= 1.0 + 1e-9 && _session.WarpTargetUt is not null)
        {
            _session.CancelWarpTarget();
            RefusedRate = top;
            _refusedAge = 0;
            _session.PostWarpRefusalToast();
        }
    }

    /// <summary>
    /// A click on the warp bar (plan 267): asks for <paramref name="rate"/>. The session's own rule (<c>ClampWarpRate</c>) decides what comes
    /// back; when that is lower than asked, the request is remembered as refused. The same path the keys take, so the bar adds no rule.
    /// </summary>
    public void RequestWarp(double rate)
    {
        _warp = _session.ClampWarpRate(rate);
        if (_warp < rate - 1e-9)
        {
            RefusedRate = rate;
            _refusedAge = 0;
            _session.PostWarpRefusalToast();
        }
        else
        {
            RefusedRate = null;
        }
    }

    /// <summary>
    /// The vessel the camera is focused on (plan 286): 0, the controlled vessel, unless the focus keys moved it. While it is not the controlled vessel the craft's controls are
    /// not applied (the Unity host's rule: a burn needs the camera on the craft), and the take-control key acts on it. The boot node sets it back to 0 when control moves.
    /// </summary>
    public int FocusIndex
    {
        get => _focusIndex;
        set
        {
            _focusIndex = value;
            if (value >= 0)
                FocusBodyId = -1;
        }
    }

    private int _focusIndex;

    /// <summary>Plan 308: the body the camera is focused on (its id), or -1 while it is on a craft or on nothing. A body focus has <see cref="FocusIndex"/> -1.</summary>
    public int FocusBodyId { get; set; } = -1;

    /// <summary>The camera focus as the shared rule reads it (plan 308): a craft, a body, or none.</summary>
    public MapCameraRules.CameraFocus Focus
    {
        get => new(FocusIndex, FocusBodyId);
        set
        {
            _focusIndex = value.VesselIndex;
            FocusBodyId = value.VesselIndex >= 0 ? -1 : value.BodyId;
        }
    }

    /// <summary>Plan 403: the first-person view's step (<c>Iva/IvaView.Cycle</c>); returns a message to say when there is nothing to see. The boot node sets it.</summary>
    public Func<string?>? CycleIva { get; set; }

    /// <summary>True while the map takes the camera keys (Tab walks its own focus there, and V is left alone); null reads as false. The boot node sets it.</summary>
    public Func<bool>? CameraKeysBlocked { get; set; }

    /// <summary>Plan 575: the camera's view direction in the sim's inertial frame, or null; read each frame for a person going outside. The boot node sets it.</summary>
    public Func<Periapsis.Sim.Math.Vec3?>? CameraForward { get; set; }

    /// <summary>Plan 575: the camera's up in the sim's inertial frame, or null.</summary>
    public Func<Periapsis.Sim.Math.Vec3?>? CameraUp { get; set; }

    /// <summary>The zoom the keys ask for this frame: -1 in (PageUp), +1 out (PageDown), 0 neither or both. The boot node turns it into a distance change.</summary>
    public double ZoomDirection { get; private set; }

    /// <summary>The zoom the keys asked for, once: reads <see cref="ZoomDirection"/> and clears it, so a frame that reads no keys (the settings are open) does not keep zooming.</summary>
    public double TakeZoomDirection()
    {
        var direction = ZoomDirection;
        ZoomDirection = 0.0;
        return direction;
    }

    /// <summary>Plan 360: true while the controlled craft uses the plane layout (A/D roll, Q/E yaw); null reads as false. The boot node sets it.</summary>
    public Func<bool>? SwapRollYaw { get; set; }

    /// <summary>Called when the force-overlay key is pressed (the boot node shows or hides the overlay); null ignores it.</summary>
    public Action? ForceOverlayToggle { get; set; }

    /// <summary>Where a message for the player goes (the gear key's refusal); null drops it.</summary>
    public Action<string>? Message { get; set; }

    /// <summary>Plan 436: the warp keys of a frame with no craft control (a crew member, another vessel in focus).</summary>
    private void StepWarpKeys(in FlightKeyState keys) =>
        WarpRequest(FlightInputRules.NextWarp(_warp, keys.WarpFaster, keys.WarpSlower, keys.WarpReset, keys.WarpPhysics), keys);

    /// <summary>
    /// Plan 436: applies the rate the keys asked for. A key press goes through <see cref="RequestWarp"/> (a rate the session refuses, such as on-rails warp in the atmosphere, is
    /// shown as refused and the rate falls to what is allowed, never silently to a physics rate); with no key the held rate is only clamped.
    /// </summary>
    private void WarpRequest(double requested, in FlightKeyState keys)
    {
        if (keys.WarpFaster || keys.WarpSlower || keys.WarpReset)
        {
            var before = _warp;
            // A plain faster key that asks for an on-rails rate the session will not give keeps the present rate instead of dropping.
            if (requested > TimeWarp.PhysicsMaxRate && _session.ClampWarpRate(requested) < requested - 1e-9 && before <= requested)
            {
                RefusedRate = requested;
                _refusedAge = 0;
                _session.PostWarpRefusalToast();
                _warp = _session.ClampWarpRate(before);
                return;
            }
            RequestWarp(requested);
            return;
        }
        // Plan 830: a pending "warp here" re-reads the limits every frame (the rate climbs when an altitude limit lifts); a held rate the limits now cut (an engine lit
        // at 10x) says why.
        var held = _warp;
        _warp = _session.WarpTowardTargetRate(requested);
        if (_warp < held - 1e-9 && _session.WarpTargetUt is null)
            _session.PostWarpRefusalToast();
    }

    /// <summary>Reads the keyboard this frame and sets the session's controls and warp. Call once per frame before the step.</summary>
    /// <param name="dt">Wall-clock frame time in seconds (ramp rate).</param>
    public void Apply(double dt)
    {
        Claim = ExternalModules.Provider?.InputClaim();
        Apply(ReadKeyboard(), dt);
    }

    /// <summary>The keys as they are this frame. Reads every edge key once, so call it once per frame.</summary>
    private FlightKeyState ReadKeyboard()
    {
        var swap = SwapRollYaw?.Invoke() ?? false;
        var keys = new FlightKeyState
        {
        ThrottleUp = Held("flight.throttle_up"),
        ThrottleDown = Held("flight.throttle_down"),
        ThrottleMax = Edge("flight.throttle_max"),
        ThrottleCut = Edge("flight.throttle_cut"),
        PitchNoseDown = Held("flight.pitch_nose_down"),
        PitchNoseUp = Held("flight.pitch_nose_up"),
        // Plan 360: in a plane the yaw actions' keys roll and the roll actions' keys yaw (the actions swap, so a rebound key follows).
        YawPositive = Held(swap ? "flight.roll_positive" : "flight.yaw_positive"),
        YawNegative = Held(swap ? "flight.roll_negative" : "flight.yaw_negative"),
        RollPositive = Held(swap ? "flight.yaw_positive" : "flight.roll_positive"),
        RollNegative = Held(swap ? "flight.yaw_negative" : "flight.roll_negative"),
        TranslateRightPositive = Held("flight.translate_right_positive"),
        TranslateRightNegative = Held("flight.translate_right_negative"),
        TranslateUpPositive = Held("flight.translate_up_positive"),
        TranslateUpNegative = Held("flight.translate_up_negative"),
        TranslateForwardPositive = Held("flight.translate_forward_positive"),
        TranslateForwardNegative = Held("flight.translate_forward_negative"),
        Brake = Held("flight.brake"),
        SteerPositive = Held("flight.yaw_positive"),
        SteerNegative = Held("flight.yaw_negative"),
        // Edge keys are read once per frame each; the warp pair and the reset pair use non-short-circuit | for that.
        WarpFaster = Edge("flight.warp_faster") | Edge("flight.warp_faster_alt"),
        WarpSlower = Edge("flight.warp_slower"),
        WarpReset = Edge("flight.warp_reset") | Edge("flight.warp_reset_alt"),
        WarpPhysics = Input.IsPhysicalKeyPressed(Key.Alt),
        ToggleRcs = Edge("flight.toggle_rcs"),
        ToggleStabilityAssist = Edge("flight.toggle_stability_assist"),
        Gear = Edge("flight.gear"),
        Lights = Edge("flight.lights"),
        Stage = Edge("flight.stage"),
        GoOutside = Edge("crew.go_outside"),
        Board = Edge("crew.board"),
        PlantFlag = Edge("crew.plant_flag"),
        TakeControl = Edge("crew.take_control"),
        EvaChute = Edge("crew.eva_chute"),
        GrabLadder = Edge("crew.grab_ladder"),
        ToggleJetpack = Edge("crew.toggle_jetpack"),
        ToggleLamp = Edge("crew.eva_lamp"),
        EvaForward = Held("crew.eva_forward"),
        EvaBack = Held("crew.eva_back"),
        EvaLeft = Held("crew.eva_left"),
        EvaRight = Held("crew.eva_right"),
        EvaYawLeft = Held("crew.eva_yaw_left"),
        EvaYawRight = Held("crew.eva_yaw_right"),
        EvaUp = Held("crew.eva_up"),
        EvaDown = Held("crew.eva_down"),
        EvaJump = Held("crew.eva_jump"),
        FocusNext = Edge("camera.cycle_craft_next"),
        FocusPrevious = Edge("camera.cycle_craft_previous"),
        FocusPrimary = Edge("camera.focus_primary_craft"),
        ToggleForceOverlay = Edge("debug.toggle_force_overlay") && !Input.IsPhysicalKeyPressed(Key.Alt), // plan 332: Alt+F12 is the debug window's
        };
        // Plan 375: the custom action groups (1 to 9, 0) and abort. Every key is read each frame (no short-circuit), so none is lost to an earlier one.
        for (var n = 1; n <= 10; n++)
            if (Edge("flight.action_group_" + n.ToString("00")))
                keys.CustomGroups |= 1u << (n - 1);
        keys.Abort = Edge("flight.abort");
        // The cycle-target key clears the target with Shift held (the Unity host's rule); the edge is read once.
        var cycle = Edge("flight.cycle_target");
        var shift = Input.IsPhysicalKeyPressed(Key.Shift);
        keys.CycleTarget = cycle && !shift;
        keys.ClearTarget = cycle && shift;
        // Plan 308: the flight camera keys; Shift reverses the two cycles.
        var focusKey = Edge("camera.cycle_focus");
        keys.CycleFocus = focusKey && !shift;
        keys.CycleFocusBack = focusKey && shift;
        keys.ClearFocus = Edge("camera.clear_focus");
        var viewKey = Edge("camera.cycle_view_mode");
        keys.CycleViewMode = viewKey && !shift;
        keys.CycleViewModeBack = viewKey && shift;
        keys.ZoomIn = Held("camera.zoom_in");
        keys.ZoomOut = Held("camera.zoom_out");
        keys.CycleIva = Edge("camera.cycle_iva");
        return keys;
    }

    /// <summary>Sets the session's controls and warp from one frame of keys. The keyboard path and the harness both come through here.</summary>
    /// <param name="keys">The keys this frame.</param>
    /// <param name="dt">Frame time in seconds (ramp rate).</param>
    public void Apply(in FlightKeyState keys, double dt)
    {
        AgeRefusal(dt);

        if (keys.ToggleForceOverlay)
            ForceOverlayToggle?.Invoke();

        // Plan 286: the dock key, then the focus keys (the focus falls back to the controlled vessel when the vessel it was on is gone: docked, destroyed).
        var vesselCount = _session.World.Vessels.Count;
        if (FocusIndex >= vesselCount)
            FocusIndex = DemoFreePlaySession.PrimaryVesselIndex;
        if (keys.FocusPrimary)
            Focus = MapCameraRules.CameraFocus.OnCraft(DemoFreePlaySession.PrimaryVesselIndex);
        if (keys.FocusNext)
            Focus = MapCameraRules.CameraFocus.OnCraft(Math.Max(0, VesselFocusRules.NextCraft(FocusIndex, +1, vesselCount)));
        if (keys.FocusPrevious)
            Focus = MapCameraRules.CameraFocus.OnCraft(Math.Max(0, VesselFocusRules.NextCraft(FocusIndex, -1, vesselCount)));

        // Plan 308: the flight camera keys, the shared cycle (bodies, craft, none) and the shared view-mode step; while the map is shown it has its own Tab and V waits.
        ZoomDirection = 0.0;
        if (CameraKeysBlocked?.Invoke() != true)
        {
            if (keys.CycleFocus || keys.CycleFocusBack)
            {
                var bodyIds = new List<int>(_session.World.Bodies.Count);
                foreach (var body in _session.World.Bodies)
                    bodyIds.Add(body.Id);
                Focus = MapCameraRules.CycleFocus(Focus, keys.CycleFocusBack ? -1 : +1, bodyIds, vesselCount);
            }
            if (keys.ClearFocus)
                Focus = MapCameraRules.CameraFocus.None;
            if (keys.CycleViewMode || keys.CycleViewModeBack)
                _session.CycleViewMode(keys.CycleViewModeBack ? -1 : +1);
            if (keys.CycleIva && CycleIva?.Invoke() is { } ivaMessage)
                Message?.Invoke(ivaMessage);
            ZoomDirection = (keys.ZoomOut ? 1.0 : 0.0) - (keys.ZoomIn ? 1.0 : 0.0);
        }

        // Plan 285: the crew keys and, with a person outside controlled, their own controls (the shared rules; the Unity host calls the same). The craft's controls
        // are then not applied (a person has no throttle or staging); only the warp keys still count.
        // Plan 575: the camera's heading for a person stepping out (the forward is -Z of the camera, so sim = (x, -z, y) of that: (-bx, bz, -by) with b = basis Z).
        _session.EvaCameraForward = CameraForward?.Invoke();
        _session.EvaCameraUp = CameraUp?.Invoke();
        var crew = CrewInputRules.Apply(_session, new CrewKeyFrame
        {
            GoOutsidePressed = keys.GoOutside,
            BoardPressed = keys.Board,
            PlantFlagPressed = keys.PlantFlag,
            TakeControlPressed = keys.TakeControl,
            EvaChutePressed = keys.EvaChute,
            GrabLadderPressed = keys.GrabLadder,
            ToggleJetpackPressed = keys.ToggleJetpack,
            ToggleLampPressed = keys.ToggleLamp,
            EvaForwardHeld = keys.EvaForward,
            EvaBackHeld = keys.EvaBack,
            EvaLeftHeld = keys.EvaLeft,
            EvaRightHeld = keys.EvaRight,
            EvaYawLeftHeld = keys.EvaYawLeft,
            EvaYawRightHeld = keys.EvaYawRight,
            EvaUpHeld = keys.EvaUp,
            EvaDownHeld = keys.EvaDown,
            EvaJumpHeld = keys.EvaJump,
            PitchNoseDownHeld = keys.PitchNoseDown,
            PitchNoseUpHeld = keys.PitchNoseUp,
            YawPositiveHeld = keys.YawPositive,
            YawNegativeHeld = keys.YawNegative,
            ThrottleUpHeld = keys.ThrottleUp,
            ThrottleDownHeld = keys.ThrottleDown,
            TranslateUpPositiveHeld = keys.TranslateUpPositive,
            TranslateUpNegativeHeld = keys.TranslateUpNegative,
            TranslateRightPositiveHeld = keys.TranslateRightPositive,
            TranslateRightNegativeHeld = keys.TranslateRightNegative,
            RollPositiveHeld = keys.RollPositive,
            RollNegativeHeld = keys.RollNegative,
        }, focusVesselIndex: FocusIndex);
        foreach (var message in crew.Messages)
        {
            Message?.Invoke(message);
            _log("[Periapsis.Godot] " + message);
        }
        if (crew.BlockCraftControls)
        {
            _brakeDown = false;
            // Plan 583: B boards (crew.board) and brakes (flight.brake). The press that boarded is still down on the next frame, now a craft frame, and its release within
            // BrakeTapSeconds read as a tap that toggled the latch off. A key down while the craft's controls are blocked belongs to the crew action until it is released.
            _brakeSwallowed = keys.Brake;
            StepWarpKeys(keys);
            return;
        }

        // Plan 286: with the camera on another vessel the craft is not flown (throttle off, no staging), and the target keys wait, as in the Unity host.
        if (FocusIndex != DemoFreePlaySession.PrimaryVesselIndex)
        {
            _brakeDown = false;
            StepWarpKeys(keys);
            _throttle = 0.0;
            _session.SetControls(new FlightControls(0, _session.CurrentControls.Attitude));
            return;
        }
        if (keys.ClearTarget)
            _session.ClearTarget();
        else if (keys.CycleTarget)
            _session.CycleTarget();

        // Plan 375: every group key goes through the one trigger (the rules, the refusals and the state live in the session).
        if (keys.ToggleRcs)
            Fire(ActionGroupFlags.RCS, r => "RCS " + (r.State ? "enabled" : "disabled"));
        if (keys.ToggleStabilityAssist)
            Fire(ActionGroupFlags.SAS, r => "Stability assist " + (r.State ? "enabled" : "disabled"));
        if (keys.Gear)
            Fire(ActionGroupFlags.Gear, r => "Gear " + (r.State ? "down" : "up"));
        if (keys.Lights)
            Fire(ActionGroupFlags.Light, r => "Lights " + (r.State ? "on" : "off"));
        if (keys.Abort)
            Fire(ActionGroupFlags.Abort, r => "Abort");
        for (var n = 1; n <= 10; n++)
            if ((keys.CustomGroups & (1u << (n - 1))) != 0)
                Fire(ActionGroups.Custom(n), r => ActionGroups.Label(r.Group) + " " + (r.State ? "on" : "off"));

        var input = FlightInputRules.Evaluate(new FlightInputFrame
        {
            ThrottleUpHeld = keys.ThrottleUp,
            ThrottleDownHeld = keys.ThrottleDown,
            FineLowThrottle = FineLowThrottle?.Invoke() ?? true,
            ThrottleMaxPressed = keys.ThrottleMax,
            ThrottleCutPressed = keys.ThrottleCut,
            PitchNoseDownHeld = keys.PitchNoseDown,
            PitchNoseUpHeld = keys.PitchNoseUp,
            YawPositiveHeld = keys.YawPositive,
            YawNegativeHeld = keys.YawNegative,
            RollPositiveHeld = keys.RollPositive,
            RollNegativeHeld = keys.RollNegative,
            TranslateRightPositiveHeld = keys.TranslateRightPositive,
            TranslateRightNegativeHeld = keys.TranslateRightNegative,
            TranslateUpPositiveHeld = keys.TranslateUpPositive,
            TranslateUpNegativeHeld = keys.TranslateUpNegative,
            TranslateForwardPositiveHeld = keys.TranslateForwardPositive,
            TranslateForwardNegativeHeld = keys.TranslateForwardNegative,
            WarpFasterPressed = keys.WarpFaster,
            WarpSlowerPressed = keys.WarpSlower,
            WarpResetPressed = keys.WarpReset,
            ModalWarp = true,
            WarpPhysicsModifierHeld = keys.WarpPhysics,
            DeltaTime = dt,
            PreviousThrottle = _throttle,
            CurrentWarp = _warp,
        });
        _throttle = input.Throttle;
        ApplyNetworkGate(keys);
        if (keys.WarpSlower || keys.WarpReset)
            _session.CancelWarpTarget();
        WarpRequest(input.Warp, keys);

        var previous = _session.CurrentControls;

        _session.SetControls(new FlightControls(
            _throttle,
            previous.Attitude,
            input.PitchRate,
            input.YawRate,
            input.RollRate,
            StageRequested: keys.Stage,
            TranslateRight: input.TranslateRight,
            TranslateUp: input.TranslateUp,
            TranslateForward: input.TranslateForward,
            Brake: BrakeCommand(keys.Brake, dt) ? 1.0 : 0.0,
            // Plan 375: in the plane layout A and D roll, but the wheels still steer from them (in the rocket layout the yaw axis is already A and D).
            WheelSteer: (SwapRollYaw?.Invoke() ?? false) ? (keys.SteerPositive ? 1.0 : 0.0) - (keys.SteerNegative ? 1.0 : 0.0) : 0.0));
    }

    private ulong _networkRefusalMs;

    /// <summary>
    /// Plan 429 (commnet step 05): a vessel without a connection takes no throttle or staging (partial control) and no input at all (none). The session ignores the commands; this keeps the
    /// ramped throttle the player sees in step with the throttle the vessel holds (so it does not jump when control returns) and says why a throttle or stage key did nothing, once a second.
    /// With the network off this is nothing.
    /// </summary>
    private void ApplyNetworkGate(in FlightKeyState keys)
    {
        if (!_session.CommNetEnabled)
            return;
        var state = _session.PrimaryControlState;
        if (state == Periapsis.Sim.CommNet.ControlState.Full)
            return;
        // Plan 444: partial control takes full throttle and cut (the session snaps the value); the up and down keys do nothing.
        var partial = state == Periapsis.Sim.CommNet.ControlState.Partial;
        // Plan 704: AltGr (Ctrl+Alt on Windows) alone is no throttle command and must not post the refusal.
        var rampKey = Periapsis.Sim.CommNet.ControlRules.RampKeyIsDeliberate(keys.ThrottleUp, keys.ThrottleDown, Input.IsPhysicalKeyPressed(Key.Alt));
        var throttleKey = rampKey || keys.ThrottleMax || keys.ThrottleCut;
        _throttle = partial && keys.ThrottleMax ? 1.0 : partial && keys.ThrottleCut ? 0.0 : _session.CurrentControls.Throttle;
        if (partial ? !rampKey && !keys.Stage : !throttleKey && !keys.Stage)
            return;
        var now = Time.GetTicksMsec();
        if (now - _networkRefusalMs < 1000)
            return;
        _networkRefusalMs = now;
        var action = keys.Stage ? Periapsis.Sim.CommNet.ControlAction.Stage : Periapsis.Sim.CommNet.ControlAction.Throttle;
        if (Periapsis.Sim.CommNet.ControlRules.Refusal(state, action) is { } why)
            Message?.Invoke(why);
    }

    /// <summary>Seconds a press of the brake key can last and still count as a tap (it toggles the latched brakes); a longer press is a hold.</summary>
    public const double BrakeTapSeconds = 0.3;

    private bool _brakeDown;
    private bool _brakeSwallowed;
    private ulong _brakeDownMs;

    /// <summary>
    /// Plan 375 (owner): the brake key taps and holds. While it is down the brakes are on. A press that ends within <see cref="BrakeTapSeconds"/> is a tap and toggles the latched
    /// Brakes group (the state the BRK button shows); a longer press only brakes while held and, released, returns to the latched state. Returns whether the brakes are on this frame.
    /// </summary>
    private bool BrakeCommand(bool down, double dt)
    {
        if (_brakeSwallowed)
        {
            if (down)
                return _session.BrakeLatched;
            _brakeSwallowed = false;
        }
        // Wall-clock time of the press, not a sum of frame times: a slow frame must not turn a hold into a tap.
        var now = Time.GetTicksMsec();
        if (down && !_brakeDown)
            _brakeDownMs = now;
        else if (!down && _brakeDown && (now - _brakeDownMs) / 1000.0 < BrakeTapSeconds)
            _session.TriggerActionGroup(ActionGroupFlags.Brakes);
        _brakeDown = down;
        return down || _session.BrakeLatched;
    }

    /// <summary>Presses a group and says its refusal on screen, if any (a log line for every press).</summary>
    private void Fire(ActionGroupFlags group, Func<ActionGroupResult, string> log)
    {
        var result = _session.TriggerActionGroup(group);
        if (result.Message is { } message)
            Message?.Invoke(message);
        _log("[Periapsis.Godot] " + log(result) + (result.Message is null ? "" : ": " + result.Message));
    }

    private bool Held(string actionId) => !Suppressed(actionId) && _bindings.IsHeld(actionId);

    /// <summary>True on the frame an action's key goes down. Call once per action per frame (the memory is per action, so two actions on one key both see the press).</summary>
    private bool Edge(string actionId)
    {
        var now = _bindings.IsHeld(actionId);
        _previous.TryGetValue(actionId, out var was);
        // The raw state is remembered while the action is suppressed, so a key still down when the mod lets go of it is not a new press.
        _previous[actionId] = now;
        return now && !was && !Suppressed(actionId);
    }

    /// <summary>
    /// Plan 2119 (slice 2): what a mod reading the keyboard has claimed this frame (<see cref="IExternalModuleProvider.InputClaim"/>), read once at the top of
    /// <see cref="Apply(double)"/>; null when none does. The head forwards the keys to the mod while it is not null (<see cref="ExternalInputForwarder"/>).
    /// </summary>
    public ExternalInputClaim? Claim { get; private set; }

    /// <summary>Plan 2119: true when the mod's claim takes the action's key this frame (<see cref="ExternalInputRules.Suppresses"/>).</summary>
    private bool Suppressed(string actionId) => Claim is not null && ExternalInputRules.Suppresses(Claim, actionId, _bindings.NameOf(actionId));
}
