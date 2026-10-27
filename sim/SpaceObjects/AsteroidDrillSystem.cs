// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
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
/// Plan 697 (docs/41 §3.3 and §6.2): digging ore out of a held asteroid. The drill makes <c>Efficiency x</c> <see cref="SpaceObjectRules.DrillUnitsPerSecondPerEfficiency"/>
/// <c>x</c> the rock's ore share units of ore a second [H], takes <c>PowerConsumption</c> units of charge a second at full output [H], stores the ore in the vessel's ore tanks,
/// and the rock loses the ore's mass: the mass falls from <c>currentMass</c> toward <c>massThreshold</c> and the drill stops there [P]. Pure: the caller commits the new mass to the part.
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

    /// <summary>
    /// One step of <paramref name="drill"/> on <paramref name="rock"/> over <paramref name="deltaTime"/> seconds. <paramref name="pool"/> is the electric charge the drill may take
    /// (the caller shares one pool between every module that draws; the step returns what it took).
    /// </summary>
    public static AsteroidDrillResult Step(ResourceInventory inventory, HeldRock rock, AsteroidDrillEntry drill, double deltaTime, double pool)
    {
        if (deltaTime <= 0)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, null);

        var oreTank = -1;
        var room = 0.0;
        for (var i = 0; i < inventory.Tanks.Count; i++)
        {
            var tank = inventory.Tanks[i];
            if (!string.Equals(tank.Definition.Name, OreName, StringComparison.Ordinal))
                continue;
            if (oreTank < 0)
                oreTank = i;
            room += System.Math.Max(0.0, tank.MaxAmount - tank.Amount);
        }
        if (oreTank < 0 || inventory.Tanks[oreTank].Definition.DensityKgPerUnit <= 0)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, NoOreTank);
        var density = inventory.Tanks[oreTank].Definition.DensityKgPerUnit; // kg per unit

        var rate = drill.Efficiency * SpaceObjectRules.DrillUnitsPerSecondPerEfficiency * rock.DisplayAbundance; // units per second at full output
        var oreLeftUnits = rock.OreTonnes * 1000.0 / density;
        if (oreLeftUnits <= 1e-12 || rate <= 0)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, RockExhausted);

        var f = 1.0;
        string? stop = null;
        void Limit(double allowed, string why)
        {
            if (allowed < f)
            {
                f = allowed;
                stop = why;
            }
        }
        Limit(oreLeftUnits / (rate * deltaTime), RockExhausted);
        Limit(room / (rate * deltaTime), TanksFull);
        if (drill.PowerConsumption > 0)
            Limit(System.Math.Max(0.0, pool) / (drill.PowerConsumption * deltaTime), NoCharge);
        f = System.Math.Clamp(f, 0.0, 1.0);
        if (f <= 1e-12)
            return new AsteroidDrillResult(inventory, rock.CurrentMassTonnes, 0.0, 0.0, 0.0, stop);

        var units = rate * deltaTime * f;
        var tanks = new System.Collections.Generic.List<ResourceTank>(inventory.Tanks);
        var remaining = units;
        for (var i = 0; i < tanks.Count && remaining > 0; i++)
        {
            if (!string.Equals(tanks[i].Definition.Name, OreName, StringComparison.Ordinal))
                continue;
            var add = System.Math.Min(System.Math.Max(0.0, tanks[i].MaxAmount - tanks[i].Amount), remaining);
            if (add <= 0)
                continue;
            tanks[i] = tanks[i].WithAmount(tanks[i].Amount + add);
            remaining -= add;
        }
        var takenTonnes = units * density / 1000.0;
        var mass = System.Math.Max(rock.MassThresholdTonnes, rock.CurrentMassTonnes - takenTonnes);
        var result = inventory.WithTanks(tanks).WithDryMassKg(System.Math.Max(0.0, inventory.DryMassKg - (rock.CurrentMassTonnes - mass) * 1000.0));
        return new AsteroidDrillResult(result, mass, f, units, drill.PowerConsumption * deltaTime * f, f < 1.0 - 1e-12 ? stop : null);
    }
}
