// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1395: the generic module-behaviour layer in the session. A plugin module with a stepped <see cref="IModuleBehaviour"/> (<see cref="ModuleBehaviourRegistry"/>) is run every electrical step
/// (<see cref="StepConverters"/> calls <see cref="StepModuleBehaviours"/> on all three electrical paths): the electric charge it makes and takes joins the converters' rates for the pool, its changes to
/// the tanks the part owns go to the inventory, and its switches live in <see cref="WorldVessel.ConverterStates"/> under <see cref="ConverterKey.ModuleFlag"/> keys (saved, partitioned and merged with the
/// vessel like the converter switches). A module that is a stock module under another name (the curved solar panel) is not stepped: the part definition carries the stock node
/// (<see cref="ModuleBehaviourRegistry.Adapt"/>) and the stock systems handle it.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    // Plan 1464: the numbers registered modules keep only while the game runs (not saved), by part instance id, module name and key.
    private readonly Dictionary<(string Part, string Module, string Key), double> _runtimeValues = new();

    // Plan 1559: Gated names the part's modules that wait for its deploy animation (null: none).
    private sealed record ModulePart(string PartInstanceId, IReadOnlyList<IModuleBehaviour> Behaviours, double MaxTemperature = 0.0, IReadOnlyList<Periapsis.Data.Config.ConfigNode>? Kept = null, IReadOnlySet<string>? Gated = null);

    /// <summary>Plan 1559: true while the part's deploy animation is out or going out (the state a gated module is switched on by); false when it is stowed or going in.</summary>
    private static bool IsPartDeployed(WorldVessel entry, string partInstanceId) =>
        entry.DeployStates is { } states && states.TryGetValue(partInstanceId, out var s) && s.Phase is DeployPhase.Extending or DeployPhase.Extended;

    /// <summary>Plan 1559: true when the module of the part waits for a deploy animation that is stowed: it does nothing then.</summary>
    private static bool IsWaitingForDeploy(WorldVessel entry, ModulePart carrier, string moduleName) =>
        carrier.Gated is { } gated && gated.Contains(moduleName) && !IsPartDeployed(entry, carrier.PartInstanceId);

    // Plan 1431: the heat loops of the session: the loop temperatures and device state kept between steps, and what the last step did per part (for the part window).
    private readonly Periapsis.Data.Parts.Modules.HeatLoops.HeatSimulation _heatSimulation = new();
    // Plan 1445: heat in W a module (a discharging capacitor) gave its own part in the primary vessel's last module step; the thermal step adds it to the part's heat.
    private Dictionary<string, double>? _moduleHeatWatts;

    private readonly Dictionary<string, Periapsis.Data.Parts.Modules.HeatLoops.HeatPartReadout> _heatReadouts = new(StringComparer.Ordinal);

    // Plan 1440: parts whose saved heat state was already read back into the simulation (once per part), the colour animators' scalars per part, and the parts a loop has burnt (the stock overheat rule takes them).
    private readonly Dictionary<string, Periapsis.Data.Config.ConfigNode> _heatImported = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyDictionary<string, double>> _moduleScalars = new(StringComparer.Ordinal);
    private List<string>? _loopOverheated;

    /// <summary>Plan 1440: the colour animators' scalars (0..1) by part instance id, then by animator <c>moduleID</c>: a radiator's loop temperature over its range, a tank's fill. A head passes a part's dictionary to <c>GlowInputs.Scalars</c>.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> ModuleScalars
    {
        get
        {
            RefreshRcsScalars();
            RefreshSpinScalars();
            return _moduleScalars;
        }
    }

    // Plan 1447: the RCS thrust fraction of each part (the largest duty of its nozzles, from the last step's translation and torque duty) as the scalar ModuleScalarIds.RcsThrust, for ModuleRCSEmissive.
    private readonly HashSet<string> _rcsScalarParts = new(StringComparer.Ordinal);

    private void RefreshRcsScalars()
    {
        var thrusters = _lastRcsThrusters;
        var translation = LastRcsTranslationFiringThrusters;
        var torque = LastRcsTorqueFiringThrusters;
        if (thrusters is null && _rcsScalarParts.Count == 0)
            return;
        var duty = thrusters is null ? Array.Empty<double>() : RcsPuffRules.CombineDuty(translation, torque, thrusters.Count);
        var largest = new Dictionary<string, double>(StringComparer.Ordinal);
        // Plan 1452: and each nozzle's own duty (ModuleScalarIds.RcsNozzle), the largest of a nozzle the translation and the torque both fire.
        var perNozzle = new Dictionary<string, Dictionary<int, double>>(StringComparer.Ordinal);
        if (thrusters is not null)
            for (var i = 0; i < thrusters.Count; i++)
                if (thrusters[i].PartInstanceId is { } id)
                {
                    largest[id] = largest.TryGetValue(id, out var d) ? System.Math.Max(d, duty[i]) : duty[i];
                    if (thrusters[i].NozzleIndex >= 0)
                    {
                        if (!perNozzle.TryGetValue(id, out var nozzles))
                            perNozzle[id] = nozzles = new Dictionary<int, double>();
                        nozzles[thrusters[i].NozzleIndex] = nozzles.TryGetValue(thrusters[i].NozzleIndex, out var old) ? System.Math.Max(old, duty[i]) : duty[i];
                    }
                }
        foreach (var id in _rcsScalarParts)
            if (_moduleScalars.TryGetValue(id, out var previous) && previous is Dictionary<string, double> own)
                foreach (var key in own.Keys.Where(k => k.StartsWith(Periapsis.Data.Parts.ModuleScalarIds.RcsThrust, StringComparison.Ordinal)).ToList())
                    own.Remove(key);
        _rcsScalarParts.Clear();
        foreach (var (id, value) in largest)
        {
            var own = _moduleScalars.TryGetValue(id, out var existing) && existing is Dictionary<string, double> d ? d : null;
            if (own is null)
                _moduleScalars[id] = own = new Dictionary<string, double>(StringComparer.Ordinal);
            own[Periapsis.Data.Parts.ModuleScalarIds.RcsThrust] = value;
            if (perNozzle.TryGetValue(id, out var nozzleDuty))
                foreach (var (nozzle, nozzleValue) in nozzleDuty)
                    own[Periapsis.Data.Parts.ModuleScalarIds.RcsNozzle(nozzle)] = nozzleValue;
            _rcsScalarParts.Add(id);
        }
    }

    /// <summary>The name of the MODULE node a saved part carries its heat state in (loop temperatures, sink heat, reactor core).</summary>
    public const string HeatStateModuleName = Periapsis.Sim.World.World.PartStateModuleName;

    /// <summary>Plan 1440: the heat state of a part for the save (<see cref="Periapsis.Data.Parts.Modules.HeatLoops.HeatSimulation.Export"/>), as config pairs; null when it has none.</summary>
    private IReadOnlyList<Periapsis.Data.Config.ConfigPair>? ExportPartState(string partInstanceId)
    {
        var pairs = _heatSimulation.Export(partInstanceId);
        if (pairs.Count == 0)
            return null;
        var list = new List<Periapsis.Data.Config.ConfigPair>(pairs.Count);
        foreach (var (key, value) in pairs)
            list.Add(new Periapsis.Data.Config.ConfigPair(key, value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        return list;
    }

    private void ImportPartState(string partInstanceId, IReadOnlyList<Periapsis.Data.Config.ConfigNode>? kept)
    {
        if (kept is null)
            return;
        foreach (var node in kept)
        {
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), HeatStateModuleName, StringComparison.Ordinal))
                continue;
            // Each saved state node is read once (by instance): a part whose kept list was rebuilt around the same node (a loop change) keeps what it has, a part loaded from a save brings a new node.
            if (_heatImported.TryGetValue(partInstanceId, out var seen) && ReferenceEquals(seen, node))
                continue;
            _heatImported[partInstanceId] = node;
            var pairs = new List<KeyValuePair<string, double>>();
            foreach (var child in node.Children)
                if (child is Periapsis.Data.Config.ConfigPair p && !string.Equals(p.Key, "name", StringComparison.Ordinal)
                    && double.TryParse(p.Value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    pairs.Add(new KeyValuePair<string, double>(p.Key, v));
            _heatSimulation.Import(partInstanceId, pairs);
        }
    }

    // The parts of a part list that carry a stepped module, built once per list instance (the list is replaced, never edited, when the craft changes; plan 394).
    private static readonly ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, IReadOnlyList<ModulePart>> ModulePartTables = new();

    private IReadOnlyList<ModulePart> ModulePartsOf(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_partCatalogueByName is not { } catalogue)
            return Array.Empty<ModulePart>();
        return ModulePartTables.GetValue(parts, list =>
        {
            List<ModulePart>? found = null;
            foreach (var part in list)
            {
                if (part.PartName is not { } name || !catalogue.TryGetValue(name, out var def))
                    continue;
                var bound = part.BoundDefinition(def);
                var behaviours = ModuleBehaviourRegistry.BehavioursOf(bound);
                if (behaviours.Count > 0)
                {
                    var maxTemp = 0.0;
                    if (bound.SourceNode.GetValues("maxTemp") is { Count: > 0 } mt
                        && double.TryParse(mt[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                        maxTemp = parsed;
                    (found ??= new List<ModulePart>()).Add(new ModulePart(part.PartInstanceId, behaviours, maxTemp, part.KeptModules, ModuleBehaviourRegistry.DeployGatedModules(bound)));
                    ImportPartState(part.PartInstanceId, part.KeptModules); // plan 1440: a loaded part's loop temperatures, sink heat and reactor core
                }
            }
            return found is null ? Array.Empty<ModulePart>() : found;
        });
    }

    /// <summary>What a behaviour sees of one vessel and one part (plan 1395).</summary>
    private sealed class ModuleContext : IModuleStepContext
    {
        private readonly ResourceInventory _inventory;
        private readonly IReadOnlyDictionary<string, bool>? _flags;
        private readonly string _module;
        private readonly double _pool;

        private readonly IReadOnlyList<Periapsis.Data.Config.ConfigNode>? _kept;

        public ModuleContext(ModuleContext other)
        {
            _inventory = other._inventory;
            _flags = other._flags;
            _module = other._module;
            _pool = other._pool;
            _kept = other._kept;
            Scan = other.Scan;
            Runtime = other.Runtime;
            Feed = other.Feed;
            IsCatchUp = other.IsCatchUp;
            PoolCapacity = other.PoolCapacity;
            PartInstanceId = other.PartInstanceId;
            DeltaTime = other.DeltaTime;
        }

        public ModuleContext(ResourceInventory inventory, IReadOnlyDictionary<string, bool>? flags, string partInstanceId, string module, double deltaTime, double pool,
            IReadOnlyList<Periapsis.Data.Config.ConfigNode>? keptModules = null, ScanReadout? scan = null)
        {
            Scan = scan;
            _kept = keptModules;
            _inventory = inventory;
            _flags = flags;
            PartInstanceId = partInstanceId;
            _module = module;
            DeltaTime = deltaTime;
            _pool = pool;
        }

        public Periapsis.Data.Parts.Modules.HeatLoops.HeatPartReadout? Heat { get; init; }
        public IDictionary<string, double>? HeatState { get; init; }
        public double PartMaxTemperature { get; init; }
        public double PoolCapacity { get; init; }
        public double DeltaTime { get; }
        public string PartInstanceId { get; }
        public double PoolCharge => _pool;
        public ScanReadout? Scan { get; }
        public AntennaFeedReadout? Feed { get; init; }
        public bool IsCatchUp { get; init; }
        public Func<string, double?>? Runtime { get; init; }
        public double? RuntimeValue(string key) => Runtime?.Invoke(key);

        public double Amount(string resource)
        {
            var sum = 0.0;
            foreach (var t in _inventory.Tanks)
                if (string.Equals(t.OwnerPartInstanceId, PartInstanceId, StringComparison.Ordinal) && string.Equals(t.Definition.Name, resource, StringComparison.Ordinal))
                    sum += t.Amount;
            return sum;
        }

        public double Capacity(string resource)
        {
            var sum = 0.0;
            foreach (var t in _inventory.Tanks)
                if (string.Equals(t.OwnerPartInstanceId, PartInstanceId, StringComparison.Ordinal) && string.Equals(t.Definition.Name, resource, StringComparison.Ordinal))
                    sum += t.MaxAmount;
            return sum;
        }

        public double? Setting(string key)
        {
            if (_kept is null)
                return null;
            foreach (var node in _kept)
            {
                var names = node.GetValues("name");
                var values = node.GetValues(key);
                if (names.Count > 0 && string.Equals(names[0].Trim(), _module, StringComparison.Ordinal) && values.Count > 0
                    && double.TryParse(values[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    return v;
            }
            return null;
        }

        public bool Flag(string flag) =>
            _flags is not null && _flags.TryGetValue(ConverterKey.ModuleFlag(PartInstanceId, _module, flag), out var on) && on;
    }

    private static double PoolCapacityOf(ResourceInventory inventory)
    {
        var capacity = 0.0;
        foreach (var t in inventory.Tanks)
            if (string.Equals(t.Definition.Name, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal) && t.EcFlowMode == EcFlowMode.PoolOnly)
                capacity += t.MaxAmount;
        return capacity;
    }

    private static double PoolChargeOf(ResourceInventory inventory)
    {
        var pool = 0.0;
        foreach (var t in inventory.Tanks)
            if (string.Equals(t.Definition.Name, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal) && t.EcFlowMode == EcFlowMode.PoolOnly)
                pool += t.Amount;
        return pool;
    }

    /// <summary>
    /// Runs the stepped plugin modules of a vessel's parts for <paramref name="deltaTime"/> seconds. Null when the vessel carries none (the common case, no allocation). Otherwise the inventory after
    /// the modules' own-tank changes and the electric charge rates (per second) they make and take for the pool. Switch changes (a capacitor that emptied) are written to the vessel.
    /// </summary>
    private (ResourceInventory Inventory, double EcRate, double EcDrawRate)? StepModuleBehaviours(int vesselIndex, WorldVessel entry, ResourceInventory inventory, double deltaTime, bool catchUp = false)
    {
        Dictionary<string, double>? heatWatts = null; // plan 1445: part heat (W) a module adds this step (a capacitor's discharge)
        var primary = vesselIndex == PrimaryVesselIndex;
        if (entry.AssemblyParts is not { } parts)
        {
            if (primary)
                _moduleHeatWatts = null;
            return null;
        }
        var carriers = ModulePartsOf(parts);
        if (carriers.Count == 0)
        {
            if (primary)
                _moduleHeatWatts = null;
            return null;
        }

        double made = 0, taken = 0;
        ResourceTank[]? tanks = null;
        List<(string Key, bool Value)>? flagWrites = null;
        var current = inventory;
        var pool = PoolChargeOf(current);
        var poolCapacity = PoolCapacityOf(current);
        foreach (var carrier in carriers)
        {
            foreach (var behaviour in carrier.Behaviours)
            {
                if (IsWaitingForDeploy(entry, carrier, behaviour.ModuleName))
                    continue; // plan 1559: a boom's instrument draws nothing while the boom is stowed
                if (Periapsis.Sim.World.ExternalModules.Provider is not null && SuppliedExternally(vesselIndex, carrier.PartInstanceId, behaviour.ModuleName))
                    continue; // plan 1612: the module's own DLL runs it on this part (nothing without a provider)
                var context = HeatContext(new ModuleContext(current, entry.ConverterStates, carrier.PartInstanceId, behaviour.ModuleName, deltaTime, pool, carrier.Kept) { IsCatchUp = catchUp }, carrier.PartInstanceId, carrier.MaxTemperature, poolCapacity);
                var output = behaviour.Step(context);
                if (output.InternalHeatKw > 0)
                {
                    heatWatts ??= new Dictionary<string, double>(StringComparer.Ordinal);
                    heatWatts.TryGetValue(carrier.PartInstanceId, out var sofar);
                    heatWatts[carrier.PartInstanceId] = sofar + output.InternalHeatKw * 1000.0;
                }
                made += System.Math.Max(0.0, output.EcGenerationRate);
                taken += System.Math.Max(0.0, output.EcDrawRate);
                pool = System.Math.Max(0.0, pool - System.Math.Max(0.0, output.EcDrawRate) * deltaTime);
                if (output.OwnResourceChanges is { Count: > 0 } changes)
                {
                    tanks ??= new ResourceTank[current.Tanks.Count];
                    for (var i = 0; i < tanks.Length; i++)
                        tanks[i] = current.Tanks[i];
                    foreach (var change in changes)
                        ApplyOwnChange(tanks, carrier.PartInstanceId, change);
                    current = current.WithTanks(tanks);
                    tanks = null;
                }
                if (output.FlagChanges is { Count: > 0 } flags)
                    foreach (var f in flags)
                        (flagWrites ??= new List<(string, bool)>()).Add((ConverterKey.ModuleFlag(carrier.PartInstanceId, behaviour.ModuleName, f.Flag), f.Value));
            }
        }
        if (primary)
            _moduleHeatWatts = heatWatts;
        taken += StepHeatLoops(entry, carriers, current, deltaTime, pool, poolCapacity, vesselIndex == PrimaryVesselIndex);
        StepModuleScalars(entry, carriers, current, deltaTime, pool, poolCapacity);
        if (flagWrites is not null)
            WriteModuleFlags(vesselIndex, entry, flagWrites);
        return (current, made, taken);
    }

    /// <summary>The context with the heat readout and state of its part (plan 1431).</summary>
    private ModuleContext HeatContext(ModuleContext context, string partInstanceId, double maxTemperature, double poolCapacity = 0.0) => new(context)
    {
        Heat = _heatReadouts.TryGetValue(partInstanceId, out var readout) ? readout : null,
        HeatState = _heatSimulation.State,
        PartMaxTemperature = maxTemperature,
        PoolCapacity = poolCapacity,
    };

    /// <summary>Plan 1440: moves the colour animators' scalars (a radiator's loop temperature over its range, a tank's fill) toward the goals the driving modules give.</summary>
    private void StepModuleScalars(WorldVessel entry, IReadOnlyList<ModulePart> carriers, ResourceInventory inventory, double deltaTime, double pool, double poolCapacity)
    {
        foreach (var carrier in carriers)
            foreach (var behaviour in carrier.Behaviours)
            {
                if (behaviour is not Periapsis.Data.Parts.Modules.HeatLoops.IScalarModule driver)
                    continue;
                var context = HeatContext(new ModuleContext(inventory, entry.ConverterStates, carrier.PartInstanceId, behaviour.ModuleName, deltaTime, pool, carrier.Kept), carrier.PartInstanceId, carrier.MaxTemperature, poolCapacity);
                foreach (var goal in driver.Scalars(context))
                {
                    var own = _moduleScalars.TryGetValue(carrier.PartInstanceId, out var existing) && existing is Dictionary<string, double> d ? d : null;
                    if (own is null)
                        _moduleScalars[carrier.PartInstanceId] = own = new Dictionary<string, double>(StringComparer.Ordinal);
                    own.TryGetValue(goal.Id, out var now);
                    own[goal.Id] = goal.RatePerSecond <= 0 ? goal.Goal : System.Math.Abs(goal.Goal - now) <= goal.RatePerSecond * deltaTime ? goal.Goal : now + System.Math.Sign(goal.Goal - now) * goal.RatePerSecond * deltaTime;
                }
            }
        if (_moduleScalars.Count > carriers.Count + 64)
        {
            var live = new HashSet<string>(carriers.Select(c => c.PartInstanceId), StringComparer.Ordinal);
            foreach (var id in _moduleScalars.Keys.Where(k => !live.Contains(k)).ToList())
                _moduleScalars.Remove(id);
        }
    }

    /// <summary>
    /// Plan 1431: the vessel's heat loops for <paramref name="deltaTime"/> seconds. The heat modules of its parts give their coolant (members) and their devices (radiators, sinks, exchangers,
    /// converters); <see cref="Periapsis.Data.Parts.Modules.HeatLoops.HeatSimulation"/> steps the loops and the readouts go to <see cref="_heatReadouts"/>. Returns the electric charge per second
    /// the devices took (an exchanger's pumps); 0 and no allocation when the vessel has no heat module.
    /// </summary>
    private double StepHeatLoops(WorldVessel entry, IReadOnlyList<ModulePart> carriers, ResourceInventory inventory, double deltaTime, double pool, double poolCapacity, bool primary)
    {
        List<Periapsis.Data.Parts.Modules.HeatLoops.HeatMember>? members = null;
        List<Periapsis.Data.Parts.Modules.HeatLoops.HeatDevice>? devices = null;
        foreach (var carrier in carriers)
            foreach (var behaviour in carrier.Behaviours)
            {
                if (behaviour is not Periapsis.Data.Parts.Modules.HeatLoops.IHeatModule heat)
                    continue;
                var context = HeatContext(new ModuleContext(inventory, entry.ConverterStates, carrier.PartInstanceId, behaviour.ModuleName, deltaTime, pool, carrier.Kept), carrier.PartInstanceId, carrier.MaxTemperature, poolCapacity);
                if (heat.Member(context) is { } member)
                    (members ??= new()).Add(member);
                var added = heat.Devices(context);
                if (added.Count > 0)
                    (devices ??= new()).AddRange(added);
            }
        if (members is null)
            return 0.0;
        var result = _heatSimulation.Step(members, devices ?? new(), deltaTime, Periapsis.Data.Parts.Modules.HeatLoops.HeatLoopModel.SpaceTemperature);
        foreach (var (partId, readout) in result.Parts)
            _heatReadouts[partId] = readout;
        // Plan 1440: a part whose loop stayed above its maxTemp is handed to the stock overheat destruction (the thermal step applies it).
        if (primary && result.DestroyedParts is { Count: > 0 } burnt)
            (_loopOverheated ??= new List<string>()).AddRange(burnt.Where(id => !_loopOverheated.Contains(id)));
        return result.EcDrawRate;
    }

    private static void ApplyOwnChange(ResourceTank[] tanks, string partInstanceId, ResourceChange change)
    {
        var remaining = change.Delta;
        for (var i = 0; i < tanks.Length && System.Math.Abs(remaining) > 1e-12; i++)
        {
            var t = tanks[i];
            if (!string.Equals(t.OwnerPartInstanceId, partInstanceId, StringComparison.Ordinal) || !string.Equals(t.Definition.Name, change.Resource, StringComparison.Ordinal))
                continue;
            var room = remaining > 0 ? t.MaxAmount - t.Amount : -t.Amount;
            var applied = remaining > 0 ? System.Math.Min(remaining, room) : System.Math.Max(remaining, room);
            tanks[i] = t.WithAmount(t.Amount + applied);
            remaining -= applied;
        }
    }

    private void WriteModuleFlags(int index, WorldVessel entry, List<(string Key, bool Value)> writes)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return;
        var dict = entry.ConverterStates is { } existing
            ? new Dictionary<string, bool>(existing, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (key, value) in writes)
        {
            if (value)
                dict[key] = true;
            else
                dict.Remove(key);
        }
        World.SetConverterStates(index, dict.Count > 0 ? dict : null);
    }

    private ModuleContext? ContextFor(int vesselIndex, string partInstanceId, string moduleName)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        var inventory = vesselIndex == PrimaryVesselIndex ? PrimaryInventory : entry.Inventory;
        if (inventory is null)
            return null;
        IReadOnlyList<Periapsis.Data.Config.ConfigNode>? kept = null;
        if (entry.AssemblyParts is { } parts)
            foreach (var p in parts)
                if (string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                {
                    kept = p.KeptModules;
                    break;
                }
        var context = new ModuleContext(inventory, entry.ConverterStates, partInstanceId, moduleName, 0.0, PoolChargeOf(inventory), kept,
            ModuleBehaviourRegistry.ReadsScanInFlight(moduleName) && !IsVesselLanded(vesselIndex) // plan 1532: a scanner or a scan experiment, asked of the definition
                || ModuleBehaviourRegistry.ReadsScanWhenLanded(moduleName) // plan 1464: a resource display reads the ground under the vessel, landed too
                ? ScanReadoutOf(vesselIndex, entry, IsVesselLanded(vesselIndex)) : null)
        {
            Runtime = key => _runtimeValues.TryGetValue((partInstanceId, moduleName, key), out var value) ? value : null,
        };
        var maxTemp = 0.0;
        if (entry.AssemblyParts is { } all)
            foreach (var carrier in ModulePartsOf(all))
                if (string.Equals(carrier.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                    maxTemp = carrier.MaxTemperature;
        var withHeat = HeatContext(context, partInstanceId, maxTemp, PoolCapacityOf(inventory));
        return ModuleBehaviourRegistry.ReadsFeed(moduleName) // plan 1533: a module that reads what the antenna feed finds, asked of the definition
            ? new ModuleContext(withHeat) { Heat = withHeat.Heat, HeatState = withHeat.HeatState, PartMaxTemperature = withHeat.PartMaxTemperature, Feed = FeedReadoutOf(vesselIndex, partInstanceId, PartNameOf(entry, partInstanceId)) }
            : withHeat;
    }

    /// <summary>
    /// Plan 1398: writes a module's numeric setting into the part's saved module node (the part is replaced, as a part switch is), so the part's bound definition tunes its engine modules
    /// (<see cref="ModuleEngineTuning"/>) and the thrusters are rebuilt. Controlled vessel only. Returns null when it ran, else why not.
    /// </summary>
    private string? ApplyModuleSetting(int vesselIndex, string partInstanceId, string moduleName, SettingChange change)
    {
        if (vesselIndex != PrimaryVesselIndex)
            return "settings only on controlled vessel";
        var entry = World.Vessels[vesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } old)
            return "no vessel parts";
        var fresh = new List<CraftAssemblyPart>(old.Count);
        foreach (var p in old)
            fresh.Add(string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal)
                ? p with { KeptModules = ModuleEngineTuning.WithSetting(p.KeptModules, moduleName, change.Key, change.Value) }
                : p);
        CommitFreshPrimaryParts(old, fresh);
        RecomputeThrusterFromActivated();
        return null;
    }

    private IModuleBehaviour? FindBehaviour(WorldVessel entry, string partInstanceId, string moduleName)
    {
        if (entry.AssemblyParts is not { } parts)
            return null;
        foreach (var carrier in ModulePartsOf(parts))
            if (string.Equals(carrier.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                foreach (var b in carrier.Behaviours)
                    if (string.Equals(b.ModuleName, moduleName, StringComparison.Ordinal))
                        return b;
        return null;
    }

    /// <summary>Plan 1397: the part-window action id of a registered module's action: <c>Module:&lt;module name&gt;:&lt;action id&gt;</c>.</summary>
    public const string ActionModulePrefix = "Module:";

    private void AddModuleActions(List<PartAction> actions, int vesselIndex, string partInstanceId, bool isControlled)
    {
        foreach (var (module, _, moduleActions) in GetModuleStatuses(vesselIndex, partInstanceId))
            foreach (var a in moduleActions)
                actions.Add(new PartAction(ActionModulePrefix + module + ":" + a.Id, a.Label, isControlled, isControlled ? null : ActionText.NotControlled));
    }

    private string? ExecuteModuleAction(int vesselIndex, string partInstanceId, string actionId)
    {
        var rest = actionId.Substring(ActionModulePrefix.Length);
        var colon = rest.LastIndexOf(':');
        if (colon <= 0 || colon == rest.Length - 1)
            return "unknown module action";
        return InvokeModuleAction(vesselIndex, partInstanceId, rest.Substring(0, colon), rest.Substring(colon + 1));
    }

    /// <summary>The registered plugin modules of a part with their part-window readouts and actions (plan 1395); empty for a part that has none.</summary>
    public IReadOnlyList<(string Module, IReadOnlyList<ModuleField> Fields, IReadOnlyList<ModuleAction> Actions)> GetModuleStatuses(int vesselIndex, string partInstanceId)
    {
        var result = new List<(string, IReadOnlyList<ModuleField>, IReadOnlyList<ModuleAction>)>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return result;
        foreach (var carrier in ModulePartsOf(parts))
        {
            if (!string.Equals(carrier.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                continue;
            foreach (var b in carrier.Behaviours)
                if (!IsWaitingForDeploy(World.Vessels[vesselIndex], carrier, b.ModuleName)
                    && !(Periapsis.Sim.World.ExternalModules.Provider is not null && SuppliedExternally(vesselIndex, partInstanceId, b.ModuleName)) // plan 1614: the DLL's own readouts replace the idle port's
                    && ContextFor(vesselIndex, partInstanceId, b.ModuleName) is { } context)
                    result.Add((b.ModuleName, b.Fields(context), b.Actions));
        }
        return result;
    }

    /// <summary>Runs an action of a registered plugin module (plan 1395). Returns null on success, or why not.</summary>
    public string? InvokeModuleAction(int vesselIndex, string partInstanceId, string moduleName, string actionId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (FindBehaviour(entry, partInstanceId, moduleName) is not { } behaviour || ContextFor(vesselIndex, partInstanceId, moduleName) is not { } context)
            return "no such module";
        if (entry.AssemblyParts is { } carrierParts)
            foreach (var carrier in ModulePartsOf(carrierParts))
                if (string.Equals(carrier.PartInstanceId, partInstanceId, StringComparison.Ordinal) && IsWaitingForDeploy(entry, carrier, moduleName))
                    return "deploy first"; // plan 1559: the part window offers nothing of it while stowed
        if (ModuleBehaviourRegistry.TryGet(moduleName, out var registered) && registered is ScanScienceModuleDefinition scanScience && actionId == scanScience.CollectActionId)
            return CollectScanScience(vesselIndex, partInstanceId); // plan 1402: the science goes into the part's store
        foreach (var setting in behaviour.InvokeSetting(actionId, context))
            if (ApplyModuleSetting(vesselIndex, partInstanceId, moduleName, setting) is { } why)
                return why;
        // Plan 1464: numbers a module keeps while the game runs (a hover assist's target climb rate); read with the context as it was before the action.
        foreach (var runtime in behaviour.InvokeRuntime(actionId, context))
            _runtimeValues[(partInstanceId, moduleName, runtime.Key)] = runtime.Value;
        var changes = behaviour.Invoke(actionId, context);
        if (changes.Count == 0)
            return null;
        var writes = new List<(string, bool)>(changes.Count);
        foreach (var c in changes)
            writes.Add((ConverterKey.ModuleFlag(partInstanceId, moduleName, c.Flag), c.Value));
        WriteModuleFlags(vesselIndex, entry, writes);
        return null;
    }
}
