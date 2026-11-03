// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Parts.Modules.SystemHeat;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1440 (F9 of plan 1387): the fission reactor, fuel container, resource animator and the radiator's colour scalar on synthetic parts (no install). The numbers are those of the
/// shipped 2.5 m reactor (heat 6000 kW and electricity 2000 kW at full throttle, nominal 850 K, critical 1300 K, damage 0.008 per K per second, ratio 1.22e-6 per second).
/// </summary>
public class ReactorModuleTests
{
    private sealed class Ctx : IModuleStepContext
    {
        public double DeltaTime { get; set; } = 1.0;
        public string PartInstanceId { get; init; } = "p1";
        public double PoolCharge { get; set; }
        public double PoolCapacity { get; set; }
        public HashSet<string> Flags { get; } = new();
        public Dictionary<string, double> Tanks { get; } = new();
        public Dictionary<string, double> Capacities { get; } = new();
        public HeatPartReadout? Heat { get; set; }
        public IDictionary<string, double>? HeatState { get; set; }
        public double PartMaxTemperature { get; set; }
        public double Amount(string resource) => Tanks.TryGetValue(resource, out var v) ? v : 0.0;
        public double Capacity(string resource) => Capacities.TryGetValue(resource, out var v) ? v : 0.0;
        public bool Flag(string flag) => Flags.Contains(flag);
    }

    private sealed class Vessel
    {
        public readonly HeatSimulation Sim = new();
        private readonly List<(Ctx Context, IReadOnlyList<IModuleBehaviour> Behaviours)> _parts = new();
        public HeatStepResult? Last;
        public double Electric; // charge made, units
        public double PoolCharge, PoolCapacity;
        public double LoadPerSecond; // charge the rest of the vessel draws
        public readonly List<string> Destroyed = new();

        public Ctx Add(string modules, string id, double maxTemp = 0.0, bool reactorTanks = false)
        {
            var part = PartDefinition.Parse($"PART\n{{\n name = {id}\n mass = 1\n{modules}\n}}\n");
            var ctx = new Ctx { PartInstanceId = id, HeatState = Sim.State, PartMaxTemperature = maxTemp };
            if (reactorTanks)
            {
                ctx.Tanks["EnrichedUranium"] = 0.5;
                ctx.Capacities["EnrichedUranium"] = 0.5;
                ctx.Tanks["DepletedFuel"] = 0.0;
                ctx.Capacities["DepletedFuel"] = 0.5;
            }
            _parts.Add((ctx, ModuleBehaviourRegistry.BehavioursOf(part)));
            return ctx;
        }

        public void Run(double seconds, double dt = 0.5)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += dt)
            {
                // the electrical step: behaviours first (with the last heat readouts), then the heat loops, as the session does
                var made = 0.0;
                foreach (var (ctx, behaviours) in _parts)
                {
                    ctx.DeltaTime = dt;
                    ctx.PoolCharge = PoolCharge;
                    ctx.PoolCapacity = PoolCapacity;
                    foreach (var b in behaviours)
                    {
                        var output = b.Step(ctx);
                        made += output.EcGenerationRate;
                        foreach (var change in output.OwnResourceChanges ?? Array.Empty<ResourceChange>())
                            ctx.Tanks[change.Resource] = Math.Clamp(ctx.Amount(change.Resource) + change.Delta, 0.0, ctx.Capacity(change.Resource) > 0 ? ctx.Capacity(change.Resource) : double.MaxValue);
                        foreach (var f in output.FlagChanges ?? Array.Empty<FlagChange>())
                        {
                            if (f.Value)
                                ctx.Flags.Add(f.Flag);
                            else
                                ctx.Flags.Remove(f.Flag);
                        }
                    }
                }
                Electric += made * dt;
                PoolCharge = Math.Clamp(PoolCharge + (made - LoadPerSecond) * dt, 0.0, PoolCapacity);
                var members = new List<HeatMember>();
                var devices = new List<HeatDevice>();
                foreach (var (ctx, behaviours) in _parts)
                    foreach (var b in behaviours)
                    {
                        if (b is not IHeatModule heat)
                            continue;
                        if (heat.Member(ctx) is { } m)
                            members.Add(m);
                        devices.AddRange(heat.Devices(ctx));
                    }
                Last = Sim.Step(members, devices, dt, HeatLoopModel.SpaceTemperature);
                foreach (var (ctx, _) in _parts)
                    ctx.Heat = Last.Parts.TryGetValue(ctx.PartInstanceId, out var r) ? r : null;
                if (Last.DestroyedParts is { } burnt)
                    Destroyed.AddRange(burnt);
            }
        }

        public HeatLoopResult Loop(int loop = 0) => Last!.Loops.Single(l => l.Loop == loop);

        public double State(string partId, string key) => Sim.State[HeatSimulation.StateKey(partId, key)];

        public IReadOnlyList<ModuleField> Fields(string partId, string module)
        {
            var (ctx, behaviours) = _parts.Single(p => p.Context.PartInstanceId == partId);
            return behaviours.Single(b => b.ModuleName == module).Fields(ctx);
        }

        public void Invoke(string partId, string module, string action)
        {
            var (ctx, behaviours) = _parts.Single(p => p.Context.PartInstanceId == partId);
            foreach (var f in behaviours.Single(b => b.ModuleName == module).Invoke(action, ctx))
            {
                if (f.Value)
                    ctx.Flags.Add(f.Flag);
                else
                    ctx.Flags.Remove(f.Flag);
            }
        }

        public Ctx Context(string partId) => _parts.Single(p => p.Context.PartInstanceId == partId).Context;
    }

    private const string Loop = " MODULE\n {\n name = ModuleSystemHeat\n volume = 5\n moduleID = reactor\n }\n";

    private const string Reactor = @" MODULE
 {
  name = ModuleSystemHeatFissionReactor
  moduleID = reactor
  systemHeatModuleID = reactor
  HeatGeneration
  {
   key = 0 0 0 0
   key = 100 6000 0 0
  }
  NominalTemperature = 850
  CriticalTemperature = 1300
  CoreDamageRate = 0.008
  RepairAmountPerKit = 25
  ThrottleIncreaseRate = 5
  MinimumThrottle = 10
  ElectricalGeneration
  {
   key = 0 0
   key = 100 2000
  }
  FuelName = EnrichedUranium
  INPUT_RESOURCE
  {
   ResourceName = EnrichedUranium
   Ratio = 1.22E-06
  }
  OUTPUT_RESOURCE
  {
   ResourceName = DepletedFuel
   Ratio = 1.22E-06
  }
 }
";

    // A radiator that rejects 8000 kW at 1300 K and 2000 kW at 850 K, so the 4000 kW of waste heat balances between nominal and critical.
    private const string Radiator = @" MODULE
 {
  name = ModuleSystemHeatRadiator
  moduleID = rad
  systemHeatModuleID = reactor
  temperatureCurve
  {
   key = 0 0 0 0
   key = 850 2000 0 0
   key = 1300 8000 0 0
  }
 }
";

    // The same with the top of the safety range raised, so a test can take the shutdown out of the way.
    private static readonly string ReactorHighMax = Reactor.Replace("CoreDamageRate = 0.008", "CoreDamageRate = 0.008\n  MaximumTemperature = 6000");

    private static Vessel ManualReactor(bool radiator = true)
    {
        var v = new Vessel();
        var c = v.Add(Loop + Reactor + (radiator ? Radiator : ""), "r1", maxTemp: 2000.0, reactorTanks: true);
        c.Flags.Add("Enabled");
        c.Flags.Add("ManualControl");
        if (radiator)
            c.Flags.Add("Cooling");
        return v;
    }

    [Fact]
    public void The_throttle_rises_at_the_config_rate_and_heat_and_electricity_follow_the_curves()
    {
        var v = ManualReactor();
        v.Run(10.0);
        var at10 = v.State("r1", "reactor.throttle");
        Assert.InRange(at10, 45.0, 50.0); // 5 % per second (the goal is set in the step after the first, as in the published order)
        v.Run(10.0);
        Assert.Equal(at10 + 50.0, v.State("r1", "reactor.throttle"), 6);
        // the curves have zero tangents (key = time value), so a throttle t gives S(t) = t^2 (3 - 2t) of full output; electricity is the curve at the throttle
        static double S(double t) => t * t * (3.0 - 2.0 * t);
        Assert.Equal(2000.0 * S(v.State("r1", "reactor.throttle") / 100.0), v.State("r1", "reactor.electric"), 6);
        v.Run(30.0);
        Assert.Equal(100.0, v.State("r1", "reactor.throttle"), 6);
        Assert.Equal(2000.0, v.State("r1", "reactor.electric"), 6);
        // heat made is the share that is not electricity: 6000 - 2000 = 4000 kW at full throttle, as a producer at the nominal temperature
        Assert.InRange(v.Last!.Parts["r1"].Value("reactor.flux"), 3999.0, 4001.0);
        Assert.InRange(v.Loop().NominalTemperature, 849.9, 850.1);
        Assert.True(v.Electric > 0.0);
    }

    [Fact]
    public void Fuel_burns_into_depleted_fuel_at_the_goal_throttle()
    {
        var v = ManualReactor();
        v.Run(100.0);
        var burnt = 0.5 - v.Context("r1").Amount("EnrichedUranium");
        Assert.InRange(burnt, 1.22e-6 * 100.0 * 0.99, 1.22e-6 * 100.0 * 1.01); // the burn follows the goal throttle (100 %), not the ramping output
        Assert.Equal(burnt, v.Context("r1").Amount("DepletedFuel"), 12);
    }

    [Fact]
    public void A_reactor_with_a_radiator_settles_with_the_loop_between_nominal_and_critical()
    {
        var v = new Vessel();
        var c = v.Add(Loop + Reactor + Radiator, "r1", maxTemp: 2000.0, reactorTanks: true);
        c.Flags.Add("Enabled");
        c.Flags.Add("ManualControl");
        c.Flags.Add("Cooling");
        v.Run(600.0, 0.5);
        var loop = v.Loop();
        Assert.InRange(loop.Temperature, 851.0, 1299.0);
        Assert.InRange(Math.Abs(loop.NetFlux), 0.0, 5.0); // steady state: what the radiator rejects equals the waste heat
        Assert.InRange(v.Last!.Parts["r1"].Value("rad.consumed"), -4010.0, -3990.0);
        Assert.Equal(100.0, v.State("r1", "reactor.integrity"), 6);
        Assert.True(c.Flag("Enabled"));
        // the core follows the loop
        Assert.InRange(v.State("r1", "reactor.core"), loop.Temperature - 2.0, loop.Temperature + 2.0);
    }

    [Fact]
    public void Heat_with_nowhere_to_go_damages_the_core_above_critical_and_a_lost_core_is_a_meltdown()
    {
        var v = new Vessel();
        var c = v.Add(" MODULE\n {\n name = ModuleSystemHeat\n volume = 50\n moduleID = reactor\n }\n" + ReactorHighMax, "r1", maxTemp: 100000.0, reactorTanks: true);
        c.Flags.Add("Enabled");
        c.Flags.Add("ManualControl");
        for (var i = 0; i < 40; i++)
            v.Invoke("r1", "ModuleSystemHeatFissionReactor", "SafetyUp"); // the safety shutdown out of the way
        v.Run(1.0);
        var steps = 0;
        while (v.State("r1", "reactor.integrity") >= 100.0 && steps++ < 4000)
            v.Run(0.5);
        Assert.True(v.State("r1", "reactor.core") > 1300.0, "the damage starts above the critical temperature");
        var integrity = v.State("r1", "reactor.integrity");
        Assert.True(integrity < 100.0, "the core takes damage above the critical temperature");
        // the damage rate is 0.008 % per second per K over critical
        var coreBefore = v.State("r1", "reactor.core");
        v.Run(0.5, 0.5);
        var rate = (integrity - v.State("r1", "reactor.integrity")) / 0.5;
        Assert.InRange(rate, 0.008 * (coreBefore - 1300.0) * 0.8, 0.008 * (v.State("r1", "reactor.core") - 1300.0) * 1.2);

        // keep burning until the core is gone
        for (var i = 0; i < 400 && v.State("r1", "reactor.integrity") > 0; i++)
            v.Run(10.0);
        Assert.Equal(0.0, v.State("r1", "reactor.integrity"), 9);
        Assert.False(v.Context("r1").Flag("Enabled"));
        Assert.Contains(v.Fields("r1", "ModuleSystemHeatFissionReactor"), f => f is { Name: "Status", Value: "Meltdown" });
        v.Run(5.0);
        Assert.Equal(0.0, v.Last!.Parts["r1"].Value("reactor.flux"), 9); // no heat from a lost core
        Assert.Equal(0.0, v.State("r1", "reactor.electric"), 9);
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Enable");
        Assert.False(v.Context("r1").Flag("Enabled")); // and no restart
    }

    [Fact]
    public void A_core_above_the_safety_temperature_shuts_the_reactor_down_without_meltdown()
    {
        var v = ManualReactor();
        for (var i = 0; i < 3; i++)
            v.Invoke("r1", "ModuleSystemHeatFissionReactor", "SafetyDown"); // 1300 K down to 1000 K, below where the radiator balances
        v.Run(300.0);
        Assert.False(v.Context("r1").Flag("Enabled"));
        Assert.Equal(100.0, v.State("r1", "reactor.integrity"), 9);
        Assert.Contains(v.Fields("r1", "ModuleSystemHeatFissionReactor"), f => f is { Name: "Status", Value: "Offline" });
    }

    [Fact]
    public void No_fuel_or_a_full_waste_tank_stops_the_reactor()
    {
        var empty = ManualReactor();
        empty.Context("r1").Tanks["EnrichedUranium"] = 0.0;
        empty.Run(2.0);
        Assert.False(empty.Context("r1").Flag("Enabled"));
        Assert.Equal(0.0, empty.State("r1", "reactor.electric"), 9);

        var full = ManualReactor();
        full.Context("r1").Tanks["DepletedFuel"] = 0.5;
        full.Run(2.0);
        Assert.False(full.Context("r1").Flag("Enabled"));
    }

    [Fact]
    public void Automatic_control_makes_what_the_pool_lacks_and_never_less_than_the_minimum_throttle()
    {
        var v = new Vessel();
        var c = v.Add(Loop + Reactor + Radiator, "r1", maxTemp: 2000.0, reactorTanks: true);
        c.Flags.Add("Enabled");
        c.Flags.Add("Cooling");
        v.PoolCapacity = 100000.0;
        v.PoolCharge = 100000.0; // full pool: only the minimum throttle (10 %)
        v.Run(60.0, 0.5);
        static double S(double t) => t * t * (3.0 - 2.0 * t);
        Assert.Equal(S(0.10) * 100.0, v.State("r1", "reactor.goal"), 6); // the minimum throttle's electricity over the full electricity, through the curve
        v.LoadPerSecond = 3000.0; // a load bigger than the reactor makes: the pool empties and the goal goes to the top
        v.Run(200.0, 0.5);
        Assert.Equal(100.0, v.State("r1", "reactor.goal"), 6);
        Assert.InRange(v.State("r1", "reactor.throttle"), 99.0, 100.0);
    }

    [Fact]
    public void Repair_adds_the_config_amount_only_when_the_reactor_is_off_and_cool()
    {
        var v = ManualReactor();
        v.Context("r1").Flags.Remove("Enabled");
        v.Run(1.0);
        v.Sim.State[HeatSimulation.StateKey("r1", "reactor.integrity")] = 40.0;
        v.Context("r1").Heat = null;
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Repair");
        Assert.Equal(65.0, v.State("r1", "reactor.integrity"), 9);
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Repair");
        Assert.Equal(75.0, v.State("r1", "reactor.integrity"), 9); // the maximum repair
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Repair");
        Assert.Equal(75.0, v.State("r1", "reactor.integrity"), 9);
        v.Sim.State[HeatSimulation.StateKey("r1", "reactor.integrity")] = 5.0; // too damaged
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Repair");
        Assert.Equal(5.0, v.State("r1", "reactor.integrity"), 9);
        v.Sim.State[HeatSimulation.StateKey("r1", "reactor.integrity")] = 40.0;
        v.Context("r1").Flags.Add("Enabled"); // running
        v.Invoke("r1", "ModuleSystemHeatFissionReactor", "Repair");
        Assert.Equal(40.0, v.State("r1", "reactor.integrity"), 9);
    }

    [Fact]
    public void Reactor_core_loop_and_sink_state_survives_an_export_and_import()
    {
        var v = new Vessel();
        var c = v.Add(Loop + Reactor + Radiator, "r1", maxTemp: 2000.0, reactorTanks: true);
        c.Flags.Add("Enabled");
        c.Flags.Add("ManualControl");
        c.Flags.Add("Cooling");
        v.Run(120.0);
        var saved = v.Sim.Export("r1");
        Assert.Contains(saved, p => p.Key == "reactor.core");
        Assert.Contains(saved, p => p.Key == "reactor.integrity" || p.Key == "reactor.throttle");
        Assert.Contains(saved, p => p.Key.StartsWith("member@", StringComparison.Ordinal)); // the loop temperature

        var fresh = new HeatSimulation();
        fresh.Import("r1", saved);
        foreach (var (key, value) in v.Sim.State.Where(kv => kv.Key.StartsWith("r1|", StringComparison.Ordinal)))
            Assert.Equal(value, fresh.State[key], 12);
        // the loaded vessel resumes from the saved loop temperature, not from 290 K
        var members = new List<HeatMember> { new("r1", "reactor", 0, 5.0, 2000.0) };
        var result = fresh.Step(members, new List<HeatDevice>(), 0.01, HeatLoopModel.SpaceTemperature);
        Assert.InRange(result.Loops[0].Temperature, v.Loop().Temperature - 20.0, v.Loop().Temperature + 5.0);
    }

    [Fact]
    public void A_loop_above_a_parts_limit_for_five_seconds_hands_the_part_to_the_overheat_rule()
    {
        var v = new Vessel();
        var c = v.Add(Loop + Reactor, "r1", maxTemp: 600.0, reactorTanks: true); // limit below the nominal temperature: the loop is over it at once
        c.Flags.Add("Enabled");
        c.Flags.Add("ManualControl");
        v.Run(120.0);
        Assert.Contains("r1", v.Destroyed);
        // a part with a high limit is not touched
        var safe = ManualReactor();
        safe.Run(60.0);
        Assert.Empty(safe.Destroyed);
    }

    [Fact]
    public void A_resource_animator_scalar_is_the_tank_fill_and_a_radiator_scalar_follows_the_loop_temperature()
    {
        var v = new Vessel();
        var c = v.Add(@" MODULE
 {
  name = ModuleSystemHeatFissionFuelContainer
  EngineerLevelForTransfer = 3
  ResourceNames = EnrichedUranium, DepletedFuel
 }
 MODULE
 {
  name = ModuleSystemHeatResourceAnimator
  ResourceName = EnrichedUranium
  ScalarModuleID = fuelColor
 }
 MODULE
 {
  name = ModuleSystemHeatResourceAnimator
  ResourceName = DepletedFuel
  ScalarModuleID = wasteColor
 }
", "fuel");
        c.Tanks["EnrichedUranium"] = 0.3;
        c.Capacities["EnrichedUranium"] = 1.0;
        c.Tanks["DepletedFuel"] = 0.5;
        c.Capacities["DepletedFuel"] = 1.0;
        var behaviours = ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse("PART\n{\n name = fuel\n mass = 1\n MODULE\n {\n name = ModuleSystemHeatResourceAnimator\n ResourceName = EnrichedUranium\n ScalarModuleID = fuelColor\n }\n MODULE\n {\n name = ModuleSystemHeatResourceAnimator\n ResourceName = DepletedFuel\n ScalarModuleID = wasteColor\n }\n}\n"));
        var goals = behaviours.OfType<IScalarModule>().SelectMany(m => m.Scalars(c)).ToDictionary(g => g.Id, g => g.Goal);
        Assert.Equal(0.3, goals["fuelColor"], 9);
        Assert.Equal(0.5, goals["wasteColor"], 9);
        Assert.Equal(2, behaviours.Select(b => b.ModuleName).Distinct().Count()); // two animators on one part are two modules

        // a radiator: 0 at the draper point, 1 at the animation's top
        var rad = ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse(@"PART
{
 name = rad
 mass = 1
 MODULE
 {
  name = ModuleSystemHeatRadiator
  moduleID = rad
  systemHeatModuleID = heat
  scalarModuleID = heat
  maxTempAnimation = 1400
  draperPoint = 650
  heatAnimationRate = 0.1
  temperatureCurve
  {
   key = 0 0
   key = 1000 100
  }
 }
}
")).OfType<IScalarModule>().Single();
        var ctx = new Ctx { PartInstanceId = "rad", PartMaxTemperature = 1500.0 };
        ctx.Flags.Add("Cooling");
        var readout = new HeatPartReadout();
        readout.LoopsByModule["heat"] = new HeatLoopResult(0, 1025.0, 850.0, 0.0, 5.0, 1500.0);
        ctx.Heat = readout;
        var goal = rad.Scalars(ctx).Single();
        Assert.Equal("heat", goal.Id);
        Assert.Equal((1025.0 - 650.0) / (1400.0 - 650.0), goal.Goal, 9);
        Assert.Equal(0.1, goal.RatePerSecond, 9);
        ctx.Flags.Remove("Cooling");
        Assert.Equal(0.0, rad.Scalars(ctx).Single().Goal, 9);
    }
}
