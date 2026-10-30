// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 477: picking up one part of a symmetry set of a loaded craft takes the set with it (no copy stays attached).</summary>
[Trait("Tier", "Install")]
public class EditorSymmetryPickup477Tests
{
    private readonly ITestOutputHelper _out;

    public EditorSymmetryPickup477Tests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void Picking_up_one_part_of_a_loaded_symmetry_set_leaves_no_copy_attached()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        int crafts = 0, sets = 0, failures = 0;
        foreach (var file in Directory.EnumerateFiles(root, "*.craft", SearchOption.AllDirectories))
        {
            var load = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(File.ReadAllText(file)), catalogue);
            if (load is not EditorAssemblyDraftCraftLoader.LoadResult.Success ok || ok.Draft.Entries.Count == 0)
                continue;
            crafts++;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in ok.Draft.Entries.ToList())
            {
                if (entry.SymmetryGroupId is not { Length: > 0 } gid || !seen.Add(gid) || entry.EntryId == ok.Draft.RootEntryId)
                    continue;
                var draft = ok.Draft;
                var before = draft.CaptureState();
                var members = draft.GetGroupMembers(entry.EntryId).Select(m => m.EntryId).ToList();
                if (members.Count < 2)
                    continue;
                sets++;
                // The hand takes the set's method and count, so the copies show again in the hand and come back on placing.
                Assert.True(draft.AdoptSymmetryOf(entry.EntryId));
                Assert.True(draft.TryGetGroupSymmetryMethod(gid, out var method) && draft.ToolMethod == method);
                Assert.Equal(method == EditorSymmetryMethod.Radial ? System.Math.Min(2, members.Count) : members.Count, draft.RadialCount);
                var taken = draft.DetachBranchBreakingSymmetry(entry.EntryId);
                var takenIds = new HashSet<string>(taken.Select(t => t.EntryId), StringComparer.Ordinal);
                var left = members.Where(m => m != entry.EntryId && draft.Entries.Any(e => e.EntryId == m)).ToList();
                if (left.Count > 0 || !takenIds.Contains(entry.EntryId))
                {
                    failures++;
                    _out.WriteLine($"{Path.GetFileName(file)} group {gid}: {left.Count} copies stay attached");
                }
                draft.RestoreState(before);
            }
        }
        _out.WriteLine($"symmetry sets picked up across {crafts} crafts: {sets}; with a copy left behind: {failures}");
        Assert.True(sets > 5);
        Assert.Equal(0, failures);
    }
}
