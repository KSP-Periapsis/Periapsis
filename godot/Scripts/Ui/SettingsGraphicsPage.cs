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

    public SettingsGraphicsPage(SettingsService settings) => _settings = settings;

    /// <summary>The window-mode choice (the harness presses its buttons).</summary>
    public HBoxContainer WindowModeRow => _windowMode;

    /// <summary>The vertical-sync choice.</summary>
    public HBoxContainer VSyncRow => _vsync;

    /// <summary>The antialiasing choice.</summary>
    public HBoxContainer AntialiasingRow => _msaa;

    /// <summary>The sun-shadows choice.</summary>
    public HBoxContainer ShadowsRow => _shadows;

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

        AddChild(UiKit.Text("Applies at once. The Unity head keeps its own graphics options.", UiTheme.FontCaption, UiTheme.TextDim));
    }

    private void Change(Func<GodotGraphicsSettings, GodotGraphicsSettings> change) => _settings.SetGraphics(change(_settings.Graphics));
}
