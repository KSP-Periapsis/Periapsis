// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>One row of a group's contents in the editor (plan 375): a part (or a symmetric set of them) and one of its actions.</summary>
/// <param name="PartName">The part's config name.</param>
/// <param name="Action">The catalogued action.</param>
/// <param name="EntryIds">Every draft entry the row stands for (a symmetric set counts as one row).</param>
public sealed record EditorGroupRow(string PartName, CatalogueAction Action, IReadOnlyList<string> EntryIds)
{
    /// <summary>The text of the row: "Solar panel: Toggle panels" (with a count for a set).</summary>
    public string Text(PartCatalogue catalogue)
    {
        var title = catalogue.TryGet(PartName, out var def) && def is not null && !string.IsNullOrWhiteSpace(def.Title) ? def.Title!.Trim() : PartName;
        return title + (EntryIds.Count > 1 ? " x" + EntryIds.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + ": " + Action.Label;
    }
}

/// <summary>
/// The editor's side of action groups (plan 375): what a part offers, the groups it is in, putting an action in or out of a group, and a
/// group's contents. Every change goes through <see cref="EditorAssemblyDraft.SetActionAssignments"/> with the whole symmetry set (owner
/// decision: counterparts are always assigned together), so undo (the draft snapshot), copying a part and the craft writer need nothing more.
/// </summary>
public static class EditorActionGroups
{
    /// <summary>The actions an entry offers and the groups each is in now (defaults included). Empty for a part with none.</summary>
    public static IReadOnlyList<(CatalogueAction Action, ActionGroupFlags Groups)> ActionsOf(EditorAssemblyDraft draft, PartCatalogue catalogue, string entryId)
    {
        if (!draft.TryGetEntry(entryId, out var entry) || !catalogue.TryGet(entry.PartName, out var def) || def is null)
            return Array.Empty<(CatalogueAction, ActionGroupFlags)>();
        var assignments = entry.LaunchSettings?.Actions;
        // Plan 1614: with a mod DLL provider, its modules' own actions too (and the port's duplicates out).
        return Periapsis.Sim.World.ExternalModules.EditorActions(def).Select(a => (a, ActionCatalogue.Effective(a, assignments))).ToList();
    }

    /// <summary>True when the entry's part offers at least one action to assign (a part with none is not selectable in the mode).</summary>
    public static bool HasActions(EditorAssemblyDraft draft, PartCatalogue catalogue, string entryId) => ActionsOf(draft, catalogue, entryId).Count > 0;

    /// <summary>Put <paramref name="action"/> of the entry (and every counterpart) in <paramref name="group"/>, keeping any other groups it is in.</summary>
    public static void Add(EditorAssemblyDraft draft, string entryId, CatalogueAction action, ActionGroupFlags group) =>
        Change(draft, entryId, action, flags => flags | group);

    /// <summary>Take <paramref name="action"/> of the entry (and every counterpart) out of <paramref name="group"/>.</summary>
    public static void Remove(EditorAssemblyDraft draft, string entryId, CatalogueAction action, ActionGroupFlags group) =>
        Change(draft, entryId, action, flags => flags & ~group);

    private static void Change(EditorAssemblyDraft draft, string entryId, CatalogueAction action, Func<ActionGroupFlags, ActionGroupFlags> edit)
    {
        var current = draft.ActionAssignmentsOf(entryId);
        var flags = edit(ActionCatalogue.Effective(action, current));
        draft.SetActionAssignments(entryId, ActionCatalogue.Set(current, action, flags), wholeSet: true);
    }

    /// <summary>The contents of a group: one row per symmetric set and action, in draft order.</summary>
    public static IReadOnlyList<EditorGroupRow> Contents(EditorAssemblyDraft draft, PartCatalogue catalogue, ActionGroupFlags group)
    {
        var rows = new List<EditorGroupRow>();
        var bySet = new Dictionary<(string Set, ActionKey Key), int>();
        foreach (var entry in draft.Entries)
        {
            if (!catalogue.TryGet(entry.PartName, out var def) || def is null)
                continue;
            foreach (var a in Periapsis.Sim.World.ExternalModules.EditorActions(def).Where(x => (ActionCatalogue.Effective(x, entry.LaunchSettings?.Actions) & group) != 0))
            {
                if (!string.IsNullOrEmpty(entry.SymmetryGroupId) && bySet.TryGetValue((entry.SymmetryGroupId!, a.Key), out var at))
                {
                    var ids = rows[at].EntryIds.Append(entry.EntryId).ToList();
                    rows[at] = rows[at] with { EntryIds = ids };
                    continue;
                }
                if (!string.IsNullOrEmpty(entry.SymmetryGroupId))
                    bySet[(entry.SymmetryGroupId!, a.Key)] = rows.Count;
                rows.Add(new EditorGroupRow(entry.PartName, a, new[] { entry.EntryId }));
            }
        }
        return rows;
    }

    /// <summary>How many actions a group holds (a symmetric set counts once per action), the count the group list shows.</summary>
    public static int Count(EditorAssemblyDraft draft, PartCatalogue catalogue, ActionGroupFlags group) => Contents(draft, catalogue, group).Count;
}
