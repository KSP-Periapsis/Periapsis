// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Inventory;
using Periapsis.Data.Parts;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Inventory;

using Math = System.Math; // inside the namespace so it wins over the Periapsis.Sim.Math namespace

/// <summary>Why an inventory refused an operation (the plan 408 pattern: the operation says why, the head shows it).</summary>
public enum InventoryRefusal
{
    /// <summary>No refusal; the operation was done.</summary>
    None = 0,

    /// <summary>The slots are all taken and no matching stack has room.</summary>
    NoFreeSlot,

    /// <summary>The items would take more than the container's volume limit.</summary>
    VolumeExceeded,

    /// <summary>The items would weigh more than the container's mass limit.</summary>
    MassExceeded,

    /// <summary>The part cannot be stored (<c>packedVolume</c> is negative <c>[H]</c>) or is not an item at all.</summary>
    NotStorable,

    /// <summary>A matching stack exists but is full, and no free slot is left to start another.</summary>
    StackFull,

    /// <summary>The slot holds nothing, or less than was asked for.</summary>
    Empty,

    /// <summary>The slot number is outside the container.</summary>
    NoSuchSlot,
}

/// <summary>The answer of an inventory operation: done, or why not.</summary>
/// <param name="Refusal"><see cref="InventoryRefusal.None"/> when done.</param>
/// <param name="Slot">The first slot the operation changed, or -1 when refused.</param>
public readonly record struct InventoryResult(InventoryRefusal Refusal, int Slot)
{
    public bool Ok => Refusal == InventoryRefusal.None;

    public static InventoryResult Done(int slot) => new(InventoryRefusal.None, slot);
    public static InventoryResult Refused(InventoryRefusal why) => new(why, -1);
}

/// <summary>
/// What one item of a part costs a container: read from the part's <c>ModuleCargoPart</c> and its mass. Mass is kg here (the sim's unit); the
/// config value is tonnes and is converted once, in <see cref="InventoryCatalogue"/>.
/// </summary>
/// <param name="PartName">The part's name.</param>
/// <param name="PackedVolume">Volume of one item in the config's unit; negative means not storable <c>[H]</c>.</param>
/// <param name="StackableQuantity">How many fit one slot (at least 1).</param>
/// <param name="MassKgEach">Mass of one item, kg; the part's own mass without resources <c>[H]</c> (whether a stored item's mass counts toward a vessel is owner observation 3).</param>
public readonly record struct InventoryItemSpec(string PartName, double PackedVolume, int StackableQuantity, double MassKgEach)
{
    public bool IsStorable => PackedVolume >= 0.0;
}

/// <summary>The limits of one container: slot count, volume limit and an optional mass limit (kg), read from <c>ModuleInventoryPart</c>.</summary>
public readonly record struct InventoryLimits(int Slots, double VolumeLimit, double? MassLimitKg)
{
    /// <summary>The limits a module states; <c>massLimit</c> (tonnes in the config) is converted once, here.</summary>
    public static InventoryLimits From(InventoryModuleData data)
    {
        Guard.ThrowIfNull(data);
        return new InventoryLimits(Math.Max(0, data.Slots), data.PackedVolumeLimit, MassUnits.TonnesToKgOrNull(data.MassLimit));
    }
}

/// <summary>Looks an item up by part name; null when the part is not a cargo part this catalogue knows.</summary>
public interface IInventoryCatalogue
{
    InventoryItemSpec? Get(string partName);
}

/// <summary>The item catalogue built from the part catalogue: every part with a <c>ModuleCargoPart</c>. Install values only; nothing is typed here.</summary>
public sealed class InventoryCatalogue : IInventoryCatalogue
{
    private readonly Dictionary<string, InventoryItemSpec> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InventoryModuleData> _containers = new(StringComparer.Ordinal);

    /// <summary>Builds the catalogue from every definition (storable or not: <see cref="InventoryItemSpec.IsStorable"/> says which).</summary>
    public InventoryCatalogue(IEnumerable<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        foreach (var part in parts)
        {
            var key = part.JoinKey;
            if (CargoPartData.TryRead(part) is { } cargo)
                _items[key] = new InventoryItemSpec(part.Name, cargo.PackedVolume, cargo.StackableQuantity, MassUnits.TonnesToKg(part.MassTonnes ?? 0.0));
            if (InventoryModuleData.TryRead(part) is { } module)
                _containers[key] = module;
        }
    }

    /// <summary>Count of parts with a cargo module (storable or not).</summary>
    public int ItemCount => _items.Count;

    public InventoryItemSpec? Get(string partName)
        => _items.TryGetValue(partName.Replace('.', '_'), out var spec) ? spec : null;

    /// <summary>The inventory module of a part, or null when it has none.</summary>
    public InventoryModuleData? Container(string partName)
        => _containers.TryGetValue(partName.Replace('.', '_'), out var m) ? m : null;
}

/// <summary>One occupied slot: the item, the stack, and the saved item it came from (kept verbatim so a stored part moves, and saves again, without losing anything).</summary>
/// <param name="PartName">The stored part.</param>
/// <param name="Quantity">How many are stacked (1 or more).</param>
/// <param name="StackCapacity">The most this slot holds of this item.</param>
/// <param name="Variant">The part's variant name, or null.</param>
/// <param name="Origin">The <c>STOREDPART</c> read from a save (unknown keys and the <c>PART</c> snapshot with it), or null for an item the game made.</param>
public sealed record InventorySlot(string PartName, int Quantity, int StackCapacity, string? Variant = null, StoredPart? Origin = null)
{
    /// <summary>The item's saved <c>PART</c> snapshot, or null.</summary>
    public ConfigNode? Snapshot => Origin?.Snapshot;

    internal bool Matches(string partName, string? variant)
        => string.Equals(PartName, partName, StringComparison.Ordinal) && string.Equals(Variant, variant, StringComparison.Ordinal);
}
