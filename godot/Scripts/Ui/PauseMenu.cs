// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The pause menu (plan 279): what Escape opens in flight. Resume, Settings, Space Centre (save and go to the hub, the flight kept) and Quit (save and leave the game).
/// The Godot counterpart of the Unity pause menu's entries, in the kit style. While it is shown the owner (<see cref="Boot"/>) does not step the session; this class
/// only asks. Escape is read by the owner, which toggles the menu, so the key is not heard twice.
/// </summary>
public sealed partial class PauseMenu : Control
{
    private readonly Action _resume;
    private readonly Action _settings;
    private readonly Action _spaceCentre;
    private readonly Action _quit;

    /// <summary>The Resume button (the harness presses it).</summary>
    public Button ResumeButton { get; private set; } = null!;

    /// <summary>The Settings button.</summary>
    public Button SettingsButton { get; private set; } = null!;

    /// <summary>The Space Centre button.</summary>
    public Button SpaceCentreButton { get; private set; } = null!;

    /// <summary>The Quit button.</summary>
    public Button QuitButton { get; private set; } = null!;

    public PauseMenu(Action resume, Action settings, Action spaceCentre, Action quit)
    {
        _resume = resume;
        _settings = settings;
        _spaceCentre = spaceCentre;
        _quit = quit;
        Name = "PauseMenu";
    }

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // The dim swallows every click, so the flight behind the menu hears none.
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PauseMenuWidth), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var title = UiKit.Text("Paused", UiTheme.FontHeading);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        column.AddChild(UiKit.HorizontalDivider());
        ResumeButton = Entry(column, "Resume", "Resume", "Back to the flight (Escape)", _resume);
        SettingsButton = Entry(column, "Settings", "Settings", "Install, controls, graphics, cache", _settings);
        SpaceCentreButton = Entry(column, "SpaceCentre", "Space Centre", "Save the game and return to the space centre (the flight is kept)", _spaceCentre);
        QuitButton = Entry(column, "Quit", "Quit", "Save the game and leave", _quit);
        centre.AddChild(UiKit.Panel(column, active: true));
    }

    private static Button Entry(VBoxContainer column, string name, string text, string tooltip, Action pressed)
    {
        var button = UiKit.ActionButton(text, tooltip);
        button.Name = name;
        button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        button.Pressed += pressed;
        column.AddChild(button);
        return button;
    }
}
