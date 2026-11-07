// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Mod.ReStock;

/// <summary>
/// Plan 1472: the depth-mask objects of a part. The ReStock air intakes carry a second <c>MODEL</c> (<c>ReStock/Assets/Aero/DepthMasks/...</c>) whose one object has a placeholder material (the unlit
/// colour shader, blue: a flat blue disc over the intake opening) and a <c>ModuleRestockDepthMask { maskTransform = ... }</c> that names it; the module turns that object into a depth mask at
/// start, which draws no colour. So the object named by <c>maskTransform</c> is not drawn. Keys from the shipped configs of the modded test copy (49 of its 1,428 parts: 31 stock-named parts the
/// ReStock pack re-models, 14 of ReStock+ and 4 of Near Future Launch Vehicles).
/// </summary>
public static class DepthMaskData
{
    /// <summary>The module's name.</summary>
    public const string ModuleName = "ModuleRestockDepthMask";

    /// <summary>The key that names the mask object.</summary>
    public const string TransformKey = "maskTransform";

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, IReadOnlyList<string>> Cache = new();

    /// <summary>The names of the part's mask objects (empty for a part with none). Read once per definition; the list is shared and never edited.</summary>
    public static IReadOnlyList<string> MaskTransforms(PartDefinition part) => Cache.GetValue(part, Read);

    private static IReadOnlyList<string> Read(PartDefinition part)
    {
        List<string>? names = null;
        foreach (var module in part.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var moduleName = module.GetValues("name");
            if (moduleName.Count == 0 || !string.Equals(moduleName[0].Trim(), ModuleName, StringComparison.Ordinal))
                continue;
            foreach (var value in module.GetValues(TransformKey))
            {
                var name = value.Trim();
                if (name.Length > 0)
                    (names ??= new List<string>()).Add(name);
            }
        }
        return names ?? (IReadOnlyList<string>)Array.Empty<string>();
    }
}
