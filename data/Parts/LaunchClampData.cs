// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Launch clamp module data read from a part's <c>MODULE { name = LaunchClamp }</c> node (plan 078 Block A).
/// The key list comes from the census in <c>docs/analysis-tools/census-keys-by-path.txt</c>: five keys, one
/// occurrence each in the install. The role of each named transform (tower pivot, tower stretch, anchor,
/// animation root) is [H] until measured on the rendered model in Block C (docs/21, launch clamp subsection).
/// Each value is the trimmed string from the config, or null when the key is absent or empty.
/// </summary>
public static class LaunchClampData
{
    public const string ModuleNodeName = "MODULE";
    public const string ModuleName = "LaunchClamp";

    /// <summary>The module a part-replacement mod puts in place of <see cref="ModuleName"/> (plan 1513): the same keys plus its own girder and yoke names. A data literal the config must byte-match.</summary>
    public const string ModdedModuleName = "ModuleRestockLaunchClamp";

    /// <summary>True when <paramref name="moduleName"/> names a launch clamp module, the stock one or the one the mod replaces it with.</summary>
    public static bool IsClampModule(string? moduleName) =>
        string.Equals(moduleName, ModuleName, StringComparison.Ordinal) || string.Equals(moduleName, ModdedModuleName, StringComparison.Ordinal);

    /// <summary>True when the part carries a launch clamp module of either name.</summary>
    public static bool HasClamp(PartDefinition? part) => part is not null && TryReadPart(part, out _);
    public const string KeyDecoupleAnimation = "anim_decouple_name";
    public const string KeyTowerPivot = "trf_towerPivot_name";
    public const string KeyTowerStretch = "trf_towerStretch_name";
    public const string KeyAnchor = "trf_anchor_name";
    public const string KeyAnimationRoot = "trf_animationRoot_name";

    /// <summary>Build-by-part-name join. Parts without a <c>LaunchClamp</c> module are absent.</summary>
    public static IReadOnlyDictionary<string, LaunchClampEntry> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, LaunchClampEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryReadPart(part, out var entry))
                dict[part.JoinKey] = entry;
        }
        return dict;
    }

    /// <summary>
    /// One part's launch clamp module, or false when the part has none. Used by the renderer's per-clone join
    /// (plan 078 Block C), like <c>DeployAnimationData.TryParse</c>.
    /// </summary>
    public static bool TryParse(PartDefinition part, out LaunchClampEntry entry) => TryReadPart(part, out entry);

    internal static bool TryReadPart(PartDefinition part, out LaunchClampEntry entry)
    {
        entry = default;
        var found = false;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0 || !IsClampModule(names[0].Trim()))
                continue;

            found = true;
            entry = new LaunchClampEntry(
                DecoupleAnimationName: FirstValue(node, KeyDecoupleAnimation),
                TowerPivotName: FirstValue(node, KeyTowerPivot),
                TowerStretchName: FirstValue(node, KeyTowerStretch),
                AnchorName: FirstValue(node, KeyAnchor),
                AnimationRootName: FirstValue(node, KeyAnimationRoot));
            break;
        }

        return found;
    }

    private static string? FirstValue(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        if (values.Count == 0) return null;
        var trimmed = values[0].Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}

/// <summary>Per-part launch clamp module data. Transform roles are [H] until measured (plan 078 Block C).</summary>
public readonly record struct LaunchClampEntry(
    /// <summary>Animation played on release (<c>anim_decouple_name</c>), or null when absent.</summary>
    string? DecoupleAnimationName,
    /// <summary>Transform named by <c>trf_towerPivot_name</c>, or null when absent. Role [H].</summary>
    string? TowerPivotName,
    /// <summary>Transform named by <c>trf_towerStretch_name</c>, or null when absent. Role [H].</summary>
    string? TowerStretchName,
    /// <summary>Transform named by <c>trf_anchor_name</c>, or null when absent. Role [H].</summary>
    string? AnchorName,
    /// <summary>Transform named by <c>trf_animationRoot_name</c>, or null when absent. Role [H].</summary>
    string? AnimationRootName);
