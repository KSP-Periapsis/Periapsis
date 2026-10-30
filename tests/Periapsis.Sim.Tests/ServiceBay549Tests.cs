// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 549: a part held inside a service bay attaches to the bay's inner nodes; one held outside still attaches outside.</summary>
[Trait("Tier", "Install")]
public class ServiceBay549Tests
{
    private readonly ITestOutputHelper _out;
    public ServiceBay549Tests(ITestOutputHelper output) => _out = output;

    private static PartCatalogue? Catalogue()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        return root == null ? null : InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
    }

    [InstallTheory]
    [InlineData("ServiceBay_125_v2")]
    [InlineData("ServiceBay_250_v2")]
    public void A_one_node_part_held_inside_the_bay_snaps_to_the_inner_node_and_outside_to_the_outer_one(string bayName)
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bay = cat.ByName[bayName];
        var cap = PartDefinition.Parse("PART\n{\n name = capA\n rescaleFactor = 1\n node_stack_bottom = 0,-0.1,0,0,-1,0,1\n attachRules = 1,1,1,1,0\n}\n");
        var plug = PartDefinition.Parse("PART\n{\n name = plugA\n rescaleFactor = 1\n node_stack_top = 0,0.1,0,0,1,0,1\n attachRules = 1,1,1,1,0\n}\n");
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(bay.Name);
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => n == bay.Name ? bay : null;
        var nodes = bay.GetAttachmentNodes();
        double Y(string key) => nodes.First(n => n.Key == key).PosY;
        var cases = new List<(PartDefinition Held, double NodeY, string Expect)>
        {
            // The held part's own node (cap: bottom, plug: top) is placed at NodeY; the part's centre is 0.1 off it.
            (cap, Y("node_stack_top2") - 0.03, "node_stack_top2"),
            (cap, Y("node_stack_top2") - 0.01, "node_stack_top2"),
            (cap, Y("node_stack_top") + 0.03, "node_stack_top"),
            (cap, Y("node_stack_top2") + 0.02, "node_stack_top"),
            (plug, Y("node_stack_bottom2") + 0.03, "node_stack_bottom2"),
            (plug, Y("node_stack_bottom2") + 0.01, "node_stack_bottom2"),
            (plug, Y("node_stack_bottom") - 0.03, "node_stack_bottom"),
            (plug, Y("node_stack_bottom2") - 0.02, "node_stack_bottom"),
        };
        foreach (var (held, nodeY, expect) in cases)
        {
            var childY = held == cap ? -0.1 : 0.1;
            var found = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, held, new Vec3(0, nodeY - childY, 0), Quat.Identity);
            _out.WriteLine($"{bayName} {held.Name} node at y={nodeY:F2}: {(found is { } f ? f.ParentNode.Key : "none")} (expect {expect})");
            Assert.NotNull(found);
            Assert.Equal(expect, found!.Value.ParentNode.Key);
        }
    }

    [InstallTheory]
    [InlineData("ServiceBay_125_v2", "probeCoreOcto_v2")]
    [InlineData("ServiceBay_125_v2", "batteryBankMini")]
    [InlineData("ServiceBay_250_v2", "fuelTankSmall")]
    public void A_stock_part_held_inside_the_bay_snaps_to_an_inner_node(string bayName, string heldName)
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bay = cat.ByName[bayName];
        var held = cat.ByName[heldName];
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(bayName);
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => cat.ByName.TryGetValue(n, out var d) ? d : null;
        foreach (var inner in new[] { "node_stack_top2", "node_stack_bottom2" })
        {
            var node = bay.GetAttachmentNodes().First(n => n.Key == inner);
            Assert.True(EditorPlacement.TryGetMatingNode(held.GetAttachmentNodes(), node, out var child));
            var dir = new Vec3(node.DirX, node.DirY, node.DirZ).Normalized;
            foreach (var off in new[] { 0.0, 0.03 })
            {
                var ghost = EditorPlacement.Position(node) + dir * off - EditorPlacement.Position(child);
                var found = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, held, ghost, Quat.Identity);
                _out.WriteLine($"{bayName} {heldName} at {inner} +{off}: {(found is { } f ? f.ParentNode.Key : "none")}");
                Assert.NotNull(found);
                Assert.Equal(inner, found!.Value.ParentNode.Key);
            }
        }
    }
}
