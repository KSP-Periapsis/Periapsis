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
/// Battery storage data read from <c>RESOURCE { name = ElectricCharge }</c> blocks.
/// Follows the corpus-validated pattern of <see cref="ReactionWheelData"/>:
/// <list type="bullet">
/// <item>Part-identified join via <c>JoinKey</c>.</item>
/// <item>Null safety: returns empty when the catalogue is unknown.</item>
/// </list>
/// <para>
/// Stock has no <c>ModuleBattery</c> — batteries are plain <c>RESOURCE</c> blocks in
/// <c>z-100Battery.cfg</c>, <c>z-1kBattery.cfg</c>, <c>z-200Battery.cfg</c>,
/// <c>z-400Battery.cfg</c>, and <c>z-4kBattery.cfg</c>.
/// </para>
/// </summary>
public static class BatteryData
{
    public const string ResourceNodeName = "RESOURCE";
    public const string ResourceNameElectricCharge = "ElectricCharge";
    public const string KeyAmount = "amount";
    public const string KeyMaxAmount = "maxAmount";

    /// <summary>
    /// Build-by-part-name join. Null safety: returns empty when <paramref name="parts"/> is null
    /// or empty.
    /// </summary>
    public static IReadOnlyDictionary<string, BatteryEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, BatteryEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>
    /// Pooled EC capacity (total EC stored across all matching parts, in EC units).
    /// Zero when no battery parts are present, or when the join is unavailable.
    /// </summary>
    public static double SumCapacity(
        IReadOnlyDictionary<string, BatteryEntry> byPartName,
        IEnumerable<string> partNames)
    {
        Guard.ThrowIfNull(byPartName);
        Guard.ThrowIfNull(partNames);

        double total = 0;
        foreach (var name in partNames)
        {
            if (name is null || !byPartName.TryGetValue(name, out var entry))
                continue;
            total += entry.MaxAmount;
        }
        return total;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out BatteryEntry entry)
    {
        entry = default;

        double amount = 0;
        double maxAmount = 0;
        bool found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ResourceNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0
                || !string.Equals(names[0], ResourceNameElectricCharge, StringComparison.Ordinal))
                continue;

            found = true;

            var amountVals = node.GetValues(KeyAmount);
            if (amountVals.Count > 0
                && double.TryParse(amountVals[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var a))
                amount = a;

            var maxVals = node.GetValues(KeyMaxAmount);
            if (maxVals.Count > 0
                && double.TryParse(maxVals[0],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var m))
                maxAmount = m;
        }

        if (!found || maxAmount <= 0)
            return false;

        entry = new BatteryEntry(maxAmount, amount);
        return true;
    }
}

/// <summary>
/// Per-part battery storage specification, read from
/// <c>RESOURCE { name = ElectricCharge }</c>.
/// </summary>
public readonly record struct BatteryEntry(
    /// <summary>Maximum EC stored in this part (EC units).</summary>
    double MaxAmount,
    /// <summary>Initial EC charge in this part at build time (EC units).</summary>
    double InitialAmount)
{
    /// <summary>Capacity in EC units (alias for <see cref="MaxAmount"/>).</summary>
    public double CapacityUnits => MaxAmount;
}
