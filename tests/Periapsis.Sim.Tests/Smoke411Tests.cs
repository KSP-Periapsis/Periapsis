// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 411: a booster's thick long-lived column inside the shared pool: caps per preset, distance thinning, the budget and its size compensation.</summary>
public class Smoke411Tests
{
    [Fact]
    public void The_cap_follows_the_preset_and_never_exceeds_the_pool()
    {
        Assert.Equal(2500, SmokeRules.CapForQuality(0));
        Assert.Equal(4000, SmokeRules.CapForQuality(1));
        Assert.Equal(6000, SmokeRules.CapForQuality(2));
        Assert.True(SmokeRules.CapForQuality(2) <= SmokeRules.MaxParticles);
    }

    [Fact]
    public void Distance_thinning_is_full_near_falls_and_floors()
    {
        Assert.Equal(1.0, SmokeRules.DistanceFactor(100), 9);
        Assert.Equal(1.0, SmokeRules.DistanceFactor(150), 9);
        Assert.Equal(1.0 / (1.0 + 850.0 / 600.0), SmokeRules.DistanceFactor(1000), 9); // 0.414
        Assert.Equal(SmokeRules.MinDistanceFactor, SmokeRules.DistanceFactor(20000), 9);
        Assert.True(SmokeRules.DistanceFactor(500) > SmokeRules.DistanceFactor(1500));
    }

    [Fact]
    public void The_budget_thins_a_crowded_pool_and_the_size_makes_up_the_coverage()
    {
        var mean = SmokeRules.MeanLifetime(PlumeStyle.Solid);
        Assert.Equal(25.0, mean, 9);
        var four = 4 * SmokeRules.SolidPuffRate * mean; // 14,000 puffs wanted live
        var scale = SmokeRules.BudgetScale(four, SmokeRules.CapForQuality(1));
        Assert.Equal(0.8 * 4000 / four, scale, 9);
        // The planned live count (rate x scale x life) is 80 % of the cap, and the sizes grow by 1 / sqrt(scale).
        Assert.Equal(0.8 * 4000, four * scale, 6);
        Assert.Equal(1.0 / System.Math.Sqrt(scale), SmokeRules.SizeScale(scale), 9);
        Assert.Equal(1.0, SmokeRules.SizeScale(1.0), 9);
        // A huge demand floors both.
        Assert.Equal(SmokeRules.MinBudgetScale, SmokeRules.BudgetScale(1e9, 4000), 9);
        Assert.Equal(2.5, SmokeRules.SizeScale(SmokeRules.MinBudgetScale), 9);
        Assert.Equal(1.0, SmokeRules.BudgetScale(0.0, 4000), 9);
    }

    [Fact]
    public void A_booster_column_is_thicker_longer_and_fades_later_than_a_liquid_trail()
    {
        var solid = SmokeRules.EngineSpec(PlumeStyle.Solid, 1.0);
        var liquid = SmokeRules.EngineSpec(PlumeStyle.LiquidFuelOxidizer, 1.0);
        Assert.True(solid.Lifetime.Min >= 20.0 && solid.Lifetime.Max >= 30.0);
        Assert.True(solid.Growth >= 6.0);
        Assert.True(solid.StartSize.Min > liquid.StartSize.Min);
        Assert.True(solid.Buoyancy > 0.0 && liquid.Buoyancy == 0.0);
        // Opacity at the same age: the held column is more opaque after the fade begins and still visible late.
        Assert.True(SmokeRules.Opacity(0.6, solid.FadeHold) > SmokeRules.Opacity(0.6, liquid.FadeHold));
        Assert.True(SmokeRules.Opacity(0.85, solid.FadeHold) > SmokeRules.Opacity(0.85, liquid.FadeHold));
        Assert.Equal(0.0, SmokeRules.Opacity(0.0, 0.5), 9);
        Assert.Equal(1.0, SmokeRules.Opacity(0.08, 0.5), 9);
        Assert.Equal(0.0, SmokeRules.Opacity(1.0, 0.7), 9);
    }
}
