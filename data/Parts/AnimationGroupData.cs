// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The deploy-relevant part of one <c>ModuleAnimationGroup</c> (plan 208 M2, docs/25 §3): its two clip names and its
/// <c>moduleType</c> ("Drill", "Converter", "Scanner").
/// </summary>
/// <param name="DeployAnimationName">The deploy clip (<c>deployAnimationName</c>), or null when empty or absent (the ore processor has none).</param>
/// <param name="ActiveAnimationName">The running clip (<c>activeAnimationName</c>), or null.</param>
/// <param name="ModuleType">The raw <c>moduleType</c> (a localisation tag in the stock install, <c>#autoLOC_7001228</c> on the drills), or null.</param>
/// <param name="HasHarvester">Whether the part also carries a <c>ModuleResourceHarvester</c>.</param>
public sealed record AnimationGroupEntry(
    string? DeployAnimationName, string? ActiveAnimationName, string? ModuleType, bool HasHarvester = false)
{
    /// <summary>
    /// True for the parts plan 208 deploys: a surface drill whose group names a deploy clip. Decided by the harvester
    /// module, not by <c>moduleType</c>, which is a localisation tag and so says nothing without the dictionary (the
    /// scanners and the ground anchor have deploy clips too and stay out of scope).
    /// </summary>
    public bool IsDrillDeploy => DeployAnimationName is not null && HasHarvester;
}

/// <summary>Reads <c>ModuleAnimationGroup</c> (docs/25 §3: 6 modules over 6 parts).</summary>
public static class AnimationGroupData
{
    public const string ModuleName = "ModuleAnimationGroup";

    /// <summary>Drag-cube labels of a drill's deploy cubes (docs/25 §3): <c>DEPLOY_A</c> is deployed, <c>DEPLOY_B</c> retracted [H].</summary>
    public const string DeployedCubeLabel = "DEPLOY_A", RetractedCubeLabel = "DEPLOY_B";

    /// <summary>The part's first animation-group module, or null.</summary>
    public static AnimationGroupEntry? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        ConfigNode? group = null;
        var harvester = false;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var name = names[0].Trim();
            if (group is null && string.Equals(name, ModuleName, StringComparison.Ordinal))
                group = node;
            else if (string.Equals(name, ResourceHarvesterData.ModuleName, StringComparison.Ordinal))
                harvester = true;
        }
        return group is null
            ? null
            : new AnimationGroupEntry(
                Value(group, "deployAnimationName"), Value(group, "activeAnimationName"), Value(group, "moduleType"), harvester);
    }

    /// <summary>Part join key to its animation group, for every part that has one.</summary>
    public static IReadOnlyDictionary<string, AnimationGroupEntry> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, AnimationGroupEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
            if (ReadPart(part) is { } entry)
                dict[part.JoinKey] = entry;
        return dict;
    }

    private static string? Value(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 && !string.IsNullOrWhiteSpace(v[0]) ? v[0].Trim() : null;
    }
}
