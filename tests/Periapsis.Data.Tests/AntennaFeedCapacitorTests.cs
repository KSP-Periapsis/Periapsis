// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Science;
using Periapsis.Mod.NearFuture;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1445: the antenna feed family's stock mapping and range-bonus numbers (against the shipped config's keys), and the rest of the discharge capacitor (slider, catch-up, heat). No install needed.
/// </summary>
public class AntennaFeedCapacitorTests
{
    private const string FeederPart = @"PART
{
  name = feeder
  mass = 0.1
  MODULE { name = ModuleDataTransmitterFeedeable
    antennaType = RELAY
    packetInterval = 0.6
    packetSize = 2
    packetResourceCost = 24.0
    requiredResource = ElectricCharge
    antennaPower = 5000
    antennaCombinable = True
    antennaCombinableExponent = .5 }
  MODULE { name = ModuleAntennaFeed
    FeedTransformName = AntennaFeedVector
    FeedScale = 0.75 }
}";

    private const string ReflectorPart = @"PART
{
  name = reflector
  mass = 1
  MODULE { name = ModuleDeployableReflector
    animationName = AntennaExtend
    AddedRange = 9000000000
    DishColliderName = Col_DishFront }
}";

    [Fact]
    public void The_three_feed_modules_have_a_behaviour()
    {
        foreach (var name in new[] { "ModuleAntennaFeed", "ModuleDataTransmitterFeedeable", "ModuleDeployableReflector" })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
    }

    [Fact]
    public void A_feedeable_transmitter_is_the_stock_transmitter_with_its_keys()
    {
        var part = PartDefinition.Parse(FeederPart.Replace("\r\n", "\n"));
        var tx = ScienceStorageModules.ReadTransmitters(part);
        var one = Assert.Single(tx);
        Assert.Equal("RELAY", one.AntennaType);
        Assert.Equal(5000.0, one.AntennaPower, 6);
        Assert.Equal(2.0, one.PacketSizeMits, 6);
        Assert.True(one.Combinable);
        Assert.Equal(0.5, one.CombinableExponent!.Value, 6);
    }

    [Fact]
    public void A_deployable_reflector_is_the_stock_deployable_antenna()
    {
        var part = PartDefinition.Parse(ReflectorPart.Replace("\r\n", "\n"));
        Assert.Contains(part.SourceNode.Nodes, n => n.GetValues("name").FirstOrDefault() == "ModuleDeployableAntenna" && n.GetValues("animationName").Count == 1);
        Assert.True(DeployAnimationData.TryParse(part, out var spec));
        Assert.Equal("AntennaExtend", spec!.Value.ClipName);
    }

    [Fact]
    public void The_range_bonus_is_the_reflectors_added_range_times_the_feeds_scale_with_the_published_defaults()
    {
        var feed = PartDefinition.Parse(FeederPart.Replace("\r\n", "\n")).SourceNode.Nodes.First(n => n.GetValues("name")[0] == "ModuleAntennaFeed");
        var reflector = PartDefinition.Parse(ReflectorPart.Replace("\r\n", "\n")).SourceNode.Nodes.First(n => n.GetValues("name")[0] == "ModuleDeployableReflector");
        Assert.Equal(0.75, AntennaFeedModules.FeedScaleOf(feed), 9);
        Assert.Equal(9e9, AntennaFeedModules.AddedRangeOf(reflector), 3);
        Assert.Equal(6.75e9, AntennaFeedModules.Bonus(AntennaFeedModules.AddedRangeOf(reflector), AntennaFeedModules.FeedScaleOf(feed)), 3);
        var bare = new ConfigNode("MODULE");
        Assert.Equal(1.0, AntennaFeedModules.FeedScaleOf(bare), 9); // published default
        Assert.Equal(1000000.0, AntennaFeedModules.AddedRangeOf(bare), 6); // published default
        Assert.Equal(500.0, AntennaFeedModules.RayDistanceOf(bare), 6); // published default
    }

    [Fact]
    public void The_feed_rows_show_its_effectiveness_and_the_reflector_it_uses()
    {
        var part = PartDefinition.Parse(FeederPart.Replace("\r\n", "\n"));
        var feed = ModuleBehaviourRegistry.BehavioursOf(part).Single(b => b.ModuleName == "ModuleAntennaFeed");
        var none = feed.Fields(new Ctx { FeedReadout = new AntennaFeedReadout(0, null, 75) });
        Assert.Equal("75 %", none.Single(f => f.Name == "Effectiveness").Value);
        Assert.DoesNotContain(none, f => f.Name == "ReflectorName");
        var using_ = feed.Fields(new Ctx { FeedReadout = new AntennaFeedReadout(6.75e9, "RFL-50 Large Dish Reflector", 75) });
        Assert.Equal("RFL-50 Large Dish Reflector", using_.Single(f => f.Name == "ReflectorName").Value);
    }

    // ---- capacitor ----

    private static IModuleBehaviour Capacitor(string extra = "")
    {
        var text = "PART\n{\n name = cap\n mass = 1\n MODULE\n {\n  name = DischargeCapacitor\n  ChargeRate = 32\n  ChargeRatio = 1\n  DischargeRate = 3200\n  MaximumCharge = 32000\n" + extra + " }\n}\n";
        return ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse(text)).Single();
    }

    private sealed class Ctx : IModuleStepContext
    {
        public double DeltaTime { get; set; } = 1.0;
        public string PartInstanceId => "p1";
        public double Stored, CapacityAmount = 32000;
        public double PoolCharge { get; set; }
        public double PoolCapacity { get; set; }
        public bool IsCatchUp { get; set; }
        public double? Slider;
        public AntennaFeedReadout? FeedReadout;
        public HashSet<string> Flags = new();
        public double Amount(string resource) => resource == "StoredCharge" ? Stored : 0;
        public double Capacity(string resource) => resource == "StoredCharge" ? CapacityAmount : 0;
        public bool Flag(string flag) => Flags.Contains(flag);
        public double? Setting(string key) => key == "dischargeActual" ? Slider : null;
        public AntennaFeedReadout? Feed => FeedReadout;
    }

    [Fact]
    public void The_slider_starts_at_the_config_rate_and_the_discharge_runs_at_its_value()
    {
        var cap = Capacitor();
        var c = new Ctx { Stored = 20000 };
        c.Flags.Add("Discharging");
        Assert.Equal(3200.0, cap.Step(c).EcGenerationRate, 6); // never set: the configured rate (published FirstLoad)
        c.Slider = 2000;
        var o = cap.Step(c);
        Assert.Equal(2000.0, o.EcGenerationRate, 6);
        Assert.Equal(-2000.0, o.OwnResourceChanges!.Single().Delta, 6);
        c.Slider = 100; // below the minimum scalar (0.5 x 3200): clamped like the published OnFixedUpdate
        Assert.Equal(1600.0, cap.Step(c).EcGenerationRate, 6);
        c.Slider = 9999; // above the rate
        Assert.Equal(3200.0, cap.Step(c).EcGenerationRate, 6);
    }

    [Fact]
    public void The_slider_actions_move_the_rate_a_tenth_of_the_config_rate_inside_its_range()
    {
        var cap = Capacitor("  DischargeRateMinimumScalar = 0.5\n");
        var c = new Ctx { Stored = 1 };
        Assert.Empty(cap.InvokeSetting("DischargeRateUp", c)); // already at the top
        var down = cap.InvokeSetting("DischargeRateDown", c).Single();
        Assert.Equal("dischargeActual", down.Key);
        Assert.Equal(2880.0, down.Value, 6);
        c.Slider = 1700;
        Assert.Equal(1600.0, cap.InvokeSetting("DischargeRateDown", c).Single().Value, 6); // clamped at the minimum
        c.Slider = 1600;
        Assert.Empty(cap.InvokeSetting("DischargeRateDown", c));
        Assert.Equal(1920.0, cap.InvokeSetting("DischargeRateUp", c).Single().Value, 6);
        Assert.Contains("1600/s (1600 to 3200)", cap.Fields(c).Single(f => f.Name == "DischargeRate").Value);
    }

    [Fact]
    public void The_catch_up_rule_adds_the_elapsed_charge_for_free_only_with_a_quarter_full_pool()
    {
        Assert.Equal(32.0 * 100 * 1.0, DischargeCapacitorBehaviour.CatchUpCharge(100, 32, 1.0, 32000, 0.5), 6);
        Assert.Equal(32000.0 * 0.5, DischargeCapacitorBehaviour.CatchUpCharge(1e9, 32, 0.5, 32000, 1.0), 6); // clamped to MaximumCharge, then the ratio
        Assert.Equal(0.0, DischargeCapacitorBehaviour.CatchUpCharge(100, 32, 1.0, 32000, 0.2499), 6);
        Assert.Equal(3200.0, DischargeCapacitorBehaviour.CatchUpCharge(100, 32, 1.0, 32000, 0.25), 6);

        var cap = Capacitor();
        var c = new Ctx { Stored = 0, IsCatchUp = true, DeltaTime = 100, PoolCharge = 600, PoolCapacity = 1000 };
        c.Flags.Add("Enabled");
        var o = cap.Step(c);
        Assert.Equal(0.0, o.EcDrawRate, 9); // no draw on the pool
        Assert.Equal(3200.0, o.OwnResourceChanges!.Single().Delta, 6);
        c.PoolCharge = 200; // a fifth full: nothing
        Assert.Equal(ModuleStepOutput.None, cap.Step(c));
        c.PoolCharge = 600;
        c.Flags.Remove("Enabled"); // a capacitor that was not recharging gets nothing
        Assert.Equal(ModuleStepOutput.None, cap.Step(c));
    }

    [Fact]
    public void A_discharge_adds_heat_to_its_part_only_when_the_part_says_so_and_the_step_is_short()
    {
        var plain = Capacitor();
        var hot = Capacitor("  DischargeGeneratesHeat = True\n  HeatRate = 40\n");
        var c = new Ctx { Stored = 5000, DeltaTime = 0.02 };
        c.Flags.Add("Discharging");
        Assert.Equal(0.0, plain.Step(c).InternalHeatKw, 9);
        Assert.Equal(40.0, hot.Step(c).InternalHeatKw, 9);
        c.DeltaTime = 10; // warped far beyond the published 100x gate
        Assert.Equal(0.0, hot.Step(c).InternalHeatKw, 9);
        c.DeltaTime = 0.02;
        c.Flags.Remove("Discharging");
        Assert.Equal(0.0, hot.Step(c).InternalHeatKw, 9); // charging makes none
    }
}
