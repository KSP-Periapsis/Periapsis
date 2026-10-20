// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Inventory;

namespace Periapsis.Sim.Inventory;

using Math = System.Math; // inside the namespace so it wins over the Periapsis.Sim.Math namespace

/// <summary>
/// A container with slots (inventory roadmap step 2): a part's cargo space or a person's two slots. Pure data and rules, no engine and no session: it adds,
/// removes, moves and stacks items and refuses with a reason when a limit would be broken. One owner per instance (the world keeps a map from part or person id).
/// </summary>
/// <remarks>
/// Rules and what is only a reading:
/// <list type="bullet">
/// <item>Slot count, <c>packedVolumeLimit</c>, <c>massLimit</c> and each item's <c>packedVolume</c> and <c>stackableQuantity</c> come from the install (<c>[C]</c>).</item>
/// <item>The volume limit applies to the sum over all slots of quantity times <c>packedVolume</c> <c>[H]</c> (the key name suggests it; owner observation 1).</item>
/// <item>Stored mass is quantity times the item's part mass, counted against <c>massLimit</c> when the container has one <c>[H]</c>.</item>
/// <item>Refusal order: not storable, volume, mass, then slots. The limits no rearranging can fix come first <c>[H]</c> (it is the order the roadmap's worked examples give).</item>
/// <item>An item the catalogue does not know (a mod part) is kept as it is and counts zero volume and mass; the save never loses it.</item>
/// </list>
/// </remarks>
public sealed class ItemInventory
{
    private const double Epsilon = 1e-9;

    private readonly IInventoryCatalogue _catalogue;
    private readonly List<InventorySlot?> _slots;
    private InventoryLimits _limits;
    private int _version;
    private int _cachedVersion = -1;
    private double _usedVolume;
    private double _storedMassKg;

    public ItemInventory(InventoryLimits limits, IInventoryCatalogue catalogue)
    {
        Guard.ThrowIfNull(catalogue);
        _catalogue = catalogue;
        _limits = limits;
        _slots = new List<InventorySlot?>(Math.Max(0, limits.Slots));
        for (var i = 0; i < limits.Slots; i++)
            _slots.Add(null);
    }

    public InventoryLimits Limits => _limits;

    /// <summary>Number of slots (the limit's, or more when a saved container held more items than slots).</summary>
    public int SlotCount => _slots.Count;

    /// <summary>Slot <paramref name="index"/>, or null when it is empty or out of range.</summary>
    public InventorySlot? this[int index] => index >= 0 && index < _slots.Count ? _slots[index] : null;

    /// <summary>Bumped by every change; a head caches against it.</summary>
    public int Version => _version;

    /// <summary>Total items stacked over all slots.</summary>
    public int ItemCount => _slots.Sum(s => s?.Quantity ?? 0);

    /// <summary>Slots holding something.</summary>
    public int UsedSlots => _slots.Count(s => s != null);

    /// <summary>Sum of quantity times <c>packedVolume</c> over the slots, in the config's volume unit.</summary>
    public double UsedVolume { get { Refresh(); return _usedVolume; } }

    /// <summary>Sum of quantity times the item's mass, kg.</summary>
    public double StoredMassKg { get { Refresh(); return _storedMassKg; } }

    /// <summary>Volume still free, never below zero.</summary>
    public double FreeVolume => Math.Max(0.0, _limits.VolumeLimit - UsedVolume);

    private void Changed() => _version++;

    private void Refresh()
    {
        if (_cachedVersion == _version)
            return;
        double volume = 0, mass = 0;
        foreach (var slot in _slots)
        {
            if (slot is null || _catalogue.Get(slot.PartName) is not { } spec)
                continue;
            volume += slot.Quantity * Math.Max(0.0, spec.PackedVolume);
            mass += slot.Quantity * spec.MassKgEach;
        }
        _usedVolume = volume;
        _storedMassKg = mass;
        _cachedVersion = _version;
    }

    /// <summary>
    /// Adds <paramref name="quantity"/> of an item, all or nothing: into matching stacks that have room first, then into free slots (each up to the
    /// stack capacity). The result carries the first slot changed or the refusal.
    /// </summary>
    /// <param name="origin">The saved item the new stack comes from (kept verbatim), or null.</param>
    public InventoryResult TryAdd(InventoryItemSpec item, int quantity = 1, string? variant = null, StoredPart? origin = null)
    {
        if (quantity < 1)
            return InventoryResult.Refused(InventoryRefusal.Empty);
        if (!item.IsStorable)
            return InventoryResult.Refused(InventoryRefusal.NotStorable);
        if (UsedVolume + quantity * item.PackedVolume > _limits.VolumeLimit + Epsilon)
            return InventoryResult.Refused(InventoryRefusal.VolumeExceeded);
        if (_limits.MassLimitKg is { } massLimit && StoredMassKg + quantity * item.MassKgEach > massLimit + Epsilon)
            return InventoryResult.Refused(InventoryRefusal.MassExceeded);

        var capacity = Math.Max(1, item.StackableQuantity);
        var remaining = quantity;
        var matching = false;
        var fills = new List<(int Slot, int Amount)>();
        for (var i = 0; i < _slots.Count && remaining > 0; i++)
        {
            if (_slots[i] is not { } s || !s.Matches(item.PartName, variant))
                continue;
            matching = true;
            var room = s.StackCapacity - s.Quantity;
            if (room <= 0)
                continue;
            var take = Math.Min(room, remaining);
            fills.Add((i, take));
            remaining -= take;
        }

        var starts = new List<(int Slot, int Amount)>();
        for (var i = 0; i < _slots.Count && remaining > 0; i++)
        {
            if (_slots[i] is not null)
                continue;
            var take = Math.Min(capacity, remaining);
            starts.Add((i, take));
            remaining -= take;
        }
        if (remaining > 0)
            return InventoryResult.Refused(matching ? InventoryRefusal.StackFull : InventoryRefusal.NoFreeSlot);

        foreach (var (slot, amount) in fills)
            _slots[slot] = _slots[slot]! with { Quantity = _slots[slot]!.Quantity + amount };
        var first = -1;
        foreach (var (slot, amount) in starts)
        {
            _slots[slot] = new InventorySlot(item.PartName, amount, capacity, variant, origin);
            origin = null; // a saved snapshot belongs to one stack; later stacks of a split add are made by the game
        }
        first = fills.Count > 0 ? fills[0].Slot : starts[0].Slot;
        Changed();
        return InventoryResult.Done(first);
    }

    /// <summary>Removes <paramref name="quantity"/> from a slot; the slot empties when none is left. The removed stack is returned in <paramref name="removed"/>.</summary>
    public InventoryResult TryRemove(int slotIndex, int quantity, out InventorySlot? removed)
    {
        removed = null;
        if (slotIndex < 0 || slotIndex >= _slots.Count)
            return InventoryResult.Refused(InventoryRefusal.NoSuchSlot);
        if (_slots[slotIndex] is not { } slot || quantity < 1 || slot.Quantity < quantity)
            return InventoryResult.Refused(InventoryRefusal.Empty);
        removed = slot with { Quantity = quantity };
        _slots[slotIndex] = slot.Quantity == quantity ? null : slot with { Quantity = slot.Quantity - quantity };
        Changed();
        return InventoryResult.Done(slotIndex);
    }

    /// <summary>
    /// Drag from one slot to another in this container: into an empty slot the stack moves; onto a matching stack as much as fits merges (the rest stays);
    /// onto a different item the two swap. Volume and mass do not change.
    /// </summary>
    public InventoryResult TryMove(int from, int to)
    {
        if (from < 0 || from >= _slots.Count || to < 0 || to >= _slots.Count)
            return InventoryResult.Refused(InventoryRefusal.NoSuchSlot);
        if (_slots[from] is not { } source)
            return InventoryResult.Refused(InventoryRefusal.Empty);
        if (from == to)
            return InventoryResult.Done(to);
        var target = _slots[to];
        if (target is null)
        {
            _slots[to] = source;
            _slots[from] = null;
        }
        else if (target.Matches(source.PartName, source.Variant))
        {
            var room = target.StackCapacity - target.Quantity;
            if (room <= 0)
                return InventoryResult.Refused(InventoryRefusal.StackFull);
            var moved = Math.Min(room, source.Quantity);
            _slots[to] = target with { Quantity = target.Quantity + moved };
            _slots[from] = moved == source.Quantity ? null : source with { Quantity = source.Quantity - moved };
        }
        else
        {
            _slots[to] = source;
            _slots[from] = target;
        }
        Changed();
        return InventoryResult.Done(to);
    }

    /// <summary>Splits <paramref name="quantity"/> off a stack into a free slot (<c>[H]</c>: the editor's stack-split gesture is owner observation 2).</summary>
    public InventoryResult TrySplit(int from, int quantity)
    {
        if (from < 0 || from >= _slots.Count)
            return InventoryResult.Refused(InventoryRefusal.NoSuchSlot);
        if (_slots[from] is not { } source || quantity < 1 || quantity >= source.Quantity)
            return InventoryResult.Refused(InventoryRefusal.Empty);
        var free = _slots.FindIndex(s => s is null);
        if (free < 0)
            return InventoryResult.Refused(InventoryRefusal.NoFreeSlot);
        _slots[from] = source with { Quantity = source.Quantity - quantity };
        _slots[free] = new InventorySlot(source.PartName, quantity, source.StackCapacity, source.Variant, source.Origin is { } o ? StoredPart.Read(o.ToNode()) : null);
        Changed();
        return InventoryResult.Done(free);
    }

    /// <summary>
    /// Moves <paramref name="quantity"/> from a slot of <paramref name="source"/> into <paramref name="destination"/> (drag between containers). Nothing changes
    /// in either when the destination refuses; counts are conserved otherwise.
    /// </summary>
    public static InventoryResult TryTransfer(ItemInventory source, int slotIndex, int quantity, ItemInventory destination)
    {
        Guard.ThrowIfNull(source);
        Guard.ThrowIfNull(destination);
        if (slotIndex < 0 || slotIndex >= source._slots.Count)
            return InventoryResult.Refused(InventoryRefusal.NoSuchSlot);
        if (source._slots[slotIndex] is not { } slot || quantity < 1 || slot.Quantity < quantity)
            return InventoryResult.Refused(InventoryRefusal.Empty);
        // An item the catalogue does not know cannot be checked against limits: it is refused as not storable rather than lost.
        if (destination._catalogue.Get(slot.PartName) is not { } spec)
            return InventoryResult.Refused(InventoryRefusal.NotStorable);
        var added = destination.TryAdd(spec, quantity, slot.Variant, slot.Origin is { } o ? StoredPart.Read(o.ToNode()) : null);
        if (!added.Ok)
            return added;
        source.TryRemove(slotIndex, quantity, out _);
        return added;
    }

    /// <summary>Removes everything (a vessel that is gone).</summary>
    public void Clear()
    {
        for (var i = 0; i < _slots.Count; i++)
            _slots[i] = null;
        Changed();
    }

    /// <summary>
    /// A container holding what a save held. Each item goes to its saved <c>slotIndex</c> when that slot is free, otherwise to the first free slot; a
    /// container with more items than slots grows rather than drop one (a save made under other limits keeps everything). Limits are not checked: a
    /// saved state is what the player had.
    /// </summary>
    public static ItemInventory FromStored(InventoryLimits limits, IInventoryCatalogue catalogue, IEnumerable<StoredPart> stored)
    {
        Guard.ThrowIfNull(stored);
        var inv = new ItemInventory(limits, catalogue);
        var pending = new List<StoredPart>();
        foreach (var item in stored)
        {
            if (!item.IsWellFormed || item.Quantity < 1)
                continue; // kept verbatim by the module state; the model holds only what it can reason about
            if (item.SlotIndex >= 0 && item.SlotIndex < inv._slots.Count && inv._slots[item.SlotIndex] is null)
                inv._slots[item.SlotIndex] = ToSlot(item);
            else
                pending.Add(item);
        }
        foreach (var item in pending)
        {
            var free = inv._slots.FindIndex(s => s is null);
            if (free < 0)
            {
                inv._slots.Add(null);
                free = inv._slots.Count - 1;
            }
            inv._slots[free] = ToSlot(item);
        }
        inv.Changed();
        return inv;
    }

    private static InventorySlot ToSlot(StoredPart item)
        => new(item.PartName, item.Quantity, Math.Max(item.StackCapacity, item.Quantity), item.VariantName, item);

    /// <summary>The items as saved records, in slot order. A slot that came from a save keeps its record (unknown keys, snapshot); one the game made gets a fresh record.</summary>
    public List<StoredPart> ToStored()
    {
        var list = new List<StoredPart>();
        for (var i = 0; i < _slots.Count; i++)
        {
            if (_slots[i] is not { } slot)
                continue;
            var record = slot.Origin is { } origin
                ? StoredPart.Read(origin.ToNode())
                : new StoredPart(i, slot.PartName, slot.Quantity, slot.StackCapacity, slot.Variant);
            record.SlotIndex = i;
            record.PartName = slot.PartName;
            record.Quantity = slot.Quantity;
            record.StackCapacity = slot.StackCapacity;
            record.VariantName = slot.Variant;
            list.Add(record);
        }
        return list;
    }

    /// <summary>The container's <c>ModuleInventoryPart</c> node (or roster node) with these items, built on the saved module <paramref name="state"/> so every other key survives.</summary>
    public ConfigNode ToModuleNode(InventoryModuleState state)
    {
        Guard.ThrowIfNull(state);
        // Records the model never held (malformed in the file) are kept as read, after the live items: nothing in a save is dropped.
        var kept = state.Stored.Where(s => !s.IsWellFormed || s.Quantity < 1).ToList();
        state.Stored.Clear();
        state.Stored.AddRange(ToStored());
        state.Stored.AddRange(kept);
        return state.ToNode();
    }
}
