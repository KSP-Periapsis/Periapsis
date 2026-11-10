// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;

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
            new(Txt.Get("#PERI_fr_time"), FormatDuration(r.DurationSeconds)),
            new(Txt.Get("#PERI_fr_max_speed"), string.Format(Inv, "{0:F1} m/s", r.MaxSurfaceSpeed)),
            new(Txt.Get("#PERI_fr_max_mach"), string.Format(Inv, "{0:F2}", r.MaxMach)),
            new(Txt.Get("#PERI_fr_max_alt"), FormatDistance(r.MaxAltitudeMetres)),
            new(Txt.Get("#PERI_fr_max_q"), string.Format(Inv, "{0:F1} kPa", r.MaxDynamicPressureKPa)),
            new(Txt.Get("#PERI_fr_max_acc"), string.Format(Inv, "{0:F1} g", r.MaxFeltG)),
            new(Txt.Get("#PERI_fr_dist"), FormatDistance(r.GroundDistanceMetres)),
            new(Txt.Get("#PERI_fr_furthest"), FormatDistance(r.MaxGroundDistanceMetres)),
            new(Txt.Get("#PERI_fr_parts"), Txt.Get("#PERI_fr_parts_val", r.PartsNow.ToString(Inv), r.PartsAtLaunch.ToString(Inv))),
        };
        return new FlightReportContent(
            Title(ended.Cause),
            ended.Message,
            rows,
            Txt.Get(fromRunway ? "#PERI_fr_revert_runway" : "#PERI_fr_revert_pad"),
            Txt.Get(fromRunway ? "#PERI_sim_revert_to_hangar" : "#PERI_sim_revert_to_vab"));
    }

    /// <summary>"Command lost" for a lost command part, else "Craft destroyed".</summary>
    public static string Title(FlightEndCause cause) => Txt.Get(cause == FlightEndCause.CommandLost ? "#PERI_fr_cmd_lost" : "#PERI_fr_destroyed");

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
