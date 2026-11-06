// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1500: the mouse wheel scrolls a page and never changes a value. Godot's sliders, spin boxes and drop-downs take the wheel themselves, so a scroll through a settings page
/// moved every slider the pointer crossed. <see cref="Install"/> watches the tree (once) and, for every such control that is added, turns the wheel off (a slider's
/// <c>Scrollable</c>) or hands the wheel to the nearest <see cref="ScrollContainer"/> above it (a spin box, a drop-down). Values change by dragging, clicking and the keyboard only.
/// </summary>
public static class WheelGuard
{
    private static SceneTree? _tree;

    /// <summary>Guards every control of the tree that takes the wheel, those in it now and those added later. Safe to call again.</summary>
    public static void Install(SceneTree tree)
    {
        if (ReferenceEquals(_tree, tree))
            return;
        _tree = tree;
        tree.NodeAdded += Guard;
        Walk(tree.Root);
    }

    private static void Walk(Node node)
    {
        Guard(node);
        foreach (var child in node.GetChildren())
            Walk(child);
    }

    /// <summary>Makes one control ignore the wheel for its own value; other nodes are left alone.</summary>
    public static void Guard(Node node)
    {
        switch (node)
        {
            case Slider slider:
                slider.Scrollable = false;
                break;
            case SpinBox or OptionButton:
                var control = (Control)node;
                control.GuiInput += e => Forward(control, e);
                break;
        }
    }

    private static void Forward(Control from, InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb || mb.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight))
            return;
        from.AcceptEvent();
        var scroll = NearestScroll(from);
        if (scroll is null)
            return;
        var step = Mathf.Max(1, (int)(Mathf.Max(from.Size.Y, 24) * 2 * mb.Factor));
        switch (mb.ButtonIndex)
        {
            case MouseButton.WheelUp: scroll.ScrollVertical -= step; break;
            case MouseButton.WheelDown: scroll.ScrollVertical += step; break;
            case MouseButton.WheelLeft: scroll.ScrollHorizontal -= step; break;
            default: scroll.ScrollHorizontal += step; break;
        }
    }

    private static ScrollContainer? NearestScroll(Node from)
    {
        for (var n = from.GetParent(); n is not null; n = n.GetParent())
            if (n is ScrollContainer s)
                return s;
        return null;
    }
}
