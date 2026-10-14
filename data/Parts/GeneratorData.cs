// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC generator data read from <c>ModuleGenerator</c>. Covers RTGs and launch clamps that
/// produce <c>ElectricCharge</c> as an <c>OUTPUT_RESOURCE</c> (docs/22 §1.2).
/// Only <c>isAlwaysActive = true</c> generators with no <c>INPUT_RESOURCE</c> are modelled;
/// fuel cells (which need input resources) are recorded but not built here (plan 076 Block F).
/// </summary>
public static class GeneratorData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleGenerator";
    public const string KeyIsAlwaysActive = "isAlwaysActive";
    public const string KeyIsGroundFixture = "isGroundFixture";
    public const string OutputNodeName = "OUTPUT_RESOURCE";
    public const string KeyResourceName = "name";
    public const string KeyRate = "rate";

    /// <summary>
    /// Build-by-part-name join. Parts with no qualifying generator are absent.
    /// </summary>
    public static IReadOnlyDictionary<string, GeneratorEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, GeneratorEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out GeneratorEntry entry)
    {
        entry = default;

        bool isAlwaysActive = false;
        bool isGroundFixture = false;
        double ecRate = 0;
        bool hasInputResource = false;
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

            var activeVals = node.GetValues(KeyIsAlwaysActive);
            if (activeVals.Count > 0
                && string.Equals(activeVals[0], "true", StringComparison.OrdinalIgnoreCase))
                isAlwaysActive = true;

            var groundVals = node.GetValues(KeyIsGroundFixture);
            if (groundVals.Count > 0
                && string.Equals(groundVals[0], "true", StringComparison.OrdinalIgnoreCase))
                isGroundFixture = true;

            // Check for INPUT_RESOURCE blocks — generators with inputs are fuel cells, not RTGs.
            foreach (var child in node.Nodes)
            {
                if (string.Equals(child.Name, "INPUT_RESOURCE", StringComparison.Ordinal))
                    hasInputResource = true;
            }
        }

        if (!found || !isAlwaysActive || hasInputResource)
            return false;

        // Read OUTPUT_RESOURCE blocks for ElectricCharge.
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0
                || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;

            foreach (var child in node.Nodes)
            {
                if (!string.Equals(child.Name, OutputNodeName, StringComparison.Ordinal))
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

        if (ecRate <= 0)
            return false;

        entry = new GeneratorEntry(ecRate, isGroundFixture);
        return true;
    }
}

/// <summary>
/// Per-part generator specification (RTG or ground fixture), read from <c>ModuleGenerator</c>.
/// </summary>
public readonly record struct GeneratorEntry(
    /// <summary>EC generated per second (EC/sec).</summary>
    double EcRatePerSecond,
    /// <summary>True when this is a ground fixture (launch clamp), not a flyable part.</summary>
    bool IsGroundFixture);
