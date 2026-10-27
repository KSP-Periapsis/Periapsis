// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Resources;

/// <summary>
/// The per-save resource state (plan 684, docs/25 §11.1): one <c>SCENARIO</c> node with <c>name = ResourceScenario</c> holding one
/// <c>RESOURCE_SETTINGS</c> child whose <c>GameSeed</c> is the integer the abundance field is seeded with. The node is kept whole
/// in <see cref="World.World.ResourceScenario"/>, so <c>MaxDeltaTime</c>, <c>ROCMissionSeed</c> and any other key of a save written
/// by the original round-trip unchanged.
/// </summary>
public static class ResourceScenarioNode
{
    /// <summary>The scenario's <c>name</c> value.</summary>
    public const string ScenarioName = "ResourceScenario";

    /// <summary>The settings child node.</summary>
    public const string SettingsNode = "RESOURCE_SETTINGS";

    /// <summary>The stock value of <c>MaxDeltaTime</c> (58 of 58 saves).</summary>
    public const string StockMaxDeltaTime = "21600";

    /// <summary>True for a <c>SCENARIO</c> node that is the resource scenario.</summary>
    public static bool Is(ConfigNode node) =>
        string.Equals(node.Name, "SCENARIO", StringComparison.Ordinal)
        && node.GetValues("name").Any(v => string.Equals(v.Trim(), ScenarioName, StringComparison.Ordinal));

    /// <summary>The seed a node holds; false for a node with no readable non-negative integer <c>GameSeed</c>.</summary>
    public static bool TryReadSeed(ConfigNode? node, out int seed)
    {
        seed = 0;
        if (node is null || !Is(node))
            return false;
        var settings = node.Nodes.FirstOrDefault(n => string.Equals(n.Name, SettingsNode, StringComparison.Ordinal));
        var values = settings?.GetValues("GameSeed");
        return values is { Count: > 0 }
            && int.TryParse(values[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seed) && seed >= 0;
    }

    /// <summary>A new node for a new game with this seed (the stock shape: <c>scene</c> 7, 6, 5, 8 and <c>MaxDeltaTime = 21600</c>).</summary>
    public static ConfigNode Create(int seed)
    {
        var settings = new ConfigNode(SettingsNode);
        settings.Add(new ConfigPair("GameSeed", seed.ToString(CultureInfo.InvariantCulture)));
        settings.Add(new ConfigPair("MaxDeltaTime", StockMaxDeltaTime));
        var node = new ConfigNode("SCENARIO");
        node.Add(new ConfigPair("name", ScenarioName));
        node.Add(new ConfigPair("scene", "7, 6, 5, 8"));
        node.Add(settings);
        return node;
    }
}
