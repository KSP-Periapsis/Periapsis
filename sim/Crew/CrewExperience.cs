// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Crew;

/// <summary>
/// One line of a person's flight log (plan 408, career step 11): what happened and where. The save writes it as <c>&lt;flight number&gt; = &lt;Event&gt;,&lt;Body&gt;</c> (<c>Recover</c> has no
/// body); the event names are literals a loader must match (the reference saves use exactly these, census in the plan), the body is the name the game's data gives it.
/// </summary>
/// <param name="Flight">The flight's number (the first flight of a person is 0, the count of recoveries before it).</param>
/// <param name="Event">One of <see cref="FlightEvents"/>.</param>
/// <param name="Body">The body's name, or null for an event without one.</param>
public readonly record struct FlightLogEntry(int Flight, string Event, string? Body)
{
    /// <summary>The save's text of the value: <c>Event,Body</c> or <c>Event</c>.</summary>
    public string ValueText => Body is null ? Event : Event + "," + Body;
}

/// <summary>The flight log's event names, as the reference saves spell them (a loader must byte-match them).</summary>
public static class FlightEvents
{
    public const string Flight = "Flight";
    public const string Suborbit = "Suborbit";
    public const string Orbit = "Orbit";
    public const string Flyby = "Flyby";
    public const string Escape = "Escape";
    public const string Land = "Land";
    public const string PlantFlag = "PlantFlag";
    public const string ExitVessel = "ExitVessel";
    public const string BoardVessel = "BoardVessel";
    public const string Recover = "Recover";
    public const string Die = "Die";
}

/// <summary>What a person's experience comes to: points, level (0 to 5) and where the next level is.</summary>
/// <param name="Points">Total points (logged achievements plus the save's <c>extraXP</c>).</param>
/// <param name="Level">0 to <see cref="CrewExperienceRules.MaxLevel"/>.</param>
/// <param name="NextLevelPoints">The points of the next level, or null at the top.</param>
public readonly record struct CrewExperienceSummary(double Points, int Level, double? NextLevelPoints)
{
    /// <summary>Level stars as text, "***--" for level 3 (five places).</summary>
    public string Stars => new string('*', Level) + new string('-', CrewExperienceRules.MaxLevel - Level);
}

/// <summary>
/// The experience rules (plan 408, career step 11). Source: the public wiki page <c>https://wiki.kerbalspaceprogram.com/wiki/Experience</c>, read by the owner and summarised to the
/// project; owner-approved secondary documentation, <b>not decoded data</b>, so every value is <c>[P]</c> (see <see cref="Sources"/>). The install holds the log format (the saves'
/// <c>FLIGHT_LOG</c> and <c>CAREER_LOG</c> nodes) and the words, but no table of points or levels.
/// </summary>
public static class CrewExperienceRules
{
    /// <summary>The highest level.</summary>
    public const int MaxLevel = 5;

    /// <summary>Points needed for level 0 to 5 [P]: 0, 2, 8, 16, 32, 64.</summary>
    public static readonly double[] LevelThresholds = { 0, 2, 8, 16, 32, 64 };

    /// <summary>Base points of an achievement away from the home body, before the body's multiplier [P]: fly-by 1, orbit 1.5, flight 2, landing 2.3, flag 2.5.</summary>
    public static double BasePoints(string flightEvent) => flightEvent switch
    {
        FlightEvents.Flyby => 1.0,
        FlightEvents.Orbit => 1.5,
        FlightEvents.Flight => 2.0,
        FlightEvents.Land => 2.3,
        FlightEvents.PlantFlag => 2.5,
        _ => 0.0,
    };

    /// <summary>Fixed points at the home body [P]: fly-by 1, orbit 2, flight 1, landing 0, flag 0 (no multiplier).</summary>
    public static double HomePoints(string flightEvent) => flightEvent switch
    {
        FlightEvents.Flyby => 1.0,
        FlightEvents.Orbit => 2.0,
        FlightEvents.Flight => 1.0,
        _ => 0.0,
    };

    /// <summary>Where each number comes from, for the tuning listing and the spec.</summary>
    public static readonly (string Rule, string Label, string Source)[] Sources =
    {
        ("base points per achievement (fly-by 1, orbit 1.5, flight 2, landing 2.3, flag 2.5), times the body's recovery multiplier", "[P]", "https://wiki.kerbalspaceprogram.com/wiki/Experience (owner-approved secondary source); the multiplier is the science definitions' recovery slot (docs/33), whose sun and inner-planet readings match the page"),
        ("home body: fixed points (fly-by 1, orbit 2, flight 1, landing 0, flag 0)", "[P]", "same page"),
        ("only the most valuable achievement per body counts, once per person ever", "[P]", "same page"),
        ("credited on recovery (or at once with the option that levels up immediately)", "[P]", "same page; the option's words are the install's own (#autoLOC_140984)"),
        ("levels 0 to 5 at 0, 2, 8, 16, 32 and 64 points", "[P]", "same page"),
        ("experience off: every person is top level", "[C]", "the install's own option text (#autoLoc_6002209): with the setting off all astronauts start with maximum experience"),
        ("a flag credits every landed crew member within physics range", "[P]", "same page (since game version 1.2)"),
        ("a trait effect's modifier list is indexed by level minus one (level 0: no bonus)", "[H]", "Traits.cfg lists five modifiers for six levels; no file says how they map"),
    };

    /// <summary>The level for a point total: the highest level whose threshold is reached.</summary>
    public static int LevelFor(double points)
    {
        var level = 0;
        for (var i = 1; i < LevelThresholds.Length; i++)
        {
            if (points + 1e-9 >= LevelThresholds[i])
                level = i;
        }
        return level;
    }

    /// <summary>
    /// The points of a log. For each body only its most valuable achievement counts: at the home body (<paramref name="isHome"/>) the fixed points, elsewhere the base points times
    /// <paramref name="multiplier"/> of the body. A <c>Land</c> counts for a splashdown too (the caller logs one event for both). The save's extra points are added.
    /// </summary>
    public static double PointsFor(IEnumerable<FlightLogEntry> log, Func<string, bool> isHome, Func<string, double> multiplier, double extraPoints = 0)
    {
        var best = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in log)
        {
            if (entry.Body is null)
                continue;
            var value = isHome(entry.Body) ? HomePoints(entry.Event) : BasePoints(entry.Event) * multiplier(entry.Body);
            if (value <= 0)
                continue;
            if (!best.TryGetValue(entry.Body, out var seen) || value > seen)
                best[entry.Body] = value;
        }
        return best.Values.Sum() + extraPoints;
    }

    /// <summary>The summary of a point total.</summary>
    public static CrewExperienceSummary Summarise(double points)
    {
        var level = LevelFor(points);
        return new CrewExperienceSummary(points, level, level >= MaxLevel ? null : LevelThresholds[level + 1]);
    }

    /// <summary>The top-level summary a game without experience gives everybody.</summary>
    public static CrewExperienceSummary Maximum => new(LevelThresholds[MaxLevel], MaxLevel, null);

    /// <summary>Parses the save's log value <c>Event,Body</c>; false when it has no event.</summary>
    public static bool TryParseValue(string key, string value, out FlightLogEntry entry)
    {
        entry = default;
        if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var flight) || string.IsNullOrWhiteSpace(value))
            return false;
        var comma = value.IndexOf(',');
        var ev = (comma < 0 ? value : value.Substring(0, comma)).Trim();
        var body = comma < 0 ? null : value.Substring(comma + 1).Trim();
        if (ev.Length == 0)
            return false;
        entry = new FlightLogEntry(flight, ev, string.IsNullOrEmpty(body) ? null : body);
        return true;
    }
}
