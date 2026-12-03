// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Inventory;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 2119 (slice 8): a person outside carries two backpacks when a mod brings its own (KIS's: 2 x 4 slots, a volume cap, its own tools). The mod's wins for the person it
/// serves: while the provider says the person's own inventory is live, the stock slots and the stock construction crane are not offered for that person, and what they carried in
/// the stock slots when they stepped out moves into the mod's inventory as far as it fits. What the stock code needs to work stays where it is: the parachute, the jetpack and the
/// science and repair kits are read by the flight, not by a window, so they are not moved (and a stock slot holding only those is not shown). Without a provider, or without
/// the mod's inventory on the person, nothing here does anything.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private const double KitMigrationGiveUpSeconds = 30.0;

    private readonly Dictionary<string, (List<string> Items, double Since)> _kitMigration = new(StringComparer.Ordinal);

    /// <summary>True while the controlled person has a mod's own inventory on them: the stock backpack panel and the stock construction crane are not offered.</summary>
    public bool PersonUsesExternalInventory => PrimaryKind == VesselKind.Eva && ExternalPersonKitLive(PrimaryVesselIndex);

    private bool ExternalPersonKitLive(int vesselIndex) =>
        ExternalModules.Provider is { } provider && vesselIndex >= 0 && vesselIndex < World.Vessels.Count && World.Vessels[vesselIndex].Kind == VesselKind.Eva
        && provider.PersonInventoryLive(ExternalVesselKey(vesselIndex));

    /// <summary>The items the flight itself reads from a person's stock slots (a window is not how they are used), so they never move to a mod's inventory.</summary>
    private static bool IsFunctionalEvaItem(string partName) =>
        string.Equals(partName, EvaChuteItem, StringComparison.Ordinal) || string.Equals(partName, EvaJetpackItem, StringComparison.Ordinal)
        || string.Equals(partName, EvaScienceKitItem, StringComparison.Ordinal) || string.Equals(partName, EvaRepairKitItem, StringComparison.Ordinal);

    /// <summary>
    /// True when the stock slots of person part <paramref name="partId"/> of vessel <paramref name="vesselIndex"/> are not to be shown: the person has a mod's inventory and the stock
    /// slots hold nothing but the items the flight reads itself. A stock slot that kept something the mod's inventory could not take is still shown.
    /// </summary>
    private bool StockPackHidden(int vesselIndex, string partId, InventoryHolder holder)
    {
        if (!ExternalPersonKitLive(vesselIndex) || !string.Equals(partId, EvaChutePartId(World.Vessels[vesselIndex]), StringComparison.Ordinal))
            return false;
        for (var i = 0; i < holder.Items.SlotCount; i++)
            if (holder.Items[i] is { } slot && !IsFunctionalEvaItem(slot.PartName))
                return false;
        return true;
    }

    /// <summary>
    /// A person has just stepped out: the stock slots' items that are not functional ones are queued to move into the mod's inventory once the provider has made it (the person's
    /// stand-in part exists from the next step). Nothing is queued without a provider.
    /// </summary>
    private void QueueExternalKitMigration(int vesselIndex, string partId)
    {
        if (ExternalModules.Provider is null || HolderOf(vesselIndex, partId) is not { } holder)
            return;
        var items = new List<string>();
        for (var i = 0; i < holder.Items.SlotCount; i++)
            if (holder.Items[i] is { } slot && !IsFunctionalEvaItem(slot.PartName))
                for (var n = 0; n < slot.Quantity; n++)
                    items.Add(slot.PartName);
        if (items.Count > 0)
            _kitMigration[ExternalVesselKey(vesselIndex)] = (items, UniversalTime);
    }

    /// <summary>
    /// Moves what <see cref="QueueExternalKitMigration"/> queued, for each person whose mod inventory is live now, one item at a time: an item the mod's inventory takes leaves the stock
    /// slots, one it does not (no free slot, over the volume cap) stays where it was and is shown there. A queue for a person who has gone, or who got no inventory in 30 s, is dropped.
    /// </summary>
    private void MigrateExternalKit(IExternalModuleProvider provider)
    {
        if (_kitMigration.Count == 0)
            return;
        foreach (var key in _kitMigration.Keys.ToList())
        {
            var (items, since) = _kitMigration[key];
            var index = VesselIndexOfKey(key);
            if (index < 0 || UniversalTime - since > KitMigrationGiveUpSeconds)
            {
                _kitMigration.Remove(key);
                continue;
            }
            if (!provider.PersonInventoryLive(key))
                continue;
            _kitMigration.Remove(key);
            if (EvaChutePartId(World.Vessels[index]) is not { } id || HolderOf(index, id) is not { } holder)
                continue;
            var moved = 0;
            foreach (var name in items)
            {
                if (!provider.GivePersonItem(key, name))
                    continue;
                for (var slot = 0; slot < holder.Items.SlotCount; slot++)
                {
                    if (holder.Items[slot] is { } stack && string.Equals(stack.PartName, name, StringComparison.Ordinal))
                    {
                        holder.Items.TryRemove(slot, 1, out _);
                        moved++;
                        break;
                    }
                }
            }
            if (moved > 0)
                SaveHolder(index, id, holder);
        }
    }
}
