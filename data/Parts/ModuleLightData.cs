// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The model-facing keys of a <c>ModuleLight</c> (plan 124): which transform holds the light, and which animation
/// clip dims it. Read from the part's own config node; nothing here is the EC rate (see <see cref="EcConsumerData"/>).
/// </summary>
public readonly record struct ModuleLightSpec(string LightName, string? AnimationName)
{
    /// <summary>The first <c>ModuleLight</c> of a part, or null when it has none or names no light transform.</summary>
    public static ModuleLightSpec? TryRead(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, EcConsumerData.ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], EcConsumerData.ModuleNameLight, StringComparison.Ordinal))
                continue;
            var light = node.GetValues("lightName");
            if (light.Count == 0 || string.IsNullOrWhiteSpace(light[0]))
                return null;
            var anim = node.GetValues("animationName");
            return new ModuleLightSpec(light[0].Trim(), anim.Count > 0 && !string.IsNullOrWhiteSpace(anim[0]) ? anim[0].Trim() : null);
        }
        return null;
    }
}
