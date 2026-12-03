// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2009: the grip of a mod row on the mods page, the one thing a row is dragged by. It carries the folder name as the drag payload and shows the name
/// under the cursor. <see cref="DragEnded"/> tells the panel to drop the insertion line.
/// </summary>
public sealed partial class ModOrderGrip : Control
{
    /// <summary>How many drags the engine started on a grip (the harness reads it).</summary>
    public static int DragsStarted { get; private set; }

    /// <summary>The folder this grip moves.</summary>
    public string Folder { get; }

    /// <summary>Raised when the drag this grip started ends (dropped or cancelled).</summary>
    public event Action? DragEnded;

    public ModOrderGrip(string folder, string tooltip)
    {
        Folder = folder;
        Name = "ModGrip_" + folder;
        TooltipText = tooltip;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Move;
        CustomMinimumSize = new Vector2(UiTheme.Px(12), UiTheme.Px(24));
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        DragsStarted++;
        var label = UiKit.Text(Folder, UiTheme.FontBody);
        var pill = UiKit.Panel(label, active: true);
        pill.MouseFilter = MouseFilterEnum.Ignore;
        SetDragPreview(pill);
        return Folder;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationDragEnd)
            DragEnded?.Invoke();
    }

    public override void _Draw()
    {
        // Six dots, two columns of three: the usual grip mark.
        var dot = Mathf.Max(1.2f, Size.X * 0.09f);
        for (var column = 0; column < 2; column++)
        {
            for (var row = 0; row < 3; row++)
                DrawCircle(new Vector2(Size.X * (0.32f + 0.36f * column), Size.Y * (0.5f + 0.22f * (row - 1))), dot, UiTheme.TextDim);
        }
    }
}

/// <summary>
/// Plan 2009: a row of the mods page as a drop target. A grip dragged over it asks the panel whether it may land above or below the row (the half of the row
/// the pointer is in); the panel draws the insertion line on that edge and does the move, through the same path as the arrows. The check box and the buttons
/// are children that would stop a drop, so the row takes their drops too (<see cref="ForwardDropsFrom"/>).
/// </summary>
public sealed partial class ModOrderRow : HBoxContainer
{
    /// <summary>The folder of this row.</summary>
    public string Folder { get; }

    /// <summary>The edge an insertion line is drawn on now: -1 top, +1 bottom, 0 none (the harness reads it).</summary>
    public int LineEdge { get; private set; }

    /// <summary>Asked while a row is dragged over: the folder dragged, and whether the pointer is in the lower half. True when the drop would move it.</summary>
    public Func<ModOrderRow, string, bool, bool>? Accepts { get; set; }

    /// <summary>Raised with the folder dropped, and whether it was dropped in the lower half.</summary>
    public event Action<ModOrderRow, string, bool>? Dropped;

    public ModOrderRow(string folder)
    {
        Folder = folder;
        Name = "ModRow_" + folder;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    /// <summary>Draws the insertion line on the top (-1) or bottom (+1) edge, or hides it (0).</summary>
    public void SetLine(int edge)
    {
        if (LineEdge == edge)
            return;
        LineEdge = edge;
        QueueRedraw();
    }

    /// <summary>Makes a drop over <paramref name="child"/> count as a drop over this row (a child that stops the mouse would not pass it on).</summary>
    public void ForwardDropsFrom(Control child)
    {
        child.SetDragForwarding(
            new Callable(),
            Callable.From<Vector2, Variant, bool>((at, data) => CanDropAt(at + child.Position, data)),
            Callable.From<Vector2, Variant>((at, data) => DropAt(at + child.Position, data)));
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => CanDropAt(atPosition, data);

    public override void _DropData(Vector2 atPosition, Variant data) => DropAt(atPosition, data);

    public override void _Draw()
    {
        if (LineEdge == 0)
            return;
        var thick = UiTheme.Px(3);
        var y = LineEdge < 0 ? 0f : Size.Y;
        DrawRect(new Rect2(0, y - thick * 0.5f, Size.X, thick), UiTheme.Accent);
    }

    private bool CanDropAt(Vector2 atPosition, Variant data)
    {
        if (data.VariantType != Variant.Type.String || Accepts is null)
            return false;
        return Accepts(this, data.AsString(), atPosition.Y > Size.Y * 0.5f);
    }

    private void DropAt(Vector2 atPosition, Variant data)
    {
        if (data.VariantType == Variant.Type.String)
            Dropped?.Invoke(this, data.AsString(), atPosition.Y > Size.Y * 0.5f);
    }
}
