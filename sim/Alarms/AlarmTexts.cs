// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Alarms;

/// <summary>The words of the alarm clock, and the reading of the times a player types, shared by both heads.</summary>
public static class AlarmTexts
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"Event in 1m 00s (Year 1, Day 3 ...)": the line of a message for an alarm that fires ahead of its event.</summary>
    public static string EventIn(double offsetSeconds, string dateText) =>
        Periapsis.Data.Localization.OwnText.Get("#PERI_al_event_in", HudText.FormatSpan(offsetSeconds), dateText);

    /// <summary>The description a manoeuvre alarm carries: the node's delta-v parts.</summary>
    public static string ManeuverDescription(double prograde, double normal, double radial) =>
        Periapsis.Data.Localization.OwnText.Get("#PERI_al_dv_desc", prograde.ToString("F1", Inv), normal.ToString("F1", Inv), radial.ToString("F1", Inv));

    /// <summary>
    /// The seconds a typed time stands for: a plain number is seconds; <c>5m</c>, <c>1h 30m</c>, <c>2d</c>, <c>90s</c> and sums of those (y and d in the game's calendar, <see cref="Periapsis.Sim.Time.GameCalendar"/>: d = 21600 s; h = 3600 s, m = 60 s) are read too.
    /// Null for text that is neither (or negative).
    /// </summary>
    public static double? ParseSpan(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        if (double.TryParse(trimmed, NumberStyles.Float, Inv, out var plain))
            return double.IsFinite(plain) && plain >= 0.0 ? plain : null;
        double total = 0.0;
        var any = false;
        var i = 0;
        while (i < trimmed.Length)
        {
            if (char.IsWhiteSpace(trimmed[i]) || trimmed[i] == ',')
            {
                i++;
                continue;
            }
            var start = i;
            while (i < trimmed.Length && (char.IsDigit(trimmed[i]) || trimmed[i] == '.'))
                i++;
            if (i == start || i >= trimmed.Length || !double.TryParse(trimmed.AsSpan(start, i - start), NumberStyles.Float, Inv, out var value))
                return null;
            var unit = char.ToLowerInvariant(trimmed[i++]);
            var factor = Periapsis.Sim.Time.GameCalendar.UnitSeconds(unit);
            if (factor == 0.0)
                return null;
            total += value * factor;
            any = true;
        }
        return any ? total : null;
    }

    /// <summary>A span written so that <see cref="ParseSpan"/> reads it back (whole seconds as "1h 30m 05s").</summary>
    public static string FormatEditable(double seconds)
    {
        if (seconds < 0.0)
            seconds = 0.0;
        var total = (long)System.Math.Round(seconds);
        var yearSeconds = (long)Periapsis.Sim.Time.GameCalendar.YearSeconds;
        var daySeconds = (long)Periapsis.Sim.Time.GameCalendar.DaySeconds;
        var y = total / yearSeconds;
        var d = total % yearSeconds / daySeconds;
        var h = total % daySeconds / 3600;
        var m = total % 3600 / 60;
        var s = total % 60;
        var parts = new List<string>();
        if (y > 0)
            parts.Add(y.ToString(Inv) + "y");
        if (d > 0)
            parts.Add(d.ToString(Inv) + "d");
        if (h > 0)
            parts.Add(h.ToString(Inv) + "h");
        if (m > 0)
            parts.Add(m.ToString(Inv) + "m");
        if (s > 0 || parts.Count == 0)
            parts.Add(s.ToString(Inv) + "s");
        return string.Join(" ", parts);
    }

    /// <summary>The countdown of an alarm: "in 4m 05s", "now" when its time has come, or "fired" once it has.</summary>
    public static string Countdown(Alarm alarm, double now) =>
        alarm.Triggered ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_fired") : alarm.Ut <= now ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_now") : Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_in", HudText.FormatSpan(alarm.Ut - now));
}
