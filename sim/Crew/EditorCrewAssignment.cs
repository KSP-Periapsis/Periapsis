// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Crew;

/// <summary>A part of the draft with seats: its index in the draft (the craft file's part order), its name and the number of seats.</summary>
public readonly record struct EditorSeatedPart(int PartIndex, string PartName, int Capacity);

/// <summary>
/// The crew manifest of the vessel editor (plan 071c, shared by both heads in plan 275). Every seat of every crewed part holds a choice: the default fill, a named
/// person from the game's roster, or empty. Pressing a seat cycles it (<see cref="Next"/>); once any seat is chosen, <see cref="Manifest"/> is the manifest by part
/// index that travels with the launch (<see cref="LaunchCrew.ManifestByPartId"/> maps it onto the launched craft's parts). It is not saved into the craft file.
/// </summary>
public sealed class EditorCrewAssignment
{
    /// <summary>A seat that takes the default fill.</summary>
    public const string Auto = "(default)";

    /// <summary>A seat left empty.</summary>
    public const string Empty = "(empty)";

    private readonly CrewRoster _roster;
    private readonly Dictionary<int, string[]> _choices = new();

    /// <summary>Plan 408: the level stars of a member (the head gives the game's rule); null shows names only.</summary>
    public Func<CrewMember, string>? StarsOf { get; set; }

    /// <summary>Plan 408: a seat's choice as the editor shows it: a person as "Name (Trait ***--)", anything else as it is.</summary>
    public string Describe(string choice) =>
        _roster.Find(choice) is { } m ? choice + " (" + m.Role + (StarsOf is null ? "" : " " + StarsOf(m)) + ")" : choice;

    /// <param name="roster">The roster the seats are chosen from (the active game's, or the default).</param>
    public EditorCrewAssignment(CrewRoster roster)
    {
        Guard.ThrowIfNull(roster);
        _roster = roster;
    }

    /// <summary>
    /// The roster in a persistent save's text (a top-level <c>ROSTER</c> node, or one inside <c>GAME</c>), or the default roster when the text is missing, does not parse
    /// or holds none.
    /// </summary>
    public static CrewRoster RosterFromSave(string? persistentSaveText)
    {
        if (!string.IsNullOrEmpty(persistentSaveText))
        {
            var parsed = ConfigParser.Parse(persistentSaveText!);
            if (parsed.Success && parsed.File is not null)
            {
                var node = parsed.File.Nodes.FirstOrDefault(n => n.Name == CrewRosterConfig.RosterNode)
                           ?? parsed.File.Nodes.Where(n => n.Name == "GAME").SelectMany(n => n.Nodes)
                               .FirstOrDefault(n => n.Name == CrewRosterConfig.RosterNode);
                if (node is not null)
                    return CrewRosterConfig.Read(node);
            }
        }
        return CrewRoster.Default();
    }

    /// <summary>The parts of the draft that have seats, in draft order.</summary>
    /// <param name="draft">The draft.</param>
    /// <param name="capacityOf">The seats of a part, by part name (0 for none).</param>
    public static IReadOnlyList<EditorSeatedPart> SeatedParts(EditorAssemblyDraft draft, Func<string, int> capacityOf)
    {
        var parts = new List<EditorSeatedPart>();
        for (var i = 0; i < draft.Entries.Count; i++)
        {
            var capacity = capacityOf(draft.Entries[i].PartName);
            if (capacity > 0)
                parts.Add(new EditorSeatedPart(i, draft.Entries[i].PartName, capacity));
        }
        return parts;
    }

    /// <summary>The seats of a crewed part (every one the default until chosen); the array has one entry per seat.</summary>
    public string[] SeatsOf(int partIndex, int capacity)
    {
        if (!_choices.TryGetValue(partIndex, out var seats) || seats.Length != capacity)
        {
            seats = Enumerable.Repeat(Auto, capacity).ToArray();
            _choices[partIndex] = seats;
        }
        return seats;
    }

    /// <summary>Crew that can be chosen: player crew not lost or missing (anyone a save still shows aboard is released at launch), in roster order.</summary>
    public IReadOnlyList<string> Eligible() =>
        _roster.Members.Where(m => m.IsPlayerCrew && m.Status != CrewStatus.Lost && m.Status != CrewStatus.Missing).Select(m => m.Name).ToList();

    /// <summary>The seat's next choice: default, then each eligible person not seated elsewhere, then empty, then default again.</summary>
    public string Next(string current, int partIndex, int seatIndex)
    {
        var taken = new HashSet<string>(
            _choices.SelectMany(kv => kv.Value.Where((_, k) => !(kv.Key == partIndex && k == seatIndex))), StringComparer.Ordinal);
        var cycle = new List<string> { Auto };
        cycle.AddRange(Eligible().Where(n => !taken.Contains(n)));
        cycle.Add(Empty);
        var at = cycle.IndexOf(current);
        return cycle[(at + 1) % cycle.Count];
    }

    /// <summary>Cycles one seat to its next choice and returns the new choice.</summary>
    public string Cycle(int partIndex, int seatIndex, int capacity)
    {
        var seats = SeatsOf(partIndex, capacity);
        seats[seatIndex] = Next(seats[seatIndex], partIndex, seatIndex);
        return seats[seatIndex];
    }

    /// <summary>Puts a named person (or <see cref="Empty"/> or <see cref="Auto"/>) in a seat by cycling it, as the presses of a player would. False when the choice is not reachable.</summary>
    public bool Choose(int partIndex, int seatIndex, int capacity, string choice)
    {
        var seats = SeatsOf(partIndex, capacity);
        // The cycle is as long as the eligible crew plus two; one more press than that comes back where it started.
        for (var press = 0; press <= _roster.Members.Count + 2; press++)
        {
            if (seats[seatIndex] == choice)
                return true;
            Cycle(partIndex, seatIndex, capacity);
        }
        return seats[seatIndex] == choice;
    }

    /// <summary>True once any seat has been chosen.</summary>
    public bool Chosen => _choices.Values.Any(seats => seats.Any(n => n != Auto));

    /// <summary>Back to the default fill everywhere.</summary>
    public void Reset() => _choices.Clear();

    /// <summary>
    /// The manifest by part index: every crewed part's chosen names (default and empty seats left out), or null while every seat is the default (the launch then
    /// fills by the default rule).
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>>? Manifest()
    {
        if (!Chosen)
            return null;
        var manifest = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var kv in _choices)
            manifest[kv.Key] = kv.Value.Where(n => n != Auto && n != Empty).ToList();
        return manifest;
    }

    /// <summary>The manifest as text, one line per crewed part by index (<c>3 mk1pod_v2: A, B</c>): the form the heads' harnesses compare.</summary>
    public static string Describe(IReadOnlyDictionary<int, IReadOnlyList<string>>? manifest, EditorAssemblyDraft draft)
    {
        if (manifest is null)
            return "crew: default fill";
        var lines = new List<string>();
        foreach (var kv in manifest.OrderBy(kv => kv.Key))
        {
            var part = kv.Key >= 0 && kv.Key < draft.Entries.Count ? draft.Entries[kv.Key].PartName : "?";
            lines.Add($"crew {part}: {string.Join(", ", kv.Value)}");
        }
        return string.Join("\n", lines);
    }
}
