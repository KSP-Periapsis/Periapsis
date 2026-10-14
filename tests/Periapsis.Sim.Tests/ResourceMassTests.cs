// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

public class ResourceMassTests
{
    [Fact]
    public void Empty_tanks_mass_equals_dry()
    {
        var inv = new ResourceInventory(dryMassKg: 10.0, tanks: Array.Empty<ResourceTank>());
        Assert.Equal(10.0, inv.TotalMassKg);
    }

    [Fact]
    public void Fill_tank_increases_mass_by_rho_times_q()
    {
        var def = new ResourceDefinition("Prop", DensityKgPerUnit: 0.5);
        var tank = new ResourceTank(def, Amount: 20, MaxAmount: 100);
        var inv = new ResourceInventory(5.0, new[] { tank });
        Assert.Equal(5.0 + 0.5 * 20, inv.TotalMassKg, precision: 12);
    }

    [Fact]
    public void Zero_density_resource_does_not_change_mass()
    {
        var def = new ResourceDefinition("Electric", DensityKgPerUnit: 0);
        var tank = new ResourceTank(def, Amount: 1000, MaxAmount: 1000);
        var inv = new ResourceInventory(8.0, new[] { tank });
        Assert.Equal(8.0, inv.TotalMassKg);
    }

    [Fact]
    public void Rejects_non_positive_dry_mass()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceInventory(-1));
    }
}
