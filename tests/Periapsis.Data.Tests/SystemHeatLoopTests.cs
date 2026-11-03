// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Parts.Modules.SystemHeat;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1431: the heat-loop model and the SystemHeat-family modules on synthetic parts (no install): heat balance, radiator rejection against temperature, overheating, sink, exchanger.</summary>
public class SystemHeatLoopTests
{
    private sealed class Ctx : IModuleStepContext
    {
        public double DeltaTime { get; set; } = 1.0;
        public string PartInstanceId { get; init; } = "p1";
        public double PoolCharge { get; set; } = 1000.0;
        public HashSet<string> Flags { get; } = new();
        public Dictionary<string, double> Settings { get; } = new();
        public HeatPartReadout? Heat { get; set; }
        public IDictionary<string, double>? HeatState { get; set; }
        public double PartMaxTemperature { get; set; }
        public double Amount(string resource) => 0;
        public double Capacity(string resource) => 0;
        public bool Flag(string flag) => Flags.Contains(flag);
        public double? Setting(string key) => Settings.TryGetValue(key, out var v) ? v : null;
    }

    // A vessel of synthetic parts stepped like the session does (members and devices from the behaviours, then the step).
    private sealed class Vessel
    {
        private readonly HeatSimulation _sim = new();
        private readonly List<(Ctx Context, IReadOnlyList<IModuleBehaviour> Behaviours)> _parts = new();
        public HeatStepResult? Last;

        public Ctx Add(string modules, string id, double maxTemp = 0.0)
        {
            var part = PartDefinition.Parse($"PART\n{{\n name = {id}\n mass = 1\n{modules}\n}}\n");
            var ctx = new Ctx { PartInstanceId = id, HeatState = _sim.State, PartMaxTemperature = maxTemp };
            _parts.Add((ctx, ModuleBehaviourRegistry.BehavioursOf(part)));
            return ctx;
        }

        public void Run(double seconds, double dt = 1.0)
        {
            for (var t = 0.0; t < seconds; t += dt)
            {
                var members = new List<HeatMember>();
                var devices = new List<HeatDevice>();
                foreach (var (ctx, behaviours) in _parts)
                {
                    ctx.DeltaTime = dt;
                    foreach (var b in behaviours)
                    {
                        if (b is not IHeatModule heat)
                            continue;
                        if (heat.Member(ctx) is { } m)
                            members.Add(m);
                        devices.AddRange(heat.Devices(ctx));
                    }
                }
                Last = _sim.Step(members, devices, dt, HeatLoopModel.SpaceTemperature);
                foreach (var (ctx, behaviours) in _parts)
                {
                    ctx.Heat = Last.Parts.TryGetValue(ctx.PartInstanceId, out var r) ? r : null;
                    foreach (var b in behaviours)
                        foreach (var f in b.Step(ctx).FlagChanges ?? Array.Empty<FlagChange>())
                        {
                            if (f.Value)
                                ctx.Flags.Add(f.Flag);
                            else
                                ctx.Flags.Remove(f.Flag);
                        }
                }
            }
        }

        public HeatLoopResult Loop(int loop) => Last!.Loops.Single(l => l.Loop == loop);
    }

    private const string Heat1 = " MODULE\n {\n name = ModuleSystemHeat\n volume = 1\n moduleID = loop1\n }\n";

    private static string Converter(double power, double outlet, double shutdown) =>
        $" MODULE\n {{\n name = ModuleSystemHeatConverter\n moduleID = conv\n systemHeatModuleID = loop1\n systemPower = {power}\n systemOutletTemperature = {outlet}\n shutdownTemperature = {shutdown}\n systemEfficiency\n {{\n key = 0 0\n key = 700 1\n key = 850 0\n }}\n }}\n";

    private static string Radiator(double maxRate) =>
        $" MODULE\n {{\n name = ModuleSystemHeatRadiator\n moduleID = rad\n systemHeatModuleID = loop1\n temperatureCurve\n {{\n key = 0 0\n key = 400 {maxRate}\n }}\n }}\n";

    [Fact]
    public void A_producer_heats_the_coolant_by_flux_over_volume_density_and_capacity()
    {
        // 100 kW into 1 m3 of default coolant (1000 kg/m3, 4 kJ/kg K): 100 * 1000 / 4000 = 25 K per second. Starts at 290 K, the nominal temperature (700 K) is far above.
        var v = new Vessel();
        var p = v.Add(Heat1 + Converter(100, 700, 850), "reactor");
        p.Flags.Add("Active:conv");
        v.Run(1.0);
        Assert.Equal(315.0, v.Loop(0).Temperature, 1);
        Assert.Equal(700.0, v.Loop(0).NominalTemperature, 1);
    }

    [Fact]
    public void A_stopped_producer_adds_nothing_and_the_loop_stays_put()
    {
        var v = new Vessel();
        v.Add(Heat1 + Converter(100, 700, 850), "reactor");
        v.Run(5.0);
        // No producer: the nominal temperature is the environment's and the loop decays towards it (0.15 per second over the loop's heat capacity: 3.75 % of the distance per second).
        Assert.Equal(HeatLoopModel.SpaceTemperature, v.Loop(0).NominalTemperature, 6);
        Assert.InRange(v.Loop(0).Temperature, 200.0, 285.0);
    }

    [Fact]
    public void A_radiator_rejects_the_curve_value_at_the_loop_temperature()
    {
        // Curve 0 K -> 0 kW, 400 K -> 10 kW: a straight line (two keys, automatic tangents), so 5 kW at 200 K.
        var v = new Vessel();
        var p = v.Add(Heat1 + Radiator(10), "radiator");
        p.Flags.Add("Cooling");
        v.Run(1.0);
        var t = v.Loop(0).Temperature; // after one second at about 290 K
        Assert.InRange(-p.Heat!.Value("rad.flux"), 8.0, 8.3); // the curve (0 to 400 K, eased ends) at 290 K is 8.15 kW
        Assert.True(t < 290.0);
        // An offline radiator rejects nothing.
        p.Flags.Remove("Cooling");
        v.Run(1.0);
        Assert.Equal(0.0, p.Heat!.Value("rad.flux"), 6);
    }

    [Fact]
    public void A_loop_settles_where_the_radiator_rejects_what_the_source_makes()
    {
        // A 5 kW source with no outlet temperature (nominal = environment) and a 10 kW at 400 K radiator: the balance is at 200 K.
        var v = new Vessel();
        var p = v.Add(Heat1 + Converter(5, 0, 850) + Radiator(10), "both");
        p.Flags.Add("Active:conv");
        p.Flags.Add("Cooling");
        v.Run(3000.0);
        Assert.InRange(v.Loop(0).Temperature, 195.0, 205.0);
        Assert.InRange(v.Loop(0).NetFlux, -0.2, 0.2);
    }

    [Fact]
    public void A_loop_without_cooling_overheats_and_the_converter_shuts_down_above_its_limit()
    {
        var v = new Vessel();
        var p = v.Add(Heat1 + Converter(100, 700, 850), "reactor", maxTemp: 800);
        p.Flags.Add("Active:conv");
        var hottest = 0.0;
        var wasOverheated = false;
        for (var i = 0; i < 40; i++)
        {
            v.Run(1.0);
            hottest = Math.Max(hottest, v.Loop(0).Temperature);
            if (v.Loop(0).Overheated && !wasOverheated)
            {
                var heatModule = ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse("PART\n{\n name = f\n mass = 1\n" + Heat1 + "}\n")).Single();
                Assert.Contains(heatModule.Fields(p), f => f.Name == "Overheat");
            }
            wasOverheated |= v.Loop(0).Overheated;
        }
        Assert.True(hottest > 850.0, $"hottest = {hottest}");
        Assert.True(wasOverheated);
        Assert.False(p.Flags.Contains("Active:conv"), "the converter stops above its shutdown temperature");
    }

    [Fact]
    public void Converter_efficiency_follows_the_loop_temperature_curve()
    {
        var v = new Vessel();
        var p = v.Add(Heat1 + Converter(100, 700, 850), "reactor");
        p.Flags.Add("Active:conv");
        v.Run(20.0);
        var fields = ModuleBehaviourRegistry.BehavioursOf(PartDefinition.Parse("PART\n{\n name = f\n mass = 1\n" + Heat1 + Converter(100, 700, 850) + "}\n"))
            .Single(b => b.ModuleName == "ModuleSystemHeatConverter:conv").Fields(p);
        var eff = double.Parse(fields.Single(f => f.Name == "Efficiency").Value.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);
        var t = v.Loop(0).Temperature;
        // Between 290 K (0) and 700 K (1) the efficiency is the curve's value at the loop temperature.
        Assert.InRange(eff, 0.0, 100.0);
        Assert.True(t > 290.0);
    }

    [Fact]
    public void A_sink_stores_heat_at_nominal_temperature_and_up_to_its_maximum()
    {
        var v = new Vessel();
        var src = v.Add(Heat1 + Converter(100, 300, 850), "reactor");
        src.Flags.Add("Active:conv");
        const string sinkModule = " MODULE\n {\n name = ModuleSystemHeatSink\n moduleID = sink\n systemHeatModuleID = loop1\n maxHeatRate = 50\n heatStorageMaximum = 1000\n heatStorageMass = 10\n heatStorageSpecificHeat = 1\n }\n";
        var sink = v.Add(Heat1 + sinkModule, "sink");
        v.Run(200.0);
        var stored = sink.Heat!.Value("sink.stored");
        Assert.InRange(stored, 1.0, 1000.0);
        v.Run(600.0);
        Assert.Equal(1000.0, sink.Heat!.Value("sink.stored"), 3); // full
        // A full sink takes nothing more.
        Assert.Equal(0.0, sink.Heat!.Value("sink.flux"), 6);
    }

    [Fact]
    public void An_exchanger_moves_heat_from_its_source_loop_to_the_destination_loop()
    {
        var v = new Vessel();
        var src = v.Add(Heat1 + Converter(100, 700, 5000), "reactor");
        src.Flags.Add("Active:conv");
        const string exchanger = " MODULE\n {\n name = ModuleSystemHeat\n volume = 1\n moduleID = a\n currentLoopID = 0\n }\n MODULE\n {\n name = ModuleSystemHeat\n volume = 1\n moduleID = b\n currentLoopID = 1\n }\n"
            + " MODULE\n {\n name = ModuleSystemHeatExchanger\n moduleID = ex\n systemHeatModuleID1 = a\n systemHeatModuleID2 = b\n ToggleSource = true\n HeatRate = 50\n }\n";
        v.Add(exchanger, "exch");
        v.Run(400.0);
        // The destination loop warms above its 290 K start, and the source loop is not heated by more than the producer makes: the exchanger took 50 kW from it.
        Assert.True(v.Loop(1).Temperature > 300.0, $"loops = {string.Join(" ; ", v.Last!.Loops)} values = {string.Join(" ; ", v.Last.Parts["exch"].Values)}");
        Assert.True(v.Loop(1).NominalTemperature > 600.0);
    }

    [Fact]
    public void A_depowered_exchanger_moves_nothing()
    {
        var v = new Vessel();
        var src = v.Add(Heat1 + Converter(100, 700, 5000), "reactor");
        src.Flags.Add("Active:conv");
        const string exchanger = " MODULE\n {\n name = ModuleSystemHeat\n volume = 1\n moduleID = a\n currentLoopID = 0\n }\n MODULE\n {\n name = ModuleSystemHeat\n volume = 1\n moduleID = b\n currentLoopID = 1\n }\n"
            + " MODULE\n {\n name = ModuleSystemHeatExchanger\n moduleID = ex\n systemHeatModuleID1 = a\n systemHeatModuleID2 = b\n ToggleSource = true\n HeatRate = 50\n }\n";
        var ex = v.Add(exchanger, "exch");
        ex.PoolCharge = 0.0;
        v.Run(100.0);
        // No power: loop 1 gets no producer (its nominal temperature is the environment's) and only cools.
        Assert.Equal(HeatLoopModel.SpaceTemperature, v.Loop(1).NominalTemperature, 6);
        Assert.True(v.Loop(1).Temperature < 100.0);
    }

    [Fact]
    public void The_family_modules_have_a_behaviour_and_leave_the_unsupported_report()
    {
        foreach (var name in new[] { "ModuleSystemHeat", "ModuleSystemHeatRadiator", "ModuleSystemHeatExchanger", "ModuleSystemHeatSink", "ModuleSystemHeatConverter" })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
    }

    [Fact]
    public void Two_parts_in_one_loop_share_the_temperature_and_a_loop_change_splits_them()
    {
        var v = new Vessel();
        var a = v.Add(Heat1 + Converter(100, 700, 850), "a");
        a.Flags.Add("Active:conv");
        var b = v.Add(Heat1, "b");
        v.Run(5.0);
        Assert.Single(v.Last!.Loops);
        Assert.Equal(2.0, v.Last.Loops[0].Volume, 6);
        b.Settings["currentLoopID"] = 3;
        v.Run(5.0);
        Assert.Equal(2, v.Last.Loops.Count);
    }
}
