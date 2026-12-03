// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// The result of <see cref="ModLoadOrder.Resolution"/>: the full ordered list of the installed mod folders, and the rows a dependency or a default rule moved or
/// placed (<see cref="Held"/>, for the mods page). A held row's reason is <c>needs:&lt;folder&gt;</c> (it loads after a folder it references), or <c>first</c> /
/// <c>last</c> (a default rule placed a mod the player has never placed).
/// </summary>
public sealed record ModLoadOrderResult(IReadOnlyList<string> Order, IReadOnlyList<(string Folder, string Reason)> Held);

/// <summary>
/// Plan 2008: the order the external mods load in. The stock game comes first and the bundled mods second, both outside this order; this arranges the
/// external folders. Names compare ignoring case.
/// </summary>
public static class ModLoadOrder
{
    /// <summary>The reason text of a row placed by a default <c>first</c> rule.</summary>
    public const string ReasonFirst = "first";

    /// <summary>The reason text of a row placed by a default <c>last</c> rule.</summary>
    public const string ReasonLast = "last";

    /// <summary>The prefix of the reason text of a row held by a dependency (the folder it needs follows it).</summary>
    public const string ReasonNeeds = "needs:";

    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Plan 2009: whether moving the row at <paramref name="from"/> to the gap <paramref name="slot"/> changes the order. A gap is numbered as the list
    /// stands: 0 above the first row, <paramref name="count"/> below the last. The gap just above or just below the row itself changes nothing.
    /// </summary>
    public static bool ChangesOrder(int count, int from, int slot) =>
        from >= 0 && from < count && slot >= 0 && slot <= count && slot != from && slot != from + 1;

    /// <summary>
    /// Plan 2009: <paramref name="order"/> with the row at <paramref name="from"/> taken out and put into the gap <paramref name="slot"/> (see
    /// <see cref="ChangesOrder"/>). The arrows move a row to the gap above the previous row (<c>from - 1</c>) or below the next (<c>from + 2</c>); a drag
    /// lands in the gap the pointer is nearest. A move that changes nothing returns the order as it was.
    /// </summary>
    public static IReadOnlyList<string> MoveToSlot(IReadOnlyList<string> order, int from, int slot)
    {
        ArgumentNullException.ThrowIfNull(order);
        var list = order.ToList();
        if (!ChangesOrder(list.Count, from, slot))
            return list;
        var row = list[from];
        list.RemoveAt(from);
        list.Insert(slot > from ? slot - 1 : slot, row);
        return list;
    }

    /// <summary>The ordered folders: <see cref="Resolution"/>'s order.</summary>
    public static IReadOnlyList<string> Resolve(
        IReadOnlyList<string> installed,
        IReadOnlyList<string>? saved,
        ModLoadOrderDefaults defaults,
        IReadOnlyDictionary<string, IReadOnlyList<string>> dependsOn,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? assemblyNames = null) =>
        Resolution(installed, saved, defaults, dependsOn, assemblyNames).Order;

    /// <summary>
    /// The load order of <paramref name="installed"/> (stock folders are dropped): the player's <paramref name="saved"/> order first, then the folders it does not
    /// list (new mods) placed after the last listed folder that sorts before them by name, then the default rules for the folders the player never placed
    /// (<c>first</c> to the front, <c>last</c> to the end), then a dependency pass: a folder loads after every folder it references, everything else keeps its place.
    /// A rule matches a folder by its name or by one of the assembly names it holds (<paramref name="assemblyNames"/>, by folder).
    /// </summary>
    public static ModLoadOrderResult Resolution(
        IReadOnlyList<string> installed,
        IReadOnlyList<string>? saved,
        ModLoadOrderDefaults defaults,
        IReadOnlyDictionary<string, IReadOnlyList<string>> dependsOn,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? assemblyNames = null)
    {
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(dependsOn);

        var canonical = new Dictionary<string, string>(Names);
        foreach (var f in installed)
        {
            var name = f?.Trim();
            if (string.IsNullOrEmpty(name) || ModFolderReport.IsStockFolder(name))
                continue;
            canonical.TryAdd(name, name);
        }

        // 1. The player's saved order, minus folders that are no longer installed or listed twice.
        var order = new List<string>();
        var placed = new HashSet<string>(Names);
        foreach (var s in saved ?? Array.Empty<string>())
        {
            var name = s?.Trim();
            if (string.IsNullOrEmpty(name) || !canonical.TryGetValue(name, out var folder) || !placed.Add(folder))
                continue;
            order.Add(folder);
        }

        // 2. New folders (never placed), in name order: each after the last listed folder that sorts before it, else at the end.
        var fresh = new HashSet<string>(Names);
        foreach (var folder in canonical.Values.Where(f => !placed.Contains(f)).OrderBy(f => f, Names))
        {
            fresh.Add(folder);
            var at = -1;
            for (var i = 0; i < order.Count; i++)
            {
                if (Names.Compare(order[i], folder) < 0)
                    at = i;
            }
            if (at < 0)
                order.Add(folder);
            else
                order.Insert(at + 1, folder);
        }

        // 3. Default rules, for folders the player never placed only.
        bool Matches(bool last, string folder)
        {
            if (!fresh.Contains(folder))
                return false;
            var names = assemblyNames is not null && assemblyNames.TryGetValue(folder, out var asms) ? asms : Array.Empty<string>();
            foreach (var rule in defaults.Rules)
            {
                if (rule.Last != last)
                    continue;
                if (Names.Equals(rule.Name, folder) || names.Any(a => Names.Equals(rule.Name, a)))
                    return true;
            }
            return false;
        }

        var firsts = order.Where(f => Matches(false, f)).ToList();
        var lasts = order.Where(f => !Matches(false, f) && Matches(true, f)).ToList();
        var middle = order.Where(f => !Matches(false, f) && !Matches(true, f)).ToList();
        var ruled = new List<string>(order.Count);
        ruled.AddRange(firsts);
        ruled.AddRange(middle);
        ruled.AddRange(lasts);

        // 4. Dependencies: a folder loads after the folders it references (depth first, so the referenced ones go in just before it).
        var position = new Dictionary<string, int>(Names);
        for (var i = 0; i < ruled.Count; i++)
            position[ruled[i]] = i;

        IReadOnlyList<string> NeedsOf(string folder)
        {
            if (!dependsOn.TryGetValue(folder, out var needs))
                return Array.Empty<string>();
            return needs.Where(n => n is not null && canonical.ContainsKey(n.Trim()) && !Names.Equals(n.Trim(), folder))
                .Select(n => canonical[n.Trim()]).Distinct(Names).ToList();
        }

        var heldBy = new Dictionary<string, string>(Names);
        foreach (var folder in ruled)
        {
            foreach (var need in NeedsOf(folder))
            {
                if (position[need] > position[folder])
                {
                    heldBy[folder] = ReasonNeeds + need;
                    break;
                }
            }
        }

        var result = new List<string>(ruled.Count);
        var emitted = new HashSet<string>(Names);
        var visiting = new HashSet<string>(Names);

        void Visit(string folder)
        {
            if (emitted.Contains(folder) || !visiting.Add(folder))
                return;
            foreach (var need in NeedsOf(folder))
                Visit(need);
            visiting.Remove(folder);
            if (emitted.Add(folder))
                result.Add(folder);
        }

        foreach (var folder in ruled)
            Visit(folder);

        var held = new List<(string Folder, string Reason)>();
        foreach (var folder in result)
        {
            if (heldBy.TryGetValue(folder, out var reason))
                held.Add((folder, reason));
            else if (Matches(false, folder))
                held.Add((folder, ReasonFirst));
            else if (Matches(true, folder))
                held.Add((folder, ReasonLast));
        }

        return new ModLoadOrderResult(result, held);
    }
}
