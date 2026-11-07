// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1464: the turn of one rotor of a <c>WBIPropSpinner</c> (<see cref="PropSpinSpec"/>), the published rule (<b>[P]</b>, KerbalActuators <c>WBIPropSpinner.cs</c>, read as text) without the engine: no node, no clock.
/// The rotor turns <c>rpm * 60 * dt</c> degrees times its spool while the engine runs and is not blurred; the spool eases to 1 (running) or 0 (stopped) with <c>dt / spoolTime</c> per step. At a thrust share of the
/// spec's <see cref="PropSpinSpec.MinThrustBlur"/> or more while running the rotor is blurred: the spool is 1, the rotor turns <see cref="PropSpinSpec.BlurFactor"/> times faster and the blurred disc turns at its own rate.
/// A stopped engine shows the blades again. <b>[H]</b>: the original's slow turn to a neutral angle after a stop is not played; the rotor stops where it is.
/// </summary>
public static class PropSpinRules
{
    /// <summary>What a rotor keeps between steps.</summary>
    public readonly record struct State(double Spool, bool IsBlurred, double Angle, double BlurredAngle);

    /// <summary>The rotor's state after <paramref name="deltaSeconds"/> with the engine <paramref name="running"/> at a thrust share <paramref name="thrust"/> (0..1).</summary>
    /// <param name="rpm">Plan 1484: the engine's own rotor speed share (an engine with a rotor model, <see cref="EngineRotor"/>), or null when it has none (the rotor then spools toward <paramref name="running"/> itself).</param>
    public static State Next(PropSpinSpec spec, State state, bool running, double thrust, double deltaSeconds, double? rpm = null)
    {
        var ease = deltaSeconds / (spec.SpoolSeconds > 0.0 ? spec.SpoolSeconds : 3.0);
        var spool = state.Spool;
        var angle = state.Angle;
        var blurredAngle = state.BlurredAngle;
        if (spec.FollowsEngineRotor)
            return NextFollowingRotor(spec, state, running, rpm, deltaSeconds, ease);
        if (!running)
        {
            spool = Lerp(spool, 0.0, ease);
            if (spool <= 0.002)
                spool = 0.0;
            angle = Wrap(angle + spec.RotorRpm * 60.0 * deltaSeconds * spool);
            return new State(spool, false, angle, blurredAngle);
        }
        if (thrust >= spec.MinThrustBlur)
        {
            angle = Wrap(angle + spec.RotorRpm * 60.0 * deltaSeconds * spec.BlurFactor);
            blurredAngle = Wrap(blurredAngle + spec.BlurredRpm * 60.0 * deltaSeconds);
            return new State(1.0, true, angle, blurredAngle);
        }
        spool = Lerp(spool, 1.0, ease);
        if (spool > 0.995)
            spool = 1.0;
        angle = Wrap(angle + spec.RotorRpm * 60.0 * deltaSeconds * spool);
        return new State(spool, false, angle, blurredAngle);
    }

    /// <summary>
    /// Plan 1484 (the published rule of a propeller spinner that follows its engine's rotor, <b>[P]</b>): the rotor follows the engine's RPM share <c>level</c> (the engine's own, else a spool toward running over <c>spinUpTime</c>). Below the
    /// fade-in share it turns <c>RotorRpm * 60 * level</c> degrees a second with the blades shown; above it (with a disc to swap to) the blades are hidden and the disc shows: a separate disc turns at <c>BlurredRpm * 60</c>
    /// (the rotor stands still), blur copies beside the blades turn the rotor itself at <c>BlurredRpm * 10 * (1 + 5 * level)</c> (the module's <c>rotorDiscSpeed * (1 + 5 * RPM)</c>).
    /// </summary>
    private static State NextFollowingRotor(PropSpinSpec spec, State state, bool running, double? rpm, double deltaSeconds, double ease)
    {
        var level = rpm is { } own ? System.Math.Clamp(own, 0.0, 1.0) : Lerp(state.Spool, running ? 1.0 : 0.0, ease);
        if (level < 0.002)
            return new State(0.0, false, state.Angle, state.BlurredAngle);
        var angle = state.Angle;
        var blurredAngle = state.BlurredAngle;
        if (spec.Blurred is not null && level > spec.MinThrustBlur)
        {
            if (spec.DuplicatedBlades)
                angle = Wrap(angle + spec.BlurredRpm * 10.0 * (1.0 + 5.0 * level) * deltaSeconds);
            else
                blurredAngle = Wrap(blurredAngle + spec.BlurredRpm * 60.0 * deltaSeconds);
            return new State(level, true, angle, blurredAngle);
        }
        angle = Wrap(angle + spec.RotorRpm * 60.0 * level * deltaSeconds);
        return new State(level, false, angle, blurredAngle);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * System.Math.Clamp(t, 0.0, 1.0);

    private static double Wrap(double degrees) => degrees % 360.0;
}
