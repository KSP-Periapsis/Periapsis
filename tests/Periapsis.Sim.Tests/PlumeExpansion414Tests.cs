// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using SysMath = System.Math;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 414: plumes over-expand in thin air by how vacuum-suited the nozzle is (vacuum over sea-level Isp from the atmosphereCurve).</summary>
public class PlumeExpansion414Tests
{
    private static PartDefinition EngineWithCurve(double vacuum, double sea)
    {
        var curve = new ConfigNode("atmosphereCurve", new ConfigElement[]
        {
            new ConfigPair("key", $"0 {vacuum}"), new ConfigPair("key", $"1 {sea}"),
        });
        var module = new ConfigElement[] { new ConfigPair("name", "ModuleEngines"), new ConfigPair("maxThrust", "200"), curve };
        return new PartDefinition("eng", 1.0, "eng", "Parts", null,
            new ConfigNode("PART", new ConfigElement[] { new ConfigPair("name", "eng"), new ConfigNode("MODULE", module) }));
    }

    [Fact]
    public void Isp_ratio_is_vacuum_over_sea_level_and_zero_without_a_curve()
    {
        Assert.Equal(345.0 / 85.0, ExhaustRules.IspRatio(EngineWithCurve(345, 85)), 9);
        Assert.Equal(0.0, ExhaustRules.IspRatio(null));
    }

    [Fact]
    public void Sea_level_nozzles_are_the_least_vacuum_optimised_and_the_ratio_orders_them()
    {
        var mainsail = ExhaustRules.NozzleOptimisation(310.0 / 285.0);
        var reliant = ExhaustRules.NozzleOptimisation(310.0 / 265.0);
        var swivel = ExhaustRules.NozzleOptimisation(320.0 / 250.0);
        var terrier = ExhaustRules.NozzleOptimisation(345.0 / 85.0);
        Assert.True(mainsail < reliant && reliant < swivel && swivel < terrier);
        Assert.Equal(1.0, terrier, 9);
        Assert.Equal(0.0, ExhaustRules.NozzleOptimisation(1.0), 9);
        Assert.Equal(ExhaustRules.DefaultNozzleOptimisation, ExhaustRules.NozzleOptimisation(0.0), 9);
        // Hand value: ln(1.28) / ln(3.5).
        Assert.Equal(SysMath.Log(1.28) / SysMath.Log(3.5), ExhaustRules.NozzleOptimisation(1.28), 9);
    }

    [Fact]
    public void Exit_pressure_runs_from_one_atmosphere_to_the_vacuum_nozzle_value()
    {
        Assert.Equal(1.0, ExhaustRules.NozzleExitPressureAtm(0.0), 9);
        Assert.Equal(0.02, ExhaustRules.NozzleExitPressureAtm(1.0), 9);
        Assert.Equal(SysMath.Sqrt(0.02), ExhaustRules.NozzleExitPressureAtm(0.5), 9);
    }

    [Fact]
    public void Spread_is_one_at_the_pad_and_grows_as_the_air_thins_most_for_the_sea_level_nozzle()
    {
        foreach (var o in new[] { 0.0, 0.2, 0.6, 1.0 })
        {
            Assert.Equal(1.0, ExhaustRules.ExpandedSpread(1.0, o), 9);
            var last = 1.0;
            foreach (var p in new[] { 0.5, 0.26, 0.1, 0.0125, 0.0 })
            {
                var s = ExhaustRules.ExpandedSpread(p, o);
                Assert.True(s >= last - 1e-12, $"o={o} p={p}");
                last = s;
            }
        }
        Assert.Equal(ExhaustRules.SeaLevelNozzleVacuumSpread, ExhaustRules.ExpandedSpread(0.0, 0.0), 9);
        Assert.Equal(ExhaustRules.VacuumNozzleVacuumSpread, ExhaustRules.ExpandedSpread(0.0, 1.0), 9);
        // At 30 km (0.0125 atm) the sea-level nozzle is already near its vacuum fan, the vacuum nozzle only part way.
        var sea30 = ExhaustRules.Expansion(0.0125, 0.1);
        var vac30 = ExhaustRules.Expansion(0.0125, 1.0);
        Assert.True(sea30 > 0.98);
        Assert.Equal(1.0 - 0.0125 / 0.02, vac30, 9);
        // A vacuum nozzle at 10 km is still a straight column.
        Assert.Equal(0.0, ExhaustRules.Expansion(0.26, 1.0), 9);
    }

    [Fact]
    public void Evaluate_from_thrust_uses_the_optimisation_and_keeps_the_old_bloom_without_one()
    {
        var sea = ExhaustRules.EvaluateFromThrust(PlumeStyle.LiquidFuelOxidizer, 200_000, 1.0, true, 0.0, 0.0);
        var vac = ExhaustRules.EvaluateFromThrust(PlumeStyle.LiquidFuelOxidizer, 200_000, 1.0, true, 0.0, 1.0);
        Assert.Equal(6.0, sea.Spread, 9);
        Assert.Equal(1.8, vac.Spread, 9);
        Assert.Equal(1.0, sea.Expansion, 9);
        var legacy = ExhaustRules.EvaluateFromThrust(PlumeStyle.LiquidFuelOxidizer, 200_000, 1.0, true, 0.0);
        Assert.Equal(1.2, legacy.Spread, 9);
        Assert.Equal(0.0, legacy.Expansion, 9);
        // Width and length at the bell are unchanged by the optimisation; only the pressure-dependent spread moves.
        Assert.Equal(legacy.LengthMetres, sea.LengthMetres, 9);
    }
}
