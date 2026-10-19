// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 380: selecting a part variant in the editor (rows, selection, mass, moved nodes, symmetry, the craft round trip), on small parts written inline.</summary>
public class EditorVariants380Tests
{
    private const string PartsText = @"
PART
{
 name = tankV
 mass = 1
 rescaleFactor = 1
 node_stack_top = 0,1,0,0,1,0,1
 node_stack_bottom = 0,-1,0,0,-1,0,1
 attachRules = 1,1,1,1,0
}
PART
{
 name = bellV
 mass = 2
 rescaleFactor = 1
 node_stack_top = 0,0,0,0,1,0,1
 node_stack_bottom = 0,-1.5,0,0,-1,0,1
 attachRules = 1,1,1,1,0
 MODULE
 {
  name = ModulePartVariants
  baseVariant = Double
  VARIANT
  {
   name = Double
   displayName = Two bells
   NODES { node_stack_bottom = 0,-1.5,0,0,-1,0,1 }
  }
  VARIANT
  {
   name = Single
   displayName = One bell
   mass = 0.5
   cost = 20
   NODES { node_stack_bottom = 0,-2.5,0,0,-1,0,1 }
  }
 }
}
PART
{
 name = capV
 mass = 1
 rescaleFactor = 1
 node_stack_top = 0,0,0,0,1,0,1
 node_stack_bottom = 0,-1,0,0,-1,0,1
 attachRules = 1,1,1,1,0
 MODULE
 {
  name = ModulePartVariants
  baseDisplayName = Plain
  VARIANT
  {
   name = Tall
   NODES { node_stack_top = 0,0.5,0,0,1,0,1 }
  }
 }
}";

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(PartsText);
    private static PartDefinition Def(string name) => Catalogue.ByName[name];

    private static AttachmentNode Node(string part, string key, string? variant = null) =>
        Def(part).WithVariant(variant).GetAttachmentNodes().First(n => n.Key == key);

    private static Vec3 WorldNode(EditorAssemblyDraft draft, string entryId, string part, string key)
    {
        Assert.True(draft.TryGetEntry(entryId, out var entry));
        var node = Node(part, key, entry.LaunchSettings?.SelectedVariant);
        return entry.AssemblyPose.TransformPoint(EditorPlacement.Position(node));
    }

    private static (EditorAssemblyDraft Draft, string Bell, string Tank) BellWithTank()
    {
        var draft = new EditorAssemblyDraft();
        var bell = draft.PlaceRoot("bellV", massTonnes: 2.0);
        var tank = draft.Attach(bell, Node("bellV", "node_stack_bottom"), "tankV", Node("tankV", "node_stack_top"), childMassTonnes: 1.0);
        return (draft, bell, tank);
    }

    [Fact]
    public void The_window_lists_the_variants_with_the_default_selected_and_the_delta_of_the_current_one()
    {
        var (draft, bell, _) = BellWithTank();
        var row = PartWindowModel.BuildEditor(draft, bell, Def("bellV"), "Bell").Variant!.Value;
        Assert.Equal(new[] { "Double", "Single" }, row.Options.Select(o => o.Name));
        Assert.Equal(new[] { "Two bells", "One bell" }, row.Options.Select(o => o.Label));
        Assert.Equal(new[] { true, false }, row.Options.Select(o => o.Selected));
        Assert.Equal("", row.Detail);

        Assert.Null(PartWindowModel.ApplyEditor(draft, bell, Def("bellV"), PartWindowModel.EditorActionVariantPrefix + "Single"));
        var after = PartWindowModel.BuildEditor(draft, bell, Def("bellV"), "Bell").Variant!.Value;
        Assert.Equal(new[] { false, true }, after.Options.Select(o => o.Selected));
        Assert.Equal("mass +0.5 t, cost +20", after.Detail);
        Assert.Null(PartWindowModel.BuildEditor(draft, Tank(draft), Def("tankV"), "Tank").Variant);
    }

    private static string Tank(EditorAssemblyDraft draft) => draft.Entries.First(e => e.PartName == "tankV").EntryId;

    [Fact]
    public void A_part_without_variants_and_an_unknown_variant_are_refused()
    {
        var (draft, bell, tank) = BellWithTank();
        Assert.NotNull(PartWindowModel.ApplyEditor(draft, tank, Def("tankV"), PartWindowModel.EditorActionVariantPrefix + "Single"));
        Assert.NotNull(PartWindowModel.ApplyEditor(draft, bell, Def("bellV"), PartWindowModel.EditorActionVariantPrefix + "Nope"));
        Assert.Null(draft.Entries.First(e => e.EntryId == bell).LaunchSettings?.SelectedVariant);
    }

    [Fact]
    public void Selecting_the_single_bell_moves_the_part_hanging_on_its_bottom_node_and_back()
    {
        var (draft, bell, tank) = BellWithTank();
        var before = draft.Entries.First(e => e.EntryId == tank).AssemblyPose.Position;
        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Single"));
        var after = draft.Entries.First(e => e.EntryId == tank).AssemblyPose.Position;
        // The node is 1.0 m lower (-2.5 against -1.5); the tank is on it, so it is 1.0 m lower (known from the two configs, not from the rule).
        Assert.Equal(1.0, (before - after).Magnitude, 9);
        // The tank's top node still meets the engine's bottom node.
        Assert.Equal(0.0, (WorldNode(draft, bell, "bellV", "node_stack_bottom") - WorldNode(draft, tank, "tankV", "node_stack_top")).Magnitude, 9);
        Assert.Equal("Single", draft.Entries.First(e => e.EntryId == bell).LaunchSettings!.Value.SelectedVariant);

        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Double"));
        Assert.Equal(0.0, (draft.Entries.First(e => e.EntryId == tank).AssemblyPose.Position - before).Magnitude, 9);
        // The part's default is kept as no selection, as the files keep it.
        Assert.Null(draft.Entries.First(e => e.EntryId == bell).LaunchSettings!.Value.SelectedVariant);
    }

    [Fact]
    public void The_mass_delta_rides_on_the_part_and_goes_back_with_the_default()
    {
        var (draft, bell, _) = BellWithTank();
        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Single"));
        Assert.Equal(2.5, draft.Entries.First(e => e.EntryId == bell).MassTonnes!.Value, 9);
        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Double"));
        Assert.Equal(2.0, draft.Entries.First(e => e.EntryId == bell).MassTonnes!.Value, 9);
    }

    [Fact]
    public void A_part_hung_by_a_node_the_variant_moves_follows_it_with_everything_below()
    {
        var draft = new EditorAssemblyDraft();
        var root = draft.PlaceRoot("tankV", massTonnes: 1.0);
        var cap = draft.Attach(root, Node("tankV", "node_stack_bottom"), "capV", Node("capV", "node_stack_top"), childMassTonnes: 1.0);
        var below = draft.Attach(cap, Node("capV", "node_stack_bottom"), "tankV", Node("tankV", "node_stack_top"), childMassTonnes: 1.0);
        var capBefore = draft.Entries.First(e => e.EntryId == cap).AssemblyPose.Position;
        var belowBefore = draft.Entries.First(e => e.EntryId == below).AssemblyPose.Position;

        Assert.Null(EditorVariantRules.Select(draft, cap, Def("capV"), "Tall"));
        var capAfter = draft.Entries.First(e => e.EntryId == cap).AssemblyPose.Position;
        var belowAfter = draft.Entries.First(e => e.EntryId == below).AssemblyPose.Position;
        // Its top node went 0.5 m up its own axis, so the part drops 0.5 m to keep that node on the tank's bottom node, and what hangs below drops with it.
        Assert.Equal(0.5, (capBefore - capAfter).Magnitude, 9);
        Assert.Equal(0.5, (belowBefore - belowAfter).Magnitude, 9);
        Assert.Equal(0.0, (WorldNode(draft, root, "tankV", "node_stack_bottom") - WorldNode(draft, cap, "capV", "node_stack_top")).Magnitude, 9);
        Assert.Equal(0.0, (WorldNode(draft, cap, "capV", "node_stack_bottom") - WorldNode(draft, below, "tankV", "node_stack_top")).Magnitude, 9);

        // The implicit base is selectable and is the default.
        Assert.Null(EditorVariantRules.Select(draft, cap, Def("capV"), PartVariantsEntry.BaseName));
        Assert.Null(draft.Entries.First(e => e.EntryId == cap).LaunchSettings!.Value.SelectedVariant);
        Assert.Equal(0.0, (draft.Entries.First(e => e.EntryId == cap).AssemblyPose.Position - capBefore).Magnitude, 9);
    }

    [Fact]
    public void The_symmetry_set_switches_together_and_each_keeps_its_own_child()
    {
        var draft = new EditorAssemblyDraft();
        var a = draft.PlaceFree("bellV", new Pose(new Vec3(0, 0, 0), Quat.Identity), 2.0);
        var b = draft.PlaceFree("bellV", new Pose(new Vec3(5, 0, 0), Quat.Identity), 2.0);
        var tankA = draft.Attach(a, Node("bellV", "node_stack_bottom"), "tankV", Node("tankV", "node_stack_top"), childMassTonnes: 1.0);
        var tankB = draft.Attach(b, Node("bellV", "node_stack_bottom"), "tankV", Node("tankV", "node_stack_top"), childMassTonnes: 1.0);
        draft.FormGroup(new[] { a, b });
        Assert.Null(EditorVariantRules.Select(draft, a, Def("bellV"), "Single"));
        foreach (var (engine, tank) in new[] { (a, tankA), (b, tankB) })
        {
            Assert.Equal("Single", draft.Entries.First(e => e.EntryId == engine).LaunchSettings!.Value.SelectedVariant);
            Assert.Equal(2.5, draft.Entries.First(e => e.EntryId == engine).MassTonnes!.Value, 9);
            Assert.Equal(0.0, (WorldNode(draft, engine, "bellV", "node_stack_bottom") - WorldNode(draft, tank, "tankV", "node_stack_top")).Magnitude, 9);
        }
        Assert.Equal(5.0, draft.Entries.First(e => e.EntryId == tankB).AssemblyPose.Position.X - draft.Entries.First(e => e.EntryId == tankA).AssemblyPose.Position.X, 9);
    }

    [Fact]
    public void Selection_keeps_the_other_launch_settings_of_each_member()
    {
        var (draft, bell, _) = BellWithTank();
        draft.SetLaunchSettings(bell, new PartLaunchSettings().WithThrustLimit(0.5));
        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Single"));
        var settings = draft.Entries.First(e => e.EntryId == bell).LaunchSettings!.Value;
        Assert.Equal(0.5, settings.ThrustLimit!.Value, 9);
        Assert.Equal("Single", settings.SelectedVariant);
    }

    [Fact]
    public void The_choice_is_saved_in_the_craft_and_loaded_with_the_child_still_on_the_node()
    {
        var (draft, bell, tank) = BellWithTank();
        Assert.Null(EditorVariantRules.Select(draft, bell, Def("bellV"), "Single"));
        var doc = EditorAssemblyDraftCraftWriter.Write(draft, Catalogue, "V380");
        Assert.Equal("Single", PartVariantsData.SavedSelection(doc.Parts[0]));
        var result = EditorAssemblyDraftCraftLoader.Load(doc, Catalogue);
        var success = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(result);
        var loaded = success.Draft;
        var loadedBell = loaded.Entries.First(e => e.PartName == "bellV");
        var loadedTank = loaded.Entries.First(e => e.PartName == "tankV");
        Assert.Equal("Single", loadedBell.LaunchSettings!.Value.SelectedVariant);
        Assert.Equal("node_stack_bottom", loadedTank.ParentNodeKey);
        Assert.Equal(0.0, (WorldNode(loaded, loadedBell.EntryId, "bellV", "node_stack_bottom") - WorldNode(loaded, loadedTank.EntryId, "tankV", "node_stack_top")).Magnitude, 6);
        _ = tank;
    }

    [Fact]
    public void The_default_variant_nodes_apply_to_a_part_with_no_saved_choice()
    {
        var def = Def("bellV");
        Assert.Equal(-1.5, def.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom").PosY, 9);
        Assert.Equal(-2.5, def.WithVariant("Single").GetAttachmentNodes().First(n => n.Key == "node_stack_bottom").PosY, 9);
    }
}
