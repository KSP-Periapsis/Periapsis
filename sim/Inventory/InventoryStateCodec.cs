// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Inventory;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Inventory;

/// <summary>
/// Text form of <c>WorldVessel.InventoryStates</c> for flight saves (inventory roadmap step 3): each part's <c>ModuleInventoryPart</c> node as config text, so
/// the saved items, their <c>PART</c> snapshots and every key the game does not read survive a save and a load. The pairs are escaped like the docked names
/// (<see cref="DockedNamesCodec"/>), and slashes and braces are escaped as well so the config writer's comment rule never meets a <c>//</c> and the parser
/// never reads a brace in a value as structure.
/// </summary>
public static class InventoryStateCodec
{
    /// <summary>The vessel key the map is saved under.</summary>
    public const string SaveKey = "PERIAPSIS_INVENTORY_STATES";

    /// <summary>One part's inventory module as text.</summary>
    public static string ModuleText(ConfigNode module)
    {
        Guard.ThrowIfNull(module);
        return ConfigWriter.WriteToString(new ConfigFile(new ConfigElement[] { module }));
    }

    /// <summary>The module node a part's saved text holds, or null when the text is not a single inventory node.</summary>
    public static InventoryModuleState? ReadModule(string text)
    {
        var parsed = ConfigParser.Parse(text);
        if (!parsed.Success || parsed.File is null || parsed.File.Elements.Count != 1 || parsed.File.Elements[0] is not ConfigNode node)
            return null;
        return InventoryModuleState.TryRead(node);
    }

    /// <summary>The map as one save value.</summary>
    public static string Format(IReadOnlyDictionary<string, string> states)
    {
        Guard.ThrowIfNull(states);
        // The flight-save parser reads braces as node structure, so they are escaped too (the codec's unescape takes any %XX).
        return DockedNamesCodec.Format(states).Replace("/", "%2F").Replace("{", "%7B").Replace("}", "%7D");
    }

    /// <summary>The map from a save value; null when empty.</summary>
    public static IReadOnlyDictionary<string, string>? Parse(string? raw) => DockedNamesCodec.Parse(raw);
}
