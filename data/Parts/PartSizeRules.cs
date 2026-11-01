// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>One chip of the catalogue's size filter (plan 412).</summary>
/// <param name="Id">The bulkhead profile id the chip stands for (<c>size1</c>, <c>mk2</c>, <c>srf</c>, ...), byte-matched to the part files.</param>
/// <param name="Label">What the chip says: a diameter for the size profiles ("1.25 m"), "Mk2", "Radial", or the id itself for a profile this table does not know.</param>
/// <param name="Count">How many of the parts the chips were made from carry the profile.</param>
public sealed record PartSizeChip(string Id, string Label, int Count);

/// <summary>
/// Plan 412: the parts grid's size filter. A part states the bulkhead profiles it fits (<c>bulkheadProfiles = size1, srf</c>, a comma list: the sizes of the stack nodes it can join
/// and whether it can sit on a side); the chips are the profiles found in the catalogue, the ones this table knows first in size order with a diameter for a label and the others after
/// them by id (a mod's own profile gets its chip without any change here). Several chips selected show the parts that carry any of them; none selected is no filter. A part that
/// lists no profile matches no chip, so it is hidden while a chip is on. The size classes (0.625 m, 1.25 m, 1.875 m, 2.5 m, 3.75 m, 5 m) are the stack node size numbers of docs/01.
/// </summary>
public static class PartSizeRules
{
    /// <summary>The profile ids this table labels, in chip order, with their labels. [H] our wording: the diameters are the stack node sizes the profiles name.</summary>
    public static readonly IReadOnlyList<(string Id, string Label)> Known = new[]
    {
        ("size0", "0.625 m"), ("size1", "1.25 m"), ("size1p5", "1.875 m"), ("size2", "2.5 m"), ("size3", "3.75 m"), ("size4", "5 m"),
        ("mk1", "Mk1"), ("mk2", "Mk2"), ("mk3", "Mk3"), ("srf", "Radial"),
    };

    /// <summary>The profile ids a part lists, trimmed and without repeats, in file order (empty when it lists none).</summary>
    public static IReadOnlyList<string> ProfilesOf(PartDefinition part)
    {
        var result = new List<string>();
        foreach (var value in part.SourceNode.GetValues("bulkheadProfiles"))
        {
            foreach (var piece in value.Split(','))
            {
                var id = piece.Trim();
                if (id.Length > 0 && !result.Contains(id, StringComparer.Ordinal))
                    result.Add(id);
            }
        }
        return result;
    }

    /// <summary>The sort rank of a part's size: the smallest position of its profiles in <see cref="Known"/> (an unknown profile ranks after the known ones, no profile last).</summary>
    public static int SizeRank(PartDefinition part)
    {
        var rank = int.MaxValue;
        foreach (var id in ProfilesOf(part))
        {
            var at = -1;
            for (var i = 0; i < Known.Count; i++)
                if (string.Equals(Known[i].Id, id, StringComparison.Ordinal))
                    at = i;
            rank = Math.Min(rank, at >= 0 ? at : Known.Count);
        }
        return rank;
    }

    /// <summary>The label of a profile id (the diameter or name for a known one, the id otherwise).</summary>
    public static string LabelOf(string id)
    {
        foreach (var (known, label) in Known)
            if (string.Equals(known, id, StringComparison.Ordinal))
                return label;
        return id;
    }

    /// <summary>The chips for a set of parts: every profile that occurs, the known ones in the table's order, then the others by id.</summary>
    public static IReadOnlyList<PartSizeChip> ChipsFor(IEnumerable<PartDefinition> parts)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in parts)
            foreach (var id in ProfilesOf(part))
                counts[id] = counts.GetValueOrDefault(id) + 1;
        var chips = new List<PartSizeChip>();
        foreach (var (id, label) in Known)
            if (counts.Remove(id, out var count))
                chips.Add(new PartSizeChip(id, label, count));
        foreach (var id in counts.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ThenBy(k => k, StringComparer.Ordinal))
            chips.Add(new PartSizeChip(id, id, counts[id]));
        return chips;
    }

    /// <summary>True when <paramref name="part"/> passes the filter: nothing selected passes every part, else the part must list at least one selected profile.</summary>
    public static bool Matches(PartDefinition part, IReadOnlyCollection<string> selected)
    {
        if (selected.Count == 0)
            return true;
        foreach (var id in ProfilesOf(part))
            if (selected.Contains(id))
                return true;
        return false;
    }

    /// <summary>The parts of <paramref name="parts"/> that pass the filter, in their order.</summary>
    public static IReadOnlyList<PartDefinition> Filter(IReadOnlyList<PartDefinition> parts, IReadOnlyCollection<string> selected)
    {
        if (selected.Count == 0)
            return parts;
        var result = new List<PartDefinition>();
        foreach (var part in parts)
            if (Matches(part, selected))
                result.Add(part);
        return result;
    }
}
