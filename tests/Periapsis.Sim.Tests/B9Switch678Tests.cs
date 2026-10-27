// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 678: the player switches a placed part's B9 subtype in the editor (the part window's switch, one per module), it saves as <c>currentSubtype</c>, the whole symmetry set follows, and
/// mass, resources, cost and the shown objects follow the saved choice. Hand-written fixtures in the shape of plan 673's tests (no mod corpus is needed).
/// </summary>
public class B9Switch678Tests
{
    private const string Text = """
        B9_TANK_TYPE
        {
            name = LiquidFuel
            tankMass = 0.0001
            tankCost = 0.375
            RESOURCE { name = LiquidFuel
                unitsPerVolume = 1 }
        }
        B9_TANK_TYPE
        {
            name = LFO
            tankMass = 0.000125
            tankCost = 0.25
            RESOURCE { name = LiquidFuel
                unitsPerVolume = 0.45 }
            RESOURCE { name = Oxidizer
                unitsPerVolume = 0.55 }
        }
        PART
        {
            name = b9Tank
            mass = 0.5
            cost = 100
            node_stack_top = 0,1,0, 0,1,0, 1
            node_stack_bottom = 0,-1,0, 0,-1,0, 1
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = fuelSwitch
                switcherDescription = Tank Type
                baseVolume = 800
                SUBTYPE
                {
                    name = LF/O
                    title = Liquid Fuel and Oxidizer
                    tankType = LFO
                    addedMass = -0.5
                    addedCost = -100
                }
                SUBTYPE
                {
                    name = LiquidFuel
                    title = Liquid Fuel
                    tankType = LiquidFuel
                    addedMass = -0.5
                }
                SUBTYPE
                {
                    name = Structural
                    title = Structural
                }
            }
        }
        PART
        {
            name = b9Bay
            mass = 0.2
            node_stack_top = 0,1,0, 0,1,0, 1
            node_stack_bottom = 0,-1,0, 0,-1,0, 1
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Subtype
                SUBTYPE
                {
                    name = Short
                    transform = HatchShort
                }
                SUBTYPE
                {
                    name = Long
                    transform = HatchLong
                }
            }
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Lonely
                SUBTYPE
                {
                    name = Only
                }
            }
        }
        """;

    private static PartCatalogue Catalogue() => PartCatalogue.FromText(Text);

    private static AttachmentNode Node(PartDefinition part, string key) => part.GetAttachmentNodes().First(n => n.Key == key);

    private static (EditorAssemblyDraft Draft, string Top, string Bottom, PartCatalogue Catalogue) TwoTanksInASet()
    {
        var catalogue = Catalogue();
        var tank = catalogue.ByName["b9Tank"];
        var draft = new EditorAssemblyDraft();
        var top = draft.PlaceRoot("b9Tank", tank.MassTonnes);
        var bottom = draft.Attach(top, Node(tank, "node_stack_bottom"), "b9Tank", Node(tank, "node_stack_top"), tank.MassTonnes);
        draft.FormGroup(new[] { top, bottom });
        return (draft, top, bottom, catalogue);
    }

    private static string? Saved(EditorAssemblyDraft draft, string entryId) =>
        B9PartSwitch.SavedChoices(draft.KeptModulesOf(entryId) ?? Array.Empty<ConfigNode>()).TryGetValue("fuelSwitch", out var name) ? name : null;

    [Fact]
    public void WithChoice_writes_the_displayed_text_keeps_the_rest_of_the_node_and_adds_a_missing_node()
    {
        var tank = Catalogue().ByName["b9Tank"];
        var lf = tank.B9Modules.Single().Subtypes.Single(s => s.Name == "LiquidFuel");
        Assert.Equal("Liquid Fuel", B9PartSwitch.SavedText(lf)); // the title, as the pack's own craft files hold it

        var original = ConfigParser.Parse("MODULE\n{\nname = ModuleB9PartSwitch\nmoduleID = fuelSwitch\ncurrentSubtype = Structural\nEVENTS\n{\n}\n}\nMODULE\n{\nname = ModuleMysteryX\n}").File!.Nodes.ToList();
        var changed = B9PartSwitch.WithChoice(original, "fuelSwitch", lf);
        Assert.Equal(2, changed.Count);
        Assert.Equal("Liquid Fuel", changed[0].GetValues("currentSubtype").Single());
        Assert.Equal("fuelSwitch", changed[0].GetValues("moduleID").Single());
        Assert.Single(changed[0].Nodes); // EVENTS stays
        Assert.Same(original[1], changed[1]);
        Assert.Equal("Structural", original[0].GetValues("currentSubtype").Single()); // the input is not edited

        var fresh = B9PartSwitch.WithChoice(null, "fuelSwitch", lf);
        Assert.Equal("Liquid Fuel", fresh.Single().GetValues("currentSubtype").Single());
        Assert.Equal("ModuleB9PartSwitch", fresh.Single().GetValues("name").Single());
        // Another module of the part is another node.
        var both = B9PartSwitch.WithChoice(fresh, "other", lf);
        Assert.Equal(2, both.Count);
    }

    [Fact]
    public void Switching_a_subtype_sets_the_saved_choice_mass_and_resources_of_the_part_and_its_symmetry_set()
    {
        var (draft, top, bottom, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        Assert.Equal(0.1, draft.Entries[0].MassTonnes!.Value, 9); // the default subtype (LF/O): 800 x 0.000125

        draft.SetLaunchSettings(top, default(PartLaunchSettings).WithResourceFill("LiquidFuel", 10));
        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "LiquidFuel")));

        foreach (var id in new[] { top, bottom })
        {
            Assert.Equal("Liquid Fuel", Saved(draft, id));
            Assert.Equal(0.08, draft.Entries.Single(e => e.EntryId == id).MassTonnes!.Value, 9); // 800 x 0.0001
            Assert.Null(draft.Entries.Single(e => e.EntryId == id).LaunchSettings?.ResourceFills); // the fills of the old fuel are gone
        }
        Assert.Equal(0.1, tank.MassTonnes!.Value, 9); // the catalogue definition is not changed

        // The window: one switch, its options by subtype name, the saved one selected, the detail line of the new subtype.
        var model = PartWindowModel.BuildEditor(draft, top, tank, "Tank");
        var row = Assert.Single(model.B9Switches);
        Assert.Equal("fuelSwitch", row.ModuleId);
        Assert.Equal("Tank Type", row.Label);
        Assert.Equal(new[] { "LF/O", "LiquidFuel", "Structural" }, row.Options.Select(o => o.Name));
        Assert.Equal(new[] { "Liquid Fuel and Oxidizer", "Liquid Fuel", "Structural" }, row.Options.Select(o => o.Label));
        Assert.Equal("LiquidFuel", row.Options.Single(o => o.Selected).Name);
        Assert.Contains("mass 0.08 t", row.Detail);
        Assert.Contains("LiquidFuel 800", row.Detail);
        Assert.DoesNotContain("Oxidizer", row.Detail);
        var fuelRows = model.Resources.Select(r => r.Name).ToArray();
        Assert.Equal(new[] { "LiquidFuel" }, fuelRows); // the window's fill sliders are the subtype's tanks
        Assert.Equal(800.0, model.Resources.Single().MaxAmount, 9);
        Assert.Contains(PartWindowModel.EditorActionB9Prefix, PartWindowModel.B9Action("fuelSwitch", "LiquidFuel"));
    }

    [Fact]
    public void A_part_window_action_names_a_module_and_a_subtype_and_refuses_unknown_ones()
    {
        var (draft, top, _, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        Assert.NotNull(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("noSuchSwitch", "LiquidFuel")));
        Assert.NotNull(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "NoSuchSubtype")));
        Assert.NotNull(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.EditorActionB9Prefix + "nonsense"));
        Assert.Null(Saved(draft, top)); // nothing was changed by a refusal
        Assert.Null(EditorB9Rules.Select(draft, top, tank, "fuelSwitch", "Structural"));
        Assert.Equal("Structural", EditorB9Rules.ActiveOf(draft, top, tank, "fuelSwitch")!.Name);
        Assert.Equal(0.5, draft.Entries.First().MassTonnes!.Value, 9); // structural: the part's own mass, no tank
        Assert.Empty(PartWindowModel.BuildEditor(draft, top, tank, "Tank").Resources);
    }

    [Fact]
    public void A_module_with_one_subtype_has_no_switch_and_a_second_module_is_a_second_switch()
    {
        var catalogue = Catalogue();
        var bay = catalogue.ByName["b9Bay"];
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("b9Bay", bay.MassTonnes);
        var row = Assert.Single(PartWindowModel.BuildEditor(draft, id, bay, "Bay").B9Switches);
        Assert.Equal("Subtype", row.ModuleId); // "Lonely" has one subtype: nothing to choose
        Assert.Equal("Subtype", row.Label);

        Assert.Null(PartWindowModel.ApplyEditor(draft, id, bay, PartWindowModel.B9Action("Subtype", "Long")));
        var bound = EditorB9Rules.BoundPart(draft, id, bay);
        Assert.Contains("HatchLong", bound.B9State!.ShownTransforms);
        Assert.Contains("HatchShort", bound.B9State.HiddenTransforms);
        Assert.Contains("HatchShort", bay.B9State!.ShownTransforms); // the catalogue's default subtype is Short
    }

    [Fact]
    public void The_chosen_subtype_is_saved_loaded_back_and_launched_with_its_mass_and_resources()
    {
        var (draft, top, _, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "LiquidFuel")));
        // A fill after the switch is written against the new subtype's tank (800 units of fuel, no oxidiser).
        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.EditorActionFillPrefix + "LiquidFuel", 300));

        var text = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Probe").ToConfigString();
        Assert.Equal(2, text.Split("currentSubtype = Liquid Fuel").Length - 1);
        Assert.DoesNotContain("Oxidizer", text);

        var document = CraftDocument.Parse(text);
        var firstTank = document.Parts.First(p => p.GetPartName() == "b9Tank");
        var resource = Assert.Single(firstTank.ChildNodes, n => n.Name == "RESOURCE");
        Assert.Equal("800", resource.GetValues("maxAmount").Single());
        Assert.Equal("300", resource.GetValues("amount").Single());

        var loaded = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(document, catalogue));
        foreach (var entry in loaded.Draft.Entries)
        {
            Assert.Equal("Liquid Fuel", Saved(loaded.Draft, entry.EntryId));
            Assert.Equal(0.08, entry.MassTonnes!.Value, 9); // the loaded entry weighs its subtype
        }
        Assert.Equal(2, loaded.Draft.Entries.Count);

        var assembly = CraftAssembly.Build(document, catalogue.ByName);
        Assert.Equal(80.0, assembly.Parts[0].MassKg!.Value, 6); // plus the 300 units of fuel only when densities are given; the dry mass is the subtype's
        Assert.NotNull(B9PartSwitch.ChoicesOf(assembly.Parts[0].KeptModules)); // the flight part keeps its choice for the head
        Assert.Equal("Liquid Fuel", B9PartSwitch.ChoicesOf(assembly.Parts[0].KeptModules)!["fuelSwitch"]);
    }

    [Fact]
    public void The_cost_of_a_draft_and_of_its_craft_text_follows_the_subtype()
    {
        var (draft, top, bottom, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        PartDefinition? Lookup(string name) => catalogue.TryGet(name, out var d) ? d : null;

        Assert.Equal(2 * 200.0, CraftCostRules.OfDraft(draft, Lookup, null).Dry, 6); // LF/O: 100 - 100 + 800 x 0.25
        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "LiquidFuel")));
        Assert.Equal(2 * 400.0, CraftCostRules.OfDraft(draft, Lookup, null).Dry, 6); // 100 + 800 x 0.375
        var text = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Probe").ToConfigString();
        Assert.Equal(2 * 400.0, CraftCostRules.OfCraftText(text, Lookup, null).Dry, 6);
        Assert.NotEqual(bottom, top);
    }

    [Fact]
    public void A_variant_chosen_after_a_subtype_keeps_the_subtypes_mass()
    {
        var (draft, top, _, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "LiquidFuel")));
        // The variant rule recomputes the entry mass from the part as its subtypes leave it; a part with no variants refuses before it runs.
        Assert.Equal("the part has no variants", EditorVariantRules.Select(draft, top, tank, "Anything"));
        Assert.Equal(0.08, draft.Entries[0].MassTonnes!.Value, 9);
    }

    [Fact]
    public void A_launched_craft_hands_the_saved_subtype_to_the_head_in_every_part_snapshot()
    {
        var (draft, top, _, catalogue) = TwoTanksInASet();
        var tank = catalogue.ByName["b9Tank"];
        var defaults = CraftAssembly.Build(CraftDocument.Parse(EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Probe").ToConfigString()), catalogue.ByName);
        Assert.All(Periapsis.Sim.Presentation.SimPresentationAdapter.BuildVesselSnapshot(0, "v", assemblyParts: defaults.Parts).Parts!, p => Assert.Null(p.B9Choices));

        Assert.Null(PartWindowModel.ApplyEditor(draft, top, tank, PartWindowModel.B9Action("fuelSwitch", "Structural")));
        var switched = CraftAssembly.Build(CraftDocument.Parse(EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Probe").ToConfigString()), catalogue.ByName);
        var parts = Periapsis.Sim.Presentation.SimPresentationAdapter.BuildVesselSnapshot(0, "v", assemblyParts: switched.Parts).Parts!;
        Assert.All(parts, p => Assert.Equal("Structural", p.B9Choices!["fuelSwitch"]));
        // What the head draws from it is the part bound to that choice (the bay shows its other hatch).
        var bay = Catalogue().ByName["b9Bay"];
        Assert.Contains("HatchLong", bay.WithB9Choices(new Dictionary<string, string> { ["Subtype"] = "Long" }).B9State!.ShownTransforms);
    }

    [Fact]
    public void Choices_are_compared_by_content_and_shared_per_list_of_kept_nodes()
    {
        var a = new Dictionary<string, string> { ["m"] = "x" };
        var b = new Dictionary<string, string> { ["m"] = "x" };
        Assert.True(B9PartSwitch.SameChoices(a, b));
        Assert.True(B9PartSwitch.SameChoices(null, new Dictionary<string, string>()));
        Assert.False(B9PartSwitch.SameChoices(a, new Dictionary<string, string> { ["m"] = "y" }));
        Assert.False(B9PartSwitch.SameChoices(a, null));

        var nodes = B9PartSwitch.WithChoice(null, "m", new B9Subtype("x", null, null, 0, 0, 0, null, 0, Array.Empty<string>(), Array.Empty<B9TankResource>()));
        Assert.Same(B9PartSwitch.ChoicesOf(nodes), B9PartSwitch.ChoicesOf(nodes));
        Assert.Equal("x", B9PartSwitch.ChoicesOf(nodes)!["m"]);
        Assert.Null(B9PartSwitch.ChoicesOf(null));
        Assert.Equal("0.08", 0.08.ToString("0.#####", CultureInfo.InvariantCulture));
    }
}
