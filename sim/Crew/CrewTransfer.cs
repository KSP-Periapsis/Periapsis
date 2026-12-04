// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Crew;

/// <summary>
/// Plan 758: moving a person from the part they sit in to another part of the same vessel (a docked vessel is one vessel: the dock merge joins the part lists and the seat maps). Pure
/// functions over the vessel's seat map (part id to the names seated, in seat order) and a capacity lookup, so the rules are tested without a session.
/// </summary>
public static class CrewTransfer
{
    /// <summary>The part a person sits in, or null when they are not in the map.</summary>
    public static string? PartOf(IReadOnlyDictionary<string, IReadOnlyList<string>>? crew, string name)
    {
        if (crew is null)
            return null;
        foreach (var (partId, names) in crew)
        {
            if (names.Contains(name))
                return partId;
        }
        return null;
    }

    /// <summary>
    /// Why <paramref name="name"/> cannot be moved to <paramref name="destinationPartId"/>, or null when they can: not aboard, already there, a part with no seats, a full part, or a blocked
    /// hatch (<paramref name="hatchBlocked"/> is asked for the part they leave and the part they enter; null means no hatch is ever blocked). The texts are the original's where it has them
    /// ("This part is full", "Hatch is obstructed").
    /// </summary>
    public static string? Refusal(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? crew,
        Func<string, int> capacityOf,
        string name,
        string destinationPartId,
        Func<string, bool>? hatchBlocked = null)
    {
        Guard.ThrowIfNull(capacityOf);
        if (PartOf(crew, name) is not { } source)
            return $"'{name}' is not aboard";
        if (string.Equals(source, destinationPartId, StringComparison.Ordinal))
            return "already in that part";
        var capacity = capacityOf(destinationPartId);
        if (capacity <= 0)
            return "that part has no seats";
        var seated = crew is not null && crew.TryGetValue(destinationPartId, out var inside) ? inside.Count : 0;
        if (seated >= capacity)
            return "This part is full.";
        if (hatchBlocked is not null && (hatchBlocked(source) || hatchBlocked(destinationPartId)))
            return "Hatch is obstructed.";
        return null;
    }

    /// <summary>
    /// True when the point just outside a part's hatch lies inside the box of another part (<see cref="Periapsis.Sim.Physics.PartBox"/>, any frame as long as the point is in the same one): the
    /// hatch is blocked <c>[H]</c>. The part's own box is not counted.
    /// </summary>
    public static bool HatchBlocked(Periapsis.Sim.Math.Vec3 probe, IReadOnlyList<Periapsis.Sim.Physics.PartBox> boxes, string ownPartId) =>
        HatchBlocker(probe, boxes, ownPartId) is not null;

    /// <summary>The id of the first other part whose box holds the point just outside a part's hatch, or null when nothing does (<see cref="HatchBlocked"/>).</summary>
    public static string? HatchBlocker(Periapsis.Sim.Math.Vec3 probe, IReadOnlyList<Periapsis.Sim.Physics.PartBox> boxes, string ownPartId, double marginMetres = 0.0)
    {
        foreach (var pb in boxes)
        {
            if (string.Equals(pb.PartInstanceId, ownPartId, StringComparison.Ordinal))
                continue;
            var box = pb.Box;
            var d = probe - box.Centre;
            if (System.Math.Abs(Periapsis.Sim.Math.Vec3.Dot(d, box.AxisX)) <= box.HalfExtents.X + marginMetres
                && System.Math.Abs(Periapsis.Sim.Math.Vec3.Dot(d, box.AxisY)) <= box.HalfExtents.Y + marginMetres
                && System.Math.Abs(Periapsis.Sim.Math.Vec3.Dot(d, box.AxisZ)) <= box.HalfExtents.Z + marginMetres)
                return pb.PartInstanceId;
        }
        return null;
    }

    /// <summary>The seats still free in a part: its capacity less who sits there (0 for a part with none).</summary>
    public static int FreeSeats(IReadOnlyDictionary<string, IReadOnlyList<string>>? crew, Func<string, int> capacityOf, string partId)
    {
        var capacity = capacityOf(partId);
        var seated = crew is not null && crew.TryGetValue(partId, out var inside) ? inside.Count : 0;
        return System.Math.Max(0, capacity - seated);
    }

    /// <summary>
    /// The seat map after <paramref name="name"/> moves to <paramref name="destinationPartId"/> (a new map; the input is not changed). The person takes the next free seat of the destination;
    /// a part left with nobody is dropped from the map. Call <see cref="Refusal"/> first: an unmovable person leaves the map as it is.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Move(IReadOnlyDictionary<string, IReadOnlyList<string>>? crew, string name, string destinationPartId)
    {
        var next = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (crew is null)
            return next;
        foreach (var (partId, names) in crew)
            next[partId] = names;
        if (PartOf(crew, name) is not { } source || string.Equals(source, destinationPartId, StringComparison.Ordinal))
            return next;
        var left = next[source].Where(n => !string.Equals(n, name, StringComparison.Ordinal)).ToList();
        if (left.Count > 0)
            next[source] = left;
        else
            next.Remove(source);
        var arriving = next.TryGetValue(destinationPartId, out var already) ? already.ToList() : new List<string>();
        arriving.Add(name);
        next[destinationPartId] = arriving;
        return next;
    }
}
