// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>What is being dragged between inventory cells (inventory steps 4 and 5): a cell of some row, or an item taken from the list. One drag at a time.</summary>
public static class InventoryDrag
{
    /// <summary>The value every inventory drag carries, so a drop target can tell it from any other drag.</summary>
    public const string Tag = "periapsis.inventory";

    /// <summary>The drag under way, or null.</summary>
    public static Payload? Current { get; set; }

    /// <summary>The thing dragged: the row and slot it came from (null for a new item from the list), what it is called, and how to take it out of the container (null where that is not allowed).</summary>
    public sealed record Payload(PartWindowInventoryRow? Row, int Slot, string? NewItem, string Label, Action? RemoveFromSource);

    /// <summary>The small panel that follows the pointer.</summary>
    public static Control Preview(string label) => UiKit.Panel(UiKit.Text(label, UiTheme.FontBody, UiTheme.Text), active: true);

    /// <summary>True when <paramref name="data"/> is an inventory drag.</summary>
    public static bool IsInventory(Variant data) => data.VariantType == Variant.Type.String && data.AsString() == Tag && Current is not null;
}

/// <summary>
/// One slot of a container in a part window, or an item on offer in the editor (inventory steps 4 and 5): a kit button that can be dragged and dropped on. A cell is a drag source
/// when it holds something and a drop target when <see cref="IsTarget"/>; the drop runs the action <see cref="PartWindowModel.DropActionId"/> names through <see cref="DropAction"/>.
/// </summary>
public sealed partial class InventorySlotButton : Button
{
    /// <summary>The row this cell belongs to.</summary>
    public PartWindowInventoryRow? Row { get; init; }

    /// <summary>The slot index in <see cref="Row"/>, -1 for an item on offer.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>True in the vessel editor (the ids differ from flight's).</summary>
    public bool Editor { get; init; }

    /// <summary>True when something can be dropped on the cell (slots yes, the offer list no).</summary>
    public bool IsTarget { get; init; } = true;

    /// <summary>The part name when the cell is an item on offer (a drag from it adds that item), else null.</summary>
    public string? NewItem { get; init; }

    /// <summary>True when the offered item can be used now (a locked or refused one cannot be dragged).</summary>
    public bool Usable { get; init; } = true;

    /// <summary>Runs the action id a drop asked for.</summary>
    public Action<string>? DropAction { get; set; }

    /// <summary>Takes this cell's stack out of its container (the editor's drag out); null where that is not allowed.</summary>
    public Action? RemoveFromSource { get; set; }

    /// <summary>The cell's content as drawn (empty for an empty slot).</summary>
    public PartWindowInventoryCell? Cell => Row is not null && Slot >= 0 && Slot < Row.Cells.Count ? Row.Cells[Slot] : null;

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (NewItem is not null)
        {
            if (!Usable)
                return default;
            InventoryDrag.Current = new InventoryDrag.Payload(null, -1, NewItem, Text, null);
        }
        else if (Cell is { PartName: not null } cell)
            InventoryDrag.Current = new InventoryDrag.Payload(Row, Slot, null, cell.Label, RemoveFromSource);
        else
            return default;
        if (GetViewport()?.GuiIsDragging() == true) // not while a harness calls the handler directly
            SetDragPreview(InventoryDrag.Preview(InventoryDrag.Current!.Label));
        return InventoryDrag.Tag;
    }

    /// <summary>The action a drop of the current drag on this cell would run, or null when it means nothing here.</summary>
    public string? ActionForCurrentDrop() =>
        IsTarget && Row is not null && InventoryDrag.Current is { } drag
            ? PartWindowModel.DropActionId(Editor, drag.Row, drag.Slot, Row, Slot, drag.NewItem)
            : null;

    public override bool _CanDropData(Vector2 atPosition, Variant data) => InventoryDrag.IsInventory(data) && ActionForCurrentDrop() is not null;

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        var action = InventoryDrag.IsInventory(data) ? ActionForCurrentDrop() : null;
        InventoryDrag.Current = null;
        if (action is not null)
            DropAction?.Invoke(action);
    }
}
