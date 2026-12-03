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

    /// <summary>True when <paramref name="moduleName"/> names a launch clamp module, the stock one or a mod's module that does its job (plan 1513; the aliases are the mods', <see cref="Periapsis.Data.Parts.Modules.ModuleFamilies"/>).</summary>
    public static bool IsClampModule(string? moduleName) => Periapsis.Data.Parts.Modules.ModuleFamilies.Is(ModuleName, moduleName);

    /// <summary>True when the part carries a launch clamp module of either name.</summary>
    public static bool HasClamp(PartDefinition? part) => part is not null && TryReadPart(part, out _);
    public const string KeyDecoupleAnimation = "anim_decouple_name";
    public const string KeyTowerPivot = "trf_towerPivot_name";
    public const string KeyTowerStretch = "trf_towerStretch_name";
    public const string KeyTowerGirder = "trf_towerGirder_name";
    public const string KeyAnchor ="trf_anchor_name";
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

            if (!IsClampModuleNode(node))
                continue;

            found = true;
            entry = new LaunchClampEntry(
                DecoupleAnimationName: FirstValue(node, KeyDecoupleAnimation),
                TowerPivotName: FirstValue(node, KeyTowerPivot),
                TowerStretchName: FirstValue(node, KeyTowerStretch),
                AnchorName: FirstValue(node, KeyAnchor),
                AnimationRootName: FirstValue(node, KeyAnimationRoot),
                TowerGirderName: FirstValue(node, KeyTowerGirder));
            break;
        }

        return found;
    }

    /// <summary>
    /// Plan 1844: whether a <c>MODULE</c> node is a launch clamp: its name is a clamp name (<see cref="IsClampModule"/>), or it names both tower transforms (plan 1840:
    /// a part-replacement mod renames the module but keeps the transforms). The one rule the clamp reader, the staging flags and the limits all share.
    /// </summary>
    public static bool IsClampModuleNode(ConfigNode node)
    {
        var names = node.GetValues("name");
        if (names.Count == 0)
            return false;
        if (IsClampModule(names[0].Trim()))
            return true;
        return FirstValue(node, KeyTowerStretch) is not null && FirstValue(node, KeyAnchor) is not null;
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
    string? AnimationRootName,
    /// <summary>Transform named by <c>trf_towerGirder_name</c> (a mod's clamp, ReStock's <c>obj_girder</c>), or null. The drawn girder: a mod that has it keeps <c>trf_towerStretch_name</c> for a measuring dummy that is not the girder.</summary>
    string? TowerGirderName = null);
