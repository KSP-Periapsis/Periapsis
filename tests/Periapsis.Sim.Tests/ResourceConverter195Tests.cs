// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 195 M2: the fuel cells burn LiquidFuel and Oxidizer for ElectricCharge. Every expected number is a literal from the
/// plan's M1 table (the stock configs), not arithmetic on the code's own constants.
/// </summary>
public class ResourceConverter195Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    // Plan 195 M1 table: units per second at full output.
    private const double CellLf = 0.0016875, CellOx = 0.0020625, CellEc = 1.5;
    private const double ArrayLf = 0.02025, ArrayOx = 0.02475, ArrayEc = 18.0;

    private static string FuelCellPart(string name, string lf, string ox, string ec) => $$"""
        PART
        {
            name = {{name}}
            title = Cell
            category = Utility
            mass = 0.05
            MODULE
            {
                name = ModuleResourceConverter
                ConverterName = Fuel Cell
                StartActionName = Start Fuel Cell
                StopActionName = Stop Fuel Cell
                FillAmount = 0.95
                AutoShutdown = false
                GeneratesHeat = false
                UseSpecialistBonus = false
                INPUT_RESOURCE
                {
                    ResourceName = LiquidFuel
                    Ratio = {{lf}}
                    FlowMode = STAGE_PRIORITY_FLOW
                }
                INPUT_RESOURCE
                {
                    ResourceName = Oxidizer
                    Ratio = {{ox}}
                    FlowMode = STAGE_PRIORITY_FLOW
                }
                OUTPUT_RESOURCE
                {
                    ResourceName = ElectricCharge
                    Ratio = {{ec}}
                    DumpExcess = false
                }
            }
        }
        """;

    private const string IsruPart = """
        PART
        {
            name = Isru
            title = Ore processor
            mass = 0.5
            MODULE
            {
                name = ModuleResourceConverter
                GeneratesHeat = true
                FillAmount = 0.95
                INPUT_RESOURCE
                {
                    ResourceName = Ore
                    Ratio = 0.5
                }
                INPUT_RESOURCE
                {
                    ResourceName = ElectricCharge
                    Ratio = 30
                }
                OUTPUT_RESOURCE
                {
                    ResourceName = LiquidFuel
                    Ratio = 0.4
                }
            }
        }
        """;

    private static readonly string PartsText = FuelCellPart("demo.cell", "0.0016875", "0.0020625", "1.5")
        + FuelCellPart("demo.array", "0.02025", "0.02475", "18") + IsruPart + """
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
                name = LiquidFuel
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
            RESOURCE
            {
                name = Oxidizer
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
            RESOURCE
            {
                name = ElectricCharge
                amount = 500
                maxAmount = 1000
                flowMode = ALL_VESSEL
            }
        }
        """;

    private const string ResourcesText = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = Oxidizer
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private static string Craft(string cellModule = "")
    {
        var text = "ship = Cell Test\nversion = periapsis-test\ntype = VAB\n";
        text += "\nPART\n{\npart = demo.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = demo.tank_2\nlink = demo.cell_3\n}\n";
        text += "\nPART\n{\npart = demo.tank_2\npos = 0,1,0\nrot = 0,0,0,1\nlink = demo.probe_1\n}\n";
        text += "\nPART\n{\npart = demo.cell_3\npos = 0.5,0,0\nrot = 0,0,0,1\nlink = demo.probe_1\n" + cellModule + "}\n";
        return text;
    }

    private const string RunningModule = "MODULE\n{\nname = ModuleResourceConverter\nIsActivated = True\nEfficiencyBonus = 1\n}\n";
    private const string StoppedModule = "MODULE\n{\nname = ModuleResourceConverter\nIsActivated = False\nEfficiencyBonus = 1\nlastUpdateTime = 0\n}\n";
    private const string Cell = "demo.cell_3";

    private static DemoFreePlaySession Session(string craftText, bool orbit = false)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(ResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-195-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "cell195.craft");
        File.WriteAllText(craftPath, craftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: orbit ? 200_000 : 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: !orbit,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static void SetPoolFraction(DemoFreePlaySession s, double fraction)
    {
        var inv = s.PrimaryInventory!;
        var tanks = inv.Tanks.Select(t =>
            t.Definition.Name == "ElectricCharge" ? t.WithAmount(t.MaxAmount * fraction) : t).ToList();
        s.World.ReplaceInventory(P, inv.WithTanks(tanks));
    }

    private static double Pool(DemoFreePlaySession s) => s.PrimaryInventory!.PoolElectricCharge;

    private static double Amount(DemoFreePlaySession s, string resource) =>
        s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == resource).Sum(t => t.Amount);

    private static void Run(DemoFreePlaySession s, int steps, double dt = 0.02)
    {
        for (var i = 0; i < steps; i++)
            s.Step(dt);
    }

    // ── The pure step ─────────────────────────────────────────────────────────────

    private static ResourceConverterEntry Entry(string partText, string partName)
    {
        var def = PartCatalogue.FromText(partText).ByName[partName.Replace('.', '_')];
        return Assert.Single(ResourceConverterData.ReadPart(def));
    }

    private static ResourceInventory Inventory(double lf, double ox, double ecAmount, double ecMax)
    {
        var lfDef = ResourceDefinition.Create("LiquidFuel", 5);
        var oxDef = ResourceDefinition.Create("Oxidizer", 5);
        return new ResourceInventory(1000, new[]
        {
            ResourceTank.Create(lfDef, lf, 100),
            ResourceTank.Create(oxDef, ox, 100),
            ResourceTank.Create(ResourceDefinition.ElectricCharge, ecAmount, ecMax),
        });
    }

    private static double AmountOf(ResourceInventory inv, string name) =>
        inv.Tanks.Where(t => t.Definition.Name == name).Sum(t => t.Amount);

    [Theory]
    [InlineData("demo.cell", CellLf, CellOx, CellEc)]
    [InlineData("demo.array", ArrayLf, ArrayOx, ArrayEc)]
    public void One_second_at_full_output_burns_and_makes_the_table_rates(string part, double lf, double ox, double ec)
    {
        var run = new ConverterRun("c", Entry(PartsText, part));
        var result = ResourceConverterSystem.Step(Inventory(100, 100, 0, 1000), new[] { run }, 1.0);

        Assert.Equal(100 - lf, AmountOf(result.Inventory, "LiquidFuel"), 9);
        Assert.Equal(100 - ox, AmountOf(result.Inventory, "Oxidizer"), 9);
        Assert.Equal(ec, result.ElectricChargeMade, 9);
        Assert.Equal(1.0, result.Fractions["c"], 9);
    }

    [Fact]
    public void The_array_is_twelve_cells()
    {
        Assert.Equal(12 * CellLf, ArrayLf, 9);
        Assert.Equal(12 * CellOx, ArrayOx, 9);
        Assert.Equal(12 * CellEc, ArrayEc, 9);
    }

    [Fact]
    public void Output_scales_with_the_time_step()
    {
        var run = new ConverterRun("c", Entry(PartsText, "demo.cell"));
        var result = ResourceConverterSystem.Step(Inventory(100, 100, 0, 1000), new[] { run }, 60.0);
        Assert.Equal(60 * 1.5, result.ElectricChargeMade, 9);
        Assert.Equal(100 - 60 * 0.0016875, AmountOf(result.Inventory, "LiquidFuel"), 9);
    }

    [Fact]
    public void An_empty_input_stops_the_cell_and_a_short_one_scales_everything()
    {
        var run = new ConverterRun("c", Entry(PartsText, "demo.cell"));

        var dry = ResourceConverterSystem.Step(Inventory(0, 100, 0, 1000), new[] { run }, 1.0);
        Assert.Equal(0.0, dry.ElectricChargeMade, 12);
        Assert.Equal(0.0, dry.Fractions["c"], 12);
        Assert.Equal(100.0, AmountOf(dry.Inventory, "Oxidizer"), 12); // the other input is not burned either

        // Half the liquid fuel one step needs: f = 0.5, so half the oxidizer and half the charge, nothing wasted.
        var half = ResourceConverterSystem.Step(Inventory(0.0016875 / 2, 100, 0, 1000), new[] { run }, 1.0);
        Assert.Equal(0.5, half.Fractions["c"], 9);
        Assert.Equal(0.75, half.ElectricChargeMade, 9);
        Assert.Equal(0.0, AmountOf(half.Inventory, "LiquidFuel"), 12);
        Assert.Equal(100 - 0.0020625 / 2, AmountOf(half.Inventory, "Oxidizer"), 9);
    }

    [Fact]
    public void A_battery_stops_filling_at_ninety_five_percent()
    {
        var run = new ConverterRun("c", Entry(PartsText, "demo.cell"));

        // 94 of 100 is 1 EC below 0.95 x 100: f = 1 / 1.5, the pool ends at exactly 95.
        var near = ResourceConverterSystem.Step(Inventory(100, 100, 94, 100), new[] { run }, 1.0);
        Assert.Equal(1.0 / 1.5, near.Fractions["c"], 9);
        Assert.Equal(1.0, near.ElectricChargeMade, 9);
        Assert.Equal(100 - 0.0016875 / 1.5, AmountOf(near.Inventory, "LiquidFuel"), 9);

        // At and above 95 % it burns nothing.
        foreach (var held in new[] { 95.0, 99.0, 100.0 })
        {
            var full = ResourceConverterSystem.Step(Inventory(100, 100, held, 100), new[] { run }, 1.0);
            Assert.Equal(0.0, full.ElectricChargeMade, 12);
            Assert.Equal(100.0, AmountOf(full.Inventory, "LiquidFuel"), 12);
        }
    }

    [Fact]
    public void A_craft_with_no_battery_burns_nothing()
    {
        var run = new ConverterRun("c", Entry(PartsText, "demo.cell"));
        var result = ResourceConverterSystem.Step(Inventory(100, 100, 0, 0), new[] { run }, 1.0);
        Assert.Equal(0.0, result.ElectricChargeMade, 12);
        Assert.Equal(100.0, AmountOf(result.Inventory, "LiquidFuel"), 12);
    }

    [Fact]
    public void Two_cells_share_the_room_in_order()
    {
        var run1 = new ConverterRun("a", Entry(PartsText, "demo.cell"));
        var run2 = new ConverterRun("b", Entry(PartsText, "demo.cell"));
        // 1 EC of room: the first takes it all, the second finds none.
        var result = ResourceConverterSystem.Step(Inventory(100, 100, 94, 100), new[] { run1, run2 }, 1.0);
        Assert.Equal(1.0, result.ElectricChargeMade, 9);
        Assert.Equal(1.0 / 1.5, result.Fractions["a"], 9);
        Assert.Equal(0.0, result.Fractions["b"], 9);
    }

    [Fact]
    public void A_no_flow_input_cannot_be_reached()
    {
        var noFlow = new ResourceConverterEntry(
            new[] { new ConverterFlow("LiquidFuel", 1, "NO_FLOW", false) },
            new[] { new ConverterFlow("ElectricCharge", 1, null, false) }, 0.95);
        var result = ResourceConverterSystem.Step(Inventory(100, 100, 0, 1000), new[] { new ConverterRun("c", noFlow) }, 1.0);
        Assert.Equal(0.0, result.ElectricChargeMade, 12);
    }

    // ── The data layer ────────────────────────────────────────────────────────────

    [Fact]
    public void Scope_is_the_heatless_electric_output_converters_only()
    {
        var byName = ResourceConverterData.BuildByPartName(PartCatalogue.FromText(PartsText).Parts);
        Assert.True(byName.ContainsKey("demo_cell"));
        Assert.True(byName.ContainsKey("demo_array"));
        Assert.False(byName.ContainsKey("Isru")); // heat, ore and an electric-charge input
        Assert.False(byName.ContainsKey("demo_tank"));

        var cell = byName["demo_cell"].Single();
        Assert.Equal(0.95, cell.FillAmount, 9);
        Assert.Equal(new[] { "LiquidFuel", "Oxidizer" }, cell.Inputs.Select(i => i.ResourceName).ToArray());
        Assert.Equal(new[] { CellLf, CellOx }, cell.Inputs.Select(i => i.Ratio).ToArray());
        Assert.All(cell.Inputs, i => Assert.Equal("STAGE_PRIORITY_FLOW", i.FlowModeToken));
        Assert.Equal(CellEc, Assert.Single(cell.Outputs).Ratio, 9);
        Assert.False(cell.Outputs[0].DumpExcess);
    }

    // ── In the session ────────────────────────────────────────────────────────────

    [Fact]
    public void A_cell_that_is_off_makes_and_burns_nothing_and_stock_craft_start_off()
    {
        var s = Session(Craft(StoppedModule));
        Assert.False(s.IsConverterOn(P, Cell));
        var lf = Amount(s, "LiquidFuel");
        var pool = Pool(s);
        Run(s, 50);
        Assert.Equal(lf, Amount(s, "LiquidFuel"), 12);
        Assert.Equal(pool, Pool(s), 9);
        Assert.Equal(0.0, s.LastEcGenerationRate, 9);
    }

    [Fact]
    public void The_start_action_runs_the_cell_at_the_table_rates()
    {
        var s = Session(Craft(StoppedModule));
        Run(s, 2);
        var start = s.GetAvailableActions(P, Cell).Single(a => a.ActionId == DemoFreePlaySession.ActionToggleConverter);
        Assert.Equal("Start", start.Label);
        Assert.Null(s.ExecuteAction(P, Cell, DemoFreePlaySession.ActionToggleConverter));
        Assert.True(s.IsConverterOn(P, Cell));
        Assert.Equal("Stop", s.GetAvailableActions(P, Cell).Single(a => a.ActionId == DemoFreePlaySession.ActionToggleConverter).Label);

        var lf = Amount(s, "LiquidFuel");
        var ox = Amount(s, "Oxidizer");
        var pool = Pool(s);
        Run(s, 50, 0.02); // one second
        Assert.Equal(lf - CellLf, Amount(s, "LiquidFuel"), 6);
        Assert.Equal(ox - CellOx, Amount(s, "Oxidizer"), 6);
        Assert.Equal(pool + CellEc, Pool(s), 4);
        Assert.Equal(CellEc, s.LastEcGenerationRate, 6);

        var status = s.GetConverterStatus(P, Cell)!.Value;
        Assert.True(status.On);
        Assert.Equal(1.0, status.Fraction, 6);
        Assert.Equal(CellEc, status.EcPerSecond, 6);

        Assert.Null(s.ExecuteAction(P, Cell, DemoFreePlaySession.ActionToggleConverter));
        Assert.False(s.IsConverterOn(P, Cell));
        Assert.False(s.GetConverterStatus(P, Cell)!.Value.On);
        Assert.Equal("not a converter", s.SetConverter(P, "demo.tank_2", true));
    }

    [Fact]
    public void A_craft_saved_with_IsActivated_true_launches_running()
    {
        var s = Session(Craft(RunningModule));
        Assert.True(s.IsConverterOn(P, Cell));
        Run(s, 50);
        Assert.Equal(CellEc, s.LastEcGenerationRate, 6);
    }

    [Fact]
    public void A_battery_at_ninety_five_percent_burns_nothing_in_the_session()
    {
        var s = Session(Craft(RunningModule));
        SetPoolFraction(s, 0.95);
        var lf = Amount(s, "LiquidFuel");
        Run(s, 50);
        Assert.Equal(lf, Amount(s, "LiquidFuel"), 12);
        Assert.Equal(0.0, s.GetConverterStatus(P, Cell)!.Value.Fraction, 9);
    }

    [Fact]
    public void An_empty_tank_stops_the_cell_in_the_session()
    {
        var s = Session(Craft(RunningModule));
        var inv = s.PrimaryInventory!;
        s.World.ReplaceInventory(P, inv.WithTanks(inv.Tanks.Select(t =>
            t.Definition.Name == "Oxidizer" ? t.WithAmount(0) : t).ToList()));
        var pool = Pool(s);
        Run(s, 50);
        Assert.Equal(pool, Pool(s), 9);
        Assert.Equal(0.0, s.GetConverterStatus(P, Cell)!.Value.Fraction, 9);
    }

    [Fact]
    public void On_rails_the_cell_keeps_running()
    {
        var s = Session(Craft(RunningModule), orbit: true);
        SetPoolFraction(s, 0.0);
        var lf = Amount(s, "LiquidFuel");
        Run(s, 50, 0.02);
        Assert.True(Pool(s) > 0.5, "the cell charged the battery on the rails path");
        Assert.Equal(lf - Pool(s) / CellEc * CellLf, Amount(s, "LiquidFuel"), 5);
    }

    [Fact]
    public void Catch_up_burns_over_the_elapsed_time()
    {
        var s = Session(Craft(RunningModule), orbit: true);
        SetPoolFraction(s, 0.0);
        var lf = Amount(s, "LiquidFuel");
        var ox = Amount(s, "Oxidizer");
        s.Step(0.02);
        SetPoolFraction(s, 0.0);
        s.World.SetLastEcAdvanceUt(P, s.World.UniversalTime - 100.0);
        s.OnVesselSwitched();

        // 100 s at 1.5 EC/s is 150 EC, well inside 95 % of the 1000 EC battery.
        Assert.Equal(100 * CellEc, Pool(s), 3);
        Assert.Equal(lf - 100 * CellLf, Amount(s, "LiquidFuel"), 3);
        Assert.Equal(ox - 100 * CellOx, Amount(s, "Oxidizer"), 3);
    }

    [Fact]
    public void On_off_survives_a_flight_save()
    {
        var s = Session(Craft(StoppedModule));
        Assert.Null(s.SetConverter(P, Cell, true));
        var loaded = SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies);
        Assert.True(loaded.Vessels[0].ConverterStates![Cell]);

        s.World.SetConverterStates(P, null);
        Assert.Null(SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies).Vessels[0].ConverterStates);
    }

    // ── The craft writer ──────────────────────────────────────────────────────────

    [Fact]
    public void The_craft_writer_writes_IsActivated_and_the_loader_reads_it_back()
    {
        var cat = PartCatalogue.FromText(PartsText);
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("demo.cell", massTonnes: 0.05);
        draft.SetLaunchSettings(id, new PartLaunchSettings().WithConverterOn(true));

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, cat, "Cell");
        var module = Assert.Single(doc.Parts[0].ChildNodes,
            n => n.GetValues("name").FirstOrDefault() == "ModuleResourceConverter");
        Assert.Equal("True", module.GetValues("IsActivated")[0]);
        Assert.True(CraftDeployStates.ReadConverterStates(doc)[doc.Parts[0].PartValue]);

        // Off is the default and writes no module.
        var offDraft = new EditorAssemblyDraft();
        offDraft.PlaceRoot("demo.cell", massTonnes: 0.05);
        var offDoc = EditorAssemblyDraftCraftWriter.Write(offDraft, cat, "Cell");
        Assert.DoesNotContain(offDoc.Parts[0].ChildNodes, n => n.GetValues("name").FirstOrDefault() == "ModuleResourceConverter");
    }

    [Fact]
    public void A_stock_style_stopped_block_reads_as_off()
    {
        var doc = CraftDocument.Parse(Craft(StoppedModule));
        Assert.Empty(CraftDeployStates.ReadConverterStates(doc));
        Assert.Single(CraftDeployStates.ReadConverterStates(CraftDocument.Parse(Craft(RunningModule))));
    }
}
