// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>What one asteroid-drill step did (plan 697).</summary>
/// <param name="Inventory">The vessel's inventory after the step: the ore stored in its ore tanks, the rock's mass out of the dry mass.</param>
/// <param name="RockMassTonnes">The rock's mass after the step.</param>
/// <param name="Fraction">The drill's output fraction for the step (0..1): what stopped it, when below 1, is in <see cref="Stop"/>.</param>
/// <param name="OreUnits">The ore made this step, in units.</param>
/// <param name="ChargeUnits">The electric charge taken this step, in units.</param>
/// <param name="Stop">Why the drill made less than it could: the rock is down to its non-ore mass, the ore tanks are full, there is no charge; null when it ran at full.</param>
public readonly record struct AsteroidDrillResult(ResourceInventory Inventory, double RockMassTonnes, double Fraction, double OreUnits, double ChargeUnits, string? Stop);

/// <summary>
/// Plan 1385 (supersedes the separate system of plan 697): digging ore out of a held asteroid is the same drill as the planetary one. This class is only the
/// <b>source adapter</b>: it turns a drill module and a held rock into a <see cref="HarvesterRun"/> (B = the module's <c>Efficiency</c>, c = the rock's ore share, the charge
/// flat, the ore the rock still holds as the source) that <see cref="ResourceConverterSystem"/> steps with the same rate (B x c x T x m), room and charge rules as a surface
/// drill, and then books the result against the rock: its mass falls toward <c>massThreshold</c> by the ore's mass [P]. Pure: the caller commits the new mass to the part.
/// </summary>
public static class AsteroidDrillSystem
{
    /// <summary>The resource the rocks hold (<c>ModuleAsteroidResource.resourceName</c>).</summary>
    public const string OreName = "Ore";

    /// <summary>Why a drill made nothing: the rock has no ore above its non-ore mass.</summary>
    public const string RockExhausted = "rock is down to its non-ore mass";

    /// <summary>Why a drill made less than it could: no room for more ore.</summary>
    public const string TanksFull = "ore tanks are full";

    /// <summary>Why a drill made less than it could: no electric charge.</summary>
    public const string NoCharge = "no electric charge";

    /// <summary>Why a drill made nothing: the vessel has no ore tank (the density of the ore, and so what the rock loses, is unknown).</summary>
    public const string NoOreTank = "no ore tank";

    /// <summary>The ore density in kg per unit of the vessel's ore tanks, or 0 when it has none.</summary>
    public static double OreDensityKgPerUnit(ResourceInventory inventory)
    {
        foreach (var tank in inventory.Tanks)
            if (string.Equals(tank.Definition.Name, OreName, StringComparison.Ordinal))
                return tank.Definition.DensityKgPerUnit;
        return 0.0;
    }

    /// <summary>
    /// The run of <paramref name="drill"/> on <paramref name="rock"/>: the module as a harvester entry (B and the flat charge from its config) with the rock as source.
    /// Null when the vessel has no ore tank (<see cref="NoOreTank"/>).
    /// </summary>
    public static HarvesterRun? ToRun(
        string partInstanceId, string rockId, ResourceInventory inventory, HeldRock rock, AsteroidDrillEntry drill, double thermal, double engineer)
    {
        var density = OreDensityKgPerUnit(inventory);
        if (density <= 0)
            return null;
        var inputs = drill.PowerConsumption > 0
            ? new[] { new ConverterFlow(ResourceDefinition.ElectricCharge.Name, drill.PowerConsumption, null, false) }
            : Array.Empty<ConverterFlow>();
        var entry = new ResourceHarvesterEntry(0, OreName, 0, drill.Efficiency, 0.0, inputs, true, drill.ThermalEfficiency);
        var oreUnits = System.Math.Max(0.0, rock.OreTonnes * 1000.0 / density);
        return new HarvesterRun(partInstanceId, entry, rock.DisplayAbundance, thermal, engineer,
            ConverterKey.AsteroidDrill(partInstanceId), true, new HarvestSource(rockId, oreUnits));
    }

    /// <summary>The text of what limited a drill (null for none).</summary>
    public static string? StopText(HarvestLimit limit) => limit switch
    {
        HarvestLimit.Source => RockExhausted,
        HarvestLimit.Room => TanksFull,
        HarvestLimit.Charge => NoCharge,
        _ => null,
    };

    /// <summary>Books the ore a step dug against the rock: its mass falls by the ore's mass (not below the threshold) and the vessel's dry mass with it.</summary>
    public static (ResourceInventory Inventory, double RockMassTonnes) TakeFromRock(ResourceInventory inventory, HeldRock rock, double oreUnits)
    {
        var takenTonnes = oreUnits * OreDensityKgPerUnit(inventory) / 1000.0;
        var mass = System.Math.Max(rock.MassThresholdTonnes, rock.CurrentMassTonnes - takenTonnes);
        return (inventory.WithDryMassKg(System.Math.Max(0.0, inventory.DryMassKg - (rock.CurrentMassTonnes - mass) * 1000.0)), mass);
    }

    /// <summary>
    /// One step of <paramref name="drill"/> on <paramref name="rock"/> over <paramref name="deltaTime"/> seconds with the electric charge the inventory holds, through the shared
    /// harvester step. <paramref name="thermal"/> is T and <paramref name="engineer"/> is m (1 each when the caller does not model them).
    /// </summary>
    public static AsteroidDrillResult Step(
        ResourceInventory inventory, HeldRock rock, AsteroidDrillEntry drill, double deltaTime, double thermal = 1.0, double engineer = 1.0)
    {
        if (deltaTime <= 0)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, null);
        if (ToRun("drill", "rock", inventory, rock, drill, thermal, engineer) is not { } run)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, NoOreTank);

        var result = ResourceConverterSystem.Step(inventory, Array.Empty<ConverterRun>(), deltaTime, new[] { run });
        var outcome = result.Harvests is { } h && h.TryGetValue(run.Key!, out var o) ? o : default;
        var fraction = result.ModuleFractions is { } mf && mf.TryGetValue(run.Key!, out var f) ? f : 0.0;
        var (inv, mass) = TakeFromRock(result.Inventory, rock, outcome.Units);
        return new AsteroidDrillResult(inv, mass, fraction, outcome.Units, result.ElectricChargeUsed, StopText(outcome.Limit));
    }
}
