// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The flight HUD (plan 266): one theme (<see cref="UiTheme"/> through <see cref="UiKit.BuildTheme"/>) over the navball instrument and the
/// flight readouts. Replaces the plan 258 text label. Everything it shows comes from <see cref="FlightHudSnapshot"/>.
/// </summary>
public partial class Hud : CanvasLayer
{
    private readonly string _installRoot;
    private readonly Action<StabilityHoldMode> _setHoldMode;
    private readonly Action<string> _log;

    /// <summary>The navball instrument; null until the node is in the tree.</summary>
    public NavballView? Navball { get; private set; }

    /// <summary>The readouts; null until the node is in the tree.</summary>
    public FlightReadouts? Readouts { get; private set; }

    /// <param name="installRoot">The reference install (the navball ball comes from it).</param>
    /// <param name="setHoldMode">Sets the session's stability hold mode.</param>
    /// <param name="log">Log sink.</param>
    public Hud(string installRoot, Action<StabilityHoldMode> setHoldMode, Action<string> log)
    {
        _installRoot = installRoot;
        _setHoldMode = setHoldMode;
        _log = log;
    }

    public override void _Ready()
    {
        var root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var assets = NavballAssets.Load(_installRoot, new TextureCache(_log), _log);
        Navball = new NavballView(assets);
        root.AddChild(Navball);
        Readouts = new FlightReadouts(_setHoldMode);
        root.AddChild(Readouts);
        root.Resized += PlaceNavball;
        CallDeferred(nameof(PlaceNavball));
    }

    private void PlaceNavball()
    {
        if (Navball is null)
            return;
        var size = GetViewport().GetVisibleRect().Size;
        Navball.Position = new Vector2((size.X - Navball.Size.X) * 0.5f, size.Y - Navball.Size.Y - UiTheme.Px(UiTheme.Margin * 0.5f));
    }

    /// <summary>Refreshes every instrument from one snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot, int stage, double universalTime, double warp)
    {
        Navball?.Refresh(snapshot);
        Readouts?.Refresh(snapshot, stage, universalTime, warp);
    }
}
