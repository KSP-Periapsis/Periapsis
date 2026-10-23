// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 532: the small modal the pause menu's Save arrow opens: a name box, the name as it will be written (cleaned by <see cref="SavePointNames"/>), Save and Cancel.
/// Enter saves, Escape cancels. It only asks: what a save does, and the overwrite question, are the owner's.
/// </summary>
public sealed partial class SaveAsDialog : Control
{
    private LineEdit _name = null!;
    private Label _preview = null!;
    private Label _error = null!;
    private Button _save = null!;
    private Button _cancel = null!;

    /// <summary>Raised with what was typed when the player saves.</summary>
    public event Action<string>? Submitted;

    /// <summary>Raised when the player cancels.</summary>
    public event Action? Cancelled;

    /// <summary>The name box.</summary>
    public LineEdit NameField => _name;

    /// <summary>The Save button.</summary>
    public Button SaveButton => _save;

    /// <summary>The Cancel button.</summary>
    public Button CancelButton => _cancel;

    /// <summary>The line under the box: the file name as it will be written.</summary>
    public string PreviewText => _preview.Text;

    /// <summary>Shows a refusal under the box (the owner calls it); an empty text hides it.</summary>
    public void ShowError(string text)
    {
        _error.Text = text;
        _error.Visible = text.Length > 0;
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

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.6f, 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text("Save as", UiTheme.FontHeading));
        var hint = UiKit.Text("Saves the game under this name. It is listed with the game's other save points.", UiTheme.FontBody, UiTheme.TextDim);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(hint);
        _name = new LineEdit { PlaceholderText = "Save name", MaxLength = SavePointNames.MaxLength, Name = "SaveName" };
        _name.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _name.TextChanged += OnTextChanged;
        _name.TextSubmitted += _ => Submit();
        column.AddChild(_name);
        _preview = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_preview);
        _error = UiKit.Text("", UiTheme.FontCaption, UiTheme.Loss);
        _error.Visible = false;
        column.AddChild(_error);
        column.AddChild(UiKit.HorizontalDivider());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _save = UiKit.ActionButton("Save");
        _save.Name = "SaveAsConfirm";
        _save.Disabled = true;
        _save.Pressed += Submit;
        _cancel = UiKit.ActionButton("Cancel");
        _cancel.Name = "SaveAsCancel";
        _cancel.Pressed += () => Cancelled?.Invoke();
        row.AddChild(_save);
        row.AddChild(_cancel);
        column.AddChild(row);
        centre.AddChild(UiKit.Panel(column, active: true));
        _name.GrabFocus();
    }

    private void OnTextChanged(string typed)
    {
        var clean = SavePointNames.Sanitize(typed);
        _preview.Text = clean.Length == 0 ? "" : "Written as " + clean + ".sfs";
        _save.Disabled = clean.Length == 0;
        ShowError("");
    }

    private void Submit()
    {
        if (!_save.Disabled)
            Submitted?.Invoke(_name.Text);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Cancelled?.Invoke();
        }
    }
}
