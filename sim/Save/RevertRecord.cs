// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Config;
using Periapsis.Sim.Crew;

namespace Periapsis.Sim.Save;

/// <summary>
/// What a flight needs to be reverted (plan 324): the craft as it was at launch (its whole file text, so the revert survives the craft being edited or deleted),
/// the building it came from, the site it launched from, the universal time of the launch, and the pre-launch crew state. It travels with the save
/// (a <c>PERIAPSIS_REVERT</c> node at file scope, beside the roster), so a loaded save can still be reverted; a save without the node cannot.
/// </summary>
/// <param name="CraftName">The craft's name, for the line the player reads.</param>
/// <param name="CraftPath">The file the craft was launched from (informational; the revert uses <paramref name="CraftText"/>).</param>
/// <param name="Facility">The building it came from: <see cref="VabFacility"/> or <see cref="SphFacility"/>.</param>
/// <param name="Site">The site it launched from: <c>Pad</c> or <c>Runway</c> (the text <c>SpawnSite.ToString()</c> gives).</param>
/// <param name="LaunchUt">The universal time at the moment of launch.</param>
/// <param name="CraftText">The craft file's contents at launch.</param>
/// <param name="CrewManifest">The editor's crew choice by part index (the seats the player filled), or null.</param>
/// <param name="RosterBefore">The roster as it stood before the launch seated anyone, or null.</param>
/// <param name="LooseCraftTexts">Plan 1716: the editor's loose parts at the launch, one craft text per loose part (<see cref="EditorLooseParts"/>), or null for none. A revert to the building puts them back beside the craft.</param>
public sealed record RevertRecord(
    string CraftName,
    string CraftPath,
    string Facility,
    string Site,
    double LaunchUt,
    string CraftText,
    IReadOnlyDictionary<int, IReadOnlyList<string>>? CrewManifest = null,
    CrewRoster? RosterBefore = null,
    IReadOnlyList<string>? LooseCraftTexts = null)
{
    /// <summary>The node that holds the loose parts' craft texts (plan 1716), one base64 <c>craft</c> value each.</summary>
    public const string LooseNodeName = "LOOSE";

    /// <summary>The assembly building.</summary>
    public const string VabFacility = "VAB";

    /// <summary>The spaceplane hangar.</summary>
    public const string SphFacility = "SPH";

    /// <summary>The save node's name.</summary>
    public const string NodeName = "PERIAPSIS_REVERT";

    /// <summary>The record's format version, written so a later change can tell old records apart.</summary>
    public const int Version = 1;

    /// <summary>The record as a config node (the craft text is base64, so it is one line whatever it holds).</summary>
    public ConfigNode ToNode()
    {
        var kids = new List<ConfigElement>
        {
            new ConfigPair("version", Version.ToString(CultureInfo.InvariantCulture)),
            new ConfigPair("craftName", CraftName),
            new ConfigPair("craftPath", CraftPath),
            new ConfigPair("facility", Facility),
            new ConfigPair("site", Site),
            new ConfigPair("launchUt", ConfigWriter.FormatFloat(LaunchUt)),
            new ConfigPair("craft", Convert.ToBase64String(Encoding.UTF8.GetBytes(CraftText))),
        };
        if (CrewManifest is { Count: > 0 })
        {
            var crew = new ConfigNode("CREW");
            foreach (var pair in CrewManifest.OrderBy(p => p.Key))
                crew.Add(new ConfigPair("part" + pair.Key.ToString(CultureInfo.InvariantCulture), string.Join(",", pair.Value)));
            kids.Add(crew);
        }
        if (RosterBefore is not null)
            kids.Add(CrewRosterConfig.Write(RosterBefore));
        if (LooseCraftTexts is { Count: > 0 })
        {
            var loose = new ConfigNode(LooseNodeName);
            foreach (var text in LooseCraftTexts)
                loose.Add(new ConfigPair("craft", Convert.ToBase64String(Encoding.UTF8.GetBytes(text))));
            kids.Add(loose);
        }
        return new ConfigNode(NodeName, kids);
    }

    /// <summary>
    /// The record in a node, or null when the node is not a usable record (an unknown version, a missing craft, a site or building that is not one of ours, an
    /// unreadable craft text): a record that cannot revert is no record, and the revert options stay hidden.
    /// </summary>
    public static RevertRecord? FromNode(ConfigNode node)
    {
        Guard.ThrowIfNull(node);
        if (!string.Equals(First(node, "version"), Version.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            return null;
        var facility = First(node, "facility");
        var site = First(node, "site");
        var name = First(node, "craftName");
        var encoded = First(node, "craft");
        if (facility is not (VabFacility or SphFacility) || site is not ("Pad" or "Runway") || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(encoded))
            return null;
        if (!double.TryParse(First(node, "launchUt"), NumberStyles.Float, CultureInfo.InvariantCulture, out var ut) || ut < 0 || double.IsNaN(ut) || double.IsInfinity(ut))
            return null;
        string text;
        try
        {
            text = Encoding.UTF8.GetString(Convert.FromBase64String(encoded!));
        }
        catch (FormatException)
        {
            return null;
        }
        if (text.Length == 0)
            return null;
        Dictionary<int, IReadOnlyList<string>>? manifest = null;
        if (node.Nodes.FirstOrDefault(n => n.Name == "CREW") is { } crew)
        {
            manifest = new Dictionary<int, IReadOnlyList<string>>();
            foreach (var pair in crew.Pairs)
            {
                if (pair.Key.StartsWith("part", StringComparison.Ordinal)
                    && int.TryParse(pair.Key.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                    manifest[index] = pair.Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            }
            if (manifest.Count == 0)
                manifest = null;
        }
        CrewRoster? roster = node.Nodes.FirstOrDefault(n => n.Name == CrewRosterConfig.RosterNode) is { } rosterNode ? CrewRosterConfig.Read(rosterNode) : null;
        var loose = LooseTextsOf(node);
        return new RevertRecord(name!, First(node, "craftPath") ?? "", facility, site, ut, text, manifest, roster, loose.Count > 0 ? loose : null);
    }

    /// <summary>The loose parts' craft texts a record node holds (plan 1716); a value that is not base64 is left out, the rest are kept.</summary>
    private static List<string> LooseTextsOf(ConfigNode node)
    {
        var texts = new List<string>();
        if (node.Nodes.FirstOrDefault(n => n.Name == LooseNodeName) is not { } loose)
            return texts;
        foreach (var encoded in loose.GetValues("craft"))
        {
            try
            {
                texts.Add(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
            }
            catch (FormatException)
            {
            }
        }
        return texts;
    }

    /// <summary>The record in save text (a <c>PERIAPSIS_REVERT</c> node at file scope), or null when the text has none or it is not usable.</summary>
    public static RevertRecord? FromSaveFile(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var node = file.Nodes.FirstOrDefault(n => n.Name == NodeName);
        return node is null ? null : FromNode(node);
    }

    private static string? First(ConfigNode node, string key) => node.GetValues(key).Count > 0 ? node.GetValues(key)[0] : null;
}
