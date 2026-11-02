// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;
using Periapsis.Sim.SpaceObjects;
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

    // ---- plan 1385: one drill path for planets and rocks, T x m on rock ore, heat scaled by m ----

    private const string RockDrillPart = """
        PART
        {
            name = demo_rockdrill
            mass = 0.25
            MODULE
            {
                name = ModuleAsteroidDrill
                Efficiency = 5
                PowerConsumption = 1.5
                ImpactRange = 5
                TemperatureModifier
                {
                    key = 0 10000
                    key = 250 5000
                    key = 500 2500
                    key = 750 250
                    key = 1000 0
                }
                ThermalEfficiency
                {
                    key = 0 0.1
                    key = 250 0.1
                    key = 500 1
                    key = 750 0.1
                    key = 1000 0
                }
            }
            MODULE
            {
                name = ModuleCoreHeat
                CoreTempGoal = 500
                CoreShutdownTemp = 1000
                CoreToPartRatio = 0.1
                CoreEnergyMultiplier = 0.1
                MaxCoolant = 100
            }
        }
        """;

    private static AsteroidDrillEntry RockDrill() => AsteroidDrillData.ReadPart(PartCatalogue.FromText(RockDrillPart).ByName["demo_rockdrill"])!;

    private static HeldRock Rock(double massTonnes, double oreShare) =>
        new("rock", "pid", 1u, 1, 1, "", massTonnes, massTonnes * (1.0 - oreShare), 1.0, oreShare, 0, 0.0, 0.0, 0.0);

    private static ResourceInventory RockInventory(double charge = 500.0) => new(
        1000, new[]
        {
            ResourceTank.Create(ResourceDefinition.Create("Ore", 10), 0, 1000),
            ResourceTank.Create(ResourceDefinition.ElectricCharge, charge, 1000),
        });

    [Fact]
    public void The_rock_drill_reads_its_thermal_curve()
    {
        var drill = RockDrill();
        Assert.Equal(1.0, CoreHeatModel.Efficiency(drill.ThermalEfficiency, 500), 9);
        Assert.Equal(0.1, CoreHeatModel.Efficiency(drill.ThermalEfficiency, 250), 9);
    }

    [Theory]
    [InlineData(1.0, 0.05)]
    [InlineData(1.0, 1.25)]
    [InlineData(0.5, 0.85)]
    public void Rock_ore_is_B_times_c_times_T_times_m(double thermal, double m)
    {
        var step = AsteroidDrillSystem.Step(RockInventory(), Rock(100.0, 0.85), RockDrill(), 1.0, thermal, m);
        Assert.Equal(5.0 * 0.85 * thermal * m, step.OreUnits, 9);
        Assert.Equal(step.OreUnits, step.Inventory.Tanks.Single(t => t.Definition.Name == "Ore").Amount, 9);
    }

    [Theory]
    [InlineData(1.0, 0.05)]
    [InlineData(0.2, 1.25)]
    [InlineData(0.5, 0.85)]
    public void Rock_charge_is_the_flat_config_rate_whatever_T_and_m_are(double thermal, double m)
    {
        var step = AsteroidDrillSystem.Step(RockInventory(), Rock(100.0, 0.85), RockDrill(), 2.0, thermal, m);
        Assert.Equal(1.5 * 2.0, step.ChargeUnits, 9);
    }

    [Fact]
    public void A_rock_drill_and_a_surface_drill_make_the_same_ore_from_the_same_B_c_T_m()
    {
        const double b = 1.5, c = 0.4, t = 0.7, m = 0.65;
        var surface = ResourceConverterSystem.Step(RockInventory(), Array.Empty<ConverterRun>(), 1.0,
            new[] { new HarvesterRun("d", RadialDrill(), c, t, m) });
        var rockDrill = new AsteroidDrillEntry(b, 1.5, 5.0, false);
        var rock = AsteroidDrillSystem.Step(RockInventory(), Rock(100.0, c), rockDrill, 1.0, t, m);
        Assert.Equal(surface.Harvests![ConverterKey.Harvester("d", 0)].Units, rock.OreUnits, 9);
        Assert.Equal(b * c * t * m, rock.OreUnits, 9);
    }

    [Fact]
    public void Two_drills_on_one_rock_share_what_it_holds()
    {
        var inv = RockInventory();
        var rock = Rock(0.03, 0.85); // 0.0255 t of ore above its threshold = 2.55 units at 10 kg
        var a = AsteroidDrillSystem.ToRun("a", "rock", inv, rock, RockDrill(), 1.0, 1.25)!.Value;
        var b = AsteroidDrillSystem.ToRun("b", "rock", inv, rock, RockDrill(), 1.0, 1.25)!.Value;
        var result = ResourceConverterSystem.Step(inv, Array.Empty<ConverterRun>(), 1.0, new[] { a, b }); // each would make 5.3125 in a second
        Assert.Equal(2.55, result.Harvests!.Values.Sum(h => h.Units), 9); // the rock's units are shared, not 2.55 each
    }

    private static CoreHeatSpec DrillCore() => CoreHeatData.ReadPart(PartCatalogue.FromText(RockDrillPart).ByName["demo_rockdrill"])!.Value;

    [Theory]
    [InlineData(0.05)]
    [InlineData(1.0)]
    [InlineData(1.25)]
    public void Heat_made_scales_with_m(double m) =>
        Assert.Equal(2.5 * m, CoreHeatModel.ModuleHeatKw(DrillCore(), 500, m), 9);

    [Fact]
    public void A_core_with_no_radiator_settles_hotter_the_more_the_engineer_adds()
    {
        var spec = DrillCore();
        var cold = CoreHeatModel.Step(spec, 300, 300, 0.05, null, 6000.0);
        var plain = CoreHeatModel.Step(spec, 300, 300, 1.0, null, 6000.0);
        var best = CoreHeatModel.Step(spec, 300, 300, 1.25, null, 6000.0);
        Assert.True(cold < plain && plain < best, $"{cold} {plain} {best}");
        Assert.InRange(cold, 400.0, 500.0);
    }
}
