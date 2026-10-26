// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 654: the editor's centre-of-mass marker is the mass-weighted launch centre (config masses, the fuel as set, the people), in the VAB and the SPH.</summary>
public class EditorCom654Tests
{
    private static AttachmentNode Node(string key)
    {
        Assert.True(AttachmentNode.TryParse(key, "0,0,0,0,-1,0", out var n));
        return n;
    }

    private static PartCatalogue Catalogue() => new(new[]
    {
        PartDefinition.Parse("PART\n{\n    name = pod\n    mass = 1\n}"),
        PartDefinition.Parse("PART\n{\n    name = engine\n    mass = 2\n    MODULE\n    {\n        name = ModuleEngines\n        maxThrust = 100\n    }\n}"),
        PartDefinition.Parse("PART\n{\n    name = tank\n    mass = 0.5\n    RESOURCE\n    {\n        name = LiquidFuel\n        amount = 100\n        maxAmount = 100\n    }\n}"),
    });

    private static readonly Dictionary<string, double> Densities = new() { ["LiquidFuel"] = 5.0 }; // kg per unit

    /// <summary>Pod at 0, tank at -4, engine at -6 (along the craft's length, y), all placed WITHOUT a mass as the editor's placement does.</summary>
    private static (EditorAssemblyDraft Draft, string Tank) Plane(EditorFacility facility)
    {
        var draft = new EditorAssemblyDraft(facility);
        var root = draft.PlaceRoot("pod");
        var tank = draft.AttachAt(root, Node("node_stack_bottom"), "tank", Node("node_stack_top"), new Pose(new Vec3(0, -2, 0), Quat.Identity));
        draft.AttachAt(tank, Node("node_stack_bottom"), "engine", Node("node_stack_top"), new Pose(new Vec3(0, -6, 0), Quat.Identity));
        return (draft, tank);
    }

    private static double ExpectedY(double tankFuelUnits) =>
        // pod 1000 kg at 0, tank (500 + 5 * units) kg at -4, engine 2000 kg at -6
        (-2 * (500 + 5 * tankFuelUnits) + -6 * 2000.0) / (1000.0 + 500 + 5 * tankFuelUnits + 2000.0);

    [Theory]
    [InlineData(EditorFacility.SPH)]
    [InlineData(EditorFacility.VAB)]
    public void Centre_of_mass_is_the_wet_mass_weighted_point_even_when_entries_carry_no_mass(EditorFacility facility)
    {
        var (draft, _) = Plane(facility);
        var com = EditorCentres.Compute(draft, Catalogue(), Densities).CentreOfMass;
        Assert.Equal(ExpectedY(100), com.Y, 6);
        // Not the average of the positions (-8/3), which is where a massless entry set used to put it.
        Assert.True(System.Math.Abs(com.Y - -8.0 / 3.0) > 0.3);
    }

    [Theory]
    [InlineData(EditorFacility.SPH)]
    [InlineData(EditorFacility.VAB)]
    public void Changing_a_tanks_fuel_moves_the_centre_of_mass(EditorFacility facility)
    {
        var (draft, tank) = Plane(facility);
        var full = EditorCentres.Compute(draft, Catalogue(), Densities).CentreOfMass;

        draft.SetLaunchSettings(tank, new PartLaunchSettings().WithResourceFill("LiquidFuel", 10));
        var low = EditorCentres.Compute(draft, Catalogue(), Densities).CentreOfMass;
        Assert.Equal(ExpectedY(10), low.Y, 6);
        Assert.True(low.Y < full.Y - 0.1, $"less fuel in the middle tank moves the centre toward the engine");

        draft.SetLaunchSettings(tank, new PartLaunchSettings().WithResourceFill("LiquidFuel", 0));
        Assert.Equal(ExpectedY(0), EditorCentres.Compute(draft, Catalogue(), Densities).CentreOfMass.Y, 6);
    }

    [Fact]
    public void The_launch_mass_readout_follows_a_fuel_edit()
    {
        var (draft, tank) = Plane(EditorFacility.SPH);
        var catalogue = Catalogue();
        Periapsis.Data.Parts.PartDefinition? Lookup(string name) => catalogue.TryGet(name, out var d) ? d : null;
        var full = Periapsis.Sim.Career.FacilityLimitRules.OfDraft(draft, Lookup, Densities).MassTonnes;
        draft.SetLaunchSettings(tank, new PartLaunchSettings().WithResourceFill("LiquidFuel", 0));
        var empty = Periapsis.Sim.Career.FacilityLimitRules.OfDraft(draft, Lookup, Densities).MassTonnes;
        Assert.Equal(4.0, full, 6);   // 1 + 0.5 + 0.5 (100 units at 5 kg) + 2
        Assert.Equal(3.5, empty, 6);
    }

    [Fact]
    public void A_heavy_part_at_one_end_pulls_the_centre_to_that_end()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.SPH);
        var root = draft.PlaceRoot("pod");
        draft.AttachAt(root, Node("node_stack_bottom"), "engine", Node("node_stack_top"), new Pose(new Vec3(0, -10, 0), Quat.Identity));
        // 1 t at 0 and 2 t at -10: the centre is at -20/3, aft of the middle (-5).
        Assert.Equal(-20.0 / 3.0, EditorCentres.Compute(draft, Catalogue()).CentreOfMass.Y, 9);
    }

    [Fact]
    public void Snapshot_without_a_mass_on_the_entry_uses_the_catalogue_mass_like_the_launch()
    {
        var (draft, _) = Plane(EditorFacility.SPH);
        var withDensities = EditorCentres.Compute(draft, Catalogue(), Densities).CentreOfMass;
        var without = EditorCentres.Compute(draft, Catalogue()).CentreOfMass; // dry: no densities known
        Assert.Equal((-2 * 500.0 + -6 * 2000.0) / 3500.0, without.Y, 6);
        Assert.NotEqual(withDensities.Y, without.Y, 3);
    }
}
