// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Updates;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Updates;

/// <summary>
/// The start menu's update question (plan 718): the new version, the release notes, and just Yes and No. Yes shows the progress and restarts; No records the version as declined and says
/// the player can update any time from Settings (it is asked again only when a newer version appears). No Later, no Skip, no repeat reminders.
/// </summary>
public sealed partial class UpdateDialog : Control
{
    private readonly UpdateService _service;
    private readonly UpdateOffer _offer;
    private readonly string _installedVersion;
    private VBoxContainer _column = null!;
    private Label _status = null!;
    private ProgressBar? _bar;
    private Button? _yes;
    private Button? _no;
    private Button? _ok;
    private bool _installing;

    public UpdateDialog(UpdateService service, UpdateOffer offer, string installedVersion)
    {
        _service = service;
        _offer = offer;
        _installedVersion = installedVersion;
    }

    /// <summary>The Yes button (the harness presses it).</summary>
    public Button? YesButton => _yes;

    /// <summary>The No button.</summary>
    public Button? NoButton => _no;

    /// <summary>The line of text the dialog shows now (the question, the progress or the answer to No).</summary>
    public string StatusText => _status.Text;

    /// <summary>True once the player pressed Yes.</summary>
    public bool Installing => _installing;

    /// <summary>The release notes shown, as text.</summary>
    public string NotesText { get; private set; } = "";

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

        _column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.8f, 0) };
        _column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        // Plan 1602: the channel the player follows has ended (or was deleted): the offer is the build of its successor, asked once.
        var ended = _service.EndNotice;
        _column.AddChild(UiKit.Text(ended is null ? "Update available" : Txt.Get("#PERI_upd_channel_dialog_title"), UiTheme.FontHeading));
        _status = UiKit.Text(
            ended is null
                ? $"Version {_offer.Version} is available (you have {_installedVersion}). Update now? The game restarts when it is done."
                : Txt.Get("#PERI_upd_channel_ended_dialog", ended.ChannelId, Txt.Get(ended.Successor == UpdateChannelId.Dev ? "#PERI_upd_channel_dev_name" : "#PERI_upd_channel_stable_name"), _offer.Version.ToString(), _installedVersion),
            UiTheme.FontBody);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _column.AddChild(_status);
        if (!string.IsNullOrWhiteSpace(_offer.Notes))
        {
            NotesText = _offer.Notes;
            var notes = UiKit.Text(_offer.Notes, UiTheme.FontCaption, UiTheme.TextDim);
            notes.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            notes.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var scroll = UiKit.Scroll(notes);
            scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsRowHeight) * 5f);
            _column.AddChild(scroll);
        }
        _column.AddChild(UiKit.HorizontalDivider());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _yes = UiKit.ActionButton("Yes");
        _yes.Name = "UpdateYes";
        _yes.Pressed += OnYes;
        _no = UiKit.ActionButton("No");
        _no.Name = "UpdateNo";
        _no.Pressed += OnNo;
        row.AddChild(_yes);
        row.AddChild(_no);
        _column.AddChild(row);
        centre.AddChild(UiKit.Panel(_column, active: true));
        _service.StateChanged += OnState;
    }

    public override void _ExitTree() => _service.StateChanged -= OnState;

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && !_installing)
        {
            GetViewport().SetInputAsHandled();
            if (_no is not null && _no.Visible)
                OnNo();
            else
                QueueFree();
        }
    }

    /// <summary>What Yes does (also called by the harness).</summary>
    public void OnYes()
    {
        if (_installing)
            return;
        _installing = true;
        _yes!.Visible = false;
        _no!.Text = "Cancel";
        _no.Pressed -= OnNo;
        _no.Pressed += OnCancel;
        _bar = UiKit.Bar(0);
        _column.AddChild(_bar);
        _column.MoveChild(_bar, _column.GetChildCount() - 2);
        _service.BeginInstall();
    }

    /// <summary>What No does: records the version as declined and tells the player where to update later.</summary>
    public void OnNo()
    {
        _service.Decline();
        _status.Text = "No problem. You can update any time from Settings.";
        _yes!.Visible = false;
        _no!.Visible = false;
        _ok = UiKit.ActionButton("OK");
        _ok.Name = "UpdateOk";
        _ok.Pressed += QueueFree;
        _column.AddChild(_ok);
    }

    private void OnCancel()
    {
        _service.CancelInstall();
        QueueFree();
    }

    private void OnState()
    {
        if (!_installing)
            return;
        _status.Text = _service.Message;
        _status.AddThemeColorOverride("font_color", _service.MessageIsError ? UiTheme.Danger : UiTheme.Text);
        if (_bar is not null)
            _bar.Value = _service.Progress;
        if (_service.Phase == UpdatePhase.Failed)
        {
            _installing = false;
            _bar?.QueueFree();
            _no!.Visible = true;
            _no.Text = "OK";
            _no.Pressed -= OnCancel;
            _no.Pressed += QueueFree;
        }
    }
}
