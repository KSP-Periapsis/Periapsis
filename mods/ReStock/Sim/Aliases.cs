// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Mod.ReStock;

/// <summary>
/// ReStock's modules that do a stock module's job, one line each (read through <c>ModuleFamilies</c>, never compared at a call site).
/// </summary>
public static class ReStockAliases
{
    /// <summary>The mod's module name to the stock module name.</summary>
    public static IReadOnlyDictionary<string, string> Table { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Plan 1513: the same keys as LaunchClamp plus its own girder and yoke names.
        ["ModuleRestockLaunchClamp"] = "LaunchClamp",
        // Plan 1496: the same transform-name keys as CModuleLinkedMesh (lineObjName, mainAnchorName, targetAnchorName, anchorCapName, targetCapName) plus its own, which the line pose does not need.
        ["ModuleRestockLinkedMesh"] = "CModuleLinkedMesh",
    };
}
