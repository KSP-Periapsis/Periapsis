// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The flight menu (plan 273): a small pill at the top of the flight HUD with Space Centre (save the game and go back to the hub; the flight is kept) and
/// Settings. The Godot counterpart of the Unity pause menu's entries; Escape opens the settings as well.
/// </summary>
public sealed partial class FlightMenu : HBoxContainer
{
    /// <summary>The Space Centre button (the harness presses it).</summary>
    public Button SpaceCentreButton { get; }

    /// <summary>The Settings button.</summary>
    public Button SettingsButton { get; }

    public FlightMenu(Action spaceCentre, Action settings)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        SpaceCentreButton = Make("Space Centre", "Save the game and return to the space centre (the flight is kept)", spaceCentre);
        SpaceCentreButton.Name = "SpaceCentre";
        SettingsButton = Make("Settings", "Install, controls, graphics, cache (Escape)", settings);
        SettingsButton.Name = "Settings";
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        row.AddChild(SpaceCentreButton);
        row.AddChild(SettingsButton);
        AddChild(UiKit.PillPanel(row));
    }

    private static Button Make(string text, string tooltip, Action pressed)
    {
        var button = UiKit.ActionButton(text, tooltip);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsButtonWidth + 6), UiTheme.Px(UiTheme.ButtonHeight));
        button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 1));
        button.Pressed += pressed;
        return button;
    }
}
