// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 755: a symmetry group inside a picked-up branch is still a group after the branch is attached again.</summary>
public class BranchSymmetryReattach755Tests
{
    private static PartDefinition Part(string name, string nodes, string rules = "1,1,1,1,0") =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{nodes}\n attachRules = {rules}\n}}\n");

    private static readonly PartDefinition Pod = Part("podA", " node_stack_bottom = 0,-0.5,0,0,-1,0,1\n node_attach = 0.4,0,0,1,0,0", "1,0,1,1,0");
    private static readonly PartDefinition Tank = Part("tankA", " node_stack_top = 0,1,0,0,1,0,1\n node_stack_bottom = 0,-1,0,0,-1,0,1\n node_attach = 0.625,0,0,1,0,0,1");
    private static readonly PartDefinition Fin = Part("finA", " node_attach = 0,0,0,1,0,0", "0,1,0,1,1");

    private static Func<string, PartDefinition?> Lookup() => name => new[] { Pod, Tank, Fin }.FirstOrDefault(p => p.Name == name);

    private static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);

    [Fact]
    public void Owners_steps_keep_the_group_and_a_pick_up_of_one_member_takes_all()
    {
        var draft = new EditorAssemblyDraft();
        var podId = draft.PlaceRoot("podA");
        var tankId = draft.Attach(podId, Node(Pod, "node_stack_bottom"), "tankA", Node(Tank, "node_stack_top"));
        var fins = new List<string>();
        for (var i = 0; i < 5; i++)
            fins.Add(draft.AttachAt(tankId, Node(Tank, "node_attach"), "finA", Node(Fin, "node_attach"), new Pose(new Vec3(0.625, -1.5, i), Quat.Identity)));
        draft.ToolMethod = EditorSymmetryMethod.Radial;
        draft.FormGroup(fins, EditorSymmetryMethod.Mirror);

        // Pick up the tank (the branch comes along), hold it, attach it again.
        var branch = draft.GetSubtree(tankId);
        draft.DetachBranchBreakingSymmetry(tankId);
        var candidate = new EditorCandidate(podId, Node(Pod, "node_stack_bottom"), Node(Tank, "node_stack_top"), Surface: false);
        EditorPlacement.Commit(draft, Lookup(), new EditorInHand(Tank, branch), candidate, Pose.Identity, null, Vec3.UnitY);

        var newFins = draft.Entries.Where(e => e.PartName == "finA").ToList();
        Assert.Equal(5, newFins.Count);
        Assert.All(newFins, f => Assert.False(string.IsNullOrEmpty(f.SymmetryGroupId)));
        Assert.Single(newFins.Select(f => f.SymmetryGroupId).Distinct());
        Assert.Equal(5, draft.GetGroupMembers(newFins[0].EntryId).Count);
        Assert.True(draft.TryGetGroupSymmetryMethod(newFins[0].SymmetryGroupId!, out var method) && method == EditorSymmetryMethod.Mirror);

        // Picking one member takes the whole set again.
        Assert.True(draft.AdoptSymmetryOf(newFins[2].EntryId));
        Assert.Equal(5, draft.RadialCount);
    }
}
