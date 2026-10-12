using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What a resource converter reads out right now (plan 195): switched on, the output fraction and EC/s.</summary>
public readonly record struct ConverterStatus(bool On, double Fraction, double EcPerSecond, double EcPerSecondAtFull);

/// <summary>
/// Plan 195: resource converters (the fuel cells) burn tank propellant for electric charge.
/// <para>
/// <b>State.</b> On/off lives on <see cref="WorldVessel.ConverterStates"/> (sparse, part id to true) like the lights, so
/// staging and decoupling partition it and a flight save keeps it. It starts from the craft's <c>IsActivated</c> (stock:
/// off) and a part action ("Start" / "Stop") flips it.
/// </para>
/// <para>
/// <b>Step.</b> <see cref="ResourceConverterSystem.Step"/> runs before <see cref="ElectricalSystem.StepPool"/> on all
/// three electrical paths (powered flight, rails of the primary, catch-up of any vessel), burns the inputs from the
/// inventory and hands the charge made to the pool as generation.
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The action id that starts or stops one resource converter (plan 195).</summary>
    public const string ActionToggleConverter = "ToggleConverter";

    private IReadOnlyDictionary<string, IReadOnlyList<ResourceConverterEntry>>? _converterEntriesByPartName;

    // The primary's converters' output fraction by part id at the last electrical step (readout only).
    private Dictionary<string, double> _lastConverterFractions = new(StringComparer.Ordinal);

    /// <summary>Modelled converter modules by part name, built once from the catalogue (plan 195).</summary>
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
                    var entries = ResourceConverterData.ReadPart(kvp.Value);
                    if (entries.Count > 0)
                        dict[kvp.Key] = entries;
                }
            }
            return _converterEntriesByPartName = dict;
        }
    }

    /// <summary>Whether a part carries a converter module this session models (a fuel cell).</summary>
    public bool IsConverterPart(string partName) =>
        partName is not null && ConverterEntriesByPartName.ContainsKey(partName);

    /// <summary>Whether a converter is switched on (false for a part that is not a converter).</summary>
    public bool IsConverterOn(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && partInstanceId is not null
        && World.Vessels[vesselIndex].ConverterStates is { } states
        && states.TryGetValue(partInstanceId, out var on) && on;

    /// <summary>
    /// Switch one converter on or off (plan 195). Returns null on success, or why not. Nothing refuses a start: a
    /// converter with no fuel or a full battery simply runs at fraction 0 until it can.
    /// </summary>
    public string? SetConverter(int vesselIndex, string partInstanceId, bool on)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsConverterPart(part.PartName))
            return "not a converter";

        var dict = entry.ConverterStates is { } existing
            ? new Dictionary<string, bool>(existing, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        if (on)
            dict[partInstanceId] = true;
        else
            dict.Remove(partInstanceId);
        World.SetConverterStates(vesselIndex, dict.Count > 0 ? dict : null);
        return null;
    }

    /// <summary>The running converter modules of a vessel (those switched on), in part order.</summary>
    private List<ConverterRun> RunningConverters(WorldVessel entry)
    {
        var runs = new List<ConverterRun>();
        if (entry.ConverterStates is not { Count: > 0 } states || entry.AssemblyParts is not { } parts)
            return runs;
        var byName = ConverterEntriesByPartName;
        foreach (var part in parts)
        {
            if (part.PartName is { } name
                && states.TryGetValue(part.PartInstanceId, out var on) && on
                && byName.TryGetValue(name, out var modules))
            {
                foreach (var module in modules)
                    runs.Add(new ConverterRun(part.PartInstanceId, module));
            }
        }
        return runs;
    }

    /// <summary>
    /// Step a vessel's running converters (plan 195) on <paramref name="inventory"/> and return the inventory after
    /// the burn with the charge rate (EC/s) to give <see cref="ElectricalSystem.StepPool"/>.
    /// <paramref name="recordReadout"/> is true for the primary on the powered and rails paths.
    /// </summary>
    private (ResourceInventory Inventory, double EcRate) StepConverters(
        WorldVessel entry, ResourceInventory inventory, double deltaTime, bool recordReadout)
    {
        var runs = RunningConverters(entry);
        if (runs.Count == 0 || deltaTime <= 0)
        {
            if (recordReadout && _lastConverterFractions.Count > 0)
                _lastConverterFractions = new Dictionary<string, double>(StringComparer.Ordinal);
            return (inventory, 0.0);
        }
        var result = ResourceConverterSystem.Step(inventory, runs, deltaTime);
        if (recordReadout)
        {
            _lastConverterFractions = new Dictionary<string, double>(result.Fractions, StringComparer.Ordinal);
        }
        return (result.Inventory, result.ElectricChargeMade / deltaTime);
    }

    /// <summary>
    /// Readout of a primary-vessel converter for its part window and the harness (plan 195): on/off, the output
    /// fraction <c>f</c> of the last electrical step, and EC/s (<c>f</c> times the full rate). Null for a part that is
    /// not a modelled converter.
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
                full += output.Ratio;

        var on = IsConverterOn(vesselIndex, partInstanceId);
        var f = on && vesselIndex == PrimaryVesselIndex && _lastConverterFractions.TryGetValue(partInstanceId, out var last)
            ? last
            : 0.0;
        return new ConverterStatus(on, f, f * full, full);
    }
}
