// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The keys of a <c>ModuleLight</c> (plans 124 and 373): which transform holds the light, which animation clip dims it, which renderer
/// is the lamp's diffuser, how fast the light brightens and dims, and the EC it draws. Read from the part's own config node.
/// </summary>
public readonly record struct ModuleLightSpec(string LightName, string? AnimationName)
{
    /// <summary>The <c>lightMeshRendererName</c>: the object whose mesh is the lamp's diffuser (its emissive is the lit lens), or null.</summary>
    public string? LightMeshRendererName { get; init; }

    /// <summary>The <c>lightBrightenSpeed</c>: how fast the light comes up, in full brightnesses per second (stock 2.5).</summary>
    public double BrightenSpeed { get; init; } = DefaultFadeSpeed;

    /// <summary>The <c>lightDimSpeed</c>: how fast the light goes down, in full brightnesses per second (stock 2.5).</summary>
    public double DimSpeed { get; init; } = DefaultFadeSpeed;

    /// <summary>The <c>resourceAmount</c>: EC per second while on (0 when the key is missing or <c>useResources</c> is false).</summary>
    public double EcPerSecond { get; init; }

    /// <summary>The fade speed taken when the config states none (the stock value on every light).</summary>
    public const double DefaultFadeSpeed = 2.5;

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
            var mesh = node.GetValues("lightMeshRendererName");
            var useResources = node.GetValues("useResources");
            var drawsEc = useResources.Count == 0 || !string.Equals(useResources[0].Trim(), "false", StringComparison.OrdinalIgnoreCase);
            return new ModuleLightSpec(light[0].Trim(), anim.Count > 0 && !string.IsNullOrWhiteSpace(anim[0]) ? anim[0].Trim() : null)
            {
                LightMeshRendererName = mesh.Count > 0 && !string.IsNullOrWhiteSpace(mesh[0]) ? mesh[0].Trim() : null,
                BrightenSpeed = Positive(node, "lightBrightenSpeed"),
                DimSpeed = Positive(node, "lightDimSpeed"),
                EcPerSecond = drawsEc ? Math.Max(0.0, Number(node, EcConsumerData.KeyResourceAmount)) : 0.0,
            };
        }
        return null;
    }

    private static double Number(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0;
    }

    private static double Positive(ConfigNode node, string key)
    {
        var v = Number(node, key);
        return v > 0.0 ? v : DefaultFadeSpeed;
    }
}
