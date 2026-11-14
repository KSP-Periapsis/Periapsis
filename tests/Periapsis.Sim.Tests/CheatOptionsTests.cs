// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1679: the debug window's cheats. Unlimited electricity and propellant keep their tanks full through a step; no heating stops heat from
/// destroying a part. With every cheat off a drained tank stays drained and an overheat destroys as before. Fixture: plan 727's pad craft
/// (cockpit, liquid fuel tank, battery; stock fuel density).
/// </summary>
public class CheatOptionsTests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private static void HalveTanks(DemoFreePlaySession s)
    {
        var inv = s.World.Vessels[P].Inventory!;
        s.World.ReplaceInventory(P, inv.WithTanks(inv.Tanks.Select(t => t.WithAmount(t.MaxAmount / 2)).ToArray()));
    }

    private static double Fraction(DemoFreePlaySession s, string resource)
    {
        var tanks = s.World.Vessels[P].Inventory!.Tanks.Where(t => t.Definition.Name == resource).ToList();
        Assert.NotEmpty(tanks);
        return tanks.Sum(t => t.Amount) / tanks.Sum(t => t.MaxAmount);
    }

    private static void Run(DemoFreePlaySession s, int steps)
    {
        for (var i = 0; i < steps; i++)
            s.Step(0.02);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Each_resource_cheat_keeps_its_own_tanks_full_and_leaves_the_others(bool electricity, bool propellant)
    {
        var s = WreckNoControl727Tests.Session(WreckNoControl727Tests.BatteryCraft);
        Run(s, 2);
        HalveTanks(s);
        s.Cheats.UnlimitedElectricity = electricity;
        s.Cheats.UnlimitedPropellant = propellant;
        Run(s, 3);
        Assert.True(electricity ? Fraction(s, "ElectricCharge") > 1 - 1e-9 : Fraction(s, "ElectricCharge") < 0.5 + 1e-6);
        Assert.True(propellant ? Fraction(s, "LiquidFuel") > 1 - 1e-9 : System.Math.Abs(Fraction(s, "LiquidFuel") - 0.5) < 1e-6);
    }

    [Fact]
    public void Ore_ablator_and_intake_air_are_not_propellant()
    {
        var c = new CheatOptions { UnlimitedPropellant = true };
        Assert.True(c.Refills("LiquidFuel"));
        Assert.True(c.Refills("Oxidizer"));
        Assert.True(c.Refills("MonoPropellant"));
        Assert.True(c.Refills("XenonGas"));
        Assert.True(c.Refills("SolidFuel"));
        Assert.False(c.Refills("Ore"));
        Assert.False(c.Refills("Ablator"));
        Assert.False(c.Refills("IntakeAir"));
        Assert.False(c.Refills("ElectricCharge"));
        Assert.False(new CheatOptions().AnyResource);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_heating_stops_an_overheat_from_destroying_a_part(bool noHeating)
    {
        var s = WreckNoControl727Tests.Session(WreckNoControl727Tests.BatteryCraft);
        Run(s, 2);
        s.Cheats.NoHeating = noHeating;
        var before = s.World.Vessels[P].AssemblyParts!.Count;
        Assert.Equal(1, s.OverheatCommandParts());
        Run(s, 2);
        if (noHeating)
        {
            Assert.Null(s.LastOverheat);
            Assert.Equal(before, s.World.Vessels[P].AssemblyParts!.Count);
            Assert.False(s.HasLostCommand);
        }
        else
        {
            Assert.NotNull(s.LastOverheat);
            Assert.True(s.HasLostCommand);
        }
    }
}
