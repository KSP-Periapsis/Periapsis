// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Time;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One frame of flight input as booleans, already mapped from keys by the presentation head. "Held" means down this
/// frame; "Pressed" means went down this frame. Pitch follows the stock convention the heads share: nose down is the
/// positive pitch axis (about +right), yaw and roll positive are the "positive" actions of the bindings.
/// </summary>
public readonly record struct FlightInputFrame
{
    public bool ThrottleUpHeld { get; init; }
    public bool ThrottleDownHeld { get; init; }
    /// <summary>Plan 436: the held throttle keys change the throttle in small steps near 0 and large ones high up (the "Fine low throttle" setting); false is the plain linear ramp.</summary>
    public bool FineLowThrottle { get; init; }
    public bool ThrottleMaxPressed { get; init; }
    /// <summary>Plan 436: the warp keys use the modal rule (physics warp needs the Alt modifier); false keeps the old ladder walk for callers that predate it.</summary>
    public bool ModalWarp { get; init; }
    /// <summary>Plan 436: the physics-warp modifier (Alt) is down with the warp keys.</summary>
    public bool WarpPhysicsModifierHeld { get; init; }
    public bool ThrottleCutPressed { get; init; }

    public bool PitchNoseDownHeld { get; init; }
    public bool PitchNoseUpHeld { get; init; }
    public bool YawPositiveHeld { get; init; }
    public bool YawNegativeHeld { get; init; }
    public bool RollPositiveHeld { get; init; }
    public bool RollNegativeHeld { get; init; }

    public bool TranslateRightPositiveHeld { get; init; }
    public bool TranslateRightNegativeHeld { get; init; }
    public bool TranslateUpPositiveHeld { get; init; }
    public bool TranslateUpNegativeHeld { get; init; }
    public bool TranslateForwardPositiveHeld { get; init; }
    public bool TranslateForwardNegativeHeld { get; init; }

    public bool WarpFasterPressed { get; init; }
    public bool WarpSlowerPressed { get; init; }
    public bool WarpResetPressed { get; init; }

    /// <summary>Frame time in seconds (wall clock), the ramp's time base.</summary>
    public double DeltaTime { get; init; }

    /// <summary>The throttle at the end of the previous frame, in [0, 1].</summary>
    public double PreviousThrottle { get; init; }

    /// <summary>The warp rate currently in force (the caller always sets it; 1 is the default rate).</summary>
    public double CurrentWarp { get; init; }
}

/// <summary>What <see cref="FlightInputRules.Evaluate"/> decided. Rates are rad/s, translate values are in [-1, 1].</summary>
public readonly record struct FlightInputResult(
    double Throttle,
    double PitchRate,
    double YawRate,
    double RollRate,
    double TranslateRight,
    double TranslateUp,
    double TranslateForward,
    double Warp);

/// <summary>
/// How held keys become throttle, attitude rates, translation and warp. Pure and engine-free so both presentation heads
/// share one copy (plan 259); each head only maps its own keys onto a <see cref="FlightInputFrame"/>. Crew, gear,
/// docking, staging and developer keys are not here. The warp result is the player's request, before
/// <c>DemoFreePlaySession.ClampWarpRate</c> applies the session's limits.
/// </summary>
public static class FlightInputRules
{
    /// <summary>Attitude rate for one held axis, rad/s (45 degrees per second).</summary>
    public const double DefaultAttitudeRateRadiansPerSecond = 45.0 * System.Math.PI / 180.0;

    /// <summary>Throttle change per second while up or down is held.</summary>
    public const double DefaultThrottleRampPerSecond = 1.0;

    /// <summary>Plan 436 (owner design choice, improves on the original): the fraction of the full ramp rate that applies at zero throttle with fine low throttle on; it grows linearly to 1 at full throttle.</summary>
    public const double FineThrottleMinimumRateFraction = 0.1;

    /// <summary>Plan 436: the ramp-rate factor at a throttle: 1 when fine low throttle is off, else <see cref="FineThrottleMinimumRateFraction"/> + (1 - it) * throttle (small steps near 0, full rate at 100 %).</summary>
    public static double ThrottleRampFactor(double throttle, bool fineLowThrottle) =>
        fineLowThrottle ? FineThrottleMinimumRateFraction + (1.0 - FineThrottleMinimumRateFraction) * System.Math.Clamp(throttle, 0.0, 1.0) : 1.0;

    /// <summary>
    /// Applies one frame. Throttle order: ramp up, ramp down, then max, then cut, then clamp to [0, 1], so max and cut win
    /// over a held ramp key in the same frame. Opposite keys on one axis cancel to zero.
    /// </summary>
    /// <param name="attitudeRateRadiansPerSecond">Rate per held axis; the 45 deg/s default when not given.</param>
    /// <param name="throttleRampPerSecond">Ramp speed; 1 per second when not given.</param>
    public static FlightInputResult Evaluate(
        in FlightInputFrame frame,
        double attitudeRateRadiansPerSecond = DefaultAttitudeRateRadiansPerSecond,
        double throttleRampPerSecond = DefaultThrottleRampPerSecond)
    {
        var throttle = frame.PreviousThrottle;
        var ramp = throttleRampPerSecond * ThrottleRampFactor(frame.PreviousThrottle, frame.FineLowThrottle);
        // Plan 656: Alt is the physics-warp modifier and never a throttle key. A keyboard's AltGr (the right Alt of many layouts) also
        // reads as Ctrl, which is throttle down, so the ramp keys do nothing while the modifier is down.
        var ramping = !frame.WarpPhysicsModifierHeld;
        if (ramping && frame.ThrottleUpHeld)
            throttle += ramp * frame.DeltaTime;
        if (ramping && frame.ThrottleDownHeld)
            throttle -= ramp * frame.DeltaTime;
        if (frame.ThrottleMaxPressed)
            throttle = 1.0;
        if (frame.ThrottleCutPressed)
            throttle = 0.0;
        throttle = System.Math.Clamp(throttle, 0.0, 1.0);

        return new FlightInputResult(
            throttle,
            Axis(frame.PitchNoseDownHeld, frame.PitchNoseUpHeld) * attitudeRateRadiansPerSecond,
            Axis(frame.YawPositiveHeld, frame.YawNegativeHeld) * attitudeRateRadiansPerSecond,
            Axis(frame.RollPositiveHeld, frame.RollNegativeHeld) * attitudeRateRadiansPerSecond,
            Axis(frame.TranslateRightPositiveHeld, frame.TranslateRightNegativeHeld),
            Axis(frame.TranslateUpPositiveHeld, frame.TranslateUpNegativeHeld),
            Axis(frame.TranslateForwardPositiveHeld, frame.TranslateForwardNegativeHeld),
            frame.ModalWarp
                ? NextWarp(frame.CurrentWarp, frame.WarpFasterPressed, frame.WarpSlowerPressed, frame.WarpResetPressed, frame.WarpPhysicsModifierHeld)
                : NextWarp(frame.CurrentWarp, frame.WarpFasterPressed, frame.WarpSlowerPressed, frame.WarpResetPressed));
    }

    /// <summary>
    /// The warp rate after this frame's keys. Reset wins over the other two. Faster and slower move one step along
    /// <see cref="TimeWarp.Steps"/> from the ladder entry nearest <paramref name="current"/> (and cancel each other if both
    /// are pressed). With no key pressed the rate is returned unchanged, even when it is between ladder entries.
    /// </summary>
    public static double NextWarp(double current, bool faster, bool slower, bool reset)
    {
        if (reset)
            return TimeWarp.DefaultRate;
        if (!faster && !slower)
            return current;

        var index = TimeWarp.StepIndex(current);
        if (faster)
            index = System.Math.Min(TimeWarp.Steps.Length - 1, index + 1);
        if (slower)
            index = System.Math.Max(0, index - 1);
        return TimeWarp.Steps[index];
    }

    /// <summary>The first on-rails step of <see cref="TimeWarp.Steps"/> (the first one over <see cref="TimeWarp.PhysicsMaxRate"/>).</summary>
    public static double FirstRailsRate
    {
        get
        {
            foreach (var step in TimeWarp.Steps)
                if (step > TimeWarp.PhysicsMaxRate)
                    return step;
            return TimeWarp.Steps[^1];
        }
    }

    /// <summary>
    /// Plan 436 (as the original): the warp rate after this frame's keys, with physics warp on its own modifier. The plain keys (<paramref name="physicsModifier"/> false) walk the
    /// on-rails rates only: faster from 1x or any physics rate goes to <see cref="FirstRailsRate"/>, slower from the first rails rate or any physics rate goes to 1x. With the
    /// modifier (Alt) they walk the physics rates 1x to <see cref="TimeWarp.PhysicsMaxRate"/> only: faster stops at the top, slower from a rails rate drops to the top physics rate.
    /// Reset wins. A rails rate the session then refuses (in the atmosphere, under thrust) is shown as refused and the rate stays, never silently a physics rate.
    /// </summary>
    public static double NextWarp(double current, bool faster, bool slower, bool reset, bool physicsModifier)
    {
        if (reset)
            return TimeWarp.DefaultRate;
        if (faster == slower)
            return current;
        var rails = current > TimeWarp.PhysicsMaxRate;
        if (physicsModifier)
        {
            if (faster)
                return rails ? current : TimeWarp.Steps[System.Math.Min(TimeWarp.StepIndex(TimeWarp.PhysicsMaxRate), TimeWarp.StepIndex(current) + 1)];
            if (rails)
                return TimeWarp.PhysicsMaxRate;
            return TimeWarp.Steps[System.Math.Max(0, TimeWarp.StepIndex(current) - 1)];
        }
        if (faster)
            return rails ? TimeWarp.Steps[System.Math.Min(TimeWarp.Steps.Length - 1, TimeWarp.StepIndex(current) + 1)] : FirstRailsRate;
        if (!rails)
            return TimeWarp.DefaultRate;
        return current <= FirstRailsRate + 1e-9 ? TimeWarp.DefaultRate : TimeWarp.Steps[TimeWarp.StepIndex(current) - 1];
    }

    private static double Axis(bool positive, bool negative) => (positive ? 1.0 : 0.0) - (negative ? 1.0 : 0.0);
}
