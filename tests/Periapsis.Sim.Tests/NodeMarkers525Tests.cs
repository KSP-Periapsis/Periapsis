// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 525: a held part with several stack nodes mates by its outer node, and every node that faces the same way shows as able to mate.</summary>
[Trait("Tier", "Install")]
public class NodeMarkers525Tests
{
    private static PartCatalogue? Catalogue()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        return root == null ? null : InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
    }

    [InstallTheory]
    [InlineData("ServiceBay_125_v2", "node_stack_top", "node_stack_bottom")]
    [InlineData("ServiceBay_250_v2", "node_stack_top", "node_stack_bottom")]
    [InlineData("fuelTank", "node_stack_top", "node_stack_bottom")]
    [InlineData("Decoupler_1", "node_stack_top", "node_stack_bottom")]
    public void A_held_part_mates_by_its_outer_node_and_every_facing_node_shows_green(string name, string up, string down)
    {
        var cat = Catalogue();
        if (cat == null) return;
        var held = cat.ByName[name];
        var nodes = held.GetAttachmentNodes();
        var parent = cat.ByName["fuelTank"];
        var parentBottom = parent.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
        var parentTop = parent.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
        Assert.True(EditorPlacement.TryGetMatingNode(nodes, parentBottom, out var below));
        Assert.Equal(up, below.Key);
        Assert.True(EditorPlacement.TryGetMatingNode(nodes, parentTop, out var above));
        Assert.Equal(down, above.Key);
        var keys = new HashSet<string> { below.Key };
        foreach (var n in nodes.Where(n => AttachmentNode.IsStackKey(n.Key) && !Periapsis.Data.Craft.FairingBuild.IsInterstageNode(n.Key)))
        {
            var faces = EditorPlacement.Direction(n).Y > 0.5;
            Assert.Equal(faces, EditorPlacement.MatesLikeAny(n, nodes, keys));
        }
    }
}
