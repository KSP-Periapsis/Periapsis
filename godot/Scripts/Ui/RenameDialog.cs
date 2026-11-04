// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 627: the one naming modal: a name box, and (for a flag) a plaque text box, with OK and Cancel (the original's flag dialog: Site Name, Plaque Text, OK, Cancel).
/// The tracking station's Rename button and the flag planting both open it. Enter in the name box or OK confirms, Escape or Cancel cancels. It only asks: what the answer does is the owner's.
/// </summary>
public sealed partial class RenameDialog : Control
{
    private readonly string _title;
    private readonly string _nameCaption;
    private readonly string? _plaqueCaption;
    private readonly string _okText;
    private readonly string _cancelText;
    private readonly string _initialName;
    private readonly string _initialPlaque;
    private readonly System.Collections.Generic.IReadOnlyList<string>? _types;
    private readonly string? _currentType;
    private OptionButton? _typeChoice;
    private LineEdit _name = null!;
    private LineEdit? _plaque;
    private Button _ok = null!;
    private Button _cancel = null!;

    /// <summary>Creates the dialog. <paramref name="plaqueCaption"/> null leaves the plaque box out.</summary>
    public RenameDialog(string title, string nameCaption, string? plaqueCaption, string okText, string cancelText, string initialName, string initialPlaque = "", System.Collections.Generic.IReadOnlyList<string>? types = null, string? currentType = null)
    {
        _types = types;
        _currentType = currentType;
        _title = title;
        _nameCaption = nameCaption;
        _plaqueCaption = plaqueCaption;
        _okText = okText;
        _cancelText = cancelText;
        _initialName = initialName;
        _initialPlaque = initialPlaque;
    }

    /// <summary>Raised with the typed name and plaque text (empty without a plaque box) when the player confirms.</summary>
    public event Action<string, string>? Confirmed;

    /// <summary>Raised when the player cancels.</summary>
    public event Action? Cancelled;

    /// <summary>The name box.</summary>
    public LineEdit NameField => _name;

    /// <summary>The plaque box, or null for a name-only dialog.</summary>
    public LineEdit? PlaqueField => _plaque;

    /// <summary>Plan 756: the vessel type list, or null for a dialog without one.</summary>
    public OptionButton? TypeChoice => _typeChoice;

    /// <summary>Plan 756: the type chosen in the list, or null for a dialog without one.</summary>
    public string? SelectedType => _typeChoice is { Selected: >= 0 } choice && _types is not null ? _types[choice.Selected] : null;

    /// <summary>The OK button.</summary>
    public Button OkButton => _ok;

    /// <summary>The Cancel button.</summary>
    public Button CancelButton => _cancel;

    public override void _Ready()
    {
        Name = "RenameDialog";
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.7f, 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text(_title, UiTheme.FontHeading));
        column.AddChild(UiKit.Section(_nameCaption));
        _name = new LineEdit { Text = _initialName, MaxLength = VesselTypes.MaxNameLength, Name = "RenameName", SelectAllOnFocus = true };
        _name.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _name.TextSubmitted += _ => Confirm();
        column.AddChild(_name);
        if (_plaqueCaption is not null)
        {
            column.AddChild(UiKit.Section(_plaqueCaption));
            _plaque = new LineEdit { Text = _initialPlaque, MaxLength = DemoFreePlaySession.MaxPlaqueLength, Name = "RenamePlaque" };
            _plaque.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            _plaque.TextSubmitted += _ => Confirm();
            column.AddChild(_plaque);
        }
        if (_types is not null)
        {
            column.AddChild(UiKit.Section("Type:"));
            _typeChoice = new OptionButton { Name = "RenameType", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
            _typeChoice.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
            for (var i = 0; i < _types.Count; i++)
            {
                _typeChoice.AddItem(VesselTypes.Label(_types[i]));
                if (string.Equals(_types[i], _currentType, StringComparison.OrdinalIgnoreCase))
                    _typeChoice.Select(i);
            }
            column.AddChild(_typeChoice);
        }
        column.AddChild(UiKit.HorizontalDivider());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _ok = UiKit.ActionButton(_okText);
        _ok.Name = "RenameOk";
        _ok.Pressed += Confirm;
        _cancel = UiKit.ActionButton(_cancelText);
        _cancel.Name = "RenameCancel";
        _cancel.Pressed += () => Cancelled?.Invoke();
        row.AddChild(_ok);
        row.AddChild(_cancel);
        column.AddChild(row);
        centre.AddChild(UiKit.Panel(column, active: true));
        _name.GrabFocus();
    }

    private void Confirm() => Confirmed?.Invoke(_name.Text, _plaque?.Text ?? "");

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Cancelled?.Invoke();
        }
    }
}
