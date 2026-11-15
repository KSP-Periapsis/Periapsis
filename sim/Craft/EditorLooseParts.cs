// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The editor's loose parts (plan 1716): the entries not connected to the root, drawn see-through in the building. A craft file holds only the craft (a parentless
/// part makes it fail to load), so each loose part and everything hanging under it is written as a craft file of its own, the way a subassembly is (poses, stages,
/// settings and symmetry sets as they stand). The group of texts travels with the launch record (<see cref="Save.RevertRecord.LooseCraftTexts"/>), and a revert to the
/// building reads them back at their own poses.
/// </summary>
public static class EditorLooseParts
{
    /// <summary>One craft text per loose part (the free entry and what hangs under it), in draft order. Empty when every part is connected to the root.</summary>
    public static IReadOnlyList<string> WriteGroups(EditorAssemblyDraft draft, PartCatalogue catalogue)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(catalogue);
        var texts = new List<string>();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in draft.Entries)
        {
            if (draft.IsConnectedToRoot(entry.EntryId) || covered.Contains(entry.EntryId))
                continue;
            var top = TopOf(draft, entry.EntryId);
            foreach (var member in draft.GetSubtree(top))
                covered.Add(member.EntryId);
            var branch = draft.ExtractBranch(top);
            var document = EditorAssemblyDraftCraftWriter.Write(branch, catalogue, EditorCraftFiles.LaunchShipName, "", EditorCraftFiles.TypeOf(draft.Facility));
            texts.Add(document.ToConfigString());
        }
        return texts;
    }

    /// <summary>
    /// Puts the loose parts of <paramref name="texts"/> back into <paramref name="draft"/> as free entries at their saved poses (fresh ids, stages and symmetry sets kept).
    /// Returns the number of parts restored; <paramref name="problems"/> names what did not come back (a text that does not read, a part the catalogue does not hold).
    /// </summary>
    public static int Restore(EditorAssemblyDraft draft, PartCatalogue catalogue, IReadOnlyList<string>? texts, out IReadOnlyList<string> problems)
    {
        Guard.ThrowIfNull(draft);
        Guard.ThrowIfNull(catalogue);
        var found = new List<string>();
        problems = found;
        if (texts is null || texts.Count == 0)
            return 0;
        var restored = 0;
        foreach (var text in texts)
        {
            var parsed = ConfigParser.Parse(text);
            if (!parsed.Success || parsed.File is null)
            {
                found.Add("A loose part's file does not parse; the part is not restored.");
                continue;
            }
            var document = CraftDocument.Parse(parsed.File);
            if (EditorAssemblyDraftCraftLoader.Load(document, catalogue) is not EditorAssemblyDraftCraftLoader.LoadResult.Success success)
            {
                found.Add("A loose part's file does not load; the part is not restored.");
                continue;
            }
            if (success.Missing is { Any: true } missing)
                found.Add(missing.Notice);
            if (success.Draft.Entries.Count == 0)
            {
                found.Add("A loose part's file holds no part; it is not restored.");
                continue;
            }
            var branch = EditorSubassembly.FromDraft(success.Draft, document.Ship ?? "", "");
            draft.RestoreEntries(branch.Entries);
            foreach (var (group, method) in branch.GroupMethods)
                draft.SetGroupMethod(group, method);
            var highest = branch.Entries.Max(e => e.Stage ?? -1);
            while (draft.StageCount <= highest)
                draft.AddStage();
            restored += branch.Entries.Count;
        }
        return restored;
    }

    /// <summary>The free entry a loose part hangs from: its parents walked up to the one with no parent (cycle-guarded).</summary>
    private static string TopOf(EditorAssemblyDraft draft, string entryId)
    {
        var current = entryId;
        var visited = new HashSet<string>(StringComparer.Ordinal) { current };
        while (draft.TryGetEntry(current, out var entry) && entry.ParentEntryId is { } parent && visited.Add(parent))
            current = parent;
        return current;
    }
}
