// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 930: a part with a shroud has a Shroud switch; the choice round-trips through the craft file and reaches the assembly.</summary>
public class PartShroudTests
{
    private const string PartsText = """
        PART
        {
            name = plate
            mass = 0.25
            node_stack_top = 0,0.2,0,0,1,0,2
            node_stack_bottom = 0,0,0,0,-1,0,2
            MODULE
            {
                name = ModuleDecouple
                isEnginePlate = true
            }
            MODULE
            {
                name = ModuleJettison
                jettisonName = Shroud2x0
                bottomNodeName = bottom
                isFairing = True
            }
        }
        PART
        {
            name = bare
            mass = 1
            node_stack_bottom = 0,-1,0,0,-1,0,2
        }
        """;

    private static string CraftText(string module) =>
        "ship = T\nversion = 1.12.5\ntype = VAB\n"
        + "PART\n{\n part = plate_1\n partName = Part\n pos = 0,0,0\n rot = 0,0,0,1\n istg = 0\n" + module + "}\n";

    [Fact]
    public void The_shroud_switch_round_trips_through_the_craft_and_reaches_the_assembly_and_a_plate_has_no_crossfeed_row()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        Assert.True(PartShroud.Has(catalogue.ByName["plate"]));
        Assert.False(PartShroud.Has(catalogue.ByName["bare"]));
        Assert.True(catalogue.TryGet("plate", out var def));

        var load = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(CraftText("")), catalogue));
        var entry = load.Draft.Entries.Single();
        Assert.Null(entry.LaunchSettings?.ShroudHidden);

        var model = PartWindowModel.BuildEditor(load.Draft, entry.EntryId, def!, "plate");
        Assert.Contains(model.Actions, a => a.Id == PartWindowModel.EditorActionShroud && a.Label == "Shroud: On");
        Assert.DoesNotContain(model.Actions, a => a.Label.StartsWith("Crossfeed", StringComparison.Ordinal));

        Assert.Null(PartWindowModel.ApplyEditor(load.Draft, entry.EntryId, def!, PartWindowModel.EditorActionShroud));
        Assert.True(load.Draft.Entries.Single().LaunchSettings?.ShroudHidden);
        var text = EditorAssemblyDraftCraftWriter.Write(load.Draft, catalogue, "t").ToConfigString();
        Assert.Contains("shroudHideOverride = True", text);
        var again = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), catalogue));
        Assert.True(again.Draft.Entries.Single().LaunchSettings?.ShroudHidden);
        Assert.True(CraftAssembly.Build(CraftDocument.Parse(text), catalogue.ByName).Parts.Single().ShroudHidden);

        Assert.Null(PartWindowModel.ApplyEditor(again.Draft, again.Draft.Entries.Single().EntryId, def!, PartWindowModel.EditorActionShroud));
        Assert.Null(again.Draft.Entries.Single().LaunchSettings?.ShroudHidden);
        Assert.DoesNotContain("shroudHideOverride", EditorAssemblyDraftCraftWriter.Write(again.Draft, catalogue, "t").ToConfigString());
    }
}
