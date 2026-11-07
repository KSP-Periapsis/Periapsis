// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The model transform names a compound part's <c>MODULE { name = CModuleLinkedMesh }</c> node gives (plan 237,
/// docs/01 §12.6.5): the stretched line, its two anchors and the cap on each end. Each is the trimmed config string,
/// or null when the key is absent. Present on fuel lines and struts.
/// </summary>
public readonly record struct LinkedMeshSpec(
    string? LineName,
    string? MainAnchorName,
    string? TargetAnchorName,
    string? AnchorCapName,
    string? TargetCapName);

/// <summary>Reads <see cref="LinkedMeshSpec"/> from a part definition.</summary>
public static class LinkedMeshData
{
    public const string ModuleName = "CModuleLinkedMesh";

    /// <summary>
    /// True when <paramref name="moduleName"/> names a compound part's linked-mesh module, the stock one or a mod's module that does its job (plan 1496: the same transform-name keys; the aliases
    /// are the mods', <see cref="Periapsis.Data.Parts.Modules.ModuleFamilies"/>).
    /// </summary>
    public static bool IsLinkedMeshModule(string? moduleName) => Periapsis.Data.Parts.Modules.ModuleFamilies.Is(ModuleName, moduleName);

    /// <summary>True when <paramref name="part"/> carries a <c>CModuleLinkedMesh</c> module.</summary>
    public static bool HasLinkedMesh(PartDefinition? part) => part is not null && TryParse(part, out _);

    /// <summary>One part's linked-mesh transform names, or false when the part has no such module.</summary>
    public static bool TryParse(PartDefinition part, out LinkedMeshSpec spec)
    {
        Guard.ThrowIfNull(part);
        spec = default;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !IsLinkedMeshModule(names[0].Trim()))
                continue;
            spec = new LinkedMeshSpec(
                First(node, "lineObjName"),
                First(node, "mainAnchorName"),
                First(node, "targetAnchorName"),
                First(node, "anchorCapName"),
                First(node, "targetCapName"));
            return true;
        }

        return false;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        if (values.Count == 0)
            return null;
        var trimmed = values[0].Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
