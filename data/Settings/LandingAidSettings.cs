// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Landing-aid preferences (plan 1551): the margins the suicide-burn cue keeps for what its model does not know. Shared by every head, read once when a flight starts
/// (the settings file's <c>Landing.StopMarginMetres</c> and <c>Landing.ReactionSeconds</c>). The engines' own spool-up is taken from the engines, not set here.
/// </summary>
public sealed class LandingAidSettings
{
    /// <summary>Height over the ground (m) at which the cue means the burn to have stopped the craft; owner report 2026-11-07 (31 m/s at touchdown with the cue followed).</summary>
    public const double DefaultStopMarginMetres = 10.0;

    /// <summary>Seconds between the cue and the thrust beginning that the cue allows for.</summary>
    public const double DefaultReactionSeconds = 0.5;

    /// <summary>Largest stop margin the file may hold (m).</summary>
    public const double MaxStopMarginMetres = 500.0;

    /// <summary>Largest reaction time the file may hold (s).</summary>
    public const double MaxReactionSeconds = 10.0;

    /// <summary>Height over the ground (m) the burn is to stop at, inside 0..<see cref="MaxStopMarginMetres"/>.</summary>
    public double StopMarginMetres { get; init; } = DefaultStopMarginMetres;

    /// <summary>Reaction time (s) the cue allows for, inside 0..<see cref="MaxReactionSeconds"/>.</summary>
    public double ReactionSeconds { get; init; } = DefaultReactionSeconds;

    /// <summary>Both margins, each sanitised (NaN, infinity and negatives give the default, anything above the largest is clamped).</summary>
    public static LandingAidSettings Of(double stopMarginMetres, double reactionSeconds) => new()
    {
        StopMarginMetres = Sanitise(stopMarginMetres, DefaultStopMarginMetres, MaxStopMarginMetres),
        ReactionSeconds = Sanitise(reactionSeconds, DefaultReactionSeconds, MaxReactionSeconds),
    };

    private static double Sanitise(double value, double fallback, double max) =>
        double.IsNaN(value) || double.IsInfinity(value) || value < 0.0 ? fallback : System.Math.Min(max, value);
}
