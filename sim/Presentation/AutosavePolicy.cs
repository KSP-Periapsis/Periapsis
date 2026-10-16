// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// When a flight is autosaved (plan 310, moved out of the Unity host's <c>flightAutosaveIntervalSeconds</c> timer so both heads share it): every
/// <see cref="IntervalSeconds"/> of real play time while flying, and once when the game is left. The policy only counts and says when; what is
/// written, and where, is <see cref="FlightSaveService.Autosave"/>.
/// </summary>
public sealed class AutosavePolicy
{
    /// <summary>The cadence of the interval autosave, in seconds (five minutes).</summary>
    public const double DefaultIntervalSeconds = 300.0;

    /// <summary>The reason given for an autosave the interval asked for.</summary>
    public const string IntervalReason = "interval";

    /// <summary>The reason given for the autosave when the game is left.</summary>
    public const string QuitReason = "quit";

    private double _elapsed;

    /// <param name="intervalSeconds">Seconds between interval autosaves; zero or less turns the interval off (the quit save still happens).</param>
    public AutosavePolicy(double intervalSeconds = DefaultIntervalSeconds) => IntervalSeconds = intervalSeconds;

    /// <summary>Seconds between interval autosaves; zero or less disables them. May be changed while counting.</summary>
    public double IntervalSeconds { get; set; }

    /// <summary>Seconds counted since the last interval autosave (or the start).</summary>
    public double ElapsedSeconds => _elapsed;

    /// <summary>
    /// Counts <paramref name="seconds"/> of play time (real time, not scaled by time warp). True when an interval autosave is due now; the count then
    /// starts again from zero.
    /// </summary>
    public bool Tick(double seconds)
    {
        if (IntervalSeconds <= 0.0 || seconds <= 0.0)
            return false;
        _elapsed += seconds;
        if (_elapsed < IntervalSeconds)
            return false;
        _elapsed = 0.0;
        return true;
    }

    /// <summary>Starts the count again (a new flight).</summary>
    public void Reset() => _elapsed = 0.0;
}
