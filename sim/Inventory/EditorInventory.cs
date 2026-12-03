// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Inventory;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Inventory;

/// <summary>A container opened for editing: its slots and the saved module state they were read from (kept so the module's other keys survive the write).</summary>
public sealed class InventoryHolder
{
    public InventoryHolder(ItemInventory items, InventoryModuleState state)
    {
        Items = items;
        State = state;
    }

    /// <summary>The slots, with the rules.</summary>
    public ItemInventory Items { get; }

    /// <summary>The module state the items were read from (or a minimal one).</summary>
    public InventoryModuleState State { get; }

    /// <summary>The module as config text, ready for <c>PartLaunchSettings.InventoryModule</c> or <c>WorldVessel.InventoryStates</c>.</summary>
    public string ToText() => InventoryStateCodec.ModuleText(Items.ToModuleNode(State));
}

/// <summary>
/// The inventory of a part in the vessel editor and at launch (inventory roadmap step 4): opening a part's container from the text its launch settings carry (or from its
/// <c>DEFAULTPARTS</c> when none is saved), the wording of a refusal, and what the stored items add to the craft's cost. Pure rules over the part definition and the item
/// catalogue; the editor window and the launch share them.
/// </summary>
public static class EditorInventory
{
    /// <summary>The part's inventory module data, or null when it has none.</summary>
    public static InventoryModuleData? ContainerOf(PartDefinition part) => InventoryModuleData.TryRead(part);

    /// <summary>The container as the part starts: empty, plus its <c>DEFAULTPARTS</c> items (an item the catalogue does not know, or that does not fit, is skipped). Null when the part has no inventory.</summary>
    public static InventoryHolder? OpenDefault(PartDefinition part, InventoryCatalogue catalogue)
    {
        if (ContainerOf(part) is not { } data)
            return null;
        var items = new ItemInventory(InventoryLimits.From(data), catalogue);
        foreach (var name in data.DefaultParts)
        {
            if (catalogue.Get(name) is { } spec)
                items.TryAdd(spec);
        }
        return new InventoryHolder(items, new InventoryModuleState());
    }

    /// <summary>
    /// The container as saved: from <paramref name="moduleText"/> when there is one (the player's choice, or a loaded craft's), else as the part starts. Null when the part has no
    /// inventory. A text that does not read falls back to the start.
    /// </summary>
    public static InventoryHolder? Open(PartDefinition part, string? moduleText, InventoryCatalogue catalogue)
    {
        if (ContainerOf(part) is not { } data)
            return null;
        if (moduleText is not null && InventoryStateCodec.ReadModule(moduleText) is { } state)
            return new InventoryHolder(ItemInventory.FromStored(InventoryLimits.From(data), catalogue, state.Stored), state);
        return OpenDefault(part, catalogue);
    }

    /// <summary>The words for a refusal, shown as a tooltip or a status (the plan 408 pattern: the operation says why).</summary>
    public static string RefusalText(InventoryRefusal why) => why switch
    {
        InventoryRefusal.NoFreeSlot => OwnText.Get("#PERI_inv_r_no_slot"),
        InventoryRefusal.VolumeExceeded => OwnText.Get("#PERI_inv_r_volume"),
        InventoryRefusal.MassExceeded => OwnText.Get("#PERI_inv_r_mass"),
        InventoryRefusal.NotStorable => OwnText.Get("#PERI_inv_r_not_storable"),
        InventoryRefusal.StackFull => OwnText.Get("#PERI_inv_r_stack_full"),
        InventoryRefusal.Empty => OwnText.Get("#PERI_inv_nothing_there"),
        InventoryRefusal.NoSuchSlot => OwnText.Get("#PERI_inv_r_no_such_slot"),
        _ => OwnText.Get("#PERI_inv_r_refused"),
    };

    /// <summary>
    /// The refusal of adding <paramref name="item"/> (called <paramref name="name"/>) to <paramref name="items"/>, with the numbers for the two limits that have them: "Not enough volume: X needs 325 L, 180 L free"
    /// and "Too heavy: X needs 40 kg, 10 kg left". The other refusals keep their short words. The drag and the click with a part in hand share it.
    /// </summary>
    public static string AddRefusalText(InventoryRefusal why, string name, InventoryItemSpec item, ItemInventory items)
    {
        var ci = CultureInfo.InvariantCulture;
        switch (why)
        {
            case InventoryRefusal.VolumeExceeded:
                return OwnText.Get("#PERI_inv_r_volume_n", name, item.PackedVolume.ToString("0.##", ci), items.FreeVolume.ToString("0.##", ci));
            case InventoryRefusal.MassExceeded when items.Limits.MassLimitKg is { } limit:
                return OwnText.Get("#PERI_inv_r_mass_n", name, item.MassKgEach.ToString("0.##", ci), System.Math.Max(0.0, limit - items.StoredMassKg).ToString("0.##", ci));
            default:
                return RefusalText(why);
        }
    }

    /// <summary>"2 of 3 slots, volume 40 of 100" (the wording is ours <c>[H]</c>; the numbers are the part's).</summary>
    public static string Summary(ItemInventory items)
    {
        var ci = CultureInfo.InvariantCulture;
        return OwnText.Get("#PERI_inv_summary", items.UsedSlots.ToString(ci), items.SlotCount.ToString(ci),
            items.UsedVolume.ToString("0.##", ci), items.Limits.VolumeLimit.ToString("0.##", ci));
    }

    /// <summary>The funds the items in a container text are worth: each stored item's cost times its quantity (an item the lookup does not know costs nothing).</summary>
    public static double ItemsCost(string? moduleText, Func<string, PartDefinition?> lookup)
    {
        if (moduleText is null || InventoryStateCodec.ReadModule(moduleText) is not { } state)
            return 0.0;
        var sum = 0.0;
        foreach (var item in state.Stored)
        {
            if (item.IsWellFormed && item.Quantity > 0 && lookup(item.PartName) is { } def)
                sum += (def.Cost ?? 0.0) * item.Quantity;
        }
        return sum;
    }

    /// <summary>
    /// The items the window offers (a storable cargo module in the Cargo category, not hidden from the catalogue), in catalogue order. Many other parts are storable too (<c>[C]</c>: 244 of 371 cargo modules);
    /// they are put in a slot by dragging their tile from the part list, not offered here.
    /// </summary>
    public static IReadOnlyList<PartDefinition> StorableItems(PartCatalogue catalogue, InventoryCatalogue items)
    {
        var list = new List<PartDefinition>();
        foreach (var part in catalogue.ListedParts)
        {
            if (items.Get(part.Name) is { IsStorable: true } && string.Equals(PartCatalogueQuery.CategoryOf(part), "Cargo", StringComparison.Ordinal))
                list.Add(part);
        }
        return list;
    }
}
