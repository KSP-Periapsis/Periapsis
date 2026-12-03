// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Gui;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1953: a right click queued for a window reaches that window's function as <c>Event.current</c> (a mouse down with the button and the window-local
/// position), and nowhere else. A slot's hit test (KIS's item context menu opens on a button-1 mouse down inside the slot) depends on it.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiPressTests
{
    [Fact]
    public void A_right_press_queued_for_a_window_is_the_event_its_function_sees()
    {
        const string owner = "Test.Owner";
        GuiRecorder.Press(owner, 7, 33f, 44f, 1);
        GuiRecorder.BeginPass(EventType.MouseDown);
        GuiRecorder.BeginBehaviour(owner);
        EventType? seenType = null;
        int seenButton = -1;
        Vector2 seenPosition = default;
        var other = 0;
        GUI.Window(7, new Rect(10, 10, 200, 200), _ =>
        {
            seenType = Event.current.type;
            seenButton = Event.current.button;
            seenPosition = Event.current.mousePosition;
        }, "slots");
        GUI.Window(8, new Rect(10, 300, 200, 200), _ =>
        {
            if (Event.current.type == EventType.MouseDown)
                other++;
        }, "other");
        GuiRecorder.EndPass();

        Assert.Equal(EventType.MouseDown, seenType);
        Assert.Equal(1, seenButton);
        Assert.Equal(33f, seenPosition.x, 3);
        Assert.Equal(44f, seenPosition.y, 3);
        Assert.Equal(0, other);
    }

    /// <summary>One press at (<paramref name="x"/>, <paramref name="y"/>) on a window with a slot (a hit test of the mouse event) and a drag area drawn after it.</summary>
    private static (bool StartsDrag, int SlotPresses) PressSlotWindow(string owner, float x, float y, bool slotUsesTheEvent, Rect dragArea)
    {
        var slotPresses = 0;
        GuiRecorder.Press(owner, 5, x, y, 0);
        GuiRecorder.BeginPass(EventType.MouseDown);
        GuiRecorder.BeginBehaviour(owner);
        GUI.Window(5, new Rect(10, 10, 200, 200), _ =>
        {
            var slot = new Rect(20, 40, 50, 50);
            if (Event.current.type == EventType.MouseDown && slot.Contains(Event.current.mousePosition))
            {
                slotPresses++;
                if (slotUsesTheEvent)
                    Event.current.Use();
            }
            GUI.DragWindow(dragArea);
        }, "slots");
        GuiRecorder.EndPass();
        return (GuiRecorder.LastPressStartsDrag, slotPresses);
    }

    [Fact]
    public void A_press_on_a_slot_that_uses_the_event_does_not_start_the_window_drag_and_one_on_empty_area_does()
    {
        var whole = new Rect(0, 0, 1e6f, 1e6f);
        var onSlot = PressSlotWindow("Test.Slot", 30f, 50f, true, whole);
        Assert.Equal(1, onSlot.SlotPresses);
        Assert.False(onSlot.StartsDrag);

        var onEmpty = PressSlotWindow("Test.Slot", 150f, 150f, true, whole);
        Assert.Equal(0, onEmpty.SlotPresses);
        Assert.True(onEmpty.StartsDrag);
    }

    [Fact]
    public void Negative_control_a_slot_that_leaves_the_event_unused_lets_the_drag_area_take_the_press()
    {
        // The same press on the slot, but the slot does not use the event: the drag area, drawn after it, takes it (the engine's rule).
        var onSlot = PressSlotWindow("Test.Slot", 30f, 50f, false, new Rect(0, 0, 1e6f, 1e6f));
        Assert.Equal(1, onSlot.SlotPresses);
        Assert.True(onSlot.StartsDrag);
    }

    [Fact]
    public void A_press_outside_a_title_strip_drag_area_does_not_drag_the_window()
    {
        var below = PressSlotWindow("Test.Slot", 150f, 150f, true, new Rect(0, 0, 200, 20));
        Assert.False(below.StartsDrag);
        var onTitle = PressSlotWindow("Test.Slot", 150f, 8f, true, new Rect(0, 0, 200, 20));
        Assert.True(onTitle.StartsDrag);
    }

    [Fact]
    public void A_press_no_window_took_is_dropped_at_the_end_of_the_pass()
    {
        GuiRecorder.Press("Test.Gone", 1, 5f, 5f, 0);
        GuiRecorder.BeginPass(EventType.MouseDown);
        GuiRecorder.BeginBehaviour("Test.Other");
        var sawDown = false;
        GUI.Window(1, new Rect(0, 0, 50, 50), _ => sawDown = Event.current.type == EventType.MouseDown, "w");
        GuiRecorder.EndPass();
        Assert.False(sawDown);

        GuiRecorder.BeginPass();
        GuiRecorder.BeginBehaviour("Test.Gone");
        var sawLater = false;
        GUI.Window(1, new Rect(0, 0, 50, 50), _ => sawLater = Event.current.type == EventType.MouseDown, "w");
        GuiRecorder.EndPass();
        Assert.False(sawLater);
    }
}
