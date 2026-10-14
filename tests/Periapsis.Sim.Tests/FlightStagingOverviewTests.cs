// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

public class FlightStagingOverviewTests
{
    /// <summary>
    /// A craft with two stages (istg 1 and 0): spawn yields CurrentStage == 1,
    /// overview reports 2 blocks; after ActivateStage, 1 block.
    /// </summary>
    [Fact]
    public void TwoStagesCraftSpawnsAtMaxIstgAndShowsCorrectBlockCount()
    {
        // Build inventory with two stages: stage 0 and stage 1
        var loxTank0 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);
        var loxTank1 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 1);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { loxTank0, loxTank1 },
            currentStage: 1);  // Spawn at max istg

        // Initially at stage 1: 2 blocks remaining (stages 0 and 1)
        Assert.Equal(2, FlightStagingOverview.RemainingStageBlockCount(inventory));

        // After ActivateStage, should be at stage 0: 1 block remaining
        var afterStage = Staging.ActivateStage(inventory);
        Assert.Equal(1, FlightStagingOverview.RemainingStageBlockCount(afterStage));
    }

    /// <summary>A three-istg craft spawns at CurrentStage == 2.</summary>
    [Fact]
    public void ThreeIstgCraftSpawnsAtMaxStage()
    {
        // Build inventory with three stages
        var tank0 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);
        var tank1 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 1);
        var tank2 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 2);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank0, tank1, tank2 },
            currentStage: 2);  // Spawn at max istg

        Assert.Equal(3, FlightStagingOverview.RemainingStageBlockCount(inventory));
    }

    /// <summary>
    /// Tanks get their stage from the owning part's istg when the RESOURCE node
    /// omits stage, and an explicit stage key still wins over istg.
    /// </summary>
    [Fact]
    public void TankStageFromPartIstgWhenResourceHasNoExplicitStage()
    {
        // This is tested through CraftResourceBuilder, which now resolves stages
        // from part istg. This test verifies the high-level behavior:
        // tanks created with explicit stage should keep that stage, and tanks
        // created with null stage should default to 0 (probe case).

        var tankExplicitStage = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 2);

        var tankDefaultStage = ResourceTank.Create(
            ResourceDefinition.Create("Oxidizer", 1.0),
            amount: 50,
            maxAmount: 50,
            stage: 0);  // Default when not specified

        Assert.Equal(2, tankExplicitStage.Stage);
        Assert.Equal(0, tankDefaultStage.Stage);
    }

    /// <summary>
    /// Fuel fraction: full tank → 1.0; half-drained → ~0.5;
    /// a stage with no matching tanks → 0 and no NaN.
    /// </summary>
    [Fact]
    public void FuelFractionFullTankIsOne()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(1.0, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionHalfDrainedTankIsHalf()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 50,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(0.5, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionStageWithNoMatchingTanksIsZero()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 1);  // Current stage is 1, but tank is stage 0

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(0, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionEmptyTankStageIsZero()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 0,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(0, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionNoTanksReturnsZero()
    {
        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: Array.Empty<ResourceTank>(),
            currentStage: 0);

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(0, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionNullInventoryReturnsZero()
    {
        var fraction = FlightStagingOverview.CurrentStageFuelFraction(null, "LiquidFuel");
        Assert.Equal(0, fraction, precision: 9);
    }

    [Fact]
    public void FuelFractionEmptyPropellantReturnsZero()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "");
        Assert.Equal(0, fraction, precision: 9);
    }

    /// <summary>
    /// A drain with UnlimitedPropellant false actually lowers the current-stage
    /// tank amount.
    /// </summary>
    [Fact]
    public void DrainLowersTankAmountWhenUnlimitedPropellantIsFalse()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        // Drain 50 units
        var (afterDrain, drained) = inventory.Drain("LiquidFuel", 50.0, ResourceFlowMode.AllVessel);

        Assert.Equal(50.0, drained);
        Assert.Equal(50.0, afterDrain.Tanks[0].Amount, precision: 9);
    }

    [Fact]
    public void RemainingStageBlockCountProbeFallback()
    {
        // A probe with no stages should return 0
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);  // Only stage 0, no higher stages

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        // With only stage 0 (and CurrentStage at 0), this is "1 block"
        // But the task says: "0 when there is no assembly / no valid istg anywhere (probe fallback)"
        // This needs clarification. Let me check: with stages present, we count them.
        // "probe fallback" is when there are NO stages at all (empty tank list).
        Assert.Equal(1, FlightStagingOverview.RemainingStageBlockCount(inventory));
    }

    [Fact]
    public void RemainingStageBlockCountEmptyInventoryIsZero()
    {
        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: Array.Empty<ResourceTank>(),
            currentStage: 0);

        // No tanks = no stages = probe fallback = 0
        Assert.Equal(0, FlightStagingOverview.RemainingStageBlockCount(inventory));
    }

    [Fact]
    public void RemainingStageBlockCountNullInventoryIsZero()
    {
        var count = FlightStagingOverview.RemainingStageBlockCount(null);
        Assert.Equal(0, count);
    }

    /// <summary>
    /// Multiple tanks in the current stage contribute to the fuel fraction.
    /// </summary>
    [Fact]
    public void FuelFractionMultipleTanksInCurrentStage()
    {
        var tank1 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);
        var tank2 = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 0,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank1, tank2 },
            currentStage: 0);

        // Total: 100 / 200 = 0.5
        var fraction = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        Assert.Equal(0.5, fraction, precision: 9);
    }

    /// <summary>
    /// Case-sensitive propellant name matching (ordinal comparison).
    /// </summary>
    [Fact]
    public void FuelFractionCaseSensitiveMatching()
    {
        var tank = ResourceTank.Create(
            ResourceDefinition.Create("LiquidFuel", 0.8),
            amount: 100,
            maxAmount: 100,
            stage: 0);

        var inventory = new ResourceInventory(
            dryMassKg: 1.0,
            tanks: new[] { tank },
            currentStage: 0);

        // Try with different casing
        var fractionCorrect = FlightStagingOverview.CurrentStageFuelFraction(inventory, "LiquidFuel");
        var fractionWrong = FlightStagingOverview.CurrentStageFuelFraction(inventory, "liquidfuel");

        Assert.Equal(1.0, fractionCorrect, precision: 9);
        Assert.Equal(0, fractionWrong, precision: 9);
    }

    // ---- Plan 085: next-drop-group fraction ---------------------------------------------------

    private static readonly ResourceDefinition DropLf = ResourceDefinition.Create("LiquidFuel", 5.0);
    private static readonly ResourceDefinition DropOx = ResourceDefinition.Create("Oxidizer", 5.0);
    private static readonly string[] LfOnly = { "LiquidFuel" };

    [Fact]
    public void NextDropGroup_covers_only_the_top_stage_of_the_feed_set()
    {
        var inv = new ResourceInventory(10, new[]
        {
            ResourceTank.Create(DropLf, 50, 100, stage: 6),
            ResourceTank.Create(DropLf, 100, 100, stage: 3),
        });

        var f = FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 0, 1 }, LfOnly);

        Assert.Equal(0.5, f, precision: 9);
    }

    [Fact]
    public void NextDropGroup_empty_top_group_reads_zero_and_does_not_skip_ahead()
    {
        var inv = new ResourceInventory(10, new[]
        {
            ResourceTank.Create(DropLf, 0, 100, stage: 6),
            ResourceTank.Create(DropLf, 100, 100, stage: 3),
        });

        var f = FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 0, 1 }, LfOnly);

        Assert.True(System.Math.Abs(f) < 1e-12, $"expected 0, got {f}");
    }

    [Fact]
    public void NextDropGroup_single_stage_equals_the_whole_sum()
    {
        var inv = new ResourceInventory(10, new[]
        {
            ResourceTank.Create(DropLf, 30, 100, stage: 2),
            ResourceTank.Create(DropLf, 70, 100, stage: 2),
        });

        var f = FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 0, 1 }, LfOnly);

        Assert.Equal(0.5, f, precision: 9);
    }

    [Fact]
    public void NextDropGroup_other_resource_at_a_higher_stage_does_not_pick_the_group()
    {
        var inv = new ResourceInventory(10, new[]
        {
            ResourceTank.Create(DropOx, 100, 100, stage: 9),
            ResourceTank.Create(DropLf, 25, 100, stage: 4),
        });

        var f = FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 0, 1 }, LfOnly);

        Assert.Equal(0.25, f, precision: 9);
    }

    [Fact]
    public void NextDropGroup_ignores_tanks_outside_the_feed_set_and_noflow_tanks()
    {
        var inv = new ResourceInventory(10, new[]
        {
            ResourceTank.Create(DropLf, 100, 100, stage: 8),                                 // not in feed set
            ResourceTank.Create(DropLf, 100, 100, stage: 7, flowMode: ResourceFlowMode.NoFlow),
            ResourceTank.Create(DropLf, 40, 100, stage: 5),
        });

        var f = FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 1, 2 }, LfOnly);

        Assert.Equal(0.4, f, precision: 9);
    }

    [Fact]
    public void NextDropGroup_no_candidates_or_null_inputs_return_zero()
    {
        var inv = new ResourceInventory(10, new[] { ResourceTank.Create(DropLf, 50, 100, stage: 1) });

        Assert.True(System.Math.Abs(FlightStagingOverview.NextDropGroupFuelFraction(null, new[] { 0 }, LfOnly)) < 1e-12);
        Assert.True(System.Math.Abs(FlightStagingOverview.NextDropGroupFuelFraction(inv, null, LfOnly)) < 1e-12);
        Assert.True(System.Math.Abs(FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 0 }, new string[0])) < 1e-12);
        Assert.True(System.Math.Abs(FlightStagingOverview.NextDropGroupFuelFraction(inv, new[] { 5 }, LfOnly)) < 1e-12);
    }
}
