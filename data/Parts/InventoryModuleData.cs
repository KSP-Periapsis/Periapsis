// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The keys of a part's <c>ModuleInventoryPart</c> (inventory roadmap step 1): how many slots it has, the volume it can hold, an optional mass
/// limit and the items it starts with. Every value is read from the part's own config node; nothing is chosen here. Keys the reader does not
/// consume are kept in <see cref="UnreadKeys"/> so the census can say there are none.
/// </summary>
/// <remarks>
/// The unit of <c>packedVolumeLimit</c> and what it measures are owner observation 1 <c>[H]</c> (inventory README section 6); the number is the
/// config's, unconverted. <c>massLimit</c> is in the config's mass unit, tonnes (<c>[H]</c>: read next to part masses that are tonnes).
/// </remarks>
/// <param name="Slots"><c>InventorySlots</c>.</param>
/// <param name="PackedVolumeLimit"><c>packedVolumeLimit</c>, the config's volume unit.</param>
/// <param name="MassLimit"><c>massLimit</c>, or null when the module states none.</param>
/// <param name="DefaultParts">The <c>name</c> keys of the <c>DEFAULTPARTS</c> child, in document order (repeated keys), or empty.</param>
/// <param name="UnreadKeys">Every pair key and child node name on the module that this reader does not consume (<c>name</c> is consumed).</param>
public sealed record InventoryModuleData(
    int Slots,
    double PackedVolumeLimit,
    double? MassLimit,
    IReadOnlyList<string> DefaultParts,
    IReadOnlyList<string> UnreadKeys)
{
    /// <summary>The module name (a byte-matched data literal).</summary>
    public const string ModuleName = "ModuleInventoryPart";

    /// <summary>The keys this reader consumes.</summary>
    public static readonly HashSet<string> ReadKeys = new(StringComparer.Ordinal)
    {
        "name", "InventorySlots", "packedVolumeLimit", "massLimit", DefaultPartsNodeName,
    };

    /// <summary>The child node holding the items a container starts with.</summary>
    public const string DefaultPartsNodeName = "DEFAULTPARTS";

    /// <summary>
    /// The first <c>ModuleInventoryPart</c> of a part, or null when it has none or lacks <c>InventorySlots</c> or <c>packedVolumeLimit</c>
    /// (the install-wide census requires both on every such module).
    /// </summary>
    public static InventoryModuleData? TryRead(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var node = InventoryParts.FindModule(part, ModuleName);
        return node is null ? null : TryRead(node);
    }

    /// <summary>The same read from the module node itself.</summary>
    public static InventoryModuleData? TryRead(ConfigNode module)
    {
        Guard.ThrowIfNull(module);
        if (!InventoryParts.TryNumber(module, "InventorySlots", out var slots)
            || !InventoryParts.TryNumber(module, "packedVolumeLimit", out var volume))
            return null;
        double? massLimit = InventoryParts.TryNumber(module, "massLimit", out var m) ? m : null;
        var defaults = new List<string>();
        foreach (var node in module.Nodes)
        {
            if (!string.Equals(node.Name, DefaultPartsNodeName, StringComparison.Ordinal))
                continue;
            foreach (var name in node.GetValues("name"))
                if (!string.IsNullOrWhiteSpace(name))
                    defaults.Add(name.Trim());
        }
        return new InventoryModuleData((int)Math.Round(slots), volume, massLimit, defaults, InventoryParts.UnreadKeysOf(module, ReadKeys));
    }
}

/// <summary>
/// The keys of a part's <c>ModuleCargoPart</c>: how much room it takes in a container and how many fit one slot. A part with
/// <c>packedVolume = -1</c> is not storable (<c>[H]</c>: the value is a flag the config uses for ordinary parts; owner observation 1).
/// </summary>
/// <param name="PackedVolume"><c>packedVolume</c>, the config's volume unit; negative means not storable <c>[H]</c>.</param>
/// <param name="StackableQuantity"><c>stackableQuantity</c>, or 1 when the module states none (<c>[H]</c>: one per slot is the cheapest reading).</param>
/// <param name="ReinitResourcesOnStore"><c>reinitResourcesOnStoreInVessel</c>.</param>
/// <param name="ShellMass"><c>shellMass</c>, or null.</param>
/// <param name="UnreadKeys">Every pair key and child node name this reader does not consume.</param>
public sealed record CargoPartData(
    double PackedVolume,
    int StackableQuantity,
    bool ReinitResourcesOnStore,
    double? ShellMass,
    IReadOnlyList<string> UnreadKeys)
{
    /// <summary>The module name (a byte-matched data literal).</summary>
    public const string ModuleName = "ModuleCargoPart";

    /// <summary>The keys this reader consumes.</summary>
    public static readonly HashSet<string> ReadKeys = new(StringComparer.Ordinal)
    {
        "name", "packedVolume", "stackableQuantity", "reinitResourcesOnStoreInVessel", "shellMass",
    };

    /// <summary>True when the part can be put in a container (<see cref="PackedVolume"/> is not negative) <c>[H]</c>.</summary>
    public bool IsStorable => PackedVolume >= 0.0;

    /// <summary>The first <c>ModuleCargoPart</c> of a part, or null when it has none or states no <c>packedVolume</c>.</summary>
    public static CargoPartData? TryRead(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var node = InventoryParts.FindModule(part, ModuleName);
        return node is null ? null : TryRead(node);
    }

    /// <summary>The same read from the module node itself.</summary>
    public static CargoPartData? TryRead(ConfigNode module)
    {
        Guard.ThrowIfNull(module);
        if (!InventoryParts.TryNumber(module, "packedVolume", out var volume))
            return null;
        var stack = InventoryParts.TryNumber(module, "stackableQuantity", out var s) && s >= 1.0 ? (int)Math.Round(s) : 1;
        var reinit = module.GetValues("reinitResourcesOnStoreInVessel") is { Count: > 0 } r
            && string.Equals(r[0].Trim(), "True", StringComparison.OrdinalIgnoreCase);
        double? shell = InventoryParts.TryNumber(module, "shellMass", out var sh) ? sh : null;
        return new CargoPartData(volume, stack, reinit, shell, InventoryParts.UnreadKeysOf(module, ReadKeys));
    }
}

/// <summary>Shared module lookups for the inventory readers and the census.</summary>
public static class InventoryParts
{
    /// <summary>The module name of ground-placed parts (anchors, ground lights; a flag only).</summary>
    public const string GroundPartModuleName = "ModuleGroundPart";

    /// <summary>The module name of deployed-science parts (a flag only).</summary>
    public const string GroundExperimentModuleName = "ModuleGroundExperiment";

    /// <summary>The first <c>MODULE</c> child of <paramref name="part"/> whose <c>name</c> is <paramref name="moduleName"/>, or null.</summary>
    public static ConfigNode? FindModule(PartDefinition part, string moduleName)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), moduleName, StringComparison.Ordinal))
                return node;
        }
        return null;
    }

    /// <summary>True when the part carries a module named <paramref name="moduleName"/>.</summary>
    public static bool HasModule(PartDefinition part, string moduleName) => FindModule(part, moduleName) is not null;

    internal static bool TryNumber(ConfigNode node, string key, out double value)
    {
        value = 0;
        var values = node.GetValues(key);
        return values.Count > 0
            && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && double.IsFinite(value);
    }

    internal static IReadOnlyList<string> UnreadKeysOf(ConfigNode module, HashSet<string> read)
    {
        var keys = new List<string>();
        foreach (var element in module.Children)
        {
            var key = element switch { ConfigPair p => p.Key, ConfigNode n => n.Name, _ => null };
            if (key != null && !read.Contains(key))
                keys.Add(key);
        }
        return keys;
    }
}
