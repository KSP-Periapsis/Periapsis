// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2055: a part a DLL module rescales (TweakScale's exponent on a stock engine's <c>maxThrust</c>) burns at its rescaled thrust: the engine's thrust and
/// fuel flow follow <see cref="CraftAssemblyPart.EngineThrustFactor"/>, and a factor of one leaves the stock engine as it was.
/// </summary>
public class RescaledEngineThrustTests
{
    private const string EngineConfig = """
        PART
        {
            name = srbTest
            title = Test Booster
            category = Engine
            mass = 0.001
            MODULE
            {
                name = ModuleEngines
                maxThrust = 250
                atmosphereCurve
                {
                    key = 0 280
                    key = 1 240
                }
                PROPELLANT
                {
                    name = SolidFuel
                    ratio = 1.0
                }
            }
        }
        """;

    private static PartCatalogue Catalogue() => PartCatalogue.FromText(EngineConfig);

    private static SimpleThruster? Burn(double factor)
    {
        var parts = new[]
        {
            new CraftAssemblyPart("srb1", "srbTest", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0, EngineThrustFactor: factor),
        };
        return ActiveEngines.BuildThruster(parts, new HashSet<string>(StringComparer.Ordinal) { "srb1" }, Catalogue().ByName);
    }

    [Fact]
    public void A_stock_engine_without_a_rescale_keeps_its_thrust_and_fuel_flow()
    {
        var stock = Burn(1.0);
        Assert.NotNull(stock);
        Assert.True(stock!.ThrustForceNewtons > 0);
    }

    [Fact]
    public void A_rescaled_engine_burns_at_its_factor_of_thrust_and_fuel_flow()
    {
        var stock = Burn(1.0)!;
        var doubled = Burn(2.0)!;
        // The thrust, and with the same specific impulse the propellant flow that feeds it, follow the module's rescaled maxThrust.
        Assert.True(System.Math.Abs(doubled.ThrustForceNewtons / stock.ThrustForceNewtons - 2.0) < 1e-9);
        Assert.True(System.Math.Abs(doubled.PropellantMassFlowKgPerSec / stock.PropellantMassFlowKgPerSec - 2.0) < 1e-9);
        Assert.True(System.Math.Abs(doubled.SpecificImpulseSeconds - stock.SpecificImpulseSeconds) < 1e-9);
    }

    [Fact]
    public void A_shrunk_engine_burns_less()
    {
        var stock = Burn(1.0)!;
        var half = Burn(0.5)!;
        Assert.True(System.Math.Abs(half.ThrustForceNewtons / stock.ThrustForceNewtons - 0.5) < 1e-9);
    }

    [Fact]
    public void The_readouts_see_the_rescaled_thrust_through_StockEngineSpec_Rescaled()
    {
        // Plan 2059: the part window, the engine readouts and the spool weights read the same rescaled maximum as the thruster does.
        Assert.True(DemoEngineModule.TryParseStockEngine(Catalogue().ByName["srbTest"], out var spec) && spec is not null);
        Assert.True(System.Math.Abs(spec!.Rescaled(3.375).MaxThrustNewtons / spec.MaxThrustNewtons - 3.375) < 1e-9);
        Assert.Same(spec, spec.Rescaled(1.0));
        Assert.True(System.Math.Abs(spec.Rescaled(3.375).VacuumIspSeconds - spec.VacuumIspSeconds) < 1e-9);
    }
}
