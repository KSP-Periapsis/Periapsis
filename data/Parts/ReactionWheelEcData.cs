// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC draw data read from <c>ModuleReactionWheel</c> nested <c>RESOURCE { name = ElectricCharge }</c>
/// (docs/22 §3.2). 24 of 24 reaction wheel parts carry a nested draw rate (0.03–1.0 EC/sec).
/// How the rate scales with torque demand is [H] in plan 076 (proportional to max axis demand fraction).
/// </summary>
public static class ReactionWheelEcData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleReactionWheel";
    public const string ResourceNodeName = "RESOURCE";
    public const string KeyResourceName = "name";
    public const string KeyRate = "rate";

    /// <summary>
    /// Build-by-part-name join. Parts with no qualifying draw are absent.
    /// </summary>
    public static IReadOnlyDictionary<string, ReactionWheelEcEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, ReactionWheelEcEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out ReactionWheelEcEntry entry)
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

        entry = new ReactionWheelEcEntry(ecRate);
        return true;
    }
}

/// <summary>
/// Per-part reaction wheel EC draw specification.
/// </summary>
public readonly record struct ReactionWheelEcEntry(
    /// <summary>EC consumed per second at full torque demand (EC/sec).</summary>
    double EcRatePerSecond);
