// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Crew;

/// <summary>
/// A part instance with crew capacity (plan 071a §3).
/// </summary>
/// <param name="PartInstanceId">The part's unique identifier in a vessel.</param>
/// <param name="Capacity">Number of seats available.</param>
/// <param name="IsRoot">Whether this is the root command part.</param>
public readonly record struct SeatPart(string PartInstanceId, int Capacity, bool IsRoot);

/// <summary>
/// Pure functions for crew assignment: filling seats from a roster by default, applying an
/// explicit manifest, and marking crew as assigned (plan 071a §4).
/// </summary>
public static class CrewAssignment
{
    /// <summary>
    /// Fill seats from the roster by default: if the root part has capacity, its first seat
    /// gets the first available pilot (if any); then remaining seats are filled part by part
    /// in list order (root first), each seat taking the next available member, pilots first,
    /// then everyone else in roster order. Never exceed a part's capacity; never seat anyone
    /// twice; parts with capacity 0 are absent from the result; parts with no one seated are
    /// absent. Does not change the roster — the caller sets statuses.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DefaultFill(
        IReadOnlyList<SeatPart> parts,
        CrewRoster roster)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(roster);

        var occupancy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        // Pilots first, then everyone else, each group in roster order.
        var queue = new List<CrewMember>(roster.Assignable.Where(m => m.Role == CrewRole.Pilot));
        // Plan 640: a tourist is seated only by a choice (the original's default crew is the professions).
        queue.AddRange(roster.Assignable.Where(m => m.Role != CrewRole.Pilot && m.Role != CrewRole.Tourist));

        // Root first (its first seat therefore gets the first pilot), then the other parts in order.
        var ordered = parts.Where(p => p.IsRoot).Concat(parts.Where(p => !p.IsRoot));
        foreach (var part in ordered)
        {
            if (part.Capacity <= 0 || occupancy.ContainsKey(part.PartInstanceId))
                continue;
            var seats = new List<string>();
            while (seats.Count < part.Capacity && queue.Count > 0)
            {
                seats.Add(queue[0].Name);
                queue.RemoveAt(0);
            }
            if (seats.Count > 0)
                occupancy[part.PartInstanceId] = seats;
        }

        return AsReadOnly(occupancy);
    }

    /// <summary>
    /// Apply a manifest to the occupancy: keeps, per part, only names that exist in the
    /// roster, are assignable, are not already used, and fit the capacity (extra names
    /// dropped); parts not in <paramref name="parts"/> are ignored.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ApplyManifest(
        IReadOnlyList<SeatPart> parts,
        CrewRoster roster,
        IReadOnlyDictionary<string, IReadOnlyList<string>> manifest)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(roster);
        Guard.ThrowIfNull(manifest);

        var occupancy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var partDict = parts.ToDictionary(p => p.PartInstanceId, p => p, StringComparer.Ordinal);
        var autoSeats = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (partId, names) in manifest)
        {
            if (!partDict.TryGetValue(partId, out var part) || part.Capacity == 0)
                continue;

            var validNames = new List<string>();
            var autos = 0;

            foreach (var name in names)
            {
                // Plan 832: a seat the player left on "default fill" is filled below by the default pick; an empty seat stays empty.
                if (name == AutoSeat)
                {
                    autos++;
                    continue;
                }
                if (name == EmptySeat)
                    continue;
                if (usedNames.Contains(name))
                    continue; // Already seated

                var member = roster.Find(name);
                if (member == null || !member.IsAssignable)
                    continue; // Not in roster or not available

                if (validNames.Count >= part.Capacity)
                    break; // Part is full

                validNames.Add(name);
                usedNames.Add(name);
            }

            if (validNames.Count > 0)
                occupancy[partId] = validNames;
            if (autos > 0)
                autoSeats[partId] = autos;
        }

        if (autoSeats.Count > 0)
        {
            // The default pick (pilots first, then the professions, tourists only by choice) for the seats left on "default fill", root first.
            var queue = new List<CrewMember>(roster.Assignable.Where(m => m.Role == CrewRole.Pilot && !usedNames.Contains(m.Name)));
            queue.AddRange(roster.Assignable.Where(m => m.Role != CrewRole.Pilot && m.Role != CrewRole.Tourist && !usedNames.Contains(m.Name)));
            foreach (var part in parts.Where(p => p.IsRoot).Concat(parts.Where(p => !p.IsRoot)))
            {
                if (!autoSeats.TryGetValue(part.PartInstanceId, out var wanted))
                    continue;
                autoSeats.Remove(part.PartInstanceId);
                if (!occupancy.TryGetValue(part.PartInstanceId, out var seated))
                    seated = new List<string>();
                var room = System.Math.Min(wanted, part.Capacity - seated.Count);
                while (room-- > 0 && queue.Count > 0)
                {
                    seated.Add(queue[0].Name);
                    usedNames.Add(queue[0].Name);
                    queue.RemoveAt(0);
                }
                if (seated.Count > 0)
                    occupancy[part.PartInstanceId] = seated;
            }
        }

        return AsReadOnly(occupancy);
    }

    /// <summary>Plan 832: in a manifest list, a seat the player left on the default fill.</summary>
    public const string AutoSeat = "(default)";

    /// <summary>Plan 832: in a manifest list, a seat the player left empty.</summary>
    public const string EmptySeat = "(empty)";

    /// <summary>
    /// Set every seated member's status to Assigned.
    /// </summary>
    public static void MarkAssigned(
        CrewRoster roster,
        IReadOnlyDictionary<string, IReadOnlyList<string>> occupancy)
    {
        Guard.ThrowIfNull(roster);
        Guard.ThrowIfNull(occupancy);

        foreach (var names in occupancy.Values)
        {
            foreach (var name in names)
            {
                roster.SetStatus(name, CrewStatus.Assigned);
            }
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> AsReadOnly(
        Dictionary<string, List<string>> occupancy)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (partId, names) in occupancy)
        {
            result[partId] = names.AsReadOnly();
        }
        return result;
    }
}
