// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC draw data read from a rover wheel motor's nested <c>RESOURCE { name = ElectricCharge }</c>, on
/// <c>ModuleWheelMotor</c> or the combined <c>ModuleWheelMotorSteering</c> (docs/22 §3.5: a rate on 5 of 5
/// motor parts, 1.0–5.0 EC/sec, with <c>idleDrain = 0.0</c> on 5 of 5). How the rate scales with the drive
/// command is [H] in plan 076 (proportional to the drive command's magnitude).
/// </summary>
public static class WheelMotorEcData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleWheelMotor";
    public const string SteeringModuleName = "ModuleWheelMotorSteering";
    public const string ResourceNodeName = "RESOURCE";
    public const string KeyResourceName = "name";
    public const string KeyRate = "rate";

    /// <summary>Build-by-part-name join. Parts with no qualifying draw are absent.</summary>
    public static IReadOnlyDictionary<string, WheelMotorEcEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, WheelMotorEcEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    internal static bool TryReadPart(PartDefinition part, out WheelMotorEcEntry entry)
    {
        entry = default;
        double ecRate = 0;
        var found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0
                || (!string.Equals(names[0], ModuleName, StringComparison.Ordinal)
                    && !string.Equals(names[0], SteeringModuleName, StringComparison.Ordinal)))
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
                    && double.TryParse(rateVals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var r))
                    ecRate += r;
            }
        }

        if (!found || ecRate <= 0)
            return false;

        entry = new WheelMotorEcEntry(ecRate);
        return true;
    }
}

/// <summary>Per-part rover wheel motor EC draw specification.</summary>
public readonly record struct WheelMotorEcEntry(
    /// <summary>EC consumed per second at full drive command (EC/sec).</summary>
    double EcRatePerSecond);
