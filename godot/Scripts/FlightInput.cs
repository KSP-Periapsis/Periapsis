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
/// Keyboard → <see cref="FlightControls"/>, with the default keys of <c>InputActionCatalog</c> (flight context) and the rates the
/// Unity host uses (<c>attitudeRateDegrees</c> 45, <c>throttleRampPerSecond</c> 1). Only engine input handling lives here. The
/// throttle ramp, rate scaling and warp ladder are copied from the Unity host, and that copy is listed in the seam audit.
/// </summary>
/// <remarks>
/// Bindings (default key → action): W/S pitch nose down/up, A/D yaw, Q/E roll, Shift/Ctrl throttle up/down, Z max, X cut,
/// Space stage, B brake, R toggle RCS, T toggle stability assist, H/N J/L I/K translate, . , / warp faster/slower/reset.
/// </remarks>
public sealed class FlightInput
{
    private const double AttitudeRateRadians = 45.0 * System.Math.PI / 180.0;
    private const double ThrottleRampPerSecond = 1.0;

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
        var faster = Edge(Key.Period) | Edge(Key.KpPeriod);
        var slower = Edge(Key.Comma);
        var reset = Edge(Key.Slash) | Edge(Key.KpDivide);
        if (reset)
        {
            _warp = TimeWarp.DefaultRate;
        }
        else if (faster || slower)
        {
            var i = TimeWarp.StepIndex(_warp);
            if (faster) i = Math.Min(TimeWarp.Steps.Length - 1, i + 1);
            if (slower) i = Math.Max(0, i - 1);
            _warp = TimeWarp.Steps[i];
        }
        _warp = _session.ClampWarpRate(_warp);

        if (Edge(Key.R))
            _log("[Periapsis.Godot] RCS " + (_session.ToggleRcs() ? "enabled" : "disabled"));
        if (Edge(Key.T))
            _log("[Periapsis.Godot] Stability assist " + (_session.ToggleStabilityAssist() ? "enabled" : "disabled"));

        var throttleUp = Input.IsKeyPressed(Key.Shift);
        var throttleDown = Input.IsKeyPressed(Key.Ctrl);
        if (throttleUp) _throttle += ThrottleRampPerSecond * dt;
        if (throttleDown) _throttle -= ThrottleRampPerSecond * dt;
        if (Edge(Key.Z)) _throttle = 1.0;
        if (Edge(Key.X)) _throttle = 0.0;
        _throttle = Math.Clamp(_throttle, 0.0, 1.0);

        var rate = AttitudeRateRadians;
        var pitch = (Held(Key.W) ? rate : 0.0) - (Held(Key.S) ? rate : 0.0);
        var yaw = (Held(Key.D) ? rate : 0.0) - (Held(Key.A) ? rate : 0.0);
        var roll = (Held(Key.E) ? rate : 0.0) - (Held(Key.Q) ? rate : 0.0);

        var translateRight = (Held(Key.L) ? 1.0 : 0.0) - (Held(Key.J) ? 1.0 : 0.0);
        var translateUp = (Held(Key.I) ? 1.0 : 0.0) - (Held(Key.K) ? 1.0 : 0.0);
        var translateForward = (Held(Key.H) ? 1.0 : 0.0) - (Held(Key.N) ? 1.0 : 0.0);

        var stage = Edge(Key.Space);
        var brake = Held(Key.B) ? 1.0 : 0.0;
        var previous = _session.CurrentControls;

        _session.SetControls(new FlightControls(
            _throttle,
            previous.Attitude,
            pitch,
            yaw,
            roll,
            StageRequested: stage,
            TranslateRight: translateRight,
            TranslateUp: translateUp,
            TranslateForward: translateForward,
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
