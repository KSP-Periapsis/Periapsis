// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// A small modal question with two answers (plan 309), in the kit's style like <see cref="CraftPicker"/>: a title, a line of text, a confirming button and Cancel.
/// Escape cancels. It asks only: what a yes does is the caller's.
/// </summary>
public sealed partial class ConfirmDialog : Control
{
    private readonly string _title;
    private readonly string _message;
    private readonly string _confirmText;
    private Button? _confirm;
    private Button? _cancel;

    private readonly string _cancelText;

    private readonly string? _alternateText;
    private Button? _alternate;

    /// <param name="alternateText">Plan 2127: a third answer between the confirming button and Cancel (the vessel on the pad: Fly), or null for the plain two-answer question.</param>
    public ConfirmDialog(string title, string message, string confirmText, string? cancelText = null, string? alternateText = null)
    {
        _title = title;
        _message = message;
        _confirmText = confirmText;
        _cancelText = cancelText ?? Periapsis.Data.Localization.OwnText.Get("#PERI_menu_cancel");
        _alternateText = alternateText;
    }

    /// <summary>Plan 2127: raised when the player takes the third answer.</summary>
    public event Action? Alternated;

    /// <summary>Plan 2127: the third button, or null when the question has two answers.</summary>
    public Button? AlternateButton => _alternate;

    /// <summary>Raised when the player confirms.</summary>
    public event Action? Confirmed;

    /// <summary>Raised when the player cancels.</summary>
    public event Action? Cancelled;

    /// <summary>The question's text (the harness reads it).</summary>
    public string Message => _message;

    /// <summary>The confirming button.</summary>
    public Button? ConfirmButton => _confirm;

    /// <summary>The Cancel button.</summary>
    public Button? CancelButton => _cancel;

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
        column.AddChild(UiKit.Text(_title, UiTheme.FontHeading));
        var text = UiKit.Text(_message, UiTheme.FontBody, UiTheme.TextDim);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(text);
        column.AddChild(UiKit.HorizontalDivider());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _confirm = UiKit.ActionButton(_confirmText);
        _confirm.Name = "Confirm";
        _confirm.Pressed += () => Confirmed?.Invoke();
        _cancel = UiKit.ActionButton(_cancelText);
        _cancel.Name = "Cancel";
        _cancel.Pressed += () => Cancelled?.Invoke();
        row.AddChild(_confirm);
        if (_alternateText is not null)
        {
            _alternate = UiKit.ActionButton(_alternateText);
            _alternate.Name = "Alternate";
            _alternate.Pressed += () => Alternated?.Invoke();
            row.AddChild(_alternate);
        }
        row.AddChild(_cancel);
        column.AddChild(row);
        centre.AddChild(UiKit.Panel(column, active: true));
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
