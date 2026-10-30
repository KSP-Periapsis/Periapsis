// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 375 in the editor draft: assignment with symmetry, copy with the part, the craft loader and writer, the corpus.</summary>
[Trait("Tier", "Install")]
public class ActionGroupsDraft375Tests
{
    private readonly ITestOutputHelper _out;

    public ActionGroupsDraft375Tests(ITestOutputHelper output) => _out = output;

    private static string Signature(EditorAssemblyDraft draft, PartCatalogue catalogue)
    {
        var rows = draft.Entries.Select(e => e.PartName + "|" + (e.LaunchSettings?.Actions?.Format() ?? "")).OrderBy(x => x, StringComparer.Ordinal);
        return string.Join("\n", rows);
    }

    [InstallFact]
    public void Assigning_on_one_member_of_a_symmetry_set_fills_the_set_and_removing_empties_it()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var checkedSets = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Ships"), "*.craft", SearchOption.AllDirectories))
        {
            var load = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(File.ReadAllText(file)), catalogue);
            if (load is not EditorAssemblyDraftCraftLoader.LoadResult.Success ok)
                continue;
            var draft = ok.Draft;
            foreach (var entry in draft.Entries)
            {
                var members = draft.GetGroupMembers(entry.EntryId);
                if (members.Count < 2)
                    continue;
                var actions = EditorActionGroups.ActionsOf(draft, catalogue, entry.EntryId);
                if (actions.Count == 0)
                    continue;
                var action = actions[0].Action;
                EditorActionGroups.Add(draft, entry.EntryId, action, ActionGroupFlags.Custom03);
                foreach (var m in members)
                {
                    var flags = ActionCatalogue.Effective(action, draft.ActionAssignmentsOf(m.EntryId));
                    Assert.True((flags & ActionGroupFlags.Custom03) != 0, file + " " + m.EntryId);
                }
                Assert.Single(EditorActionGroups.Contents(draft, catalogue, ActionGroupFlags.Custom03), r => r.EntryIds.Count == members.Count && r.Action.Key == action.Key);
                EditorActionGroups.Remove(draft, entry.EntryId, action, ActionGroupFlags.Custom03);
                foreach (var m in members)
                    Assert.Equal(0, (int)(ActionCatalogue.Effective(action, draft.ActionAssignmentsOf(m.EntryId)) & ActionGroupFlags.Custom03));
                checkedSets++;
                break;
            }
        }
        _out.WriteLine($"symmetry sets with an assignable action, assigned and removed across the whole set: {checkedSets} crafts");
        Assert.True(checkedSets > 5);
    }

    [InstallFact]
    public void Corpus_crafts_load_write_and_load_again_with_equal_assignments()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        int total = 0, loaded = 0, equal = 0, withAssigned = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*.craft", SearchOption.AllDirectories))
        {
            total++;
            var load = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(File.ReadAllText(file)), catalogue);
            if (load is not EditorAssemblyDraftCraftLoader.LoadResult.Success ok || ok.Draft.Entries.Count == 0)
                continue;
            loaded++;
            if (ok.Draft.Entries.Any(e => e.LaunchSettings?.Actions is { IsEmpty: false }))
                withAssigned++;
            var written = EditorAssemblyDraftCraftWriter.Write(ok.Draft, catalogue, "t");
            var again = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(written.ToConfigString()), catalogue);
            Assert.True(again is EditorAssemblyDraftCraftLoader.LoadResult.Success, file);
            if (Signature(ok.Draft, catalogue) == Signature(((EditorAssemblyDraftCraftLoader.LoadResult.Success)again).Draft, catalogue))
                equal++;
            else
                _out.WriteLine("DIFF " + file);
        }
        _out.WriteLine($"crafts loaded into the draft {loaded} of {total}; written and loaded again with equal assignments {equal} of {loaded}; with assignments beyond the defaults {withAssigned}");
        Assert.Equal(loaded, equal);
    }

    [InstallFact]
    public void A_part_placed_new_writes_its_default_group_and_a_removed_default_stays_removed()
    {
        var cat = PartCatalogue.FromText(@"
PART { name = lampA
 title = Lamp
 mass = 0.1
 MODULE { name = ModuleLight }
}");
        var draft = new EditorAssemblyDraft();
        var entryId = draft.PlaceRoot("lampA");
        Assert.Equal(ActionGroupFlags.Light, EditorActionGroups.ActionsOf(draft, cat, entryId).Single().Groups);
        var written = EditorAssemblyDraftCraftWriter.Write(draft, cat, "t");
        Assert.Contains("actionGroup = Light", written.ToConfigString());
        var action = EditorActionGroups.ActionsOf(draft, cat, entryId).Single().Action;
        EditorActionGroups.Remove(draft, entryId, action, ActionGroupFlags.Light);
        Assert.Empty(EditorActionGroups.Contents(draft, cat, ActionGroupFlags.Light));
        var text = EditorAssemblyDraftCraftWriter.Write(draft, cat, "t").ToConfigString();
        Assert.Contains("actionGroup = None", text);
        var reloaded = (EditorAssemblyDraftCraftLoader.LoadResult.Success)EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), cat);
        Assert.Empty(EditorActionGroups.Contents(reloaded.Draft, cat, ActionGroupFlags.Light));
    }
}
