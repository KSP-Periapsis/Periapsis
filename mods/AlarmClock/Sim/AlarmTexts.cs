// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Presentation;

namespace Periapsis.Mod.AlarmClock;

/// <summary>
/// The words of the alarm clock, and the reading of the times a player types, shared by both heads. It is the reference for how a mod keeps its texts: every line of text comes from
/// the mod's own table through <c>OwnText.Get</c> (the keys are in <c>Sim/Strings</c>), and the numbers in those texts are formatted here, in the invariant culture, never by the table.
/// </summary>
public static class AlarmTexts
{
    /// <summary>
    /// The invariant culture. A number written into a text or read from one uses it, so the same save reads the same on a machine whose language uses a comma for the decimal point.
    /// </summary>
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"Event in 1m 00s (Year 1, Day 3 ...)": the line of a message for an alarm that fires ahead of its event.</summary>
    /// <param name="offsetSeconds">The seconds from the alarm to the event.</param>
    /// <param name="dateText">The date of the event, already formatted by the caller.</param>
    public static string EventIn(double offsetSeconds, string dateText) =>
        // Step 1: the text comes from the table under its key; the offset is formatted as a span and the date is passed in already written.
        Periapsis.Data.Localization.OwnText.Get("#PERI_al_event_in", HudText.FormatSpan(offsetSeconds), dateText);

    /// <summary>The description a manoeuvre alarm carries: the node's delta-v parts.</summary>
    /// <param name="prograde">The prograde part of the burn, in m/s.</param>
    /// <param name="normal">The normal part of the burn, in m/s.</param>
    /// <param name="radial">The radial part of the burn, in m/s.</param>
    public static string ManeuverDescription(double prograde, double normal, double radial) =>
        // Step 1: each part is written with one decimal in the invariant culture, then the table's sentence takes the three numbers in order.
        Periapsis.Data.Localization.OwnText.Get("#PERI_al_dv_desc", prograde.ToString("F1", Inv), normal.ToString("F1", Inv), radial.ToString("F1", Inv));

    /// <summary>
    /// The seconds a typed time stands for: a plain number is seconds; <c>5m</c>, <c>1h 30m</c>, <c>2d</c>, <c>90s</c> and sums of those (y and d in the game's calendar, <see cref="Periapsis.Sim.Time.GameCalendar"/>: d = 21600 s; h = 3600 s, m = 60 s) are read too.
    /// Null for text that is neither (or negative).
    /// </summary>
    /// <param name="text">What the player typed.</param>
    public static double? ParseSpan(string? text)
    {
        // Step 1: blank text is no time at all.
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        // Step 2: a plain number (in the invariant culture) is seconds; it must be finite and not negative, else it is refused.
        if (double.TryParse(trimmed, NumberStyles.Float, Inv, out var plain))
            return double.IsFinite(plain) && plain >= 0.0 ? plain : null;
        // Step 3: otherwise the text is read as a sum of "number unit" pairs ("1h 30m"), one pair after another, with spaces and commas skipped.
        double total = 0.0;
        var any = false;
        var i = 0;
        while (i < trimmed.Length)
        {
            // Step 3a: a space or a comma between two pairs carries no value and is skipped.
            if (char.IsWhiteSpace(trimmed[i]) || trimmed[i] == ',')
            {
                i++;
                continue;
            }
            // Step 3b: the number of the pair is the run of digits and dots from here; a pair with no number, or with no unit after it, is refused.
            var start = i;
            while (i < trimmed.Length && (char.IsDigit(trimmed[i]) || trimmed[i] == '.'))
                i++;
            if (i == start || i >= trimmed.Length || !double.TryParse(trimmed.AsSpan(start, i - start), NumberStyles.Float, Inv, out var value))
                return null;
            // Step 3c: the unit is one letter (s, m, h, d, y), read in lower case; the game's calendar gives its length in seconds, and a letter it does not know is refused.
            var unit = char.ToLowerInvariant(trimmed[i++]);
            var factor = Periapsis.Sim.Time.GameCalendar.UnitSeconds(unit);
            if (factor == 0.0)
                return null;
            // Step 3d: the pair's seconds are added to the total.
            total += value * factor;
            any = true;
        }
        // Step 4: text with no pair at all (only spaces) is refused; otherwise the total is the time.
        return any ? total : null;
    }

    /// <summary>A span written so that <see cref="ParseSpan"/> reads it back (whole seconds as "1h 30m 05s").</summary>
    /// <param name="seconds">The span in seconds (a negative span is written as zero).</param>
    public static string FormatEditable(double seconds)
    {
        // Step 1: a negative span has no text form for the player's box, so it is written as zero.
        if (seconds < 0.0)
            seconds = 0.0;
        // Step 2: the span is rounded to whole seconds, then split into the game's years, days, hours, minutes and seconds (the calendar's lengths).
        var total = (long)System.Math.Round(seconds);
        var yearSeconds = (long)Periapsis.Sim.Time.GameCalendar.YearSeconds;
        var daySeconds = (long)Periapsis.Sim.Time.GameCalendar.DaySeconds;
        var y = total / yearSeconds;
        var d = total % yearSeconds / daySeconds;
        var h = total % daySeconds / 3600;
        var m = total % 3600 / 60;
        var s = total % 60;
        // Step 3: only the non-zero units are written, each with its letter, so the text stays short ("1h 5m" rather than "0y 0d 1h 5m 0s").
        var parts = new List<string>();
        if (y > 0)
            parts.Add(y.ToString(Inv) + "y");
        if (d > 0)
            parts.Add(d.ToString(Inv) + "d");
        if (h > 0)
            parts.Add(h.ToString(Inv) + "h");
        if (m > 0)
            parts.Add(m.ToString(Inv) + "m");
        // Step 3a: seconds are written when they are non-zero, and also when nothing else is, so a zero span reads as "0s" and not as nothing.
        if (s > 0 || parts.Count == 0)
            parts.Add(s.ToString(Inv) + "s");
        // Step 4: the parts are joined with a space; the result is what ParseSpan reads back to the same whole seconds.
        return string.Join(" ", parts);
    }

    /// <summary>The countdown of an alarm: "in 4m 05s", "now" when its time has come, or "fired" once it has.</summary>
    /// <param name="alarm">The alarm.</param>
    /// <param name="now">The universal time now.</param>
    public static string Countdown(Alarm alarm, double now) =>
        // Step 1: a fired alarm says so, whatever the time now is (the check comes first, so an alarm that fired a while ago never reads "in" a time).
        alarm.Triggered ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_fired") :
        // Step 2: an alarm whose time has come, not yet fired, says "now".
        alarm.Ut <= now ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_now") :
        // Step 3: otherwise the time left, as a span, after the table's "in".
        Periapsis.Data.Localization.OwnText.Get("#PERI_al_cd_in", HudText.FormatSpan(alarm.Ut - now));
}
