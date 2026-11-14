// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Time;

/// <summary>
/// Plan 1678: the one calendar every time-to label is written in. A day is the home world's 6-hour day and a year 426 of them,
/// the same calendar the date (<c>TrackingStationModel.FormatUniversalTime</c>), contracts (<c>ContractTuning.DaySeconds</c>),
/// strategies and science use. Before this plan the manoeuvre list, alarms and the transfer and delta-v windows counted 24-hour
/// days (a hard-coded 86400, not a setting), so one node read "5d 9h" there and "21d 3h" in the calendar's days.
/// </summary>
public static class GameCalendar
{
    /// <summary>Seconds in a day: 6 hours.</summary>
    public const double DaySeconds = 21600.0;

    /// <summary>Days in a year.</summary>
    public const int DaysPerYear = 426;

    /// <summary>Seconds in a year.</summary>
    public const double YearSeconds = DaySeconds * DaysPerYear;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// A span as its two largest units: "1y 23d", "5d 3h", "2h 05m", "3m 05s", "42s" (whole units, truncated; the smaller unit zero-padded
    /// below the day). <paramref name="tenthsUnderMinute"/> writes a span under a minute as "12.3s" (the navball's burn countdown).
    /// A negative span reads as zero.
    /// </summary>
    public static string Span(double seconds, bool tenthsUnderMinute = false)
    {
        if (double.IsNaN(seconds) || seconds < 0.0)
            seconds = 0.0;
        if (seconds < 60.0)
            return tenthsUnderMinute ? (System.Math.Floor(seconds * 10.0) / 10.0).ToString("F1", Inv) + "s" : ((long)seconds).ToString(Inv) + "s";
        if (double.IsInfinity(seconds) || seconds > 1e15)
            seconds = 1e15;
        var total = (long)seconds;
        var years = total / (long)YearSeconds;
        var rest = total - years * (long)YearSeconds;
        var days = rest / (long)DaySeconds;
        rest -= days * (long)DaySeconds;
        var hours = rest / 3600;
        var minutes = rest % 3600 / 60;
        var secs = rest % 60;
        if (years > 0)
            return years.ToString(Inv) + "y " + days.ToString(Inv) + "d";
        if (days > 0)
            return days.ToString(Inv) + "d " + hours.ToString(Inv) + "h";
        if (hours > 0)
            return hours.ToString(Inv) + "h " + minutes.ToString("D2", Inv) + "m";
        return minutes.ToString(Inv) + "m " + secs.ToString("D2", Inv) + "s";
    }

    /// <summary>A countdown: "T-" and <see cref="Span"/>.</summary>
    public static string Countdown(double seconds, bool tenthsUnderMinute = false) => "T-" + Span(seconds, tenthsUnderMinute);

    /// <summary>Seconds a unit letter of a typed span stands for (y, d, h, m, s), zero for any other letter.</summary>
    public static double UnitSeconds(char unit) => unit switch
    {
        'y' => YearSeconds,
        'd' => DaySeconds,
        'h' => 3600.0,
        'm' => 60.0,
        's' => 1.0,
        _ => 0.0,
    };
}
