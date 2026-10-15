// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The context menu of a manoeuvre node (plan 270): Delete and Execute, opened by a right click on the node's dot, as in the Unity map. Execute applies the burn to the
/// orbit at once (the session's <c>ExecuteSelectedManoeuvre</c>); flying it is done with the throttle. A kit panel that stops the mouse; the map closes it on the next click
/// elsewhere.
/// </summary>
public sealed partial class NodeContextMenu : PanelContainer
{
    /// <summary>Delete was chosen.</summary>
    public event Action? DeleteChosen;

    /// <summary>Execute was chosen.</summary>
    public event Action? ExecuteChosen;

    public Button DeleteButton { get; }
    public Button ExecuteButton { get; }

    public NodeContextMenu()
    {
        Name = "NodeContextMenu";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ContextMenuWidth), 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.75f));
        DeleteButton = UiKit.ActionButton("Delete", "Remove this node from the plan");
        DeleteButton.Name = "Delete";
        ExecuteButton = UiKit.ActionButton("Execute", "Apply this node's burn to the orbit at once");
        ExecuteButton.Name = "Execute";
        DeleteButton.Pressed += () =>
        {
            Close();
            DeleteChosen?.Invoke();
        };
        ExecuteButton.Pressed += () =>
        {
            Close();
            ExecuteChosen?.Invoke();
        };
        column.AddChild(DeleteButton);
        column.AddChild(ExecuteButton);
        AddChild(column);
    }

    /// <summary>Opens the menu with its top left corner at (or, near an edge, kept inside) the screen position.</summary>
    public void OpenAt(Vector2 screen)
    {
        Visible = true;
        ResetSize();
        var viewport = GetViewportRect().Size;
        Position = new Vector2(
            Mathf.Clamp(screen.X + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.X - Size.X)),
            Mathf.Clamp(screen.Y + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.Y - Size.Y)));
    }

    /// <summary>Closes the menu.</summary>
    public void Close() => Visible = false;
}
