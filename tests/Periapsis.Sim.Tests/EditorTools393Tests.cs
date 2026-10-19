// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 393: re-root, moving the whole craft, undo and redo, and a revert reopening the craft as it was launched.</summary>
public class EditorTools393Tests
{
    private const string Parts = @"
PART
{
 name = podA
 rescaleFactor = 1
 node_stack_bottom = 0,-0.5,0,0,-1,0,1
 node_attach = 0.3,0,0,1,0,0,0
 attachRules = 1,1,1,1,0
}
PART
{
 name = tankA
 rescaleFactor = 1
 node_stack_top = 0,1,0,0,1,0,1
 node_stack_bottom = 0,-1,0,0,-1,0,1
 node_attach = 0.5,0,0,1,0,0,0
 attachRules = 1,1,1,1,0
}
PART
{
 name = engineA
 rescaleFactor = 1
 node_stack_top = 0,0.5,0,0,1,0,1
 attachRules = 1,0,1,0,0
}
PART
{
 name = finA
 rescaleFactor = 1
 node_attach = -0.1,0,0,-1,0,0,0
 attachRules = 0,1,0,0,0
}
";

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);

    private static AttachmentNode Node(string part, string key) => Catalogue.ByName[part].GetAttachmentNodes().First(n => n.Key == key);

    private sealed record Craft(EditorAssemblyDraft Draft, string Pod, string Tank, string Engine, string FinLeft, string FinRight);

    /// <summary>A pod, a tank under it, an engine under that and a pair of fins on the tank (a symmetry group); the engine is staged.</summary>
    private static Craft Build(EditorFacility facility = EditorFacility.VAB)
    {
        var draft = new EditorAssemblyDraft(facility);
        var pod = draft.PlaceRoot("podA");
        var tank = draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        var engine = draft.Attach(tank, Node("tankA", "node_stack_bottom"), "engineA", Node("engineA", "node_stack_top"));
        var tankPose = draft.Entries.First(e => e.EntryId == tank).AssemblyPose;
        var finLeft = draft.AttachAt(tank, Node("tankA", "node_attach"), "finA", Node("finA", "node_attach"), new Pose(tankPose.Position + new Vec3(0.55, -0.4, 0), Quat.Identity));
        var finRight = draft.AttachAt(tank, Node("tankA", "node_attach"), "finA", Node("finA", "node_attach"),
            new Pose(tankPose.Position + new Vec3(-0.55, -0.4, 0), Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI)));
        draft.FormGroup(new[] { finLeft, finRight }, EditorSymmetryMethod.Mirror);
        draft.AddStage();
        draft.AssignStage(engine, 0);
        return new Craft(draft, pod, tank, engine, finLeft, finRight);
    }

    private static EditorAssemblyDraftEntry Get(EditorAssemblyDraft draft, string id) => draft.Entries.First(e => e.EntryId == id);

    private static void Near(Vec3 expected, Vec3 actual) => Assert.True((expected - actual).Magnitude < 1e-9, $"expected {expected.X},{expected.Y},{expected.Z} got {actual.X},{actual.Y},{actual.Z}");

    // ---- re-root -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Reroot_on_the_engine_reverses_the_stack_links_and_changes_nothing_else()
    {
        var c = Build();
        var before = c.Draft.Entries.ToDictionary(e => e.EntryId);
        Assert.True(c.Draft.ReRoot(c.Engine));

        Assert.Equal(c.Engine, c.Draft.RootEntryId);
        Assert.Equal(c.Engine, c.Draft.Entries[0].EntryId);
        Assert.Null(Get(c.Draft, c.Engine).ParentEntryId);
        Assert.Null(Get(c.Draft, c.Engine).ParentNodeKey);

        // The tank hangs under the engine: the engine's top node holds it by its bottom node. The pod hangs under the tank by the tank's top node.
        var tank = Get(c.Draft, c.Tank);
        Assert.Equal(c.Engine, tank.ParentEntryId);
        Assert.Equal("node_stack_top", tank.ParentNodeKey);
        Assert.Equal("node_stack_bottom", tank.ChildNodeKey);
        var pod = Get(c.Draft, c.Pod);
        Assert.Equal(c.Tank, pod.ParentEntryId);
        Assert.Equal("node_stack_top", pod.ParentNodeKey);
        Assert.Equal("node_stack_bottom", pod.ChildNodeKey);
        // The fins stay on the tank.
        Assert.Equal(c.Tank, Get(c.Draft, c.FinLeft).ParentEntryId);
        Assert.Equal(c.Tank, Get(c.Draft, c.FinRight).ParentEntryId);

        // Occupancy follows the links: the tank's two stack nodes are both taken, as before.
        Assert.True(c.Draft.IsNodeOccupied(c.Tank, "node_stack_top"));
        Assert.True(c.Draft.IsNodeOccupied(c.Tank, "node_stack_bottom"));
        Assert.True(c.Draft.IsNodeOccupied(c.Engine, "node_stack_top"));
        Assert.False(c.Draft.IsNodeOccupied(c.Pod, "node_stack_top"));

        // Poses, symmetry group, stage and part set are untouched; everything is still connected to the (new) root.
        Assert.Equal(before.Count, c.Draft.Entries.Count);
        foreach (var e in c.Draft.Entries)
        {
            var old = before[e.EntryId];
            Assert.True(old.AssemblyPose.Equals(e.AssemblyPose));
            Assert.Equal(old.SymmetryGroupId, e.SymmetryGroupId);
            Assert.Equal(old.Stage, e.Stage);
            Assert.True(c.Draft.IsConnectedToRoot(e.EntryId));
        }
        Assert.Equal(2, c.Draft.GetGroupMembers(c.FinLeft).Count);
        Assert.Equal(EditorSymmetryMethod.Mirror, Method(c.Draft, c.FinLeft));
        // Breadth first from the new root, as a saved file loads: engine, tank, then the tank's children in their old order.
        Assert.Equal(new[] { c.Engine, c.Tank, c.Pod, c.FinLeft, c.FinRight }, c.Draft.Entries.Select(e => e.EntryId).ToArray());
    }

    private static EditorSymmetryMethod Method(EditorAssemblyDraft draft, string id)
    {
        Assert.True(draft.TryGetGroupSymmetryMethod(Get(draft, id).SymmetryGroupId!, out var method));
        return method;
    }

    [Fact]
    public void Reroot_there_and_back_gives_the_original_links()
    {
        var c = Build();
        var original = c.Draft.Entries.ToDictionary(e => e.EntryId);
        Assert.True(c.Draft.ReRoot(c.Engine));
        Assert.True(c.Draft.ReRoot(c.Pod));
        Assert.Equal(c.Pod, c.Draft.RootEntryId);
        foreach (var e in c.Draft.Entries)
        {
            var old = original[e.EntryId];
            Assert.Equal(old.ParentEntryId, e.ParentEntryId);
            Assert.Equal(old.ParentNodeKey, e.ParentNodeKey);
            Assert.Equal(old.ChildNodeKey, e.ChildNodeKey);
            Assert.True(old.AssemblyPose.Equals(e.AssemblyPose));
        }
    }

    [Fact]
    public void Reroot_on_a_surface_mounted_fin_reverses_the_surface_link_and_the_group_stays_whole()
    {
        var c = Build();
        Assert.True(c.Draft.ReRoot(c.FinLeft));
        Assert.Equal(c.FinLeft, c.Draft.RootEntryId);
        var tank = Get(c.Draft, c.Tank);
        Assert.Equal(c.FinLeft, tank.ParentEntryId);
        Assert.Equal("node_attach", tank.ParentNodeKey);
        Assert.Equal("node_attach", tank.ChildNodeKey);
        // The pod, engine and the other fin still hang off the tank; the twin keeps its group.
        Assert.Equal(c.Tank, Get(c.Draft, c.Engine).ParentEntryId);
        Assert.Equal(c.Tank, Get(c.Draft, c.FinRight).ParentEntryId);
        Assert.Equal(c.Tank, Get(c.Draft, c.Pod).ParentEntryId);
        Assert.Equal(2, c.Draft.GetGroupMembers(c.FinRight).Count);
        Assert.All(c.Draft.Entries, e => Assert.True(c.Draft.IsConnectedToRoot(e.EntryId)));
    }

    [Theory]
    [InlineData("engine", false)]
    [InlineData("finLeft", false)]
    [InlineData("engine", true)]
    public void A_re_rooted_craft_is_saved_and_loads_back_with_the_same_tree(string target, bool hangar)
    {
        var c = Build(hangar ? EditorFacility.SPH : EditorFacility.VAB);
        c.Draft.MissionFlag = "Squad/Flags/test";
        var id = target == "engine" ? c.Engine : c.FinLeft;
        Assert.True(c.Draft.ReRoot(id));
        var directory = Path.Combine(Path.GetTempPath(), "periapsis-393-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = EditorCraftFiles.Save(c.Draft, Catalogue, "Rerooted", directory);
            var loaded = EditorCraftFiles.Load(path, Catalogue, out _, out var error);
            Assert.True(loaded is not null, error);
            Assert.Equal(c.Draft.Entries.Count, loaded!.Entries.Count);
            Assert.Equal("Squad/Flags/test", loaded.MissionFlag);
            // Same order (the saved file's order is the loader's), same part names, same poses, the same parent of each part.
            for (var i = 0; i < loaded.Entries.Count; i++)
            {
                var a = c.Draft.Entries[i];
                var b = loaded.Entries[i];
                Assert.Equal(a.PartName, b.PartName);
                Near(a.AssemblyPose.Position, b.AssemblyPose.Position);
                var parentA = a.ParentEntryId is null ? null : c.Draft.Entries.First(e => e.EntryId == a.ParentEntryId).PartName + c.Draft.Entries.ToList().FindIndex(e => e.EntryId == a.ParentEntryId);
                var parentB = b.ParentEntryId is null ? null : loaded.Entries.First(e => e.EntryId == b.ParentEntryId).PartName + loaded.Entries.ToList().FindIndex(e => e.EntryId == b.ParentEntryId);
                Assert.Equal(parentA, parentB);
            }
            Assert.Equal(c.Draft.Entries.Select(e => e.Stage).ToArray(), loaded.Entries.Select(e => e.Stage).ToArray());
            Assert.Equal(2, loaded.Entries.Count(e => e.SymmetryGroupId is not null));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Reroot_refuses_the_root_a_parked_part_an_unknown_part_and_a_compound_part_and_changes_nothing()
    {
        var c = Build();
        var parked = c.Draft.PlaceFree("tankA", new Pose(new Vec3(5, 0, 0), Quat.Identity));
        var line = c.Draft.AttachAt(c.Tank, Node("tankA", "node_attach"), "finA", Node("finA", "node_attach"), new Pose(new Vec3(0.4, -2, 0), Quat.Identity));
        c.Draft.SetStrutTarget(line, c.Engine);
        var snapshot = c.Draft.CaptureState();
        Assert.Contains("already", c.Draft.WhyNotRoot(c.Pod));
        Assert.Contains("not attached", c.Draft.WhyNotRoot(parked));
        Assert.Contains("not on the craft", c.Draft.WhyNotRoot("nope"));
        Assert.Contains("strut", c.Draft.WhyNotRoot(line));
        Assert.False(c.Draft.ReRoot(c.Pod));
        Assert.False(c.Draft.ReRoot(parked));
        Assert.False(c.Draft.ReRoot("nope"));
        Assert.False(c.Draft.ReRoot(line));
        Assert.True(c.Draft.MatchesState(snapshot));
        // A part parked beside the craft keeps its place in the list, after the craft, when the craft is re-rooted.
        Assert.True(c.Draft.ReRoot(c.Engine));
        Assert.Equal(parked, c.Draft.Entries[^1].EntryId);
        Assert.Null(c.Draft.Entries.First(e => e.EntryId == parked).ParentEntryId);
    }

    [Fact]
    public void Reroot_keeps_the_offset_a_moved_part_had_from_its_node_mate()
    {
        var c = Build();
        // The tank was nudged 0.3 m sideways from where its nodes mate with the pod.
        Assert.True(c.Draft.TryApplyLocalDelta(c.Tank, new Pose(new Vec3(0.3, 0, 0), Quat.Identity), clampTranslation: false));
        var tank = Get(c.Draft, c.Tank);
        var offset = tank.AssemblyPose.Position - tank.NaturalAssemblyPose!.Value.Position;
        Assert.True(offset.Magnitude > 0.29);
        var podBefore = Get(c.Draft, c.Pod);
        Assert.True(c.Draft.ReRoot(c.Tank));
        // The pod, now the tank's child, is that far from where its node mate puts it, on the other side's reading of the same offset.
        var pod = Get(c.Draft, c.Pod);
        Near(podBefore.AssemblyPose.Position + offset, pod.NaturalAssemblyPose!.Value.Position);
    }

    // ---- moving the whole craft ---------------------------------------------------------------------------------------------

    [Fact]
    public void Moving_the_whole_craft_moves_every_connected_part_rigidly_and_keeps_ids_stages_and_symmetry()
    {
        var c = Build();
        var parked = c.Draft.PlaceFree("tankA", new Pose(new Vec3(5, 0, 0), Quat.Identity));
        var before = c.Draft.Entries.ToDictionary(e => e.EntryId);
        var root = before[c.Pod].AssemblyPose;
        var target = new Pose(new Vec3(3, 9, -2), Quat.FromAxisAngle(Vec3.UnitY, 0.5));
        c.Draft.MoveWholeCraft(target);

        Assert.Equal(before.Count, c.Draft.Entries.Count);
        Near(target.Position, Get(c.Draft, c.Pod).AssemblyPose.Position);
        foreach (var e in c.Draft.Entries.Where(x => x.EntryId != parked))
        {
            var old = before[e.EntryId];
            // Relative to the root nothing changed.
            var relativeBefore = root.Inverse.Compose(old.AssemblyPose);
            var relativeAfter = target.Inverse.Compose(e.AssemblyPose);
            Near(relativeBefore.Position, relativeAfter.Position);
            Assert.True(System.Math.Abs(relativeBefore.Rotation.X * relativeAfter.Rotation.X + relativeBefore.Rotation.Y * relativeAfter.Rotation.Y + relativeBefore.Rotation.Z * relativeAfter.Rotation.Z + relativeBefore.Rotation.W * relativeAfter.Rotation.W) > 1 - 1e-9);
            Assert.Equal(old.ParentEntryId, e.ParentEntryId);
            Assert.Equal(old.SymmetryGroupId, e.SymmetryGroupId);
            Assert.Equal(old.Stage, e.Stage);
            Assert.Equal(old.ParentNodeKey, e.ParentNodeKey);
        }
        // The parked part is not part of the craft: it stays.
        Assert.True(before[parked].AssemblyPose.Equals(Get(c.Draft, parked).AssemblyPose));
        // The offset limit still reads from the part's own mate: the natural pose moved with it.
        var tank = Get(c.Draft, c.Tank);
        Near(tank.AssemblyPose.Position, tank.NaturalAssemblyPose!.Value.Position);
    }

    // ---- undo and redo ---------------------------------------------------------------------------------------------------------

    private static EditorDraftHistory Start(EditorAssemblyDraft draft)
    {
        var history = new EditorDraftHistory();
        history.Reset(draft);
        return history;
    }

    private static void Undo(EditorAssemblyDraft draft, EditorDraftHistory history) => draft.RestoreState(history.Undo()!);

    private static void Redo(EditorAssemblyDraft draft, EditorDraftHistory history) => draft.RestoreState(history.Redo()!);

    [Fact]
    public void Undo_and_redo_walk_through_place_move_symmetry_actions_variant_stage_flag_and_remove()
    {
        var draft = new EditorAssemblyDraft();
        var history = Start(draft);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        var pod = draft.PlaceRoot("podA");
        Assert.True(history.Commit(draft)); // 1 place root
        var tank = draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        Assert.True(history.Commit(draft)); // 2 attach
        draft.MoveWholeCraft(new Pose(new Vec3(1, 2, 3), Quat.Identity));
        Assert.True(history.Commit(draft)); // 3 move
        var tankPose = Get(draft, tank).AssemblyPose;
        var f1 = draft.AttachAt(tank, Node("tankA", "node_attach"), "finA", Node("finA", "node_attach"), new Pose(tankPose.Position + new Vec3(0.5, 0, 0), Quat.Identity));
        var f2 = draft.AttachAt(tank, Node("tankA", "node_attach"), "finA", Node("finA", "node_attach"), new Pose(tankPose.Position + new Vec3(-0.5, 0, 0), Quat.Identity));
        draft.FormGroup(new[] { f1, f2 }, EditorSymmetryMethod.Mirror);
        Assert.True(history.Commit(draft)); // 4 symmetry pair
        draft.SetActionAssignments(f1, ActionAssignments.Empty.With(new ActionKey("ModuleControlSurface", 0, "Toggle"), ActionGroupFlags.Custom01, ActionGroupFlags.None));
        Assert.True(history.Commit(draft)); // 5 action group
        draft.SetLaunchSettings(tank, (Get(draft, tank).LaunchSettings ?? default).WithSelectedVariant("Orange"));
        Assert.True(history.Commit(draft)); // 6 variant
        draft.AddStage();
        draft.AssignStage(tank, 0);
        Assert.True(history.Commit(draft)); // 7 stage
        draft.MissionFlag = "Squad/Flags/test";
        Assert.True(history.Commit(draft)); // 8 flag
        draft.Detach(tank);
        Assert.True(history.Commit(draft)); // 9 remove

        Assert.Equal(9, history.UndoDepth);
        Assert.False(history.Commit(draft)); // nothing changed: no step

        Undo(draft, history); // back before the remove
        Assert.Equal(4, draft.Entries.Count);
        Assert.Equal("Squad/Flags/test", draft.MissionFlag);
        Undo(draft, history); // before the flag
        Assert.NotEqual("Squad/Flags/test", draft.MissionFlag);
        Assert.Equal(0, Get(draft, tank).Stage);
        Undo(draft, history); // before the stage
        Assert.Null(Get(draft, tank).Stage);
        Assert.Equal(0, draft.StageCount);
        Undo(draft, history); // before the variant
        Assert.Null(Get(draft, tank).LaunchSettings?.SelectedVariant);
        Undo(draft, history); // before the action group
        Assert.Null(draft.ActionAssignmentsOf(f1));
        Undo(draft, history); // before the symmetry pair
        Assert.Equal(2, draft.Entries.Count);
        Assert.Null(draft.Entries.FirstOrDefault(e => e.EntryId == f1).EntryId);
        Undo(draft, history); // before the move
        Near(Vec3.Zero, Get(draft, pod).AssemblyPose.Position);
        Undo(draft, history); // before the attach
        Assert.Single(draft.Entries);
        Undo(draft, history); // before the root
        Assert.Empty(draft.Entries);
        Assert.False(history.CanUndo);
        Assert.Null(history.Undo());

        // Redo walks it forward again, to the very last state.
        for (var i = 0; i < 9; i++)
            Redo(draft, history);
        Assert.False(history.CanRedo);
        Assert.True(history.IsCurrent(draft));
        Assert.Single(draft.Entries); // the pod: the tank and its fins were removed
        Assert.Equal("Squad/Flags/test", draft.MissionFlag);
    }

    [Fact]
    public void A_new_change_after_an_undo_drops_the_redo_side_and_ids_do_not_collide()
    {
        var draft = new EditorAssemblyDraft();
        var history = Start(draft);
        var pod = draft.PlaceRoot("podA");
        history.Commit(draft);
        var tank = draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        history.Commit(draft);
        Undo(draft, history);
        Assert.True(history.CanRedo);
        // A different part takes the place: the redo step is gone and the id counter went back with the state.
        var engine = draft.Attach(pod, Node("podA", "node_stack_bottom"), "engineA", Node("engineA", "node_stack_top"));
        Assert.True(history.Commit(draft));
        Assert.False(history.CanRedo);
        Assert.Equal(tank, engine); // the counter was restored, so the id is reused: nothing else holds it
        Assert.Equal(2, draft.Entries.Count);
        Assert.Equal("engineA", draft.Entries[1].PartName);
    }

    [Fact]
    public void The_history_keeps_fifty_steps()
    {
        var draft = new EditorAssemblyDraft();
        var history = Start(draft);
        var pod = draft.PlaceRoot("podA");
        history.Commit(draft);
        for (var i = 1; i <= 60; i++)
        {
            draft.MoveWholeCraft(new Pose(new Vec3(i, 0, 0), Quat.Identity));
            Assert.True(history.Commit(draft));
        }
        Assert.Equal(EditorDraftHistory.MaxSteps, history.UndoDepth);
        for (var i = 0; i < EditorDraftHistory.MaxSteps; i++)
            Undo(draft, history);
        Assert.Null(history.Undo());
        // 61 changes were made, 50 can be undone: the oldest reachable state is the one after change 11 (the craft at x = 10).
        Near(new Vec3(10, 0, 0), Get(draft, pod).AssemblyPose.Position);
    }

    [Fact]
    public void A_pick_up_that_is_cancelled_leaves_no_step_when_the_state_is_put_back()
    {
        var c = Build();
        var history = Start(c.Draft);
        var state = c.Draft.CaptureState();
        c.Draft.DetachBranchBreakingSymmetry(c.FinLeft); // a pick-up: the fins' group dissolves
        Assert.False(c.Draft.MatchesState(state));
        c.Draft.RestoreState(state); // the cancel puts the captured state back, exactly
        Assert.True(c.Draft.MatchesState(state));
        Assert.False(history.Commit(c.Draft));
        Assert.Equal(2, c.Draft.GetGroupMembers(c.FinLeft).Count);
        Assert.Equal(EditorSymmetryMethod.Mirror, Method(c.Draft, c.FinLeft));
    }

    [Fact]
    public void Reroot_is_one_undo_step()
    {
        var c = Build();
        var history = Start(c.Draft);
        Assert.True(c.Draft.ReRoot(c.Engine));
        Assert.True(history.Commit(c.Draft));
        Undo(c.Draft, history);
        Assert.Equal(c.Pod, c.Draft.RootEntryId);
        Assert.Equal(c.Pod, Get(c.Draft, c.Tank).ParentEntryId);
        Redo(c.Draft, history);
        Assert.Equal(c.Engine, c.Draft.RootEntryId);
    }

    // ---- revert -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_revert_reopens_the_craft_with_its_name_its_file_its_flag_and_its_stages()
    {
        var c = Build();
        c.Draft.MissionFlag = "Squad/Flags/test";
        c.Draft.AddStage();
        c.Draft.AssignStage(c.Tank, 1);
        var root = Path.Combine(Path.GetTempPath(), "periapsis-393-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ships = Path.Combine(root, "Ships", "VAB");
            var saved = EditorCraftFiles.Save(c.Draft, Catalogue, "My Rocket", ships);
            // The launch: the editor writes launch.craft; the flight records the name and the file the craft was saved under.
            var launch = EditorCraftFiles.WriteLaunch(c.Draft, Catalogue, Path.Combine(root, "Editor"));
            var text = File.ReadAllText(launch);
            var record = new RevertRecord("My Rocket", saved, RevertRecord.VabFacility, "Pad", 123.0, text);
            var read = RevertRecord.FromNode(record.ToNode());
            Assert.NotNull(read);
            Assert.Equal("My Rocket", RevertRule.EditorShipName(read!));
            Assert.Equal(saved, RevertRule.EditorSavedPath(read!));

            var revert = EditorCraftFiles.WriteRevertFile(read!.CraftText, Path.Combine(root, "Editor"));
            var loaded = EditorCraftFiles.Load(revert, Catalogue, out _, out var error);
            Assert.True(loaded is not null, error);
            Assert.Equal("Squad/Flags/test", loaded!.MissionFlag);
            Assert.Equal(c.Draft.Entries.Count, loaded.Entries.Count);
            Assert.Equal(c.Draft.Entries.Select(e => e.PartName).ToArray(), loaded.Entries.Select(e => e.PartName).ToArray());
            Assert.Equal(c.Draft.Entries.Select(e => e.Stage).ToArray(), loaded.Entries.Select(e => e.Stage).ToArray());
            Assert.Equal(2, loaded.Entries.Count(e => e.SymmetryGroupId is not null));
            for (var i = 0; i < loaded.Entries.Count; i++)
                Near(c.Draft.Entries[i].AssemblyPose.Position, loaded.Entries[i].AssemblyPose.Position);

            // Saving it again under the same name writes over the same file: one file in the folder, changed.
            var before = File.ReadAllText(saved);
            loaded.MissionFlag = "Squad/Flags/other";
            var again = EditorCraftFiles.SaveTo(loaded, Catalogue, "My Rocket", RevertRule.EditorSavedPath(read)!);
            Assert.Equal(saved, again);
            Assert.Single(Directory.GetFiles(ships));
            Assert.NotEqual(before, File.ReadAllText(saved));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_craft_launched_without_a_name_or_file_reopens_unnamed()
    {
        var c = Build();
        var root = Path.Combine(Path.GetTempPath(), "periapsis-393-" + Guid.NewGuid().ToString("N"));
        try
        {
            var launch = EditorCraftFiles.WriteLaunch(c.Draft, Catalogue, root);
            var text = File.ReadAllText(launch);
            // What an old save, or a launch of a craft the player never named, recorded.
            var record = new RevertRecord(EditorCraftFiles.LaunchShipName, launch, RevertRecord.VabFacility, "Pad", 0, text);
            Assert.Equal("", RevertRule.EditorShipName(record));
            Assert.Null(RevertRule.EditorSavedPath(record));
            Assert.True(EditorCraftFiles.IsBookkeepingFile(Path.Combine(root, "autosave-VAB.craft")));
            Assert.True(EditorCraftFiles.IsBookkeepingFile(Path.Combine(root, "revert.craft")));
            Assert.False(EditorCraftFiles.IsBookkeepingFile(Path.Combine(root, "My Rocket.craft")));
            // A craft named in the editor but never saved keeps the name and has no file.
            var named = new RevertRecord("Typed Name", launch, RevertRecord.VabFacility, "Pad", 0, text);
            Assert.Equal("Typed Name", RevertRule.EditorShipName(named));
            Assert.Null(RevertRule.EditorSavedPath(named));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
