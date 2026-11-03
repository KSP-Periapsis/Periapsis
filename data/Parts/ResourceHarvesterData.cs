// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The modelled part of one <c>ModuleResourceHarvester</c> (plan 208 M2, docs/25 §2): a surface drill.
/// </summary>
/// <param name="ModuleIndex">Position among the part's <c>ModuleResourceHarvester</c> modules (always 0 in the stock install: 2 modules over 2 parts).</param>
/// <param name="ResourceName">What it digs (<c>ResourceName</c>; <c>Ore</c> on both drills). There is no <c>OUTPUT_RESOURCE</c> node.</param>
/// <param name="HarvesterType">The raw <c>HarvesterType</c> (0 on both drills) [P].</param>
/// <param name="Efficiency">Units per second at abundance 1 (<c>Efficiency</c>: 0.3 and 1.5) [H].</param>
/// <param name="HarvestThreshold">Abundance fraction below which nothing is made (<c>HarvestThreshold</c>, 0.025 on one drill, absent on the other: 0) [H].</param>
/// <param name="Inputs">The <c>INPUT_RESOURCE</c> nodes: <c>ElectricCharge</c> at <c>Ratio</c> 3 and 15.</param>
/// <param name="AutoShutdown">The <c>AutoShutdown</c> flag (true on both drills), kept; nothing reads it yet.</param>
/// <param name="ThermalEfficiency">Plan 394: the <c>ThermalEfficiency</c> curve (core kelvin to an output multiplier; 0.1, 0.1, 1, 0.1, 0 at 0, 250, 500, 750, 1000 K on both drills), or null.</param>
public sealed record ResourceHarvesterEntry(
    int ModuleIndex,
    string ResourceName,
    int HarvesterType,
    double Efficiency,
    double HarvestThreshold,
    IReadOnlyList<ConverterFlow> Inputs,
    bool AutoShutdown,
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? ThermalEfficiency = null,
    SpecialistBonus? Specialist = null);

/// <summary>Reads <c>ModuleResourceHarvester</c> from part definitions (docs/25 §2).</summary>
public static class ResourceHarvesterData
{
    public const string ModuleName = "ModuleResourceHarvester";

    /// <summary>Part join key to its harvester modules. Parts with none are absent.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ResourceHarvesterEntry>> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, IReadOnlyList<ResourceHarvesterEntry>>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var entries = ReadPart(part);
            if (entries.Count > 0)
                dict[part.JoinKey] = entries;
        }
        return dict;
    }

    /// <summary>The harvester modules of one part, in module order. A module with no readable resource or efficiency is skipped.</summary>
    public static IReadOnlyList<ResourceHarvesterEntry> ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<ResourceHarvesterEntry>();
        var index = 0;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            if (TryRead(node, index, out var entry))
                result.Add(entry);
            index++;
        }
        return result;
    }

    private static bool TryRead(ConfigNode node, int index, out ResourceHarvesterEntry entry)
    {
        entry = null!;
        var resource = node.GetValues("ResourceName");
        var eff = node.GetValues("Efficiency");
        if (resource.Count == 0 || string.IsNullOrWhiteSpace(resource[0])
            || eff.Count == 0 || !TryDouble(eff[0], out var efficiency) || efficiency <= 0)
            return false;

        var type = 0;
        var typeValues = node.GetValues("HarvesterType");
        if (typeValues.Count > 0 && int.TryParse(typeValues[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var t))
            type = t;

        var threshold = 0.0;
        var thresholdValues = node.GetValues("HarvestThreshold");
        if (thresholdValues.Count > 0 && TryDouble(thresholdValues[0], out var h) && h > 0)
            threshold = h;

        var inputs = new List<ConverterFlow>();
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, ResourceConverterData.InputNodeName, StringComparison.Ordinal))
                continue;
            var name = child.GetValues("ResourceName");
            var ratio = child.GetValues("Ratio");
            if (name.Count == 0 || string.IsNullOrWhiteSpace(name[0])
                || ratio.Count == 0 || !TryDouble(ratio[0], out var r) || r <= 0)
                return false;
            var mode = child.GetValues("FlowMode");
            inputs.Add(new ConverterFlow(name[0].Trim(), r,
                mode.Count > 0 && !string.IsNullOrWhiteSpace(mode[0]) ? mode[0].Trim() : null, false));
        }

        var auto = node.GetValues("AutoShutdown");
        entry = new ResourceHarvesterEntry(
            index, resource[0].Trim(), type, efficiency, threshold, inputs,
            auto.Count > 0 && string.Equals(auto[0].Trim(), "true", StringComparison.OrdinalIgnoreCase),
            ResourceConverterData.ReadThermalEfficiency(node), SpecialistBonus.Read(node));
        return true;
    }

    private static bool TryDouble(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        && !double.IsNaN(value) && !double.IsInfinity(value);
}
