// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Inventory;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Inventory in flight (inventory roadmap steps 4 and 5): the items a craft launched with, the person's own two slots (the chute and the jetpack by default), moving items between
/// the person outside and a pod, a container or another person within reach, and the roster keeping what a person carries. Everything lives in
/// <see cref="WorldVessel.InventoryStates"/> (part instance id to the module text), so splits, docks and saves carry it, and a person's slots are the state of their one part.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The chute item of a person's inventory (a part name the install's EVA kerbal lists in its <c>DEFAULTPARTS</c>).</summary>
    public const string EvaChuteItem = "evaChute";

    /// <summary>The jetpack item of a person's inventory.</summary>
    public const string EvaJetpackItem = "evaJetpack";

    /// <summary>Every inventory action id of a flight part window starts with this.</summary>
    public const string ActionInvPrefix = "inv.";

    /// <summary>Moves a stack inside one container: this prefix, then vessel index, part id, the slot it comes from and the slot it goes to, separated by colons.</summary>
    public const string ActionInvMove = "inv.move:";

    /// <summary>Moves a stack between two containers (one is the controlled person): this prefix, then vessel, part and slot of the source, then vessel, part and slot of the destination (slot -1: wherever it fits).</summary>
    public const string ActionInvTransfer = "inv.xfer:";

    /// <summary>Moves everything the controlled person carries into this window's container, as far as it fits.</summary>
    public const string ActionInvStoreAll = "inv.storeall";

    private InventoryCatalogue? _itemCatalogue;
    private PartCatalogue? _itemCatalogueFor;

    /// <summary>The item catalogue built from the part catalogue (volumes, stacks, masses), or null in a session with no catalogue.</summary>
    public InventoryCatalogue? ItemCatalogue
    {
        get
        {
            if (TechParts is not { } catalogue)
                return null;
            if (_itemCatalogue is null || !ReferenceEquals(_itemCatalogueFor, catalogue))
            {
                _itemCatalogue = new InventoryCatalogue(catalogue.Parts);
                _itemCatalogueFor = catalogue;
            }
            return _itemCatalogue;
        }
    }

    // ── Launch ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Step 4: what each part of a craft file stores becomes the vessel's <see cref="WorldVessel.InventoryStates"/>. A part with a saved module keeps it (an empty module on a part that starts empty
    /// is nothing to carry); a part with <c>DEFAULTPARTS</c> and no module starts with them.
    /// </summary>
    private static void ApplyCraftInventory(Periapsis.Sim.World.World world, int vesselIndex, CraftDocument craft, PartCatalogue catalogue)
    {
        Dictionary<string, string>? states = null;
        InventoryCatalogue? items = null;
        foreach (var part in craft.Parts)
        {
            if (!catalogue.TryGet(part.GetPartName(), out var def) || def is null || InventoryModuleData.TryRead(def) is not { } data)
                continue;
            string? text = null;
            foreach (var node in part.ChildNodes)
            {
                if (InventoryModuleState.IsInventoryModule(node))
                {
                    text = InventoryStateCodec.ModuleText(node);
                    break;
                }
            }
            if (text is null)
            {
                if (data.DefaultParts.Count == 0)
                    continue;
                items ??= new InventoryCatalogue(catalogue.Parts);
                text = EditorInventory.OpenDefault(def, items)?.ToText();
            }
            else if (data.DefaultParts.Count == 0 && InventoryStateCodec.ReadModule(text) is { Stored.Count: 0 })
                continue;
            if (text is not null)
                (states ??= new Dictionary<string, string>(StringComparer.Ordinal))[part.PartValue] = text;
        }
        if (states is not null)
            world.SetInventoryStates(vesselIndex, states);
    }

    // ── Opening a container ───────────────────────────────────────────────────────────────────────

    private InventoryHolder? HolderOf(int vesselIndex, string partId)
    {
        if (ItemCatalogue is not { } items || TechParts is not { } catalogue || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partId, out var part))
            return null;
        if (!catalogue.TryGet(entry.Kind == VesselKind.Eva ? EvaPartName : part.PartName, out var def) || def is null)
            return null;
        string? text = null;
        entry.InventoryStates?.TryGetValue(partId, out text);
        return EditorInventory.Open(def, text, items);
    }

    private void SaveHolder(int vesselIndex, string partId, InventoryHolder holder)
    {
        var next = World.Vessels[vesselIndex].InventoryStates is { } existing
            ? new Dictionary<string, string>(existing, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        next[partId] = holder.ToText();
        World.SetInventoryStates(vesselIndex, next);
    }

    /// <summary>True when part <paramref name="partId"/> of vessel <paramref name="vesselIndex"/> has an inventory.</summary>
    public bool HasInventory(int vesselIndex, string partId) => HolderOf(vesselIndex, partId) is not null;

    /// <summary>The slots of a part's inventory as a window row, or null when it has none. <paramref name="session"/> display names come from the catalogue.</summary>
    public PartWindowInventoryRow? InventoryRowOf(int vesselIndex, string partId)
    {
        if (HolderOf(vesselIndex, partId) is not { } holder || StockPackHidden(vesselIndex, partId, holder))
            return null;
        return PartWindowModel.RowOf(holder.Items, DisplayNameOfItem, Array.Empty<PartWindowInventoryChoice>(), vesselIndex, partId);
    }

    private string DisplayNameOfItem(string partName) => PartDefinitionByName(partName) is { } def ? PartDisplayName(def) : partName;

    /// <summary>The controlled person's own slots as a window row (null when not outside or with no inventory data).</summary>
    public PartWindowInventoryRow? CarriedRow() =>
        PrimaryKind == VesselKind.Eva && PersonPartId() is { } id ? InventoryRowOf(PrimaryVesselIndex, id) : null;

    private string? PersonPartId() => PrimaryKind == VesselKind.Eva ? EvaChutePartId(World.Vessels[PrimaryVesselIndex]) : null;

    /// <summary>The item names the controlled person carries now (empty when none or not outside).</summary>
    public IReadOnlyList<string> CarriedItems()
    {
        var names = new List<string>();
        if (PersonPartId() is { } id && HolderOf(PrimaryVesselIndex, id) is { } holder)
        {
            for (var i = 0; i < holder.Items.SlotCount; i++)
                if (holder.Items[i] is { } slot)
                    for (var n = 0; n < slot.Quantity; n++)
                        names.Add(slot.PartName);
        }
        return names;
    }

    /// <summary>
    /// True when the controlled person has <paramref name="item"/> in their inventory. A person with no inventory data (a session with no part catalogue) counts as having every
    /// built-in item, so nothing changes where the inventory is not loaded.
    /// </summary>
    public bool EvaHasItem(string item) => PersonCounts() is not { } counts || counts.ContainsKey(item);

    /// <summary>How many of <paramref name="item"/> the controlled person carries (all stacks), or null when there is no inventory data for them (not outside, or a session with no part catalogue).</summary>
    public int? CarriedCount(string item) => PersonCounts() is { } counts ? counts.TryGetValue(item, out var n) ? n : 0 : null;

    // Plan 460: the crew window and the EVA action rows ask what the person carries every frame; parsing the module text each time cost ~45 us a call. The answer depends only on the
    // text, and a change writes a new string (SaveHolder), so the text's reference is the cache key.
    private static readonly object NoStateText = new();
    private object? _countsKey;
    private Dictionary<string, int>? _counts;
    private object? _countsCatalogue;

    private Dictionary<string, int>? PersonCounts()
    {
        if (PersonPartId() is not { } id || ItemCatalogue is not { } items)
            return null;
        string? text = null;
        World.Vessels[PrimaryVesselIndex].InventoryStates?.TryGetValue(id, out text);
        var key = (object?)text ?? NoStateText;
        if (_counts is not null && ReferenceEquals(_countsKey, key) && ReferenceEquals(_countsCatalogue, items))
            return _counts;
        if (HolderOf(PrimaryVesselIndex, id) is not { } holder)
            return null;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < holder.Items.SlotCount; i++)
            if (holder.Items[i] is { } slot)
                counts[slot.PartName] = counts.GetValueOrDefault(slot.PartName) + slot.Quantity;
        _countsKey = key;
        _countsCatalogue = items;
        _counts = counts;
        return counts;
    }

    /// <summary>Removes <paramref name="count"/> of <paramref name="item"/> from the controlled person's slots (a stack decrements, an emptied slot frees). False, with nothing changed, when they carry fewer.</summary>
    private bool RemoveCarried(string item, int count)
    {
        if (count < 1 || PersonPartId() is not { } id || HolderOf(PrimaryVesselIndex, id) is not { } holder || (CarriedCount(item) ?? 0) < count)
            return false;
        var left = count;
        for (var i = 0; i < holder.Items.SlotCount && left > 0; i++)
        {
            if (holder.Items[i] is not { } slot || !string.Equals(slot.PartName, item, StringComparison.Ordinal))
                continue;
            var take = System.Math.Min(slot.Quantity, left);
            holder.Items.TryRemove(i, take, out _);
            left -= take;
        }
        SaveHolder(PrimaryVesselIndex, id, holder);
        return true;
    }

    // ── Going outside and boarding ────────────────────────────────────────────────────────────────

    /// <summary>Step 5: the person's slots when they step out: the roster's own items (the save's <c>INVENTORY</c> node), else the part's start (the chute and the jetpack).</summary>
    private void SeedPersonInventory(int vesselIndex, string partId, string crewName)
    {
        if (ItemCatalogue is not { } items || TechParts is not { } catalogue || !catalogue.TryGet(EvaPartName, out var def) || def is null
            || EditorInventory.ContainerOf(def) is null)
            return;
        InventoryHolder? holder = null;
        if (World.Roster.Find(crewName)?.NodeOf(RosterInventory.NodeName) is { } node && RosterInventory.IsPersonInventory(node))
            holder = EditorInventory.Open(def, InventoryStateCodec.ModuleText(node), items);
        holder ??= EditorInventory.OpenDefault(def, items);
        if (holder is not null)
            SaveHolder(vesselIndex, partId, holder);
    }

    /// <summary>Step 5: a person boarding takes their items home to the roster, to be carried out again.</summary>
    private void KeepPersonInventory(int vesselIndex, string crewName)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || EvaChutePartId(World.Vessels[vesselIndex]) is not { } id
            || HolderOf(vesselIndex, id) is not { } holder)
            return;
        var node = RosterInventory.ToRosterNode(holder);
        World.Roster.Update(crewName, m => m.WithNode(node));
    }

    // ── Moving items ─────────────────────────────────────────────────────────────────────────────

    private string? ReachTo(int vesselIndex, string partId)
    {
        // The person's own slots are always in reach; another part needs the person near it (plan 405's reach).
        if (vesselIndex == PrimaryVesselIndex && PersonPartId() is { } own && string.Equals(own, partId, StringComparison.Ordinal))
            return null;
        return ReachRefusal(vesselIndex, partId, DefaultScienceReachMetres);
    }

    /// <summary>
    /// Moves a stack from a slot of one container to another (a drag in the transfer window). One end must be the controlled person; the other must be within reach. Nothing changes when the
    /// destination refuses. <paramref name="toSlot"/> -1 puts the stack in the first place it fits. Returns null, or why not.
    /// </summary>
    public string? TransferItem(int fromVessel, string fromPart, int fromSlot, int toVessel, string toPart, int toSlot = -1)
    {
        if (PrimaryKind != VesselKind.Eva || PersonPartId() is not { } own)
            return Txt.Get("#PERI_inv_only_outside_move");
        var fromPerson = fromVessel == PrimaryVesselIndex && string.Equals(fromPart, own, StringComparison.Ordinal);
        var toPerson = toVessel == PrimaryVesselIndex && string.Equals(toPart, own, StringComparison.Ordinal);
        if (!fromPerson && !toPerson)
            return Txt.Get("#PERI_inv_own_slots");
        var far = ReachTo(fromVessel, fromPart) ?? ReachTo(toVessel, toPart);
        if (far is not null)
            return far;
        if (HolderOf(fromVessel, fromPart) is not { } source)
            return Txt.Get("#PERI_inv_nothing_take_from");
        if (HolderOf(toVessel, toPart) is not { } destination)
            return Txt.Get("#PERI_inv_none_there");
        if (source.Items[fromSlot] is not { } stack)
            return Txt.Get("#PERI_inv_nothing_there");
        if (fromPerson && string.Equals(stack.PartName, EvaChuteItem, StringComparison.Ordinal) && EvaChuteState is { } chute && (chute.IsOpen || chute.Phase == ParachutePhase.Armed))
            return Txt.Get("#PERI_inv_chute_open");
        var moved = ItemInventory.TryTransfer(source.Items, fromSlot, stack.Quantity, destination.Items);
        if (!moved.Ok)
            return EditorInventory.RefusalText(moved.Refusal);
        if (toSlot >= 0 && toSlot < destination.Items.SlotCount && moved.Slot != toSlot && destination.Items[toSlot] is null)
            destination.Items.TryMove(moved.Slot, toSlot);
        SaveHolder(fromVessel, fromPart, source);
        SaveHolder(toVessel, toPart, destination);
        // A pack that left the person is switched off at once, and a parachute that left is no longer there to open.
        if (fromPerson && !EvaHasItem(EvaJetpackItem))
            RcsEnabled = false;
        return null;
    }

    /// <summary>Moves a stack from one slot of a container to another slot of the same container (a drag inside one window).</summary>
    public string? MoveItemWithin(int vesselIndex, string partId, int from, int to)
    {
        if (HolderOf(vesselIndex, partId) is not { } holder)
            return Txt.Get("#PERI_inv_none_there");
        if (ReachTo(vesselIndex, partId) is { } far)
            return far;
        var moved = holder.Items.TryMove(from, to);
        if (!moved.Ok)
            return EditorInventory.RefusalText(moved.Refusal);
        SaveHolder(vesselIndex, partId, holder);
        return null;
    }

    /// <summary>The "Store" action: every item the controlled person carries goes into the container as far as it fits. Returns null when something moved, else why not.</summary>
    public string? StoreEvaItems(int vesselIndex, string partId)
    {
        if (PrimaryKind != VesselKind.Eva || PersonPartId() is not { } own)
            return Txt.Get("#PERI_inv_only_outside_store");
        if (HolderOf(PrimaryVesselIndex, own) is not { } person)
            return Txt.Get("#PERI_inv_none_carried");
        var any = false;
        string? lastRefusal = null;
        for (var slot = 0; slot < person.Items.SlotCount; slot++)
        {
            if (person.Items[slot] is null)
                continue;
            var why = TransferItem(PrimaryVesselIndex, own, slot, vesselIndex, partId);
            if (why is null)
                any = true;
            else
                lastRefusal = why;
        }
        return any ? null : lastRefusal ?? ActionText.NothingCarried;
    }

    private string? ExecuteInventoryAction(int vesselIndex, string partId, string actionId)
    {
        var ci = CultureInfo.InvariantCulture;
        if (string.Equals(actionId, ActionInvStoreAll, StringComparison.Ordinal))
            return StoreEvaItems(vesselIndex, partId);
        // The ids name their containers (vessel index and part id), so a drag from the person's row inside another part's window needs no guessing about whose slots a cell is.
        if (actionId.StartsWith(ActionInvMove, StringComparison.Ordinal))
        {
            var bits = actionId.Substring(ActionInvMove.Length).Split(':');
            return bits.Length == 4 && int.TryParse(bits[0], NumberStyles.Integer, ci, out var v) && int.TryParse(bits[2], NumberStyles.Integer, ci, out var a)
                && int.TryParse(bits[3], NumberStyles.Integer, ci, out var b)
                ? MoveItemWithin(v, bits[1], a, b) : "bad move " + actionId;
        }
        if (actionId.StartsWith(ActionInvPlace, StringComparison.Ordinal))
        {
            var bits = actionId.Substring(ActionInvPlace.Length).Split(':');
            // The person's own slots (a click on a cell of their window), or, plan 2131, a stock container's (a drag out of its window to the ground).
            if (bits.Length != 3 || !int.TryParse(bits[0], NumberStyles.Integer, ci, out var pv) || !int.TryParse(bits[2], NumberStyles.Integer, ci, out var ps))
                return "bad place " + actionId;
            if (pv == PrimaryVesselIndex)
                return string.Equals(bits[1], PersonPartId(), StringComparison.Ordinal) ? PlaceItem(ps) : "only the person's own items can be placed";
            return pv >= 0 && pv < World.Vessels.Count && HasInventory(pv, bits[1]) ? PlaceContainerItem(pv, bits[1], ps) : "only the person's own items can be placed";
        }
        if (actionId.StartsWith(ActionInvTransfer, StringComparison.Ordinal))
        {
            var bits = actionId.Substring(ActionInvTransfer.Length).Split(':');
            return bits.Length == 6 && int.TryParse(bits[0], NumberStyles.Integer, ci, out var fv) && int.TryParse(bits[2], NumberStyles.Integer, ci, out var fs)
                && int.TryParse(bits[3], NumberStyles.Integer, ci, out var tv) && int.TryParse(bits[5], NumberStyles.Integer, ci, out var ts)
                ? TransferItem(fv, bits[1], fs, tv, bits[4], ts) : "bad transfer " + actionId;
        }
        return "unknown inventory action " + actionId;
    }
}
