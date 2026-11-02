// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1383 [P]: the drill's ore and charge scale with T * m, m the best engineer aboard (wiki 'Drill-O-Matic' Mining Excavator).</summary>
public class DrillEngineerTests
{
    [Theory]
    [InlineData(null, 0.05)]
    [InlineData(0, 0.25)]
    [InlineData(1, 0.45)]
    [InlineData(2, 0.65)]
    [InlineData(3, 0.85)]
    [InlineData(4, 1.05)]
    [InlineData(5, 1.25)]
    public void The_multiplier_follows_the_wiki_table(int? level, double expected) =>
        Assert.Equal(expected, DrillEngineer.Multiplier(level), 9);

    private static ResourceHarvesterEntry RadialDrill()
    {
        const string text = """
            PART
            {
                name = demo_radial
                MODULE
                {
                    name = ModuleResourceHarvester
                    HarvesterType = 0
                    Efficiency = 1.5
                    ResourceName = Ore
                    INPUT_RESOURCE
                    {
                        ResourceName = ElectricCharge
                        Ratio = 15
                    }
                }
            }
            """;
        return Assert.Single(ResourceHarvesterData.ReadPart(PartCatalogue.FromText(text).ByName["demo_radial"]));
    }

    private static ConverterStepResult Run(double abundance, double thermal, double engineer)
    {
        var inv = new ResourceInventory(1000, new[]
        {
            ResourceTank.Create(ResourceDefinition.Create("Ore", 10), 0, 1000),
            ResourceTank.Create(ResourceDefinition.ElectricCharge, 500, 1000),
        });
        return ResourceConverterSystem.Step(inv, Array.Empty<ConverterRun>(), 1.0,
            new[] { new HarvesterRun("d", RadialDrill(), abundance, thermal, engineer) });
    }

    [Theory]
    [InlineData(1.0, 0.05, 0.75)]
    [InlineData(1.0, 1.25, 18.75)]
    [InlineData(0.5, 0.65, 4.875)]
    public void Charge_is_the_config_charge_times_T_times_m(double thermal, double m, double expectedCharge) =>
        Assert.Equal(expectedCharge, Run(0.2, thermal, m).ElectricChargeUsed, 9);

    [Fact]
    public void Ore_is_B_times_c_times_T_times_m()
    {
        var r = Run(0.2, 0.5, 0.85);
        Assert.Equal(1.5 * 0.2 * 0.5 * 0.85, r.Inventory.Tanks.Single(t => t.Definition.Name == "Ore").Amount, 9);
    }
}
