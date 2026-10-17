// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Sim.Crew;

/// <summary>
/// Reads and writes the roster as a <c>ROSTER</c> node of <c>KERBAL</c> children (plan 071a), per
/// <c>docs/01</c> §12.4.1. The node and key names and the enum values are save literals a stock-compatible
/// file must byte-match. Only <c>name</c>, <c>gender</c>, <c>type</c>, <c>trait</c> and <c>state</c> are
/// interpreted; every other pair and child node is kept in order and re-emitted verbatim.
/// </summary>
public static class CrewRosterConfig
{
    /// <summary>The roster node.</summary>
    public const string RosterNode = "ROSTER";

    /// <summary>One entry of the roster.</summary>
    public const string EntryNode = "KERBAL";

    private static readonly HashSet<string> Interpreted = new(StringComparer.Ordinal) { "name", "gender", "type", "trait", "state" };

    /// <summary>The roster in a <c>ROSTER</c> node; members without a name are skipped, duplicate names after the first are skipped.</summary>
    public static CrewRoster Read(ConfigNode rosterNode)
    {
        Guard.ThrowIfNull(rosterNode);
        var roster = new CrewRoster();
        foreach (var entry in rosterNode.Nodes.Where(n => n.Name == EntryNode))
        {
            var name = First(entry, "name");
            if (string.IsNullOrEmpty(name) || roster.Find(name!) is not null)
                continue;
            var status = ReadStatus(First(entry, "state"));
            // Plan 334: a missing member's return time is ours to keep and rewrite; on anyone else the pair stays a preserved, verbatim one.
            double? respawn = null;
            if (status == CrewStatus.Missing
                && double.TryParse(First(entry, "inactiveTimeEnd"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var due))
                respawn = due;
            var preserved = entry.Children.Where(c => c is ConfigNode || c is ConfigPair p && !Interpreted.Contains(p.Key)
                && !(respawn is not null && p.Key == "inactiveTimeEnd")).ToList();
            roster.Add(new CrewMember(
                name!,
                ReadRole(First(entry, "trait")),
                status,
                Female: string.Equals(First(entry, "gender"), "Female", StringComparison.Ordinal),
                SaveType: First(entry, "type") ?? CrewMember.CrewType,
                Preserved: preserved,
                RespawnAtUt: respawn));
        }
        return roster;
    }

    /// <summary>The roster as a <c>ROSTER</c> node.</summary>
    public static ConfigNode Write(CrewRoster roster)
    {
        Guard.ThrowIfNull(roster);
        var entries = new List<ConfigElement>();
        foreach (var m in roster.Members)
        {
            var kids = new List<ConfigElement>
            {
                new ConfigPair("name", m.Name),
                new ConfigPair("gender", m.Female ? "Female" : "Male"),
                new ConfigPair("type", m.SaveType),
                new ConfigPair("trait", WriteRole(m.Role)),
                new ConfigPair("state", WriteStatus(m.Status)),
            };
            if (m.Status == CrewStatus.Missing && m.RespawnAtUt is double due)
                kids.Add(new ConfigPair("inactiveTimeEnd", due.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            if (m.Preserved is { } preserved)
                kids.AddRange(preserved);
            entries.Add(new ConfigNode(EntryNode, kids));
        }
        return new ConfigNode(RosterNode, entries);
    }

    private static string? First(ConfigNode node, string key) => node.GetValues(key).FirstOrDefault();

    /// <summary>Save <c>trait</c> → role; unknown → pilot.</summary>
    public static CrewRole ReadRole(string? trait) => trait switch
    {
        "Engineer" => CrewRole.Engineer,
        "Scientist" => CrewRole.Scientist,
        "Tourist" => CrewRole.Tourist,
        _ => CrewRole.Pilot,
    };

    /// <summary>Role → save <c>trait</c>.</summary>
    public static string WriteRole(CrewRole role) => role switch
    {
        CrewRole.Engineer => "Engineer",
        CrewRole.Scientist => "Scientist",
        CrewRole.Tourist => "Tourist",
        _ => "Pilot",
    };

    /// <summary>
    /// Save <c>state</c> → status. <c>Available</c> and the older numeral <c>0</c> are available;
    /// <c>Assigned</c> and <c>1</c> are assigned (§12.4.1: the numerals occur in 3 training saves, and the
    /// 2 aboard crew carrying a state numeral carry <c>1</c>); <c>Dead</c> is lost; <c>Missing</c> is kept as missing.
    /// </summary>
    public static CrewStatus ReadStatus(string? state) => state switch
    {
        "Assigned" or "1" => CrewStatus.Assigned,
        "Dead" => CrewStatus.Lost,
        "Missing" => CrewStatus.Missing,
        _ => CrewStatus.Available,
    };

    /// <summary>Status → save <c>state</c>. On EVA is written as assigned: in the reference saves an EVA person is the <c>crew</c> of their one-part EVA vessel and <c>Assigned</c> (2 of 2, docs/01 §12.4.1).</summary>
    public static string WriteStatus(CrewStatus status) => status switch
    {
        CrewStatus.Assigned or CrewStatus.Eva => "Assigned",
        CrewStatus.Lost => "Dead",
        CrewStatus.Missing => "Missing",
        _ => "Available",
    };
}
