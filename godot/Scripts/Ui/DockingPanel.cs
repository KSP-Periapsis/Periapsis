// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Docking tool's panel (plan 286), the Godot counterpart of the Unity head's Docking tool: the "orbit pair" fixture (two copies of the docking craft 40 m apart in a
/// 100 km orbit, the second targeted), "place target" (a hover target beside the craft) and "dock" (the session's <c>TryDockWithTarget</c>, the Enter key's call), the
/// target with its distance and closing speed, and the last refusal. The words are the shared <see cref="DockingToolModel"/>.
/// </summary>
public sealed partial class DockingPanel : DraggablePanel
{
    private readonly DemoFreePlaySession _session;
    private readonly Label _target;
    private readonly Label _failure;

    /// <summary>The "orbit pair" button.</summary>
    public Button OrbitPairButton { get; }

    /// <summary>The "place target" button.</summary>
    public Button PlaceTargetButton { get; }

    /// <summary>The "dock" button.</summary>
    public Button DockButton { get; }

    /// <summary>What "orbit pair" does (the boot node spawns the pair and moves the scene on to it); null leaves the button without effect.</summary>
    public Action? OrbitPair { get; set; }

    public DockingPanel(DemoFreePlaySession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "docking"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "DockingPanel";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text("DOCKING", UiTheme.FontHeading, UiTheme.Text));
        var actions = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        OrbitPairButton = UiKit.ActionButton("Orbit pair", "Two copies of the docking craft in orbit, 40 m apart, the second targeted (replaces the flight)");
        OrbitPairButton.Name = "OrbitPairBtn";
        OrbitPairButton.Pressed += () => OrbitPair?.Invoke();
        PlaceTargetButton = UiKit.ActionButton("Place target", "Put a hover target beside the craft");
        PlaceTargetButton.Name = "PlaceTargetBtn";
        PlaceTargetButton.Pressed += () => _session.SpawnDockingTarget();
        actions.AddChild(OrbitPairButton);
        actions.AddChild(PlaceTargetButton);
        column.AddChild(actions);
        DockButton = UiKit.ActionButton("Dock", "Dock with the target when inside the gate");
        DockButton.Name = "DockBtn";
        UiKit.WithHotkey(DockButton, "flight.dock_with_target");
        DockButton.Pressed += () => _session.TryDockWithTarget();
        column.AddChild(DockButton);
        column.AddChild(UiKit.HorizontalDivider());
        _target = UiKit.Text("no target", UiTheme.FontBody, UiTheme.Text);
        _target.Name = "Target";
        _target.ClipText = true;
        column.AddChild(_target);
        _failure = UiKit.Text("", UiTheme.FontCaption, UiTheme.Warning);
        _failure.Name = "Failure";
        _failure.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _failure.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth - 40f), 0);
        column.AddChild(_failure);
        AddChild(column);
    }

    /// <summary>The target line as drawn.</summary>
    public string TargetText => _target.Text;

    /// <summary>The refusal line as drawn.</summary>
    public string FailureText => _failure.Text;

    /// <summary>Redraws from the session.</summary>
    public void Refresh()
    {
        _target.Text = DockingToolModel.TargetLine(_session);
        _failure.Text = DockingToolModel.FailureLine(_session);
    }
}
