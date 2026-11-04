// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// The install folder screen (plan 272), shown when no valid install is remembered. The Godot counterpart of the Unity <c>PathPickerUI</c>: a path
/// field, a Browse button that opens the engine's <see cref="FileDialog"/> in directory mode (the native dialog on Windows, macOS and Linux, so there
/// is no per-OS picker code, ADR-015), the shared <see cref="InstallValidator"/> verdict, and a button that accepts the folder once it is valid.
/// </summary>
public sealed partial class PathPicker : Control
{
    private readonly LineEdit _path = new();
    private readonly Label _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
    private readonly Button _accept = UiKit.ActionButton(Txt.Get("#PERI_path_use_this_folder"));
    private InstallValidationResult _validation = InstallValidator.Validate(null);

    /// <summary>Raised with the validated install root when the player accepts the folder.</summary>
    public event Action<string>? Confirmed;

    /// <summary>Raised when the player asks to leave.</summary>
    public event Action? ExitRequested;

    /// <summary>The verdict on the folder in the field.</summary>
    public InstallValidationResult Validation => _validation;

    /// <summary>The text of the status line (the verdict in words).</summary>
    public string StatusText => _status.Text;

    /// <summary>True while the accept button is clickable (the folder is a valid install).</summary>
    public bool CanAccept => !_accept.Disabled;

    /// <summary>The folder in the field.</summary>
    public string PathText => _path.Text;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var back = new ColorRect { Color = new Color(0.01f, 0.01f, 0.03f), MouseFilter = MouseFilterEnum.Ignore };
        back.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(back);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.MenuWidth), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        column.AddChild(UiKit.Text(Txt.Get("#PERI_path_select_the_install_folder"), UiTheme.FontHeading));
        var help = UiKit.Text(Txt.Get("#PERI_path_periapsis_ships_no_game_content_pick"), UiTheme.FontBody, UiTheme.TextDim);
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(help);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _path.PlaceholderText = "Install folder";
        _path.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _path.TextChanged += text => SetPath(text);
        row.AddChild(_path);
        var browse = UiKit.ActionButton(Txt.Get("#PERI_path_browse"));
        browse.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        browse.CustomMinimumSize = new Vector2(UiTheme.Px(110f), UiTheme.Px(UiTheme.MenuButtonHeight));
        browse.Pressed += OpenDialog;
        row.AddChild(browse);
        column.AddChild(row);

        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_status);
        _accept.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        _accept.Pressed += Confirm;
        column.AddChild(_accept);
        var exit = UiKit.ActionButton(Txt.Get("#PERI_menu_exit"));
        exit.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.MenuButtonHeight));
        exit.Pressed += () => ExitRequested?.Invoke();
        column.AddChild(exit);
        centre.AddChild(UiKit.Panel(column, active: true));
        Refresh();
    }

    /// <summary>Puts <paramref name="path"/> in the field and validates it (what the dialog's choice and typing both do).</summary>
    public void SetPath(string path)
    {
        if (_path.Text != path)
            _path.Text = path;
        _validation = InstallValidator.Validate(path);
        Refresh();
    }

    /// <summary>Accepts the folder when it is valid; raises <see cref="Confirmed"/> with the validated root.</summary>
    public void Confirm()
    {
        if (_validation.IsValid && _validation.InstallRoot is { } root)
            Confirmed?.Invoke(root);
    }

    private void Refresh()
    {
        if (string.IsNullOrWhiteSpace(_path.Text))
        {
            _status.Text = Txt.Get("#PERI_path_no_folder_chosen_yet");
            _status.AddThemeColorOverride("font_color", UiTheme.TextDim);
        }
        else if (_validation.IsValid)
        {
            _status.Text = Txt.Get("#PERI_path_valid_install_x", _validation.InstallRoot ?? "");
            _status.AddThemeColorOverride("font_color", UiTheme.Good);
        }
        else
        {
            _status.Text = _validation.Message;
            _status.AddThemeColorOverride("font_color", UiTheme.Danger);
        }
        _accept.Disabled = !_validation.IsValid;
    }

    private void OpenDialog()
    {
        var dialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Title = Txt.Get("#PERI_path_select_the_install_folder"),
            Theme = Theme,
        };
        if (!string.IsNullOrWhiteSpace(_path.Text) && System.IO.Directory.Exists(_path.Text))
            dialog.CurrentDir = _path.Text;
        dialog.DirSelected += dir =>
        {
            SetPath(dir);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        AddChild(dialog);
        dialog.PopupCenteredRatio(0.6f);
    }
}
