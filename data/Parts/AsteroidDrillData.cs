// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The modelled part of one <c>ModuleAsteroidDrill</c> (plan 697, docs/41 §6.2): an asteroid harvester. The two stock drills carry it beside their surface
/// <c>ModuleResourceHarvester</c> (and a <c>ModuleCometDrill</c> with the same keys); it has no <c>ResourceName</c>, the resource comes from the rock (<c>Ore</c>).
/// </summary>
/// <param name="Efficiency">The <c>Efficiency</c> (1 and 5): ore units per second per unit of the rock's ore share [H].</param>
/// <param name="PowerConsumption">The <c>PowerConsumption</c> (0.3 and 1.5): electric charge units per second at full output [H: the unit is not stated].</param>
/// <param name="ImpactRangeMetres">The <c>ImpactRange</c> (1.5 and 5 m): how far from the drill's impact transform the rock may be.</param>
/// <param name="DirectAttach">The <c>DirectAttach</c> flag (false on both): when false, the rock only has to be part of the same vessel [P].</param>
/// <param name="ThermalEfficiency">Plan 1385: the module's <c>ThermalEfficiency</c> curve (the same one as the part's surface harvester), or null.</param>
public sealed record AsteroidDrillEntry(
    double Efficiency, double PowerConsumption, double ImpactRangeMetres, bool DirectAttach,
    IReadOnlyList<Periapsis.Sim.Curves.Keyframe>? ThermalEfficiency = null,
    SpecialistBonus? Specialist = null);

/// <summary>Reads <c>ModuleAsteroidDrill</c> from part definitions (docs/41 §6.2).</summary>
public static class AsteroidDrillData
{
    /// <summary>The module's name, a byte-matched data literal.</summary>
    public const string ModuleName = "ModuleAsteroidDrill";

    /// <summary>The asteroid drill of a part, or null when it has none (or no readable <c>Efficiency</c>).</summary>
    public static AsteroidDrillEntry? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            if (!TryDouble(node, "Efficiency", out var efficiency) || efficiency <= 0)
                return null;
            TryDouble(node, "PowerConsumption", out var power);
            TryDouble(node, "ImpactRange", out var range);
            var direct = node.GetValues("DirectAttach");
            return new AsteroidDrillEntry(efficiency, System.Math.Max(0.0, power), System.Math.Max(0.0, range),
                direct.Count > 0 && string.Equals(direct[0].Trim(), "true", StringComparison.OrdinalIgnoreCase),
                ResourceConverterData.ReadThermalEfficiency(node), SpecialistBonus.Read(node));
        }
        return null;
    }

    private static bool TryDouble(ConfigNode node, string key, out double value)
    {
        value = 0;
        var values = node.GetValues(key);
        return values.Count > 0
            && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
