// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 394: electric charge, part two. Per-part draw and generation lines (checked against the pool the step really moves), core heat of
/// drills and ore processors (the efficiency curve, warm-up, shutdown) and the allocation of the electrical step. Expected values are literals
/// from the configs the fixtures state and from docs/25, never arithmetic on the code's own constants.
/// </summary>
public class ElectricChargePartTwo394Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private readonly ITestOutputHelper _out;

    public ElectricChargePartTwo394Tests(ITestOutputHelper output) => _out = output;

    // Fixture rates (the part texts below state them): probe 0.05, SAS 0.02, lamp 0.5, RTG 0.75, radiator 0.1.
    private const string PartsText = """
        PART
        {
            name = demo.probe
            title = Demo Probe
            category = Pods
            mass = 0.05
            MODULE
            {
                name = ModuleCommand
                minimumCrew = 0
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.05
                }
            }
            MODULE
            {
                name = ModuleSAS
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.02
                }
            }
        }
        PART
        {
            name = demo.tank
            title = Demo Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = ElectricCharge
                amount = 20000
                maxAmount = 40000
                flowMode = ALL_VESSEL
            }
            RESOURCE
            {
                name = Ore
                amount = 0
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = demo.lamp
            title = Demo Lamp
            category = Utility
            mass = 0.001
            MODULE
            {
                name = ModuleLight
                lightName = spotlight
                resourceAmount = 0.5
            }
        }
        PART
        {
            name = demo.rtg
            title = Demo RTG
            category = Electrical
            mass = 0.04
            MODULE
            {
                name = ModuleGenerator
                isAlwaysActive = true
                OUTPUT_RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.75
                }
            }
        }
        PART
        {
            name = demo.radiator
            title = Demo Radiator
            category = Utility
            mass = 0.04
            MODULE
            {
                name = ModuleActiveRadiator
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.1
                }
            }
        }
        PART
        {
            name = demo.radpanel
            title = Demo Core Radiator
            category = Utility
            mass = 0.03
            MODULE
            {
                name = ModuleActiveRadiator
                maxEnergyTransfer = 12500
                overcoolFactor = 0.25
                isCoreRadiator = true
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.125
                }
            }
        }
        PART
        {
            name = demo.foldrad
            title = Demo Folding Radiator
            category = Utility
            mass = 0.25
            MODULE
            {
                name = ModuleActiveRadiator
                maxEnergyTransfer = 12500
                overcoolFactor = 0.25
                isCoreRadiator = true
            }
            MODULE
            {
                name = ModuleDeployableRadiator
                animationName = Deploy
            }
        }
        PART
        {
            name = demo.drill
            title = Demo Drill
            mass = 0.25
            MODULE
            {
                name = ModuleResourceHarvester
                UseSpecialistBonus = true
                SpecialistEfficiencyFactor = 0.2
                SpecialistBonusBase = 0.05
                ExperienceEffect = DrillSkill
                HarvesterType = 0
                Efficiency = 0.3
                ResourceName = Ore
                HarvestThreshold = 0.025
                AutoShutdown = true
                GeneratesHeat = true
                INPUT_RESOURCE
                {
                    ResourceName = ElectricCharge
                    Ratio = 3
                }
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
                MaxCoolant = 50
            }
            MODULE
            {
                name = ModuleAnimationGroup
                deployAnimationName = Deploy
                activeAnimationName = Drill
                moduleType = Drill
            }
        }
        """;

    private const string ResourcesText = """
        RESOURCE_DEFINITION
        {
            name = Ore
            density = 0.01
        }
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private const string Drill = "demo.drill_3";

    private static string Craft(string? extraPart = null) =>
        "ship = EC Test\nversion = periapsis-test\ntype = VAB\n"
        + "\nPART\n{\npart = demo.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\nlink = demo.drill_3\nlink = demo.lamp_4\nlink = demo.rtg_5\nlink = demo.radiator_6\n"
        + (extraPart is null ? "" : "link = " + extraPart + "_7\n") + "}\n"
        + (extraPart is null ? "" : "\nPART\n{\npart = " + extraPart + "_7\npos = 0,-1,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n")
        + "\nPART\n{\npart = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.drill_3\npos = 0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.lamp_4\npos = -0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.rtg_5\npos = 0,0,0.5\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n"
        + "\nPART\n{\npart = demo.radiator_6\npos = 0,0,-0.5\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n";

    private static DemoFreePlaySession Session(bool pad, string? extraPart = null)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-394-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "ec394.craft");
        File.WriteAllText(craftPath, Craft(extraPart));
        var s = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: pad ? 0 : 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: pad,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.ResourceAbundance = ResourceAbundanceTable.Create("Ore", (8, 8));
        return s;
    }

    private static void Run(DemoFreePlaySession s, double seconds, double dt = 0.02)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / dt); i++)
            s.Step(dt);
    }

    private static double Amount(DemoFreePlaySession s, string resource) =>
        s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == resource).Sum(t => t.Amount);

    private static string IdOf(DemoFreePlaySession s, string partName) =>
        s.World.Vessels[P].AssemblyParts!.First(p => p.PartName == partName).PartInstanceId;

    // ── Per-part lines ────────────────────────────────────────────────────────────

    [Fact]
    public void Each_part_lists_the_constant_draw_or_generation_its_config_states()
    {
        var s = Session(pad: false);

        var probe = s.GetPartPowerLines(P, IdOf(s, "demo_probe"));
        Assert.Equal(new[] { "Command", "SAS" }, probe.Select(l => l.Kind).ToArray());
        Assert.Equal(0.05, probe[0].EcPerSecond, 9);
        Assert.Equal(0.02, probe[1].EcPerSecond, 9);
        Assert.All(probe, l => Assert.True(l.IsDraw));

        var rtg = Assert.Single(s.GetPartPowerLines(P, IdOf(s, "demo_rtg")));
        Assert.Equal("RTG", rtg.Kind);
        Assert.Equal(0.75, rtg.EcPerSecond, 9);
        Assert.False(rtg.IsDraw);

        var radiator = Assert.Single(s.GetPartPowerLines(P, IdOf(s, "demo_radiator")));
        Assert.Equal(0.1, radiator.EcPerSecond, 9);

        Assert.Empty(s.GetPartPowerLines(P, IdOf(s, "demo_tank")));
    }

    [Fact]
    public void A_lamp_lists_its_draw_only_while_it_is_on()
    {
        var s = Session(pad: false);
        var lamp = IdOf(s, "demo_lamp");
        Assert.Empty(s.GetPartPowerLines(P, lamp));
        Assert.Null(s.SetLight(P, lamp, true));
        var line = Assert.Single(s.GetPartPowerLines(P, lamp));
        Assert.Equal("Light", line.Kind);
        Assert.Equal(0.5, line.EcPerSecond, 9);
        Assert.Null(s.SetLight(P, lamp, false));
        Assert.Empty(s.GetPartPowerLines(P, lamp));
    }

    [Fact]
    public void The_lines_add_up_to_the_net_rate_the_pool_really_moves_at()
    {
        var s = Session(pad: false);
        Assert.Null(s.SetLight(P, IdOf(s, "demo_lamp"), true));
        Run(s, 0.5); // settle the first step
        var before = Amount(s, "ElectricCharge");
        Run(s, 20.0);
        var moved = Amount(s, "ElectricCharge") - before;

        var lines = s.World.Vessels[P].AssemblyParts!.SelectMany(p => s.GetPartPowerLines(P, p.PartInstanceId)).ToList();
        var net = lines.Where(l => !l.IsDraw).Sum(l => l.EcPerSecond) - lines.Where(l => l.IsDraw).Sum(l => l.EcPerSecond);
        // 0.75 made, 0.05 + 0.02 + 0.1 + 0.5 drawn: +0.08 EC/s by the configs' own numbers.
        Assert.Equal(0.08, net, 9);
        Assert.Equal(0.08 * 20.0, moved, 2);
    }

    [Fact]
    public void The_part_window_shows_the_line_as_text()
    {
        var s = Session(pad: false);
        var probe = IdOf(s, "demo_probe");
        var info = s.GetPartInfo(P, probe)!.Value;
        var model = PartWindowModel.Build(s, info);
        Assert.Contains(model.Info, r => r.Key == "Command" && r.Text == "Command: draws 0.05 EC/s");
        Assert.Contains(model.Info, r => r.Key == "SAS" && r.Text == "SAS: draws 0.02 EC/s");
        var rtg = PartWindowModel.Build(s, s.GetPartInfo(P, IdOf(s, "demo_rtg"))!.Value);
        Assert.Contains(rtg.Info, r => r.Key == "RTG" && r.Text == "RTG: makes 0.75 EC/s");
    }

    // ── Core heat: the model ──────────────────────────────────────────────────────

    private static IReadOnlyList<Periapsis.Sim.Curves.Keyframe> DrillCurve() =>
        Assert.Single(ResourceHarvesterData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_drill"])).ThermalEfficiency!;

    private static CoreHeatSpec DrillSpec() => CoreHeatData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_drill"])!.Value;

    /// <summary>The offer of one radiator of the fixture (<c>maxEnergyTransfer</c> 12500, read as 12.5 kW, shared with no other core).</summary>
    private static readonly RadiatorOffer[] OneRadiator = { new(12.5, 0.25) };

    [Fact]
    public void The_core_reads_every_key_from_the_config_and_none_from_the_code()
    {
        var spec = DrillSpec();
        Assert.Equal(500.0, spec.GoalKelvin);
        Assert.Equal(1000.0, spec.ShutdownKelvin);
        Assert.Equal(0.1, spec.CoreToPartRatio, 12);
        Assert.Equal(50.0, spec.MaxCoolantKw);
        Assert.Equal(0.25, spec.MassTonnes, 12);
        Assert.Equal(2500.0, CoreHeatModel.ModuleHeatKw(spec, 500, 1) * 1000.0, 6); // the curve's 2500 at the goal, as 2.5 kW
        var radiator = CoreRadiatorData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_radpanel"])!.Value;
        Assert.Equal(new CoreRadiatorSpec(12500, 0.25, false, true, false), radiator);
        var folding = CoreRadiatorData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_foldrad"])!.Value;
        Assert.True(folding.Deployable);
        Assert.Null(CoreRadiatorData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_radiator"])); // no maxEnergyTransfer: an EC draw only
    }

    [Fact]
    public void A_running_drill_warms_at_its_curve_heat_over_the_core_capacity()
    {
        // 300 K: the curve gives 4500, read as 4.5 kW; the core's capacity is 0.25 t x 800 x 1 % = 2 kJ/K; the loss to a part at 300 K is 0.
        var t = CoreHeatModel.Step(DrillSpec(), 300, 300, 1, null, 1.0);
        Assert.Equal(300 + 4.5 / 2.0, t, 1);
    }

    [Fact]
    public void With_a_radiator_that_is_enough_the_core_reaches_its_goal_and_holds_there()
    {
        var spec = DrillSpec();
        var t = CoreHeatModel.Step(spec, 300, 300, 1, OneRadiator, 1500.0);
        Assert.InRange(t, 500.0, 530.0);
        Assert.InRange(CoreHeatModel.Efficiency(DrillCurve(), t), 0.85, 1.0);
        var later = CoreHeatModel.Step(spec, t, 300, 1, OneRadiator, 600.0);
        Assert.Equal(t, later, 0); // held to within a kelvin
    }

    [Fact]
    public void Without_a_radiator_the_core_runs_hot_and_its_efficiency_collapses()
    {
        var spec = DrillSpec();
        var t = CoreHeatModel.Step(spec, 300, 300, 1, null, 3000.0);
        Assert.InRange(t, 650.0, 800.0);
        Assert.True(CoreHeatModel.Efficiency(DrillCurve(), t) < 0.5);
    }

    [Fact]
    public void Radiators_together_take_no_more_than_the_cores_max_coolant()
    {
        var spec = DrillSpec();
        var huge = new[] { new RadiatorOffer(1e6, 0.25) };
        Assert.Equal(50.0, CoreHeatModel.RadiatorCoolingKw(spec, 900, 300, true, huge), 9);
        // At the goal and below it a running core is not cooled.
        Assert.Equal(0.0, CoreHeatModel.RadiatorCoolingKw(spec, 500, 300, true, huge), 9);
        // An idle core is cooled down to its part's temperature, not to its goal.
        Assert.True(CoreHeatModel.RadiatorCoolingKw(spec, 450, 300, false, OneRadiator) > 0.0);
    }

    [Fact]
    public void A_long_warp_step_stays_between_the_part_and_the_hottest_the_curves_allow()
    {
        var spec = DrillSpec();
        var t = CoreHeatModel.Step(spec, 300, 300, 1, null, 1e7);
        Assert.InRange(t, 300.0, 1000.0);
        var cooled = CoreHeatModel.Step(spec, 900, 300, 0, OneRadiator, 1e7);
        Assert.InRange(cooled, 299.0, 301.0);
    }

    [Fact]
    public void The_saved_energy_is_the_temperature_times_the_parts_heat_capacity()
    {
        var spec = DrillSpec();
        Assert.Equal(400.0 * 0.25 * 800.0, CoreHeatModel.SavedEnergyKj(spec, 400), 6);
        Assert.Equal(400.0, CoreHeatModel.KelvinOfSavedEnergy(spec, 80000.0), 9);
    }

    [Fact]
    public void A_passive_core_is_heated_by_its_energy_curve_times_the_multiplier()
    {
        var rtg = CoreHeatData.ReadPart(PartCatalogue.FromText("""
            PART
            {
                name = demo.rtgcore
                mass = 0.08
                MODULE
                {
                    name = ModuleCoreHeat
                    CoreTempGoal = 350
                    CoreShutdownTemp = 10000
                    CoreEnergyMultiplier = 0.01
                    MaxCoolant = 0
                    PassiveEnergy
                    {
                        key = 0 25000
                        key = 200 10000
                        key = 250 50
                        key = 300 25
                        key = 350 0
                    }
                }
            }
            """).ByName["demo_rtgcore"])!.Value;
        Assert.Equal(0.0, rtg.MaxCoolantKw);
        Assert.Equal(50.0 * 0.01 * 0.001, CoreHeatModel.PassiveHeatKw(rtg, 250), 9);
        Assert.Equal(0.0, CoreHeatModel.PassiveHeatKw(rtg, 400), 9);
        // No radiator can cool it, whatever is offered.
        Assert.Equal(0.0, CoreHeatModel.RadiatorCoolingKw(rtg, 600, 300, false, OneRadiator), 9);
    }

    [Fact]
    public void The_efficiency_follows_the_curve_the_config_states_and_is_one_without_a_curve()
    {
        var entry = Assert.Single(ResourceHarvesterData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_drill"]));
        Assert.NotNull(entry.ThermalEfficiency);
        Assert.Equal(0.1, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 0), 9);
        Assert.Equal(0.1, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 250), 9);
        Assert.Equal(1.0, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 500), 9);
        Assert.Equal(0.1, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 750), 9);
        Assert.Equal(0.0, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 1000), 9);
        Assert.Equal(0.0, CoreHeatModel.Efficiency(entry.ThermalEfficiency, 2000), 9); // clamps past the last key
        Assert.Equal(1.0, CoreHeatModel.Efficiency(null, 300), 12);
        var core = CoreHeatData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_drill"])!.Value;
        Assert.Equal(500.0, core.GoalKelvin);
        Assert.Equal(1000.0, core.ShutdownKelvin);
    }

    [Fact]
    public void The_efficiency_multiplies_what_a_drill_makes_and_the_charge_it_takes()
    {
        var entry = Assert.Single(ResourceHarvesterData.ReadPart(PartCatalogue.FromText(PartsText).ByName["demo_drill"]));
        var inv = new ResourceInventory(1000, new[]
        {
            ResourceTank.Create(ResourceDefinition.Create("Ore", 10), 0, 100),
            ResourceTank.Create(ResourceDefinition.ElectricCharge, 500, 1000),
        });
        var cold = ResourceConverterSystem.Step(inv, Array.Empty<ConverterRun>(), 1.0, new[] { new HarvesterRun("d", entry, 0.08, 0.25) });
        Assert.Equal(0.3 * 0.08 * 0.25, cold.Inventory.Tanks.Single(t => t.Definition.Name == "Ore").Amount, 9);
        Assert.Equal(3.0 * 0.25, cold.ElectricChargeUsed, 9); // plan 1383 [P]: the charge scales with T * m too (the plan 394 reading kept it at 3.0)
    }

    // ── Core heat: in a flight ────────────────────────────────────────────────────

    /// <summary>The engineer level the heat tests fly with: m = 1.05, the nearest the wiki's table gets to the unscaled heat these tests were fitted on (plan 1385).</summary>
    private const int HeatTestEngineerLevel = 4;

    private static void DeployAndStart(DemoFreePlaySession s)
    {
        s.EngineerLevelOverride = HeatTestEngineerLevel;
        Assert.Null(s.ExecuteAction(P, Drill, DemoFreePlaySession.ActionDeployDrill));
        Run(s, DemoFreePlaySession.DrillTransitionSeconds + 0.5);
        Assert.Null(s.ExecuteAction(P, Drill, DemoFreePlaySession.ActionToggleDrill));
    }

    [Fact]
    public void A_cold_drill_draws_full_charge_and_digs_little_then_warms_to_full_rate()
    {
        var s = Session(pad: true, extraPart: "demo.radpanel");
        Assert.NotNull(s.GetCoreHeatStatus(P, Drill));
        DeployAndStart(s);

        // First second: the core is near the part's temperature, so efficiency is near the curve's floor of 0.1.
        var ore0 = Amount(s, "Ore");
        Run(s, 1.0);
        var firstSecondOre = Amount(s, "Ore") - ore0;
        Assert.True(firstSecondOre > 0, "the drill digs a little while cold");
        var m = StockSpecialist.Multiplier(HeatTestEngineerLevel); // plan 1385: heat scales with m, so these flights carry an engineer
        Assert.True(firstSecondOre < 0.25 * 0.3 * 0.08 * m, $"cold drill dug {firstSecondOre}, expected under a quarter of 0.024 x m /s");

        // Fifteen minutes of running with a radiator: the core is at its goal and held there, the drill near full rate.
        Run(s, 900.0, dt: 0.5);
        var core = s.GetCoreHeatStatus(P, Drill)!.Value;
        Assert.InRange(core.CoreKelvin, 495.0, 535.0);
        Assert.InRange(core.Efficiency, 0.85, 1.0);
        Assert.True(core.HeatKw > 0.0 && core.CoolingKw > 0.0 && core.MaxCoolingKw > 0.0);
        var ore1 = Amount(s, "Ore");
        Run(s, 10.0);
        var rate = (Amount(s, "Ore") - ore1) / 10.0;
        Assert.InRange(rate, 0.85 * 0.3 * 0.08 * m, 0.3 * 0.08 * m + 1e-9); // up to 0.024 x m units/s, docs/25 §2 and the 8 % abundance
    }

    [Fact]
    public void Without_a_radiator_the_drill_runs_hot_and_digs_little()
    {
        var s = Session(pad: true);
        DeployAndStart(s);
        Run(s, 1500.0, dt: 0.5);
        var core = s.GetCoreHeatStatus(P, Drill)!.Value;
        Assert.InRange(core.CoreKelvin, 650.0, 800.0);
        Assert.True(core.Efficiency < 0.5, $"efficiency {core.Efficiency}");
        Assert.Equal(0.0, core.CoolingKw, 9);
        Assert.Equal(0.0, core.MaxCoolingKw, 9);
    }

    [Fact]
    public void A_folding_radiator_cools_only_once_it_is_deployed()
    {
        var s = Session(pad: true, extraPart: "demo.foldrad");
        var radiator = "demo.foldrad_7";
        var status = s.GetCoreRadiatorStatus(P, radiator);
        Assert.NotNull(status);
        Assert.False(status!.Value.Working);
        Assert.Equal(12.5, status.Value.MaxKw, 9);
        DeployAndStart(s);
        Run(s, 600.0, dt: 0.5);
        var core = s.GetCoreHeatStatus(P, Drill)!.Value;
        Assert.Equal(0.0, core.MaxCoolingKw, 9); // folded: it offers nothing
        Assert.True(core.CoreKelvin > 600.0);
        Assert.Contains("not working", PartWindowModel.CoreRadiatorText(s.GetCoreRadiatorStatus(P, radiator)!.Value));
    }

    [Fact]
    public void The_part_window_says_the_core_temperature_goal_and_the_radiators_cooling_in_kilowatts()
    {
        var s = Session(pad: true, extraPart: "demo.radpanel");
        DeployAndStart(s);
        Run(s, 600.0, dt: 0.5);
        var drillText = PartWindowModel.CoreText(s.GetCoreHeatStatus(P, Drill)!.Value);
        Assert.Contains("goal 500 K", drillText);
        Assert.Contains("kW", drillText);
        var radiatorText = PartWindowModel.CoreRadiatorText(s.GetCoreRadiatorStatus(P, "demo.radpanel_7")!.Value);
        Assert.StartsWith("Radiator: cooling ", radiatorText);
        Assert.Contains("of 12.5 kW", radiatorText);
        var cooling = s.GetCoreRadiatorStatus(P, "demo.radpanel_7")!.Value.CoolingKw;
        Assert.True(cooling > 0.0 && cooling <= 12.5, $"cooling {cooling} kW");
    }

    [Fact]
    public void A_warm_core_survives_a_save_and_load()
    {
        var s = Session(pad: true, extraPart: "demo.radpanel");
        DeployAndStart(s);
        Run(s, 300.0, dt: 0.5);
        var warm = s.GetCoreHeatStatus(P, Drill)!.Value.CoreKelvin;
        Assert.True(warm > 400.0, $"core {warm}");

        s.PrepareWorldForSave();
        var text = s.World.ToFlightSaveText();
        Assert.Contains("PERIAPSIS_CORE_ENERGY", text);
        var fresh = Session(pad: true, extraPart: "demo.radpanel");
        Assert.True(fresh.GetCoreHeatStatus(P, Drill)!.Value.CoreKelvin < warm - 100.0); // a new session's core is cold (its part's temperature)
        var loaded = SimWorld.FromFlightSave(text, fresh.World.Bodies);
        while (fresh.World.Vessels.Count > 0)
            fresh.World.RemoveVessel(fresh.World.Vessels.Count - 1);
        foreach (var v in loaded.Vessels)
            fresh.World.AddVessel(v);
        fresh.ApplyLoadedVesselState();
        Assert.Equal(warm, fresh.GetCoreHeatStatus(P, Drill)!.Value.CoreKelvin, 3);
    }

    [Fact]
    public void A_drill_stops_above_its_shutdown_temperature_and_resumes_once_the_core_has_cooled()
    {
        var s = Session(pad: true, extraPart: "demo.radpanel");
        DeployAndStart(s);
        Assert.True(s.SetCoreTemperature(P, Drill, 1100));
        var ore0 = Amount(s, "Ore");
        Run(s, 2.0);
        Assert.Equal(ore0, Amount(s, "Ore"), 12);
        Assert.True(s.GetCoreHeatStatus(P, Drill)!.Value.ShutDown);
        Assert.Contains("shut down", PartWindowModel.CoreText(s.GetCoreHeatStatus(P, Drill)!.Value));

        Run(s, 60.0, dt: 0.5); // the radiator takes 12.5 kW from a 2 kJ/K core: well below 1000 K within a minute
        Assert.False(s.GetCoreHeatStatus(P, Drill)!.Value.ShutDown);
        // The curve reads 0 between about 800 K and its last key at 1000 K, so the core must cool on to the curve's working range first.
        Run(s, 120.0, dt: 0.5);
        Assert.True(Amount(s, "Ore") > ore0);
    }

    [Fact]
    public void A_core_that_has_cooled_to_its_part_leaves_no_state_behind()
    {
        var s = Session(pad: true, extraPart: "demo.radpanel");
        DeployAndStart(s);
        Run(s, 5.0);
        Assert.Null(s.ExecuteAction(P, Drill, DemoFreePlaySession.ActionToggleDrill)); // stop
        Run(s, 600.0, dt: 0.5); // the radiator cools an idle core to its part's temperature
        var core = s.GetCoreHeatStatus(P, Drill)!.Value;
        Assert.True(core.CoreKelvin < 300.0, $"core {core.CoreKelvin} K should be back at its part's temperature");
    }

    // ── Save and load ─────────────────────────────────────────────────────────────

    [Fact]
    public void The_pool_the_lamp_and_the_lines_survive_a_save_and_load()
    {
        var s = Session(pad: false);
        var lamp = IdOf(s, "demo_lamp");
        Assert.Null(s.SetLight(P, lamp, true));
        Run(s, 5.0);
        var pool = s.PrimaryInventory!.PoolElectricCharge;

        s.PrepareWorldForSave();
        var text = s.World.ToFlightSaveText();
        var fresh = Session(pad: false);
        var loaded = SimWorld.FromFlightSave(text, fresh.World.Bodies);
        while (fresh.World.Vessels.Count > 0)
            fresh.World.RemoveVessel(fresh.World.Vessels.Count - 1);
        foreach (var v in loaded.Vessels)
            fresh.World.AddVessel(v);
        fresh.ApplyLoadedVesselState();

        Assert.Equal(pool, fresh.PrimaryInventory!.PoolElectricCharge, 6);
        Assert.True(fresh.IsLightOn(P, lamp));
        var line = Assert.Single(fresh.GetPartPowerLines(P, lamp));
        Assert.Equal(0.5, line.EcPerSecond, 9);
    }

    // ── The electrical step's allocation ──────────────────────────────────────────

    [Fact]
    public void The_electrical_step_allocates_one_copy_of_the_tank_list_and_no_more()
    {
        const int tankCount = 40;
        var tanks = new List<ResourceTank>();
        for (var i = 0; i < tankCount; i++)
            tanks.Add(ResourceTank.Create(ResourceDefinition.ElectricCharge, 500, 1000, stage: i % 4));
        var inv = new ResourceInventory(1000, tanks);
        var parts = new List<CraftAssemblyPart> { new("rtg_1", "rtg", new Pose(Vec3.Zero, Quat.Identity), MassKg: 100.0) };
        var generators = new Dictionary<string, GeneratorEntry> { ["rtg"] = new GeneratorEntry(-3.0, false) }; // a net draw: the pool changes every step
        var snapshot = EcPoolSnapshot.Build(parts, inv, new Dictionary<string, SolarPanelEntry>(), generators,
            new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
        var world = new SimWorld(
            new List<BodyRecord> { new(0, Mu: 1.0, SphereOfInfluenceRadius: 1e9, ParentId: null) { Name = "Sun" } },
            new Dictionary<int, Vec3> { [0] = new Vec3(0, 0, 1e10) });
        var tracking = new PanelTrackingState();

        for (var i = 0; i < 100; i++) // warm up the JIT
            inv = ElectricalSystem.StepPool(snapshot, inv, Vec3.UnitZ, tracking, 0.02, world, Vec3.Zero, 0).Inventory;

        const int steps = 2000;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < steps; i++)
            inv = ElectricalSystem.StepPool(snapshot, inv, Vec3.UnitZ, tracking, 0.02, world, Vec3.Zero, 0).Inventory;
        var perStep = (GC.GetAllocatedBytesForCurrentThread() - start) / (double)steps;

        // One array of the tanks, and the inventory object. The step used to copy twice (a working array, then the inventory's own copy).
        var oneCopy = tankCount * (double)Unsafe.SizeOf<ResourceTank>();
        _out.WriteLine($"StepPool allocates {perStep:0} bytes per step; one copy of {tankCount} tanks is {oneCopy:0}");
        Assert.True(perStep < oneCopy + 128, $"{perStep} bytes per step is more than one copy of the tank list ({oneCopy}) and the inventory object");
    }
}
