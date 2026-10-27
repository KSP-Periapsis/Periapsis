// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// What a core radiator takes from a core (plan 687, docs/25 §12.2): <c>ModuleActiveRadiator</c>'s <c>maxEnergyTransfer</c>,
/// <c>overcoolFactor</c> and <c>parentCoolingOnly</c>, and whether the part is a folding radiator that must be deployed first.
/// </summary>
/// <param name="MaxEnergyTransfer"><c>maxEnergyTransfer</c> as the config states it (2500 to 50000; watts, so kW is a thousandth [H]).</param>
/// <param name="OvercoolFactor"><c>overcoolFactor</c> (0.25 on all six): a radiator cools a core to this share of the way below its goal [H].</param>
/// <param name="ParentCoolingOnly"><c>parentCoolingOnly</c>: the panel cools only the part it is attached to and the parts attached to it; false cools every core on the vessel.</param>
/// <param name="IsCoreRadiator"><c>isCoreRadiator</c> (true on all six).</param>
/// <param name="Deployable">The part has <c>ModuleDeployableRadiator</c>: it cools only once deployed.</param>
public readonly record struct CoreRadiatorSpec(
    double MaxEnergyTransfer,
    double OvercoolFactor,
    bool ParentCoolingOnly,
    bool IsCoreRadiator,
    bool Deployable);

/// <summary>Reads <c>ModuleActiveRadiator</c> and <c>ModuleDeployableRadiator</c> from part definitions (plan 687).</summary>
public static class CoreRadiatorData
{
    public const string ModuleName = "ModuleActiveRadiator";
    public const string DeployableModuleName = "ModuleDeployableRadiator";

    /// <summary>Part join key to its radiator. Parts with none are absent.</summary>
    public static IReadOnlyDictionary<string, CoreRadiatorSpec> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, CoreRadiatorSpec>(StringComparer.Ordinal);
        foreach (var part in parts)
            if (ReadPart(part) is { } spec)
                dict[part.JoinKey] = spec;
        return dict;
    }

    /// <summary>The radiator of a part, or null when it has no <c>ModuleActiveRadiator</c> that names a positive <c>maxEnergyTransfer</c>.</summary>
    public static CoreRadiatorSpec? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        ConfigNode? active = null;
        var deployable = false;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var name = names[0].Trim();
            if (active is null && string.Equals(name, ModuleName, StringComparison.Ordinal))
                active = node;
            else if (string.Equals(name, DeployableModuleName, StringComparison.Ordinal))
                deployable = true;
        }
        if (active is null)
            return null;
        var transfer = Read(active, "maxEnergyTransfer", 0.0);
        if (transfer <= 0)
            return null;
        return new CoreRadiatorSpec(
            transfer,
            Read(active, "overcoolFactor", 0.25),
            ReadBool(active, "parentCoolingOnly", false),
            ReadBool(active, "isCoreRadiator", true),
            deployable);
    }

    private static double Read(ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0
            && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
    }

    private static bool ReadBool(ConfigNode node, string key, bool fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0 ? string.Equals(values[0].Trim(), "true", StringComparison.OrdinalIgnoreCase) : fallback;
    }
}
