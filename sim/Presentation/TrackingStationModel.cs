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
    public const string EmptyText = "No vessels in flight";

    /// <summary>The list's text when the filter hides everything that is there.</summary>
    public const string EmptyFilterText = "Nothing of this kind";

    /// <summary>The length of a home day in seconds (the data's home body turns in 6 hours); the date line counts in these.</summary>
    public const double DaySeconds = 21600.0;

    /// <summary>Days in a home year (426 days of 6 hours, the data's home orbit).</summary>
    public const int DaysPerYear = 426;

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
            return "comet"; // plan 799
        if (cls != TrackingClass.Craft && cls != TrackingClass.Debris)
            return ClassText(cls);
        return (row.TypeName ?? (cls == TrackingClass.Debris ? VesselTypes.Debris : VesselTypes.Ship)).ToLowerInvariant();
    }

    /// <summary>The class in a row's words.</summary>
    public static string ClassText(TrackingClass cls) => cls switch
    {
        TrackingClass.Debris => "debris",
        TrackingClass.Crew => "crew",
        TrackingClass.Flag => "flag",
        TrackingClass.Asteroid => "asteroid",
        _ => "craft",
    };

    /// <summary>Plan 688: the type word of an asteroid nobody tracks (the install's "Unknown Object" text, <c>#autoLOC_6002224</c>).</summary>
    public const string UnknownObjectType = "unknown object";

    /// <summary>Plan 688: the name a row is listed under: an asteroid nobody tracks is "Unknown Object" (docs/41 §5 [P]), anything else its own name.</summary>
    public static string DisplayName(VesselListEntry row) => row.SpaceObject is { Tracked: false } ? "Unknown Object" : row.Name;

    /// <summary>The filter's label, without its count.</summary>
    public static string FilterText(TrackingFilter filter) => filter switch
    {
        TrackingFilter.Craft => "Craft",
        TrackingFilter.Debris => "Debris",
        TrackingFilter.Crew => "Crew",
        TrackingFilter.Flags => "Flags",
        TrackingFilter.Asteroids => "Asteroids",
        _ => "All",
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
        ? string.Format(Inv, "The vessel is removed from the game. {0} crew aboard are back in the roster at once.", crewCount)
        : TerminateText(crewCount, respawnHours);

    /// <summary>The terminate confirm's question.</summary>
    public static string TerminateTitle(string name) => "Terminate " + name + "?";

    /// <summary>The terminate confirm's text: what happens to the vessel and to its <paramref name="crewCount"/> crew.</summary>
    public static string TerminateText(int crewCount) => TerminateText(crewCount, RespawnHours);

    /// <summary>The terminate confirm's text under a game's respawn timer (plan 402): <paramref name="respawnHours"/> hours, or infinite when missing crew never return.</summary>
    public static string TerminateText(int crewCount, double respawnHours) => crewCount <= 0
        ? "The vessel is removed from the game."
        : double.IsInfinity(respawnHours)
            ? string.Format(Inv, "The vessel is removed from the game. {0} crew aboard go missing and do not return.", crewCount)
            : string.Format(Inv, "The vessel is removed from the game. {0} crew aboard go missing and return to the roster in {1:0.#} hours.", crewCount, respawnHours);

    /// <summary>The recover confirm's question.</summary>
    public static string RecoverTitle(string name) => "Recover " + name + "?";

    /// <summary>The recover confirm's text.</summary>
    public static string RecoverText(int crewCount, Periapsis.Sim.Career.RecoveryFundsLines? payout = null) =>
        (crewCount <= 0
            ? "The vessel is taken back to the space centre."
            : "The vessel is taken back to the space centre. Crew return to the roster.")
        + (payout is { } p
            ? " Expected payout: " + p.Total.ToString("N0", Inv) + " funds (" + (p.DistanceMetres / 1000.0).ToString("N1", Inv) + " km from the space centre, " + (p.Fraction * 100.0).ToString("0.#", Inv) + " % of the value)."
            : "");

    /// <summary>The line shown once a vessel has been removed.</summary>
    public static string RemovalMessage(VesselRemovalRecord record) => record.How == VesselRemoval.Recover
        ? record.Name + " recovered" + (record.Crew.Count > 0 ? ", " + record.Crew.Count.ToString(Inv) + " crew back in the roster" : "")
        : record.Name + " terminated" + (record.Crew.Count > 0 ? ", " + record.Crew.Count.ToString(Inv) + (record.CrewReturnedAtOnce ? " crew back in the roster" : " crew missing") : "");

    /// <summary>The universal time as a date: "Year 1, Day 3, 04:12:07" (day and year of the home body).</summary>
    public static string FormatUniversalTime(double universalTime)
    {
        var total = universalTime < 0 ? 0.0 : universalTime;
        var days = (long)(total / DaySeconds);
        var secondOfDay = (long)(total - days * DaySeconds);
        var year = days / DaysPerYear + 1;
        var day = days % DaysPerYear + 1;
        return string.Format(Inv, "Year {0}, Day {1}, {2:00}:{3:00}:{4:00}", year, day, secondOfDay / 3600, secondOfDay % 3600 / 60, secondOfDay % 60);
    }

    /// <summary>
    /// Plan 688: an asteroid's info lines. Untracked, only what a sighting gives (body, size class, the time it has left) and the four the install's text calls unknown (<c>#autoLOC_6002226-9</c>:
    /// speed, altitude, object type, mass); tracked, the class, the radius [H] and mass, then the orbit like any vessel's.
    /// </summary>
    private static IReadOnlyList<(string Caption, string Value)> AsteroidInfoRows(VesselListEntry row, SpaceObjectRow rock, TrackingInfo info, List<(string, string)> lines)
    {
        lines.Add(("Body", row.BodyName));
        lines.Add(("Size class", Periapsis.Sim.SpaceObjects.SpaceObjectRules.Letter(rock.SizeClass).ToString()));
        if (!rock.Tracked)
        {
            lines.Add(("Speed", "unknown"));
            lines.Add(("Altitude", "unknown"));
            lines.Add(("Object type", "unknown"));
            lines.Add(("Mass", "unknown"));
            if (rock.SecondsLeft is double left)
                lines.Add(("Time left", HudText.FormatSpan(left)));
            return lines;
        }
        if (rock.CometType is { } cometType)
            lines.Add(("Orbit type", cometType)); // plan 799: the COMET_ORBIT_TYPE name
        lines.Add(("Radius", "about " + rock.RadiusMetres.ToString("0.#", Inv) + " m"));
        lines.Add(("Mass", rock.MassTonnes.ToString("N1", Inv) + " t"));
        if (info.HasOrbit)
        {
            lines.Add(("Apoapsis", info.ApoapsisAltitudeMetres is double ap ? HudText.FormatDistance(ap) : "none"));
            lines.Add(("Periapsis", info.PeriapsisAltitudeMetres is double pe ? HudText.FormatDistance(pe) : "none"));
            lines.Add(("Period", info.PeriodSeconds is double period ? HudText.FormatSpan(period) : "none"));
            lines.Add(("Eccentricity", info.Eccentricity.ToString("F4", Inv)));
            lines.Add(("Inclination", info.InclinationDegrees.ToString("F2", Inv) + "°"));
            lines.Add(("Speed", HudText.FormatSpeed(info.SpeedMetresPerSecond)));
        }
        return lines;
    }

    /// <summary>The info panel's lines (caption, value) for a row; <paramref name="info"/> is the session's reading for it.</summary>
    public static IReadOnlyList<(string Caption, string Value)> InfoRows(VesselListEntry row, TrackingInfo info)
    {
        var lines = new List<(string, string)>();
        var cls = ClassOf(row);
        lines.Add(("Type", TypeText(row)));
        if (row.SpaceObject is { } rock)
            return AsteroidInfoRows(row, rock, info, lines);
        lines.Add(("Body", row.BodyName));
        lines.Add(("Situation", VesselsToolModel.SituationText(row.Situation)));
        if (!string.IsNullOrEmpty(row.Biome))
            lines.Add(("Biome", row.Biome!));
        lines.Add(("Crew", info.Crew.Count == 0 ? "none" : string.Join(", ", info.CrewDescriptions ?? info.Crew)));
        if (info.HasOrbit)
        {
            lines.Add(("Apoapsis", info.ApoapsisAltitudeMetres is double ap ? HudText.FormatDistance(ap) : "none"));
            lines.Add(("Periapsis", info.PeriapsisAltitudeMetres is double pe ? HudText.FormatDistance(pe) : "none"));
            lines.Add(("Period", info.PeriodSeconds is double period ? HudText.FormatSpan(period) : "none"));
            lines.Add(("Eccentricity", info.Eccentricity.ToString("F4", Inv)));
            lines.Add(("Inclination", info.InclinationDegrees.ToString("F2", Inv) + "°"));
            lines.Add(("Speed", HudText.FormatSpeed(info.SpeedMetresPerSecond)));
        }
        else
        {
            lines.Add(("Altitude", HudText.FormatDistance(info.AltitudeMetres)));
        }
        return lines;
    }
}
