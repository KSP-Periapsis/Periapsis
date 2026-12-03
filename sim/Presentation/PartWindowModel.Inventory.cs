// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Inventory;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>One slot of a container as the window draws it (inventory step 4): <see cref="PartName"/> is null for an empty slot.</summary>
public readonly record struct PartWindowInventoryCell(int Index, string? PartName, string Label, int Quantity, string Tooltip);

/// <summary>One item the player may put in a slot: its label, and whether it can be used now (a locked item says why).</summary>
public readonly record struct PartWindowInventoryChoice(string PartName, string Label, bool Enabled, string? DisabledReason);

/// <summary>The slots row of a part window: the cells, the "2 of 3 slots, volume 40 of 100" line, the items on offer and a dim detail line (the stored mass).</summary>
/// <param name="Cells">One per slot.</param>
/// <param name="Summary">"2 of 3 slots, volume 40 of 100".</param>
/// <param name="Choices">The items that can be added (editor only).</param>
/// <param name="Detail">A dim line (the stored mass), empty for none.</param>
/// <param name="OwnerVessel">The vessel the container is on in flight, -1 in the editor.</param>
/// <param name="OwnerPart">The part instance id in flight, the draft entry id in the editor: whose slots the cells are, so a drag knows where an item came from.</param>
/// <param name="Placeable">Flight only (step 6): these are the controlled person's own slots, so a click on a filled cell puts one item on the ground.</param>
public sealed record PartWindowInventoryRow(IReadOnlyList<PartWindowInventoryCell> Cells, string Summary, IReadOnlyList<PartWindowInventoryChoice> Choices, string Detail,
    int OwnerVessel = -1, string? OwnerPart = null, bool Placeable = false);

/// <summary>What the editor's part window needs to show and change an inventory: the item catalogue, a part lookup, the display name of a part, and the game's part gating.</summary>
/// <param name="Items">The item specs (volume, stack, mass) of every part.</param>
/// <param name="Lookup">A part by name.</param>
/// <param name="StorableItems">The parts the slots can take, in the order to offer them.</param>
/// <param name="DisplayName">A part's name as the player reads it.</param>
/// <param name="Availability">Tech and entry-cost gating (null or not gated: every item is usable).</param>
public sealed record EditorInventoryContext(
    InventoryCatalogue Items,
    Func<string, PartDefinition?> Lookup,
    IReadOnlyList<PartDefinition> StorableItems,
    Func<PartDefinition, string> DisplayName,
    PartAvailability? Availability = null);

public sealed partial class PartWindowModel
{
    /// <summary>Adds one item to the first slot it fits: the id is this prefix and the part's name.</summary>
    public const string EditorActionInvAddPrefix = "editor.inv.add:";

    /// <summary>Adds one item into a given slot (a drag from the item list): this prefix, the slot and the part's name, separated by a colon.</summary>
    public const string EditorActionInvAddToPrefix = "editor.inv.addto:";

    /// <summary>Moves a stack inside the container: this prefix, the slot it comes from and the slot it goes to.</summary>
    public const string EditorActionInvMovePrefix = "editor.inv.move:";

    /// <summary>Takes a whole stack out of the container (a drag out): this prefix and the slot.</summary>
    public const string EditorActionInvRemovePrefix = "editor.inv.remove:";

    /// <summary>Moves a stack from another part of the craft: this prefix, that part's draft entry id, its slot and the slot here.</summary>
    public const string EditorActionInvTransferPrefix = "editor.inv.xfer:";

    /// <summary>The slots row (null for a part with no inventory), in the section order after the deploy toggle.</summary>
    public PartWindowInventoryRow? Inventory { get; set; }

    /// <summary>Flight only (step 5): the controlled person's own slots, shown in the window of a container within reach so items drag between the two. Null otherwise.</summary>
    public PartWindowInventoryRow? Carried { get; set; }

    /// <summary>True for any of the inventory row's action ids.</summary>
    public static bool IsEditorInventoryAction(string actionId) => actionId.StartsWith("editor.inv.", StringComparison.Ordinal);

    private static string StackLabel(string name, int quantity) => quantity > 1 ? name + " x" + quantity.ToString(CultureInfo.InvariantCulture) : name;

    /// <summary>The slots row of an editor part, or null when the part has no inventory.</summary>
    public static PartWindowInventoryRow? BuildInventoryRow(string entryId, PartDefinition part, PartLaunchSettings settings, EditorInventoryContext context)
    {
        if (EditorInventory.Open(part, settings.InventoryModule, context.Items) is not { } holder)
            return null;
        var items = holder.Items;
        var choices = new List<PartWindowInventoryChoice>();
        foreach (var item in context.StorableItems)
        {
            var spec = context.Items.Get(item.Name);
            string? why = null;
            if (context.Availability?.LockOf(item) is { } locked)
                why = Txt.Get("#PERI_l4_inv_locked", locked.Words);
            else if (spec is { } s)
            {
                // The refusal a click would get, worked out on a copy so the row says it before the player tries.
                var probe = EditorInventory.Open(part, holder.ToText(), context.Items)!;
                var result = probe.Items.TryAdd(s);
                if (!result.Ok)
                    why = EditorInventory.RefusalText(result.Refusal);
            }
            choices.Add(new PartWindowInventoryChoice(item.Name, context.DisplayName(item), why is null, why));
        }
        return RowOf(items, name => context.Lookup(name) is { } def ? context.DisplayName(def) : name, choices, -1, entryId);
    }

    /// <summary>The row of any container: a cell per slot, the summary line and the stored mass; <paramref name="nameOf"/> gives an item's display name.</summary>
    public static PartWindowInventoryRow RowOf(ItemInventory items, Func<string, string> nameOf, IReadOnlyList<PartWindowInventoryChoice> choices, int ownerVessel, string? ownerPart)
    {
        var ci = CultureInfo.InvariantCulture;
        var cells = new List<PartWindowInventoryCell>(items.SlotCount);
        for (var i = 0; i < items.SlotCount; i++)
        {
            if (items[i] is not { } slot)
            {
                cells.Add(new PartWindowInventoryCell(i, null, "", 0, Txt.Get("#PERI_l4_inv_empty_slot", (i + 1).ToString(ci))));
                continue;
            }
            var label = StackLabel(nameOf(slot.PartName), slot.Quantity);
            cells.Add(new PartWindowInventoryCell(i, slot.PartName, label, slot.Quantity, Txt.Get("#PERI_l4_inv_slot_label", label, (i + 1).ToString(ci))));
        }
        var detail = items.StoredMassKg > 0.0 ? Txt.Get("#PERI_l4_inv_stored_mass", (items.StoredMassKg / 1000.0).ToString("0.####", ci)) : "";
        return new PartWindowInventoryRow(cells, EditorInventory.Summary(items), choices, detail, ownerVessel, ownerPart);
    }

    /// <summary>
    /// What dropping a stack on a cell asks for, as the action id the window runs, or null when the drop means nothing (the same cell). A drag from the item list
    /// (<paramref name="newItem"/>, editor only) adds that item; from a cell of the same container it moves; from another container it transfers.
    /// </summary>
    public static string? DropActionId(bool editor, PartWindowInventoryRow? source, int sourceSlot, PartWindowInventoryRow target, int targetSlot, string? newItem = null)
    {
        var ci = CultureInfo.InvariantCulture;
        if (newItem is not null)
            return editor ? EditorActionInvAddToPrefix + targetSlot.ToString(ci) + ":" + newItem : null;
        if (source is null)
            return null;
        var same = source.OwnerVessel == target.OwnerVessel && string.Equals(source.OwnerPart, target.OwnerPart, StringComparison.Ordinal);
        if (same && sourceSlot == targetSlot)
            return null;
        if (editor)
            return same
                ? EditorActionInvMovePrefix + sourceSlot.ToString(ci) + ":" + targetSlot.ToString(ci)
                : EditorActionInvTransferPrefix + source.OwnerPart + ":" + sourceSlot.ToString(ci) + ":" + targetSlot.ToString(ci);
        return same
            ? DemoFreePlaySession.ActionInvMove + target.OwnerVessel.ToString(ci) + ":" + target.OwnerPart + ":" + sourceSlot.ToString(ci) + ":" + targetSlot.ToString(ci)
            : DemoFreePlaySession.ActionInvTransfer + source.OwnerVessel.ToString(ci) + ":" + source.OwnerPart + ":" + sourceSlot.ToString(ci) + ":"
                + target.OwnerVessel.ToString(ci) + ":" + target.OwnerPart + ":" + targetSlot.ToString(ci);
    }

    private static string? ApplyInventoryEditor(EditorAssemblyDraft draft, string entryId, PartDefinition part, PartLaunchSettings settings, string actionId, EditorInventoryContext? context)
    {
        if (context is null)
            return Txt.Get("#PERI_l4_inv_no_data");
        if (EditorInventory.Open(part, settings.InventoryModule, context.Items) is not { } holder)
            return Txt.Get("#PERI_l4_inv_no_inventory");
        var ci = CultureInfo.InvariantCulture;

        string? Commit()
        {
            var text = holder.ToText();
            draft.UpdateLaunchSettings(entryId, s => s.WithInventory(text));
            return null;
        }

        if (actionId.StartsWith(EditorActionInvAddPrefix, StringComparison.Ordinal) || actionId.StartsWith(EditorActionInvAddToPrefix, StringComparison.Ordinal))
        {
            var toSlot = -1;
            string name;
            if (actionId.StartsWith(EditorActionInvAddToPrefix, StringComparison.Ordinal))
            {
                var rest = actionId.Substring(EditorActionInvAddToPrefix.Length);
                var colon = rest.IndexOf(':');
                if (colon < 0 || !int.TryParse(rest.AsSpan(0, colon), NumberStyles.Integer, ci, out toSlot))
                    return "bad slot in " + actionId;
                name = rest.Substring(colon + 1);
            }
            else
                name = actionId.Substring(EditorActionInvAddPrefix.Length);
            if (context.Lookup(name) is not { } def || context.Items.Get(name) is not { } spec)
                return Txt.Get("#PERI_l4_inv_unknown_item", name);
            if (context.Availability?.LockOf(def) is { } locked)
                return Txt.Get("#PERI_l4_inv_locked", locked.Words);
            if (toSlot >= 0 && (toSlot >= holder.Items.SlotCount || holder.Items[toSlot] is { } taken && !string.Equals(taken.PartName, name, StringComparison.Ordinal)))
                return Txt.Get("#PERI_l4_inv_slot_taken");
            var added = holder.Items.TryAdd(spec);
            if (!added.Ok)
                return EditorInventory.AddRefusalText(added.Refusal, context.DisplayName(def), spec, holder.Items);
            if (toSlot >= 0 && added.Slot != toSlot && holder.Items[toSlot] is null)
                holder.Items.TryMove(added.Slot, toSlot);
            return Commit();
        }
        if (actionId.StartsWith(EditorActionInvMovePrefix, StringComparison.Ordinal))
        {
            var bits = actionId.Substring(EditorActionInvMovePrefix.Length).Split(':');
            if (bits.Length != 2 || !int.TryParse(bits[0], NumberStyles.Integer, ci, out var from) || !int.TryParse(bits[1], NumberStyles.Integer, ci, out var to))
                return "bad slots in " + actionId;
            var moved = holder.Items.TryMove(from, to);
            return moved.Ok ? Commit() : EditorInventory.RefusalText(moved.Refusal);
        }
        if (actionId.StartsWith(EditorActionInvRemovePrefix, StringComparison.Ordinal))
        {
            if (!int.TryParse(actionId.AsSpan(EditorActionInvRemovePrefix.Length), NumberStyles.Integer, ci, out var slot))
                return "bad slot in " + actionId;
            if (holder.Items[slot] is not { } stack)
                return Txt.Get("#PERI_l4_inv_nothing_there");
            var removed = holder.Items.TryRemove(slot, stack.Quantity, out _);
            return removed.Ok ? Commit() : EditorInventory.RefusalText(removed.Refusal);
        }
        if (actionId.StartsWith(EditorActionInvTransferPrefix, StringComparison.Ordinal))
        {
            var bits = actionId.Substring(EditorActionInvTransferPrefix.Length).Split(':');
            if (bits.Length != 3 || !int.TryParse(bits[1], NumberStyles.Integer, ci, out var fromSlot) || !int.TryParse(bits[2], NumberStyles.Integer, ci, out var toSlot2))
                return "bad transfer " + actionId;
            var sourceId = bits[0];
            if (string.Equals(sourceId, entryId, StringComparison.Ordinal))
            {
                var same = holder.Items.TryMove(fromSlot, toSlot2);
                return same.Ok ? Commit() : EditorInventory.RefusalText(same.Refusal);
            }
            if (!draft.TryGetEntry(sourceId, out var sourceEntry) || context.Lookup(sourceEntry.PartName) is not { } sourcePart)
                return Txt.Get("#PERI_l4_pe_no_draft_part");
            // Symmetry copies share their contents: moving between them would copy over what was just moved.
            if (draft.GetGroupMembers(entryId).Any(m => string.Equals(m.EntryId, sourceId, StringComparison.Ordinal)))
                return Txt.Get("#PERI_l4_inv_symmetry_copies");
            if (EditorInventory.Open(sourcePart, sourceEntry.LaunchSettings?.InventoryModule, context.Items) is not { } sourceHolder)
                return Txt.Get("#PERI_l4_inv_other_no_inventory");
            if (sourceHolder.Items[fromSlot] is not { } stack)
                return Txt.Get("#PERI_l4_inv_nothing_there");
            var moved = ItemInventory.TryTransfer(sourceHolder.Items, fromSlot, stack.Quantity, holder.Items);
            if (!moved.Ok)
                return EditorInventory.RefusalText(moved.Refusal);
            if (toSlot2 >= 0 && toSlot2 < holder.Items.SlotCount && moved.Slot != toSlot2 && holder.Items[toSlot2] is null)
                holder.Items.TryMove(moved.Slot, toSlot2);
            var sourceText = sourceHolder.ToText();
            draft.UpdateLaunchSettings(sourceId, s => s.WithInventory(sourceText));
            return Commit();
        }
        return Txt.Get("#PERI_l4_pe_unknown_action", actionId);
    }
}
