// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Settings;

namespace Periapsis.Sim.Time;

/// <summary>
/// The length of one physics tick (plans 1485 and 1494): the flight is simulated in steps of a fixed length, never in steps of the frame time. Two rates, a
/// high one where accuracy matters and a low one for empty space (<c>Physics.TickHighHz</c> and <c>Physics.TickLowHz</c> in the settings file,
/// <c>-physics-hz-high</c>, <c>-physics-hz-low</c> and <c>-physics-hz</c> for one run). Nothing else writes 0.02 or 1/60 for "the physics step".
/// </summary>
public static class PhysicsTick
{
    /// <summary>The high rate of a player who has never chosen one.</summary>
    public const double DefaultHighHz = PhysicsSettings.DefaultTickHighHz;

    /// <summary>The low rate of a player who has never chosen one.</summary>
    public const double DefaultLowHz = PhysicsSettings.DefaultTickLowHz;

    /// <summary>The rate a session that was given no rates runs at (fixed): the high default.</summary>
    public const double DefaultHz = DefaultHighHz;

    /// <summary>Lowest rate the settings file may hold.</summary>
    public const double MinHz = PhysicsSettings.MinTickHz;

    /// <summary>Highest rate the settings file may hold.</summary>
    public const double MaxHz = PhysicsSettings.MaxTickHz;

    /// <summary>The tick length of <see cref="DefaultHz"/>, seconds.</summary>
    public const double DefaultSeconds = 1.0 / DefaultHz;

    /// <summary>A rate inside the allowed range: NaN, infinity, zero and negatives give <see cref="DefaultHz"/>, anything else is clamped. Never throws.</summary>
    public static double Sanitise(double hz) => PhysicsSettings.SanitiseTickHz(hz, DefaultHz);

    /// <summary>The tick length in seconds of a rate (sanitised first).</summary>
    public static double Seconds(double hz) => 1.0 / Sanitise(hz);
}
