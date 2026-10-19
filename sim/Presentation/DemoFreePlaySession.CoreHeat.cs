// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Thermal;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// What a drill's or ore processor's core reads out right now (plan 394): its temperature, the goal it heats toward, the temperature it shuts
/// down above, the thermal efficiency of its modules at this temperature and whether it is shut down.
/// </summary>
public readonly record struct CoreHeatStatus(double CoreKelvin, double GoalKelvin, double ShutdownKelvin, double Efficiency, bool ShutDown);

/// <summary>
/// Plan 394: core heat for the surface drills and ore processors (<see cref="CoreHeatModel"/>). A running module warms its part's core toward
/// the part's goal; the core's temperature through the module's <c>ThermalEfficiency</c> curve multiplies what the module makes
/// (<see cref="ResourceConverterSystem"/>); above <c>CoreShutdownTemp</c> the module does not run until the core has cooled.
/// <para>
/// State is the <see cref="_coreKelvin"/> map, part id to kelvin, only for cores that differ from their part's temperature; a core that has
/// settled drops out, and a part with no entry reads as its part temperature. It is not saved: a loaded craft starts with cold cores, so a
/// drill that was warm when saved spends its warm-up again (a recorded simplification).
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private IReadOnlyDictionary<string, CoreHeatSpec>? _coreHeatByPartName;
    private readonly Dictionary<string, double> _coreKelvin = new(StringComparer.Ordinal);

    /// <summary>Cores by part name for the parts that carry converter or harvester modules, built once from the catalogue.</summary>
    private IReadOnlyDictionary<string, CoreHeatSpec> CoreHeatByPartName
    {
        get
        {
            if (_coreHeatByPartName is not null)
                return _coreHeatByPartName;
            var dict = new Dictionary<string, CoreHeatSpec>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
            {
                foreach (var kvp in _partCatalogueByName)
                {
                    if ((ConverterEntriesByPartName.ContainsKey(kvp.Key) || HarvesterEntriesByPartName.ContainsKey(kvp.Key))
                        && CoreHeatData.ReadPart(kvp.Value) is { } spec)
                        dict[kvp.Key] = spec;
                }
            }
            return _coreHeatByPartName = dict;
        }
    }

    private static double PartKelvin(WorldVessel entry, string partInstanceId) =>
        entry.PartTemperatures is { } temps && temps.TryGetValue(partInstanceId, out var t) ? t : PartThermalModel.SpaceAmbientKelvin;

    /// <summary>
    /// Move the cores of a vessel's drills and processors one step and return the runs the cores allow, each with its thermal efficiency
    /// (plan 394). A vessel with no core part, or nothing running and no warm core, passes through untouched and allocates nothing.
    /// </summary>
    private void ApplyCoreHeat(
        WorldVessel entry, double deltaTime,
        ref IReadOnlyList<ConverterRun> runs, ref IReadOnlyList<HarvesterRun> harvesters)
    {
        var cores = CoreHeatByPartName;
        if (cores.Count == 0 || entry.AssemblyParts is not { } parts)
            return;
        if (runs.Count == 0 && harvesters.Count == 0 && _coreKelvin.Count == 0)
            return;

        HashSet<string>? running = null;
        if (runs.Count > 0 || harvesters.Count > 0)
        {
            running = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in runs)
                running.Add(r.PartInstanceId);
            foreach (var h in harvesters)
                running.Add(h.PartInstanceId);
        }

        List<string>? settled = null;
        foreach (var part in parts)
        {
            if (part.PartName is not { } name || !cores.TryGetValue(name, out var spec))
                continue;
            var id = part.PartInstanceId;
            var isRunning = running is not null && running.Contains(id);
            var hasState = _coreKelvin.TryGetValue(id, out var core);
            if (!isRunning && !hasState)
                continue;
            var partK = PartKelvin(entry, id);
            if (!hasState)
                core = partK;
            // A core past its shutdown temperature runs nothing, so it cools.
            var heating = isRunning && core < spec.ShutdownKelvin;
            core = CoreHeatModel.Step(core, partK, spec.GoalKelvin, heating, deltaTime);
            if (!heating && System.Math.Abs(core - partK) < CoreHeatModel.SettledKelvin)
                (settled ??= new List<string>()).Add(id);
            else
                _coreKelvin[id] = core;
        }
        if (settled is not null)
            foreach (var id in settled)
                _coreKelvin.Remove(id);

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
                continue;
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
                continue;
            newHarvesters.Add(run with { Efficiency = CoreHeatModel.Efficiency(run.Entry.ThermalEfficiency, core) });
        }
        harvesters = newHarvesters;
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
    /// The core of a drill or ore processor for its part window and the harness (plan 394); null for a part with none. The efficiency is
    /// that of the part's first module with a curve at the core's temperature.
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
        return new CoreHeatStatus(core, spec.GoalKelvin, shutdown, ModuleEfficiencyAt(name, core), core >= shutdown);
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
}
