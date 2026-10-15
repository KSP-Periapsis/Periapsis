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
/// Keyboard → <see cref="FlightControls"/>, with the default keys of <c>InputActionCatalog</c> (flight context). Only the key
/// reading lives here: the throttle ramp, attitude rates, translate axes and warp ladder come from the shared
/// <see cref="FlightInputRules"/> (plan 259), the same code the Unity host calls.
/// </summary>
/// <remarks>
/// Bindings (default key → action): W/S pitch nose down/up, A/D yaw, Q/E roll, Shift/Ctrl throttle up/down, Z max, X cut,
/// Space stage, B brake, R toggle RCS, T toggle stability assist, H/N J/L I/K translate, . , / warp faster/slower/reset.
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

    /// <summary>Reads the keyboard this frame and sets the session's controls and warp. Call once per frame before the step.</summary>
    /// <param name="dt">Wall-clock frame time in seconds (ramp rate).</param>
    public void Apply(double dt)
    {
        // Edge keys are read once per frame each; the warp pair and the reset pair use non-short-circuit | for that.
        var faster = Edge(Key.Period) | Edge(Key.KpPeriod);
        var slower = Edge(Key.Comma);
        var reset = Edge(Key.Slash) | Edge(Key.KpDivide);

        if (Edge(Key.R))
            _log("[Periapsis.Godot] RCS " + (_session.ToggleRcs() ? "enabled" : "disabled"));
        if (Edge(Key.T))
            _log("[Periapsis.Godot] Stability assist " + (_session.ToggleStabilityAssist() ? "enabled" : "disabled"));

        var input = FlightInputRules.Evaluate(new FlightInputFrame
        {
            ThrottleUpHeld = Held(Key.Shift),
            ThrottleDownHeld = Held(Key.Ctrl),
            ThrottleMaxPressed = Edge(Key.Z),
            ThrottleCutPressed = Edge(Key.X),
            PitchNoseDownHeld = Held(Key.W),
            PitchNoseUpHeld = Held(Key.S),
            YawPositiveHeld = Held(Key.D),
            YawNegativeHeld = Held(Key.A),
            RollPositiveHeld = Held(Key.E),
            RollNegativeHeld = Held(Key.Q),
            TranslateRightPositiveHeld = Held(Key.L),
            TranslateRightNegativeHeld = Held(Key.J),
            TranslateUpPositiveHeld = Held(Key.I),
            TranslateUpNegativeHeld = Held(Key.K),
            TranslateForwardPositiveHeld = Held(Key.H),
            TranslateForwardNegativeHeld = Held(Key.N),
            WarpFasterPressed = faster,
            WarpSlowerPressed = slower,
            WarpResetPressed = reset,
            DeltaTime = dt,
            PreviousThrottle = _throttle,
            CurrentWarp = _warp,
        });
        _throttle = input.Throttle;
        _warp = _session.ClampWarpRate(input.Warp);

        var stage = Edge(Key.Space);
        var brake = Held(Key.B) ? 1.0 : 0.0;
        var previous = _session.CurrentControls;

        _session.SetControls(new FlightControls(
            _throttle,
            previous.Attitude,
            input.PitchRate,
            input.YawRate,
            input.RollRate,
            StageRequested: stage,
            TranslateRight: input.TranslateRight,
            TranslateUp: input.TranslateUp,
            TranslateForward: input.TranslateForward,
            Brake: brake));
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
