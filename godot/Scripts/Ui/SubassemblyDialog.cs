// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The "Save as subassembly" window (plan 751), a modal in the kit's style like <see cref="ConfirmDialog"/> and <see cref="CraftPicker"/>: the name, a description of several lines, the picture the tile will show
/// and Save and Cancel. A name still a placeholder is refused; a name that is already a subassembly asks once before it overwrites (the first press of Save turns into "Overwrite"). Escape cancels. It asks and
/// reports: writing the file and the picture are the editor's.
/// </summary>
public sealed partial class SubassemblyDialog : Control
{
    private readonly string _heading;
    private readonly string _info;
    private readonly string _defaultName;
    private readonly Func<string, bool> _exists;
    private LineEdit? _name;
    private TextEdit? _description;
    private TextureRect? _picture;
    private Label? _message;
    private Button? _save;
    private Button? _cancel;
    private bool _asked;

    /// <param name="info">A line under the heading (what is saved).</param>
    /// <param name="defaultName">The name the field starts with.</param>
    /// <param name="exists">True when a subassembly of that name is already saved (the dialog asks before it overwrites).</param>
    public SubassemblyDialog(string info, string defaultName, Func<string, bool> exists)
    {
        _heading = "Save as subassembly";
        _info = info;
        _defaultName = defaultName;
        _exists = exists;
    }

    /// <summary>Raised with the name and the description when the player saved (an overwrite already confirmed).</summary>
    public event Action<string, string>? Saved;

    /// <summary>Raised when the player cancelled.</summary>
    public event Action? Cancelled;

    /// <summary>The name field.</summary>
    public LineEdit? NameField => _name;

    /// <summary>The description field (several lines).</summary>
    public TextEdit? DescriptionField => _description;

    /// <summary>The picture the tile will show (null texture until the capture is in).</summary>
    public TextureRect? Picture => _picture;

    /// <summary>The Save button (it reads Overwrite while the name is already taken and the player was asked).</summary>
    public Button? SaveButton => _save;

    /// <summary>The Cancel button.</summary>
    public Button? CancelButton => _cancel;

    /// <summary>The line the dialog shows (a refusal or the overwrite question), or empty.</summary>
    public string Message => _message?.Text ?? "";

    /// <summary>Shows the picture the tile will show.</summary>
    public void SetPreview(Texture2D? texture)
    {
        if (_picture is not null)
            _picture.Texture = texture;
    }

    /// <summary>What the Save button does: refuses a placeholder name, asks once about a name in use, else raises <see cref="Saved"/>.</summary>
    public void Submit()
    {
        var name = (_name?.Text ?? "").Trim();
        if (EditorCraftFiles.IsUntitled(name))
        {
            SetMessage("Name the subassembly before saving it.");
            _name?.GrabFocus();
            return;
        }
        if (!_asked && _exists(name))
        {
            _asked = true;
            SetMessage($"A subassembly named \"{name}\" is already saved. Overwrite it?");
            if (_save is not null)
                _save.Text = "Overwrite";
            return;
        }
        Saved?.Invoke(name, _description?.Text ?? "");
    }

    private void SetMessage(string text)
    {
        if (_message is null)
            return;
        _message.Text = text;
        _message.Visible = text.Length > 0;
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

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.75f, 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(UiKit.Text(_heading, UiTheme.FontHeading));
        var info = UiKit.Text(_info, UiTheme.FontCaption, UiTheme.TextDim);
        info.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(info);
        column.AddChild(UiKit.HorizontalDivider());

        _picture = new TextureRect
        {
            Name = "Picture", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            CustomMinimumSize = new Vector2(UiTheme.Px(CraftPicker.ThumbnailWidth) * 1.4f, UiTheme.Px(CraftPicker.ThumbnailHeight) * 1.4f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        column.AddChild(_picture);

        column.AddChild(UiKit.Section("Name"));
        _name = new LineEdit { Name = "SubassemblyName", Text = _defaultName, PlaceholderText = "Subassembly name", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        _name.TextChanged += _ =>
        {
            _asked = false;
            if (_save is not null)
                _save.Text = "Save";
            SetMessage("");
        };
        _name.TextSubmitted += _ => Submit();
        column.AddChild(_name);

        column.AddChild(UiKit.Section("Description"));
        _description = new TextEdit
        {
            Name = "SubassemblyDescription", PlaceholderText = "What it is for (optional)", WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsRowHeight) * 2.6f), SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _description.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        column.AddChild(_description);

        _message = UiKit.Text("", UiTheme.FontBody, UiTheme.Warning);
        _message.Name = "Message";
        _message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _message.Visible = false;
        column.AddChild(_message);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _save = UiKit.ActionButton("Save");
        _save.Name = "Save";
        _save.Pressed += Submit;
        _cancel = UiKit.ActionButton("Cancel");
        _cancel.Name = "Cancel";
        _cancel.Pressed += () => Cancelled?.Invoke();
        row.AddChild(_save);
        row.AddChild(_cancel);
        column.AddChild(row);
        centre.AddChild(UiKit.Panel(column, active: true));
        _name.GrabFocus();
        _name.SelectAll();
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
