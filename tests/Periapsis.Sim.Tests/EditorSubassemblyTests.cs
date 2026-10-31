// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 751: a branch of the craft saved as a subassembly file and put on a craft again: the file keeps stages and poses, an instance shares no id, the stages merge, one side of a symmetry set is saved.</summary>
public class EditorSubassemblyTests
{
    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n mass = 0.1\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    private static readonly PartDefinition Pod = Part("podA", " node_stack_bottom = 0,-0.5,0,0,-1,0,1\n node_attach = 0.4,0,0,1,0,0", "1,0,1,1,0");
    private static readonly PartDefinition Tank = Part("tankA", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.625,0,0,1,0,0,1");
    private static readonly PartDefinition Fin = Part("finA", " node_attach = 0,0,0,1,0,0", "0,1,0,1,1");

    private static PartCatalogue Catalogue => new(new[] { Pod, Tank, Fin });

    private static Func<string, PartDefinition?> Lookup => name => new[] { Pod, Tank, Fin }.FirstOrDefault(p => p.Name == name);

    private static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);

    /// <summary>pod, tank, tank2 (stage 3), two fins on tank2 as a radial pair (stage 4); five stage slots.</summary>
    private static (EditorAssemblyDraft Draft, string Pod, string Tank, string Tank2, List<string> Fins) Craft()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var tank = draft.Attach(pod, Node(Pod, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
        var tank2 = draft.Attach(tank, Node(Tank, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
        var fins = new List<string>();
        for (var i = 0; i < 2; i++)
            fins.Add(draft.AttachAt(tank2, Node(Tank, "node_attach"), "finA", Node(Fin, "node_attach"), new Pose(new Vec3(0.625 * (i == 0 ? 1 : -1), -3.5, 0), Quat.Identity)));
        draft.FormGroup(fins, EditorSymmetryMethod.Radial);
        for (var i = 0; i < 5; i++)
            draft.AddStage();
        draft.AssignStage(tank2, 3);
        draft.AssignStage(fins[0], 4);
        return (draft, pod, tank, tank2, fins);
    }

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "periapsis-sub-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void A_saved_branch_keeps_its_stage_numbers_and_its_place_and_loads_back_with_the_same_parts()
    {
        var (draft, _, tank, tank2, fins) = Craft();
        var doc = EditorSubassembly.Extract(draft, tank, Catalogue, "Booster", "two lines\nof text");
        Assert.Equal(4, doc.Parts.Count);
        Assert.Equal("Debris", doc.GetHeader("vesselType"));
        Assert.DoesNotContain('\n', doc.Description!);

        var loaded = EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(doc.ToConfigString()), Catalogue);
        var back = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(loaded).Draft;
        Assert.Equal(4, back.Entries.Count);
        Assert.Equal("tankA", back.Entries[0].PartName);
        Assert.Null(back.Entries[0].ParentEntryId);
        draft.TryGetEntry(tank, out var original);
        Assert.True((back.Entries[0].AssemblyPose.Position - original.AssemblyPose.Position).Magnitude < 1e-4, "the root stays where it was, not re-centred");
        Assert.Equal(5, back.StageCount); // stage 4 is the highest: not renumbered from 0
        var stages = back.Entries.Select(e => e.Stage).OrderBy(s => s ?? -1).ToList();
        Assert.Equal(new int?[] { null, 3, 4, 4 }, stages);
        Assert.Equal("two lines\nof text", EditorSubassembly.DecodeDescription(doc.Description));
    }

    [Fact]
    public void Saving_one_side_of_a_symmetry_set_saves_only_that_side_and_a_set_inside_the_branch_stays()
    {
        var (draft, _, tank, _, fins) = Craft();
        var oneFin = draft.ExtractBranch(fins[0]);
        Assert.Single(oneFin.Entries);
        Assert.Null(oneFin.Entries[0].SymmetryGroupId);
        Assert.Null(oneFin.Entries[0].ParentEntryId);

        var wholeTank = draft.ExtractBranch(tank);
        Assert.Equal(2, wholeTank.Entries.Count(e => e.PartName == "finA" && e.SymmetryGroupId is { Length: > 0 }));
        Assert.True(wholeTank.TryGetGroupSymmetryMethod(wholeTank.Entries.First(e => e.PartName == "finA").SymmetryGroupId!, out var method));
        Assert.Equal(EditorSymmetryMethod.Radial, method);
        Assert.Equal(4, EditorSubassembly.PartCount(draft, tank));
    }

    [Fact]
    public void A_line_that_reaches_a_part_outside_the_branch_is_left_out_of_the_file()
    {
        var (draft, pod, tank, tank2, _) = Craft();
        var line = draft.AttachAt(tank2, Node(Tank, "node_attach"), "finA", Node(Fin, "node_attach"), new Pose(new Vec3(0, -2, 0.6), Quat.Identity));
        draft.SetFuelLineTarget(line, pod);
        Assert.DoesNotContain(draft.ExtractBranch(tank).Entries, e => e.EntryId == line);
        draft.SetFuelLineTarget(line, tank);
        Assert.Contains(draft.ExtractBranch(tank).Entries, e => e.EntryId == line);
    }

    [Fact]
    public void Two_instances_of_one_file_share_no_entry_or_group_id()
    {
        var (draft, _, tank, _, _) = Craft();
        var folder = TempFolder();
        try
        {
            var path = SubassemblyLibrary.Save(draft, tank, Catalogue, "Booster", "", folder);
            var a = EditorSubassembly.Instantiate(path, Catalogue, out var problem);
            var b = EditorSubassembly.Instantiate(path, Catalogue, out _);
            Assert.True(a is not null && b is not null, problem);
            var ids = new HashSet<string>(a!.Entries.Select(e => e.EntryId).Concat(b!.Entries.Select(e => e.EntryId)));
            Assert.Equal(8, ids.Count);
            var groups = new HashSet<string>(a.Entries.Concat(b.Entries).Select(e => e.SymmetryGroupId).OfType<string>());
            Assert.Equal(2, groups.Count);
            Assert.All(a.Entries.Skip(1), e => Assert.Contains(e.ParentEntryId, a.Entries.Select(x => x.EntryId)));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    private static (EditorAssemblyDraft Draft, SubassemblyBranch Branch, EditorCommitResult Result) Attach(int targetStages, string? populate = null, int copies = 1)
    {
        var (source, _, tank, _, _) = Craft();
        var folder = TempFolder();
        SubassemblyBranch? branch;
        try
        {
            var path = SubassemblyLibrary.Save(source, tank, Catalogue, "Booster", "", folder);
            branch = EditorSubassembly.Instantiate(path, Catalogue, out _);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
        Assert.NotNull(branch);

        var target = new EditorAssemblyDraft();
        var pod = target.PlaceRoot("podA");
        var own = target.Attach(pod, Node(Pod, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
        for (var i = 0; i < targetStages; i++)
            target.AddStage();
        if (targetStages > 0)
            target.AssignStage(own, 1);
        if (populate is not null)
        {
            // every slot has a part, so the numbers are all in use
            var parked = target.Attach(own, Node(Tank, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
            target.AssignStage(parked, 0);
            target.AssignStage(pod, 2);
        }
        var anchor = populate is not null ? target.Entries[^1].EntryId : own;
        var candidate = new EditorCandidate(anchor, Node(Tank, "node_stack_bottom"), Node(Tank, "node_stack_top"), Surface: false);
        var held = branch!.Entries;
        var result = EditorPlacement.Commit(target, Lookup, new EditorInHand(Tank, held), candidate, Pose.Identity, null, Vec3.UnitY);
        EditorSubassembly.ApplyCarried(target, branch, result.EntryMaps);
        return (target, branch, result);
    }

    [Fact]
    public void Attached_stages_merge_into_the_crafts_same_numbered_stages_and_the_gap_a_craft_without_them_leaves_is_closed()
    {
        var (target, _, result) = Attach(targetStages: 2);
        Assert.Equal(6, target.Entries.Count);
        // The craft has stages 0 and 1; the subassembly's 3 and 4 would leave slot 2 empty: closed up.
        Assert.Equal(4, target.StageCount);
        var tank2 = target.Entries.First(e => e.ParentEntryId == result.RootEntryId && e.PartName == "tankA");
        Assert.Equal(2, tank2.Stage);
        Assert.All(target.Entries.Where(e => e.PartName == "finA"), e => Assert.Equal(3, e.Stage));
        Assert.Contains(target.Entries, e => e.Stage == 1 && e.PartName == "tankA" && e.EntryId != tank2.EntryId);
    }

    [Fact]
    public void Attached_stages_share_a_row_with_the_crafts_own_part_of_the_same_number()
    {
        var (target, _, result) = Attach(targetStages: 5, populate: "yes");
        Assert.Equal(5, target.StageCount); // nothing opened: slots 3 and 4 exist already
        var rows = target.GetStages();
        var three = rows.Single(r => r.Index == 3).Members;
        Assert.Single(three);
        Assert.Equal("tankA", three[0].PartName);
        Assert.Equal(2, rows.Single(r => r.Index == 4).Members.Count); // the two fins
        Assert.Contains(target.Entries, e => e.Stage == 2 && e.PartName == "podA");
    }

    [Fact]
    public void An_attached_set_inside_the_branch_is_still_a_set_with_its_method_and_the_whole_attach_is_one_undo_step()
    {
        var (source, _, tank, _, _) = Craft();
        var folder = TempFolder();
        try
        {
            var path = SubassemblyLibrary.Save(source, tank, Catalogue, "Booster", "", folder);
            var branch = EditorSubassembly.Instantiate(path, Catalogue, out _)!;
            var target = new EditorAssemblyDraft { ToolMethod = EditorSymmetryMethod.Mirror };
            var pod = target.PlaceRoot("podA");
            var history = new EditorDraftHistory();
            history.Reset(target);
            var candidate = new EditorCandidate(pod, Node(Pod, "node_stack_bottom"), Node(Tank, "node_stack_top"), Surface: false);
            var result = EditorPlacement.Commit(target, Lookup, new EditorInHand(Tank, branch.Entries), candidate, Pose.Identity, null, Vec3.UnitY);
            EditorSubassembly.ApplyCarried(target, branch, result.EntryMaps);
            var fins = target.Entries.Where(e => e.PartName == "finA").ToList();
            Assert.Equal(2, fins.Count);
            Assert.Equal(2, target.GetGroupMembers(fins[0].EntryId).Count);
            Assert.True(target.TryGetGroupSymmetryMethod(fins[0].SymmetryGroupId!, out var method));
            Assert.Equal(EditorSymmetryMethod.Radial, method);
            Assert.Equal(5, target.Entries.Count);
            Assert.True(history.Commit(target));
            Assert.Equal(1, history.UndoDepth);
            target.RestoreState(history.Undo()!);
            Assert.Single(target.Entries); // the whole attached set goes in one step
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_symmetry_of_three_attaches_three_distinct_branches_each_with_its_own_stages()
    {
        var (source, _, tank, tank2, fins) = Craft();
        var folder = TempFolder();
        try
        {
            // The subassembly is a fin with its own child: here a tank stands in as the child of a pod-like root.
            var path = SubassemblyLibrary.Save(source, tank2, Catalogue, "Pair", "", folder);
            var branch = EditorSubassembly.Instantiate(path, Catalogue, out var problem);
            Assert.True(branch is not null, problem);
            var target = new EditorAssemblyDraft { ToolMethod = EditorSymmetryMethod.Mirror, RadialCount = 3 };
            var hull = target.PlaceRoot("tankA");
            target.AddStage();
            var surface = new EditorCandidate(hull, Node(Tank, "node_attach"), Node(Tank, "node_attach"), Surface: true);
            var ghost = new Pose(new Vec3(0.625, 0.3, 0.2), Quat.Identity);
            var result = EditorPlacement.Commit(target, Lookup, new EditorInHand(Tank, branch!.Entries), surface, ghost, null, Vec3.UnitY);
            EditorSubassembly.ApplyCarried(target, branch, result.EntryMaps);
            Assert.Equal(3, result.LandedRoots.Count);
            Assert.Equal(3, result.EntryMaps!.Count);
            var allNew = result.EntryMaps.SelectMany(m => m.Values).ToList();
            Assert.Equal(allNew.Count, allNew.Distinct().Count());
            Assert.Equal(1 + 3 * branch.Entries.Count, target.Entries.Count);
            var stagedTank = branch.Entries.First(b => b.Stage == 3).EntryId;
            foreach (var map in result.EntryMaps)
            {
                // the same numbers in every copy; the craft had one stage, the subassembly's 3 and 4 close up to 1 and 2
                Assert.Equal(1, target.Entries.Single(e => e.EntryId == map[stagedTank]).Stage);
            }
            Assert.Equal(3, target.StageCount);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
        Assert.NotEmpty(fins);
        Assert.NotNull(tank);
    }

    [Fact]
    public void A_file_saved_in_the_hangar_is_the_same_rigid_assembly_in_either_building()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.SPH);
        var root = draft.PlaceRoot("tankA", new Pose(new Vec3(1, 2, 3), Quat.Identity));
        var folder = TempFolder();
        try
        {
            var path = SubassemblyLibrary.Save(draft, root, Catalogue, "Tube", "", folder);
            var doc = CraftDocument.Parse(Periapsis.Data.Config.ConfigParser.ParseFile(path).File!);
            Assert.Equal("SPH", doc.Type);
            // The file keeps the world frame (the hangar's root turns the draft a quarter), the branch the draft frame it was built in: a stack along +Y in both buildings.
            var branch = EditorSubassembly.Instantiate(path, Catalogue, out _)!;
            Assert.True((branch.Entries[0].AssemblyPose.Position - new Vec3(1, 2, 3)).Magnitude < 1e-4);
            Assert.True(branch.Entries[0].AssemblyPose.Rotation.Rotate(Vec3.UnitY).Y > 0.999);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_library_lists_saves_overwrites_by_name_and_deletes_the_file_and_its_picture_only()
    {
        var (draft, _, tank, _, _) = Craft();
        var folder = TempFolder();
        try
        {
            Assert.Empty(SubassemblyLibrary.List(folder, Catalogue));
            Assert.False(SubassemblyLibrary.Exists(folder, "Booster"));
            var path = SubassemblyLibrary.Save(draft, tank, Catalogue, "Booster", "text", folder);
            Assert.True(SubassemblyLibrary.Exists(folder, "Booster"));
            SubassemblyLibrary.Save(draft, tank, Catalogue, "Another", "", folder);
            var list = SubassemblyLibrary.List(folder, Catalogue);
            Assert.Equal(new[] { "Another", "Booster" }, list.Select(i => i.Name));
            var booster = list.Single(i => i.Name == "Booster");
            Assert.Equal(4, booster.PartCount);
            Assert.Equal("text", booster.Description);
            Assert.Null(booster.Problem);
            Assert.Equal(0.4, booster.MassTonnes, 6);
            Assert.EndsWith(Path.Combine("@thumbs", "Booster.png"), booster.PicturePath);

            Directory.CreateDirectory(Path.GetDirectoryName(booster.PicturePath)!);
            File.WriteAllText(booster.PicturePath, "png");
            Assert.True(SubassemblyLibrary.Delete(path));
            Assert.False(File.Exists(path));
            Assert.False(File.Exists(booster.PicturePath));
            Assert.Single(SubassemblyLibrary.List(folder, Catalogue));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_subassembly_with_a_part_the_catalogue_lacks_is_listed_with_the_reason_and_cannot_be_held()
    {
        var (draft, _, tank, _, _) = Craft();
        var folder = TempFolder();
        try
        {
            var path = SubassemblyLibrary.Save(draft, tank, Catalogue, "Booster", "", folder);
            var thin = new PartCatalogue(new[] { Pod, Tank });
            var info = SubassemblyLibrary.List(folder, thin).Single();
            Assert.False(string.IsNullOrEmpty(info.Problem));
            Assert.Null(EditorSubassembly.Instantiate(path, thin, out var problem));
            Assert.False(string.IsNullOrEmpty(problem));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_save_as_subassembly_row_is_the_heads_to_add_and_running_it_changes_nothing()
    {
        var (draft, _, tank, _, _) = Craft();
        var row = Periapsis.Sim.Presentation.PartWindowModel.SaveSubassemblyRow;
        Assert.Equal(Periapsis.Sim.Presentation.PartWindowModel.EditorActionSaveSubassembly, row.Id);
        Assert.Equal("Save as subassembly", row.Label);
        Assert.True(row.Enabled);
        // The shared model adds no row of its own (a part with no setting has no rows).
        Assert.DoesNotContain(Periapsis.Sim.Presentation.PartWindowModel.BuildEditor(draft, tank, Tank, "Tank").Actions, a => a.Id == row.Id);
        var before = draft.CaptureState();
        Assert.Null(Periapsis.Sim.Presentation.PartWindowModel.ApplyEditor(draft, tank, Tank, Periapsis.Sim.Presentation.PartWindowModel.EditorActionSaveSubassembly));
        Assert.True(draft.MatchesState(before));
    }

    [Fact]
    public void A_locked_part_blocks_the_attach_with_the_message_of_a_locked_part()
    {
        var (draft, _, tank, _, _) = Craft();
        var branch = EditorSubassembly.FromDraft(draft.ExtractBranch(tank), "Booster", "");
        Assert.Null(EditorSubassembly.BlockedReason(branch, null, null));
        Assert.Null(EditorSubassembly.BlockedReason(branch, _ => true, n => "locked " + n));
        Assert.Equal("locked tankA", EditorSubassembly.BlockedReason(branch, n => n != "tankA", n => "locked " + n));
    }
}
