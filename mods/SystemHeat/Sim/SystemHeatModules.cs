// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Parts.Modules.SystemHeat;
using Periapsis.Sim.Curves;

namespace Periapsis.Mod.SystemHeat;

/// <summary>
/// The plugin modules of the SystemHeat family that have a behaviour through the registry (plan 1431, F8 of plan 1387, <b>[P]</b>): <c>ModuleSystemHeat</c> (a coolant volume in a loop),
/// <c>ModuleSystemHeatRadiator</c>, <c>ModuleSystemHeatExchanger</c>, <c>ModuleSystemHeatSink</c> and <c>ModuleSystemHeatConverter</c> (heat only). The loop model is
/// <see cref="HeatLoopModel"/>; the vessel's step is <see cref="HeatSimulation"/>. Sources: the mod's published code (MIT), https://github.com/KSPModStewards/SystemHeat,
/// <c>Source/Modules/*.cs</c>, read as text on 2026-11-03. The reactor, fuel container and engine modules of the same mod are the next plan (F9) and plug in as <see cref="HeatDevice"/>s.
/// </summary>
public static class SystemHeatModules
{
    /// <summary>All definitions of this family.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new HeatModuleDefinition(), new RadiatorDefinition(), new ExchangerDefinition(), new SinkDefinition(), new ConverterDefinition(),
    };

    internal static string Id(ConfigNode module, string key, string fallback) => ModuleBehaviourRegistry.Text(module, key) ?? fallback;

    internal static HermiteCurve? Curve(ConfigNode module, string name)
    {
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, name, StringComparison.Ordinal))
                continue;
            try
            {
                var keys = CurveNode.Parse(child);
                return keys.Count == 0 ? null : new HermiteCurve(keys);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
        return null;
    }

    internal static double Eval(HermiteCurve? curve, double x) => curve?.Evaluate(x) ?? 0.0;

    internal static string Kw(double kw) => kw.ToString("0.##", CultureInfo.InvariantCulture) + " kW";

    internal static string Kelvin(double k) => k.ToString("0.#", CultureInfo.InvariantCulture) + " K";

    internal static double Setting(IModuleStepContext c, string key, double configured) => c.Setting(key) ?? configured;

    internal static ModuleField[] LoopFields(IModuleStepContext c, string heatModuleId)
    {
        if (c.Heat?.Loop(heatModuleId) is not { } loop)
            return new[] { new ModuleField("LoopTemperature", "Loop temperature", "-") };
        var list = new List<ModuleField>
        {
            new("Loop", "Loop", loop.Loop.ToString(CultureInfo.InvariantCulture)),
            new("LoopTemperature", "Loop temperature", Kelvin(loop.Temperature) + " / " + Kelvin(loop.NominalTemperature)),
            new("LoopFlux", "Loop net flux", Kw(loop.NetFlux)),
        };
        if (loop.Overheated)
            list.Add(new ModuleField("Overheat", "Warning", "Loop above the part's maximum temperature"));
        return list.ToArray();
    }

    private abstract class Base : IModuleBehaviour, IHeatModule
    {
        public abstract string ModuleName { get; }
        public virtual ModuleStepOutput Step(IModuleStepContext context) => ModuleStepOutput.None;
        public abstract IReadOnlyList<ModuleField> Fields(IModuleStepContext context);
        public virtual IReadOnlyList<ModuleAction> Actions => Array.Empty<ModuleAction>();
        public virtual IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();
        public virtual IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext context) => Array.Empty<SettingChange>();
        public virtual HeatMember? Member(IModuleStepContext context) => null;
        public virtual IReadOnlyList<HeatDevice> Devices(IModuleStepContext context) => Array.Empty<HeatDevice>();
    }

    // ---- ModuleSystemHeat ----

    private sealed class HeatModuleDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeat";
        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
            Id(module, "moduleID", "heatModule"), ModuleBehaviourRegistry.Number(module, "volume", 10.0),
            (int)ModuleBehaviourRegistry.Number(module, "currentLoopID", 0.0), module.GetValues("currentLoopID").Count == 0);

        private sealed class Instance : Base
        {
            private const string LoopKey = "currentLoopID";
            private readonly string _id;
            private readonly double _volume;
            private readonly int _loop;
            private readonly bool _changeable;

            public Instance(string id, double volume, int loop, bool changeable)
            {
                _id = id;
                _volume = volume;
                _loop = loop;
                _changeable = changeable;
            }

            public override string ModuleName => "ModuleSystemHeat";

            private int LoopOf(IModuleStepContext c) => _changeable ? (int)Math.Round(Setting(c, LoopKey, _loop)) : _loop;

            public override HeatMember? Member(IModuleStepContext c) => new(c.PartInstanceId, _id, LoopOf(c), _volume, c.PartMaxTemperature);

            public override IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var fields = new List<ModuleField>(LoopFields(c, _id));
                fields.Add(new ModuleField("Volume", "Coolant volume", _volume.ToString("0.##", CultureInfo.InvariantCulture) + " m3"));
                if (c.Heat is null)
                    fields.Insert(0, new ModuleField("Loop", "Loop", LoopOf(c).ToString(CultureInfo.InvariantCulture)));
                return fields;
            }

            public override IReadOnlyList<ModuleAction> Actions { get; } = new[] { new ModuleAction("NextLoop", "Next loop"), new ModuleAction("PreviousLoop", "Previous loop") };

            public override IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext c)
            {
                if (!_changeable)
                    return Array.Empty<SettingChange>();
                var loop = LoopOf(c);
                return actionId switch
                {
                    "NextLoop" => new[] { new SettingChange(LoopKey, (loop + 1) % 10) },
                    "PreviousLoop" => new[] { new SettingChange(LoopKey, (loop + 9) % 10) },
                    _ => Array.Empty<SettingChange>(),
                };
            }
        }
    }

    // ---- ModuleSystemHeatRadiator ----

    private sealed class RadiatorDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatRadiator";
        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(Id(module, "moduleID", "radiator"), Id(module, "systemHeatModuleID", ""), Curve(module, "temperatureCurve"),
            Id(module, "scalarModuleID", ""), ModuleBehaviourRegistry.Number(module, "draperPoint", 650.0), ModuleBehaviourRegistry.Number(module, "maxTempAnimation", -1.0),
            ModuleBehaviourRegistry.Number(module, "heatAnimationRate", 0.1));

        private sealed class Instance : Base, IScalarModule
        {
            private readonly string _id, _link, _scalarId;
            private readonly HermiteCurve? _curve;
            private readonly double _curveMax, _draper, _maxAnimation, _animationRate;

            public Instance(string id, string link, HermiteCurve? curve, string scalarId, double draper, double maxAnimation, double animationRate)
            {
                _id = id;
                _link = link;
                _curve = curve;
                _curveMax = curve is { Keyframes.Count: > 0 } ? curve.Evaluate(curve.Keyframes[curve.Keyframes.Count - 1].Time) : 0.0;
                _scalarId = scalarId;
                _draper = draper;
                _maxAnimation = maxAnimation;
                _animationRate = animationRate;
            }

            public override string ModuleName => "ModuleSystemHeatRadiator";

            // Plan 1440, the published rule: while cooling, the linked colour animator's goal is the loop temperature between the draper point and the animation's top (the part's maxTemp when the
            // config gives none); switched off it goes to 0. The scalar moves at heatAnimationRate per second.
            public IReadOnlyList<ScalarGoal> Scalars(IModuleStepContext c)
            {
                if (_scalarId.Length == 0)
                    return Array.Empty<ScalarGoal>();
                var top = (_maxAnimation > 0 ? _maxAnimation : c.PartMaxTemperature) - _draper;
                var goal = c.Flag("Cooling") && c.Heat?.Loop(_link) is { } loop && top > 0 ? Math.Clamp((loop.Temperature - _draper) / top, 0.0, 1.0) : 0.0;
                return new[] { new ScalarGoal(_scalarId, goal, _animationRate) };
            }

            public override IReadOnlyList<HeatDevice> Devices(IModuleStepContext c) =>
                new HeatDevice[] { new Device(c.PartInstanceId, _link, _id, _curve, c.Flag("Cooling")) };

            public override IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var cooling = c.Flag("Cooling");
                var flux = c.Heat?.Value(_id + ".flux") ?? 0.0;
                var fields = new List<ModuleField>
                {
                    new("Status", "Radiator", cooling ? "Active" : "Offline"),
                    new("Rejection", "Heat rejection", cooling ? Kw(-flux) : "-"),
                };
                if (cooling && _curveMax > 0)
                    fields.Add(new ModuleField("Efficiency", "Efficiency", (-flux / _curveMax * 100.0).ToString("0", CultureInfo.InvariantCulture) + "%"));
                fields.AddRange(LoopFields(c, _link));
                return fields;
            }

            public override IReadOnlyList<ModuleAction> Actions { get; } = new[] { new ModuleAction("Activate", "Activate radiator"), new ModuleAction("Shutdown", "Shutdown radiator") };

            public override IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
            {
                "Activate" => new[] { new FlagChange("Cooling", true) },
                "Shutdown" => new[] { new FlagChange("Cooling", false) },
                _ => Array.Empty<FlagChange>(),
            };
        }

        private sealed class Device : HeatDevice
        {
            private readonly HermiteCurve? _curve;
            private readonly bool _on;

            public Device(string partId, string link, string key, HermiteCurve? curve, bool on) : base(partId, link)
            {
                Key = key;
                _curve = curve;
                _on = on;
            }

            // The published rule: the rejected flux is the curve at the loop temperature (vacuum; convection to an atmosphere is not modelled).
            public override double Flux(double loopTemperature) => _on ? -Math.Max(0.0, Eval(_curve, loopTemperature)) : 0.0;
        }
    }

    // ---- ModuleSystemHeatExchanger ----

    private sealed class ExchangerDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatExchanger";

        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
            Id(module, "moduleID", "exchanger"), Id(module, "systemHeatModuleID1", ""), Id(module, "systemHeatModuleID2", ""),
            ModuleBehaviourRegistry.Bool(module, "ToggleSource", false), ModuleBehaviourRegistry.Number(module, "HeatRate", 0.0),
            // The mod's field is spelled OutletAdjustement in code and OutletAdjustment in the configs: both are read.
            module.GetValues("OutletAdjustment").Count > 0 ? ModuleBehaviourRegistry.Number(module, "OutletAdjustment", 0.0) : ModuleBehaviourRegistry.Number(module, "OutletAdjustement", 0.0),
            Curve(module, "temperatureDeltaHeatCurve"), Curve(module, "temperatureDeltaCostCurve"), Curve(module, "heatFlowCostCurve"));

        private sealed class Instance : Base
        {
            private readonly string _id, _id1, _id2;
            private readonly bool _toggle;
            private readonly double _rate, _adjust;
            private readonly HermiteCurve? _heat, _deltaCost, _flowCost;

            public Instance(string id, string id1, string id2, bool toggle, double rate, double adjust, HermiteCurve? heat, HermiteCurve? deltaCost, HermiteCurve? flowCost)
            {
                _id = id;
                _id1 = id1;
                _id2 = id2;
                _toggle = toggle;
                _rate = rate;
                _adjust = adjust;
                _heat = heat;
                _deltaCost = deltaCost;
                _flowCost = flowCost;
            }

            public override string ModuleName => "ModuleSystemHeatExchanger";

            private double Rate(IModuleStepContext c) => Math.Clamp(Setting(c, "HeatRate", _rate), 0.0, 2000.0);
            private double Adjust(IModuleStepContext c) => Math.Clamp(Setting(c, "OutletAdjustment", _adjust), -1000.0, 1000.0);
            private bool Source1(IModuleStepContext c) => _toggle ^ c.Flag("SwapSource");

            public override IReadOnlyList<HeatDevice> Devices(IModuleStepContext c)
            {
                if (c.Flag("Disabled"))
                    return Array.Empty<HeatDevice>();
                var rate = Rate(c);
                var adjust = Adjust(c);
                var link = new Link();
                var (src, dst) = Source1(c) ? (_id1, _id2) : (_id2, _id1);
                var cost = Eval(_deltaCost, adjust) + Eval(_flowCost, rate);
                var powered = c.PoolCharge > 1e-10 || c.HeatState is null;
                var state = c.HeatState;
                return new HeatDevice[]
                {
                    new SourceDevice(c.PartInstanceId, src, _id, link, rate, powered, powered ? cost : 0.0, state, HeatSimulation.StateKey(c.PartInstanceId, _id + ".srcNominal")),
                    new DestinationDevice(c.PartInstanceId, dst, _id, link, rate, adjust, Eval(_heat, adjust), powered, state, HeatSimulation.StateKey(c.PartInstanceId, _id + ".srcNominal")),
                };
            }

            public override IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var fields = new List<ModuleField>
                {
                    new("Status", "Exchanger", c.Flag("Disabled") ? "Disabled" : "Enabled"),
                    new("HeatRate", "Heat rate", Kw(Rate(c))),
                    new("Outlet", "Outlet adjustment", Adjust(c).ToString("0", CultureInfo.InvariantCulture) + " K"),
                    new("Transfer", "Heat moved", Kw(-(c.Heat?.Value(_id + ".src.consumed") ?? 0.0))),
                    new("Direction", "Direction", Source1(c) ? "Loop 1 to loop 2" : "Loop 2 to loop 1"),
                };
                fields.AddRange(LoopFields(c, Source1(c) ? _id1 : _id2));
                return fields;
            }

            public override IReadOnlyList<ModuleAction> Actions { get; } = new[]
            {
                new ModuleAction("Enable", "Enable exchanger"), new ModuleAction("Disable", "Disable exchanger"), new ModuleAction("Swap", "Swap direction"),
                new ModuleAction("RateUp", "Heat rate +100"), new ModuleAction("RateDown", "Heat rate -100"),
                new ModuleAction("OutletUp", "Outlet +25"), new ModuleAction("OutletDown", "Outlet -25"),
            };

            public override IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
            {
                "Enable" => new[] { new FlagChange("Disabled", false) },
                "Disable" => new[] { new FlagChange("Disabled", true) },
                "Swap" => new[] { new FlagChange("SwapSource", !c.Flag("SwapSource")) },
                _ => Array.Empty<FlagChange>(),
            };

            public override IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext c) => actionId switch
            {
                "RateUp" => new[] { new SettingChange("HeatRate", Math.Min(2000.0, Rate(c) + 100.0)) },
                "RateDown" => new[] { new SettingChange("HeatRate", Math.Max(0.0, Rate(c) - 100.0)) },
                "OutletUp" => new[] { new SettingChange("OutletAdjustment", Math.Min(1000.0, Adjust(c) + 25.0)) },
                "OutletDown" => new[] { new SettingChange("OutletAdjustment", Math.Max(-1000.0, Adjust(c) - 25.0)) },
                _ => Array.Empty<SettingChange>(),
            };
        }

        // What the source side took from its loop in the last iteration, and the source loop's nominal temperature: the destination side gives that much (capped by the rate).
        private sealed class Link
        {
            public double SourceConsumed; // kW, positive
        }

        private sealed class SourceDevice : HeatDevice
        {
            private readonly Link _link;
            private readonly double _rate, _ec;
            private readonly bool _powered;
            private readonly IDictionary<string, double>? _state;
            private readonly string _nominalKey;

            public SourceDevice(string partId, string linked, string key, Link link, double rate, bool powered, double ec, IDictionary<string, double>? state, string nominalKey)
                : base(partId, linked)
            {
                Key = key + ".src";
                _link = link;
                _rate = rate;
                _powered = powered;
                _ec = ec;
                _state = state;
                _nominalKey = nominalKey;
            }

            public override double EcDrawRate => _ec;
            public override double Flux(double loopTemperature) => _powered ? -_rate : 0.0;

            public override void Consumed(double consumedFlux, double dt, double loopTemperature, double nominalTemperature)
            {
                _link.SourceConsumed = -consumedFlux;
                if (_state is not null)
                    _state[_nominalKey] = nominalTemperature;
            }
        }

        private sealed class DestinationDevice : HeatDevice
        {
            private readonly Link _link;
            private readonly double _rate, _adjust, _delta;
            private readonly bool _powered;
            private readonly IDictionary<string, double>? _state;
            private readonly string _nominalKey;
            private double _outlet;

            public DestinationDevice(string partId, string linked, string key, Link link, double rate, double adjust, double delta, bool powered, IDictionary<string, double>? state, string nominalKey)
                : base(partId, linked)
            {
                Key = key + ".dst";
                _link = link;
                _rate = rate;
                _adjust = adjust;
                _delta = delta;
                _powered = powered;
                _state = state;
                _nominalKey = nominalKey;
                // Source loop's nominal temperature from the last step (the loops are stepped one after the other, so the source's value of this very step is not known yet).
                var nominal = state is not null && state.TryGetValue(nominalKey, out var n) ? n : 0.0;
                _outlet = Math.Max(0.0, nominal + adjust);
            }

            public override double OutletTemperature => _powered ? _outlet : 0.0;

            public override double Flux(double loopTemperature)
            {
                if (!_powered || _rate <= 0 || loopTemperature > _outlet * 1.5)
                    return 0.0;
                return Math.Min(_link.SourceConsumed, _rate) + _delta;
            }
        }
    }

    // ---- ModuleSystemHeatSink ----

    private sealed class SinkDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatSink";

        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
            Id(module, "moduleID", "sink"), Id(module, "systemHeatModuleID", ""), ModuleBehaviourRegistry.Number(module, "maxHeatRate", 500.0),
            ModuleBehaviourRegistry.Number(module, "heatStorageMaximum", 5000.0), ModuleBehaviourRegistry.Number(module, "heatStorageMass", 5.0),
            ModuleBehaviourRegistry.Number(module, "heatStorageSpecificHeat", 1.26));

        private sealed class Instance : Base
        {
            private readonly string _id, _link;
            private readonly double _maxRate, _max, _mass, _c;

            public Instance(string id, string link, double maxRate, double max, double mass, double c)
            {
                _id = id;
                _link = link;
                _maxRate = maxRate;
                _max = max;
                _mass = mass;
                _c = c;
            }

            public override string ModuleName => "ModuleSystemHeatSink";

            public override IReadOnlyList<HeatDevice> Devices(IModuleStepContext c) =>
                new HeatDevice[] { new Device(c.PartInstanceId, _link, _id, _maxRate, _max, _mass, _c, c.Flag("Dump"), c.HeatState ?? new Dictionary<string, double>()) };

            public override IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var stored = c.Heat?.Value(_id + ".stored") ?? 0.0;
                var fields = new List<ModuleField>
                {
                    new("Mode", "Sink", c.Flag("Dump") ? "Dumping" : "Storing"),
                    new("Stored", "Heat stored", stored.ToString("0", CultureInfo.InvariantCulture) + " / " + _max.ToString("0", CultureInfo.InvariantCulture) + " kJ"),
                    new("StoredPercent", "Sink full", (_max > 0 ? stored / _max * 100.0 : 0.0).ToString("0", CultureInfo.InvariantCulture) + "%"),
                    new("Rate", "Heat taken", Kw(-(c.Heat?.Value(_id + ".consumed") ?? 0.0)) + " of " + Kw(_maxRate)),
                };
                fields.AddRange(LoopFields(c, _link));
                return fields;
            }

            public override IReadOnlyList<ModuleAction> Actions { get; } = new[] { new ModuleAction("Store", "Store heat"), new ModuleAction("Dump", "Dump heat") };

            public override IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
            {
                "Store" => new[] { new FlagChange("Dump", false) },
                "Dump" => new[] { new FlagChange("Dump", true) },
                _ => Array.Empty<FlagChange>(),
            };
        }

        private sealed class Device : HeatDevice
        {
            private readonly double _maxRate, _max, _capacity;
            private readonly bool _dump;
            private readonly IDictionary<string, double> _state;
            private readonly string _storedKey, _tempKey;

            public Device(string partId, string link, string key, double maxRate, double max, double mass, double c, bool dump, IDictionary<string, double> state) : base(partId, link)
            {
                Key = key;
                _maxRate = maxRate;
                _max = max;
                _capacity = Math.Max(1e-9, mass * c);
                _dump = dump;
                _state = state;
                _storedKey = HeatSimulation.StateKey(partId, key + ".stored");
                _tempKey = HeatSimulation.StateKey(partId, key + ".temperature");
            }

            private double Stored => _state.TryGetValue(_storedKey, out var v) ? v : 0.0;

            public override double OutletTemperature => _dump && Stored > 0 ? (_state.TryGetValue(_tempKey, out var t) ? t : 0.0) : 0.0;

            public override double Flux(double loopTemperature)
            {
                if (!_dump)
                    return Stored < _max ? -_maxRate : 0.0;
                return Stored > 0 ? _maxRate : 0.0;
            }

            public override void Consumed(double consumedFlux, double dt, double loopTemperature, double nominalTemperature)
            {
                var stored = Stored;
                var t = _state.TryGetValue(_tempKey, out var tv) ? tv : 0.0;
                if (!_dump)
                {
                    // The published rule: heat is stored only while the loop is at or above its nominal temperature.
                    if (stored < _max && loopTemperature >= nominalTemperature)
                    {
                        var q = -consumedFlux * dt;
                        stored = Math.Min(_max, stored + q);
                        t = Math.Clamp(t + q / _capacity, 0.0, 5000.0);
                    }
                }
                else if (stored > 0)
                {
                    var q = _maxRate * dt;
                    stored = Math.Max(0.0, stored - q);
                    t = Math.Max(0.0, t - q / _capacity);
                }
                _state[_storedKey] = stored;
                _state[_tempKey] = t;
            }

            public override void Publish(IDictionary<string, double> values)
            {
                base.Publish(values);
                values[Key + ".stored"] = Stored;
            }
        }
    }

    // ---- ModuleSystemHeatConverter (the heat side only) ----

    private sealed class ConverterDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatConverter";

        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(
            Id(module, "moduleID", "converter"), Id(module, "systemHeatModuleID", ""), ModuleBehaviourRegistry.Number(module, "systemPower", 0.0),
            ModuleBehaviourRegistry.Number(module, "systemOutletTemperature", 1000.0), ModuleBehaviourRegistry.Number(module, "shutdownTemperature", 1000.0),
            ModuleBehaviourRegistry.Bool(module, "GeneratesHeat", true), Curve(module, "systemEfficiency"));

        private sealed class Instance : Base
        {
            private readonly string _id, _link;
            private readonly double _power, _outlet, _shutdown;
            private readonly bool _generates;
            private readonly HermiteCurve? _efficiency;

            public Instance(string id, string link, double power, double outlet, double shutdown, bool generates, HermiteCurve? efficiency)
            {
                _id = id;
                _link = link;
                _power = power;
                _outlet = outlet;
                _shutdown = shutdown;
                _generates = generates;
                _efficiency = efficiency;
            }

            // A part may carry several converters (the recycler has five): the id makes each its own module for the switch map, the part window and the actions.
            public override string ModuleName => "ModuleSystemHeatConverter:" + _id;

            private string FlagName => "Active:" + _id;

            public override IReadOnlyList<HeatDevice> Devices(IModuleStepContext c) =>
                new HeatDevice[] { new Device(c.PartInstanceId, _link, _id, c.Flag(FlagName) && _generates ? _power : 0.0, _outlet) };

            // The published rule: the converter stops when its loop is above the shutdown temperature.
            public override ModuleStepOutput Step(IModuleStepContext c) =>
                c.Flag(FlagName) && c.Heat?.Loop(_link) is { } loop && loop.Temperature > _shutdown
                    ? new ModuleStepOutput(FlagChanges: new[] { new FlagChange(FlagName, false) })
                    : ModuleStepOutput.None;

            public override IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var loop = c.Heat?.Loop(_link);
                var fields = new List<ModuleField>
                {
                    new("Status", "Converter heat", c.Flag(FlagName) ? "Active" : "Stopped"),
                    new("Power", "Heat generated", Kw(c.Flag(FlagName) && _generates ? _power : 0.0)),
                    new("Outlet", "Outlet temperature", Kelvin(_outlet)),
                    new("Shutdown", "Shutdown temperature", Kelvin(_shutdown)),
                };
                if (loop is { } l)
                    fields.Add(new ModuleField("Efficiency", "Loop efficiency", (Eval(_efficiency, l.Temperature) * 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%"));
                fields.AddRange(LoopFields(c, _link));
                return fields;
            }

            public override IReadOnlyList<ModuleAction> Actions { get; } = new[] { new ModuleAction("Start", "Start converter heat"), new ModuleAction("Stop", "Stop converter heat") };

            public override IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c) => actionId switch
            {
                "Start" => new[] { new FlagChange(FlagName, true) },
                "Stop" => new[] { new FlagChange(FlagName, false) },
                _ => Array.Empty<FlagChange>(),
            };
        }

        private sealed class Device : HeatDevice
        {
            private readonly double _power, _outlet;

            public Device(string partId, string link, string key, double power, double outlet) : base(partId, link)
            {
                Key = key;
                _power = power;
                _outlet = outlet;
            }

            public override double OutletTemperature => _power > 0 ? _outlet : 0.0;
            public override double Flux(double loopTemperature) => _power;
        }
    }
}
