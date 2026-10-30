// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 557: a surface hit on the inner floor of a hollow part (normal along its axis) stays on the floor.</summary>
[Trait("Tier", "Install")]
public class BayFloor557Tests
{
    // A hollow shell on axis Y: inner floor at y = -0.3 (normal +Y), outer roof cap at y = 0.5 (normal +Y).
    private static bool Probe(Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal)
    {
        // A ray going down from above the shell meets the roof's outside first; the cursor ray came through the door and met the floor.
        if (direction.Y < -0.5 && origin.Y > 0.5)
        {
            point = new Vec3(origin.X, 0.5, origin.Z);
            normal = new Vec3(0, 1, 0);
            return true;
        }
        point = new Vec3(origin.X + direction.X * 0.0, -0.3, origin.Z);
        normal = new Vec3(0, 1, 0);
        return true;
    }

    [InstallFact]
    public void Only_a_part_with_a_cargo_bay_module_is_a_bay()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) return;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        Assert.True(EditorPlacement.IsCargoBay(cat.ByName["ServiceBay_125_v2"]));
        Assert.False(EditorPlacement.IsCargoBay(cat.ByName["fuelTank"]));
    }

    [InstallFact]
    public void An_open_bay_with_a_part_inside_keeps_its_choice_and_its_child_through_a_pick_up()
    {
        var draft = new EditorAssemblyDraft();
        var rootId = draft.InsertRoot("pod", Pose.Identity, massTonnes: 1.0);
        var down = new Periapsis.Data.Parts.AttachmentNode("node_stack_bottom", 0, -0.3, 0, 0, -1, 0, null);
        var up = new Periapsis.Data.Parts.AttachmentNode("node_stack_top", 0, 0.3, 0, 0, 1, 0, null);
        var bayId = draft.AttachAt(rootId, down, "ServiceBay_125_v2", up, new Pose(new Vec3(0, -0.3, 0), Quat.Identity), 1.0);
        draft.SetLaunchSettings(bayId, new PartLaunchSettings().WithDeploy(PartLaunchSettings.DeployChoice.Extended));
        var attach = new Periapsis.Data.Parts.AttachmentNode("node_attach", 0, 0, 0, 0, 0, 1, null);
        var gooId = draft.AttachAt(bayId, attach, "goo", attach, new Pose(new Vec3(0.3, -0.3, 0), Quat.Identity), 0.1);

        var taken = draft.DetachBranchBreakingSymmetry(bayId);

        Assert.Equal(PartLaunchSettings.DeployChoice.Extended, taken[0].LaunchSettings?.Deploy);
        Assert.Contains(taken, e => e.EntryId == gooId && e.ParentEntryId == bayId);
    }

    [InstallFact]
    public void A_hit_on_an_axial_inner_floor_is_not_thrown_onto_the_outer_cap_by_the_snap_reprobe()
    {
        var hit = EditorSurfaceAttach.Resolve(Pose.Identity, new Vec3(0.2, -0.3, 0.1), new Vec3(0, 1, 0), new Vec3(1, 0.4, 1), new Vec3(-0.5, -0.5, -0.5), snap: true, Probe);
        Assert.True(System.Math.Abs(hit.Point.Y - -0.3) < 1e-6, $"point {hit.Point}");
        Assert.True(hit.Normal.Y > 0.99, $"normal {hit.Normal}");
    }
}
