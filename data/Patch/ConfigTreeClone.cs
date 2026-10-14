// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Patch;

/// <summary>Deep copy of config trees (patch apply is non-destructive).</summary>
public static class ConfigTreeClone
{
    public static ConfigFile Clone(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        return new ConfigFile(file.Elements.Select(CloneElement));
    }

    public static ConfigElement CloneElement(ConfigElement element) =>
        element switch
        {
            ConfigPair p => new ConfigPair(p.Key, p.Value),
            ConfigNode n => new ConfigNode(n.Name, n.Children.Select(CloneElement)),
            _ => throw new InvalidOperationException($"Unknown element type: {element.GetType().Name}"),
        };
}
