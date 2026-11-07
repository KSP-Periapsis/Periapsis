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
/// The fission modules of the SystemHeat family (plan 1440, F9 of plan 1387, <b>[P]</b>): <c>ModuleSystemHeatFissionReactor</c>, <c>ModuleSystemHeatFissionFuelContainer</c> and
/// <c>ModuleSystemHeatResourceAnimator</c>. Sources: the mod's published code (MIT), https://github.com/KSPModStewards/SystemHeat, <c>Source/Modules/ModuleSystemHeatFissionReactor.cs</c>,
/// <c>ModuleSystemHeatFissionFuelHandler.cs</c>, <c>ModuleSystemHeatResourceAnimator.cs</c>, read as text on 2026-11-03; keys from the shipped configs of the modded copy. No binary was opened.
/// <para>
/// <b>Reactor.</b> Heat made is <c>HeatGeneration(throttle) x (1 - efficiency) x integrity</c> kW (the share that is not electricity), put into the part's loop as a producer at
/// <c>NominalTemperature</c> while enabled; efficiency is the config's or <c>ElectricalGeneration(100) / HeatGeneration(100)</c>. The core temperature follows the loop's (response 0.25 per second);
/// above <c>CriticalTemperature</c> the core integrity falls by <c>CoreDamageRate x excess x dt</c> percent, at 0 the core is lost (a meltdown: no heat, no power, no restart). Above the safety
/// override temperature the reactor shuts itself down. The throttle (percent) moves toward its goal at <c>ThrottleIncreaseRate</c> / <c>ThrottleDecreaseRate</c> per second; in automatic control
/// the goal is what the vessel's charge pool lacks (1.05 times, at least <c>MinimumThrottle</c>), in manual control the player's slider. Fuel: each <c>INPUT_RESOURCE</c> is taken from the part
/// itself at <c>Ratio x goal throttle</c> per second and each <c>OUTPUT_RESOURCE</c> added; no fuel or a full waste tank shuts the reactor down. Electricity is
/// <c>ElectricalGeneration(throttle)</c> kW while the fuel holds. Repair (reactor off, loop at most <c>MaxTempForRepair</c>, integrity above the minimum and below the maximum) adds
/// <c>RepairAmountPerKit</c> percent.
/// </para>
/// <para>
/// <b>Gaps, stated.</b> The mod averages the pool's need over 10 physics steps; the sim uses the step's own need. The core's approach to the loop temperature is exponential instead of the mod's
/// linear per-step blend (same rate, stable at any step). The mod's hibernate-on-warp, its catch-up on load and its engineer-level and repair-kit gate for repairs are not modelled (a repair is a part-window action
/// of the controlled vessel). A lost core is shown as a meltdown and the part stays (the published code destroys nothing). Reactors in the editor are not stepped.
/// </para>
/// </summary>
public static class ReactorModules
{
    /// <summary>All definitions of this family.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[]
    {
        new ReactorDefinition(), new FuelContainerDefinition(), new ResourceAnimatorDefinition(),
    };

    /// <summary>The module name of the reactor.</summary>
    public const string ReactorModuleName = "ModuleSystemHeatFissionReactor";

    /// <summary>A resource line of a reactor: name and units per second at full throttle.</summary>
    private readonly record struct Ratio(string Resource, double PerSecond);

    private static IReadOnlyList<Ratio> Ratios(ConfigNode module, string nodeName)
    {
        var list = new List<Ratio>();
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, nodeName, StringComparison.Ordinal))
                continue;
            var name = ModuleBehaviourRegistry.Text(child, "ResourceName");
            if (name is null)
                continue;
            list.Add(new Ratio(name, ModuleBehaviourRegistry.Number(child, "Ratio", 1.0)));
        }
        return list;
    }

    // ---- ModuleSystemHeatFissionReactor ----

    private sealed class ReactorDefinition : ModuleBehaviourDefinition
    {
        public override string Name => ReactorModuleName;

        public override IModuleBehaviour? Create(ConfigNode module)
        {
            var heat = SystemHeatModules.Curve(module, "HeatGeneration");
            var elec = SystemHeatModules.Curve(module, "ElectricalGeneration");
            var generates = ModuleBehaviourRegistry.Bool(module, "GeneratesElectricity", true);
            var efficiency = ModuleBehaviourRegistry.Number(module, "Efficiency", -1.0);
            if (efficiency < 0)
            {
                var heatFull = SystemHeatModules.Eval(heat, 100.0);
                efficiency = generates && heatFull > 0 ? SystemHeatModules.Eval(elec, 100.0) / heatFull : 0.0;
            }
            return new Instance(new Config
            {
                Id = SystemHeatModules.Id(module, "moduleID", "reactor"),
                Link = SystemHeatModules.Id(module, "systemHeatModuleID", ""),
                Heat = heat,
                Electric = elec,
                Generates = generates,
                Efficiency = efficiency,
                Nominal = ModuleBehaviourRegistry.Number(module, "NominalTemperature", 900.0),
                Critical = ModuleBehaviourRegistry.Number(module, "CriticalTemperature", 1400.0),
                Maximum = ModuleBehaviourRegistry.Number(module, "MaximumTemperature", 2000.0),
                DamageRate = ModuleBehaviourRegistry.Number(module, "CoreDamageRate", 0.005),
                CoreResponse = ModuleBehaviourRegistry.Number(module, "InternalCoreTemperatureResponseScale", 0.25),
                MinimumThrottle = ModuleBehaviourRegistry.Number(module, "MinimumThrottle", 25.0),
                IncreaseRate = ModuleBehaviourRegistry.Number(module, "ThrottleIncreaseRate", 1.0),
                DecreaseRate = ModuleBehaviourRegistry.Number(module, "ThrottleDecreaseRate", 1.0),
                RepairPerKit = ModuleBehaviourRegistry.Number(module, "RepairAmountPerKit", 25.0),
                RepairMax = ModuleBehaviourRegistry.Number(module, "MaxRepairPercent", 75.0),
                RepairMin = ModuleBehaviourRegistry.Number(module, "MinRepairPercent", 10.0),
                RepairMaxTemperature = ModuleBehaviourRegistry.Number(module, "MaxTempForRepair", 325.0),
                FuelName = ModuleBehaviourRegistry.Text(module, "FuelName") ?? "EnrichedUranium",
                Inputs = Ratios(module, "INPUT_RESOURCE"),
                Outputs = Ratios(module, "OUTPUT_RESOURCE"),
            });
        }
    }

    private sealed class Config
    {
        public string Id = "reactor", Link = "", FuelName = "EnrichedUranium";
        public HermiteCurve? Heat, Electric;
        public bool Generates;
        public double Efficiency, Nominal, Critical, Maximum, DamageRate, CoreResponse, MinimumThrottle, IncreaseRate, DecreaseRate;
        public double RepairPerKit, RepairMax, RepairMin, RepairMaxTemperature;
        public IReadOnlyList<Ratio> Inputs = Array.Empty<Ratio>(), Outputs = Array.Empty<Ratio>();
    }

    private sealed class Instance : IModuleBehaviour, IHeatModule
    {
        private const string Enabled = "Enabled", Manual = "ManualControl";
        private readonly Config _c;

        public Instance(Config config) => _c = config;

        public string ModuleName => ReactorModuleName;

        private string Key(string c, string name) => HeatSimulation.StateKey(c, _c.Id + "." + name);

        private static double Get(IDictionary<string, double>? state, string key, double fallback) => state is not null && state.TryGetValue(key, out var v) ? v : fallback;

        /// <summary>Core integrity, percent (100 for a new core).</summary>
        private double Integrity(IModuleStepContext c) => Get(c.HeatState, Key(c.PartInstanceId, "integrity"), 100.0);

        private double Throttle(IModuleStepContext c) => Get(c.HeatState, Key(c.PartInstanceId, "throttle"), 0.0);

        private double ManualThrottle(IModuleStepContext c) => Math.Clamp(Get(c.HeatState, Key(c.PartInstanceId, "manualThrottle"), 100.0), _c.MinimumThrottle, 100.0);

        private double Safety(IModuleStepContext c) => Math.Clamp(Get(c.HeatState, Key(c.PartInstanceId, "safety"), _c.Critical), 0.0, _c.Maximum);

        // ---- the step ----

        public ModuleStepOutput Step(IModuleStepContext c)
        {
            var state = c.HeatState;
            var dt = c.DeltaTime;
            if (state is null || dt <= 0)
                return ModuleStepOutput.None;
            var id = c.PartInstanceId;
            var enabled = c.Flag(Enabled);
            var integrity = Integrity(c);
            var flags = new List<FlagChange>();

            // Core temperature: follows the loop's (a part with no loop warms toward nominal while it runs).
            var coreKey = Key(id, "core");
            var loop = c.Heat?.Loop(_c.Link);
            var core = Get(state, coreKey, loop?.Temperature ?? HeatSimulation.InitialTemperature);
            var throttle = Throttle(c);
            var follow = loop is { } l ? l.Temperature : enabled ? _c.Nominal : HeatSimulation.InitialTemperature;
            var response = loop is null && enabled ? _c.CoreResponse * throttle / 100.0 : _c.CoreResponse;
            core += (follow - core) * (1.0 - Math.Exp(-response * dt));
            state[coreKey] = core;

            // Damage above the critical temperature; at zero the core is lost.
            var excess = core - _c.Critical;
            if (excess > 0 && integrity > 0)
                integrity = Math.Max(0.0, integrity - _c.DamageRate * excess * dt);
            state[Key(id, "integrity")] = integrity;
            var melted = integrity <= 0;
            if (melted && enabled)
            {
                flags.Add(new FlagChange(Enabled, false));
                enabled = false;
            }

            // Throttle toward its goal (a stopped reactor winds down).
            var goal = Get(state, Key(id, "goal"), 0.0);
            throttle = melted ? 0.0 : MoveTowards(throttle, enabled ? goal : 0.0, dt * (enabled ? _c.IncreaseRate : _c.DecreaseRate));
            state[Key(id, "throttle")] = throttle;

            var output = ModuleStepOutput.None;
            var burn = 0.0;
            var electric = 0.0;
            var fuelOk = true;
            if (enabled)
            {
                // Automatic control: make what the pool lacks (with 5 % margin), never below the minimum throttle, never above what the core can give.
                if (!c.Flag(Manual))
                {
                    var maxGen = SystemHeatModules.Eval(_c.Electric, 100.0) * integrity / 100.0;
                    var need = Math.Max(0.0, c.PoolCapacity - c.PoolCharge);
                    var minGen = SystemHeatModules.Eval(_c.Electric, _c.MinimumThrottle) * dt;
                    var wanted = Math.Max(minGen, Math.Min(maxGen * dt, need * 1.05));
                    goal = maxGen > 0 ? Math.Clamp(wanted / (maxGen * dt) * 100.0, 0.0, 100.0) : 0.0;
                }
                else
                    goal = ManualThrottle(c);
                state[Key(id, "goal")] = goal;
                var fuelThrottle = goal / 100.0;

                var changes = new List<ResourceChange>();
                foreach (var o in _c.Outputs)
                    if (c.Capacity(o.Resource) > 0 && c.Amount(o.Resource) + fuelThrottle * o.PerSecond * dt >= c.Capacity(o.Resource) - 1e-12)
                    {
                        flags.Add(new FlagChange(Enabled, false)); // the waste tank is full
                        enabled = false;
                        fuelOk = false;
                        break;
                    }
                if (enabled)
                {
                    foreach (var i in _c.Inputs)
                    {
                        var want = fuelThrottle * i.PerSecond * dt;
                        var got = Math.Min(want, c.Amount(i.Resource));
                        if (got > 0)
                            changes.Add(new ResourceChange(i.Resource, -got));
                        if ((_c.MinimumThrottle > 0 || fuelThrottle > 0.001) && got < 1e-13)
                        {
                            flags.Add(new FlagChange(Enabled, false)); // no fuel
                            enabled = false;
                            fuelOk = false;
                        }
                        if (string.Equals(i.Resource, _c.FuelName, StringComparison.Ordinal))
                            burn = fuelThrottle * i.PerSecond;
                    }
                    if (fuelOk)
                        foreach (var o in _c.Outputs)
                            changes.Add(new ResourceChange(o.Resource, fuelThrottle * o.PerSecond * dt));
                    if (fuelOk && _c.Generates)
                        electric = SystemHeatModules.Eval(_c.Electric, throttle);
                }
                // The safety override: a hot core stops the reactor.
                if (enabled && core > Safety(c))
                {
                    flags.Add(new FlagChange(Enabled, false));
                    enabled = false;
                }
                output = new ModuleStepOutput(EcGenerationRate: electric, OwnResourceChanges: changes.Count > 0 ? changes : null);
            }
            state[Key(id, "burn")] = burn;
            state[Key(id, "electric")] = electric;
            state[Key(id, "fuelOk")] = fuelOk ? 1.0 : 0.0;
            return flags.Count > 0 ? output with { FlagChanges = flags } : output;
        }

        private static double MoveTowards(double current, double target, double maxDelta) =>
            Math.Abs(target - current) <= maxDelta ? target : current + Math.Sign(target - current) * maxDelta;

        // ---- the heat ----

        public HeatMember? Member(IModuleStepContext context) => null;

        public IReadOnlyList<HeatDevice> Devices(IModuleStepContext c)
        {
            var heat = SystemHeatModules.Eval(_c.Heat, Throttle(c)) * (1.0 - _c.Efficiency) * Integrity(c) / 100.0;
            return new HeatDevice[] { new Device(c.PartInstanceId, _c.Link, _c.Id, Math.Max(0.0, heat), c.Flag(Enabled) && Integrity(c) > 0 ? _c.Nominal : 0.0) };
        }

        private sealed class Device : HeatDevice
        {
            private readonly double _flux, _outlet;

            public Device(string partId, string link, string key, double flux, double outlet) : base(partId, link)
            {
                Key = key;
                _flux = flux;
                _outlet = outlet;
            }

            public override double OutletTemperature => _outlet;
            public override double Flux(double loopTemperature) => _flux;
        }

        // ---- the part window ----

        private string Status(IModuleStepContext c)
        {
            if (Integrity(c) <= 0)
                return "Meltdown";
            if (c.Flag(Enabled))
                return "Online";
            return Get(c.HeatState, Key(c.PartInstanceId, "fuelOk"), 1.0) < 0.5 ? "Offline (no fuel or waste full)" : "Offline";
        }

        public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
        {
            var id = c.PartInstanceId;
            var enabled = c.Flag(Enabled);
            var heat = SystemHeatModules.Eval(_c.Heat, Throttle(c)) * (1.0 - _c.Efficiency) * Integrity(c) / 100.0;
            var burn = Get(c.HeatState, Key(id, "burn"), 0.0);
            var fuel = c.Amount(_c.FuelName);
            var fields = new List<ModuleField>
            {
                new("Status", "Reactor", Status(c)),
                new("Output", "Heat output", SystemHeatModules.Kw(enabled || Throttle(c) > 0 ? heat : 0.0)),
                new("Power", "Electric output", SystemHeatModules.Kw(Get(c.HeatState, Key(id, "electric"), 0.0))),
                new("Throttle", "Reactor throttle", Throttle(c).ToString("0", CultureInfo.InvariantCulture) + " %"),
                new("Control", "Control", c.Flag(Manual) ? "Manual " + ManualThrottle(c).ToString("0", CultureInfo.InvariantCulture) + " %" : "Automatic"),
                new("CoreTemperature", "Core temperature", SystemHeatModules.Kelvin(Get(c.HeatState, Key(id, "core"), HeatSimulation.InitialTemperature)) + " / " + SystemHeatModules.Kelvin(_c.Nominal)),
                new("CoreIntegrity", "Core integrity", Integrity(c).ToString("0.00", CultureInfo.InvariantCulture) + " %"),
                new("Safety", "Safety shutdown", SystemHeatModules.Kelvin(Safety(c))),
                new("Fuel", "Fuel", burn > 1e-15 ? Duration(fuel / burn) : fuel > 0 ? "Idle" : "Exhausted"),
            };
            fields.AddRange(SystemHeatModules.LoopFields(c, _c.Link));
            return fields;
        }

        private static string Duration(double seconds)
        {
            if (seconds < 120)
                return seconds.ToString("0", CultureInfo.InvariantCulture) + " s";
            if (seconds < 7200)
                return (seconds / 60.0).ToString("0", CultureInfo.InvariantCulture) + " min";
            if (seconds < 172800)
                return (seconds / 3600.0).ToString("0.0", CultureInfo.InvariantCulture) + " h";
            return (seconds / 86400.0).ToString("0.0", CultureInfo.InvariantCulture) + " d";
        }

        public IReadOnlyList<ModuleAction> Actions { get; } = new[]
        {
            new ModuleAction("Enable", "Enable reactor"), new ModuleAction("Disable", "Disable reactor"),
            new ModuleAction("EnableManual", "Manual control"), new ModuleAction("DisableManual", "Automatic control"),
            new ModuleAction("ThrottleUp", "Reactor throttle +10"), new ModuleAction("ThrottleDown", "Reactor throttle -10"),
            new ModuleAction("SafetyUp", "Safety shutdown +100 K"), new ModuleAction("SafetyDown", "Safety shutdown -100 K"),
            new ModuleAction("Repair", "Repair reactor core"),
        };

        public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext c)
        {
            var state = c.HeatState;
            switch (actionId)
            {
                case "Enable":
                    return Integrity(c) > 0 ? new[] { new FlagChange(Enabled, true) } : Array.Empty<FlagChange>();
                case "Disable":
                    return new[] { new FlagChange(Enabled, false) };
                case "EnableManual":
                    return new[] { new FlagChange(Manual, true) };
                case "DisableManual":
                    return new[] { new FlagChange(Manual, false) };
                case "ThrottleUp" when state is not null:
                    state[Key(c.PartInstanceId, "manualThrottle")] = Math.Min(100.0, ManualThrottle(c) + 10.0);
                    break;
                case "ThrottleDown" when state is not null:
                    state[Key(c.PartInstanceId, "manualThrottle")] = Math.Max(_c.MinimumThrottle, ManualThrottle(c) - 10.0);
                    break;
                case "SafetyUp" when state is not null:
                    state[Key(c.PartInstanceId, "safety")] = Math.Min(_c.Maximum, Safety(c) + 100.0);
                    break;
                case "SafetyDown" when state is not null:
                    state[Key(c.PartInstanceId, "safety")] = Math.Max(0.0, Safety(c) - 100.0);
                    break;
                case "Repair" when state is not null:
                    TryRepair(c, state);
                    break;
            }
            return Array.Empty<FlagChange>();
        }

        /// <summary>The published repair rules the sim can check: reactor off, integrity above the minimum and below the maximum, loop cool enough. Adds <c>RepairAmountPerKit</c> percent up to the maximum.</summary>
        private bool TryRepair(IModuleStepContext c, IDictionary<string, double> state)
        {
            var integrity = Integrity(c);
            if (integrity <= _c.RepairMin || c.Flag(Enabled) || integrity >= _c.RepairMax)
                return false;
            if (c.Heat?.Loop(_c.Link) is { } loop && loop.Temperature > _c.RepairMaxTemperature)
                return false;
            state[Key(c.PartInstanceId, "integrity")] = Math.Clamp(integrity + _c.RepairPerKit, 0.0, _c.RepairMax);
            return true;
        }
    }

    // ---- ModuleSystemHeatFissionFuelContainer ----

    private sealed class FuelContainerDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatFissionFuelContainer";

        public override IModuleBehaviour? Create(ConfigNode module)
        {
            var names = (ModuleBehaviourRegistry.Text(module, "ResourceNames") ?? "EnrichedUranium,DepletedFuel")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return new Container(names, (int)ModuleBehaviourRegistry.Number(module, "EngineerLevelForTransfer", 3.0));
        }

        // The published module only decides who may pump these resources between parts (an engineer of the given level aboard); the contents are the part's own tanks. This build has no
        // crew-gated transfer rule, so the module shows its contents and the level the mod asks for and changes nothing [gap, stated in plan 1440].
        private sealed class Container : IModuleBehaviour
        {
            private readonly string[] _names;
            private readonly int _level;

            public Container(string[] names, int level)
            {
                _names = names;
                _level = level;
            }

            public string ModuleName => "ModuleSystemHeatFissionFuelContainer";
            public ModuleStepOutput Step(IModuleStepContext context) => ModuleStepOutput.None;
            public IReadOnlyList<ModuleAction> Actions => Array.Empty<ModuleAction>();
            public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();

            public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var fields = new List<ModuleField>();
                foreach (var name in _names)
                    fields.Add(new ModuleField("Stored:" + name, name, c.Amount(name).ToString("0.######", CultureInfo.InvariantCulture) + " / " + c.Capacity(name).ToString("0.######", CultureInfo.InvariantCulture)));
                fields.Add(new ModuleField("Transfer", "Transfer needs", "engineer level " + _level.ToString(CultureInfo.InvariantCulture)));
                return fields;
            }
        }
    }

    // ---- ModuleSystemHeatResourceAnimator ----

    private sealed class ResourceAnimatorDefinition : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleSystemHeatResourceAnimator";

        public override IModuleBehaviour? Create(ConfigNode module) =>
            new Animator(ModuleBehaviourRegistry.Text(module, "ResourceName") ?? "DepletedFuel", ModuleBehaviourRegistry.Text(module, "ScalarModuleID") ?? "DepletedFuel");

        // The published rule: the linked colour animator's goal is the resource's amount over its capacity (0 when the part has none).
        private sealed class Animator : IModuleBehaviour, IScalarModule
        {
            private readonly string _resource, _scalarId;

            public Animator(string resource, string scalarId)
            {
                _resource = resource;
                _scalarId = scalarId;
            }

            // Two of these sit on a fuel container: the scalar id makes each its own module.
            public string ModuleName => "ModuleSystemHeatResourceAnimator:" + _scalarId;
            public ModuleStepOutput Step(IModuleStepContext context) => ModuleStepOutput.None;
            public IReadOnlyList<ModuleAction> Actions => Array.Empty<ModuleAction>();
            public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();

            public IReadOnlyList<ModuleField> Fields(IModuleStepContext c) =>
                new[] { new ModuleField("Level", _resource + " level", (Fill(c) * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %") };

            private double Fill(IModuleStepContext c) => c.Capacity(_resource) > 0 ? Math.Clamp(c.Amount(_resource) / c.Capacity(_resource), 0.0, 1.0) : 0.0;

            public IReadOnlyList<ScalarGoal> Scalars(IModuleStepContext c) => new[] { new ScalarGoal(_scalarId, Fill(c), 0.0) };
        }
    }
}
