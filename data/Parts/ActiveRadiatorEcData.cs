// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC draw data read from <c>ModuleActiveRadiator</c> nested <c>RESOURCE { name = ElectricCharge }</c>
/// (docs/22 §3.6). 6 parts, all carrying a nested draw rate (0.025–0.5 EC/sec).
/// </summary>
public static class ActiveRadiatorEcData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleActiveRadiator";
    public const string ResourceNodeName = "RESOURCE";
    public const string KeyResourceName = "name";
    public const string KeyRate = "rate";

    /// <summary>
    /// Build-by-part-name join. Parts with no qualifying draw are absent.
    /// </summary>
    public static IReadOnlyDictionary<string, ActiveRadiatorEcEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, ActiveRadiatorEcEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out ActiveRadiatorEcEntry entry)
    {
        entry = default;

        double ecRate = 0;
        bool found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0
                || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;

            found = true;

            foreach (var child in node.Nodes)
            {
                if (!string.Equals(child.Name, ResourceNodeName, StringComparison.Ordinal))
                    continue;

                var resNames = child.GetValues(KeyResourceName);
                if (resNames.Count == 0
                    || !string.Equals(resNames[0], "ElectricCharge", StringComparison.Ordinal))
                    continue;

                var rateVals = child.GetValues(KeyRate);
                if (rateVals.Count > 0
                    && double.TryParse(rateVals[0],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var r))
                    ecRate += r;
            }
        }

        if (!found || ecRate <= 0)
            return false;

        entry = new ActiveRadiatorEcEntry(ecRate);
        return true;
    }
}

/// <summary>
/// Per-part active radiator EC draw specification.
/// </summary>
public readonly record struct ActiveRadiatorEcEntry(
    /// <summary>EC consumed per second while active (EC/sec).</summary>
    double EcRatePerSecond);
