// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 377: the plug-nozzle plume's silhouette and measure, and the solid booster's brighter flame and thicker smoke.</summary>
public class Aerospike377Tests
{
    // The stock toroidal engine's model as measured (metres below the thrust transform, metres from the axis): ring 0.594 up to 0.5 m above, a spike
    // narrowing from 0.155 at the transform to 0.046 at 0.3 m below.
    private static readonly List<(double, double)> Toroid = new()
    {
        (-0.7, 0.574), (-0.5, 0.594), (-0.4, 0.594), (-0.3, 0.475), (-0.2, 0.264), (0.02, 0.155), (0.1, 0.083), (0.3, 0.046),
    };

    [Fact]
    public void Measures_the_ring_around_a_spike()
    {
        Assert.True(AerospikeRules.TryMeasure(Toroid, out var ring, out var lip, out var tip));
        Assert.InRange(ring, 0.59, 0.60);
        Assert.InRange(lip, 0.3, 0.5);
        Assert.InRange(tip, 0.29, 0.31);
    }

    [Fact]
    public void A_bell_that_widens_below_the_transform_is_not_a_spike()
    {
        var bell = new List<(double, double)> { (-0.3, 0.2), (0.0, 0.2), (0.2, 0.35), (0.5, 0.47) };
        Assert.False(AerospikeRules.TryMeasure(bell, out _, out _, out _));
        Assert.False(AerospikeRules.TryMeasure(new List<(double, double)> { (-0.5, 0.6), (0.0, 0.5) }, out _, out _, out _));
        // A narrow housing is not a ring around the spike.
        Assert.False(AerospikeRules.TryMeasure(new List<(double, double)> { (-0.3, 0.2), (0.0, 0.155), (0.3, 0.046) }, out _, out _, out _));
    }

    [Fact]
    public void The_waist_relaxes_as_the_air_thins()
    {
        var sea = AerospikeRules.ShapeAt(1.0, 0.6);
        var ten = AerospikeRules.ShapeAt(0.26, 0.6);
        var vac = AerospikeRules.ShapeAt(0.0, 0.6);
        Assert.Equal(0.28, sea.WaistRatio, 9);
        Assert.Equal(0.72, vac.WaistRatio, 9);
        Assert.True(sea.WaistRatio < ten.WaistRatio && ten.WaistRatio < vac.WaistRatio);
        Assert.True(sea.ColumnRatio < ten.ColumnRatio && ten.ColumnRatio < vac.ColumnRatio);
        Assert.True(sea.WaistMetres < vac.WaistMetres);
        // The waist is within about one engine diameter (1.2 m for a 0.6 m ring) of the lip.
        Assert.InRange(sea.WaistMetres, 0.9, 1.5);
        Assert.InRange(vac.WaistMetres, 0.9, 1.5);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.26)]
    [InlineData(0.0)]
    public void The_silhouette_is_wide_at_the_lip_pinched_at_the_waist_then_a_column(double pressure)
    {
        var shape = AerospikeRules.ShapeAt(pressure, 0.6);
        const double length = 10.0;
        Assert.Equal(1.0, AerospikeRules.RadiusFactor(shape, length, 0.0), 9);
        Assert.Equal(shape.WaistRatio, AerospikeRules.RadiusFactor(shape, length, shape.WaistMetres), 9);
        var previous = 1.0;
        for (var s = 0.0; s <= shape.WaistMetres; s += 0.05)
        {
            var f = AerospikeRules.RadiusFactor(shape, length, s);
            Assert.True(f <= previous + 1e-9, $"narrowing to the waist at {s}");
            previous = f;
        }
        // Behind the waist the column is nearly constant: the radius stays within 20 percent of the waist's over the next two thirds of the length.
        for (var s = shape.WaistMetres + 1.0; s <= length; s += 0.25)
            Assert.InRange(AerospikeRules.RadiusFactor(shape, length, s), shape.WaistRatio * 0.8, shape.ColumnRatio * 1.3);
    }

    [Fact]
    public void The_plume_is_long_next_to_a_bell_plume_and_grows_with_throttle()
    {
        var full = AerospikeRules.LengthMetres(180000.0, 1.0);
        Assert.Equal(1.6 * ExhaustRules.LengthFromThrust(180000.0, 1.0), full, 9);
        Assert.InRange(full, 10.0, 12.0);
        Assert.True(AerospikeRules.LengthMetres(54000.0, 1.0) < full);
    }

    [Fact]
    public void A_booster_flame_is_much_brighter_than_a_liquid_engines_and_its_smoke_thicker()
    {
        Assert.True(ExhaustRules.BaseIntensity(PlumeStyle.Solid) >= 5.0 * ExhaustRules.BaseIntensity(PlumeStyle.LiquidFuelOxidizer));
        var (core, _) = ExhaustRules.Colours(PlumeStyle.Solid);
        Assert.True(core.R > 0.95 && core.G > 0.95 && core.B > 0.9, "near-white core");
        Assert.True(SmokeRules.RatePerSecond(PlumeStyle.Solid) >= 3.0 * SmokeRules.RatePerSecond(PlumeStyle.LiquidFuelOxidizer));
        var solid = SmokeRules.EngineSpec(PlumeStyle.Solid, 0.5);
        var liquid = SmokeRules.EngineSpec(PlumeStyle.LiquidFuelOxidizer, 0.5);
        Assert.True(solid.Lifetime.Min > liquid.Lifetime.Max);
        Assert.True(solid.Growth > liquid.Growth);
        Assert.True(solid.Alpha > liquid.Alpha);
        Assert.True(solid.Scatter > liquid.Scatter);
        // The pool is shared and capped (plan 411): one booster at full throttle is within 10 % of the Medium budget; more are thinned to fit it.
        Assert.InRange(SmokeRules.BudgetScale(SmokeRules.SolidPuffRate * SmokeRules.MeanLifetime(PlumeStyle.Solid), SmokeRules.CapForQuality(1)), 0.9, 1.0);
    }
}
