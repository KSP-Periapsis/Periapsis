// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 361: the look of a jet's continuous exhaust (shimmer and vapour trail) as a function of throttle, speed, air and altitude.</summary>
[Trait("Tier", "Install")]
public class JetTrail361Tests
{
    [InstallFact]
    public void Which_engines_are_jets()
    {
        Assert.True(JetTrailRules.IsJet(PlumeStyle.AirBreathing, null));
        Assert.True(JetTrailRules.IsJet(PlumeStyle.AirBreathing, PlumeStyle.AfterburnerFlame));
        Assert.True(JetTrailRules.IsJet(PlumeStyle.AirBreathing, PlumeStyle.ShockRed));
        Assert.False(JetTrailRules.IsJet(PlumeStyle.AirBreathing, PlumeStyle.ShockBlue)); // the dual-mode engine's closed cycle
        Assert.False(JetTrailRules.IsJet(PlumeStyle.LiquidFuelOxidizer, null));
        Assert.False(JetTrailRules.IsJet(PlumeStyle.Solid, null));
    }

    [InstallFact]
    public void Nothing_without_throttle_or_air()
    {
        Assert.False(JetTrailRules.Evaluate(0.0, 100, 1.0, 1000).Active);
        Assert.False(JetTrailRules.Evaluate(0.004, 100, 1.0, 1000).Active);
        Assert.False(JetTrailRules.Evaluate(1.0, 100, 0.0, 80000).Active);
        Assert.False(JetTrailRules.Evaluate(1.0, 100, JetTrailRules.MinPressureAtm, 40000).Active);
        Assert.True(JetTrailRules.Evaluate(0.01, 0, 1.0, 0).Active);
    }

    [InstallFact]
    public void Hand_values_at_sea_level()
    {
        // Throttle 0.4, standing in air at 1 atm, sea level: no contrail, no stretch.
        var p = JetTrailRules.Evaluate(0.4, 0, 1.0, 0);
        Assert.Equal(8.0 + 22.0 * 0.4, p.ShimmerLengthRadii, 9);
        Assert.Equal(0.25 + 0.75 * System.Math.Sqrt(0.4), p.ShimmerStrength, 9);
        Assert.Equal(0.08 + 0.16 * System.Math.Sqrt(0.4), p.TrailAlpha, 9);
        Assert.Equal(2.2 + 2.3 * 0.4, p.TrailLifetimeSeconds, 9);
        Assert.Equal(0.0, p.Contrail, 9);
        // At 300 m/s the shimmer is stretched to double and the trail lives half as long again.
        var fast = JetTrailRules.Evaluate(0.4, 300, 1.0, 0);
        Assert.Equal(2.0 * p.ShimmerLengthRadii, fast.ShimmerLengthRadii, 9);
        Assert.Equal(1.5 * p.TrailLifetimeSeconds, fast.TrailLifetimeSeconds, 9);
        // The stretch stops at 300 m/s.
        Assert.Equal(fast.ShimmerLengthRadii, JetTrailRules.Evaluate(0.4, 900, 1.0, 0).ShimmerLengthRadii, 9);
    }

    [InstallFact]
    public void Idle_still_draws_a_faint_continuous_trail()
    {
        var p = JetTrailRules.Evaluate(0.05, 60, 1.0, 500);
        Assert.True(p.TrailAlpha >= 0.08, $"floor, got {p.TrailAlpha}");
        Assert.True(p.TrailAlpha <= 0.20, $"faint, got {p.TrailAlpha}");
        // A trail lives longer than the interval between its points by a wide margin, so it is a line, not dots.
        Assert.True(p.TrailLifetimeSeconds / JetTrailRules.SampleIntervalSeconds >= 20.0);
        Assert.True(p.TrailLifetimeSeconds / JetTrailRules.SampleIntervalSeconds <= JetTrailRules.MaxPoints);
    }

    [InstallFact]
    public void Everything_grows_smoothly_with_throttle()
    {
        var previous = JetTrailRules.Evaluate(0.01, 150, 0.8, 3000);
        for (var t = 0.02; t <= 1.0 + 1e-9; t += 0.01)
        {
            var p = JetTrailRules.Evaluate(t, 150, 0.8, 3000);
            Assert.True(p.TrailAlpha >= previous.TrailAlpha - 1e-12);
            Assert.True(p.ShimmerLengthRadii >= previous.ShimmerLengthRadii - 1e-12);
            Assert.True(p.ShimmerStrength >= previous.ShimmerStrength - 1e-12);
            Assert.True(p.TrailLifetimeSeconds >= previous.TrailLifetimeSeconds - 1e-12);
            Assert.True(p.TrailEndRadii >= previous.TrailEndRadii - 1e-12);
            // No cliff anywhere in a one-percent step.
            Assert.True(p.TrailAlpha - previous.TrailAlpha < 0.03, $"alpha jumped {previous.TrailAlpha} -> {p.TrailAlpha} at throttle {t}");
            Assert.True(p.TrailLifetimeSeconds - previous.TrailLifetimeSeconds < 0.5);
            previous = p;
        }
    }

    [InstallFact]
    public void Contrail_begins_near_8_km_and_is_whiter_wider_and_longer_lived()
    {
        Assert.Equal(0.0, JetTrailRules.ContrailFactor(7999), 9);
        Assert.Equal(0.0, JetTrailRules.ContrailFactor(JetTrailRules.ContrailStartMetres), 9);
        Assert.Equal(0.5, JetTrailRules.ContrailFactor(0.5 * (JetTrailRules.ContrailStartMetres + JetTrailRules.ContrailFullMetres)), 9);
        Assert.Equal(1.0, JetTrailRules.ContrailFactor(12000), 9);
        // Same throttle, speed and air: the high one is a contrail (stronger by 1.9 in life, whiter, wider).
        var low = JetTrailRules.Evaluate(0.4, 200, 1.0, 2000);
        var high = JetTrailRules.Evaluate(0.4, 200, 1.0, 11000);
        Assert.Equal(1.9, high.TrailLifetimeSeconds / low.TrailLifetimeSeconds, 6);
        Assert.True(high.TrailAlpha > low.TrailAlpha);
        Assert.True(high.TrailEndRadii > low.TrailEndRadii);
        var (lr, lg, lb) = JetTrailRules.TrailColour(low.Contrail);
        var (hr, hg, hb) = JetTrailRules.TrailColour(high.Contrail);
        Assert.True(hr > lr && hg > lg && hb > lb);
        Assert.True(high.TrailLifetimeSeconds <= JetTrailRules.MaxLifetimeSeconds);
        // Thin air carries less of it, contrail or not.
        Assert.True(JetTrailRules.Evaluate(0.4, 200, 0.02, 11000).TrailAlpha < high.TrailAlpha);
    }

    [InstallFact]
    public void A_trail_point_comes_in_fast_and_fades_to_nothing()
    {
        Assert.Equal(0.0, JetTrailRules.AgeFade(0.0), 9);
        Assert.Equal(0.0, JetTrailRules.AgeFade(1.0), 9);
        Assert.True(JetTrailRules.AgeFade(0.05) > 0.8);
        Assert.True(JetTrailRules.AgeFade(0.5) < JetTrailRules.AgeFade(0.1));
        Assert.True(JetTrailRules.AgeFade(0.9) < JetTrailRules.AgeFade(0.5));
        Assert.Equal(1.5, JetTrailRules.AgeWidth(1.5, 9.0, 0.0), 9);
        Assert.Equal(9.0, JetTrailRules.AgeWidth(1.5, 9.0, 1.0), 9);
    }

    [InstallFact]
    public void A_standing_jet_still_lays_a_plume_and_a_moving_one_leaves_it_in_the_air()
    {
        Assert.True(JetTrailRules.ExhaustDriftSpeed(0.1, 0) >= 6.0);
        Assert.True(JetTrailRules.ExhaustDriftSpeed(1.0, 0) > JetTrailRules.ExhaustDriftSpeed(0.1, 0));
        Assert.True(JetTrailRules.ExhaustDriftSpeed(1.0, 200) < JetTrailRules.ExhaustDriftSpeed(1.0, 0) / 3.0);
    }

    [InstallFact]
    public void The_stock_turbofans_are_jets_and_the_rockets_are_not()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var (c, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        bool Jet(string part, bool secondary)
        {
            Assert.True(c.TryGet(part, out var def), part);
            return JetTrailRules.IsJet(ExhaustRules.StyleOf(def), EngineEffects.Resolve(def, secondary).Style);
        }
        Assert.True(Jet("miniJetEngine", false));     // Juno
        Assert.True(Jet("JetEngine", false));         // Wheesley
        Assert.True(Jet("turboJet", false));          // Panther dry
        Assert.True(Jet("turboJet", true));           // Panther wet (keeps its afterburner flame as well)
        Assert.True(Jet("turboFanEngine", false));    // Whiplash
        Assert.True(Jet("turboFanSize2", false));     // Goliath
        Assert.True(Jet("RAPIER", false));            // air-breathing mode
        Assert.False(Jet("RAPIER", true));            // closed cycle
        Assert.False(Jet("liquidEngine3_v2", false)); // a rocket
    }
}
