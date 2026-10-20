// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// EC draw data read from <c>ModuleCommand</c> nested <c>RESOURCE { name = ElectricCharge }</c>
/// (docs/22 §3.1). Only uncrewed command parts (<c>minimumCrew = 0</c>) draw EC; crewed parts
/// carry no draw. Hibernation (plan 197) is read by <see cref="ReadHibernation"/>.
/// </summary>
public static class CommandModuleData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "ModuleCommand";
    public const string KeyMinimumCrew = "minimumCrew";
    public const string ResourceNodeName = "RESOURCE";
    public const string KeyResourceName = "name";
    public const string KeyRate = "rate";

    /// <summary>
    /// Build-by-part-name join. Parts with no qualifying draw are absent.
    /// </summary>
    public static IReadOnlyDictionary<string, CommandModuleEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, CommandModuleEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>
    /// Whether <paramref name="part"/> carries a <c>ModuleCommand</c> module at all (plan 089): any pod, cockpit or
    /// probe core, crewed or not. Unlike <see cref="BuildByPartName"/> this ignores the EC draw, which only some
    /// command parts have.
    /// </summary>
    public static bool HasCommandModule(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The crew a command part needs to be flown by a person (plan 429, commnet step 05): the <c>minimumCrew</c> of its <c>ModuleCommand</c>, 0 when the module states none (a probe core
    /// states 0), or null when the part has no <c>ModuleCommand</c>. A vessel is "crewed" for the network when a part with a minimum above 0 has that many people aboard.
    /// </summary>
    public static int? MinimumCrew(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;
            var crewVals = node.GetValues(KeyMinimumCrew);
            return crewVals.Count > 0 && int.TryParse(crewVals[0], out var crew) ? System.Math.Max(0, crew) : 0;
        }
        return null;
    }

    /// <summary>The part key that says a command part can hibernate (plan 197).</summary>
    public const string KeyHasHibernation = "hasHibernation";

    /// <summary>The part key for the fraction of the normal draw that a hibernating part keeps (plan 197).</summary>
    public const string KeyHibernationMultiplier = "hibernationMultiplier";

    /// <summary>
    /// The fraction of its normal draw a hibernating part keeps when its data gives no multiplier (plan 197). [H]:
    /// the low end of the values the data does give; no key in the data names it.
    /// </summary>
    public const double DefaultHibernationMultiplier = 0.001;

    /// <summary>
    /// Whether <paramref name="part"/> can hibernate, and the draw fraction it keeps while it does (plan 197):
    /// <c>hasHibernation = True</c> on its <c>ModuleCommand</c>, with <c>hibernationMultiplier</c> or
    /// <see cref="DefaultHibernationMultiplier"/>. Null when the part cannot (17 of the 35 command parts can).
    /// </summary>
    public static HibernationSpec? ReadHibernation(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;
            var has = node.GetValues(KeyHasHibernation);
            if (has.Count == 0 || !string.Equals(has[0].Trim(), "true", StringComparison.OrdinalIgnoreCase))
                continue;
            var multiplier = DefaultHibernationMultiplier;
            var mult = node.GetValues(KeyHibernationMultiplier);
            if (mult.Count > 0
                && double.TryParse(mult[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var m)
                && m >= 0)
                multiplier = m;
            return new HibernationSpec(multiplier);
        }
        return null;
    }

    internal static bool TryReadPart(
        PartDefinition part,
        out CommandModuleEntry entry)
    {
        entry = default;

        int minimumCrew = -1;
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

            var crewVals = node.GetValues(KeyMinimumCrew);
            if (crewVals.Count > 0
                && int.TryParse(crewVals[0], out var crew))
                minimumCrew = crew;

            // Read nested RESOURCE blocks for ElectricCharge.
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

        // Only uncrewed command parts draw EC (docs/22 §3.1: crewed = no draw).
        if (!found || minimumCrew != 0 || ecRate <= 0)
            return false;

        entry = new CommandModuleEntry(ecRate);
        return true;
    }
}

/// <summary>
/// Per-part command module EC draw specification.
/// </summary>
public readonly record struct CommandModuleEntry(
    /// <summary>EC consumed per second (EC/sec).</summary>
    double EcRatePerSecond);

/// <summary>A command part's hibernation (plan 197): the fraction of its normal draw it keeps while asleep.</summary>
public readonly record struct HibernationSpec(double DrawMultiplier);
