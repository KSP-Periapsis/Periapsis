// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

public class ResourceSummaryTests
{
    private static readonly ResourceDefinition LiquidFuelDef =
        ResourceDefinition.Create("LiquidFuel", densityKgPerUnit: 5.0);

    private static readonly ResourceDefinition OxidizerDef =
        ResourceDefinition.Create("Oxidizer", densityKgPerUnit: 5.0);

    private static readonly ResourceDefinition EcDef = ResourceDefinition.ElectricCharge;

    [Fact]
    public void Build_with_null_inventory_returns_empty_summary()
    {
        var summary = ResourceSummary.Build(null, new EcState(0, 0), 0, 0);
        Assert.Empty(summary.Rows);
        Assert.True(summary.EcSteady);
    }

    [Fact]
    public void Whole_vessel_totals_sum_all_tanks()
    {
        var tanks = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 50, MaxAmount: 100, Stage: 0),
            new ResourceTank(LiquidFuelDef, Amount: 30, MaxAmount: 80, Stage: 1),
        };
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: tanks);
        var summary = ResourceSummary.Build(inv, new EcState(0, 0), 0, 0);

        var row = summary.Rows.Single(r => r.Name == "LiquidFuel");
        Assert.Equal(80.0, row.WholeAmount);
        Assert.Equal(180.0, row.WholeCapacity);
        Assert.Equal(80.0 * 5.0, row.WholeMassKg);
    }

    [Fact]
    public void This_stage_uses_highest_remaining_tank_stage()
    {
        var tanks = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 50, MaxAmount: 100, Stage: 0),
            new ResourceTank(LiquidFuelDef, Amount: 30, MaxAmount: 80, Stage: 2),
            new ResourceTank(LiquidFuelDef, Amount: 10, MaxAmount: 40, Stage: 1),
        };
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: tanks);
        var summary = ResourceSummary.Build(inv, new EcState(0, 0), 0, 0);

        var row = summary.Rows.Single(r => r.Name == "LiquidFuel");
        // Highest stage is 2 — only the stage-2 tank counts.
        Assert.Equal(30.0, row.StageAmount);
        Assert.Equal(80.0, row.StageCapacity);
    }

    [Fact]
    public void Zero_capacity_resource_is_skipped()
    {
        var tanks = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 0, MaxAmount: 0, Stage: 0),
        };
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: tanks);
        var summary = ResourceSummary.Build(inv, new EcState(0, 0), 0, 0);

        Assert.DoesNotContain(summary.Rows, r => r.Name == "LiquidFuel");
    }

    [Fact]
    public void EC_net_rate_and_time_to_empty()
    {
        var ecTank = new ResourceTank(EcDef, Amount: 500, MaxAmount: 1000, Stage: 0);
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: new[] { ecTank });
        // Generation 2/s, draw 5/s → net −3/s → time to empty = 500/3 ≈ 166.67s
        var summary = ResourceSummary.Build(inv, new EcState(500, 1000), ecGenerationRate: 2.0, ecDrawRate: 5.0);

        Assert.Equal(-3.0, summary.EcNetRate, precision: 9);
        Assert.NotNull(summary.EcTimeToEmpty);
        Assert.Equal(500.0 / 3.0, summary.EcTimeToEmpty!.Value, precision: 6);
        Assert.Null(summary.EcTimeToFull);
        Assert.False(summary.EcSteady);
    }

    [Fact]
    public void EC_time_to_full_when_charging()
    {
        var ecTank = new ResourceTank(EcDef, Amount: 200, MaxAmount: 1000, Stage: 0);
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: new[] { ecTank });
        // Generation 10/s, draw 2/s → net +8/s → time to full = (1000−200)/8 = 100s
        var summary = ResourceSummary.Build(inv, new EcState(200, 1000), ecGenerationRate: 10.0, ecDrawRate: 2.0);

        Assert.Equal(8.0, summary.EcNetRate, precision: 9);
        Assert.Null(summary.EcTimeToEmpty);
        Assert.NotNull(summary.EcTimeToFull);
        Assert.Equal(100.0, summary.EcTimeToFull!.Value, precision: 6);
    }

    [Fact]
    public void EC_steady_when_net_rate_is_zero()
    {
        var ecTank = new ResourceTank(EcDef, Amount: 500, MaxAmount: 1000, Stage: 0);
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: new[] { ecTank });
        var summary = ResourceSummary.Build(inv, new EcState(500, 1000), ecGenerationRate: 5.0, ecDrawRate: 5.0);

        Assert.True(summary.EcSteady);
        Assert.Null(summary.EcTimeToEmpty);
        Assert.Null(summary.EcTimeToFull);
    }

    [Fact]
    public void Low_flags_at_thresholds()
    {
        // 15% → amber but not red
        var tanks15 = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 15, MaxAmount: 100, Stage: 0),
        };
        var inv15 = new ResourceInventory(dryMassKg: 10.0, tanks: tanks15);
        var row15 = ResourceSummary.Build(inv15, new EcState(0, 0), 0, 0)
            .Rows.Single(r => r.Name == "LiquidFuel");
        Assert.True(row15.IsAmber);
        Assert.False(row15.IsRed);

        // 3% → both amber and red
        var tanks3 = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 3, MaxAmount: 100, Stage: 0),
        };
        var inv3 = new ResourceInventory(dryMassKg: 10.0, tanks: tanks3);
        var row3 = ResourceSummary.Build(inv3, new EcState(0, 0), 0, 0)
            .Rows.Single(r => r.Name == "LiquidFuel");
        Assert.True(row3.IsAmber);
        Assert.True(row3.IsRed);

        // 50% → neither
        var tanks50 = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 50, MaxAmount: 100, Stage: 0),
        };
        var inv50 = new ResourceInventory(dryMassKg: 10.0, tanks: tanks50);
        var row50 = ResourceSummary.Build(inv50, new EcState(0, 0), 0, 0)
            .Rows.Single(r => r.Name == "LiquidFuel");
        Assert.False(row50.IsAmber);
        Assert.False(row50.IsRed);
    }

    [Fact]
    public void Low_EC_flags_the_row_and_the_badge()
    {
        var ecTank = new ResourceTank(EcDef, Amount: 10, MaxAmount: 1000, Stage: 0);
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: new[] { ecTank });
        var summary = ResourceSummary.Build(inv, new EcState(10, 1000), 0, 0);
        var row = summary.Rows.Single(r => r.Name == "ElectricCharge");
        Assert.True(row.IsElectricCharge);
        Assert.True(row.IsRed);
        Assert.Equal(LowLevel.Red, summary.BadgeLevel);
    }

    [Fact]
    public void Badge_follows_this_stage_propellant_not_the_whole_vessel()
    {
        // Upper stage (0) full, the stage about to drop (2) nearly dry: whole vessel is fine,
        // this stage is amber.
        var tanks = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 1000, MaxAmount: 1000, Stage: 0),
            new ResourceTank(LiquidFuelDef, Amount: 15, MaxAmount: 100, Stage: 2),
        };
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: tanks);
        var summary = ResourceSummary.Build(inv, new EcState(0, 0), 0, 0);
        var row = summary.Rows.Single(r => r.Name == "LiquidFuel");
        Assert.Equal(2, summary.ThisStage);
        Assert.Equal(LowLevel.Ok, row.WholeLevel);
        Assert.Equal(LowLevel.Amber, row.StageLevel);
        Assert.Equal(LowLevel.Amber, summary.BadgeLevel);
    }

    [Fact]
    public void Stage_moves_after_staging()
    {
        // Before staging: highest stage = 2, stage-2 tank has 30 units
        var tanksBefore = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 50, MaxAmount: 100, Stage: 0),
            new ResourceTank(LiquidFuelDef, Amount: 30, MaxAmount: 80, Stage: 2),
        };
        var invBefore = new ResourceInventory(dryMassKg: 10.0, tanks: tanksBefore, currentStage: 2);
        var summaryBefore = ResourceSummary.Build(invBefore, new EcState(0, 0), 0, 0);
        Assert.Equal(30.0, summaryBefore.Rows.Single(r => r.Name == "LiquidFuel").StageAmount);

        // After staging: stage-2 tank dropped, highest stage = 0
        var tanksAfter = new[]
        {
            new ResourceTank(LiquidFuelDef, Amount: 50, MaxAmount: 100, Stage: 0),
        };
        var invAfter = new ResourceInventory(dryMassKg: 5.0, tanks: tanksAfter, currentStage: 1);
        var summaryAfter = ResourceSummary.Build(invAfter, new EcState(0, 0), 0, 0);
        Assert.Equal(50.0, summaryAfter.Rows.Single(r => r.Name == "LiquidFuel").StageAmount);
    }
}
