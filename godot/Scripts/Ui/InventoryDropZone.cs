// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// A place a stack is dragged out to (inventory step 4): the "drop here to remove" strip of an editor window. A drop takes the dragged cell's stack out of its container, through the
/// cell's own <see cref="InventoryDrag.Payload.RemoveFromSource"/>; a drag from the item list or one that may not be removed is refused.
/// </summary>
public sealed partial class InventoryDropZone : PanelContainer
{
    public override bool _CanDropData(Vector2 atPosition, Variant data) => InventoryDrag.IsInventory(data) && InventoryDrag.Current?.RemoveFromSource is not null;

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        var remove = InventoryDrag.IsInventory(data) ? InventoryDrag.Current?.RemoveFromSource : null;
        InventoryDrag.Current = null;
        remove?.Invoke();
    }
}
