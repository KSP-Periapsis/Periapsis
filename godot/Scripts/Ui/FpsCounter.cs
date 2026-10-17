// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The frame-rate counter (plan 332): a small pill with the frames per second in one corner of the window, over every screen (the menus, the hub, the editor, the
/// flight and the map). It is its own canvas layer above the rest, owned by <see cref="BootFlow"/>, so it is there whichever scene is running, and it takes no
/// mouse input. Off by default; <see cref="Apply"/> shows or hides it and moves it to the corner the player chose (<see cref="GodotGraphicsSettings"/>).
/// </summary>
public sealed partial class FpsCounter : CanvasLayer
{
    /// <summary>The layer the counter is on: above the modal windows (30) and everything else.</summary>
    public const int LayerIndex = 100;

    /// <summary>How often the number is rewritten, in seconds (it is read from the engine's own one-second average).</summary>
    public const double RefreshSeconds = 0.25;

    private readonly Control _root = new() { Name = "FpsRoot", MouseFilter = Control.MouseFilterEnum.Ignore };
    private PanelContainer _pill = null!;
    private Label _label = null!;
    private double _timer;
    private int _corner = GodotGraphicsSettings.FpsCornerTopLeft;

    public FpsCounter()
    {
        Name = "FpsCounter";
        Layer = LayerIndex;
        Visible = false;
    }

    /// <summary>The number the counter shows now ("" before the first reading).</summary>
    public string Text => _label.Text;

    /// <summary>The corner it sits in (one of the <c>GodotGraphicsSettings.FpsCorner…</c> codes).</summary>
    public int Corner => _corner;

    /// <summary>The counter's pill (the harness measures where it is drawn).</summary>
    public Control Pill => _pill;

    public override void _Ready()
    {
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        (_pill, _label) = UiKit.Pill("", UiTheme.FontCaption + 1, false);
        _label.HorizontalAlignment = HorizontalAlignment.Right;
        _label.CustomMinimumSize = new Vector2(UiTheme.Px(56), 0);
        _pill.Name = "FpsPill";
        _root.AddChild(_pill);
        Place(_corner);
        Refresh();
    }

    /// <summary>Shows or hides the counter and puts it in the corner (the head's graphics settings).</summary>
    public void Apply(GodotGraphicsSettings graphics)
    {
        Visible = graphics.ShowFps;
        if (graphics.FpsCorner != _corner)
        {
            _corner = graphics.FpsCorner;
            if (_pill is not null)
                Place(_corner);
        }
        if (Visible)
            Refresh();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _timer -= delta;
        if (_timer > 0)
            return;
        _timer = RefreshSeconds;
        Refresh();
    }

    private void Refresh()
    {
        if (_label is null)
            return;
        _label.Text = Engine.GetFramesPerSecond().ToString("0", CultureInfo.InvariantCulture) + " FPS";
    }

    private void Place(int corner)
    {
        var right = corner is GodotGraphicsSettings.FpsCornerTopRight or GodotGraphicsSettings.FpsCornerBottomRight;
        var bottom = corner is GodotGraphicsSettings.FpsCornerBottomLeft or GodotGraphicsSettings.FpsCornerBottomRight;
        var preset = (right, bottom) switch
        {
            (false, false) => Control.LayoutPreset.TopLeft,
            (true, false) => Control.LayoutPreset.TopRight,
            (false, true) => Control.LayoutPreset.BottomLeft,
            _ => Control.LayoutPreset.BottomRight,
        };
        var margin = UiTheme.Px(UiTheme.Gap * 1.5f);
        _pill.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize, (int)margin);
        _pill.GrowHorizontal = right ? Control.GrowDirection.Begin : Control.GrowDirection.End;
        _pill.GrowVertical = bottom ? Control.GrowDirection.Begin : Control.GrowDirection.End;
    }
}
