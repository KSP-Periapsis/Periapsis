// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SysMath = System.Math;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Thermal;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// What a core reads out right now (plans 394 and 687): its temperature, the goal it heats toward, the temperature it shuts down above, the thermal
/// efficiency of its modules at this temperature, whether it is shut down, and the heat flows of the last step in kW: what its modules (and passive
/// decay) make, what radiators take, and what the radiators offer at most.
/// </summary>
public readonly record struct CoreHeatStatus(
    double CoreKelvin, double GoalKelvin, double ShutdownKelvin, double Efficiency, bool ShutDown,
    double HeatKw = 0.0, double CoolingKw = 0.0, double MaxCoolingKw = 0.0);

/// <summary>What a core radiator does right now (plan 687): the heat it takes from cores in kW, the most it could take, and whether it can cool at all.</summary>
public readonly record struct CoreRadiatorStatus(double CoolingKw, double MaxKw, bool Working, bool ParentCoolingOnly);

/// <summary>
/// Plans 394 and 687: core heat for the surface drills, ore processors and the RTG (<see cref="CoreHeatModel"/>). A running module heats its part's
/// core by its <c>TemperatureModifier</c>; radiators (<c>ModuleActiveRadiator</c>, deployed when folding, powered) take heat out above the goal;
/// the core's temperature through the module's <c>ThermalEfficiency</c> curve multiplies what the module makes (<see cref="ResourceConverterSystem"/>);
/// at <c>CoreShutdownTemp</c> the module does not run until the core has cooled below it, with the install's overheating message.
/// <para>
/// State is the <see cref="_coreKelvin"/> map, part id to kelvin, only for cores that differ from their part's temperature; a core that has
/// settled drops out, and a part with no entry reads as its part temperature. It is saved as the core's thermal energy (<c>PERIAPSIS_CORE_ENERGY</c>,
/// <see cref="World.SetCoreEnergies"/>) and read back on load.
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private IReadOnlyDictionary<string, CoreHeatSpec>? _coreHeatByPartName;
    private IReadOnlyDictionary<string, CoreRadiatorSpec>? _coreRadiatorByPartName;
    private readonly Dictionary<string, double> _coreKelvin = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (double HeatKw, double CoolingKw)> _coreFlows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _radiatorKw = new(StringComparer.Ordinal);
    private readonly HashSet<string> _coreShutdownAnnounced = new(StringComparer.Ordinal);
    private readonly ConditionalWeakTable<object, CoreLayout> _coreLayouts = new();
    private readonly List<RadiatorOffer> _offerScratch = new();

    private sealed record CorePart(string Id, string? ParentId, CoreHeatSpec Spec);

    private sealed record RadiatorPart(string Id, string? ParentId, CoreRadiatorSpec Spec);

    /// <summary>The core parts and the radiators of one part list, built once per list (a list is replaced, never edited, when the craft changes).</summary>
    private sealed class CoreLayout
    {
        public CoreLayout(CorePart[] cores, RadiatorPart[] radiators)
        {
            Cores = cores;
            Radiators = radiators;
            foreach (var c in cores)
                if (c.Spec.PassiveEnergy is not null)
                    HasPassive = true;
        }

        public CorePart[] Cores { get; }

        public RadiatorPart[] Radiators { get; }

        public bool HasPassive { get; }
    }

    /// <summary>Cores by part name for every part with a <c>ModuleCoreHeat</c>, built once from the catalogue.</summary>
    private IReadOnlyDictionary<string, CoreHeatSpec> CoreHeatByPartName
    {
        get
        {
            if (_coreHeatByPartName is not null)
                return _coreHeatByPartName;
            var dict = new Dictionary<string, CoreHeatSpec>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
                foreach (var kvp in _partCatalogueByName)
                    if (CoreHeatData.ReadPart(kvp.Value) is { } spec)
                        dict[kvp.Key] = spec;
            return _coreHeatByPartName = dict;
        }
    }

    /// <summary>Core radiators by part name, built once from the catalogue.</summary>
    private IReadOnlyDictionary<string, CoreRadiatorSpec> CoreRadiatorByPartName
    {
        get
        {
            if (_coreRadiatorByPartName is not null)
                return _coreRadiatorByPartName;
            var dict = new Dictionary<string, CoreRadiatorSpec>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
                foreach (var kvp in _partCatalogueByName)
                    if (CoreRadiatorData.ReadPart(kvp.Value) is { IsCoreRadiator: true } spec)
                        dict[kvp.Key] = spec;
            return _coreRadiatorByPartName = dict;
        }
    }

    private CoreLayout LayoutFor(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_coreLayouts.TryGetValue(parts, out var cached))
            return cached;
        var cores = new List<CorePart>();
        var radiators = new List<RadiatorPart>();
        var coreSpecs = CoreHeatByPartName;
        var radiatorSpecs = CoreRadiatorByPartName;
        foreach (var part in parts)
        {
            if (part.PartName is not { } name)
                continue;
            if (coreSpecs.TryGetValue(name, out var core))
                cores.Add(new CorePart(part.PartInstanceId, part.ParentInstanceId, core));
            if (radiatorSpecs.TryGetValue(name, out var radiator))
                radiators.Add(new RadiatorPart(part.PartInstanceId, part.ParentInstanceId, radiator));
        }
        var layout = new CoreLayout(cores.ToArray(), radiators.ToArray());
        _coreLayouts.Add(parts, layout);
        return layout;
    }

    private static double PartKelvin(WorldVessel entry, string partInstanceId) =>
        entry.PartTemperatures is { } temps && temps.TryGetValue(partInstanceId, out var t) ? t : PartThermalModel.SpaceAmbientKelvin;

    /// <summary>A radiator reaches a core it is next to (its parent or its child), the only cores a panel with <c>parentCoolingOnly</c> serves.</summary>
    private static bool IsAdjacent(CorePart core, RadiatorPart radiator) =>
        string.Equals(radiator.ParentId, core.Id, StringComparison.Ordinal)
        || string.Equals(core.ParentId, radiator.Id, StringComparison.Ordinal);

    private static bool Serves(CorePart core, RadiatorPart radiator) =>
        core.Spec.MaxCoolantKw > 0 && (!radiator.Spec.ParentCoolingOnly || IsAdjacent(core, radiator));

    /// <summary>Whether a radiator works now: deployed when it folds, not broken, and the vessel has charge.</summary>
    private static bool RadiatorWorks(WorldVessel entry, RadiatorPart radiator, bool powered) =>
        powered
        && (!radiator.Spec.Deployable || IsDeployedState(entry, radiator.Id))
        && !(entry.BrokenParts is { } broken && broken.TryGetValue(radiator.Id, out var isBroken) && isBroken);

    /// <summary>Fill <see cref="_offerScratch"/> with what the radiators of the vessel offer one core: each one's capacity shared among the cores it serves.</summary>
    private List<RadiatorOffer> OffersFor(WorldVessel entry, CoreLayout layout, CorePart core, bool powered)
    {
        var offers = _offerScratch;
        offers.Clear();
        foreach (var radiator in layout.Radiators)
        {
            if (!Serves(core, radiator) || !RadiatorWorks(entry, radiator, powered))
                continue;
            var served = 0;
            foreach (var other in layout.Cores)
                if (Serves(other, radiator))
                    served++;
            offers.Add(new RadiatorOffer(
                radiator.Spec.MaxEnergyTransfer * CoreHeatModel.KilowattsPerConfigUnit / SysMath.Max(served, 1),
                radiator.Spec.OvercoolFactor));
        }
        return offers;
    }

    /// <summary>
    /// Move the cores of a vessel one step and return the runs the cores allow, each with its thermal efficiency (plans 394 and 687). A vessel with no
    /// core part, or nothing running, no warm core and no passive core, passes through untouched and allocates nothing. <paramref name="announce"/>
    /// posts the overheating message (the primary vessel); <paramref name="powered"/> says whether the radiators have charge.
    /// </summary>
    private void ApplyCoreHeat(
        WorldVessel entry, double deltaTime,
        ref IReadOnlyList<ConverterRun> runs, ref IReadOnlyList<HarvesterRun> harvesters,
        bool announce = false, bool powered = true)
    {
        if (CoreHeatByPartName.Count == 0 || entry.AssemblyParts is not { } parts)
            return;
        var layout = LayoutFor(parts);
        if (layout.Cores.Length == 0)
            return;
        var anyRunning = runs.Count > 0 || harvesters.Count > 0;
        if (!anyRunning && !layout.HasPassive)
        {
            var warm = false;
            foreach (var c in layout.Cores)
                if (_coreKelvin.ContainsKey(c.Id))
                {
                    warm = true;
                    break;
                }
            if (!warm)
                return;
        }

        // The heat load of a core: 1 per running converter, and m (the best engineer aboard) per running drill module, planetary or rock (plan 1385 [P]).
        Dictionary<string, double>? running = null;
        if (anyRunning)
        {
            running = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var r in runs)
                running[r.PartInstanceId] = running.TryGetValue(r.PartInstanceId, out var n) ? n + 1.0 : 1.0;
            foreach (var h in harvesters)
                running[h.PartInstanceId] = running.TryGetValue(h.PartInstanceId, out var n) ? n + h.EngineerMultiplier : h.EngineerMultiplier;
        }

        List<string>? settled = null;
        foreach (var core in layout.Cores)
        {
            var id = core.Id;
            var spec = core.Spec;
            var modules = running is not null && running.TryGetValue(id, out var count) ? count : 0.0;
            var passive = spec.PassiveEnergy is not null;
            var hasState = _coreKelvin.TryGetValue(id, out var kelvin);
            if (modules <= 0 && !hasState && !passive)
                continue;
            var partK = PartKelvin(entry, id);
            if (!hasState)
                kelvin = partK;
            // A core past its shutdown temperature runs nothing, so it cools.
            if (kelvin >= spec.ShutdownKelvin)
                modules = 0.0;
            var offers = OffersFor(entry, layout, core, powered);
            kelvin = CoreHeatModel.Step(spec, kelvin, partK, modules, offers, deltaTime);
            if (announce)
                _coreFlows[id] = (
                    CoreHeatModel.ModuleHeatKw(spec, kelvin, modules) + CoreHeatModel.PassiveHeatKw(spec, kelvin),
                    CoreHeatModel.RadiatorCoolingKw(spec, kelvin, partK, modules > 0, offers));
            if (modules <= 0 && !passive && SysMath.Abs(kelvin - partK) < CoreHeatModel.SettledKelvin)
                (settled ??= new List<string>()).Add(id);
            else
                _coreKelvin[id] = kelvin;
        }
        if (settled is not null)
            foreach (var id in settled)
            {
                _coreKelvin.Remove(id);
                _coreFlows.Remove(id);
            }

        if (announce)
            RecordRadiatorReadout(entry, layout, powered);

        if (running is null)
            return;

        var newRuns = new List<ConverterRun>(runs.Count);
        foreach (var run in runs)
        {
            if (!TryCoreKelvin(entry, run.PartInstanceId, out var core, out var shutdown))
            {
                newRuns.Add(run);
                continue;
            }
            if (core >= shutdown)
            {
                AnnounceShutdown(run.PartInstanceId, announce);
                continue;
            }
            _coreShutdownAnnounced.Remove(run.PartInstanceId);
            newRuns.Add(run with { Efficiency = CoreHeatModel.Efficiency(run.Entry.ThermalEfficiency, core) });
        }
        runs = newRuns;

        var newHarvesters = new List<HarvesterRun>(harvesters.Count);
        foreach (var run in harvesters)
        {
            if (!TryCoreKelvin(entry, run.PartInstanceId, out var core, out var shutdown))
            {
                newHarvesters.Add(run);
                continue;
            }
            if (core >= shutdown)
            {
                AnnounceShutdown(run.PartInstanceId, announce);
                continue;
            }
            _coreShutdownAnnounced.Remove(run.PartInstanceId);
            newHarvesters.Add(run with { Efficiency = CoreHeatModel.Efficiency(run.Entry.ThermalEfficiency, core) });
        }
        harvesters = newHarvesters;
    }

    /// <summary>The install's "Core Overheating - shutting down" (<c>#autoLOC_204715</c>) once per shutdown, for the primary vessel.</summary>
    private void AnnounceShutdown(string partInstanceId, bool announce)
    {
        if (!announce || !_coreShutdownAnnounced.Add(partInstanceId))
            return;
        var text = "Core Overheating - shutting down";
        const string Tag = "#autoLOC_204715";
        if (Localization is { } loc && loc.KeyExists(PartNameResolver.DefaultLanguage, Tag))
        {
            var resolved = loc.Resolve(PartNameResolver.DefaultLanguage, Tag);
            if (!string.IsNullOrWhiteSpace(resolved))
                text = resolved;
        }
        var title = World.Vessels.Count > PrimaryVesselIndex && TryFindPart(World.Vessels[PrimaryVesselIndex], partInstanceId, out var part) && part.PartName is { } name
            ? PartTitleOf(name)
            : "Core";
        PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, text, title);
    }

    /// <summary>What each radiator took in the last step: its offer's share of each core it serves, limited the way the core limits them all.</summary>
    private void RecordRadiatorReadout(WorldVessel entry, CoreLayout layout, bool powered)
    {
        _radiatorKw.Clear();
        foreach (var core in layout.Cores)
        {
            if (!_coreKelvin.TryGetValue(core.Id, out var kelvin))
                continue;
            var spec = core.Spec;
            var partK = PartKelvin(entry, core.Id);
            var running = _coreFlows.TryGetValue(core.Id, out var flows) && flows.HeatKw > 0 && kelvin < spec.ShutdownKelvin;
            var target = running ? spec.GoalKelvin : partK;
            var raw = 0.0;
            foreach (var r in layout.Radiators)
                if (Serves(core, r) && RadiatorWorks(entry, r, powered))
                    raw += RadiatorShareKw(spec, r, layout, kelvin, target);
            if (raw <= 0)
                continue;
            var scale = SysMath.Min(1.0, spec.MaxCoolantKw / raw);
            foreach (var r in layout.Radiators)
                if (Serves(core, r) && RadiatorWorks(entry, r, powered))
                    _radiatorKw[r.Id] = (_radiatorKw.TryGetValue(r.Id, out var prior) ? prior : 0.0) + scale * RadiatorShareKw(spec, r, layout, kelvin, target);
        }
    }

    private static double RadiatorShareKw(CoreHeatSpec spec, RadiatorPart radiator, CoreLayout layout, double kelvin, double target)
    {
        var served = 0;
        foreach (var other in layout.Cores)
            if (Serves(other, radiator))
                served++;
        var capacity = radiator.Spec.MaxEnergyTransfer * CoreHeatModel.KilowattsPerConfigUnit / SysMath.Max(served, 1);
        var band = SysMath.Max(radiator.Spec.OvercoolFactor * spec.GoalKelvin, 1.0);
        return capacity * SysMath.Clamp((kelvin - target) / band, 0.0, 1.0);
    }

    /// <summary>The core temperature and shutdown temperature of a part, false for a part with no core modelled.</summary>
    private bool TryCoreKelvin(WorldVessel entry, string partInstanceId, out double coreKelvin, out double shutdownKelvin)
    {
        coreKelvin = 0;
        shutdownKelvin = double.PositiveInfinity;
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is not { } name
            || !CoreHeatByPartName.TryGetValue(name, out var spec))
            return false;
        coreKelvin = _coreKelvin.TryGetValue(partInstanceId, out var c) ? c : PartKelvin(entry, partInstanceId);
        shutdownKelvin = spec.ShutdownKelvin;
        return true;
    }

    /// <summary>
    /// The core of a drill, ore processor or RTG for its part window and the harness (plans 394 and 687); null for a part with none. The efficiency
    /// is that of the part's first module with a curve at the core's temperature. The flows are those of the last step (primary vessel).
    /// </summary>
    public CoreHeatStatus? GetCoreHeatStatus(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryCoreKelvin(entry, partInstanceId, out var core, out var shutdown)
            || !TryFindPart(entry, partInstanceId, out var part) || part.PartName is not { } name)
            return null;
        var spec = CoreHeatByPartName[name];
        var (heat, cooling) = vesselIndex == PrimaryVesselIndex && _coreFlows.TryGetValue(partInstanceId, out var f) ? f : (0.0, 0.0);
        var maxCooling = 0.0;
        if (entry.AssemblyParts is { } parts && spec.MaxCoolantKw > 0)
        {
            var layout = LayoutFor(parts);
            foreach (var c in layout.Cores)
                if (string.Equals(c.Id, partInstanceId, StringComparison.Ordinal))
                {
                    foreach (var offer in OffersFor(entry, layout, c, vesselIndex != PrimaryVesselIndex || !IsOutOfPower))
                        maxCooling += offer.CapacityKw;
                    break;
                }
            maxCooling = SysMath.Min(maxCooling, spec.MaxCoolantKw);
        }
        return new CoreHeatStatus(core, spec.GoalKelvin, shutdown, ModuleEfficiencyAt(name, core), core >= shutdown, heat, cooling, maxCooling);
    }

    /// <summary>What a core radiator does, for its part window and the harness (plan 687); null for a part that is not one.</summary>
    public CoreRadiatorStatus? GetCoreRadiatorStatus(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is not { } name
            || !CoreRadiatorByPartName.TryGetValue(name, out var spec))
            return null;
        var powered = vesselIndex != PrimaryVesselIndex || !IsOutOfPower;
        var working = powered
            && (!spec.Deployable || IsDeployedState(entry, partInstanceId))
            && !(entry.BrokenParts is { } broken && broken.TryGetValue(partInstanceId, out var isBroken) && isBroken);
        var cooling = vesselIndex == PrimaryVesselIndex && _radiatorKw.TryGetValue(partInstanceId, out var kw) ? kw : 0.0;
        return new CoreRadiatorStatus(cooling, spec.MaxEnergyTransfer * CoreHeatModel.KilowattsPerConfigUnit, working, spec.ParentCoolingOnly);
    }

    private double ModuleEfficiencyAt(string partName, double coreKelvin)
    {
        if (ConverterEntriesByPartName.TryGetValue(partName, out var modules))
            foreach (var m in modules)
                if (m.ThermalEfficiency is not null)
                    return CoreHeatModel.Efficiency(m.ThermalEfficiency, coreKelvin);
        if (HarvesterEntriesByPartName.TryGetValue(partName, out var drills))
            foreach (var d in drills)
                if (d.ThermalEfficiency is not null)
                    return CoreHeatModel.Efficiency(d.ThermalEfficiency, coreKelvin);
        return 1.0;
    }

    /// <summary>Test and harness seam: set a part's core temperature (plan 394). Returns false for a part with no core.</summary>
    public bool SetCoreTemperature(int vesselIndex, string partInstanceId, double kelvin)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || !TryCoreKelvin(World.Vessels[vesselIndex], partInstanceId, out _, out _))
            return false;
        _coreKelvin[partInstanceId] = kelvin;
        return true;
    }

    /// <summary>Plan 687: write each vessel's warm cores onto its world record as thermal energy (the original's <c>CoreThermalEnergy</c>, kJ) so a save holds them.</summary>
    private void SyncCoreEnergiesToWorld()
    {
        var specs = CoreHeatByPartName;
        for (var vi = 0; vi < World.Vessels.Count; vi++)
        {
            Dictionary<string, double>? energies = null;
            if (_coreKelvin.Count > 0 && World.Vessels[vi].AssemblyParts is { } parts)
                foreach (var part in parts)
                    if (part.PartName is { } name && specs.TryGetValue(name, out var spec) && _coreKelvin.TryGetValue(part.PartInstanceId, out var kelvin))
                        (energies ??= new Dictionary<string, double>(StringComparer.Ordinal))[part.PartInstanceId] = CoreHeatModel.SavedEnergyKj(spec, kelvin);
            if (energies is not null || World.Vessels[vi].CoreEnergies is not null)
                World.SetCoreEnergies(vi, energies);
        }
    }

    /// <summary>Plan 687: take the saved thermal energy of each core back into the session's core temperatures (after a load).</summary>
    private void LoadCoreEnergiesFromWorld()
    {
        _coreKelvin.Clear();
        _coreFlows.Clear();
        var specs = CoreHeatByPartName;
        foreach (var entry in World.Vessels)
        {
            if (entry.CoreEnergies is not { Count: > 0 } energies || entry.AssemblyParts is not { } parts)
                continue;
            foreach (var part in parts)
                if (part.PartName is { } name && specs.TryGetValue(name, out var spec) && energies.TryGetValue(part.PartInstanceId, out var energy)
                    && !double.IsNaN(energy) && !double.IsInfinity(energy))
                    _coreKelvin[part.PartInstanceId] = CoreHeatModel.KelvinOfSavedEnergy(spec, energy);
        }
    }
}
