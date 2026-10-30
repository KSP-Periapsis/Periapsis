// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 521: every stack node a config declares is offered, and a part with an open / close animation has the launch choice in the editor window.</summary>
[Trait("Tier", "Install")]
public class ServiceBay521Tests
{
    private readonly ITestOutputHelper _out;
    public ServiceBay521Tests(ITestOutputHelper output) => _out = output;

    private static PartCatalogue? Catalogue()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        return root == null ? null : InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
    }

    [InstallFact]
    public void Every_part_offers_every_stack_node_its_config_declares()
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bad = new List<string>();
        foreach (var def in cat.Parts)
        {
            var declared = def.SourceNode.Pairs.Count(p => p.Key.StartsWith("node_stack_", StringComparison.Ordinal));
            var parsed = def.GetAttachmentNodes().Count(n => AttachmentNode.IsStackKey(n.Key));
            if (def.Variants is null && declared != parsed)
                bad.Add($"{def.Name}: declared {declared}, offered {parsed}");
        }
        _out.WriteLine($"{cat.Parts.Count} parts, {bad.Count} mismatches");
        Assert.Empty(bad);
    }

    [InstallTheory]
    [InlineData("ServiceBay_125_v2")]
    [InlineData("ServiceBay_250_v2")]
    public void A_service_bay_offers_four_stack_nodes_and_a_part_snaps_to_the_top_one_as_to_the_bottom_one(string bayName)
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bay = cat.ByName[bayName];
        var tank = cat.ByName["fuelTank"];
        var pod = cat.ByName["probeCoreOcto_v2"];
        Assert.Equal(4, bay.GetAttachmentNodes().Count(n => AttachmentNode.IsStackKey(n.Key)));
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(bayName);
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => cat.ByName.TryGetValue(n, out var d) ? d : null;
        var top = bay.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
        var bottom = bay.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
        foreach (var held in new[] { tank, pod })
        {
            foreach (var (node, expectKey) in new[] { (top, "node_stack_top"), (bottom, "node_stack_bottom") })
            {
                var dir = new Vec3(node.DirX, node.DirY, node.DirZ).Normalized;
                if (!EditorPlacement.TryGetMatingNode(held.GetAttachmentNodes(), node, out var child))
                    continue;
                // The held part sits a little out from the node along its direction, as a hand does before the snap.
                var offsets = new[] { 0.0, 0.05, 0.1, 0.2 };
                foreach (var off in offsets)
                {
                    var ghost = EditorPlacement.Position(node) + dir * off - EditorPlacement.Position(child);
                    var found = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, held, ghost, Quat.Identity);
                    _out.WriteLine($"{bayName} {held.Name} at {expectKey} +{off}: {(found is { } f ? f.ParentNode.Key : "none")}");
                    Assert.NotNull(found);
                    Assert.Equal(expectKey, found!.Value.ParentNode.Key);
                }
            }
        }
    }

    [InstallFact]
    public void A_one_node_part_held_between_the_outer_and_inner_node_snaps_to_the_outer_one()
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bay = cat.ByName["ServiceBay_125_v2"];
        var cap = PartDefinition.Parse("PART\n{\n name = capA\n rescaleFactor = 1\n node_stack_bottom = 0,-0.1,0,0,-1,0,1\n attachRules = 1,1,1,1,0\n}\n");
        var plug = PartDefinition.Parse("PART\n{\n name = plugA\n rescaleFactor = 1\n node_stack_top = 0,0.1,0,0,1,0,1\n attachRules = 1,1,1,1,0\n}\n");
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(bay.Name);
        Pose? PoseOf(string id) => draft.TryGetEntry(id, out var e) ? e.AssemblyPose : null;
        Func<string, PartDefinition?> lookup = n => n == bay.Name ? bay : null;
        // Top: the cap's node at y = 0.27, between top (0.30, outer) and top2 (0.25, inner, 0.02 away: the nearer).
        var onTop = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, cap, new Vec3(0, 0.37, 0), Quat.Identity);
        Assert.Equal("node_stack_top", onTop!.Value.ParentNode.Key);
        // Bottom: the plug's node at y = -0.27, between bottom (-0.30) and bottom2 (-0.25).
        var onBottom = EditorPlacement.FindStackCandidate(draft, lookup, PoseOf, plug, new Vec3(0, -0.37, 0), Quat.Identity);
        Assert.Equal("node_stack_bottom", onBottom!.Value.ParentNode.Key);
    }

    [InstallFact]
    public void A_service_bay_window_has_an_open_close_row_and_the_choice_is_kept()
    {
        var cat = Catalogue();
        if (cat == null) return;
        var bay = cat.ByName["ServiceBay_125_v2"];
        Assert.True(PartWindowModel.IsEditorDeployable(bay));
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot(bay.Name);
        var closed = PartWindowModel.BuildEditor(draft, id, bay, "Service bay");
        Assert.NotNull(closed.Deploy);
        Assert.Equal("Closed at launch", closed.Deploy!.Value.Label);
        Assert.Null(PartWindowModel.ApplyEditor(draft, id, bay, PartWindowModel.EditorActionDeploy));
        var open = PartWindowModel.BuildEditor(draft, id, bay, "Service bay");
        Assert.Equal("Open at launch", open.Deploy!.Value.Label);
        Assert.True(PartWindowModel.EditorStartsExtended(bay, draft.Entries[0].LaunchSettings ?? default));
    }

    [InstallFact]
    public void Every_part_with_the_animation_module_gets_the_editor_row_except_engines_grapples_and_one_shots()
    {
        var cat = Catalogue();
        if (cat == null) return;
        var withModule = cat.Parts.Where(AnimateGenericDeploy.HasModule).ToList();
        var missing = withModule.Where(d => !PartWindowModel.IsEditorDeployable(d)).Select(d => d.Name).OrderBy(n => n).ToList();
        _out.WriteLine($"{withModule.Count} parts with the module; no editor row: {string.Join(", ", missing)}");
        Assert.All(missing, n =>
        {
            var d = cat.ByName[n];
            Assert.False(AnimateGenericDeploy.IsEditorOpenable(d));
        });
        // The action group editor offers the toggle on each of them.
        foreach (var d in withModule)
            Assert.Contains(ActionCatalogue.For(d), a => a.Kind == PartActionKind.AnimationToggle);
    }
}
