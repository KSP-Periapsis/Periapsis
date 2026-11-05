// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Physics preferences (plan 1485). Shared by every head: the rate of the fixed physics tick, read once when a flight starts.
/// The numbers live here because <c>sim/</c> references <c>data/</c>, not the other way round; <c>Periapsis.Sim.Time.PhysicsTick</c> is the sim's view of them.
/// </summary>
public sealed class PhysicsSettings
{
    /// <summary>The rate of a player who has never chosen one.</summary>
    public const double DefaultTickHz = 50.0;

    /// <summary>Lowest rate the settings file may hold.</summary>
    public const double MinTickHz = 20.0;

    /// <summary>Highest rate the settings file may hold.</summary>
    public const double MaxTickHz = 200.0;

    /// <summary>The rates the settings window offers (the file accepts any rate in <see cref="MinTickHz"/>..<see cref="MaxTickHz"/>).</summary>
    public static readonly double[] TickHzOptions = { 30.0, 50.0, 60.0, 100.0, 120.0 };

    /// <summary>Physics ticks per second, always inside <see cref="MinTickHz"/>..<see cref="MaxTickHz"/>; a bad value is the default.</summary>
    public double TickHz
    {
        get => _tickHz;
        set => _tickHz = SanitiseTickHz(value);
    }

    private double _tickHz = DefaultTickHz;

    /// <summary>A rate inside the allowed range: NaN, infinity, zero and negatives give <see cref="DefaultTickHz"/>, anything else is clamped. Never throws.</summary>
    public static double SanitiseTickHz(double hz)
    {
        if (double.IsNaN(hz) || double.IsInfinity(hz) || hz <= 0.0)
            return DefaultTickHz;
        return Math.Min(MaxTickHz, Math.Max(MinTickHz, hz));
    }
}
