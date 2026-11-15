// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1716 (GitHub issue #10): the editor's loose parts travel with a launch. Each loose part and what hangs under it is written as its own craft text, read back at
/// its own pose with its stage, and the record that holds the texts survives its save node.
/// </summary>
public class EditorLoosePartsTests
{
    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n mass = 0.1\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    private static readonly PartDefinition Pod = Part("podA", " node_stack_bottom = 0,-0.5,0,0,-1,0,1\n node_attach = 0.4,0,0,1,0,0", "1,0,1,1,0");
    private static readonly PartDefinition Tank = Part("tankA", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.625,0,0,1,0,0,1");
    private static readonly PartDefinition Fin = Part("finA", " node_attach = 0,0,0,1,0,0", "0,1,0,1,1");

    private static PartCatalogue Catalogue => new(new[] { Pod, Tank, Fin });

    private static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);

    /// <summary>A pod with one tank stacked under it, and two loose parts: a tank with a fin under it (one group) and a fin on its own (another).</summary>
    private static (EditorAssemblyDraft Draft, string FreeTank, string FreeFin) Workspace()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        draft.Attach(pod, Node(Pod, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
        var freeTank = draft.PlaceFree("tankA", new Pose(new Vec3(5, 0.25, -2), Quat.Identity), 1.0);
        draft.AddStage();
        draft.AddStage();
        draft.AssignStage(freeTank, 1);
        draft.AttachAt(freeTank, Node(Tank, "node_stack_bottom"), "finA", Node(Fin, "node_attach"), new Pose(new Vec3(5, -0.75, -2), Quat.Identity));
        var freeFin = draft.PlaceFree("finA", new Pose(new Vec3(-4, 1.5, 3), Quat.Identity), 0.1);
        return (draft, freeTank, freeFin);
    }

    [Fact]
    public void A_connected_draft_writes_no_loose_texts()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        draft.Attach(pod, Node(Pod, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));

        Assert.Empty(EditorLooseParts.WriteGroups(draft, Catalogue));
    }

    [Fact]
    public void Each_loose_part_with_what_hangs_under_it_is_one_text_and_reads_back_at_its_pose()
    {
        var (draft, _, _) = Workspace();
        var texts = EditorLooseParts.WriteGroups(draft, Catalogue);
        Assert.Equal(2, texts.Count); // the tank with its fin, and the fin on its own

        var back = new EditorAssemblyDraft();
        back.PlaceRoot("podA");
        var restored = EditorLooseParts.Restore(back, Catalogue, texts, out var problems);

        Assert.Empty(problems);
        Assert.Equal(3, restored);
        Assert.Equal(4, back.Entries.Count);
        Assert.All(back.Entries.Skip(1), e => Assert.False(back.IsConnectedToRoot(e.EntryId)));

        var tank = back.Entries.Single(e => e.PartName == "tankA" && back.Entries.Any(f => f.ParentEntryId == e.EntryId));
        Assert.True((tank.AssemblyPose.Position - new Vec3(5, 0.25, -2)).Magnitude < 1e-4, "the loose tank comes back where it was dropped");
        Assert.Equal(1, tank.Stage);
        var fin = back.Entries.Single(e => e.PartName == "finA" && e.ParentEntryId is null);
        Assert.True((fin.AssemblyPose.Position - new Vec3(-4, 1.5, 3)).Magnitude < 1e-4, "the loose fin comes back where it was dropped");
        Assert.True(back.StageCount >= 2, "the stages the loose part was given are in the building again");
    }

    [Fact]
    public void Restoring_the_same_texts_twice_adds_the_parts_twice_with_fresh_ids()
    {
        var (draft, _, _) = Workspace();
        var texts = EditorLooseParts.WriteGroups(draft, Catalogue);

        var back = new EditorAssemblyDraft();
        back.PlaceRoot("podA");
        EditorLooseParts.Restore(back, Catalogue, texts, out _);
        EditorLooseParts.Restore(back, Catalogue, texts, out _);

        Assert.Equal(1 + 3 + 3, back.Entries.Count);
        Assert.Equal(back.Entries.Count, back.Entries.Select(e => e.EntryId).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void A_text_that_does_not_read_is_reported_and_the_rest_comes_back()
    {
        var (draft, _, _) = Workspace();
        var texts = EditorLooseParts.WriteGroups(draft, Catalogue).Append("this is not a craft ((").ToList();

        var back = new EditorAssemblyDraft();
        back.PlaceRoot("podA");
        var restored = EditorLooseParts.Restore(back, Catalogue, texts, out var problems);

        Assert.Equal(3, restored);
        Assert.Single(problems);
    }

    [Fact]
    public void The_loose_texts_of_a_launch_record_survive_its_save_node()
    {
        var (draft, _, _) = Workspace();
        var texts = EditorLooseParts.WriteGroups(draft, Catalogue);
        var record = new RevertRecord("Rocket", "C:/somewhere/rocket.craft", "VAB", "Pad", 100.0, "ship = Rocket\nversion = 1.12.5\ntype = VAB\n", LooseCraftTexts: texts);

        var back = RevertRecord.FromNode(record.ToNode());

        Assert.NotNull(back);
        Assert.Equal(texts, back!.LooseCraftTexts);
        var plain = RevertRecord.FromNode(new RevertRecord("Rocket", "", "VAB", "Pad", 100.0, "ship = Rocket\n").ToNode());
        Assert.Null(plain!.LooseCraftTexts);
    }
}
