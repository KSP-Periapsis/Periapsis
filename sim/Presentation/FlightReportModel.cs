// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;

namespace Periapsis.Sim.Presentation;

/// <summary>What the flight-end report shows (plan 234 in Unity, shared since plan 286): the title, the cause line, the flight's numbers as rows, and the two revert labels.</summary>
/// <param name="Title">"Craft destroyed" or "Command lost".</param>
/// <param name="Cause">The one-line cause (the event's message).</param>
/// <param name="Rows">Label and value, in the order shown.</param>
/// <param name="RevertLaunchLabel">The revert-to-launch-site button's text.</param>
/// <param name="RevertBuildingLabel">The revert-to-building button's text.</param>
public sealed record FlightReportContent(
    string Title,
    string Cause,
    IReadOnlyList<KeyValuePair<string, string>> Rows,
    string RevertLaunchLabel,
    string RevertBuildingLabel);

/// <summary>Builds <see cref="FlightReportContent"/> from the session's flight-end event.</summary>
public static class FlightReportModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The report for a flight end. <paramref name="fromRunway"/> says which site the flight launched from (the revert labels name it).</summary>
    public static FlightReportContent Build(FlightEndedEvent ended, bool fromRunway)
    {
        var r = ended.Record;
        var rows = new List<KeyValuePair<string, string>>
        {
            new("Flight time", FormatDuration(r.DurationSeconds)),
            new("Max speed", string.Format(Inv, "{0:F1} m/s", r.MaxSurfaceSpeed)),
            new("Max Mach", string.Format(Inv, "{0:F2}", r.MaxMach)),
            new("Max altitude", FormatDistance(r.MaxAltitudeMetres)),
            new("Max dynamic pressure", string.Format(Inv, "{0:F1} kPa", r.MaxDynamicPressureKPa)),
            new("Max acceleration", string.Format(Inv, "{0:F1} g", r.MaxFeltG)),
            new("Distance from launch", FormatDistance(r.GroundDistanceMetres)),
            new("Furthest from launch", FormatDistance(r.MaxGroundDistanceMetres)),
            new("Parts", string.Format(Inv, "{0} of {1}", r.PartsNow, r.PartsAtLaunch)),
        };
        return new FlightReportContent(
            Title(ended.Cause),
            ended.Message,
            rows,
            fromRunway ? "Revert to runway" : "Revert to pad",
            fromRunway ? "Revert to Hangar" : "Revert to VAB");
    }

    /// <summary>"Command lost" for a lost command part, else "Craft destroyed".</summary>
    public static string Title(FlightEndCause cause) => cause == FlightEndCause.CommandLost ? "Command lost" : "Craft destroyed";

    /// <summary>Seconds as m:ss, or h:mm:ss from an hour.</summary>
    public static string FormatDuration(double seconds)
    {
        if (seconds < 0)
            seconds = 0;
        var total = (long)System.Math.Round(seconds);
        var h = total / 3600;
        var m = total % 3600 / 60;
        var s = total % 60;
        return h > 0
            ? string.Format(Inv, "{0}:{1:00}:{2:00}", h, m, s)
            : string.Format(Inv, "{0}:{1:00}", m, s);
    }

    /// <summary>Metres under 10 km, kilometres above.</summary>
    public static string FormatDistance(double metres) => System.Math.Abs(metres) < 10_000.0
        ? string.Format(Inv, "{0:F0} m", metres)
        : string.Format(Inv, "{0:F1} km", metres / 1000.0);
}
