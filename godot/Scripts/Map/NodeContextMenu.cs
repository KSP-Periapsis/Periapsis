// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The menu of a manoeuvre node (plans 270 and 710): Warp to node, Edit node, Delete node, and Execute, opened by a click on the node's dot (left or right, as the original's
/// node popup). Warp to node time-warps to just before the node's burn starts; Edit node opens the manoeuvre panel with the node selected (its Δv handles and time); Delete removes
/// it; Execute applies the burn to the orbit at once (the session's <c>ExecuteSelectedManoeuvre</c>). A kit panel that stops the mouse; the map closes it on the next click elsewhere.
/// </summary>
public sealed partial class NodeContextMenu : PanelContainer
{
    /// <summary>Delete was chosen.</summary>
    public event Action? DeleteChosen;

    /// <summary>Execute was chosen.</summary>
    public event Action? ExecuteChosen;

    /// <summary>Warp to node was chosen.</summary>
    public event Action? WarpChosen;

    /// <summary>Edit node was chosen.</summary>
    public event Action? EditChosen;

    public Button WarpButton { get; }
    public Button EditButton { get; }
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
        WarpButton = Entry(column, "Warp to node", "Time-warp to just before this node's burn starts", "WarpToNode", () => WarpChosen?.Invoke());
        EditButton = Entry(column, "Edit node", "Open the manoeuvre panel on this node", "EditNode", () => EditChosen?.Invoke());
        DeleteButton = Entry(column, "Delete node", "Remove this node from the plan", "Delete", () => DeleteChosen?.Invoke());
        ExecuteButton = Entry(column, "Execute", "Apply this node's burn to the orbit at once", "Execute", () => ExecuteChosen?.Invoke());
        AddChild(column);
    }

    private Button Entry(Container column, string text, string tooltip, string name, Action chosen)
    {
        var button = UiKit.ActionButton(text, tooltip);
        button.Name = name;
        button.Pressed += () =>
        {
            Close();
            chosen();
        };
        column.AddChild(button);
        return button;
    }

    /// <summary>Opens the menu with its top left corner at (or, near an edge, kept inside) the screen position.</summary>
    /// <param name="screen">The pointer position.</param>
    /// <param name="secondsToBurnStart">Seconds from now to the node's burn start: Warp to node is disabled when it is not further ahead than the warp's stop lead.</param>
    public void OpenAt(Vector2 screen, double secondsToBurnStart = double.PositiveInfinity)
    {
        WarpButton.Disabled = secondsToBurnStart <= DemoFreePlaySession.WarpStopLeadSeconds;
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
