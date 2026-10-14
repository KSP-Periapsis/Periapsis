// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC consumer data read from <c>ModuleLight</c>.
/// Follows the corpus-validated pattern of <see cref="ReactionWheelData"/>:
/// <list type="bullet">
/// <item>Module name constant (not hardcoded per-part).</item>
/// <item><c>MODULE { ... }&gt;</c> filter on <c>SourceNode.Nodes</c>.</item>
/// <item>Reads real config key names.</item>
/// <item><c>BuildByPartName</c> + <c>SumConsumption</c> two-function shape.</item>
/// <item>Null safety: returns empty when the catalogue is unknown.</item>
/// </list>
/// <para>
/// Stock key read: <c>resourceAmount</c> — EC/sec consumed per instance while on.
/// Mod lights are accepted if they carry the module and <c>resourceAmount</c> keys, but not
/// validated against real .cfg instances.
/// </para>
/// </summary>
public static class EcConsumerData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleNameLight = "ModuleLight";
    public const string KeyResourceAmount = "resourceAmount";

    /// <summary>
    /// Build-by-part-name join used by the simulation session.
    /// Null safety: returns empty when <paramref name="parts"/> is null or empty.
    /// </summary>
    public static IReadOnlyDictionary<string, EcConsumerEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, EcConsumerEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>
    /// Pooled EC consumption (EC/sec) for the given vessel parts when all consumers are on.
    /// Zero quando no consumers are present, or when the join is unavailable.
    /// </summary>
    public static double SumConsumption(
        IReadOnlyDictionary<string, EcConsumerEntry> byPartName,
        IEnumerable<string> partNames)
    {
        Guard.ThrowIfNull(byPartName);
        Guard.ThrowIfNull(partNames);

        double total = 0;
        foreach (var name in partNames)
        {
            if (name is null || !byPartName.TryGetValue(name, out var entry))
                continue;
            total += entry.RatePerInstance;
        }
        return total;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out EcConsumerEntry entry)
    {
        entry = default;

        double rate = 0;
        bool found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0
                || !string.Equals(names[0], ModuleNameLight, StringComparison.Ordinal))
                continue;

            found = true;

            var rateVals = node.GetValues(KeyResourceAmount);
            if (rateVals.Count > 0
                && double.TryParse(rateVals[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var r))
                rate += r;
        }

        if (!found || rate <= 0)
            return false;

        entry = new EcConsumerEntry(part.JoinKey, ModuleNameLight, rate);
        return true;
    }
}

/// <summary>
/// Per-part EC consumer specification, read from <c>ModuleLight</c>.
/// </summary>
public readonly record struct EcConsumerEntry(
    /// <summary>Part name that identified this entry.</summary>
    string PartName,
    /// <summary>Module type name (e.g. "ModuleLight").</summary>
    string ModuleType,
    /// <summary>EC consumed per second per instance of this part when its module is on (EC/sec).</summary>
    double RatePerInstance);
