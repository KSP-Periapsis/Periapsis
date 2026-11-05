// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Physics preferences (plans 1485 and 1494). Shared by every head: the two rates of the physics tick, read once when a flight starts.
/// The flight runs at <see cref="TickHighHz"/> where accuracy matters (contact, atmosphere, another craft near, short events) and drops to
/// <see cref="TickLowHz"/> in empty space with nothing happening; equal values are a fixed rate. Low never exceeds high: raising low past high moves
/// high up with it, lowering high below low moves low down (<see cref="SetTickLowHz"/>, <see cref="SetTickHighHz"/>).
/// The numbers live here because <c>sim/</c> references <c>data/</c>, not the other way round; <c>Periapsis.Sim.Time.PhysicsTick</c> is the sim's view of them.
/// </summary>
public sealed class PhysicsSettings
{
    /// <summary>The high rate of a player who has never chosen one.</summary>
    public const double DefaultTickHighHz = 30.0;

    /// <summary>The low rate of a player who has never chosen one.</summary>
    public const double DefaultTickLowHz = 10.0;

    /// <summary>Lowest rate the settings file may hold. No guard against the extremes beyond this range (owner, 2026-11-05: for experiments).</summary>
    public const double MinTickHz = 5.0;

    /// <summary>Highest rate the settings file may hold.</summary>
    public const double MaxTickHz = 120.0;

    /// <summary>The rates the settings window offers for both rows (the file accepts any rate in <see cref="MinTickHz"/>..<see cref="MaxTickHz"/>).</summary>
    public static readonly double[] TickHzOptions = { 5.0, 10.0, 15.0, 20.0, 30.0, 50.0, 60.0, 100.0, 120.0 };

    private double _high = DefaultTickHighHz;
    private double _low = DefaultTickLowHz;

    /// <summary>Physics ticks per second where accuracy matters, inside <see cref="MinTickHz"/>..<see cref="MaxTickHz"/>; never below <see cref="TickLowHz"/>.</summary>
    public double TickHighHz => _high;

    /// <summary>Physics ticks per second in empty space, inside <see cref="MinTickHz"/>..<see cref="MaxTickHz"/>; never above <see cref="TickHighHz"/>.</summary>
    public double TickLowHz => _low;

    /// <summary>True when low and high are the same rate: the tick never changes.</summary>
    public bool IsFixed => System.Math.Abs(_high - _low) < 1e-9;

    /// <summary>Sets the high rate (sanitised); a value below the low rate moves the low rate down with it.</summary>
    public void SetTickHighHz(double hz)
    {
        _high = SanitiseTickHz(hz, DefaultTickHighHz);
        if (_low > _high)
            _low = _high;
    }

    /// <summary>Sets the low rate (sanitised); a value above the high rate moves the high rate up with it.</summary>
    public void SetTickLowHz(double hz)
    {
        _low = SanitiseTickHz(hz, DefaultTickLowHz);
        if (_high < _low)
            _high = _low;
    }

    /// <summary>Both rates at once (the order of the two setters does not matter): low is never above high afterwards.</summary>
    public static PhysicsSettings Of(double highHz, double lowHz)
    {
        var settings = new PhysicsSettings();
        settings._high = SanitiseTickHz(highHz, DefaultTickHighHz);
        settings._low = System.Math.Min(SanitiseTickHz(lowHz, DefaultTickLowHz), settings._high);
        return settings;
    }

    /// <summary>A rate inside the allowed range: NaN, infinity, zero and negatives give <paramref name="fallback"/>, anything else is clamped. Never throws.</summary>
    public static double SanitiseTickHz(double hz, double fallback = DefaultTickHighHz)
    {
        if (double.IsNaN(hz) || double.IsInfinity(hz) || hz <= 0.0)
            return fallback;
        return System.Math.Min(MaxTickHz, System.Math.Max(MinTickHz, hz));
    }
}
