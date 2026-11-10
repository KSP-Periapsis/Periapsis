// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Diagnostics;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The build's version in one corner of every screen (plan 641): a small dim label ("2026.10.25.3 (a1b2c3d)", no game name) on its own canvas layer above every scene and
/// the loading screen, owned by <see cref="BootFlow"/> so it is there in the start menu, the loading screen, the space centre, both editors, the flight, the map, the tracking
/// station and every other building. It takes no mouse input and sits in the bottom-left corner, where no HUD element is drawn.
/// </summary>
public sealed partial class VersionLabel : CanvasLayer
{
    /// <summary>The layer: above the loading screen (90) and the frame-rate counter (100).</summary>
    public const int LayerIndex = 101;

    private readonly Control _root = new() { Name = "VersionRoot", MouseFilter = Control.MouseFilterEnum.Ignore };
    private Label _label = null!;

    public VersionLabel()
    {
        Name = "VersionLabel";
        Layer = LayerIndex;
    }

    /// <summary>The text shown (the build's display version).</summary>
    public string Text => _label.Text;

    /// <summary>The label control (the harness measures where it is drawn).</summary>
    public Label Label => _label;

    public override void _Ready()
    {
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _label = UiKit.Text(BuildInfo.DisplayWithChannel, FontSize, new Color(UiTheme.TextDim, 0.7f));
        _label.Name = "VersionText";
        _label.AddThemeConstantOverride("outline_size", UiTheme.PxI(2));
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.65f));
        _root.AddChild(_label);
        Place();
    }

    /// <summary>Re-reads the UI scale (the window's size and the settings changed).</summary>
    public void Refresh()
    {
        if (_label is null)
            return;
        _label.AddThemeFontSizeOverride("font_size", UiTheme.PxI(FontSize));
        _label.AddThemeConstantOverride("outline_size", UiTheme.PxI(2));
        Place();
    }

    /// <summary>The font size, unscaled: one under a caption, so the label fits in the strip below the screens' panels (they end 20 px above the bottom edge).</summary>
    private const int FontSize = UiTheme.FontCaption - 1;

    private void Place()
    {
        // The window's panels keep a 20 px margin: the label lives in that strip, at the very bottom, so it covers nothing.
        var margin = (int)UiTheme.Px(1);
        _label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, margin);
        _label.GrowHorizontal = Control.GrowDirection.End;
        _label.GrowVertical = Control.GrowDirection.Begin;
    }
}
