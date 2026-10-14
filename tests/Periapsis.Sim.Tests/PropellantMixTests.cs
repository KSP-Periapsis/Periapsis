// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 047: two-propellant drain and pressure-dependent Isp.</summary>
public class PropellantMixTests
{
    private const double Eps = 1e-9;

    private static ResourceInventory Inventory(double fuelUnits, double oxUnits, double fuelDensity = 5, double oxDensity = 5) =>
        new(2840, new[]
        {
            ResourceTank.Create(ResourceDefinition.Create("LiquidFuel", fuelDensity), fuelUnits, 360),
            ResourceTank.Create(ResourceDefinition.Create("Oxidizer", oxDensity), oxUnits, 440),
        });

    private static IReadOnlyList<PropellantMixEntry> StockMix(double fuelDensity = 5, double oxDensity = 5) =>
        DemoEngineModule.BuildPropellantMix(
            new[] { new PropellantEntry("LiquidFuel", 0.9), new PropellantEntry("Oxidizer", 1.1) },
            new Dictionary<string, double> { ["LiquidFuel"] = fuelDensity, ["Oxidizer"] = oxDensity });

    [Fact]
    public void UnitRatio_ToMassFraction_UsesDensities()
    {
        var equal = StockMix();
        Assert.True(System.Math.Abs(equal[0].MassFraction - 0.45) < Eps);
        Assert.True(System.Math.Abs(equal[1].MassFraction - 0.55) < Eps);

        // Oxidizer twice as dense: 0.9·1 : 1.1·2 = 0.9 : 2.2
        var unequal = StockMix(1, 2);
        Assert.True(System.Math.Abs(unequal[0].MassFraction - 0.9 / 3.1) < Eps);
        Assert.True(System.Math.Abs(unequal[1].MassFraction - 2.2 / 3.1) < Eps);
    }

    [Fact]
    public void StockTank_BothPropellantsEmptyTogether()
    {
        var inv = Inventory(360, 440);
        var mix = StockMix();
        const double mdot = 68.5;

        var t = inv.MixBurnTimeAvailable(mix, mdot);
        Assert.True(System.Math.Abs(t - 4000 / mdot) < 1e-6);

        var after = inv.DrainMix(mix, mdot * t);
        Assert.True(after.PropellantMass("LiquidFuel") < 1e-6);
        Assert.True(after.PropellantMass("Oxidizer") < 1e-6);
        Assert.False(after.HasDrainablePropellant(mix));
    }

    [Fact]
    public void OnePropellantEmpty_StarvesEngine()
    {
        var inv = Inventory(360, 0);
        var mix = StockMix();

        Assert.False(inv.HasDrainablePropellant(mix));
        Assert.True(inv.MixBurnTimeAvailable(mix, 68.5) < Eps);
        Assert.False(inv.HasDrainablePropellant(mix, new HashSet<int> { 0, 1 }));
    }

    [Fact]
    public void SinglePropellantThruster_IsUnchanged()
    {
        var thruster = new SimpleThruster("LiquidFuel", 300, 2);
        Assert.Single(thruster.PropellantMix);
        Assert.True(System.Math.Abs(thruster.ThrustForceNewtonsAtPressure(0) - thruster.ThrustForceNewtons) < Eps);
        Assert.True(System.Math.Abs(thruster.ThrustForceNewtonsAtPressure(1) - thruster.ThrustForceNewtons) < Eps);
    }

    [Theory]
    [InlineData(0.0, 320.0)]
    [InlineData(1.0, 250.0)]
    [InlineData(0.5, 285.0)]
    public void Isp_FollowsPressure_WithFixedMassFlow(double pressureAtm, double expectedIsp)
    {
        var thruster = new SimpleThruster(StockMix(), 320, 68.5,
            vacuumIspSeconds: 320, seaLevelIspSeconds: 250);
        Assert.True(System.Math.Abs(thruster.IspAtPressure(pressureAtm) - expectedIsp) < Eps);
        Assert.True(System.Math.Abs(thruster.ThrustForceNewtonsAtPressure(pressureAtm)
            - expectedIsp * SimpleThruster.StandardGravity * 68.5) < 1e-6);
    }
}
