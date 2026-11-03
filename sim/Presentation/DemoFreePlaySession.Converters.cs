// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using System.Linq;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What a resource converter reads out right now (plan 195): switched on, the output fraction and EC/s.</summary>
public readonly record struct ConverterStatus(bool On, double Fraction, double EcPerSecond, double EcPerSecondAtFull);

/// <summary>One resource and its rate in units per second (plan 208 readouts).</summary>
public readonly record struct ConversionRate(string Resource, double PerSecond);

/// <summary>
/// One converter module of a part as the part window and the harness read it (plan 208): its index, display name, switch,
/// the fraction <c>f</c> of the last electrical step and the rates now (<c>f</c> times the config ratio) of every input and
/// output.
/// </summary>
public readonly record struct ConversionStatus(
    int ModuleIndex,
    string Name,
    bool On,
    double Fraction,
    IReadOnlyList<ConversionRate> Inputs,
    IReadOnlyList<ConversionRate> Outputs);

/// <summary>What a surface drill reads out right now (plan 208): why it does or does not run, and its rates.</summary>
public readonly record struct DrillStatus(
    bool On,
    bool Deployed,
    bool Landed,
    double Abundance,
    double Fraction,
    double OrePerSecond,
    double EcPerSecond,
    double HarvestThreshold = 0.0);

/// <summary>
/// Plan 195 and 208: resource converters (the fuel cells, the ore processors) and surface drills.
/// <para>
/// <b>State.</b> On/off lives on <see cref="WorldVessel.ConverterStates"/> (sparse, key to true) like the lights, so staging
/// and decoupling partition it and a flight save keeps it. The key is a <see cref="ConverterKey"/>: the bare part id for
/// converter module 0 (a plan 195 save loads unchanged), <c>id#k</c> for module <c>k</c>, <c>id#h0</c> for a drill. It starts
/// from the craft's <c>IsActivated</c> (stock: off) and a part action flips it.
/// </para>
/// <para>
/// <b>Step.</b> <see cref="ResourceConverterSystem.Step"/> runs before <see cref="ElectricalSystem.StepPool"/> on all
/// three electrical paths (powered flight, rails of the primary, catch-up of any vessel), burns the inputs from the
/// inventory, stores the outputs, and hands the charge made (generation) and the charge taken (draw) to the pool.
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The action id that starts or stops one resource converter (plan 195); the module-0 / only-module id.</summary>
    public const string ActionToggleConverter = "ToggleConverter";

    /// <summary>Prefix of the action id of converter module <c>k</c> of a part with several: <c>ToggleConverter:k</c> (plan 208).</summary>
    public const string ActionToggleConverterPrefix = "ToggleConverter:";

    /// <summary>Start or stop a surface drill (plan 208).</summary>
    public const string ActionToggleDrill = "ToggleDrill";

    /// <summary>Deploy or retract a surface drill's animation group (plan 208).</summary>
    public const string ActionDeployDrill = "DeployDrill", ActionRetractDrill = "RetractDrill";

    /// <summary>Seconds a drill takes to deploy or retract [H] (the config names no speed), as the generic animations.</summary>
    public const double DrillTransitionSeconds = 3.0;

    private IReadOnlyDictionary<string, IReadOnlyList<ResourceConverterEntry>>? _converterEntriesByPartName;
    private IReadOnlyDictionary<string, IReadOnlyList<ResourceHarvesterEntry>>? _harvesterEntriesByPartName;
    private IReadOnlyDictionary<string, AnimationGroupEntry>? _animationGroupsByPartName;

    // The primary's converters' output fraction by part id and by module key at the last electrical step (readout only).
    private Dictionary<string, double> _lastConverterFractions = new(StringComparer.Ordinal);
    private Dictionary<string, double> _lastModuleFractions = new(StringComparer.Ordinal);

    /// <summary>
    /// Where a resource is found (plan 208, docs/25 §5): what a drill digs out of the ground. Set by the host from the
    /// install's resource configs (<see cref="ResourceAbundanceTable.FromDirectory"/>); null means no drill finds anything.
    /// </summary>
    public ResourceAbundanceTable? ResourceAbundance { get; set; }

    /// <summary>Converter modules by part name (the fuel cells and the ore processors, plan 208 scope), built once from the catalogue.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<ResourceConverterEntry>> ConverterEntriesByPartName
    {
        get
        {
            if (_converterEntriesByPartName is not null)
                return _converterEntriesByPartName;
            var dict = new Dictionary<string, IReadOnlyList<ResourceConverterEntry>>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
            {
                foreach (var kvp in _partCatalogueByName)
                {
                    var entries = ResourceConverterData.ReadModules(kvp.Value);
                    if (entries.Count > 0)
                        dict[kvp.Key] = entries;
                }
            }
            return _converterEntriesByPartName = dict;
        }
    }

    /// <summary>Surface-drill modules by part name, built once from the catalogue (plan 208).</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<ResourceHarvesterEntry>> HarvesterEntriesByPartName
    {
        get
        {
            if (_harvesterEntriesByPartName is not null)
                return _harvesterEntriesByPartName;
            var dict = new Dictionary<string, IReadOnlyList<ResourceHarvesterEntry>>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
            {
                foreach (var kvp in _partCatalogueByName)
                {
                    var entries = ResourceHarvesterData.ReadPart(kvp.Value);
                    if (entries.Count > 0)
                        dict[kvp.Key] = entries;
                }
            }
            return _harvesterEntriesByPartName = dict;
        }
    }

    private IReadOnlyDictionary<string, AnimationGroupEntry> AnimationGroupsByPartName
    {
        get
        {
            if (_animationGroupsByPartName is not null)
                return _animationGroupsByPartName;
            var dict = new Dictionary<string, AnimationGroupEntry>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
            {
                foreach (var kvp in _partCatalogueByName)
                    if (AnimationGroupData.ReadPart(kvp.Value) is { } group)
                        dict[kvp.Key] = group;
            }
            return _animationGroupsByPartName = dict;
        }
    }

    /// <summary>Whether a part carries a converter module this session models (a fuel cell or an ore processor).</summary>
    public bool IsConverterPart(string partName) =>
        partName is not null && ConverterEntriesByPartName.ContainsKey(partName);

    /// <summary>Whether a part carries a surface drill module (plan 208).</summary>
    public bool IsDrillPart(string partName) =>
        partName is not null && HarvesterEntriesByPartName.ContainsKey(partName);

    /// <summary>Whether a part's animation group deploys it (a surface drill, plan 208).</summary>
    public bool IsAnimationGroupDeployPart(string partName) =>
        partName is not null && AnimationGroupsByPartName.TryGetValue(partName, out var g) && g.IsDrillDeploy;

    /// <summary>Whether converter module <paramref name="moduleIndex"/> is switched on (false for a part that is not a converter).</summary>
    public bool IsConverterOn(int vesselIndex, string partInstanceId, int moduleIndex = 0) =>
        IsKeyOn(vesselIndex, partInstanceId is null ? null : ConverterKey.Converter(partInstanceId, moduleIndex));

    /// <summary>Whether a surface drill is switched on (plan 208).</summary>
    public bool IsDrillOn(int vesselIndex, string partInstanceId) =>
        IsKeyOn(vesselIndex, partInstanceId is null ? null : ConverterKey.Harvester(partInstanceId, 0));

    private bool IsKeyOn(int vesselIndex, string? key) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && key is not null
        && World.Vessels[vesselIndex].ConverterStates is { } states
        && states.TryGetValue(key, out var on) && on;

    /// <summary>
    /// Switch one converter module on or off (plan 195, modules plan 208). Returns null on success, or why not. Nothing
    /// refuses a start: a converter with no fuel or a full battery simply runs at fraction 0 until it can.
    /// </summary>
    public string? SetConverter(int vesselIndex, string partInstanceId, bool on, int moduleIndex = 0)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null
            || !ConverterEntriesByPartName.TryGetValue(part.PartName, out var modules)
            || moduleIndex < 0 || !HasModule(modules, moduleIndex))
            return "not a converter";
        SetSwitchKey(vesselIndex, ConverterKey.Converter(partInstanceId, moduleIndex), on);
        return null;
    }

    /// <summary>
    /// Switch a surface drill on or off (plan 208). Returns null on success, or why not. Nothing else refuses a start: a drill
    /// that is stowed, airborne or out of charge makes nothing until it can.
    /// </summary>
    public string? SetDrill(int vesselIndex, string partInstanceId, bool on)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsDrillPart(part.PartName))
            return "not a drill";
        SetSwitchKey(vesselIndex, ConverterKey.Harvester(partInstanceId, 0), on);
        // Plan 684: a drill whose threshold is above the abundance here runs nothing; say so (the original's text) when it is switched on.
        if (on && part.PartName is { } drillName && HarvesterEntriesByPartName.TryGetValue(drillName, out var drillModules) && drillModules.Count > 0
            && IsLandedForHarvest(vesselIndex, entry))
        {
            var module = drillModules[0];
            if (module.HarvestThreshold > 0.0 && AbundanceAt(entry, module.ResourceName) < module.HarvestThreshold)
                PostMessage(Periapsis.Sim.Messages.MessageCategory.Vessel, Periapsis.Sim.Messages.MessageSeverity.Warning,
                    PartTitleOf(drillName), BelowThresholdText(module.HarvestThreshold));
        }
        return null;
    }

    private static bool HasModule(IReadOnlyList<ResourceConverterEntry> modules, int moduleIndex)
    {
        foreach (var m in modules)
            if (m.ModuleIndex == moduleIndex)
                return true;
        return false;
    }

    private void SetSwitchKey(int vesselIndex, string key, bool on)
    {
        var entry = World.Vessels[vesselIndex];
        var dict = entry.ConverterStates is { } existing
            ? new Dictionary<string, bool>(existing, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        if (on)
            dict[key] = true;
        else
            dict.Remove(key);
        World.SetConverterStates(vesselIndex, dict.Count > 0 ? dict : null);
    }

    /// <summary>The running converter modules of a vessel (those switched on), in part order.</summary>
    private IReadOnlyList<ConverterRun> RunningConverters(WorldVessel entry)
    {
        // Plan 394: nothing switched on is the common case and costs no allocation.
        if (entry.ConverterStates is not { Count: > 0 } states || entry.AssemblyParts is not { } parts)
            return Array.Empty<ConverterRun>();
        var runs = new List<ConverterRun>();
        var byName = ConverterEntriesByPartName;
        foreach (var part in parts)
        {
            if (part.PartName is { } name && byName.TryGetValue(name, out var modules))
            {
                foreach (var module in modules)
                {
                    if (states.TryGetValue(ConverterKey.Converter(part.PartInstanceId, module.ModuleIndex), out var on) && on)
                        runs.Add(new ConverterRun(part.PartInstanceId, module, 1.0, CrewFactor(entry, module.Specialist))); // plans 1386, 1458: the module's own crew factor (a fuel cell has none)
                }
            }
        }
        return runs;
    }

    /// <summary>Whether a vessel's surface drills may work: landed (the sim has no splashed state, so landed is the whole test).</summary>
    private bool IsLandedForHarvest(int vesselIndex, WorldVessel entry) =>
        vesselIndex == PrimaryVesselIndex
            ? IsLanded && !IsCrashed
            : string.Equals(entry.Sit, "LANDED", StringComparison.Ordinal);

    /// <summary>A drill part is deployed once its animation group has finished deploying (plan 208).</summary>
    private static bool IsDeployedState(WorldVessel entry, string partInstanceId) =>
        entry.DeployStates is { } states && states.TryGetValue(partInstanceId, out var s) && s.Phase == DeployPhase.Extended;

    /// <summary>Test and harness seam (plan 1385): when set, every vessel counts as carrying an engineer of this level, so a drill's m (and heat) does not depend on the roster.</summary>
    public int? EngineerLevelOverride { get; set; }

    /// <summary>
    /// The crew factor of a module (plans 1383, 1386, 1458): 1 for a module with no <see cref="SpecialistBonus"/> (the fuel cells), else the bonus at the best level aboard of a person whose
    /// trait has the module's <c>ExperienceEffect</c>. With the game's crew experience off everyone counts as top level (<see cref="ExperienceOf(CrewMember)"/>).
    /// </summary>
    private double CrewFactor(WorldVessel entry, SpecialistBonus? bonus) =>
        bonus is null ? 1.0 : bonus.Multiplier(BestSkillLevel(entry, bonus.Effect));

    /// <summary>The level of the highest-level person aboard a vessel (any seat, command seats included) whose trait carries the effect, or null with none. The install's trait file says which trait has it (the engineer, for the converter and drill skills).</summary>
    private int? BestSkillLevel(WorldVessel entry, string effect)
    {
        if (EngineerLevelOverride is { } forced)
            return forced;
        int? best = null;
        if (entry.Crew is not { } aboard)
            return null;
        foreach (var name in aboard.Values.SelectMany(n => n))
            if (Roster.Find(name) is { } person && TraitHasEffect(person.Role, effect))
            {
                var level = ExperienceOf(person).Level;
                if (best is null || level > best)
                    best = level;
            }
        return best;
    }

    // Without the trait file (a session built with no install) the engineer is taken to carry the converter and drill skills, as Traits.cfg gives them.
    private bool TraitHasEffect(CrewRole role, string effect) =>
        CrewTraitCatalogue is { } catalogue
            ? catalogue.Find(CrewTraits.TraitName(role))?.Find(effect) is not null
            : role == CrewRole.Engineer;

    /// <summary>The running surface drills of a vessel: switched on, deployed, landed; with the abundance where it sits.</summary>
    private IReadOnlyList<HarvesterRun> RunningHarvesters(WorldVessel entry, bool landed)
    {
        if (!landed || entry.ConverterStates is not { Count: > 0 } states || entry.AssemblyParts is not { } parts)
            return Array.Empty<HarvesterRun>();
        var runs = new List<HarvesterRun>();
        var byName = HarvesterEntriesByPartName;
        foreach (var part in parts)
        {
            if (part.PartName is not { } name || !byName.TryGetValue(name, out var modules)
                || !IsDeployedState(entry, part.PartInstanceId))
                continue;
            foreach (var module in modules)
            {
                if (states.TryGetValue(ConverterKey.Harvester(part.PartInstanceId, module.ModuleIndex), out var on) && on)
                    runs.Add(new HarvesterRun(part.PartInstanceId, module, AbundanceAt(entry, module.ResourceName), 1.0, CrewFactor(entry, module.Specialist)));
            }
        }
        return runs;
    }

    /// <summary>
    /// Step a vessel's running converters and drills (plans 195, 208) on <paramref name="inventory"/> and return the
    /// inventory after the burn with the charge rates (EC/s) to give <see cref="ElectricalSystem.StepPool"/>: the rate
    /// made (generation) and the rate taken (draw). <paramref name="recordReadout"/> is true for the primary on the powered
    /// and rails paths. <paramref name="landed"/> says whether the vessel sits on the ground (drills need it).
    /// </summary>
    private (ResourceInventory Inventory, double EcRate, double EcDrawRate) StepConverters(
        WorldVessel entry, ResourceInventory inventory, double deltaTime, bool recordReadout, bool landed, int vesselIndex, bool catchUp = false)
    {
        var core = StepConvertersCore(entry, inventory, deltaTime, recordReadout, landed);
        // Plan 1395: the registered plugin modules (capacitors) run after the converters on the inventory they leave, and add their charge rates.
        if (deltaTime <= 0)
            return core;
        var modules = StepModuleBehaviours(vesselIndex, entry, core.Inventory, deltaTime, catchUp);
        return modules is null ? core : (modules.Value.Inventory, core.EcRate + modules.Value.EcRate, core.EcDrawRate + modules.Value.EcDrawRate);
    }

    private (ResourceInventory Inventory, double EcRate, double EcDrawRate) StepConvertersCore(
        WorldVessel entry, ResourceInventory inventory, double deltaTime, bool recordReadout, bool landed)
    {
        var runs = RunningConverters(entry);
        var harvesters = RunningHarvesters(entry, landed);
        // Plans 697, 1385: an asteroid drill is the same drill as the surface one, digging the rock the craft holds (the primary only). Its run joins the list the
        // heat and the step see, so T, m, the charge and the room limit are the shared ones; only the ore's source (the rock's mass) is its own.
        IReadOnlyList<HarvesterRun> rockRuns = Array.Empty<HarvesterRun>();
        string? rockId = null;
        Periapsis.Sim.SpaceObjects.HeldRock? heldRock = null;
        if (recordReadout && deltaTime > 0 && entry.ConverterStates is { Count: > 0 })
        {
            rockRuns = AsteroidDrillRuns(entry, inventory, out rockId, out heldRock);
            if (rockRuns.Count > 0)
            {
                var all = new List<HarvesterRun>(harvesters.Count + rockRuns.Count);
                all.AddRange(harvesters);
                all.AddRange(rockRuns);
                harvesters = all;
            }
        }
        ApplyCoreHeat(entry, deltaTime, ref runs, ref harvesters, announce: recordReadout, powered: !recordReadout || !IsOutOfPower); // plans 394, 687
        if ((runs.Count == 0 && harvesters.Count == 0) || deltaTime <= 0)
        {
            if (recordReadout && (_lastConverterFractions.Count > 0 || _lastModuleFractions.Count > 0))
            {
                _lastConverterFractions = new Dictionary<string, double>(StringComparer.Ordinal);
                _lastModuleFractions = new Dictionary<string, double>(StringComparer.Ordinal);
            }
            return (inventory, 0.0, 0.0);
        }
        var result = ResourceConverterSystem.Step(inventory, runs, deltaTime, harvesters);
        if (recordReadout)
        {
            _lastConverterFractions = new Dictionary<string, double>(result.Fractions, StringComparer.Ordinal);
            _lastModuleFractions = result.ModuleFractions is { } mf
                ? new Dictionary<string, double>(mf, StringComparer.Ordinal)
                : new Dictionary<string, double>(StringComparer.Ordinal);
        }
        var after = rockId is not null && heldRock is not null
            ? FinishAsteroidDrills(result, rockRuns, rockId, heldRock, deltaTime)
            : result.Inventory;
        return (after, result.ElectricChargeMade / deltaTime, result.ElectricChargeUsed / deltaTime);
    }

    /// <summary>
    /// Readout of a primary-vessel converter for its part window and the harness (plan 195): on/off (module 0), the output
    /// fraction <c>f</c> of the last electrical step, and EC/s (<c>f</c> times the full rate of the electric-charge outputs).
    /// Null for a part that is not a modelled converter.
    /// </summary>
    public ConverterStatus? GetConverterStatus(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null
            || !ConverterEntriesByPartName.TryGetValue(part.PartName, out var modules))
            return null;

        var full = 0.0;
        foreach (var module in modules)
            foreach (var output in module.Outputs)
                if (string.Equals(output.ResourceName, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal))
                    full += output.Ratio;

        var on = IsConverterOn(vesselIndex, partInstanceId);
        var f = on && vesselIndex == PrimaryVesselIndex && _lastConverterFractions.TryGetValue(partInstanceId, out var last)
            ? last
            : 0.0;
        return new ConverterStatus(on, f, f * full, full);
    }

    /// <summary>
    /// Readout of every converter module of a part (plan 208): name, switch, the fraction of the last electrical step
    /// (primary vessel only; 0 otherwise) and the rates now. Null for a part with no modelled converter.
    /// </summary>
    public IReadOnlyList<ConversionStatus>? GetConversionStatuses(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null
            || !ConverterEntriesByPartName.TryGetValue(part.PartName, out var modules))
            return null;

        var list = new List<ConversionStatus>(modules.Count);
        foreach (var module in modules)
        {
            var key = ConverterKey.Converter(partInstanceId, module.ModuleIndex);
            var on = IsConverterOn(vesselIndex, partInstanceId, module.ModuleIndex);
            var f = on && vesselIndex == PrimaryVesselIndex && _lastModuleFractions.TryGetValue(key, out var last) ? last : 0.0;
            // Plan 1386: inputs and outputs both run at T * m (m only for an ore converter).
            var thermal = TryCoreKelvin(entry, partInstanceId, out var coreK, out _) ? CoreHeatModel.Efficiency(module.ThermalEfficiency, coreK) : 1.0;
            var load = thermal * CrewFactor(entry, module.Specialist);
            var inputs = new List<ConversionRate>(module.Inputs.Count);
            foreach (var input in module.Inputs)
                inputs.Add(new ConversionRate(input.ResourceName, f * input.Ratio * load));
            var outputs = new List<ConversionRate>(module.Outputs.Count);
            foreach (var output in module.Outputs)
                outputs.Add(new ConversionRate(output.ResourceName, f * output.Ratio * load));
            list.Add(new ConversionStatus(module.ModuleIndex, ConverterDisplayName(module), on, f, inputs, outputs));
        }
        return list;
    }

    /// <summary>A converter module's name for the part window: the config's <c>ConverterName</c> resolved through the localisation.</summary>
    private string ConverterDisplayName(ResourceConverterEntry module)
    {
        var name = module.ConverterName;
        if (string.IsNullOrEmpty(name))
            return "Converter " + (module.ModuleIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        const string Language = PartNameResolver.DefaultLanguage;
        if (Localization is { } loc && Data.Localization.LocalizationDictionary.IsAutoLocReference(name)
            && loc.KeyExists(Language, name))
        {
            var resolved = loc.Resolve(Language, name);
            if (!string.IsNullOrWhiteSpace(resolved))
                return resolved;
        }
        return name;
    }

    /// <summary>
    /// Readout of a surface drill (plan 208): switch, deployed, landed, the abundance where it sits, the fraction of the
    /// last electrical step (primary vessel only; 0 otherwise), and the ore and charge rates now. Null for a part that is
    /// not a drill.
    /// </summary>
    public DrillStatus? GetDrillStatus(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null
            || !HarvesterEntriesByPartName.TryGetValue(part.PartName, out var modules) || modules.Count == 0)
            return null;

        var module = modules[0];
        var on = IsDrillOn(vesselIndex, partInstanceId);
        var deployed = IsDeployedState(entry, partInstanceId);
        var landed = IsLandedForHarvest(vesselIndex, entry);
        var abundance = AbundanceAt(entry, module.ResourceName);
        var key = ConverterKey.Harvester(partInstanceId, module.ModuleIndex);
        var f = on && vesselIndex == PrimaryVesselIndex && _lastModuleFractions.TryGetValue(key, out var last) ? last : 0.0;
        var ec = 0.0;
        foreach (var input in module.Inputs)
            if (string.Equals(input.ResourceName, ResourceDefinition.ElectricCharge.Name, StringComparison.Ordinal))
                ec += input.Ratio;
        var thermal = TryCoreKelvin(entry, partInstanceId, out var coreK, out _) ? CoreHeatModel.Efficiency(module.ThermalEfficiency, coreK) : 1.0;
        var load = thermal * CrewFactor(entry, module.Specialist); // plans 1383, 1458: T * m
        return new DrillStatus(on, deployed, landed, abundance, f, f * module.Efficiency * abundance * load, f * ec * load, module.HarvestThreshold);
    }
}
