// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 2131: the world as a drop target of an inventory drag, as in the original (a stack dragged out of an inventory window and released over the world, outside every window, is put on the
/// ground in front of the person). A full-screen control behind the part windows: it ignores the mouse, so world clicks pass, except while an inventory drag is under way, when it takes the
/// drop that no window took. The drag's own <see cref="InventoryDrag.Payload.RemoveFromSource"/> does the putting down. The end of any drag clears the drag state (a drop on a window that refuses leaves it set).
/// </summary>
public sealed partial class InventoryWorldDrop : Control
{
    public InventoryWorldDrop()
    {
        Name = "InventoryWorldDrop";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>True while an inventory drag that may be put on the ground is under way (the overlay takes the mouse then).</summary>
    public bool Active => InventoryDrag.Current?.RemoveFromSource is not null;

    public override void _Process(double delta)
    {
        var filter = Active ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        if (MouseFilter != filter)
            MouseFilter = filter;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => InventoryDrag.IsInventory(data) && Active;

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        var remove = InventoryDrag.IsInventory(data) ? InventoryDrag.Current?.RemoveFromSource : null;
        InventoryDrag.Current = null;
        remove?.Invoke();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationDragEnd)
            InventoryDrag.Current = null;
    }
}
