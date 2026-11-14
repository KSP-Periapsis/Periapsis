// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What a row of the tracking station is (plan 334).</summary>
public enum TrackingClass
{
    /// <summary>A craft the player launched (a piece that is not debris).</summary>
    Craft,

    /// <summary>A decoupled piece: a vessel whose name ends in the debris suffix.</summary>
    Debris,

    /// <summary>A person outside a craft.</summary>
    Crew,

    /// <summary>A planted flag.</summary>
    Flag,

    /// <summary>Plan 688: an asteroid (an unknown object until it is tracked).</summary>
    Asteroid,
}

/// <summary>The station's list filters, in the order of the segmented control (plan 334).</summary>
public enum TrackingFilter
{
    All,
    Craft,
    Debris,
    Crew,
    Flags,

    /// <summary>Plan 688: asteroids (the original's "Toggle Space Objects" is a filter here).</summary>
    Asteroids,
}

/// <summary>
/// Plan 334: the content of the tracking station that is not drawing, in one place for every head and for the harness to compare the screen against: a row's class (from
/// <see cref="VesselKind"/> and the debris-name rule the session shares), the filters and their counts, the order of the rows, the words of a row and of the info panel, the
/// empty-list text, and the signature that says when the list must be rebuilt. Rows are the session's <see cref="VesselListEntry"/>; released clamps are not shown.
/// </summary>
public static class TrackingStationModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>How many filters the segmented control has (the members of <see cref="TrackingFilter"/>).</summary>
    public const int FilterCount = 6;

    /// <summary>The list's text when nothing is in flight.</summary>
    public static string EmptyText => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_ts_empty");

    /// <summary>The list's text when the filter hides everything that is there.</summary>
    public static string EmptyFilterText => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_ts_empty_filter");

    /// <summary>The length of a home day in seconds (the data's home body turns in 6 hours); the date line counts in these.</summary>
    public const double DaySeconds = Periapsis.Sim.Time.GameCalendar.DaySeconds;

    /// <summary>Days in a home year (426 days of 6 hours, the data's home orbit).</summary>
    public const int DaysPerYear = Periapsis.Sim.Time.GameCalendar.DaysPerYear;

    /// <summary>True for the name of a decoupled piece. The same rule as the session's own (<see cref="DemoFreePlaySession.IsDebrisName"/>), so model and session cannot differ.</summary>
    public static bool IsDebris(string? name) => DemoFreePlaySession.IsDebrisName(name);

    /// <summary>The class of a row, or null for a released clamp (not shown).</summary>
    public static TrackingClass? ClassOf(VesselListEntry row) => ClassOf(row.Kind, row.Name, row.TypeName);

    /// <summary>The class of a vessel by its kind, name and type name (plan 1426: the map's markers read a world vessel, not a list row), or null for a released clamp.</summary>
    public static TrackingClass? ClassOf(VesselKind kind, string? name, string? typeName) => kind switch
    {
        VesselKind.GroundFixture => null,
        VesselKind.Flag => TrackingClass.Flag,
        VesselKind.Eva => TrackingClass.Crew,
        VesselKind.SpaceObject => TrackingClass.Asteroid,
        _ => (typeName is not null ? typeName == VesselTypes.Debris : IsDebris(name)) ? TrackingClass.Debris : TrackingClass.Craft,
    };

    /// <summary>The type word of a row (plan 344): "probe", "rover", "debris", "crew" for a person, "flag"; a craft the save gave no type reads "ship" (or "debris" by its name).</summary>
    public static string TypeText(VesselListEntry row)
    {
        if (ClassOf(row) is not { } cls)
            return "clamp";
        if (row.SpaceObject is { Tracked: false })
            return UnknownObjectType; // plan 688: docs/41 §5 [P], hidden until tracked
        if (row.SpaceObject is { CometType: not null })
            return T("#PERI_sim_ts_comet"); // plan 799
        if (cls != TrackingClass.Craft && cls != TrackingClass.Debris)
            return ClassText(cls);
        var word = VesselTypes.Label(row.TypeName ?? (cls == TrackingClass.Debris ? VesselTypes.Debris : VesselTypes.Ship));
        return string.Equals(Periapsis.Data.Localization.LocalizationDictionary.ActiveLanguage, "de-de", StringComparison.OrdinalIgnoreCase) ? word : word.ToLowerInvariant(); // German nouns keep their capital
    }

    private static string T(string key, params string[] args) => Periapsis.Data.Localization.OwnText.Get(key, args);

    /// <summary>The class in a row's words.</summary>
    public static string ClassText(TrackingClass cls) => cls switch
    {
        TrackingClass.Debris => T("#PERI_sim_ts_class_debris"),
        TrackingClass.Crew => T("#PERI_sim_ts_class_crew"),
        TrackingClass.Flag => T("#PERI_sim_ts_class_flag"),
        TrackingClass.Asteroid => T("#PERI_sim_ts_class_asteroid"),
        _ => T("#PERI_sim_ts_class_craft"),
    };

    /// <summary>Plan 688: the type word of an asteroid nobody tracks (the install's "Unknown Object" text, <c>#autoLOC_6002224</c>).</summary>
    public static string UnknownObjectType => T("#PERI_sim_ts_unknown_object");

    /// <summary>Plan 688: the name a row is listed under: an asteroid nobody tracks is "Unknown Object" (docs/41 §5 [P]), anything else its own name.</summary>
    public static string DisplayName(VesselListEntry row) => row.SpaceObject is { Tracked: false } ? T("#PERI_sim_ts_unknown_object_name") : row.Name;

    /// <summary>The filter's label, without its count.</summary>
    public static string FilterText(TrackingFilter filter) => filter switch
    {
        TrackingFilter.Craft => T("#PERI_sim_ts_f_craft"),
        TrackingFilter.Debris => T("#PERI_sim_vt_debris"),
        TrackingFilter.Crew => T("#PERI_sim_ts_i_crew"),
        TrackingFilter.Flags => T("#PERI_sim_ts_f_flags"),
        TrackingFilter.Asteroids => T("#PERI_sim_ts_f_asteroids"),
        _ => T("#PERI_sim_wp_all"),
    };

    /// <summary>The filter's label with its count: "Craft 3".</summary>
    public static string FilterLabel(TrackingFilter filter, int count) => FilterText(filter) + " " + count.ToString(Inv);

    /// <summary>
    /// The rows of the list: released clamps left out, then by body (the world's order, the star and its planets first), then name, then index.
    /// </summary>
    public static IReadOnlyList<VesselListEntry> Rows(IReadOnlyList<VesselListEntry> list)
    {
        var rows = new List<VesselListEntry>(list.Count);
        foreach (var row in list)
        {
            if (ClassOf(row) is not null)
                rows.Add(row);
        }
        rows.Sort((a, b) =>
        {
            var byBody = a.BodyId.CompareTo(b.BodyId);
            if (byBody != 0)
                return byBody;
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Index.CompareTo(b.Index);
        });
        return rows;
    }

    /// <summary>True when the row belongs under the filter.</summary>
    public static bool Matches(TrackingFilter filter, VesselListEntry row)
    {
        if (ClassOf(row) is not { } cls)
            return false;
        return filter switch
        {
            TrackingFilter.All => true,
            TrackingFilter.Craft => cls == TrackingClass.Craft,
            TrackingFilter.Debris => cls == TrackingClass.Debris,
            TrackingFilter.Crew => cls == TrackingClass.Crew,
            TrackingFilter.Asteroids => cls == TrackingClass.Asteroid,
            _ => cls == TrackingClass.Flag,
        };
    }

    /// <summary>The rows (already ordered) that pass the filter.</summary>
    public static IReadOnlyList<VesselListEntry> Filter(IReadOnlyList<VesselListEntry> rows, TrackingFilter filter)
    {
        var kept = new List<VesselListEntry>(rows.Count);
        foreach (var row in rows)
        {
            if (Matches(filter, row))
                kept.Add(row);
        }
        return kept;
    }

    /// <summary>The count under each filter, indexed by <see cref="TrackingFilter"/> (All first).</summary>
    public static int[] Counts(IReadOnlyList<VesselListEntry> rows)
    {
        var counts = new int[FilterCount];
        foreach (var row in rows)
        {
            if (ClassOf(row) is not { } cls)
                continue;
            counts[(int)TrackingFilter.All]++;
            counts[cls switch
            {
                TrackingClass.Craft => (int)TrackingFilter.Craft,
                TrackingClass.Debris => (int)TrackingFilter.Debris,
                TrackingClass.Crew => (int)TrackingFilter.Crew,
                TrackingClass.Asteroid => (int)TrackingFilter.Asteroids,
                _ => (int)TrackingFilter.Flags,
            }]++;
        }
        return counts;
    }

    /// <summary>The second line of a row: "Home, landed" (the body's name, then the situation in the Vessels tool's words).</summary>
    public static string SubtitleText(VesselListEntry row) => row.SpaceObject is { } rock
        ? "Class " + Periapsis.Sim.SpaceObjects.SpaceObjectRules.Letter(rock.SizeClass) + (rock.Tracked && rock.CometType is not null ? " comet" : "") + ", " + row.BodyName + " orbit" // plan 688, 797
        : row.BodyName + ", " + VesselsToolModel.SituationText(row.Situation);

    /// <summary>
    /// A row's identity across indices, which shift whenever control moves or a vessel is removed: the name, and for a name that more than one vessel carries the place among them by
    /// index. Keys of <paramref name="list"/> by vessel index.
    /// </summary>
    public static IReadOnlyDictionary<int, string> Keys(IReadOnlyList<VesselListEntry> list)
    {
        var keys = new Dictionary<int, string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in list.OrderBy(r => r.Index))
        {
            seen.TryGetValue(row.Name, out var n);
            seen[row.Name] = n + 1;
            keys[row.Index] = row.Name + "#" + n.ToString(Inv);
        }
        return keys;
    }

    /// <summary>What a rebuilt list would differ by: every row's key, class, body, situation and whether it is the controlled one. Equal signatures mean the list on screen is right.</summary>
    public static string Signature(IReadOnlyList<VesselListEntry> rows)
    {
        var keys = Keys(rows);
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            sb.Append(keys[row.Index]).Append('|').Append((int)row.Kind).Append('|').Append(row.TypeName).Append('|').Append(row.BodyId).Append('|')
                .Append((int)row.Situation).Append('|').Append(row.IsControlled ? 'c' : '-').Append(row.SpaceObject is { } rock ? (rock.Tracked ? "t" : "u") + rock.SizeClass : "").Append(';');
        }
        return sb.ToString();
    }

    // ---- the words of the confirms and of what happened (plan 334) --------------------------------------------------------------------

    /// <summary>How many hours a terminated vessel's crew are missing under the default respawn timer (plan 402: hours, the timer is two of them).</summary>
    public static double RespawnHours => Periapsis.Sim.Crew.CrewRoster.RespawnDelaySeconds / 3600.0;

    /// <summary>The terminate confirm's text under the game's mode (plan 344): in sandbox crew are back in the roster at once, otherwise they are missing for the respawn delay.</summary>
    public static string TerminateText(int crewCount, bool crewReturnAtOnce) => TerminateText(crewCount, crewReturnAtOnce, RespawnHours);

    /// <summary>The terminate confirm's text under the game's mode and respawn timer (plan 402); <paramref name="respawnHours"/> infinite means missing crew never return.</summary>
    public static string TerminateText(int crewCount, bool crewReturnAtOnce, double respawnHours) => crewReturnAtOnce && crewCount > 0
        ? T("#PERI_sim_ts_term_crew_now", crewCount.ToString(Inv))
        : TerminateText(crewCount, respawnHours);

    /// <summary>Plan 1582: the clear-all-debris confirm's question.</summary>
    public static string ClearDebrisTitle() => T("#PERI_sim_ts_clear_title");

    /// <summary>Plan 1582: what the clear-all-debris confirm says: how many vessels go (none: nothing to clear).</summary>
    public static string ClearDebrisText(int count) => count <= 0
        ? T("#PERI_sim_ts_clear_none")
        : T("#PERI_sim_ts_clear_text", count.ToString(Inv));

    /// <summary>Plan 1582: the notice after a clear.</summary>
    public static string ClearDebrisDone(int count) => T("#PERI_sim_ts_clear_done", count.ToString(Inv));

    /// <summary>The terminate confirm's question.</summary>
    public static string TerminateTitle(string name) => T("#PERI_sim_ts_term_title", name);

    /// <summary>The terminate confirm's text: what happens to the vessel and to its <paramref name="crewCount"/> crew.</summary>
    public static string TerminateText(int crewCount) => TerminateText(crewCount, RespawnHours);

    /// <summary>The terminate confirm's text under a game's respawn timer (plan 402): <paramref name="respawnHours"/> hours, or infinite when missing crew never return.</summary>
    public static string TerminateText(int crewCount, double respawnHours) => crewCount <= 0
        ? T("#PERI_sim_ts_term_none")
        : double.IsInfinity(respawnHours)
            ? T("#PERI_sim_ts_term_lost", crewCount.ToString(Inv))
            : T("#PERI_sim_ts_term_missing", crewCount.ToString(Inv), respawnHours.ToString("0.#", Inv));

    /// <summary>The recover confirm's question.</summary>
    public static string RecoverTitle(string name) => T("#PERI_sim_ts_recover_title", name);

    /// <summary>The recover confirm's text.</summary>
    public static string RecoverText(int crewCount, Periapsis.Sim.Career.RecoveryFundsLines? payout = null) =>
        (crewCount <= 0
            ? T("#PERI_sim_ts_recover_none")
            : T("#PERI_sim_ts_recover_crew"))
        + (payout is { } p
            ? " " + T("#PERI_sim_ts_payout", p.Total.ToString("N0", Inv), (p.DistanceMetres / 1000.0).ToString("N1", Inv), (p.Fraction * 100.0).ToString("0.#", Inv))
            : "");

    /// <summary>The line shown once a vessel has been removed.</summary>
    public static string RemovalMessage(VesselRemovalRecord record) => record.How == VesselRemoval.Recover
        ? T("#PERI_sim_ts_recovered", record.Name) + (record.Crew.Count > 0 ? T("#PERI_sim_ts_crew_back", record.Crew.Count.ToString(Inv)) : "")
        : T("#PERI_sim_ts_terminated", record.Name) + (record.Crew.Count > 0 ? T(record.CrewReturnedAtOnce ? "#PERI_sim_ts_crew_back" : "#PERI_sim_ts_crew_missing", record.Crew.Count.ToString(Inv)) : "");

    /// <summary>The universal time as a date: "Year 1, Day 3, 04:12:07" (day and year of the home body).</summary>
    public static string FormatUniversalTime(double universalTime)
    {
        var total = universalTime < 0 ? 0.0 : universalTime;
        var days = (long)(total / DaySeconds);
        var secondOfDay = (long)(total - days * DaySeconds);
        var year = days / DaysPerYear + 1;
        var day = days % DaysPerYear + 1;
        return T("#PERI_sim_ts_date", year.ToString(Inv), day.ToString(Inv), string.Format(Inv, "{0:00}:{1:00}:{2:00}", secondOfDay / 3600, secondOfDay % 3600 / 60, secondOfDay % 60));
    }

    /// <summary>
    /// Plan 688: an asteroid's info lines. Untracked, only what a sighting gives (body, size class, the time it has left) and the four the install's text calls unknown (<c>#autoLOC_6002226-9</c>:
    /// speed, altitude, object type, mass); tracked, the class, the radius [H] and mass, then the orbit like any vessel's.
    /// </summary>
    private static IReadOnlyList<(string Caption, string Value)> AsteroidInfoRows(VesselListEntry row, SpaceObjectRow rock, TrackingInfo info, List<(string, string)> lines)
    {
        lines.Add((T("#PERI_sim_ts_i_body"), row.BodyName));
        lines.Add((T("#PERI_sim_ts_i_size_class"), Periapsis.Sim.SpaceObjects.SpaceObjectRules.Letter(rock.SizeClass).ToString()));
        if (!rock.Tracked)
        {
            lines.Add((T("#PERI_sim_ts_i_speed"), T("#PERI_sim_ts_unknown")));
            lines.Add((T("#PERI_sim_ts_i_altitude"), T("#PERI_sim_ts_unknown")));
            lines.Add((T("#PERI_sim_ts_i_object_type"), T("#PERI_sim_ts_unknown")));
            lines.Add((T("#PERI_sim_ts_i_mass"), T("#PERI_sim_ts_unknown")));
            if (rock.SecondsLeft is double left)
                lines.Add((T("#PERI_sim_ts_i_time_left"), HudText.FormatSpan(left)));
            return lines;
        }
        if (rock.CometType is { } cometType)
            lines.Add((T("#PERI_sim_ts_i_orbit_type"), cometType)); // plan 799: the COMET_ORBIT_TYPE name
        lines.Add((T("#PERI_sim_ts_i_radius"), T("#PERI_sim_ts_about_m", rock.RadiusMetres.ToString("0.#", Inv))));
        lines.Add((T("#PERI_sim_ts_i_mass"), rock.MassTonnes.ToString("N1", Inv) + " t"));
        if (info.HasOrbit)
            AddOrbitRows(lines, info);
        return lines;
    }

    private static void AddOrbitRows(List<(string, string)> lines, TrackingInfo info)
    {
        var none = T("#PERI_sim_ts_none");
        lines.Add((T("#PERI_sim_ts_i_apoapsis"), info.ApoapsisAltitudeMetres is double ap ? HudText.FormatDistance(ap) : none));
        lines.Add((T("#PERI_sim_ts_i_periapsis"), info.PeriapsisAltitudeMetres is double pe ? HudText.FormatDistance(pe) : none));
        lines.Add((T("#PERI_sim_ts_i_period"), info.PeriodSeconds is double period ? HudText.FormatSpan(period) : none));
        lines.Add((T("#PERI_sim_ts_i_eccentricity"), info.Eccentricity.ToString("F4", Inv)));
        lines.Add((T("#PERI_sim_ts_i_inclination"), info.InclinationDegrees.ToString("F2", Inv) + "°"));
        lines.Add((T("#PERI_sim_ts_i_speed"), HudText.FormatSpeed(info.SpeedMetresPerSecond)));
    }

    /// <summary>The info panel's lines (caption, value) for a row; <paramref name="info"/> is the session's reading for it.</summary>
    public static IReadOnlyList<(string Caption, string Value)> InfoRows(VesselListEntry row, TrackingInfo info)
    {
        var lines = new List<(string, string)>();
        var cls = ClassOf(row);
        lines.Add((T("#PERI_sim_ts_i_type"), TypeText(row)));
        if (row.SpaceObject is { } rock)
            return AsteroidInfoRows(row, rock, info, lines);
        lines.Add((T("#PERI_sim_ts_i_body"), row.BodyName));
        lines.Add((T("#PERI_sim_ts_i_situation"), VesselsToolModel.SituationText(row.Situation)));
        if (!string.IsNullOrEmpty(row.Biome))
            lines.Add((T("#PERI_sim_ts_i_biome"), row.Biome!));
        lines.Add((T("#PERI_sim_ts_i_crew"), info.Crew.Count == 0 ? T("#PERI_sim_ts_none") : string.Join(", ", info.CrewDescriptions ?? info.Crew)));
        if (info.HasOrbit)
            AddOrbitRows(lines, info);
        else
            lines.Add((T("#PERI_sim_ts_i_altitude"), HudText.FormatDistance(info.AltitudeMetres)));
        return lines;
    }
}
