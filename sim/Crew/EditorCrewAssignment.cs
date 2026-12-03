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
    public const string Auto = CrewAssignment.AutoSeat;

    /// <summary>A seat left empty.</summary>
    public const string Empty = CrewAssignment.EmptySeat;

    private readonly CrewRoster _roster;
    private readonly Dictionary<int, string[]> _choices = new();

    /// <summary>Plan 408: the level stars of a member (the head gives the game's rule); null shows names only.</summary>
    public Func<CrewMember, string>? StarsOf { get; set; }

    /// <summary>Plan 408: a seat's choice as the editor shows it: a person as "Name (Trait ***--)", anything else as it is.</summary>
    public string Describe(string choice) =>
        _roster.Find(choice) is { } m ? choice + " (" + m.Role + (StarsOf is null || m.Role == CrewRole.Tourist ? "" : " " + StarsOf(m)) + ")" : choice;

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

    /// <summary>
    /// People a launch can really seat (<see cref="CrewMember.IsAssignable"/>: available). A restored or carried-over choice is kept only for these, because the launch drops anyone else
    /// (aboard a craft left on the pad, say): the seat then shows the default fill, which is what the launch and the refusal check count.
    /// </summary>
    private IReadOnlyList<string> Available() => _roster.Assignable.Select(m => m.Name).ToList();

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

    /// <summary>
    /// Plan 640: everything one seat can be set to, in the order a list shows it: empty (the seat left unfilled, as in the original), the default fill, then each eligible person not seated elsewhere (tourists included, last). The seat's own current
    /// person is included.
    /// </summary>
    public IReadOnlyList<string> Options(int partIndex, int seatIndex)
    {
        var taken = new HashSet<string>(
            _choices.SelectMany(kv => kv.Value.Where((_, k) => !(kv.Key == partIndex && k == seatIndex))), StringComparer.Ordinal);
        var people = Eligible().Where(n => !taken.Contains(n)).ToList();
        bool Tourist(string n) => _roster.Find(n) is { Role: CrewRole.Tourist };
        var list = new List<string> { Empty, Auto };
        list.AddRange(people.Where(n => !Tourist(n)));
        list.AddRange(people.Where(Tourist));
        return list;
    }

    /// <summary>Plan 640: sets one seat to a choice from <see cref="Options"/> directly (a list pick, not a cycle). False when the choice is not one of them.</summary>
    public bool Set(int partIndex, int seatIndex, int capacity, string choice)
    {
        if (!Options(partIndex, seatIndex).Contains(choice))
            return false;
        SeatsOf(partIndex, capacity)[seatIndex] = choice;
        Touch();
        return true;
    }

    private static int s_stamp;

    /// <summary>Plan 471: changes (to a number no other assignment ever had) whenever a seat is chosen or the choices are cleared, so a reader of who sits where (the stage readout's mass) can tell it must look again.</summary>
    public int Version { get; private set; } = System.Threading.Interlocked.Increment(ref s_stamp);

    private void Touch() => Version = System.Threading.Interlocked.Increment(ref s_stamp);

    /// <summary>Cycles one seat to its next choice and returns the new choice.</summary>
    public string Cycle(int partIndex, int seatIndex, int capacity)
    {
        var seats = SeatsOf(partIndex, capacity);
        seats[seatIndex] = Next(seats[seatIndex], partIndex, seatIndex);
        Touch();
        return seats[seatIndex];
    }

    /// <summary>
    /// Plan 471: how many people sit in each crewed part of the draft if it were launched now, by entry id: the manifest's names when a seat was chosen, else the default fill of the
    /// roster (the same rules the launch applies, <see cref="CrewAssignment"/>). Parts nobody sits in are left out. The editor's mass and delta-v readouts weigh these people.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="capacityOf">The seats of a part, by part name (0 for none).</param>
    public IReadOnlyDictionary<string, int> OccupiedByEntryId(EditorAssemblyDraft draft, Func<string, int> capacityOf)
    {
        var seated = SeatedParts(draft, capacityOf);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (seated.Count == 0)
            return result;
        var parts = seated.Select(s => new SeatPart(draft.Entries[s.PartIndex].EntryId, s.Capacity, draft.Entries[s.PartIndex].ParentEntryId is null)).ToList();
        IReadOnlyDictionary<string, IReadOnlyList<string>> occupancy;
        if (LaunchManifest(draft, capacityOf) is { } manifest)
        {
            var byId = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var kv in manifest)
            {
                if (kv.Key >= 0 && kv.Key < draft.Entries.Count)
                    byId[draft.Entries[kv.Key].EntryId] = kv.Value;
            }
            occupancy = CrewAssignment.ApplyManifest(parts, _roster, byId);
        }
        else
        {
            occupancy = CrewAssignment.DefaultFill(parts, _roster);
        }
        foreach (var kv in occupancy)
        {
            if (kv.Value.Count > 0)
                result[kv.Key] = kv.Value.Count;
        }
        return result;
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
    public void Reset()
    {
        _choices.Clear();
        Touch();
    }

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

    /// <summary>
    /// Plan 832: why the craft may not launch, or null: nobody would be aboard (by the seats as chosen, the default fill where a seat is on it) and no part is a probe core
    /// (a command module that needs no crew), so nothing could control it.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="capacityOf">The seats of a part, by part name (0 for none).</param>
    /// <param name="isProbeCore">Whether a part, by part name, is a probe core.</param>
    public string? LaunchRefusal(EditorAssemblyDraft draft, Func<string, int> capacityOf, Func<string, bool> isProbeCore)
    {
        if (draft.Entries.Any(e => isProbeCore(e.PartName)) || OccupiedByEntryId(draft, capacityOf).Values.Sum() > 0)
            return null;
        return "Cannot launch: nobody is aboard and the craft has no probe core, so nothing could control it. Put someone in a seat or add a probe core.";
    }

    /// <summary>
    /// Plan 832: the manifest that travels with the launch and into the revert record, by part index: for every crewed part of the draft one entry per seat, a name,
    /// <see cref="Empty"/> or <see cref="Auto"/> (<see cref="CrewAssignment.ApplyManifest"/> seats the default pick in an <see cref="Auto"/> seat, and none in an empty one).
    /// Null while every seat is the default (the launch fills by the default rule).
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>>? LaunchManifest(EditorAssemblyDraft draft, Func<string, int> capacityOf)
    {
        if (!Chosen)
            return null;
        var manifest = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var part in SeatedParts(draft, capacityOf))
            manifest[part.PartIndex] = SeatsOf(part.PartIndex, part.Capacity).ToList();
        return manifest;
    }

    /// <summary>
    /// Plan 832: puts the choices of a <see cref="LaunchManifest"/> back (the revert to the building reopens the craft with the crew the player chose). A seat whose person is no longer
    /// eligible, or is already seated, goes back to the default fill; a crewed part the manifest does not list keeps the default.
    /// </summary>
    public void Restore(IReadOnlyDictionary<int, IReadOnlyList<string>>? manifest, EditorAssemblyDraft draft, Func<string, int> capacityOf)
    {
        _choices.Clear();
        if (manifest is not null)
        {
            var eligible = new HashSet<string>(Available(), StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in SeatedParts(draft, capacityOf))
            {
                if (!manifest.TryGetValue(part.PartIndex, out var listed))
                    continue;
                var seats = new string[part.Capacity];
                for (var i = 0; i < seats.Length; i++)
                {
                    var choice = i < listed.Count ? listed[i] : Empty;
                    seats[i] = choice is Auto or Empty ? choice : eligible.Contains(choice) && used.Add(choice) ? choice : Auto;
                }
                _choices[part.PartIndex] = seats;
            }
        }
        Touch();
    }

    /// <summary>
    /// Plan 832: takes over the choices of the assignment this one replaces (the editor makes a new one every time it opens, from the roster as the game has it then): a person who can
    /// still be chosen keeps the seat, anyone else goes back to the default fill.
    /// </summary>
    public void Adopt(EditorCrewAssignment previous)
    {
        Guard.ThrowIfNull(previous);
        _choices.Clear();
        var eligible = new HashSet<string>(Available(), StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kv in previous._choices.OrderBy(kv => kv.Key))
            _choices[kv.Key] = kv.Value.Select(c => c is Auto or Empty ? c : eligible.Contains(c) && used.Add(c) ? c : Auto).ToArray();
        Touch();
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
