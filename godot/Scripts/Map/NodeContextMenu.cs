// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The menu of a manoeuvre node (plans 270, 710 and 720): Warp to node, Edit node and Delete node, opened by a click on the node's dot (left or right, as the original's
/// node popup). Warp to node time-warps to just before the node's burn starts; Edit node opens the manoeuvre panel with the node selected (its Δv handles and time); Delete removes
/// it. There is no Execute (the original had none; plan 720). A kit panel that stops the mouse; the map closes it on the next click elsewhere.
/// </summary>
public sealed partial class NodeContextMenu : PanelContainer
{
    /// <summary>Delete was chosen.</summary>
    public event Action? DeleteChosen;

    /// <summary>Warp to node was chosen.</summary>
    public event Action? WarpChosen;

    /// <summary>Edit node was chosen.</summary>
    public event Action? EditChosen;

    /// <summary>Focus here was chosen (plan 1698): the map frames the node and follows it while it is the selected one.</summary>
    public event Action? FocusChosen;

    public Button WarpButton { get; }
    public Button EditButton { get; }
    public Button FocusButton { get; }
    public Button DeleteButton { get; }

    public NodeContextMenu()
    {
        Name = "NodeContextMenu";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ContextMenuWidth), 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.75f));
        WarpButton = Entry(column, Txt.Get("#PERI_map_warp_to_node"), Txt.Get("#PERI_map_warp_to_node_tip"),"WarpToNode", () => WarpChosen?.Invoke());
        EditButton = Entry(column, Txt.Get("#PERI_map_edit_node"), Txt.Get("#PERI_map_edit_node_tip"),"EditNode", () => EditChosen?.Invoke());
        FocusButton = Entry(column, Txt.Get("#PERI_map_focus_here"), Txt.Get("#PERI_map_focus_here_tip"), "FocusHere", () => FocusChosen?.Invoke());
        DeleteButton = Entry(column, Txt.Get("#PERI_map_delete_node"), Txt.Get("#PERI_map_delete_node_tip"),"Delete", () => DeleteChosen?.Invoke());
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
