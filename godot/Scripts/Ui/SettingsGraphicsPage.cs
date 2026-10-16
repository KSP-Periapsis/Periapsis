// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Graphics page (plan 273): the Godot head's own options (<see cref="GodotGraphicsSettings"/>): the window mode, vertical sync,
/// antialiasing and the sun's shadows. A choice is stored in the head's own section of the shared settings file and applied at once (<see cref="DisplayApplier"/>,
/// the sun light). The Unity head keeps its own graphics category (resolution, quality level) and does not read these, as they do not mean the same there.
/// </summary>
public sealed partial class SettingsGraphicsPage : VBoxContainer
{
    private static readonly string[] WindowModes = { "Windowed", "Fullscreen", "Borderless" };
    private static readonly string[] OnOff = { "Off", "On" };
    private static readonly string[] Antialiasing = { "Off", "2x", "4x", "8x" };

    private readonly SettingsService _settings;
    private HBoxContainer _windowMode = null!;
    private HBoxContainer _vsync = null!;
    private HBoxContainer _msaa = null!;
    private HBoxContainer _shadows = null!;
    private HSlider _shadowDistance = null!;
    private Label _shadowDistanceText = null!;

    public SettingsGraphicsPage(SettingsService settings) => _settings = settings;

    /// <summary>The window-mode choice (the harness presses its buttons).</summary>
    public HBoxContainer WindowModeRow => _windowMode;

    /// <summary>The vertical-sync choice.</summary>
    public HBoxContainer VSyncRow => _vsync;

    /// <summary>The antialiasing choice.</summary>
    public HBoxContainer AntialiasingRow => _msaa;

    /// <summary>The sun-shadows choice.</summary>
    public HBoxContainer ShadowsRow => _shadows;

    /// <summary>The shadow-distance slider (0 to 1, the shared square-root spacing of <see cref="GraphicsSettings.ShadowDistanceToSlider"/>).</summary>
    public HSlider ShadowDistanceSlider => _shadowDistance;

    /// <summary>Stores and applies the distance the slider shows (what letting the handle go does).</summary>
    public void ApplyShadowDistance() => _settings.SetShadowDistance(GraphicsSettings.SliderToShadowDistance(_shadowDistance.Value));

    private static string DistanceText(double slider) => $"{GraphicsSettings.SliderToShadowDistance(slider):F0} m";

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var current = _settings.Graphics;

        AddChild(UiKit.Section("Display"));
        _windowMode = UiKit.Segmented(WindowModes, current.WindowMode, i => Change(g => new GodotGraphicsSettings
            { WindowMode = i, VSync = g.VSync, Msaa = g.Msaa, Shadows = g.Shadows }));
        AddChild(UiKit.FormRow("Window mode", _windowMode));
        _vsync = UiKit.Segmented(OnOff, current.VSync ? 1 : 0, i => Change(g => new GodotGraphicsSettings
            { WindowMode = g.WindowMode, VSync = i == 1, Msaa = g.Msaa, Shadows = g.Shadows }));
        AddChild(UiKit.FormRow("Vertical sync", _vsync));

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("Quality"));
        _msaa = UiKit.Segmented(Antialiasing, Array.IndexOf(GodotGraphicsSettings.MsaaLevels.ToArray(), current.Msaa), i => Change(g => new GodotGraphicsSettings
            { WindowMode = g.WindowMode, VSync = g.VSync, Msaa = GodotGraphicsSettings.MsaaLevels[i], Shadows = g.Shadows }));
        AddChild(UiKit.FormRow("Antialiasing", _msaa));
        _shadows = UiKit.Segmented(OnOff, current.Shadows ? 1 : 0, i => Change(g => new GodotGraphicsSettings
            { WindowMode = g.WindowMode, VSync = g.VSync, Msaa = g.Msaa, Shadows = i == 1 }));
        AddChild(UiKit.FormRow("Sun shadows", _shadows));
        // Plan 280: how far from the camera the sun's shadows are drawn. The same setting as the Unity head's slider; applied when the handle is let go.
        _shadowDistance = UiKit.Slider(GraphicsSettings.ShadowDistanceToSlider(_settings.ShadowDistanceMetres));
        _shadowDistance.Name = "ShadowDistance";
        _shadowDistance.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _shadowDistanceText = UiKit.Text(DistanceText(_shadowDistance.Value), UiTheme.FontBody);
        _shadowDistanceText.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth + 12), 0);
        _shadowDistanceText.VerticalAlignment = VerticalAlignment.Center;
        var distanceBox = new HBoxContainer();
        distanceBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        distanceBox.AddChild(_shadowDistance);
        distanceBox.AddChild(_shadowDistanceText);
        AddChild(UiKit.FormRow("Shadow distance", distanceBox));
        _shadowDistance.ValueChanged += value => _shadowDistanceText.Text = DistanceText(value);
        _shadowDistance.DragEnded += _ => ApplyShadowDistance();

        AddChild(UiKit.Text("Applies at once. The Unity head keeps its own graphics options.", UiTheme.FontCaption, UiTheme.TextDim));
    }

    private void Change(Func<GodotGraphicsSettings, GodotGraphicsSettings> change) => _settings.SetGraphics(change(_settings.Graphics));
}
