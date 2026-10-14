// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

public class StagingAndDrainTests
{
    [Fact]
    public void Multi_tank_drain_empties_first_tank_before_second()
    {
        var def = new ResourceDefinition("LF", DensityKgPerUnit: 1.0);
        var tankA = new ResourceTank(def, Amount: 10, MaxAmount: 10);
        var tankB = new ResourceTank(def, Amount: 20, MaxAmount: 20);
        var inv = new ResourceInventory(dryMassKg: 100, new[] { tankA, tankB });
        var thruster = new SimpleThruster("LF", specificImpulseSeconds: 200, propellantMassFlowKgPerSec: 5.0, Vec3.UnitX);

        var state = new PhysicsState(0, Vec3.Zero, Vec3.Zero, 0, inv.TotalMassKg);

        // 10 kg in A at 5 kg/s → A empty after 2 s; B untouched
        for (var i = 0; i < 20; i++)
            (state, inv, _) = PoweredPhysics.Step(state, inv, mu: 0, deltaTime: 0.1, thruster, firing: true);

        Assert.Equal(0, inv.Tanks[0].Amount, precision: 9);
        Assert.Equal(20, inv.Tanks[1].Amount, precision: 6);
        // Mass: dry 100 + 20 kg prop left
        Assert.Equal(120, inv.TotalMassKg, precision: 6);

        // Continue: B drains
        for (var i = 0; i < 10; i++)
            (state, inv, _) = PoweredPhysics.Step(state, inv, mu: 0, deltaTime: 0.1, thruster, firing: true);

        Assert.Equal(0, inv.Tanks[0].Amount, precision: 9);
        Assert.True(inv.Tanks[1].Amount < 20);
        Assert.Equal(100 + inv.Tanks[1].Amount, inv.TotalMassKg, precision: 6);
    }

    [Fact]
    public void Drain_api_walks_list_order_across_tanks()
    {
        var def = new ResourceDefinition("Ox", 2.0);
        var inv = new ResourceInventory(50, new[]
        {
            new ResourceTank(def, 5, 5),
            new ResourceTank(def, 5, 5),
        });

        // Drain 7 units → empty first tank (5) + 2 from second
        var (after, drained) = inv.Drain("Ox", 7);
        Assert.Equal(7, drained, precision: 12);
        Assert.Equal(0, after.Tanks[0].Amount, precision: 12);
        Assert.Equal(3, after.Tanks[1].Amount, precision: 12);
        // Mass: dry 50 + 2.0 * 3
        Assert.Equal(50 + 6, after.TotalMassKg, precision: 12);
    }

    [Fact]
    public void Jettison_empty_tanks_and_dry_mass()
    {
        var def = new ResourceDefinition("LF", 1.0);
        var inv = new ResourceInventory(1000, new[]
        {
            new ResourceTank(def, 0, 100), // empty
            new ResourceTank(def, 50, 50),
        });
        var m0 = inv.TotalMassKg; // 1000 + 50

        var after = inv.Jettison(dryMassToDrop: 200, tankIndicesToRemove: new[] { 0 });
        Assert.Equal(800, after.DryMassKg, precision: 12);
        Assert.Single(after.Tanks);
        Assert.Equal(50, after.Tanks[0].Amount, precision: 12);
        Assert.Equal(m0 - 200, after.TotalMassKg, precision: 12); // only dry dropped
    }

    [Fact]
    public void Jettison_tank_with_propellant_loses_prop_mass()
    {
        var def = new ResourceDefinition("LF", 1.0);
        var inv = new ResourceInventory(500, new[]
        {
            new ResourceTank(def, 80, 80),
            new ResourceTank(def, 20, 20),
        });
        var propLost = 80.0; // tank 0 contents mass
        var dryDrop = 100.0;
        var m0 = inv.TotalMassKg;

        var after = inv.Jettison(dryDrop, tankIndicesToRemove: new[] { 0 });
        Assert.Equal(400, after.DryMassKg, precision: 12);
        Assert.Single(after.Tanks);
        Assert.Equal(20, after.Tanks[0].Amount, precision: 12);
        Assert.Equal(m0 - dryDrop - propLost, after.TotalMassKg, precision: 12);
    }

    [Fact]
    public void Jettison_cannot_drive_dry_mass_to_zero_or_below()
    {
        var inv = new ResourceInventory(10, Array.Empty<ResourceTank>());
        Assert.Throws<InvalidOperationException>(() => inv.Jettison(10));
        Assert.Throws<InvalidOperationException>(() => inv.Jettison(11));
        Assert.Throws<ArgumentOutOfRangeException>(() => inv.Jettison(-1));
    }
}
