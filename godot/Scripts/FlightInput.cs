// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;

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

    // Pressed this frame.
    public bool ThrottleMax, ThrottleCut, Stage, ToggleRcs, ToggleStabilityAssist, Gear, WarpFaster, WarpSlower, WarpReset;

    /// <summary>True when any key is held or pressed.</summary>
    public readonly bool Any =>
        ThrottleUp || ThrottleDown || PitchNoseDown || PitchNoseUp || YawPositive || YawNegative || RollPositive || RollNegative
        || TranslateRightPositive || TranslateRightNegative || TranslateUpPositive || TranslateUpNegative
        || TranslateForwardPositive || TranslateForwardNegative || Brake
        || ThrottleMax || ThrottleCut || Stage || ToggleRcs || ToggleStabilityAssist || Gear || WarpFaster || WarpSlower || WarpReset;
}

/// <summary>
/// Keyboard → <see cref="FlightControls"/>, with the default keys of <c>InputActionCatalog</c> (flight context). Only the key
/// reading lives here: the throttle ramp, attitude rates, translate axes and warp ladder come from the shared
/// <see cref="FlightInputRules"/> (plan 259), the same code the Unity host calls. <see cref="Apply(in FlightKeyState, double)"/> takes the keys
/// as data, so the harness's ascent flies through the same path (plan 268).
/// </summary>
/// <remarks>
/// Bindings (default key → action): W/S pitch nose down/up, A/D yaw, Q/E roll, Shift/Ctrl throttle up/down, Z max, X cut,
/// Space stage, B brake, R toggle RCS, T toggle stability assist, G toggle the landing gear, H/N J/L I/K translate, . , / warp faster/slower/reset.
/// </remarks>
public sealed class FlightInput
{
    private readonly DemoFreePlaySession _session;
    private readonly Action<string> _log;
    private readonly Dictionary<Key, bool> _previous = new();
    private double _throttle;
    private double _warp = TimeWarp.DefaultRate;

    public FlightInput(DemoFreePlaySession session, Action<string> log)
    {
        _session = session;
        _log = log;
        _throttle = session.CurrentControls.Throttle;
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
        }
        else
        {
            RefusedRate = null;
        }
    }

    /// <summary>Where a message for the player goes (the gear key's refusal); null drops it.</summary>
    public Action<string>? Message { get; set; }

    /// <summary>Reads the keyboard this frame and sets the session's controls and warp. Call once per frame before the step.</summary>
    /// <param name="dt">Wall-clock frame time in seconds (ramp rate).</param>
    public void Apply(double dt) => Apply(ReadKeyboard(), dt);

    /// <summary>The keys as they are this frame. Reads every edge key once, so call it once per frame.</summary>
    private FlightKeyState ReadKeyboard() => new()
    {
        ThrottleUp = Held(Key.Shift),
        ThrottleDown = Held(Key.Ctrl),
        ThrottleMax = Edge(Key.Z),
        ThrottleCut = Edge(Key.X),
        PitchNoseDown = Held(Key.W),
        PitchNoseUp = Held(Key.S),
        YawPositive = Held(Key.D),
        YawNegative = Held(Key.A),
        RollPositive = Held(Key.E),
        RollNegative = Held(Key.Q),
        TranslateRightPositive = Held(Key.L),
        TranslateRightNegative = Held(Key.J),
        TranslateUpPositive = Held(Key.I),
        TranslateUpNegative = Held(Key.K),
        TranslateForwardPositive = Held(Key.H),
        TranslateForwardNegative = Held(Key.N),
        Brake = Held(Key.B),
        // Edge keys are read once per frame each; the warp pair and the reset pair use non-short-circuit | for that.
        WarpFaster = Edge(Key.Period) | Edge(Key.KpPeriod),
        WarpSlower = Edge(Key.Comma),
        WarpReset = Edge(Key.Slash) | Edge(Key.KpDivide),
        ToggleRcs = Edge(Key.R),
        ToggleStabilityAssist = Edge(Key.T),
        Gear = Edge(Key.G),
        Stage = Edge(Key.Space),
    };

    /// <summary>Sets the session's controls and warp from one frame of keys. The keyboard path and the harness both come through here.</summary>
    /// <param name="keys">The keys this frame.</param>
    /// <param name="dt">Frame time in seconds (ramp rate).</param>
    public void Apply(in FlightKeyState keys, double dt)
    {
        AgeRefusal(dt);

        if (keys.ToggleRcs)
            _log("[Periapsis.Godot] RCS " + (_session.ToggleRcs() ? "enabled" : "disabled"));
        if (keys.ToggleStabilityAssist)
            _log("[Periapsis.Godot] Stability assist " + (_session.ToggleStabilityAssist() ? "enabled" : "disabled"));
        if (keys.Gear)
        {
            // The Unity host's G key: toggles every leg and gear; only a refusal is said on screen (plan 072c).
            var result = _session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, "", DemoFreePlaySession.ActionToggleGear);
            if (result is not null)
            {
                Message?.Invoke(HudText.GearMessage(result));
                _log("[Periapsis.Godot] Gear toggle: " + result);
            }
        }

        var input = FlightInputRules.Evaluate(new FlightInputFrame
        {
            ThrottleUpHeld = keys.ThrottleUp,
            ThrottleDownHeld = keys.ThrottleDown,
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
            DeltaTime = dt,
            PreviousThrottle = _throttle,
            CurrentWarp = _warp,
        });
        _throttle = input.Throttle;
        _warp = _session.ClampWarpRate(input.Warp);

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
            Brake: keys.Brake ? 1.0 : 0.0));
    }

    private static bool Held(Key key) => Input.IsKeyPressed(key);

    /// <summary>True on the frame a key goes down. Call once per key per frame.</summary>
    private bool Edge(Key key)
    {
        var now = Input.IsKeyPressed(key);
        _previous.TryGetValue(key, out var was);
        _previous[key] = now;
        return now && !was;
    }
}
