// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's top bar and status line (plan 274), in the kit's style: the building's name, the ship-name field, Save, Load, Launch and Return (to the space
/// centre), and under the bottom edge one line on what is happening (the part in hand, what was saved, why a launch was refused). It only asks: saving, loading and launching are
/// the editor's.
/// </summary>
public sealed partial class EditorTopBar : Control
{
    private readonly string _title;
    private readonly string _launchCaption;
    private LineEdit? _name;
    private Label? _status;
    private Button? _save;
    private Button? _load;
    private Button? _launch;
    private Button? _return;
    private Button? _crew;
    private Button? _flag;

    /// <param name="title">The building's name.</param>
    /// <param name="launchCaption">The Launch button's text (where it launches: the pad or the runway).</param>
    public EditorTopBar(string title, string launchCaption)
    {
        _title = title;
        _launchCaption = launchCaption;
    }

    /// <summary>Raised with the ship name when Save is pressed.</summary>
    public event Action<string>? SaveRequested;

    /// <summary>Raised when Load is pressed.</summary>
    public event Action? LoadRequested;

    /// <summary>Raised when Launch is pressed.</summary>
    public event Action? LaunchRequested;

    /// <summary>Raised when Return is pressed.</summary>
    public event Action? ReturnRequested;

    /// <summary>Raised when the flag button is pressed (plan 350): the flag picker opens.</summary>
    public event Action? FlagRequested;

    /// <summary>The flag button: the craft's flag as a picture (plan 350).</summary>
    public Button? FlagButton => _flag;

    /// <summary>Shows the craft's flag on the flag button.</summary>
    public void SetFlag(string url)
    {
        if (_flag is null)
            return;
        _flag.Icon = FlagLibrary.PreviewTexture(url);
        _flag.TooltipText = "Craft flag: " + FlagLibrary.DisplayName(url) + " (click to change)";
    }

    /// <summary>Raised when Crew is pressed (plan 275): the crew window opens or closes.</summary>
    public event Action? CrewRequested;

    /// <summary>The ship-name field (the editor stops its keys while it has the keyboard).</summary>
    public LineEdit? NameField => _name;

    /// <summary>The Save, Load, Launch and Return buttons (the harness presses them).</summary>
    public Button? SaveButton => _save;
    public Button? LoadButton => _load;
    public Button? LaunchButton => _launch;
    public Button? ReturnButton => _return;

    /// <summary>The Crew button (plan 275).</summary>
    public Button? CrewButton => _crew;

    /// <summary>The status line's text.</summary>
    public string StatusText => _status?.Text ?? "";

    /// <summary>The ship name as typed (the default when empty).</summary>
    public string ShipName => string.IsNullOrWhiteSpace(_name?.Text) ? "Untitled Ship" : _name!.Text.Trim();

    /// <summary>Sets the ship name field.</summary>
    public void SetShipName(string name)
    {
        if (_name is not null)
            _name.Text = name;
    }

    /// <summary>Sets the status line.</summary>
    public void SetStatus(string text)
    {
        if (_status is not null)
            _status.Text = text;
    }

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        var title = UiKit.Text(_title, UiTheme.FontHeading);
        title.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(title);
        _name = new LineEdit
        {
            Name = "ShipName",
            PlaceholderText = "Ship name",
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorNameFieldWidth), 0),
        };
        _name.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        row.AddChild(_name);
        _save = Button("Save", "Save the craft to the game's Ships folder", () => SaveRequested?.Invoke(ShipName));
        _load = Button("Load", "Load a craft into the editor", () => LoadRequested?.Invoke());
        _launch = Button(_launchCaption, "Save and launch the craft", () => LaunchRequested?.Invoke());
        _return = Button("Return", "Back to the space centre", () => ReturnRequested?.Invoke());
        _crew = Button("Crew", "Choose who sits in the craft's seats", () => CrewRequested?.Invoke());
        _flag = new Button
        {
            Name = "Flag",
            ExpandIcon = true,
            IconAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight)),
            FocusMode = FocusModeEnum.None,
        };
        _flag.Pressed += () =>
        {
            UiKit.Clicked?.Invoke();
            FlagRequested?.Invoke();
        };
        SetFlag(FlagLibrary.Agency);
        row.AddChild(_flag);
        row.AddChild(_save);
        row.AddChild(_load);
        row.AddChild(_crew);
        row.AddChild(_launch);
        row.AddChild(_return);

        var panel = UiKit.Panel(row);
        panel.Name = "TopBar";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorTopBarTop);
        AddChild(panel);

        var (pill, label) = UiKit.Pill("", UiTheme.FontChip);
        _status = label;
        pill.SetAnchorsPreset(LayoutPreset.CenterBottom);
        pill.GrowHorizontal = GrowDirection.Both;
        pill.GrowVertical = GrowDirection.Begin;
        pill.OffsetBottom = -UiTheme.Px(UiTheme.EditorStatusBottom);
        AddChild(pill);
    }

    private static Button Button(string text, string tooltip, Action pressed)
    {
        var button = UiKit.ActionButton(text, tooltip);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Name = text;
        button.Pressed += pressed;
        return button;
    }
}
