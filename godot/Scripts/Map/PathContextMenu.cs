// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 384: the small popup a click on an orbit path opens in the map (the current orbit, a planned orbit, an encounter patch): "Warp here" (time-warp to that point, stopping
/// just before it) and "Add manoeuvre node" (a node at that point, the placement a click used to do on its own). A kit panel that stops the mouse; the map closes it on the next
/// click elsewhere.
/// </summary>
public sealed partial class PathContextMenu : PanelContainer
{
    /// <summary>"Warp here" was chosen, with the time of the point.</summary>
    public event Action<double>? WarpChosen;

    /// <summary>"Add manoeuvre node" was chosen, with the time of the point.</summary>
    public event Action<double>? AddNodeChosen;

    /// <summary>"Focus here" was chosen (plan 1698): the map frames the point the menu was opened on, with the attractor it is about (the host keeps both).</summary>
    public event Action? FocusChosen;

    public Button WarpButton { get; }
    public Button AddNodeButton { get; }
    public Button FocusButton { get; }

    /// <summary>The time of the point the menu is open for.</summary>
    public double Ut { get; private set; }

    public PathContextMenu()
    {
        Name = "PathContextMenu";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PathMenuWidth), 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.75f));
        WarpButton = UiKit.ActionButton(Txt.Get("#PERI_map_warp_here"), Txt.Get("#PERI_map_warp_here_tip"));
        WarpButton.Name = "WarpHere";
        AddNodeButton = UiKit.ActionButton(Txt.Get("#PERI_map_add_node"), Txt.Get("#PERI_map_add_node_tip"));
        AddNodeButton.Name = "AddNode";
        FocusButton = UiKit.ActionButton(Txt.Get("#PERI_map_focus_here"), Txt.Get("#PERI_map_focus_here_tip"));
        FocusButton.Name = "FocusHere";
        WarpButton.Pressed += () =>
        {
            Close();
            WarpChosen?.Invoke(Ut);
        };
        AddNodeButton.Pressed += () =>
        {
            Close();
            AddNodeChosen?.Invoke(Ut);
        };
        FocusButton.Pressed += () =>
        {
            Close();
            FocusChosen?.Invoke();
        };
        column.AddChild(WarpButton);
        column.AddChild(AddNodeButton);
        column.AddChild(FocusButton);
        AddChild(column);
    }

    /// <summary>Opens the menu for the point at <paramref name="ut"/>, its top left corner at (or, near an edge, kept inside) the screen position.</summary>
    /// <param name="screen">The pointer position.</param>
    /// <param name="ut">The time of the clicked point.</param>
    /// <param name="nowUt">The present universal time: a point not far enough ahead cannot be warped to.</param>
    /// <param name="nodeRefusal">Plan 417: why a manoeuvre node cannot be added here (the tracking station's level), or null; the button is then disabled and says so.</param>
    public void OpenAt(Vector2 screen, double ut, double nowUt, string? nodeRefusal = null)
    {
        Ut = ut;
        WarpButton.Disabled = ut - nowUt <= DemoFreePlaySession.WarpStopLeadSeconds;
        AddNodeButton.Disabled = nodeRefusal is not null;
        AddNodeButton.TooltipText = nodeRefusal ?? Txt.Get("#PERI_map_add_node_tip");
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
