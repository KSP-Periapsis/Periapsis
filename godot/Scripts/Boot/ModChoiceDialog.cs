// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1449: the stern warning when a game's mods are not the mods in use (owner, 2026-11-03): what is missing, what is loaded that the game does not use, and the choices: load anyway,
/// restart with the game's mods, cancel. Also the restart question of a new game made with another mod set. A modal over the start menu; Escape presses Cancel.
/// </summary>
public sealed partial class ModChoiceDialog : Control
{
    private readonly string _title;
    private readonly List<string> _lines;
    private readonly List<(string Name, string Text, Action Action)> _choices;
    private readonly Dictionary<string, Button> _buttons = new();

    /// <param name="title">The heading.</param>
    /// <param name="lines">The paragraphs.</param>
    /// <param name="choices">The buttons in order: harness name, caption, what it does (the dialog closes itself first). A choice named Cancel is what Escape presses.</param>
    public ModChoiceDialog(string title, List<string> lines, List<(string Name, string Text, Action Action)> choices)
    {
        _title = title;
        _lines = lines;
        _choices = choices;
    }

    /// <summary>The dialog's lines, one per paragraph (the harness reads them).</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>The heading of the dialog.</summary>
    public string DialogTitle => _title;

    /// <summary>The button called <paramref name="name"/> (Cancel, LoadAnyway, Restart), or null.</summary>
    public Button? Choice(string name) => _buttons.TryGetValue(name, out var b) ? b : null;

    /// <summary>The paragraphs of the warning for a game whose list differs: missing, not loaded, loaded but not in the game.</summary>
    public static List<string> DiffLines(ModSetDiff diff, string gameName)
    {
        var lines = new List<string>();
        if (diff.HasMissing)
            lines.Add($"MISSING: '{gameName}' was made with {string.Join(", ", diff.Missing)}, which {(diff.Missing.Count == 1 ? "is" : "are")} not installed. Parts from {(diff.Missing.Count == 1 ? "it" : "them")} are left out: a craft or vessel that uses one loads without that part, and says so. Install the mod to get the parts back.");
        if (diff.Disabled.Count > 0)
            lines.Add($"NOT LOADED: '{gameName}' uses {string.Join(", ", diff.Disabled)}, installed but not loaded now. A restart loads {(diff.Disabled.Count == 1 ? "it" : "them")}.");
        if (diff.NotInSave.Count > 0)
        {
            var them = diff.NotInSave.Count == 1 ? "it" : "them";
            lines.Add($"NOT IN THIS GAME: {string.Join(", ", diff.NotInSave)} {(diff.NotInSave.Count == 1 ? "is" : "are")} loaded now but '{gameName}' was not made with {them}. Their parts and patches change what the game sees. A restart loads only the game's mods.");
        }
        return lines;
    }

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.9f, 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var heading = UiKit.Text(_title, UiTheme.FontHeading, UiTheme.Danger);
        heading.Name = "ModDialogTitle";
        column.AddChild(heading);
        var index = 0;
        foreach (var line in _lines)
        {
            var text = UiKit.Text(line, UiTheme.FontBody);
            text.Name = "ModDialogLine" + index++;
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            column.AddChild(text);
        }
        column.AddChild(UiKit.HorizontalDivider());
        var row = new VBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        foreach (var (name, caption, action) in _choices)
        {
            var button = UiKit.ActionButton(caption);
            button.Name = "ModChoice_" + name;
            var captured = action;
            button.Pressed += () =>
            {
                QueueFree();
                captured();
            };
            _buttons[name] = button;
            row.AddChild(button);
        }
        column.AddChild(row);
        centre.AddChild(UiKit.Panel(column, active: true));
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _buttons.TryGetValue("Cancel", out var cancel))
        {
            GetViewport().SetInputAsHandled();
            cancel.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }
}
